// PanelCut.cs: a body drawn as one piece, taken apart into its panels. Many models that are not from a game keep the
// whole painted body in one object: its doors, bonnet and tailgate are shells of their own in it (no triangle joins them
// to the rest), and so are the handles, the panes and the frames in the pieces that hold those of both sides. Each shell
// with the shape and the place of a panel becomes a piece, which NameParts then names.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class PanelCut
    {
        // the shells of a piece: for each triangle the number of its shell, and each shell's box
        public static int[] Shells(Piece p, out List<Box3> boxes)
        {
            int nv = p.Verts, nt = p.T.Length / 3; var up = new int[nv]; var at = new Dictionary<Tuple<int, int, int>, int>();
            Func<int, int> root = i => { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; };
            for (int i = 0; i < nv; i++)
            {
                var k = Tuple.Create((int)Math.Round(p.P[i * 3] * 5000), (int)Math.Round(p.P[i * 3 + 1] * 5000), (int)Math.Round(p.P[i * 3 + 2] * 5000)); int o;
                if (at.TryGetValue(k, out o)) up[i] = o; else { at[k] = i; up[i] = i; }
            }
            for (int t = 0; t < nt; t++) { int a = root(p.T[t * 3]); up[root(p.T[t * 3 + 1])] = a; up[root(p.T[t * 3 + 2])] = root(a); }
            var number = new Dictionary<int, int>(); boxes = new List<Box3>(); var of = new int[nt];
            for (int t = 0; t < nt; t++)
            {
                int r = root(p.T[t * 3]), n; if (!number.TryGetValue(r, out n)) { number[r] = n = boxes.Count; boxes.Add(new Box3()); }
                of[t] = n; for (int c = 0; c < 3; c++) { int v = p.T[t * 3 + c] * 3; boxes[n].Add(p.P[v], p.P[v + 1], p.P[v + 2]); }
            }
            return of;
        }

        static Box3 BoxOf(Piece p) { var b = new Box3(); for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]); return b; }

        // p taken apart by the group of each shell (-1: stays); the pieces and their boxes are brought up to date
        static int Take(List<Piece> pieces, Dictionary<Piece, Box3> box, Piece p, int[] of, int[] group)
        {
            var made = new List<Piece>();
            foreach (int g in group.Distinct().ToList()) { int want = g; Piece q = SeatFit.Pick(p, t => group[of[t / 3]] == want); if (q != null) made.Add(q); }
            pieces.Remove(p); box.Remove(p); foreach (Piece q in made) { pieces.Add(q); box[q] = BoxOf(q); }
            return made.Count - 1;
        }

        /// <summary>the painted skin's own panels: side doors, bonnet, boot or tailgate, each a piece</summary>
        public static void Skins(List<Piece> pieces, Dictionary<Piece, Box3> box, double frontY, double rearY)
        {
            var paint = pieces.Where(p => p.Role == "paint" && p.Rigid == null && p.Tris > 0).ToList(); if (paint.Count == 0) return;
            double hw = paint.Max(p => Math.Max(-box[p].Lo[0], box[p].Hi[0])); int cut = 0;
            foreach (Piece p in paint)
            {
                List<Box3> b; int[] of = Shells(p, out b); if (b.Count < 2) continue;
                var tris = new int[b.Count]; foreach (int n in of) tris[n]++;
                var group = Enumerable.Repeat(-1, b.Count).ToArray();
                for (int n = 0; n < b.Count; n++)
                {
                    double dx = b[n].Hi[0] - b[n].Lo[0], dy = b[n].Hi[1] - b[n].Lo[1], dz = b[n].Hi[2] - b[n].Lo[2], cy = (b[n].Lo[1] + b[n].Hi[1]) / 2; if (tris[n] < 12) continue;
                    int side = b[n].Lo[0] > 0.3 * hw ? 1 : b[n].Hi[0] < -0.3 * hw ? 0 : -1;
                    bool door = side >= 0 && dx < 0.32 && dy >= 0.55 && dy <= 1.6 && dz > 0.5 && b[n].Hi[1] < frontY - 0.2 && b[n].Lo[1] > rearY - 0.12;
                    bool bonnet = side < 0 && dx > 1.2 * hw && cy > frontY - 0.45 && dy > 0.6 && dz < 0.45, boot = side < 0 && dx > 1.2 * hw && b[n].Hi[1] < rearY - 0.5 && dy < 0.45 && dz > 0.25;
                    if (door || bonnet || boot) group[n] = n;
                }
                if (group.All(g => g < 0) || group.All(g => g == 0)) continue;
                cut += Take(pieces, box, p, of, group);
            }
            if (cut > 0) Console.Error.WriteLine("panels taken out of a one-piece body: " + cut);
        }

        /// <summary>what is fitted to the side doors (panes, frames, handles, mirrors) out of pieces that hold it for both sides</summary>
        public static void Fittings(List<Piece> pieces, Dictionary<Piece, Box3> box, Dictionary<string, Box3> room, Dictionary<string, Box3> skin)
        {
            if (room.Count == 0) return; int cut = 0; var names = room.Keys.ToList();
            foreach (Piece p in pieces.Where(q => q.Rigid == null && q.Role != "seats" && q.Role != "wheel" && q.Tris > 0 && Lamps.BoneOf(q) == null).ToList())
            {
                Func<Box3, string, bool> within = (b, name) => { Box3 e = room[name]; for (int a = 0; a < 3; a++) if (b.Lo[a] < e.Lo[a] - 0.04 || b.Hi[a] > e.Hi[a] + 0.04) return false; return OnDoor(b, skin[name], false); };
                if (names.Any(n => within(box[p], n)) || !names.Any(n => { Box3 e = room[n], b = box[p]; for (int a = 0; a < 3; a++) if (b.Hi[a] < e.Lo[a] || b.Lo[a] > e.Hi[a]) return false; return true; })) continue;
                List<Box3> s; int[] of = Shells(p, out s); if (s.Count < 2) continue;
                var group = new int[s.Count];
                for (int n = 0; n < s.Count; n++) group[n] = names.FindIndex(name => within(s[n], name));
                if (group.All(g => g < 0)) continue;
                // (the dash, the pillars and the floor reach into a door's room with their ends: only what is mostly fittings is cut)
                if ((p.Role == "interior" || p.Role == "trim" && !Outer(p, of, s, group)) && group.Count(g => g >= 0) < 0.5 * group.Length) continue;
                cut += Take(pieces, box, p, of, group);
            }
            if (cut > 0) Console.Error.WriteLine("fittings of the doors taken out of shared pieces: " + cut);
        }

        // Does a thing in a door's room belong to the door? What reaches far into the cabin does only when it is long along
        // the car (a door card, an arm rest: the end of the dash and its dials are short), and what lies wholly at the door's
        // foot or under it is a side step. A whole piece of the model (whole) is taken for the dash's only at the door's front
        // end and far inside: an arm rest or a handle that is a piece of its own reaches as far.
        public static bool OnDoor(Box3 b, Box3 door, bool whole)
        {
            bool left = door.Lo[0] + door.Hi[0] < 0; double deep = left ? b.Hi[0] - door.Hi[0] : door.Lo[0] - b.Lo[0];
            if (b.Hi[2] < door.Lo[2] + 0.02) return false;
            if (whole) return deep < 0.2 || (b.Lo[1] + b.Hi[1]) / 2 < door.Hi[1] - 0.35 * (door.Hi[1] - door.Lo[1]) || b.Hi[1] - b.Lo[1] > 0.4 * (door.Hi[1] - door.Lo[1]);
            return deep < 0.06 || b.Hi[1] - b.Lo[1] > 0.4 * (door.Hi[1] - door.Lo[1]);
        }

        /// <summary>a bonnet, boot or door drawn as one bare skin gets an inner side: opened, it was not there from below (the
        /// game draws a face from its front only)</summary>
        public static void Undersides(List<Piece> pieces)
        {
            int made = 0;
            foreach (var g in pieces.Where(p => p.Rigid != null && p.Tris > 0 && p.Role != "glass" && Regex.IsMatch(p.Rigid.Replace("bone:", ""), "^(bonnet|boot|door_[dp]side_[fr])$")).GroupBy(p => p.Rigid.Replace("bone:", "")).ToList())
            {
                double sx = g.Key.StartsWith("door") ? g.Key.Contains("pside") ? 1 : -1 : 0, sy = g.Key == "boot" ? -0.8 : 0, sz = g.Key == "bonnet" ? 1 : g.Key == "boot" ? 0.6 : 0, outer = 0, inner = 0;
                foreach (Piece p in g) for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                    double d = (uy * vz - uz * vy) * sx + (uz * vx - ux * vz) * sy + (ux * vy - uy * vx) * sz; if (d > 0) outer += d; else inner -= d;
                }
                if (outer <= 0 || inner > 0.35 * outer) continue;
                foreach (Piece p in g.Where(q => (q.Role == "paint" || q.Role == "paintdoor") && q.N != null).ToList())
                {
                    var q2 = new Piece { Name = "underside." + p.Name, Material = p.Material, Texture = "", Bone = p.Bone, Role = "trim", Rigid = p.Rigid, P = (double[])p.P.Clone(), N = (double[])p.N.Clone(), UV = new double[p.Verts * 2], T = (int[])p.T.Clone() };
                    for (int i = 0; i < q2.P.Length; i++) { q2.P[i] -= 0.005 * p.N[i]; q2.N[i] = -p.N[i]; }
                    for (int t = 0; t + 2 < q2.T.Length; t += 3) { int x = q2.T[t + 1]; q2.T[t + 1] = q2.T[t + 2]; q2.T[t + 2] = x; }
                    pieces.Add(q2); made++;
                }
            }
            if (made > 0) Console.Error.WriteLine("inner sides made for bare panels: " + made);
        }

        /// <summary>the model's own number plate at one end, when no name tells it: a flat, light, filled oblong of a plate's
        /// size on the middle line, facing out. It is taken off (the game hangs its own there, and covered half of it) and its
        /// centre given; null when there is none</summary>
        public static double[] Plate(List<Piece> pieces, CarModel model, bool front, double axleY, bool holder = false)
        {
            var of = new Dictionary<Piece, int[]>(); var boxes = new Dictionary<Piece, List<Box3>>(); Piece own = null; int best = -1; double far = 0;
            double way = front ? 1 : -1;
            foreach (Piece p in pieces.Where(q => q.Tris > 0 && (q.Role == "trim" || q.Role == "decal" || q.Role == "chrome" || q.Role == "interior" || q.Role == "paint")))
            {
                bool there = false; for (int i = 0; i < p.Verts && !there; i++) there = (p.P[i * 3 + 1] - axleY) * way > 0.25; if (!there) continue;
                List<Box3> b; int[] s = Shells(p, out b); of[p] = s; boxes[p] = b;
                if (p.Role == "paint") continue;
                var filled = new double[b.Count]; for (int t = 0; t < s.Length; t++)
                {
                    int a = p.T[t * 3] * 3, d = p.T[t * 3 + 1] * 3, c = p.T[t * 3 + 2] * 3;
                    double f = ((p.P[d + 2] - p.P[a + 2]) * (p.P[c] - p.P[a]) - (p.P[d] - p.P[a]) * (p.P[c + 2] - p.P[a + 2])) / 2 * way; if (f > 0) filled[s[t]] += f;
                }
                for (int k = 0; k < b.Count; k++)
                {
                    double w = b[k].Hi[0] - b[k].Lo[0], deep = b[k].Hi[1] - b[k].Lo[1], h = b[k].Hi[2] - b[k].Lo[2], mid = (b[k].Hi[0] + b[k].Lo[0]) / 2, y = (b[k].Hi[1] + b[k].Lo[1]) / 2;
                    if (w < 0.24 || w > 0.58 || h < 0.085 || h > 0.36 || w / h < 1.25 || w / h > 5.4 || deep > 0.35 * h + 0.03 || Math.Abs(mid) > 0.12 || (y - axleY) * way < 0.3) continue;
                    if (filled[k] < 0.85 * w * h || filled[k] > 2.2 * w * h) continue;
                    int want = k; Piece one = SeatFit.Pick(p, t => s[t / 3] == want); double[] look; if (one == null || !model.LookOf(one, out look) || !holder && Math.Max(look[0], Math.Max(look[1], look[2])) < 0.28) continue;
                    if (holder && (deep > 0.06 || w / h < 1.8 || w < 0.28 || filled[k] > 1.3 * w * h || Math.Abs(SelfCheck.PlateGap(pieces, new[] { mid, (front ? b[k].Hi[1] : b[k].Lo[1]) + 0.008 * way, (b[k].Lo[2] + b[k].Hi[2]) / 2 }, front)) > 0.03)) continue;
                    if (own == null || y * way > far) { own = p; best = k; far = y * way; }
                }
            }
            if (own == null) return null;
            Box3 at = boxes[own][best]; var centre = new[] { (at.Lo[0] + at.Hi[0]) / 2, front ? at.Hi[1] : at.Lo[1], (at.Lo[2] + at.Hi[2]) / 2 };
            if (holder) { centre[1] += 0.008 * way; if (Math.Abs(centre[0]) < 0.03) centre[0] = 0; return centre; }        // (a dark, empty plate stays: the game's plate hangs on it)
            // (its figures, frame and screws, drawn apart on it, go with it)
            foreach (Piece p in boxes.Keys.Where(q => q.Role != "paint").ToList())
            {
                int[] s = of[p]; List<Box3> b = boxes[p];
                var on = b.Select(x => Enumerable.Range(0, 3).All(k => x.Lo[k] > at.Lo[k] - (k == 1 ? 0.02 : 0.012) && x.Hi[k] < at.Hi[k] + (k == 1 ? 0.02 : 0.012))).ToArray(); if (!on.Any(x => x)) continue;
                Piece rest = on.All(x => x) ? null : SeatFit.Pick(p, t => !on[s[t / 3]]); pieces.Remove(p); if (rest != null) pieces.Add(rest);
            }
            return centre;
        }

        /// <summary>where the game's plate goes on a model with none of its own: a flat enough place of the model's own end, on
        /// the middle line if it has one, else beside it (a spare wheel in the middle), about as high as the game car's.
        /// The game car's own place is another car's: the plate stood off the body or sank in it</summary>
        public static double[] PlateSpot(List<Piece> pieces, double[] stock, bool front, double axleY)
        {
            const double cell = 0.025; const int nx = 72, nz = 72; double way = front ? 1 : -1, x0 = -0.9, z0 = stock[2] - 0.9; var out1 = new double[nx, nz];
            for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) out1[i, k] = double.MinValue;
            foreach (Piece p in pieces.Where(q => q.Role != "decal" && q.Role != "glass" && q.Role != "lens")) for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ya = p.P[a + 1] * way, yb = p.P[b + 1] * way, yc = p.P[c + 1] * way; if (Math.Max(ya, Math.Max(yb, yc)) < axleY * way + 0.25) continue;
                double ax = p.P[a], az = p.P[a + 2], bx = p.P[b], bz = p.P[b + 2], cx = p.P[c], cz = p.P[c + 2], d = (bx - ax) * (cz - az) - (cx - ax) * (bz - az); if (Math.Abs(d) < 1e-9) continue;
                int i0 = Math.Max(0, (int)((Math.Min(ax, Math.Min(bx, cx)) - x0) / cell)), i1 = Math.Min(nx - 1, (int)((Math.Max(ax, Math.Max(bx, cx)) - x0) / cell)), k0 = Math.Max(0, (int)((Math.Min(az, Math.Min(bz, cz)) - z0) / cell)), k1 = Math.Min(nz - 1, (int)((Math.Max(az, Math.Max(bz, cz)) - z0) / cell));
                for (int i = i0; i <= i1; i++) for (int k = k0; k <= k1; k++)
                {
                    double x = x0 + (i + 0.5) * cell, z = z0 + (k + 0.5) * cell, u = ((x - ax) * (cz - az) - (cx - ax) * (z - az)) / d, v = ((bx - ax) * (z - az) - (x - ax) * (bz - az)) / d;
                    if (u < 0 || v < 0 || u + v > 1) continue; double y = ya + u * (yb - ya) + v * (yc - ya); if (y > out1[i, k]) out1[i, k] = y;
                }
            }
            double best = double.MaxValue; double[] at = null; double end = double.MinValue; foreach (double y in out1) end = Math.Max(end, y);
            for (int i = 6; i + 6 < nx; i++) for (int k = 3; k + 3 < nz; k++)
            {
                double hi = double.MinValue, lo = double.MaxValue, sum = 0; int open = 0; for (int a = -6; a <= 5; a++) for (int b = -3; b <= 2; b++) { double y = out1[i + a, k + b]; if (y == double.MinValue) { open++; continue; } hi = Math.Max(hi, y); lo = Math.Min(lo, y); sum += y; }
                if (open > 0 || hi - lo > 0.09 || hi - sum / 72 > 0.035) continue;
                double x = x0 + i * cell, z = z0 + k * cell, cost = (hi - lo) * 12 + Math.Min(Math.Abs(x), 0.25 + Math.Abs(Math.Abs(x) - 0.45)) * 1.2 + Math.Abs(z - stock[2]) * 1.0 + Math.Max(0, end - hi - 0.25) * 1.5; if (cost >= best) continue;
                best = cost; at = new[] { Math.Abs(x) < 0.03 ? 0 : x, (hi + 0.008) * way, z };
            }
            return at;
        }

        /// <summary>a steering wheel drawn in one piece with the cabin, taken out as a piece of its own (whether it is a wheel is told by the caller)</summary>
        public static void Wheel(List<Piece> pieces, Dictionary<Piece, Box3> box, double[] seat)
        {
            foreach (Piece p in pieces.Where(q => q.Rigid == null && (q.Role == "interior" || q.Role == "trim" || q.Role == "seats") && q.Tris > 0 && box[q].Hi[0] - box[q].Lo[0] > 0.6).ToList())
            {
                List<Box3> s; int[] of = Shells(p, out s); if (s.Count < 2) continue;
                var group = s.Select((b, n) =>
                {
                    double dx = b.Hi[0] - b.Lo[0], dy = b.Hi[1] - b.Lo[1], dz = b.Hi[2] - b.Lo[2], cx = (b.Lo[0] + b.Hi[0]) / 2, cy = (b.Lo[1] + b.Hi[1]) / 2, cz = (b.Lo[2] + b.Hi[2]) / 2;
                    return dx > 0.29 && dx < 0.47 && dz > 0.17 && dz < 0.47 && dy < 0.4 && Math.Abs(cx - seat[0]) < 0.2 && cy > seat[1] - 0.25 && cy < seat[1] + 1.0 && cz > seat[2] - 0.05 && cz < seat[2] + 0.65 ? n : -1;
                }).ToArray();
                if (group.All(g => g < 0)) continue;
                Take(pieces, box, p, of, group);
            }
        }

        // the shells that would go with the doors come in like pairs, one a side
        static bool Outer(Piece p, int[] of, List<Box3> s, int[] group)
        {
            double left = 0, right = 0;
            for (int n = 0; n < s.Count; n++) if (group[n] >= 0) { double size = (s[n].Hi[1] - s[n].Lo[1]) + (s[n].Hi[2] - s[n].Lo[2]); if (s[n].Lo[0] + s[n].Hi[0] < 0) left += size; else right += size; }
            return left > 0 && right > 0 && Math.Min(left, right) > 0.7 * Math.Max(left, right);
        }
    }
}
