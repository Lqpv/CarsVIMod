// ScratchCollision.cs: the car's own collision shapes and breakable windows, made from the model's geometry.
// What stock cars have per bone name is the pattern (shape kind, flags, margin, surface, corner count); the shapes come
// from the model, in the bone's own frame:
//   chassis         a coarse hull of the lower body, and the body as slices along the car, each a closed hull
//   chassis_dummy   one box as big as the car            chassis_lowlod  one hull round the whole car
//   panels          a hull of the pieces on the bone      door_droop_*    the small stock box at the hinge
//   wheels, discs   discs from the wheel's size           windows         the pane itself as an open sheet
//   inner parts     engine block, fuel tank ...: a box of the stock median size at the bone (no model has them)
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using M = Czft.ScratchMath;

namespace Czft
{
    class ScratchCollision
    {
        const uint Metal = 0x3056, Slab = 0x58bc, Rubber = 12667;
        static readonly string[] Panels = { "bonnet", "boot", "bumper_f", "bumper_r", "wing_lf", "wing_rf", "door_dside_f", "door_dside_r", "door_pside_f", "door_pside_r", "mirror_l", "mirror_r",
            "seat_base_lf", "seat_base_rf", "seat_back_lf", "seat_back_rf", "steeringwheel", "spoiler", "grill", "shifter_head" };
        static readonly string[] Inner = { "engineblock", "fuel_tank", "radiator", "cargo_volume", "steeringcolumn", "seat_base_lf", "seat_base_rf", "seat_back_lf", "seat_back_rf", "plate_f", "plate_r" };
        static readonly string[] Moving = { "door_", "bonnet", "boot", "window_", "mirror", "wheel", "steeringwheel" };

        public readonly List<ZwShape> Shapes = new List<ZwShape>();
        public readonly List<KeyValuePair<string, int>> Panes = new List<KeyValuePair<string, int>>();     // window bone, number of its shape
        readonly ScratchVocab V; readonly ScratchSkeleton S;

        static bool Starts(string s, string with) { return s.StartsWith(with, StringComparison.Ordinal); }

        static double[] Points(IEnumerable<Piece> ps, int step)
        {
            var res = new List<double>();
            foreach (Piece p in ps) for (int i = 0; i + 2 < p.P.Length; i += 3 * step) { res.Add(p.P[i]); res.Add(p.P[i + 1]); res.Add(p.P[i + 2]); }
            return res.ToArray();
        }
        static double[] Where(double[] P, Func<double, double, double, bool> keep)
        {
            var res = new List<double>(P.Length);
            for (int i = 0; i < P.Length; i += 3) if (keep(P[i], P[i + 1], P[i + 2])) { res.Add(P[i]); res.Add(P[i + 1]); res.Add(P[i + 2]); }
            return res.ToArray();
        }

        void Mesh(string bone, M.Hull h, double margin, ulong surface, int flags)
        {
            var P = new double[h.P.Length][];
            for (int i = 0; i < P.Length; i++) { double[] p = S.ToLocal(bone, h.P[i]); P[i] = new[] { M.F(p[0]), M.F(p[1]), M.F(p[2]) }; }
            Shapes.Add(new ZwShape { Bone = bone, Type = 4, Flags = (byte)flags, Margin = M.F(margin), Points = P, Triangles = h.T, Materials = new[] { surface }, PolygonMaterials = new byte[h.T.Length] });
        }
        void Disc(string bone, double radius, double half, uint surface) { Shapes.Add(new ZwShape { Bone = bone, Type = 8, Radius = M.F(radius), HalfWidth = M.F(half), MaterialLo = surface }); }

        /// <summary>discs: the game car's own wheel and brake sizes by bone; wheelRadius: for a wheel not among them, 0 = the stock median</summary>
        public ScratchCollision(ScratchVocab vocab, ScratchSkeleton skeleton, List<Piece> pieces, double wheelRadius, Dictionary<string, double[]> discs = null)
        {
            V = vocab; S = skeleton; double[] lo = S.Lo, hi = S.Hi; Func<string, bool> has = b => S.Index.ContainsKey(b);
            var live = new List<Piece>(); var still = new List<Piece>();
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i].Tris > 0) { live.Add(pieces[i]); if (pieces[i].Role != "glass" && !Moving.Any(m => Starts(S.PieceBone[i], m))) still.Add(pieces[i]); }
            Func<double[], double[]> inside = P => Where(P, (x, y, z) => lo[0] - 0.01 <= x && x <= hi[0] + 0.01 && lo[1] - 0.01 <= y && y <= hi[1] + 0.01 && lo[2] - 0.01 <= z && z <= hi[2] + 0.01);

            // ---- the body: a coarse hull from the floor to 68 % of the height, and five slices
            double[] pts = Points(still, 2); if (pts.Length == 0) pts = Points(live, 2);
            pts = inside(pts);
            if (pts.Length > 0)
            {
                double y0 = double.MaxValue, y1 = double.MinValue, waist = lo[2] + 0.68 * (hi[2] - lo[2]);
                for (int i = 1; i < pts.Length; i += 3) { if (pts[i] < y0) y0 = pts[i]; if (pts[i] > y1) y1 = pts[i]; }
                M.Hull h = M.HullOf(Where(pts, (x, y, z) => z <= waist), 16);
                if (h != null) Mesh("chassis", h, 0.04, Slab, 67);
                double step = (y1 - y0) / 5;
                for (int k = 0; k < 5; k++)
                {
                    double a = y0 + k * step, b = a + step; double[] slice = Where(pts, (x, y, z) => a - 0.02 <= y && y <= b + 0.02);
                    h = slice.Length >= 12 ? M.HullOf(slice, 40) : null;
                    if (h != null) Mesh("chassis", h, 0.005, Metal, 67);
                }
            }
            if (has("chassis_dummy"))
                Shapes.Add(new ZwShape
                {
                    Bone = "chassis_dummy", Type = 3, Half = new[] { M.F((hi[0] - lo[0]) / 2), M.F((hi[1] - lo[1]) / 2), M.F((hi[2] - lo[2]) / 2) }, Margin = M.F(0.04),
                    Place = new[] { new float[] { 1, 0, 0 }, new float[] { 0, 1, 0 }, new float[] { 0, 0, 1 }, M.Floats((hi[0] + lo[0]) / 2, (hi[1] + lo[1]) / 2, (hi[2] + lo[2]) / 2) }
                });
            string low = has("chassis_lowlod") ? "chassis_lowlod" : has("Chassis_lowlod") ? "Chassis_lowlod" : null;
            if (low != null) { M.Hull h = M.HullOf(inside(Points(live, 2)), 220); if (h != null) Mesh(low, h, 0.04, Metal, 67); }

            // ---- panels and other parts drawn on their own bone
            var done = new HashSet<string>(); ScratchVocab.ShapeInfo e;
            foreach (string b in Panels)
            {
                List<Piece> ps;
                if (!has(b) || !S.ByBone.TryGetValue(b, out ps) || ps.Count == 0) continue;
                V.Shapes.TryGetValue(b, out e);
                double[] P = Points(Starts(b, "door_") ? ps.Where(p => p.Role != "glass") : ps, 1);
                M.Hull h = M.HullOf(P, (int)Math.Max(12, Math.Min(64, e == null || e.Verts == 0 ? 40 : e.Verts)));
                if (h == null) continue;
                Mesh(b, h, e == null ? 0.005 : e.Margin, e == null || e.Material == 0 ? Metal : e.Material, e == null ? 67 : e.Flags); done.Add(b);
            }
            foreach (string d in new[] { "dside_f", "dside_r", "pside_f", "pside_r" })
                if (has("door_droop_" + d) && done.Contains("door_" + d))
                    Shapes.Add(new ZwShape { Bone = "door_droop_" + d, Type = 3, Half = new[] { M.F(0.03), M.F(0.03), M.F(0.03) }, Margin = M.F(0.0075), MaterialLo = Rubber });

            // ---- inner parts every stock car has (kept inside the car's box)
            foreach (string b in Inner)
            {
                if (!has(b) || done.Contains(b) || !V.Shapes.TryGetValue(b, out e) || e.Size == null || e.Cars < 12) continue;
                double[] c = S.Pos[b]; var l = new double[3]; var h = new double[3]; var sz = new double[3]; bool thin = false;
                for (int k = 0; k < 3; k++) { sz[k] = M.Max(0.02, e.Size[k]); l[k] = M.Max(lo[k] + 0.02, c[k] - sz[k] / 2); h[k] = M.Min(hi[k] - 0.02, c[k] + sz[k] / 2); }
                if (Starts(b, "seat") || b == "engineblock" || b == "cargo_volume") { l[2] = M.Max(lo[2] + 0.02, c[2]); h[2] = M.Min(hi[2] - 0.02, c[2] + sz[2]); }     // these stand on their bone
                for (int k = 0; k < 3; k++) if (h[k] - l[k] < 0.01) thin = true;
                if (thin) continue;
                Mesh(b, M.Box(l, h), e.Margin == 0 ? 0.02 : e.Margin, e.Material == 0 ? Metal : e.Material, e.Flags); done.Add(b);
            }

            // ---- wheels and brake discs
            double R = wheelRadius > 0 ? wheelRadius : V.WheelRadius;
            foreach (string suf in new[] { "lf", "rf", "lr", "rr" })
            {
                double[] w, d; string wheel = "wheel_" + suf, brake = "brakedisc_" + suf;
                if (discs == null || !discs.TryGetValue(wheel, out w)) w = new[] { R, V.WheelHalfWidth };
                if (discs == null || !discs.TryGetValue(brake, out d)) d = new[] { w[0] * V.DiscRadius / V.WheelRadius, w[0] * V.DiscRadius / V.WheelRadius * 0.1 };
                if (has(wheel)) Disc(wheel, w[0], w[1], Rubber);
                if (has(brake)) Disc(brake, d[0], d[1], Metal);
            }

            // ---- windows
            foreach (string b in S.UsedBones)
            {
                if (!Starts(b, "wind") || !has(b)) continue;
                double[] P = Points(S.ByBone[b].Where(p => p.Role == "glass"), 1);
                if (P.Length == 0) continue;
                V.Shapes.TryGetValue(b, out e);
                M.Hull sheet = PaneSheet(P, (int)Math.Max(12, Math.Min(40, e == null || e.Verts == 0 ? 24 : e.Verts)));
                if (sheet == null) continue;
                Panes.Add(new KeyValuePair<string, int>(b, Shapes.Count));
                Mesh(b, sheet, e == null ? 0.0025 : e.Margin, b == "windscreen" ? 0x84005dccu : 0x8400364fu, e == null ? (Starts(b, "window_") ? 65 : 67) : e.Flags);
            }
        }

        // an open sheet over a pane: its outline (the hull in the pane's own plane, corners kept on the glass) fanned from
        // the glass point nearest the middle
        static M.Hull PaneSheet(double[] P, int corners)
        {
            double[,] C; double[] m = M.Covariance(P, out C); double[][] vec = M.Eigen(C); double[] a = vec[2], b = vec[1]; int n = P.Length / 3;
            var X = new double[n]; var Y = new double[n]; Func<int, double[]> at = i => new[] { P[i * 3], P[i * 3 + 1], P[i * 3 + 2] };
            for (int i = 0; i < n; i++) { double[] d = M.Sub(at(i), m); X[i] = M.Dot(d, a); Y[i] = M.Dot(d, b); }
            List<int> all = Enumerable.Range(0, n).OrderBy(i => X[i]).ThenBy(i => Y[i]).ToList();
            List<int> idx = all.Where((i, k) => k == 0 || X[i] != X[all[k - 1]] || Y[i] != Y[all[k - 1]]).ToList();
            Func<IEnumerable<int>, List<int>> half = seq =>
            {
                var h = new List<int>();
                foreach (int i in seq)
                {
                    while (h.Count >= 2)
                    {
                        int p = h[h.Count - 1], q = h[h.Count - 2];
                        if ((X[p] - X[q]) * (Y[i] - Y[q]) - (Y[p] - Y[q]) * (X[i] - X[q]) <= 0) h.RemoveAt(h.Count - 1); else break;
                    }
                    h.Add(i);
                }
                h.RemoveAt(h.Count - 1); return h;
            };
            List<int> ring = half(idx); ring.AddRange(half(Enumerable.Reverse(idx)));
            if (ring.Count < 3) return null;
            while (ring.Count > corners)                        // drop the corner that changes the outline least
            {
                int best = 0; double least = 1e30;
                for (int k = 0; k < ring.Count; k++)
                {
                    int p = ring[(k + ring.Count - 1) % ring.Count], q = ring[k], r = ring[(k + 1) % ring.Count];
                    double ar = Math.Abs((X[q] - X[p]) * (Y[r] - Y[p]) - (Y[q] - Y[p]) * (X[r] - X[p]));
                    if (ar < least) { least = ar; best = k; }
                }
                ring.RemoveAt(best);
            }
            int c = 0; double near = double.MaxValue;
            for (int i = 0; i < n; i++) { double d = M.Sq(X[i]) + M.Sq(Y[i]); if (d < near) { near = d; c = i; } }
            int count = ring.Count; ring.Add(c);
            return new M.Hull { P = ring.Select(at).ToArray(), T = Enumerable.Range(0, count).Select(i => new[] { i, (i + 1) % count, count }).ToArray() };
        }

        // ================================================================== the breakable windows
        // A record: a matrix that turns a place in the car into (column, row, distance from the pane) on a grid of 2.5 cm
        // cells laid over the pane, and for every row the cells near the glass's edge. Columns run along the pane (side
        // windows: to the rear; screens: to the car's right), rows down it.
        /// <summary>geometry: number of the glass geometry in the first model</summary>
        public List<ZwWindow> Windows(int geometry)
        {
            var res = new List<ZwWindow>();
            foreach (KeyValuePair<string, int> pane in Panes)
            {
                var gl = S.ByBone[pane.Key].Where(p => p.Role == "glass").ToList(); double[] P = Points(gl, 1); var T = new List<int>(); int first = 0;
                foreach (Piece p in gl) { for (int i = 0; i < p.Tris * 3; i++) T.Add(first + p.T[i]); first += p.Verts; }
                double[,] C; M.Covariance(P, out C); double[] n = M.Eigen(C)[0], to = Math.Abs(n[0]) > 0.6 ? new[] { 0.0, -1.0, 0.0 } : new[] { 1.0, 0.0, 0.0 };
                double along = M.Dot(to, n); double[] u = M.Unit(new[] { to[0] - along * n[0], to[1] - along * n[1], to[2] - along * n[2] }), v = M.Cross(n, u);
                if (v[2] > 0) v = new[] { -v[0], -v[1], -v[2] };
                double[] w = M.Unit(M.Cross(v, u)); double cu = V.CellsU, cv = V.CellsV; int count = P.Length / 3;
                var us = new double[count]; var vs = new double[count]; var ws = new double[count];
                for (int i = 0; i < count; i++) { var p = new[] { P[i * 3], P[i * 3 + 1], P[i * 3 + 2] }; us[i] = M.Dot(p, u); vs[i] = M.Dot(p, v); ws[i] = M.Dot(p, w); }
                double u0 = us.Min(), v0 = vs.Min(), u1 = us.Max(), v1 = vs.Max(); Array.Sort(ws);
                int columns = (int)Math.Ceiling((u1 - u0) * cu) + 1, rows = (int)Math.Ceiling((v1 - v0) * cv) + 3;
                double tu = 0.5 - u0 * cu, tv = 1.0 - v0 * cv, tw = -ws[count / 2];
                for (int i = 0; i < count; i++) { us[i] = us[i] * cu + tu; vs[i] = vs[i] * cv + tv; }
                List<ZwRun[]> grid = Cells(Distances(us, vs, T, columns, rows), columns, rows);
                // every row of a stock window has one or two runs: rows clear of the glass are cut off the top and the bottom (the
                // pane moves up by the rows cut off the top); an empty row inside gets one edge cell
                int top = 0; while (top < grid.Count && grid[top].Length == 0) top++;
                if (top == grid.Count) continue;
                while (grid[grid.Count - 1].Length == 0) grid.RemoveAt(grid.Count - 1);
                grid.RemoveRange(0, top); tv -= top;
                for (int i = 0; i < grid.Count; i++) if (grid[i].Length == 0) grid[i] = new[] { new ZwRun { Start = 0, Cells = new byte[] { 1 } } };
                res.Add(new ZwWindow
                {
                    Matrix = M.Floats(u[0] * cu, v[0] * cv, w[0], 0.0, u[1] * cu, v[1] * cv, w[1], 0.0, u[2] * cu, v[2] * cv, w[2], 0.0, tu, tv, tw), Matrix33 = 1, Child = pane.Value, Geometry = geometry,
                    Columns = columns, Float58 = (float)V.Float58, Float5C = (float)V.Float5C, Float64 = (float)V.Float64, Word60 = (ushort)V.GlassWord60, Flags = (ushort)V.GlassFlags, Grid = grid.ToArray()
                });
            }
            return res;
        }

        // distance, in cells, of every cell's middle from the outline of a pane drawn in grid coordinates (inside positive)
        static double[,] Distances(double[] X, double[] Y, List<int> T, int columns, int rows)
        {
            const int ss = 3, pad = 5; int nx = (columns + 2 * pad) * ss, ny = (rows + 2 * pad) * ss; var F = new bool[ny, nx];
            for (int t = 0; t < T.Count; t += 3)
            {
                double ax = X[T[t]], ay = Y[T[t]], bx = X[T[t + 1]], by = Y[T[t + 1]], cx = X[T[t + 2]], cy = Y[T[t + 2]], den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
                if (Math.Abs(den) < 1e-12) continue;
                int i0 = Math.Max(0, (int)((Math.Min(ax, Math.Min(bx, cx)) + pad) * ss - 1)), i1 = Math.Min(nx - 1, (int)((Math.Max(ax, Math.Max(bx, cx)) + pad) * ss + 1));
                int j0 = Math.Max(0, (int)((Math.Min(ay, Math.Min(by, cy)) + pad) * ss - 1)), j1 = Math.Min(ny - 1, (int)((Math.Max(ay, Math.Max(by, cy)) + pad) * ss + 1));
                for (int j = j0; j <= j1; j++)
                {
                    double py = -pad + (j + .5) / ss;
                    for (int i = i0; i <= i1; i++)
                    {
                        double px = -pad + (i + .5) / ss, l1 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den, l2 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den;
                        if (l1 >= -1e-9 && l2 >= -1e-9 && l1 + l2 <= 1 + 1e-9) F[j, i] = true;
                    }
                }
            }
            var edge = new[] { new List<double>(), new List<double>() };            // cells at the outline: outside, inside
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    bool m = F[j, i];
                    if ((i > 0 && F[j, i - 1] != m) || (i < nx - 1 && F[j, i + 1] != m) || (j > 0 && F[j - 1, i] != m) || (j < ny - 1 && F[j + 1, i] != m)) { edge[m ? 1 : 0].Add(-pad + (i + .5) / ss); edge[m ? 1 : 0].Add(-pad + (j + .5) / ss); }
                }
            var D = new double[rows, columns];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    double x = c + 0.5, y = r + 0.5, near = double.MaxValue; bool ins = F[(int)((y + pad) * ss), (int)((x + pad) * ss)]; List<double> e = edge[ins ? 0 : 1];
                    for (int i = 0; i < e.Count; i += 2) { double dx = x - e[i], dy = y - e[i + 1], d = dx * dx + dy * dy; if (d < near) near = d; }
                    near = e.Count == 0 ? 99.0 : Math.Sqrt(near); D[r, c] = ins ? near : -near;
                }
            return D;
        }

        // rows of runs: only cells with 0 < value < 255 are stored (stock trend: value = 44 x distance in cells + 84)
        static List<ZwRun[]> Cells(double[,] D, int columns, int rows)
        {
            var grid = new List<ZwRun[]>();
            for (int r = 0; r < rows; r++)
            {
                var runs = new List<ZwRun>(); var run = new List<byte>();
                for (int c = 0; c <= columns; c++)
                {
                    double v = c < columns ? Math.Round(44.0 * D[r, c] + 84.0) : 0;
                    if (v > 0 && v < 255) { run.Add((byte)v); continue; }
                    if (run.Count > 0) { runs.Add(new ZwRun { Start = c - run.Count, Cells = run.ToArray() }); run.Clear(); }
                }
                grid.Add(runs.Count > 2 ? new[] { runs[0], runs[runs.Count - 1] } : runs.ToArray());
            }
            return grid;
        }
    }
}
