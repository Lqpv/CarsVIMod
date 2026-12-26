// Stitching.cs: the seams of the cabin's leather. On every game car the thread is a geometry of its own: strips two to three
// millimetres wide with a dashed picture along them and number 36 on their vertices, which is what the garage's stitching
// option colours. A model has it at most as a picture, so the option did nothing. Here the seams are laid on the model's own
// leather: two along each seat's cushion and back, one round the inside of the steering wheel, one along each door card. The
// panel between a seat's two seams takes the number of the game's seat inserts, so the two-tone layouts act on it too.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    class Stitching
    {
        public class Strip { public Piece On; public List<double> P = new List<double>(), N = new List<double>(), UV = new List<double>(); public List<int> T = new List<int>(); }
        public const int Thread = 0x36, Insert = 0x30;
        const double Wide = 0.0024, Over = 0.0009, PerMetre = 245, Side0 = 0, Side1 = 0.994;       // (measured on the game's cars: the picture's run a metre, and its two edges)

        /// <summary>the seams by the leather piece they lie on; the insert's edges (x) of each seat piece</summary>
        public readonly List<Strip> Strips = new List<Strip>();
        public readonly Dictionary<Piece, double[]> Inserts = new Dictionary<Piece, double[]>();
        public int Seats, Wheels, Cards;

        static Box3 BoxOf(IEnumerable<Piece> l) { var b = new Box3(); foreach (Piece p in l) for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]); return b; }
        static bool Named(Piece p, string what) { return System.Text.RegularExpressions.Regex.IsMatch(p.Name ?? "", what, System.Text.RegularExpressions.RegexOptions.IgnoreCase); }

        /// <summary>leather: the pieces drawn with the game's upholstery; bone: what each piece hangs on</summary>
        public Stitching(List<Piece> pieces, string[] bone, Func<Piece, bool> leather)
        {
            var seats = new Dictionary<string, List<Piece>>(); var wheel = new List<Piece>(); var cards = new Dictionary<string, List<Piece>>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece p = pieces[i]; if (p.Tris < 8 || !leather(p)) continue; string b = bone[i] ?? "";
                if (b == "steeringwheel") wheel.Add(p);
                else if (p.Role == "seats" && !Named(p, "belt|rail|frame|lever|adjust"))
                {
                    // (the front seats hang on bones of their own; whatever else is a seat is told apart by its row)
                    string key = b.StartsWith("seat_") ? b.EndsWith("_lf") ? "lf" : b.EndsWith("_rf") ? "rf" : "" : ""; if (key == "") { Box3 x = BoxOf(new[] { p }); double y = (x.Lo[1] + x.Hi[1]) / 2; key = "row " + (int)Math.Floor(y / 0.7); }
                    List<Piece> l; if (!seats.TryGetValue(key, out l)) seats[key] = l = new List<Piece>(); l.Add(p);
                }
                else if (p.Role == "doorinner" && b.StartsWith("door_")) { List<Piece> l; if (!cards.TryGetValue(b, out l)) cards[b] = l = new List<Piece>(); l.Add(p); }
            }
            foreach (var l in seats.Values)
            {
                Box3 b = BoxOf(l); double w = b.Hi[0] - b.Lo[0]; if (w < 0.25 || b.Hi[2] - b.Lo[2] < 0.15) continue;
                double[] at = w < 0.85 ? new[] { b.Lo[0] + 0.23 * w, b.Hi[0] - 0.23 * w } : new[] { b.Lo[0] + 0.115 * w, b.Lo[0] + 0.385 * w, b.Hi[0] - 0.385 * w, b.Hi[0] - 0.115 * w }; int made = 0;
                foreach (Piece p in l)
                {
                    Inserts[p] = at;
                    foreach (double x in at) made += Cut(p, new[] { 1.0, 0, 0 }, x, (n, m) => Faces(n));
                }
                if (made > 0) Seats++;
            }
            if (wheel.Count > 0) Wheels += Ring(wheel);
            foreach (var l in cards.Values)
            {
                Box3 b = BoxOf(l); double z = b.Lo[2] + 0.72 * (b.Hi[2] - b.Lo[2]), inner = (b.Lo[0] + b.Hi[0]) / 2 < 0 ? 1 : -1; int made = 0;
                foreach (Piece p in l) made += Cut(p, new[] { 0, 0, 1.0 }, z, (n, m) => n[0] * inner > 0.5); if (made > 0) Cards++;
            }
        }

        // the side of a seat one sits on: up or forward
        public static bool Faces(double[] n) { return n[2] > 0.45 || n[1] > 0.35 && n[2] > -0.3; }

        // the wheel's rim is cut by the plane it lies in; of the two lines the inner one is the seam
        int Ring(List<Piece> wheel)
        {
            Box3 b = BoxOf(wheel); double best = double.MaxValue, turn = 0;
            Piece rim = wheel.OrderByDescending(p => { Box3 x = BoxOf(new[] { p }); return (x.Hi[0] - x.Lo[0]) * 1e6 + p.Tris; }).First(); Box3 r = BoxOf(new[] { rim }); if (r.Hi[0] - r.Lo[0] < 0.28 || r.Hi[0] - r.Lo[0] > 0.6) return 0;
            for (int d = -10; d <= 80; d++)          // which way it leans: where it is thinnest
            {
                double a = d * Math.PI / 180, cy = -Math.Cos(a), cz = Math.Sin(a), lo = double.MaxValue, hi = double.MinValue;
                for (int i = 0; i < rim.Verts; i += Math.Max(1, rim.Verts / 1500)) { double v = rim.P[i * 3 + 1] * cy + rim.P[i * 3 + 2] * cz; if (v < lo) lo = v; if (v > hi) hi = v; }
                if (hi - lo < best) { best = hi - lo; turn = a; }
            }
            var axis = new[] { 0, -Math.Cos(turn), Math.Sin(turn) }; double half = (r.Hi[0] - r.Lo[0]) / 2; var mid = new[] { (r.Lo[0] + r.Hi[0]) / 2, (r.Lo[1] + r.Hi[1]) / 2, (r.Lo[2] + r.Hi[2]) / 2 };
            // the rim's own height along the axis: of what is as far out as the rim
            var rimAt = new List<double>();
            for (int i = 0; i < rim.Verts; i++) { double[] q = { rim.P[i * 3] - mid[0], rim.P[i * 3 + 1] - mid[1], rim.P[i * 3 + 2] - mid[2] }; double h = q[1] * axis[1] + q[2] * axis[2], d = Math.Sqrt(Math.Max(0, q[0] * q[0] + q[1] * q[1] + q[2] * q[2] - h * h)); if (d > 0.85 * half) rimAt.Add(h); }
            if (rimAt.Count < 20) return 0; rimAt.Sort(); double height = (rimAt[rimAt.Count / 50] + rimAt[rimAt.Count - 1 - rimAt.Count / 50]) / 2 + mid[1] * axis[1] + mid[2] * axis[2];
            return Cut(rim, axis, height, (n, m) => { double x = m[0] - mid[0], y = m[1] - mid[1], z = m[2] - mid[2], d = Math.Sqrt(x * x + y * y + z * z); return d > 0.78 * half && n[0] * x + n[1] * y + n[2] * z < -0.4 * d; }) > 0 ? 1 : 0;
        }

        class Seg { public double[] A, B, N; public long KeyA, KeyB; public bool Used; }
        static long Key(double[] p) { return ((long)Math.Round(p[0] * 4000) + 40000) << 40 | ((long)Math.Round(p[1] * 4000) + 40000) << 20 | ((long)Math.Round(p[2] * 4000) + 40000); }

        // Where a plane (axis . p = at) cuts a piece's surface, on the triangles that count, a strip is laid. The pieces of the
        // line are strung together first, so the dashes run on from one to the next. Returns how many millimetres were laid.
        int Cut(Piece p, double[] axis, double at, Func<double[], double[], bool> counts)
        {
            var segs = new List<Seg>(); double[] P = p.P; at += 1.7e-6;          // (never exactly through a row of vertices)
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                var h = new double[3]; int above = 0; for (int c = 0; c < 3; c++) { int v = p.T[t + c] * 3; h[c] = P[v] * axis[0] + P[v + 1] * axis[1] + P[v + 2] * axis[2] - at; if (h[c] > 0) above++; }
                if (above == 0 || above == 3) continue;
                int i0 = p.T[t] * 3, i1 = p.T[t + 1] * 3, i2 = p.T[t + 2] * 3; double ux = P[i1] - P[i0], uy = P[i1 + 1] - P[i0 + 1], uz = P[i1 + 2] - P[i0 + 2], vx = P[i2] - P[i0], vy = P[i2 + 1] - P[i0 + 1], vz = P[i2 + 2] - P[i0 + 2];
                var n = new[] { uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx }; double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l < 1e-14) continue;
                // the way out is the way the vertices look, whichever way round the triangle is
                double way = 1; if (p.N != null) { double dot = 0; for (int c = 0; c < 3; c++) { int v = p.T[t + c] * 3; dot += n[0] * p.N[v] + n[1] * p.N[v + 1] + n[2] * p.N[v + 2]; } if (dot < 0) way = -1; }
                for (int k = 0; k < 3; k++) n[k] *= way / l;
                var m = new[] { (P[i0] + P[i1] + P[i2]) / 3, (P[i0 + 1] + P[i1 + 1] + P[i2 + 1]) / 3, (P[i0 + 2] + P[i1 + 2] + P[i2 + 2]) / 3 }; if (!counts(n, m)) continue;
                var ends = new List<double[]>();
                for (int c = 0; c < 3; c++)
                {
                    int d = (c + 1) % 3; if (h[c] > 0 == h[d] > 0) continue; int a = p.T[t + c] * 3, b = p.T[t + d] * 3; double f = h[c] / (h[c] - h[d]);
                    ends.Add(new[] { P[a] + f * (P[b] - P[a]), P[a + 1] + f * (P[b + 1] - P[a + 1]), P[a + 2] + f * (P[b + 2] - P[a + 2]) });
                }
                if (ends.Count == 2 && Far(ends[0], ends[1]) > 1e-5) segs.Add(new Seg { A = ends[0], B = ends[1], N = n, KeyA = Key(ends[0]), KeyB = Key(ends[1]) });
            }
            if (segs.Count == 0) return 0;
            var meet = new Dictionary<long, List<Seg>>(); foreach (Seg s in segs) foreach (long k in new[] { s.KeyA, s.KeyB }) { List<Seg> l; if (!meet.TryGetValue(k, out l)) meet[k] = l = new List<Seg>(); l.Add(s); }
            var strip = new Strip { On = p }; double laid = 0;
            foreach (Seg first in segs.OrderBy(s => meet[s.KeyA].Count == 1 || meet[s.KeyB].Count == 1 ? 0 : 1))
            {
                if (first.Used) continue; var line = new List<double[]>(); var ns = new List<double[]>(); Seg now = first; bool turned = meet[first.KeyB].Count == 1 && meet[first.KeyA].Count > 1;
                line.Add(turned ? first.B : first.A);
                while (now != null)
                {
                    now.Used = true; double[] to = turned ? now.A : now.B; long end = turned ? now.KeyA : now.KeyB; line.Add(to); ns.Add(now.N);
                    Seg next = null; foreach (Seg s in meet[end]) if (!s.Used && Dot(s.N, now.N) > 0.2) { next = s; break; }
                    if (next != null) turned = next.KeyB == end && next.KeyA != end; now = next;
                }
                double whole = 0; for (int i = 1; i < line.Count; i++) whole += Far(line[i - 1], line[i]); if (whole < 0.03) continue;       // (a scrap, not a seam)
                Lay(strip, line, ns, axis); laid += whole;
            }
            if (strip.T.Count > 0) Strips.Add(strip); return (int)(laid * 1000);
        }

        static double Far(double[] a, double[] b) { double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2]; return Math.Sqrt(x * x + y * y + z * z); }
        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }

        static void Lay(Strip s, List<double[]> line, List<double[]> ns, double[] axis)
        {
            // points closer than two millimetres are one: a fine mesh would make a strip of thousands
            var pts = new List<double[]> { line[0] }; var nor = new List<double[]> { ns[0] };
            for (int i = 1; i < line.Count; i++) if (i == line.Count - 1 || Far(pts[pts.Count - 1], line[i]) > 0.002) { pts.Add(line[i]); double[] a = ns[i - 1], b = ns[Math.Min(i, ns.Count - 1)]; nor.Add(new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] }); }
            double run = 0; int first = s.P.Count / 3;
            for (int i = 0; i < pts.Count; i++)
            {
                double[] n = nor[i]; double l = Math.Sqrt(Dot(n, n)); if (l < 1e-9) l = 1; n = new[] { n[0] / l, n[1] / l, n[2] / l }; if (i > 0) run += Far(pts[i - 1], pts[i]);
                // across: the plane's axis, laid flat on the surface
                double d = Dot(axis, n); var a = new[] { axis[0] - d * n[0], axis[1] - d * n[1], axis[2] - d * n[2] }; l = Math.Sqrt(Dot(a, a)); if (l < 1e-6) { a = axis; l = 1; }
                for (int e = 0; e < 2; e++)
                {
                    double w = (e == 0 ? -0.5 : 0.5) * Wide / l; for (int k = 0; k < 3; k++) s.P.Add(pts[i][k] + a[k] * w + n[k] * Over); s.N.AddRange(n); s.UV.Add(run * PerMetre); s.UV.Add(e == 0 ? Side0 : Side1);
                }
                if (i == 0) continue; int v = first + i * 2;
                // seen from outside: wound by the surface's own way out
                double[] p0 = pts[i - 1], p1 = pts[i]; var along = new[] { p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2] }; double way = (a[1] * along[2] - a[2] * along[1]) * n[0] + (a[2] * along[0] - a[0] * along[2]) * n[1] + (a[0] * along[1] - a[1] * along[0]) * n[2];
                s.T.AddRange(way > 0 ? new[] { v - 2, v - 1, v, v - 1, v + 1, v } : new[] { v - 2, v, v - 1, v - 1, v, v + 1 });
            }
        }

        /// <summary>triangles cut along x = at, so that a panel's edge is a straight line</summary>
        public static void SplitAt(ref double[] P, ref double[] N, ref double[] UV, ref int[] T, double at)
        {
            var p = new List<double>(P); var n = new List<double>(N); List<double> uv = UV == null ? null : new List<double>(UV); var tr = new List<int>(T.Length); var made = new Dictionary<long, int>(); at += 1.7e-6;
            Func<int, int, int> cut = (a, b) =>
            {
                if (a > b) { int k = a; a = b; b = k; } long key = (long)a << 32 | (uint)b; int v; if (made.TryGetValue(key, out v)) return v; double f = (at - p[a * 3]) / (p[b * 3] - p[a * 3]); v = p.Count / 3;
                for (int k = 0; k < 3; k++) p.Add(p[a * 3 + k] + f * (p[b * 3 + k] - p[a * 3 + k])); for (int k = 0; k < 3; k++) n.Add(n[a * 3 + k] + f * (n[b * 3 + k] - n[a * 3 + k]));
                if (uv != null) for (int k = 0; k < 2; k++) uv.Add(uv[a * 2 + k] + f * (uv[b * 2 + k] - uv[a * 2 + k])); return made[key] = v;
            };
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int[] c = { T[t], T[t + 1], T[t + 2] }; bool[] s = { p[c[0] * 3] > at, p[c[1] * 3] > at, p[c[2] * 3] > at };
                if (s[0] == s[1] && s[1] == s[2]) { tr.AddRange(c); continue; }
                int o = s[0] == s[1] ? 2 : s[0] == s[2] ? 1 : 0, a = c[o], b = c[(o + 1) % 3], d = c[(o + 2) % 3], ab = cut(a, b), ad = cut(a, d);          // (o: the corner alone on its side)
                tr.AddRange(new[] { a, ab, ad, ab, b, d, ab, d, ad });
            }
            P = p.ToArray(); N = n.ToArray(); UV = uv == null ? null : uv.ToArray(); T = tr.ToArray();
        }
    }
}
