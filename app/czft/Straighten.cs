// Straighten.cs: what differs from one model's maker to another's is put the one way the rest of the program expects,
// told by place and shape: a cabin made for driving on the right is turned over to the left, window glass drawn with a
// lamp's picture is glass again, a rear door that is the tailgate is the tailgate, and the lamps of the two sides,
// being one shape mirrored, are told alike.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class Straighten
    {
        static string Head(Piece p) { return LampWords.Head(p); }

        static double Area(Piece p, int t)
        {
            int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3;
            double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; return Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
        }

        static double[] Mid(Piece p, int t)
        {
            var m = new double[3]; for (int c = 0; c < 3; c++) for (int a = 0; a < 3; a++) m[a] += p.P[p.T[t + c] * 3 + a] / 3; return m;
        }

        static long Key(double x, double y, double z, double cell, int dx = 0, int dy = 0, int dz = 0)
        {
            return ((long)(Math.Floor(x / cell) + dx + 100000) << 42) | ((long)(Math.Floor(y / cell) + dy + 100000) << 21) | (long)(Math.Floor(z / cell) + dz + 100000);
        }

        static Box3 BoxOf(Piece p) { var b = new Box3(); for (int i = 0; i < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]); return b; }

        /// <summary>Makers hang things on whatever bone is free: what is named to a door or its window but stands across the
        /// car, on its other side or beyond the axles does not move with that door.</summary>
        public static void Strays(List<Piece> pieces, double frontY, double rearY, Action<string> log)
        {
            int n = 0; double half = 0; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i < p.P.Length; i += 3) half = Math.Max(half, Math.Abs(p.P[i]));
            foreach (Piece p in pieces)
            {
                Match m = Regex.Match(p.Rigid ?? "", "^bone:(?:door_([dp])side_[fr]|window_([lr])[fr])$"); if (!m.Success || p.Verts == 0) continue;
                bool left = m.Groups[1].Value == "d" || m.Groups[2].Value == "l"; Box3 b = BoxOf(p); double cx = (b.Lo[0] + b.Hi[0]) / 2, cy = (b.Lo[1] + b.Hi[1]) / 2;
                bool tail = b.Hi[1] < rearY - 0.25 && b.Hi[1] - b.Lo[1] < 0.8 * (b.Hi[0] - b.Lo[0]);     // (a tailgate named as a rear door: Tailgate)
                if (tail && m.Groups[1].Success) continue;
                if ((left ? -cx : cx) > 0.3 * half && cy < frontY + 0.1 && cy > rearY - 0.35 && (left ? b.Hi[0] < 0.3 * half : b.Lo[0] > -0.3 * half)) continue;
                p.Rigid = null; if (p.Role == "paintdoor") p.Role = "paint"; else if (p.Role == "doorinner") p.Role = "interior"; n++;
            }
            if (n > 0) log("named to a door they are nowhere near: " + n + " pieces go with the body");
        }

        /// <summary>A file that says only "door" is told which one by its place; and a rear door with no painted skin is no door (the
        /// quarter window of a two-door car, named after the bone of a rear window).</summary>
        public static void Doors(List<Piece> pieces, Action<string> log)
        {
            var plain = pieces.Where(p => p.Rigid == "door" && p.Verts > 0).ToList(); int named = 0;
            foreach (Piece p in pieces) if (p.Rigid == "boot" || p.Rigid == "bonnet") p.Rigid = "bone:" + p.Rigid;
            foreach (int side in new[] { -1, 1 })
            {
                var here = plain.Where(p => { Box3 b = BoxOf(p); return ((b.Lo[0] + b.Hi[0]) < 0 ? -1 : 1) == side; }).ToList(); Func<Piece, double> mid = p => { Box3 b = BoxOf(p); return (b.Lo[1] + b.Hi[1]) / 2; };
                var skins = here.Where(p => { Box3 b = BoxOf(p); return (p.Role == "paintdoor" || p.Role == "paint") && b.Hi[1] - b.Lo[1] > 0.5 && b.Hi[2] - b.Lo[2] > 0.35; }).Select(mid).OrderByDescending(y => y).ToList(); if (skins.Count == 0) continue;
                double front = skins[0], rear = skins.Last(); bool two = front - rear > 0.5;
                foreach (Piece p in here)
                {
                    // (a car with one door a side: what is named the rear window is the body's)
                    if (!two && p.Role == "glass" && Regex.IsMatch(p.Name ?? "", "^window_[lr]r", RegexOptions.IgnoreCase)) { p.Rigid = null; continue; }
                    bool back = two && Math.Abs(mid(p) - rear) < Math.Abs(mid(p) - front); string which = (back ? "r" : "f"); named++;
                    p.Rigid = p.Role == "glass" ? "bone:window_" + (side < 0 ? "l" : "r") + which : "bone:door_" + (side < 0 ? "dside_" : "pside_") + which;
                }
            }
            if (named > 0) log("doors told by their place: " + named + " pieces");
            foreach (string s in new[] { "d", "p" })
            {
                var rx = new Regex("^bone:(door_" + s + "side_r|window_" + (s == "d" ? "l" : "r") + "r)$"); var of = pieces.Where(p => rx.IsMatch(p.Rigid ?? "")).ToList(); if (of.Count == 0) continue;
                if (of.Any(p => { Box3 b = BoxOf(p); return p.Verts > 0 && p.Role != "glass" && b.Hi[1] - b.Lo[1] > 0.45 && b.Hi[2] - b.Lo[2] > 0.4 && (p.Role == "paint" || p.Role == "paintdoor"); })) continue;
                foreach (Piece p in of) { p.Rigid = null; if (p.Role == "paintdoor") p.Role = "paint"; else if (p.Role == "doorinner") p.Role = "interior"; }
                log("a rear door with no skin: its " + of.Count + " pieces go with the body");
            }
        }

        /// <summary>What a lamp and a window are drawn with, where the maker used another kind of material for it. Told by how
        /// see-through its picture is: a sheet that lets light through is glass; a sheet all but empty over a lamp is the glow
        /// painted round it, not its face.</summary>
        public static void Sheets(List<Piece> pieces, CarModel model, Action<string> log)
        {
            Func<Piece, double> clear = p => { double[] c; return p.UV != null && model.Pictures != null && model.Pictures.ContainsKey(p.Texture ?? "") && model.LookOf(p, out c) ? c[3] : 0; };
            double y0 = 1e9, y1 = -1e9; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 1; i < p.P.Length; i += 3) { y0 = Math.Min(y0, p.P[i]); y1 = Math.Max(y1, p.P[i]); }
            // window glass drawn with the shader of the lit dials
            var glass = pieces.Where(p => p.Role == "glass" && p.Verts > 0).Select(BoxOf).ToList(); int sheets = 0, layers = 0, halos = 0, covers = 0;
            foreach (Piece p in pieces.Where(q => q.Material == "vehicle_dash_emissive" && q.Bone != "dials" && q.Verts > 0 && (q.Role == "trim" || q.Role == "interior" || q.Role == "doorinner" || q.Role == "seats")).ToList())
            {
                if (clear(p) < 0.4) continue; Box3 b = BoxOf(p);
                if (glass.Any(g => Enumerable.Range(0, 3).All(a => Math.Abs(g.Lo[a] - b.Lo[a]) < 0.015 && Math.Abs(g.Hi[a] - b.Hi[a]) < 0.015))) { pieces.Remove(p); layers++; continue; }
                p.Role = "glass"; p.Name = Regex.Replace(p.Name ?? "", @"\.out$", ""); sheets++;
            }
            // lamps: the glow round them, and glass drawn as a sticker
            foreach (var lamp in pieces.Where(p => p.Verts > 0 && Lamps.Kind(Head(p)) != null).GroupBy(p => Head(p)).ToList())
            {
                var faces = lamp.Where(p => p.Role == "lightinner" || p.Role == "emissive").ToList();
                if (faces.Any(p => clear(p) < 0.7)) foreach (Piece p in faces) if (clear(p) > 0.85) { pieces.Remove(p); halos++; }
                if (faces.Count == 0 || lamp.Any(p => p.Role == "lens")) continue;
                foreach (Piece p in lamp.Where(q => q.Role == "decal"))
                {
                    double c = clear(p); Box3 b = BoxOf(p); double cy = (b.Lo[1] + b.Hi[1]) / 2;
                    if (c < 0.04 || c > 0.7 || Math.Abs(cy - (y0 + y1) / 2) < 0.27 * (y1 - y0)) continue;
                    p.Role = "lens"; covers++;
                }
            }
            if (sheets + layers + halos + covers > 0) log(string.Format("told by how see-through they are: {0} sheets are glass, {1} second layers of a window, {2} glows round a lamp left out, {3} lamp glasses drawn as stickers", sheets, layers, halos, covers));
        }

        /// <summary>Lamp glass as large as a window, with nothing under it that glows, is a window.</summary>
        public static void Panes(List<Piece> pieces, Action<string> log)
        {
            const double Cell = 0.08; var glow = new HashSet<long>();
            foreach (Piece p in pieces) if (p.Role == "lightinner" || p.Role == "emissive")
                for (int t = 0; t + 2 < p.T.Length; t += 3) { double[] m = Mid(p, t); glow.Add(Key(m[0], m[1], m[2], Cell)); }
            foreach (Piece p in pieces.Where(q => q.Role == "lens" && q.Tris > 0 && Lamps.Kind(Head(q)) == null).ToList())
            {
                List<Box3> boxes; int[] of = PanelCut.Shells(p, out boxes); var area = new double[boxes.Count]; var lit = new double[boxes.Count];
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    double a = Area(p, t); double[] m = Mid(p, t); int n = of[t / 3]; area[n] += a; bool near = false;
                    for (int i = -1; i <= 1 && !near; i++) for (int j = -1; j <= 1 && !near; j++) for (int k = -1; k <= 1 && !near; k++) near = glow.Contains(Key(m[0], m[1], m[2], Cell, i, j, k));
                    if (near) lit[n] += a;
                }
                bool window = Regex.IsMatch((p.Rigid ?? "") + " " + (p.Bone ?? "") + " " + Head(p), "window|windscreen", RegexOptions.IgnoreCase);
                var pane = area.Select((a, n) => a > (window ? 0.02 : 0.08) && lit[n] < 0.25 * a).ToArray();
                if (!pane.Any(x => x)) continue;
                if (window || pane.All(x => x)) { p.Role = "glass"; log("lamp glass that is a window: " + p.Name); continue; }
                Piece q1 = SeatFit.Pick(p, t => pane[of[t / 3]]), rest = SeatFit.Pick(p, t => !pane[of[t / 3]]);
                q1.Role = "glass"; pieces.Remove(p); pieces.Add(q1); if (rest != null) pieces.Add(rest);
                log("lamp glass that is a window: " + q1.Tris + " triangles of " + p.Name);
            }
        }

        /// <summary>A "rear door" that lies across the car's tail is its tailgate.</summary>
        public static void Tailgate(List<Piece> pieces, double rearY, Action<string> log)
        {
            foreach (string door in new[] { "door_dside_r", "door_pside_r" })
            {
                var mine = pieces.Where(p => p.Rigid == "bone:" + door && p.Verts > 0).ToList(); if (mine.Count == 0) continue;
                var b = new Box3(); foreach (Piece p in mine) for (int i = 0; i < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]);
                if (b.Hi[1] > rearY - 0.25 || b.Hi[1] - b.Lo[1] > 0.8 * (b.Hi[0] - b.Lo[0])) continue;
                foreach (Piece p in mine) p.Rigid = "bone:boot";
                log(door + " lies across the tail: it is the tailgate (" + mine.Count + " pieces)");
            }
        }

        static readonly Regex LampBone = new Regex(@"^(?:(headlight)|(taillight|brakelight)|(reversinglight)|(indicator))_([lr])([fr]?)$");

        class Tri { public Piece P; public int T, Kind, Side; public double Area; public double[] M; public bool Front; }

        static readonly string[] Words = { "headlight", "taillight", "reversinglight", "indicator" };

        /// <summary>The lamps of the left and the right are one shape mirrored: where the two sides were told apart, the
        /// side with more kinds of lamp in it is believed, and each triangle of the other is what its twin is.</summary>
        public static void Twins(List<Piece> pieces, CarModel model, Action<string> log)
        {
            var all = new List<Tri>();
            foreach (Piece p in pieces)
            {
                if ((p.Role != "lightinner" && p.Role != "emissive") || (p.Name ?? "").Contains(".@side.")) continue;
                Match m = LampBone.Match(Head(p)); if (!m.Success) continue;
                int kind = m.Groups[1].Success ? 0 : m.Groups[2].Success ? 1 : m.Groups[3].Success ? 2 : 3; bool front = kind == 0 || (kind == 3 && m.Groups[6].Value == "f");
                for (int t = 0; t + 2 < p.T.Length; t += 3) all.Add(new Tri { P = p, T = t, Kind = kind, Side = m.Groups[5].Value == "l" ? 0 : 1, Area = Area(p, t), M = Mid(p, t), Front = front });
            }
            foreach (bool front in new[] { true, false })
            {
                var end = all.Where(t => t.Front == front).ToList(); var side = new[] { end.Where(t => t.Side == 0).ToList(), end.Where(t => t.Side == 1).ToList() };
                if (side[0].Count == 0 || side[1].Count == 0) continue;
                const double Cell = 0.03; var grid = new Dictionary<long, List<Tri>>[2];
                for (int s = 0; s < 2; s++)
                {
                    grid[s] = new Dictionary<long, List<Tri>>();
                    foreach (Tri t in side[s]) { List<Tri> l; long k = Key(Math.Abs(t.M[0]), t.M[1], t.M[2], Cell); if (!grid[s].TryGetValue(k, out l)) grid[s][k] = l = new List<Tri>(); l.Add(t); }
                }
                Func<Tri, Tri> twin = t =>
                {
                    Tri best = null; double least = Cell * Cell; List<Tri> l;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                        if (grid[1 - t.Side].TryGetValue(Key(Math.Abs(t.M[0]), t.M[1], t.M[2], Cell, i, j, k), out l))
                            foreach (Tri o in l) { double x = Math.Abs(o.M[0]) - Math.Abs(t.M[0]), y = o.M[1] - t.M[1], z = o.M[2] - t.M[2], d = x * x + y * y + z * z + (o.P.Texture == t.P.Texture ? 0 : 1e-4); if (d < least) { least = d; best = o; } }
                    return best;
                };
                var pairs = new[] { side[0].Select(twin).ToArray(), side[1].Select(twin).ToArray() };
                double area = 0, met = 0, differ = 0;
                for (int s = 0; s < 2; s++) for (int i = 0; i < side[s].Count; i++) { double a = side[s][i].Area; area += a; if (pairs[s][i] == null) continue; met += a; if (pairs[s][i].Kind != side[s][i].Kind) differ += a; }
                if (area <= 0 || met < 0.6 * area || differ < 0.12 * met) continue;
                // the side to believe: more kinds, each with a share worth the name; then the more evenly shared
                Func<int, double> worth = s =>
                {
                    double sum = side[s].Sum(t => t.Area), v = 0; if (sum <= 0) return 0;
                    foreach (var g in side[s].GroupBy(t => t.Kind)) { double h = g.Sum(t => t.Area) / sum; if (h > 0.02) v += 1 - 0.1 * Math.Abs(h - 1.0 / 3); } return v;
                };
                int good = worth(0) >= worth(1) ? 0 : 1, bad = 1 - good; var to = new Dictionary<Piece, Dictionary<int, int>>(); int moved = 0;
                for (int i = 0; i < side[bad].Count; i++)
                {
                    Tri t = side[bad][i], o = pairs[bad][i]; if (o == null || o.Kind == t.Kind) continue;
                    Dictionary<int, int> d; if (!to.TryGetValue(t.P, out d)) to[t.P] = d = new Dictionary<int, int>(); d[t.T] = o.Kind; moved++;
                }
                foreach (var kv in to)
                {
                    Piece p = kv.Key; double[] c; bool red = false, amber = false;
                    if (model.LookOf(p, out c)) { red = c[0] > 0.3 && c[0] > 2.2 * c[1] && c[0] > 2.2 * c[2]; amber = !red && c[0] > 0.5 && c[1] > 0.25 * c[0] && c[1] < 0.8 * c[0] && c[2] < 0.45 * c[1]; }
                    if (red || amber) continue;                 // (its colour says what it is)
                    string rest = Head(p).Length < p.Name.Length ? p.Name.Substring(Head(p).Length) : "";
                    foreach (int k in kv.Value.Values.Distinct().ToList())
                    {
                        int want = k; Piece q = SeatFit.Pick(p, t => { int v; return kv.Value.TryGetValue(t, out v) && v == want; }); if (q == null) continue;
                        q.Name = Words[k] + "_" + (bad == 0 ? "l" : "r") + (k == 3 ? front ? "f" : "r" : "") + rest; pieces.Add(q);
                    }
                    Piece left = SeatFit.Pick(p, t => !kv.Value.ContainsKey(t)); pieces.Remove(p); if (left != null) pieces.Add(left);
                }
                log(string.Format("lamps at the {0}: {1:0}% told apart from their twins; {2} triangles of the {3} side now go by the other", front ? "front" : "rear", 100 * differ / met, moved, bad == 0 ? "left" : "right"));
            }
        }

        /// <summary>A cabin made for a driver on the right, turned over: every separate part of it between the doors goes to
        /// its place on the other side. A part that is its own mirror image (the wheel, a screen, a dial) is moved and not
        /// mirrored, so what is written on it still reads.</summary>
        public static void Swap(List<Piece> pieces, double[] wheel, Action<string> log)
        {
            double half = 0; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i < p.P.Length; i += 3) half = Math.Max(half, Math.Abs(p.P[i]));
            if (half < 0.5) half = 1.0;
            int mirrored = 0, shifted = 0;
            foreach (Piece p in pieces)
            {
                if (p.Role == "paint" || p.Role == "paintdoor" || p.Role == "glass" || p.Role == "wheel" || p.Role == "drop" || p.Role == "doorinner" || p.Tris == 0 || Lamps.BoneOf(p) != null) continue;
                string r = p.Rigid ?? ""; if (Regex.IsMatch(r, "door|boot|bonnet|window")) continue;
                List<Box3> boxes; int[] of = PanelCut.Shells(p, out boxes); var how = new int[boxes.Count];
                var own = new List<int>[boxes.Count]; var seen = new int[p.Verts]; for (int i = 0; i < seen.Length; i++) seen[i] = -1;
                for (int t = 0; t < p.T.Length; t++) { int v = p.T[t], n = of[t / 3]; if (seen[v] >= 0) continue; seen[v] = n; if (own[n] == null) own[n] = new List<int>(); own[n].Add(v); }
                for (int n = 0; n < how.Length; n++)
                {
                    Box3 b = boxes[n]; double cx = (b.Lo[0] + b.Hi[0]) / 2, wide = b.Hi[0] - b.Lo[0];
                    if (b.Lo[0] < -half + 0.02 || b.Hi[0] > half - 0.02 || b.Hi[1] > wheel[1] + 0.95 || b.Lo[1] < wheel[1] - 3.2 || b.Lo[2] < wheel[2] - 1.0 || b.Hi[2] > wheel[2] + 0.75) continue;
                    if (Math.Abs(cx) > 0.62 && wide < 0.35) continue;           // (what lines the doors and pillars has its twin)
                    how[n] = wide < 0.5 && Even(p, own[n], cx) ? 2 : 1;
                }
                if (how.All(h => h == 0)) continue;
                for (int v = 0; v < seen.Length; v++)
                {
                    if (seen[v] < 0 || how[seen[v]] == 0) continue;
                    if (how[seen[v]] == 2) { p.P[v * 3] -= boxes[seen[v]].Lo[0] + boxes[seen[v]].Hi[0]; continue; }
                    p.P[v * 3] = -p.P[v * 3]; if (p.N != null) p.N[v * 3] = -p.N[v * 3];
                }
                for (int t = 0; t + 2 < p.T.Length; t += 3) if (how[of[t / 3]] == 1) { int k = p.T[t + 1]; p.T[t + 1] = p.T[t + 2]; p.T[t + 2] = k; }
                mirrored += how.Count(h => h == 1); shifted += how.Count(h => h == 2);
                if (r.EndsWith("_lf")) p.Rigid = r.Substring(0, r.Length - 3) + "_rf"; else if (r.EndsWith("_rf")) p.Rigid = r.Substring(0, r.Length - 3) + "_lf";
            }
            log(string.Format("the model is driven from the right: its cabin is turned over to the left ({0} parts mirrored, {1} moved across)", mirrored, shifted));
        }

        // is this shell its own mirror image about the plane x = cx?
        static bool Even(Piece p, List<int> own, double cx)
        {
            if (own == null || own.Count < 4) return false;
            const double Cell = 0.008; var at = new HashSet<long>(); foreach (int v in own) at.Add(Key(p.P[v * 3], p.P[v * 3 + 1], p.P[v * 3 + 2], Cell));
            int step = Math.Max(1, own.Count / 300), n = 0, met = 0;
            for (int i = 0; i < own.Count; i += step)
            {
                int v = own[i]; n++; bool hit = false;
                for (int a = -1; a <= 1 && !hit; a++) for (int b = -1; b <= 1 && !hit; b++) for (int c = -1; c <= 1 && !hit; c++) hit = at.Contains(Key(2 * cx - p.P[v * 3], p.P[v * 3 + 1], p.P[v * 3 + 2], Cell, a, b, c));
                if (hit) met++;
            }
            return met >= 0.85 * n;
        }
    }
}
