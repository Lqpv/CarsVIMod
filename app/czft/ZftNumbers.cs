// ZftNumbers.cs: the arithmetic of ZftWriter. The rules were proven bit for bit with a Python program; where Python adds,
// rounds or orders things in its own way (sum, round, dist, set order, shuffle), it is done the same way here.
// Needs double arithmetic as the 64-bit runtime does it (SSE2); a 32-bit process may differ in last bits.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;

namespace Czft
{
    static class Zn
    {
        public static float F(double x)
        {
            float f = (float)x;
            if (float.IsInfinity(f)) throw new ArgumentException("number too large for a 32-bit float: " + x);
            return f;
        }
        public static float FromBits(uint u) { return BitConverter.ToSingle(BitConverter.GetBytes(u), 0); }
        // the first one wins on a tie (matters for 0 and -0)
        public static double Max(double a, double b) { return b > a ? b : a; }
        public static double Min(double a, double b) { return b < a ? b : a; }
        public static int Clamp(double x, int lo, int hi) { return x < lo ? lo : x > hi ? hi : (int)x; }

        /// <summary>nearest whole number, halves to the even one</summary>
        public static double Round(double x)
        {
            double r = Math.Floor(x), d = x - r;
            if (d > 0.5 || (d == 0.5 && r % 2 != 0)) r += 1;
            return r;
        }

        /// <summary>rounded to 6 decimals from the exact binary value (halves to even), never -0</summary>
        public static float Round6(double x)
        {
            if (!(Math.Abs(x) < 4e9)) throw new ArgumentException("place outside the world: " + x);
            double e, p = Mul(x, 1e6, out e), n = Round(p), d = p - n;
            if (d == 0.5 || d == -0.5) { if (d > 0 && e > 0) n += 1; else if (d < 0 && e < 0) n -= 1; else if (e != 0) n = d > 0 ? Math.Floor(p) : Math.Ceiling(p); }
            return F(n / 1e6 + 0.0);
        }

        /// <summary>a x b, and the exact rest (Dekker)</summary>
        public static double Mul(double a, double b, out double rest)
        {
            double p = a * b, t = 134217729.0 * a, ah = t - (t - a), al = a - ah;
            t = 134217729.0 * b; double bh = t - (t - b), bl = b - bh;
            rest = ((ah * bh - p) + ah * bl + al * bh) + al * bl;
            return p;
        }

        // ---- sum of doubles with the lost bits carried along (Python's sum)
        public struct Sum
        {
            double hi, lo;
            public void Add(double x)
            {
                double t = hi + x;
                if (Math.Abs(hi) >= Math.Abs(x)) lo += (hi - t) + x; else lo += (x - t) + hi;
                hi = t;
            }
            public double Value { get { return lo != 0 ? hi + lo : hi; } }
        }
        public static double Sum3(double a, double b, double c) { Sum s = new Sum(); s.Add(a); s.Add(b); s.Add(c); return s.Value; }

        static int Exponent(double x)       // x = m x 2^e, m in 0.5 .. 1
        {
            long b = BitConverter.DoubleToInt64Bits(x); int e = (int)(b >> 52 & 0x7FF);
            if (e == 0) { b = BitConverter.DoubleToInt64Bits(x * 18014398509481984.0); e = (int)(b >> 52 & 0x7FF) - 54; }
            return e - 1022;
        }

        /// <summary>distance of two points, rounded once (Python's math.dist)</summary>
        public static double Dist(double[] p, double[] q)
        {
            double max = 0; double[] v = new double[3];
            for (int k = 0; k < 3; k++) { v[k] = Math.Abs(p[k] - q[k]); if (v[k] > max) max = v[k]; }
            if (max == 0) return 0;
            int e = Exponent(max);
            if (e < -500 || e > 500) throw new ArgumentException("distance out of range");
            double scale = Math.Pow(2, -e), csum = 1, frac1 = 0, frac2 = 0, lo, s;
            for (int k = 0; k < 3; k++)
            {
                double x = v[k] * scale, hi = Mul(x, x, out lo);
                s = csum + hi; frac2 += (csum - s) + hi; csum = s; frac1 += lo;
            }
            double h = Math.Sqrt(csum - 1.0 + (frac1 + frac2)), ph = Mul(-h, h, out lo);
            s = csum + ph; frac2 += (csum - s) + ph; csum = s; frac1 += lo;
            h += (csum - 1.0 + (frac1 + frac2)) / (2.0 * h);
            return h / scale;
        }

        // ---- 16-bit floats
        public static ushort Half(double x)
        {
            if (double.IsNaN(x)) throw new ArgumentException("not a number");
            int sign = BitConverter.DoubleToInt64Bits(x) < 0 ? 0x8000 : 0; double f = Math.Abs(x);
            if (f == 0) return (ushort)sign;
            if (f >= 65536) throw new ArgumentException("number too large for a 16-bit float: " + x);
            int e = Exponent(f) - 1;
            if (e < -25) return (ushort)sign;
            f *= Math.Pow(2, -e);                       // 1 .. 2
            if (e < -14) { f *= Math.Pow(2, 14 + e); e = 0; } else { e += 15; f -= 1; }
            f *= 1024; int bits = (int)f; f -= bits;
            if (f > 0.5 || (f == 0.5 && (bits & 1) == 1)) { bits++; if (bits == 1024) { bits = 0; e++; } }
            if (e >= 31) throw new ArgumentException("number too large for a 16-bit float: " + x);
            return (ushort)(bits | e << 10 | sign);
        }
        public static double HalfValue(int u)
        {
            int e = u >> 10 & 31, m = u & 1023; double v = e == 0 ? m / 16777216.0 : (1 + m / 1024.0) * Math.Pow(2, e - 15);
            return (u & 0x8000) != 0 ? -v : v;
        }

        // ---- vectors
        public static double[] Sub(double[] a, double[] b) { return new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        public static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        public static double[] Cross(double[] a, double[] b) { return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        public static double[] Unit(double[] a)
        {
            double l = Math.Sqrt(Dot(a, a));
            return l > 1e-30 ? new double[] { a[0] / l, a[1] / l, a[2] / l } : new double[3];
        }

        // ================================================================== smallest sphere round points
        // The order in which the points are tried decides the last bits, so it is made as Python makes it:
        // a set of 3-tuples of floats, listed in table order, then random.Random(1).shuffle.
        static ulong HashDouble(double v)
        {
            const ulong mod = (1UL << 61) - 1;
            if (v == 0) return 0;
            double m = Math.Abs(v); int e = Exponent(m); m = e < -1000 ? m * Math.Pow(2, 100) * Math.Pow(2, -e - 100) : m * Math.Pow(2, -e);
            ulong x = 0;
            while (m != 0)
            {
                x = (x << 28 & mod) | x >> 33; m *= 268435456.0; e -= 28;
                ulong y = (ulong)m; m -= y; x += y; if (x >= mod) x -= mod;
            }
            e = e >= 0 ? e % 61 : 60 - (-1 - e) % 61;
            x = (x << e & mod) | x >> 61 - e;
            if (v < 0) x = unchecked(0UL - x);
            return x == ulong.MaxValue ? ulong.MaxValue - 1 : x;
        }
        internal static ulong HashPoint(double[] p)
        {
            unchecked
            {
                const ulong p1 = 11400714785074694791UL, p2 = 14029467366897019727UL, p5 = 2870177450012600261UL;
                ulong a = p5;
                for (int k = 0; k < 3; k++) { a += HashDouble(p[k]) * p2; a = a << 31 | a >> 33; a *= p1; }
                a += 3UL ^ (p5 ^ 3527539UL);
                return a == ulong.MaxValue ? 1546275796UL : a;
            }
        }
        static List<double[]> SetOrder(double[][] pts)
        {
            double[][] tab = new double[8][]; ulong[] hs = new ulong[8]; int used = 0;
            foreach (double[] p in pts)
            {
                ulong h = HashPoint(p); int at = Place(tab, hs, h, p);
                if (at < 0) continue;
                tab[at] = p; hs[at] = h; used++;
                if (used * 5L < (tab.Length - 1) * 3L) continue;
                long need = used > 50000 ? used * 2L : used * 4L; int size = 8; while (size <= need) size <<= 1;
                double[][] t2 = new double[size][]; ulong[] h2 = new ulong[size];
                for (int i = 0; i < tab.Length; i++) if (tab[i] != null) { int k = Place(t2, h2, hs[i], null); t2[k] = tab[i]; h2[k] = hs[i]; }
                tab = t2; hs = h2;
            }
            List<double[]> o = new List<double[]>();
            foreach (double[] p in tab) if (p != null) o.Add(p);
            return o;
        }
        static int Place(double[][] tab, ulong[] hs, ulong h, double[] p)
        {
            ulong mask = (ulong)tab.Length - 1, i = h & mask, perturb = h;
            while (true)
            {
                int probes = i + 9 <= mask ? 9 : 0;
                for (int k = 0; k <= probes; k++)
                {
                    int at = (int)i + k;
                    if (tab[at] == null) return at;
                    if (p != null && hs[at] == h && tab[at][0] == p[0] && tab[at][1] == p[1] && tab[at][2] == p[2]) return -1;
                }
                perturb >>= 5; i = unchecked(i * 5 + 1 + perturb) & mask;
            }
        }

        class Twister       // MT19937 as Python seeds it with a small whole number
        {
            readonly uint[] s = new uint[624]; int at = 624;
            public Twister(uint seed)
            {
                unchecked
                {
                    s[0] = 19650218; for (int k = 1; k < 624; k++) s[k] = 1812433253U * (s[k - 1] ^ s[k - 1] >> 30) + (uint)k;
                    int i = 1;
                    for (int k = 0; k < 624; k++) { s[i] = (s[i] ^ (s[i - 1] ^ s[i - 1] >> 30) * 1664525U) + seed; if (++i >= 624) { s[0] = s[623]; i = 1; } }
                    for (int k = 0; k < 623; k++) { s[i] = (s[i] ^ (s[i - 1] ^ s[i - 1] >> 30) * 1566083941U) - (uint)i; if (++i >= 624) { s[0] = s[623]; i = 1; } }
                    s[0] = 0x80000000;
                }
            }
            uint Next()
            {
                if (at == 624)
                {
                    for (int k = 0; k < 624; k++) { uint y = (s[k] & 0x80000000) | (s[(k + 1) % 624] & 0x7FFFFFFF); s[k] = s[(k + 397) % 624] ^ y >> 1 ^ ((y & 1) != 0 ? 0x9908B0DF : 0); }
                    at = 0;
                }
                uint v = s[at++]; v ^= v >> 11; v ^= v << 7 & 0x9D2C5680; v ^= v << 15 & 0xEFC60000; return v ^ v >> 18;
            }
            public int Below(int n) { int k = 0; while (n >> k != 0) k++; uint r; do r = Next() >> 32 - k; while (r >= n); return (int)r; }
        }

        class Ball { public double[] C; public double R; }

        public static double[] MinSphere(double[][] points, out double radius)
        {
            List<double[]> p = SetOrder(points); Twister rnd = new Twister(1);
            for (int i = p.Count - 1; i >= 1; i--) { int j = rnd.Below(i + 1); double[] t = p[i]; p[i] = p[j]; p[j] = t; }
            Ball b = Welzl(p, p.Count, new List<double[]>());
            radius = b.R; return b.C;
        }
        static Ball Welzl(List<double[]> pts, int n, List<double[]> on)
        {
            Ball b = Through(on);
            if (on.Count == 4) return b;
            for (int i = 0; i < n; i++)
            {
                double[] p = pts[i];
                if (b != null && Dist(b.C, p) <= b.R * (1 + 1e-12) + 1e-12) continue;
                List<double[]> r = new List<double[]>(on); r.Add(p);
                Ball nb = Welzl(pts, i, r);
                if (nb != null) b = nb;
            }
            return b;
        }
        static Ball Through(List<double[]> on)      // the smallest sphere with the points on it; null when they do not span one
        {
            if (on.Count == 0) return new Ball { C = new double[3], R = 0 };
            if (on.Count == 1) return new Ball { C = on[0], R = 0 };
            double[] o = on[0]; int n = on.Count - 1; double[][] a = new double[n][], g = new double[n][]; double[] rhs = new double[n], l = new double[n];
            for (int i = 0; i < n; i++) a[i] = Sub(on[i + 1], o);
            for (int i = 0; i < n; i++) { g[i] = new double[n]; for (int j = 0; j < n; j++) g[i][j] = Sum3(a[i][0] * a[j][0], a[i][1] * a[j][1], a[i][2] * a[j][2]); }
            for (int i = 0; i < n; i++) rhs[i] = g[i][i] / 2;
            for (int i = 0; i < n; i++)
            {
                int piv = i; for (int r = i + 1; r < n; r++) if (Math.Abs(g[r][i]) > Math.Abs(g[piv][i])) piv = r;
                if (Math.Abs(g[piv][i]) < 1e-18) return null;
                double[] t = g[i]; g[i] = g[piv]; g[piv] = t; double u = rhs[i]; rhs[i] = rhs[piv]; rhs[piv] = u;
                for (int r = i + 1; r < n; r++) { double f = g[r][i] / g[i][i]; for (int c = i; c < n; c++) g[r][c] -= f * g[i][c]; rhs[r] -= f * rhs[i]; }
            }
            for (int i = n - 1; i >= 0; i--) { Sum s = new Sum(); for (int j = i + 1; j < n; j++) s.Add(g[i][j] * l[j]); l[i] = (rhs[i] - s.Value) / g[i][i]; }
            double[] q = new double[3];
            for (int k = 0; k < 3; k++) { Sum s = new Sum(); for (int i = 0; i < n; i++) s.Add(l[i] * a[i][k]); q[k] = o[k] + s.Value; }
            return new Ball { C = q, R = Dist(q, o) };
        }
    }
}
