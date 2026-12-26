// WindowSlide.cs: how the game lowers a door window, and where a model's window has to hang so it goes down inside the door.
// The clip of the game car does not slide the pane straight: it turns it about a line along the car, inside it, as that car's
// bent glass asks for. (Measured in the game: dorado's front pane turns 15.6 degrees about a line 1.48 m inwards and 0.52 m
// below its mover.) The turn is the clip's and stays; where its line lies goes by the bone the mover hangs on.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using M = Czft.ScratchMath;

namespace Czft
{
    /// <summary>A clip's movement in the mover's own space: the turn (radians), its line's place inwards (negative) and up, and the way along the car.</summary>
    class WindowClip
    {
        public double Turn, In, Up, Along; public bool Measured;

        /// <summary>glass: the game car's own pane, in the car's space; mover: where its mover stands.</summary>
        public static WindowClip Of(string car, string pane, double[] glass, double[] mover)
        {
            bool rear = pane.EndsWith("r");
            if (car == "dorado") return rear ? new WindowClip { Turn = 0.2947, In = -1.3575, Up = -0.506, Along = 0.009, Measured = true } : new WindowClip { Turn = 0.2730, In = -1.4755, Up = -0.518, Along = 0.023, Measured = true };
            if (car == "sentinelclassic2" && !rear) return new WindowClip { Turn = 0.1410, In = -3.0488, Up = -1.0610, Along = 0.133, Measured = true };
            double u, v, r; if (glass == null || !Circle(glass, out u, out v, out r)) return null;
            return new WindowClip { Turn = 0.4256 / r, In = u - Math.Abs(mover[0]), Up = v - mover[2], Along = 0.01 };
        }
        /// <summary>the circle a pane's cross-section lies on: its middle's |x| and z</summary>
        public static bool Circle(double[] P, out double u, out double v, out double r)
        {
            u = v = r = 0; int n = P.Length / 3; if (n < 6) return false;
            double mu = 0, mv = 0; for (int i = 0; i < n; i++) { mu += Math.Abs(P[i * 3]) / n; mv += P[i * 3 + 2] / n; }
            double uu = 0, vv = 0, uv = 0, uuu = 0, vvv = 0, uvv = 0, vuu = 0;
            for (int i = 0; i < n; i++) { double a = Math.Abs(P[i * 3]) - mu, b = P[i * 3 + 2] - mv; uu += a * a; vv += b * b; uv += a * b; uuu += a * a * a; vvv += b * b * b; uvv += a * b * b; vuu += b * a * a; }
            double det = uu * vv - uv * uv; if (Math.Abs(det) < 1e-12) return false;
            double p = 0.5 * (uuu + uvv), q = 0.5 * (vvv + vuu), cu = (p * vv - q * uv) / det, cv = (q * uu - p * uv) / det;
            u = cu + mu; v = cv + mv; r = Math.Sqrt(cu * cu + cv * cv + (uu + vv) / n); return r > 0.5 && r < 20 && u < mu;
        }
    }

    class WindowSlide
    {
        // (the game does not follow a slide bone moved further: seen at 1.14 m, the pane stood 60 cm outside the car; 0.44 m was right)
        const double Cell = 0.02, Far = 0.45;
        readonly Dictionary<long, double> skin = new Dictionary<long, double>(), glass = new Dictionary<long, double>();
        readonly Dictionary<int, double> sill = new Dictionary<int, double>(); readonly Dictionary<int, double[]> ends = new Dictionary<int, double[]>(); double foot;
        double side; double[] pts; WindowClip clip; double[] q, at, mq, mt, q0, hung;
        public double[] Shift = new double[3], Rotation; public double Before, After, Above, Out, Past, Pitch, Yaw;

        static long Key(double y, double z) { return ((long)Math.Floor(y / Cell) + 4096) << 20 | ((long)Math.Floor(z / Cell) + 4096); }
        void Fill(Dictionary<long, double> to, Piece p, List<double> keep)
        {
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double len = 0;
                for (int k = 1; k < 3; k++) len = Math.Max(len, Math.Max(Math.Abs(p.P[b + k] - p.P[a + k]), Math.Max(Math.Abs(p.P[c + k] - p.P[a + k]), Math.Abs(p.P[c + k] - p.P[b + k]))));
                int m = 1 + Math.Min(80, (int)(len / (Cell * 0.7)));
                for (int i = 0; i <= m; i++) for (int j = 0; i + j <= m; j++)
                {
                    double e = (double)i / m, f = (double)j / m, g = 1 - e - f, x = p.P[a] * g + p.P[b] * e + p.P[c] * f, y = p.P[a + 1] * g + p.P[b + 1] * e + p.P[c + 1] * f, z = p.P[a + 2] * g + p.P[b + 2] * e + p.P[c + 2] * f, old, u = x * side;
                    long key = Key(y, z); if (!to.TryGetValue(key, out old) || u > old) to[key] = u;
                    if (keep != null) { keep.Add(x); keep.Add(y); keep.Add(z); }
                }
            }
        }

        /// <summary>
        /// Where the slide bone goes from (at, q) so the pane stays under the door's skin all the way down and ends under the sill.
        /// The way down may be tipped along the car too, so the pane does not leave the door at its rear or front end.
        /// mt, mq: the mover's own place on the slide bone (the game car's). Null: nothing to go by.
        /// </summary>
        public static WindowSlide Find(List<Piece> pane, List<Piece> door, WindowClip clip, double[] at, double[] q, double[] mt, double[] mq)
        {
            var s = new WindowSlide { clip = clip, at = at, q = q, mt = mt, mq = mq }; double sum = 0; foreach (Piece p in pane) for (int i = 0; i < p.P.Length; i += 3) sum += p.P[i];
            s.side = sum < 0 ? -1 : 1; var all = new List<double>(); foreach (Piece p in pane) s.Fill(s.glass, p, all); foreach (Piece p in door) s.Fill(s.skin, p, null);
            if (all.Count < 60 || s.skin.Count < 200) return null;
            // the sill: under the lowest pane cell that no door covers, in each upright strip
            foreach (long k in s.glass.Keys) if (!s.skin.ContainsKey(k)) { int y = (int)(k >> 20), z = (int)(k & 0xfffff), old; double was; old = s.sill.TryGetValue(y, out was) ? (int)was : int.MaxValue; if (z < old) s.sill[y] = z; }
            if (s.sill.Count < 5) return null;
            // where the door's skin ends at each height, to the rear and to the front, and its foot
            foreach (long k in s.skin.Keys) { int y = (int)(k >> 20), z = (int)(k & 0xfffff); double a = (y - 4096) * Cell, b = a + Cell; double[] e; if (!s.ends.TryGetValue(z, out e)) s.ends[z] = new[] { a, b }; else { e[0] = Math.Min(e[0], a); e[1] = Math.Max(e[1], b); } }
            s.foot = (s.ends.Keys.Min() - 4096) * Cell; s.q0 = q; s.hung = M.Add(at, M.QRot(q, mt)); s.Rotation = q;
            foreach (int y in s.sill.Keys.ToList()) s.sill[y] = (s.sill[y] - 4096) * Cell;
            int n = all.Count / 3, step = Math.Max(1, n / 500); var few = new List<double>(); for (int i = 0; i < n; i += step) { few.Add(all[i * 3]); few.Add(all[i * 3 + 1]); few.Add(all[i * 3 + 2]); }
            // the pane's upper edge counts most, so all of its strips are there
            foreach (var g in Enumerable.Range(0, n).GroupBy(i => (int)Math.Floor(all[i * 3 + 1] / Cell))) { int i = g.OrderByDescending(j => all[j * 3 + 2]).First(); few.Add(all[i * 3]); few.Add(all[i * 3 + 1]); few.Add(all[i * 3 + 2]); }
            s.pts = few.ToArray(); double u, v; s.Before = s.Cost(0, 0, out u, out v); double best = double.MaxValue, bu = 0, bz = 0, bp = 0, bw = 0;
            // first straight as it hangs, then tipped (a pane that needs no tipping gets none: the tip costs a little)
            for (int go = 0; go < 9; go++)
            {
                double size0 = go < 3 ? 0.09 : go < 6 ? 0.03 : 0.01, p0 = bp, w0 = bw;
                for (int i = -2; i <= 2; i++) for (int j = -1; j <= 1; j++)
                {
                    double p = p0 + i * size0, w = w0 + j * size0 * 0.5; if (Math.Abs(p) > 0.45 || Math.Abs(w) > 0.2) continue; s.Tip(p, w); double c = s.Cost(bu, bz, out u, out v), tu = bu, tz = bz;
                    for (double size = go == 0 ? 0.10 : 0.04; size > 0.012; size /= 2.5) { double cu = tu, cz = tz; int reach = go == 0 && size > 0.09 ? 4 : 2; for (int a = -reach; a <= reach; a++) for (int b = -reach; b <= reach; b++) { double nu = cu + a * size, nz = cz + b * size; if (Math.Abs(nu) > Far || Math.Abs(nz) > Far) continue; double d = s.Cost(nu, nz, out u, out v); if (d < c) { c = d; tu = nu; tz = nz; } } }
                    if (c < best) { best = c; bp = p; bw = w; bu = tu; bz = tz; }
                }
            }
            s.Tip(bp, bw);
            for (double size = 0.10; size > 0.004; size /= 2.5)
            {
                double cu = bu, cz = bz; int reach = 4;
                for (int i = -reach; i <= reach; i++) for (int j = -reach; j <= reach; j++) { double tu = cu + i * size, tz = cz + j * size; if (Math.Abs(tu) > Far || Math.Abs(tz) > Far) continue; double c = s.Cost(tu, tz, out u, out v); if (c < best) { best = c; bu = tu; bz = tz; } }
            }
            s.After = s.Cost(bu, bz, out s.Out, out s.Above); s.Pitch = bp; s.Yaw = bw; s.Rotation = s.q; s.Shift = new[] { s.at[0] - at[0] + bu * s.side, s.at[1] - at[1], s.at[2] - at[2] + bz }; return s;
        }

        // the slide bone tipped along the car (p) and turned about the upright (w) with the mover staying where it hangs
        void Tip(double p, double w)
        {
            q = M.QMul(M.QMul(new[] { Math.Sin(p / 2), 0, 0, Math.Cos(p / 2) }, new[] { 0, 0, Math.Sin(w / 2) * side, Math.Cos(w / 2) }), q0); at = M.Sub(hung, M.QRot(q, mt)); tip = 0.004 * (p * p + 4 * w * w);
        }
        double tip;

        double[] Moved(double x, double y, double z, double share, double tu, double tz)
        {
            double[] p = M.QRot(M.QConj(q), new[] { x - at[0] - tu * side, y - at[1], z - at[2] - tz }), r = M.QRot(M.QConj(mq), M.Sub(p, mt));
            double a = clip.Turn * share, c = Math.Cos(a), sn = Math.Sin(a), u = r[0] * side - clip.In, v = r[2] - clip.Up;
            r[0] = (clip.In + u * c + v * sn) * side; r[2] = clip.Up - u * sn + v * c; r[1] += clip.Along * share;
            p = M.QRot(mq, r); p = M.QRot(q, new[] { p[0] + mt[0], p[1] + mt[1], p[2] + mt[2] }); return new[] { p[0] + at[0] + tu * side, p[1] + at[1], p[2] + at[2] + tz };
        }

        // the sill at that place, past its ends the nearest strip's
        double Low(double y)
        {
            int k = (int)Math.Floor(y / Cell) + 4096; double line; if (sill.TryGetValue(k, out line)) return line; if (first == 0) { first = sill.Keys.Min(); last = sill.Keys.Max(); }
            return k <= first ? sill[first] : k >= last ? sill[last] : sill[sill.Keys.OrderBy(j => Math.Abs(j - k)).First()];
        }
        int first, last;

        // most: how far out of the skin anything comes; above: how far over the sill the pane still stands at the end
        double Cost(double tu, double tz, out double most, out double above)
        {
            double cost = 0.02 * (tu * tu + tz * tz) + tip; most = above = Past = 0; int n = pts.Length / 3;
            for (int k = 1; k <= 5; k++)
                for (int i = 0; i < pts.Length; i += 3)
                {
                    double[] p = Moved(pts[i], pts[i + 1], pts[i + 2], k / 5.0, tu, tz); double u = p[0] * side, w, g, over = 0, line; long key = Key(p[1], p[2]); bool has = sill.TryGetValue((int)(key >> 20), out line);
                    if (has && p[2] < line + 0.01)
                    {
                        if (skin.TryGetValue(key, out w)) { over = u - (w - 0.012); if (u < w - 0.20) cost += (w - 0.20 - u) * 2 / n; }
                    }
                    // under the sill and past the end of the door: seen in the gap and through the body behind it
                    double[] e; if (p[2] < Low(p[1]) - 0.01) { int z = (int)(key & 0xfffff); double off = p[2] < foot ? foot - p[2] : 0; if (ends.TryGetValue(z, out e)) off = Math.Max(off, Math.Max(e[0] + 0.010 - p[1], p[1] - e[1] + 0.010)); if (off > 0) { cost += (0.4 * off + 20 * off * off) * 100 / n; Past = Math.Max(Past, off - 0.010); } }
                    else if (glass.TryGetValue(key, out g)) { over = u - (g + 0.004); if (u < g - 0.02) cost += (g - 0.02 - u) * 3 / n; }
                    if (over > 0) { cost += (0.3 * over + 20 * over * over) * 100 / n; most = Math.Max(most, over); }
                    if (k == 5 && has && p[2] > line - 0.01) { double h = p[2] - line + 0.01; cost += (0.2 * h + 4 * h * h) * 60 / n; above = Math.Max(above, h - 0.01); }
                }
            return cost;
        }
    }
}
