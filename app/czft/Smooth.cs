// Smooth.cs: GTA V's cars are made of few, large triangles: a wheel arch is ten straight lines, and the game's light shows every
// one of them. Here a curved surface gets more triangles, laid on the curve its own normals describe; flat ones stay as they are.
// An edge is cut the same way for every triangle that has it, whatever piece it is in, so nothing comes apart.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    static class Smooth
    {
        const double Turn = 30, Least = 0.0006, Most = 0.012;       // degrees between a corner's normal and its face that are still one curve; metres an edge's middle moves

        struct Place : IEquatable<Place>
        {
            public int X, Y, Z;
            public static Place Of(double[] P, int v) { return new Place { X = (int)Math.Round(P[v * 3] * 5000), Y = (int)Math.Round(P[v * 3 + 1] * 5000), Z = (int)Math.Round(P[v * 3 + 2] * 5000) }; }
            public bool Equals(Place o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public override bool Equals(object o) { return o is Place && Equals((Place)o); }
            public override int GetHashCode() { return X * 73856093 ^ Y * 19349663 ^ Z * 83492791; }
        }
        class Edge { public int A, B; public double[] Pa, Pb; public List<double[]> Na = new List<double[]>(), Nb = new List<double[]>(), Ga = new List<double[]>(), Gb = new List<double[]>(); public bool Hard; public double[] Mid; public double Moved; }

        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        static double[] Unit(double x, double y, double z) { double l = Math.Sqrt(x * x + y * y + z * z); return l < 1e-12 ? null : new[] { x / l, y / l, z / l }; }
        static double[] At(double[] v, int i) { return new[] { v[i * 3], v[i * 3 + 1], v[i * 3 + 2] }; }

        /// <summary>finer triangles on the curves of the pieces; most: the triangles they may have together. Returns the triangles added.</summary>
        public static int Of(List<Piece> all, int most)
        {
            int before = all.Sum(p => p.Tris);
            for (int pass = 0; pass < 2; pass++)
            {
                var pieces = all.Where(p => p.N != null && p.Tris > 0).ToList(); int now = all.Sum(p => p.Tris); if (now >= most) break;
                if (!Once(pieces, most - now)) break;
            }
            return all.Sum(p => p.Tris) - before;
        }

        static bool Once(List<Piece> pieces, int room)
        {
            var id = new Dictionary<Place, int>(); var edges = new Dictionary<long, Edge>(); var of = new int[pieces.Count][]; var mine = new Edge[pieces.Count][];
            double turn = Math.Cos(Turn * Math.PI / 180);
            for (int k = 0; k < pieces.Count; k++)
            {
                Piece p = pieces[k]; var at = of[k] = new int[p.Verts];
                for (int i = 0; i < p.Verts; i++) { Place q = Place.Of(p.P, i); int n; if (!id.TryGetValue(q, out n)) id[q] = n = id.Count; at[i] = n; }
                // what the faces themselves say of each corner: their mean direction, the larger the face the more it counts
                var sum = new Dictionary<long, double[]>(); var face = new double[p.Tris][]; Func<int, long> corner = v => (long)at[v] << 32 | (uint)NormalKey(p.N, v);
                for (int t = 0; t < p.Tris; t++)
                {
                    double[] a = At(p.P, p.T[t * 3]), b = At(p.P, p.T[t * 3 + 1]), c = At(p.P, p.T[t * 3 + 2]);
                    double[] n = Cross(new[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, new[] { c[0] - a[0], c[1] - a[1], c[2] - a[2] }); face[t] = Unit(n[0], n[1], n[2]);
                    for (int e = 0; e < 3; e++) { double[] s; long key = corner(p.T[t * 3 + e]); if (!sum.TryGetValue(key, out s)) sum[key] = s = new double[3]; for (int x = 0; x < 3; x++) s[x] += n[x]; }
                }
                mine[k] = new Edge[p.T.Length];
                for (int t = 0; t < p.Tris; t++)
                    for (int e = 0; e < 3; e++)
                    {
                        int u = p.T[t * 3 + e], v = p.T[t * 3 + (e + 1) % 3]; if (at[u] == at[v]) continue; if (at[u] > at[v]) { int s = u; u = v; v = s; }
                        long key = (long)at[u] << 32 | (uint)at[v]; Edge g; if (!edges.TryGetValue(key, out g)) edges[key] = g = new Edge { A = at[u], B = at[v], Pa = At(p.P, u), Pb = At(p.P, v) };
                        mine[k][t * 3 + e] = g; double[] f = face[t], nu = Unit(p.N[u * 3], p.N[u * 3 + 1], p.N[u * 3 + 2]), nv = Unit(p.N[v * 3], p.N[v * 3 + 1], p.N[v * 3 + 2]);
                        if (f == null) continue;                          // (a sliver has no direction to go by)
                        if (nu == null || nv == null || Math.Abs(Dot(nu, f)) < turn || Math.Abs(Dot(nv, f)) < turn) { g.Hard = true; continue; }
                        double[] gu = sum[corner(u)], gv = sum[corner(v)]; gu = Unit(gu[0], gu[1], gu[2]); gv = Unit(gv[0], gv[1], gv[2]); if (gu == null || gv == null) { g.Hard = true; continue; }
                        Put(g.Na, nu); Put(g.Nb, nv); Put(g.Ga, gu); Put(g.Gb, gv);
                    }
            }
            var cut = new List<Edge>();
            foreach (Edge g in edges.Values)
            {
                if (g.Hard || g.Na.Count == 0) continue; double[] d = { g.Pb[0] - g.Pa[0], g.Pb[1] - g.Pa[1], g.Pb[2] - g.Pa[2] }; double len = Math.Sqrt(Dot(d, d)); if (len < 0.006) continue;
                double[] m = Bow(d, g.Na, g.Nb), f = Bow(d, g.Ga, g.Gb); double lm = Math.Sqrt(Dot(m, m)), lf = Math.Sqrt(Dot(f, f)); if (lm < Least || lf < Least || Dot(m, f) < 0.7 * lm * lf) continue;
                // (the smaller of the two: normals that lean only at a flat panel's border are no curve)
                double to = Math.Min(Math.Min(lm, lf), Math.Min(Most, 0.12 * len)); g.Moved = to; g.Mid = new[] { (g.Pa[0] + g.Pb[0]) / 2 + m[0] / lm * to, (g.Pa[1] + g.Pb[1]) / 2 + m[1] / lm * to, (g.Pa[2] + g.Pb[2]) / 2 + m[2] / lm * to }; cut.Add(g);
            }
            if (cut.Count == 0) return false;
            // about two triangles an edge: the edges that gain the most first
            if (cut.Count * 2 > room) foreach (Edge g in cut.OrderByDescending(x => x.Moved).Skip(room / 2)) g.Mid = null;
            for (int k = 0; k < pieces.Count; k++) if (mine[k].Any(g => g != null && g.Mid != null)) Divide(pieces[k], of[k], mine[k]);
            return true;
        }

        static int NormalKey(double[] N, int v) { return (int)Math.Round(N[v * 3] * 100) * 1000003 ^ (int)Math.Round(N[v * 3 + 1] * 100) * 1009 ^ (int)Math.Round(N[v * 3 + 2] * 100); }
        // the directions at one end of an edge, each once (the back of a sheet is its front)
        static void Put(List<double[]> l, double[] n) { foreach (double[] o in l) if (Math.Abs(Dot(o, n)) > 0.985) return; l.Add(n); }

        // how far the middle of an edge lies from the straight line
        static double[] Bow(double[] d, List<double[]> a, List<double[]> b) { double[] s = Along(d, a), e = Along(d, b); return new[] { (s[0] - e[0]) / 8, (s[1] - e[1]) / 8, (s[2] - e[2]) / 8 }; }
        // the way the curve leaves an end: on the surface there, or on the line where two surfaces meet; straight on where more do
        static double[] Along(double[] d, List<double[]> n)
        {
            if (n.Count == 1) { double w = Dot(d, n[0]); return new[] { d[0] - w * n[0][0], d[1] - w * n[0][1], d[2] - w * n[0][2] }; }
            if (n.Count > 2) return d; double[] c = Cross(n[0], n[1]); c = Unit(c[0], c[1], c[2]); if (c == null) return d; double x = Dot(d, c); if (x * x < 0.7 * Dot(d, d)) return d; return new[] { c[0] * x, c[1] * x, c[2] * x };
        }

        static void Divide(Piece p, int[] at, Edge[] mine)
        {
            var P = new List<double>(p.P); var N = new List<double>(p.N); var UV = p.UV == null ? null : new List<double>(p.UV); var T = new List<int>(p.T.Length * 2); var made = new Dictionary<long, int>();
            Func<int, int, Edge, int> middle = (u, v, g) =>
            {
                if (g == null || g.Mid == null) return -1; long key = (long)Math.Min(u, v) << 32 | (uint)Math.Max(u, v); int n; if (made.TryGetValue(key, out n)) return n;
                made[key] = n = P.Count / 3; P.AddRange(g.Mid); if (UV != null) for (int a = 0; a < 2; a++) UV.Add((p.UV[u * 2 + a] + p.UV[v * 2 + a]) / 2);
                double[] d = { p.P[v * 3] - p.P[u * 3], p.P[v * 3 + 1] - p.P[u * 3 + 1], p.P[v * 3 + 2] - p.P[u * 3 + 2] }, s = { p.N[u * 3] + p.N[v * 3], p.N[u * 3 + 1] + p.N[v * 3 + 1], p.N[u * 3 + 2] + p.N[v * 3 + 2] };
                double w = 2 * Dot(d, s) / Math.Max(1e-12, Dot(d, d)) * 0.5; double[] h = Unit(s[0] - w * d[0], s[1] - w * d[1], s[2] - w * d[2]), flat = Unit(s[0], s[1], s[2]) ?? new[] { 0.0, 0, 1 }; if (h == null || Dot(h, flat) < 0.94) h = flat; N.AddRange(h); return n;
            };
            Func<int, int, double> far = (a, b) => { double x = P[a * 3] - P[b * 3], y = P[a * 3 + 1] - P[b * 3 + 1], z = P[a * 3 + 2] - P[b * 3 + 2]; return x * x + y * y + z * z; };
            Action<int, int, int> add = (a, b, c) => { T.Add(a); T.Add(b); T.Add(c); };
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int a = p.T[t], b = p.T[t + 1], c = p.T[t + 2], x = middle(a, b, mine[t]), y = middle(b, c, mine[t + 1]), z = middle(c, a, mine[t + 2]);
                int n = (x >= 0 ? 1 : 0) + (y >= 0 ? 1 : 0) + (z >= 0 ? 1 : 0);
                if (n == 0) { add(a, b, c); continue; }
                if (n == 3) { add(a, x, z); add(x, b, y); add(z, y, c); add(x, y, z); continue; }
                // turned so that the first edge is cut and, of two, the third is not
                while (x < 0 || n == 2 && y < 0) { int s = a; a = b; b = c; c = s; s = x; x = y; y = z; z = s; }
                if (n == 1) { add(a, x, c); add(x, b, c); }
                else { add(x, b, y); if (far(a, y) < far(x, c)) { add(a, x, y); add(a, y, c); } else { add(a, x, c); add(x, y, c); } }
            }
            p.P = P.ToArray(); p.N = N.ToArray(); if (UV != null) p.UV = UV.ToArray(); p.T = T.ToArray();
        }
    }
}
