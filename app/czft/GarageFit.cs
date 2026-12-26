// GarageFit.cs: the garage's own parts (bumpers, bull bars, roof racks, steps, lights) on a car of another shape. A game
// car's parts are made in that car's space and hang on a bone; here each hangs on a bone of its own, moved by what this
// car's nose, tail, roof or side differs from the game car's.
// A part's record (77f2b89e): +8 its name, +12 the bone it hangs on, +16 the bones that disappear with it, +32 its file.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Czft
{
    static class GarageFit
    {
        const uint PieceObject = 0x77f2b89e;
        // piece -> the bone it now hangs on: set by Make, taken by the car's records when they are written
        public static readonly Dictionary<uint, uint> Hang = new Dictionary<uint, uint>();

        // bumper bone -> how high the lowest of the garage's bumpers reaches at the car's corners, on this car
        public static readonly Dictionary<string, double> Tops = new Dictionary<string, double>();

        class Cloud
        {
            public readonly double[] P; public readonly double[] Lo = new double[3], Hi = new double[3];
            public Cloud(List<double> p)
            {
                P = p.ToArray(); int n = P.Length / 3;
                for (int k = 0; k < 3; k++)
                {
                    var v = new double[n]; for (int i = 0; i < n; i++) v[i] = P[i * 3 + k];
                    Array.Sort(v); Lo[k] = v[(int)(n * 0.001)]; Hi[k] = v[Math.Min(n - 1, (int)(n * 0.999))];
                }
            }
            /// <summary>The share-th value along an axis of the points the test takes; NaN when there are few.</summary>
            public double At(int axis, double share, Func<double, double, double, bool> takes)
            {
                var v = new List<double>();
                for (int i = 0; i < P.Length; i += 3) if (takes(P[i], P[i + 1], P[i + 2])) v.Add(axis == 0 ? Math.Abs(P[i]) : P[i + axis]);
                if (v.Count < 12) return double.NaN;
                v.Sort(); return v[(int)((v.Count - 1) * share)];
            }
        }

        // the points of a surface: its corners, and points about 6 cm apart on its larger triangles
        static void Surface(List<double> to, double[] P, int[] T)
        {
            to.AddRange(P); if (T == null) return;
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3; double len = 0; if (a + 2 >= P.Length || b + 2 >= P.Length || c + 2 >= P.Length) continue;
                for (int k = 0; k < 3; k++) len = Math.Max(len, Math.Max(Math.Abs(P[b + k] - P[a + k]), Math.Max(Math.Abs(P[c + k] - P[a + k]), Math.Abs(P[c + k] - P[b + k]))));
                int n = Math.Min(40, (int)(len / 0.06)); if (n < 2) continue;
                for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++)
                { double u = (double)i / n, v = (double)j / n, w = 1 - u - v; for (int k = 0; k < 3; k++) to.Add(P[a + k] * w + P[b + k] * u + P[c + k] * v); }
            }
        }

        static double Differ(double mine, double theirs, double most) { double d = mine - theirs; return double.IsNaN(d) ? 0 : Math.Max(-most, Math.Min(most, d)); }

        // how far a part with this box (in the game car's space) goes on this car
        static double[] Shift(double[] lo, double[] hi, Cloud d, Cloud m, out string where)
        {
            double cx = (lo[0] + hi[0]) / 2, cy = (lo[1] + hi[1]) / 2, wide = d.Hi[0];
            if (lo[2] > d.Hi[2] - 0.35)
            {
                where = "roof";
                // the roof's own height: the top of each 10 cm square of its middle, the median of them
                Func<Cloud, double, double> level = (c, mid) =>
                {
                    var top = new Dictionary<int, double>();
                    for (int i = 0; i < c.P.Length; i += 3)
                    {
                        double x = c.P[i], y = c.P[i + 1] - mid, z = c.P[i + 2], t; if (Math.Abs(x) > 0.6 || Math.Abs(y) > 0.8 || z > c.Hi[2] + 0.05) continue;
                        int k = (int)Math.Floor(x * 10) * 1000 + (int)Math.Floor(y * 10); if (!top.TryGetValue(k, out t) || z > t) top[k] = z;
                    }
                    var v = top.Values.ToList(); if (v.Count < 12) return double.NaN; v.Sort(); return v[v.Count / 2];
                };
                Func<Cloud, double> middle = c => { double a = c.At(1, 0.02, (x, y, z) => z > c.Hi[2] - 0.12 && Math.Abs(x) < 0.4), b = c.At(1, 0.98, (x, y, z) => z > c.Hi[2] - 0.12 && Math.Abs(x) < 0.4); return (a + b) / 2; };
                double now = middle(m), was = middle(d);
                return new[] { 0, Differ(now, was, 0.4), Differ(level(m, now), level(d, was), 0.5) };
            }
            bool front = cy > d.Hi[1] - 1.1, rear = cy < d.Lo[1] + 0.8;
            if (front || rear)
            {
                where = front ? "front" : "rear"; double s = front ? 1 : -1;
                Func<Cloud, double> end = c => c.At(1, front ? 0.998 : 0.002, (x, y, z) => Math.Abs(x) < 0.7 && z < c.Lo[2] + 0.55 * (c.Hi[2] - c.Lo[2]) && y * s > 0);
                Func<Cloud, double> under = c => { double e = end(c); return c.At(2, 0.01, (x, y, z) => Math.Abs(x) < 0.7 && (e - y) * s < 0.35 && (e - y) * s > -0.05); };
                return new[] { 0, Differ(end(m), end(d), 0.6), Differ(under(m), under(d), 0.25) };
            }
            where = "side";
            Func<Cloud, double> width = c => c.At(0, 0.98, (x, y, z) => y > Math.Max(lo[1], -0.9) && y < Math.Min(hi[1], 0.9) && z > c.Lo[2] && z < c.Lo[2] + 0.45);
            Func<Cloud, double> sill = c => { double w = width(c); return c.At(2, 0.02, (x, y, z) => y > -0.8 && y < 0.8 && Math.Abs(x) > w - 0.12); };
            return new[] { Math.Abs(cx) < 0.25 * wide ? 0 : Math.Sign(cx) * Differ(width(m), width(d), 0.25), 0, Differ(sill(m), sill(d), 0.25) };
        }

        /// <summary>The bones the garage's parts are to hang on, for a car made of `model` with `car` as its game car.</summary>
        public static List<PlacedBone> Make(string game, string data, Car car, byte[] record, Stock own, List<Bone> bones, List<Piece> model, Action<string> log)
        {
            Hang.Clear(); Tops.Clear(); var res = new List<PlacedBone>();
            var rec = new CarRecord(record); var r = rec.Image; ulong self = Hashes.Name64(car.Name);
            var at = rec.ElementsOf(PieceObject); if (at.Count == 0) return res;
            var p = new List<double>(); foreach (var g in own.Parts) if (g.Key.Lod == 0 && g.Value.Points != null) Surface(p, g.Value.Points, g.Value.Tris);
            var d = new Cloud(p); p = new List<double>(); foreach (Piece q in model) if (q.P != null && q.Role != "interior" && q.Role != "seats") Surface(p, q.P, q.T);
            var m = new Cloud(p); var by = new Dictionary<string, string>(); var said = new Dictionary<string, string>(); int hung = 0, unread = 0;
            var names = new Dictionary<uint, Bone>(); foreach (Bone b in bones) names[Gta5.Joaat(b.Name)] = b;
            var exe = new GameExe(Path.Combine(game, "game_scarlett_master.exe"), Path.Combine(data, "cache", "exe.json"));
            using (var f = new FileStream(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var a = new Rpf9(exe, f, 0); RpfEntry ge = a.Find("levels/americas/vehicles/" + car.Group); if (ge == null) return res;
                Rpf9 v = a.Nested(ge); var files = new Dictionary<ulong, RpfEntry>(); foreach (RpfEntry e in v.Entries) if (e.Rsc != null) files[e.Name] = e;
                var boxes = new Dictionary<ulong, double[][]>(); var corner = new Dictionary<ulong, double>();
                foreach (int o in at)
                {
                    uint name = BitConverter.ToUInt32(r, o + 8), bone = BitConverter.ToUInt32(r, o + 12); ulong asset = BitConverter.ToUInt64(r, o + 32); Bone host; RpfEntry e;
                    if (asset == self || !files.TryGetValue(asset, out e)) continue;
                    if (bone == 0) host = bones[0]; else if (!names.TryGetValue(bone, out host)) continue;
                    if (!(host.Parent < 0 || host.Name.StartsWith("wing_") || host.Name.StartsWith("bumper_"))) continue;      // (the rest hang on bones that move by themselves)
                    double[][] box;
                    if (!boxes.TryGetValue(asset, out box))
                    {
                        try
                        {
                            var x = new Res(v.Read(e), e.Virt); int dr = Zft.Drawable(x); double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 };
                            var high = new List<double>(); foreach (Geometry g in Zft.Geometries(x, dr)) { double[] q = Part.Read(x, g).Points; for (int i = 0; i + 2 < q.Length; i += 3) if (Math.Abs(q[i]) > 0.78 * d.Hi[0]) high.Add(q[i + 2]); for (int i = 0; i < q.Length; i++) { lo[i % 3] = Math.Min(lo[i % 3], q[i]); hi[i % 3] = Math.Max(hi[i % 3], q[i]); } }
                            box = lo[0] > hi[0] ? null : new[] { lo, hi }; if (high.Count >= 12) { high.Sort(); corner[asset] = high[(int)((high.Count - 1) * 0.98)]; }
                        }
                        catch (Exception) { box = null; }
                        boxes[asset] = box;
                    }
                    if (box == null) { unread++; continue; }
                    string where; double[] L = (double[])box[0].Clone(), H = (double[])box[1].Clone();
                    if (host.Parent >= 0) for (int k = 0; k < 3; k++) { L[k] += host.Pos[k]; H[k] += host.Pos[k]; }
                    double[] s = Shift(L, H, d, m, out where); for (int k = 0; k < 3; k++) s[k] = Math.Round(s[k], 2);
                    double tall, was; if (corner.TryGetValue(asset, out tall))
                        foreach (string end in new[] { "bumper_f", "bumper_r" })
                            if (rec.Names(o + 16).Contains(Gta5.Joaat(end)))
                            {
                                tall += s[2] + (host.Parent >= 0 ? host.Pos[2] : 0); if (!Tops.TryGetValue(end, out was) || tall < was) Tops[end] = tall; break;
                            }
                    if (s[0] == 0 && s[1] == 0 && s[2] == 0) continue;
                    string key = host.Name + " " + s[0] + " " + s[1] + " " + s[2], n;
                    if (!by.TryGetValue(key, out n))
                    {
                        by[key] = n = "mod_fit_" + (by.Count + 1).ToString("00");
                        res.Add(new PlacedBone { Name = n, Parent = host.Name, Pos = new[] { host.Pos[0] + s[0], host.Pos[1] + s[1], host.Pos[2] + s[2] }, Rot = host.Rot });
                    }
                    Hang[name] = Gta5.Joaat(n); hung++; said[where + string.Format(" {0:0.00} {1:0.00} {2:0.00}", s[0], s[1], s[2])] = "";
                }
            }
            log("garage parts moved to this car: " + hung + " on " + res.Count + " bones (" + string.Join("; ", said.Keys) + ")" + (unread > 0 ? ", " + unread + " not read" : ""));
            return res;
        }

        /// <summary>Into the car's record: the bones, and out of every other kind of part the game car's bonnet, which some bring along.</summary>
        public static int Apply(CarRecord rec)
        {
            byte[] r = rec.Image; int n = 0; uint bonnet = Gta5.Joaat("bonnet_mesh"); var lids = new HashSet<uint>();
            foreach (int o in rec.ElementsOf(PieceObject))
            {
                uint name = BitConverter.ToUInt32(r, o + 8), to;
                if (Hang.TryGetValue(name, out to)) { Buffer.BlockCopy(BitConverter.GetBytes(to), 0, r, o + 12, 4); n++; }
                if (rec.Names(o + 16).Contains(bonnet)) lids.Add(name);
            }
            foreach (int o in rec.ElementsOf(CarRecord.Part))
            {
                int at; List<uint> l = rec.Names(o + 32, out at); var keep = l.Where(x => !lids.Contains(x)).ToList();
                if (keep.Count == l.Count || keep.Count == 0) continue;        // (a bonnet on its own is the garage's bonnet choice)
                for (int i = 0; i < keep.Count; i++) Buffer.BlockCopy(BitConverter.GetBytes(keep[i]), 0, r, at + i * 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(keep.Count), 0, r, o + 32, 4);
            }
            return n;
        }
    }
}
