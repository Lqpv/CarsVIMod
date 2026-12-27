// Scratch.cs: a new car's three files made from the model alone (ScratchCar.cs, ZftWriter.cs, CageMaker.cs) instead of
// a game car's files with the model put in. What the garage and the chosen engine car add comes from the files the older
// way has just made in the work folder: the engine's shape, and the places of the bones the garage hangs its parts on.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class Scratch
    {
        // bones that carry nothing of the model's, but that the garage, the engine or the exhaust need
        static readonly Regex Helper = new Regex(@"^(mod_|exhaust|engine|radiator|interiorlight|platelight)");

        static readonly Regex Hang = new Regex(@"^mod_");              // what garage parts hang on
        static byte[] Whole(Stock s)                                      // the file as it is on disk
        {
            var b = new byte[16 + s.Data.Length]; BitConverter.GetBytes(0x38435352u).CopyTo(b, 0); BitConverter.GetBytes(s.Virt).CopyTo(b, 8); s.Data.CopyTo(b, 16); return b;
        }

        // made: the older way's file for each ending ("", "_mid", "_hi"). Returns the new files, by ending.
        public static Dictionary<string, string> Make(string work, Dictionary<string, object> job, Func<Stock, List<Bone>, List<Piece>, Action<string>, List<PlacedBone>> garage, string donor, string donorFar, string donorNear, string name, Dictionary<string, string> made,
            Sheet sheet, ulong carrier, HashSet<string> moved, Action<string> log)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<Piece> pieces = Engine.LoadMesh(Path.Combine(work, "model.mesh")); LampSeam.Apply(pieces, Engine.PickX, log);
            ScratchJob plan = ScratchJob.From(job); plan.Donor = donor;
            Stock own = Engine.LoadStock(donorFar), near = Engine.LoadStock("@" + made["_hi"]);
            var bones = new Dictionary<string, DonorBone>(StringComparer.Ordinal);
            foreach (var b in Locals(own.Res, own.Drawable)) bones[b.Key] = b.Value;

            List<Bone> theirs = Zft.Bones(own.Res, own.Drawable);
            plan.Suspension = ScratchSkeleton.SuspensionOf(theirs, i => own.Res.U32(Zft.BoneAt(own.Res, own.Drawable, i) + 0x40));
            plan.Discs = Collide.Discs(own.Res, Zft.Bones(own.Res, own.Drawable));
            log(plan.Discs.Count == 0 ? " wheels: the game car's sizes were not found, the usual ones are used" : " wheels: " + string.Join(", ", plan.Discs.Where(d => d.Key.StartsWith("wheel_")).OrderBy(d => d.Key).Select(d => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0.0} cm", d.Key.Substring(6), d.Value[0] * 100)).ToArray()));

            List<Bone> placed = Zft.Bones(near.Res, near.Drawable);
            var frame = new CageMaker.Frame(Whole(own)); var owners = new HashSet<string>(frame.Owners);
            var was = Zft.Bones(own.Res, own.Drawable).ToDictionary(b => b.Name, b => b.Pos); var shifts = new Dictionary<string, CageMaker.P3>();
            foreach (Bone b in placed)
            {
                double[] w; if (!Hang.IsMatch(b.Name) || !was.TryGetValue(b.Name, out w)) continue;
                shifts[b.Name] = new CageMaker.P3(b.Pos[0] - w[0], b.Pos[1] - w[1], b.Pos[2] - w[2]);
            }
            frame.Move(shifts);
            // a front seat's own bones keep their places about the person who sits in it
            foreach (string side in new[] { "d", "p" })
            {
                double[] to, from; string at = "seat_" + side + "side_f", end = side == "d" ? "_lf" : "_rf"; if (!plan.Bones.TryGetValue(at, out to) || !was.TryGetValue(at, out from)) continue;
                foreach (var kv in was)
                    if (kv.Key.StartsWith("seat_") && kv.Key != at && !plan.Bones.ContainsKey(kv.Key) && Regex.IsMatch(kv.Key, end + "(_|$)"))
                        plan.Bones[kv.Key] = new[] { kv.Value[0] + to[0] - from[0], kv.Value[1] + to[1] - from[1], kv.Value[2] + to[2] - from[2] };
            }
            foreach (Bone b in placed)
                if (Helper.IsMatch(b.Name) || owners.Contains(b.Name.ToLowerInvariant()) || (moved.Contains(b.Name) && b.Name.StartsWith("plate_")))
                    plan.Placed.Add(new PlacedBone { Name = b.Name, Parent = b.Parent >= 0 ? placed[b.Parent].Name : null, Pos = b.Pos, Rot = b.Rot });

            Stock stock = Engine.LoadStock(donorNear); Panes(stock, plan);
            double[] fw, rw; double fy = was.TryGetValue("wheel_lf", out fw) ? fw[1] : 0, ry = was.TryGetValue("wheel_lr", out rw) ? rw[1] : 0;
            LiverySurface body = LiverySurface.Of(stock.Parts); plan.Sheet = GameSheet.Of(body, LiverySurface.Slot, fy, ry); plan.Wraps = GameSheet.Of(body, 29, fy, ry);

            // the engine, seated under this model's bonnet, with its bones
            var motor = new Dictionary<string, List<ScratchCar.Own>[]>();
            foreach (string end in new[] { "_hi", "_mid", "" }) motor[end] = Motor(end == "_hi" ? near : Engine.LoadStock("@" + made[end]), log);
            EngineSeat seat = EngineSeat.Find(pieces, motor["_hi"][0].Select(o => o.Part.Points).ToList());
            if (seat != null)
            {
                foreach (var m in motor.Values) foreach (var l in m) foreach (var o in l) seat.Apply(o.Part.Points);
                foreach (PlacedBone b in plan.Placed) if (Bay.Motor_(b.Name)) b.Pos = seat.Move(b.Pos);
                log(string.Format(" engine seated under the bonnet: size {0:0.00}, {1:0.00} m back, {2:0.00} m down; {3} points came through, {4} after, {5} brought under it", seat.Scale, seat.Back, seat.Down, seat.Before, seat.After, seat.Pressed));
            }
            plan.Placed.AddRange(garage(own, Zft.Bones(own.Res, own.Drawable), pieces, log)); plan.BumperTops = new Dictionary<string, double>(GarageFit.Tops);

            string tex = Path.Combine(work, "tex");
            var pictures = !Directory.Exists(tex) ? new List<int>() : Directory.GetFiles(tex, "*.pic").Select(f => { int n; return int.TryParse(Path.GetFileNameWithoutExtension(f), out n) ? n : -1; }).Where(n => n >= 0).ToList();
            var car = new ScratchCar(pieces, plan, bones, sheet, pictures, sheet == null ? 0 : carrier);
            foreach (string n in car.Notes) log(" " + n);
            var levels = new[] { new { End = "_hi", Level = ScratchLevel.Hi }, new { End = "_mid", Level = ScratchLevel.Mid }, new { End = "", Level = ScratchLevel.Base } };
            foreach (var l in levels) car.Added[l.Level] = motor[l.End];

            // the far file first: the crash cage is made from it, and every file's vertices then ride the cage
            byte[] first = ZftWriter.Write(car.Describe(name, ScratchLevel.Base, null, true));
            var notes = new List<string>();
            CageMaker.Crash cage = CageMaker.Prepare(null, car.Skeleton.BoneTriangles(), first, notes, frame);
            foreach (string n in notes) log(" " + n);
            var res = new Dictionary<string, string>();
            foreach (var l in levels)
            {
                var r = new CageMaker.Rider(cage);
                SlotRider ride = (b, x, y, z) => { ulong q; return r.Slot33(b, x, y, z, out q) ? q : 0; };
                byte[] f = ZftWriter.Write(car.Describe(name + l.End, l.Level, ride));
                if (l.Level == ScratchLevel.Base) f = CageMaker.Attach(f, cage);
                string path = Path.Combine(work, "own" + l.End + ".zft");
                File.WriteAllBytes(path, f); res[l.End] = path;
                log(string.Format(" {0}: {1} bytes", name + l.End, f.Length));
            }
            log(string.Format("the car's files are its own, made from the model in {0:0.0} s: {1} bones", watch.ElapsedMilliseconds / 1000.0, car.Skeleton.Bones.Count));
            return res;
        }

        // the glass of each door window of the game car: which way it faces, its points and its mover's place
        static void Panes(Stock s, ScratchJob plan)
        {
            List<Bone> bones = Zft.Bones(s.Res, s.Drawable); var at = new Dictionary<string, List<double>>();
            foreach (var gp in s.Parts)
            {
                Part p = gp.Value; int[] bb = gp.Key.Lod == 0 && p.Points != null && p.Count > 3 ? p.BonesAny() : null; if (bb == null) continue;
                for (int i = 0; i < p.Count; i++)
                {
                    if (bb[i] < 0 || bb[i] >= bones.Count) continue;
                    string n = bones[bb[i]].Name; List<double> l; if (!Regex.IsMatch(n, "^window_[lr][frm]$")) continue;
                    if (!at.TryGetValue(n, out l)) at[n] = l = new List<double>(); l.Add(p.Points[i * 3]); l.Add(p.Points[i * 3 + 1]); l.Add(p.Points[i * 3 + 2]);
                }
            }
            foreach (var kv in at) if (kv.Value.Count >= 12) { plan.PaneClouds[kv.Key] = kv.Value.ToArray(); plan.Panes[kv.Key] = ScratchSkeleton.Facing(plan.PaneClouds[kv.Key]); }
            foreach (Bone b in bones) if (b.Name.StartsWith("window_") && b.Name.EndsWith("_mover")) plan.PaneMovers[b.Name] = new double[] { b.Pos[0], b.Pos[1], b.Pos[2] };
        }

        // each bone's parent, and its place and turn in the parent's frame
        static IEnumerable<KeyValuePair<string, DonorBone>> Locals(Res r, int dr)
        {
            List<Bone> all = Zft.Bones(r, dr);
            for (int i = 0; i < all.Count; i++)
            {
                int b = Zft.BoneAt(r, dr, i);
                yield return new KeyValuePair<string, DonorBone>(all[i].Name, new DonorBone
                {
                    Parent = all[i].Parent >= 0 ? all[all[i].Parent].Name : null,
                    Rotation = new double[] { r.F32(b), r.F32(b + 4), r.F32(b + 8), r.F32(b + 12) },
                    Translation = new double[] { r.F32(b + 0x10), r.F32(b + 0x14), r.F32(b + 0x18) }
                });
            }
        }

        // The engine under the bonnet, as the older way put it there (the base car's, or the chosen engine car's), for the
        // file's two nearest levels: whole triangles on the engine's bones, with all their vertices carry.
        static List<ScratchCar.Own>[] Motor(Stock s, Action<string> log)
        {
            List<Bone> bones = Zft.Bones(s.Res, s.Drawable); var materials = new Dictionary<int, ZwMaterial>();
            var res = new[] { new List<ScratchCar.Own>(), new List<ScratchCar.Own>() }; int total = 0;
            foreach (var gp in s.Parts)
            {
                Part p = gp.Value;
                if (gp.Key.Lod > 1 || p.Tris == null || p.Count < 4 || !Texturing.Generic(Zft.ShaderHash(s.Res, s.Drawable, gp.Key.Shader))) continue;
                int[] bb = p.BonesAny();
                if (bb == null) continue;
                var map = new Dictionary<int, int>(); var from = new List<int>(); var tris = new List<int>();
                for (int t = 0; t + 2 < p.Tris.Length; t += 3)
                {
                    int b = Bay.TriBone(bb, p.Tris, t);
                    if (b < 0 || b >= bones.Count || !Bay.Motor_(bones[b].Name)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = p.Tris[t + k], to;
                        if (!map.TryGetValue(v, out to)) { map[v] = to = from.Count; from.Add(v); }
                        tris.Add(to);
                    }
                }
                if (tris.Count < 6) continue;
                var q = new Part { Slots = p.Slots, Count = from.Count, Tris = tris.ToArray(), Points = new double[from.Count * 3] };
                foreach (var kv in p.Slots)
                {
                    int size = kv.Value.Size; var raw = new byte[size * from.Count];
                    for (int i = 0; i < from.Count; i++) Buffer.BlockCopy(p.Raw[kv.Key], from[i] * size, raw, i * size, size);
                    q.Raw[kv.Key] = raw;
                }
                for (int i = 0; i < from.Count; i++) for (int k = 0; k < 3; k++) q.Points[i * 3 + k] = p.Points[from[i] * 3 + k];
                ZwMaterial m;
                if (!materials.TryGetValue(gp.Key.Shader, out m)) materials[gp.Key.Shader] = m = Material(s.Res, s.Drawable, gp.Key.Shader);
                res[gp.Key.Lod].Add(new ScratchCar.Own { Part = q, Material = m, Bone = from.Select(v => bb[v] >= 0 && bb[v] < bones.Count ? bones[bb[v]].Name : "engine").ToArray() });
                total += tris.Count / 3;
            }
            log(" engine: " + total + " triangles");
            return res;
        }

        // One of a file's materials, whole: its shader, and its list of pictures and constants.
        static ZwMaterial Material(Res r, int dr, int number)
        {
            int m = r.Ptr(r.Ptr(r.Ptr(dr + 0x10) + 0x10) + number * 8), list = r.Ptr(m + 0x20), records = r.Ptr(m + 0x10);
            var res = new ZwMaterial { Shader = r.U32(m), B18 = r.D[m + 0x18], Bucket = r.D[m + 0x39] };
            if (list < 0 || records < 0) return res;
            int blobs = r.D[list], pics = r.D[list + 1], count = r.U16(list + 4), constants = blobs == 0 ? -1 : r.Ptr(r.Ptr(m + 8));
            for (int k = 0; k < count; k++)
            {
                uint name = r.U32(list + 8 + k * 8), v = r.U32(list + 12 + k * 8);
                if (k < pics)
                {
                    int rec = r.Ptr(records + k * 8), entry = rec < 0 ? -1 : r.Ptr(rec + 0x30);
                    res.Params.Add(entry < 0 ? ZwParam.NoTexture(name) : ZwParam.Texture(name, r.U32(entry - 8), r.U64(entry + 8)));
                }
                else
                {
                    var value = new byte[v >> 20]; Buffer.BlockCopy(r.D, constants + (int)(v >> 8 & 0xFFF), value, 0, value.Length);
                    res.Params.Add(new ZwParam { Name = name, Value = value });
                }
            }
            return res;
        }
    }
}
