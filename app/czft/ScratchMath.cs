// ScratchMath.cs: the arithmetic of ScratchCar: quaternions, a 3 x 3 eigen solver, convex hulls. The method was proven
// with a Python program; where Python adds or rounds in its own way (sum, round to 6 places, min / max on a tie) it is
// done the same way here, so both make the same car bit for bit (64-bit process: SSE2 arithmetic).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Czft
{
    static class ScratchMath
    {
        // ---- sin, cos, atan2, x squared from the Windows C library: the .NET Framework has its own, older versions, whose
        // last bit differs (sin and cos: 3 % of the values). Without ucrtbase.dll (before Windows 10) .NET's serve.
        static class Crt
        {
            [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)] public static extern double sin(double x);
            [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)] public static extern double cos(double x);
            [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)] public static extern double atan2(double y, double x);
            [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)] public static extern double pow(double x, double y);
        }
        static readonly bool crt = Have();
        static bool Have() { try { return Crt.sin(0) == 0 && Crt.cos(0) == 1 && Crt.atan2(0, 1) == 0 && Crt.pow(2, 2) == 4; } catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; } }
        public static double Sin(double x) { return crt ? Crt.sin(x) : Math.Sin(x); }
        public static double Cos(double x) { return crt ? Crt.cos(x) : Math.Cos(x); }
        public static double Atan2(double y, double x) { return crt ? Crt.atan2(y, x) : Math.Atan2(y, x); }
        public static double Sq(double x) { return crt ? Crt.pow(x, 2) : x * x; }          // (not always x * x: 1 in 2000 differs in the last bit)

        // ---- numbers
        // on a tie the first one, as Python's (matters for 0 and -0)
        public static double Min(double a, double b) { return b < a ? b : a; }
        public static double Max(double a, double b) { return b > a ? b : a; }
        /// <summary>nearest whole number, halves to the even one, kept inside lo .. hi</summary>
        public static int Clamp(double x, int lo, int hi)
        {
            double r = Math.Round(x);
            return r < lo ? lo : r > hi ? hi : (int)r;
        }
        public static double F(double x) { return (double)(float)x; }
        public static float[] Floats(params double[] v) { var f = new float[v.Length]; for (int i = 0; i < f.Length; i++) f[i] = (float)v[i]; return f; }

        /// <summary>rounded to 6 decimals from the exact binary value, halves to even</summary>
        public static double Round6(double x)
        {
            double a = Math.Abs(x), p = a * 1e6;
            if (!(p < 4e15)) return x;
            double t = 134217729.0 * a, ah = t - (t - a), al = a - ah;                      // the exact rest of a x 1e6 (Dekker)
            t = 134217729.0 * 1e6; double bh = t - (t - 1e6), bl = 1e6 - bh, rest = ((ah * bh - p) + ah * bl + al * bh) + al * bl;
            double n = Math.Floor(p), d = p - n - 0.5;                                      // (exact: p < 2^52)
            if (d > 0 || (d == 0 && (rest > 0 || (rest == 0 && n % 2 != 0)))) n += 1;
            double r = n / 1e6;
            return x < 0 || (x == 0 && 1 / x < 0) ? -r : r;
        }

        /// <summary>a sum of doubles with the lost bits carried along (Python's sum)</summary>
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
        public static double Sum3(double a, double b, double c) { var s = new Sum(); s.Add(a); s.Add(b); s.Add(c); return s.Value; }

        /// <summary>A number of a job.json as JavaScriptSerializer gives it. It hands numbers over as decimals, and .NET turns
        /// a decimal into a double with an error in the last bit; here the nearest double is found.</summary>
        public static double Exact(object o)
        {
            if (!(o is decimal)) return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture);
            int[] b = decimal.GetBits((decimal)o); int scale = b[3] >> 16 & 0xFF; bool minus = b[3] < 0;
            ulong m = (ulong)(uint)b[1] << 32 | (uint)b[0];
            if (b[2] != 0 || scale > 22) return Convert.ToDouble(o);
            double ten = 1; for (int i = 0; i < scale; i++) ten *= 10;                      // (exact up to 1e22)
            double hi = (double)(m >> 11 << 11), lo = m & 0x7FF, q = (hi + lo) / ten;
            // one step of correction with the exact rest of q x ten
            double p = q * ten, t = 134217729.0 * q, qh = t - (t - q), ql = q - qh;
            t = 134217729.0 * ten; double th = t - (t - ten), tl = ten - th, rest = ((qh * th - p) + qh * tl + ql * th) + ql * tl;
            q += ((hi - p) + lo - rest) / ten;
            return minus ? -q : q;
        }

        // ---- vectors and quaternions (x y z w)
        public static double[] Add(double[] a, double[] b) { return new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] }; }
        public static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        public static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        public static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        public static double[] Unit(double[] a)
        {
            double l = Math.Sqrt(Dot(a, a));
            return l > 1e-30 ? new[] { a[0] / l, a[1] / l, a[2] / l } : new double[3];
        }
        public static double[] QMul(double[] a, double[] b)
        {
            double ax = a[0], ay = a[1], az = a[2], aw = a[3], bx = b[0], by = b[1], bz = b[2], bw = b[3];
            return new[] { aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz };
        }
        public static double[] QConj(double[] q) { return new[] { -q[0], -q[1], -q[2], q[3] }; }
        public static double[] QRot(double[] q, double[] v)
        {
            double x = q[0], y = q[1], z = q[2], w = q[3], vx = v[0], vy = v[1], vz = v[2];
            double tx = 2 * (y * vz - z * vy), ty = 2 * (z * vx - x * vz), tz = 2 * (x * vy - y * vx);
            return new[] { vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx) };
        }

        // ---- point sets: x y z one after the other
        /// <summary>the middle of the points and their covariance</summary>
        public static double[] Covariance(double[] P, out double[,] C)
        {
            int n = P.Length / 3; var m = new double[3]; C = new double[3, 3];
            for (int k = 0; k < 3; k++) { var s = new Sum(); for (int i = k; i < P.Length; i += 3) s.Add(P[i]); m[k] = s.Value / n; }
            for (int i = 0; i < 3; i++)
                for (int j = i; j < 3; j++)
                {
                    var s = new Sum(); for (int p = 0; p < P.Length; p += 3) s.Add((P[p + i] - m[i]) * (P[p + j] - m[j]));
                    C[i, j] = C[j, i] = s.Value / n;
                }
            return m;
        }

        /// <summary>unit eigenvectors of a symmetric matrix, smallest eigenvalue first (Jacobi turns)</summary>
        public static double[][] Eigen(double[,] C)
        {
            var A = (double[,])C.Clone(); var V = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int turn = 0; turn < 60; turn++)
            {
                int p = 0, q = 1;
                if (Math.Abs(A[0, 2]) > Math.Abs(A[p, q])) { p = 0; q = 2; }
                if (Math.Abs(A[1, 2]) > Math.Abs(A[p, q])) { p = 1; q = 2; }
                if (Math.Abs(A[p, q]) < 1e-15) break;
                double th = 0.5 * Atan2(2 * A[p, q], A[q, q] - A[p, p]), c = Cos(th), s = Sin(th);
                for (int k = 0; k < 3; k++) { double a = A[k, p], b = A[k, q]; A[k, p] = c * a - s * b; A[k, q] = s * a + c * b; }
                for (int k = 0; k < 3; k++) { double a = A[p, k], b = A[q, k]; A[p, k] = c * a - s * b; A[q, k] = s * a + c * b; }
                for (int k = 0; k < 3; k++) { double a = V[k, p], b = V[k, q]; V[k, p] = c * a - s * b; V[k, q] = s * a + c * b; }
            }
            var order = new List<int> { 0 };
            for (int i = 1; i < 3; i++) { int at = order.Count; while (at > 0 && A[i, i] < A[order[at - 1], order[at - 1]]) at--; order.Insert(at, i); }
            var res = new double[3][];
            for (int i = 0; i < 3; i++) res[i] = new[] { V[0, order[i]], V[1, order[i]], V[2, order[i]] };
            return res;
        }

        /// <summary>the points that lie furthest out in n directions spread over the sphere, and along the axes</summary>
        static List<double[]> Extremes(double[] P, int n)
        {
            var D = new List<double[]>(); double g = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < n; i++) { double z = 1 - 2 * (i + 0.5) / n, r = Math.Sqrt(Max(0, 1 - z * z)); D.Add(new[] { r * Cos(g * i), r * Sin(g * i), z }); }
            for (int k = 0; k < 3; k++) for (int s = 1; s > -2; s -= 2) { var a = new double[3]; a[k] = s; D.Add(a); }
            var best = new int[D.Count];
            Parallel.For(0, D.Count, j =>
            {
                double x = D[j][0], y = D[j][1], z = D[j][2], top = -1e30; int at = -1;
                for (int i = 0; i < P.Length; i += 3) { double v = P[i] * x + P[i + 1] * y + P[i + 2] * z; if (v > top) { top = v; at = i; } }
                best[j] = at;
            });
            var seen = new HashSet<int>(); var res = new List<double[]>();
            foreach (int i in best) if (i >= 0 && seen.Add(i)) res.Add(new[] { P[i], P[i + 1], P[i + 2] });
            return res;
        }

        struct Point : IEquatable<Point>
        {
            public double X, Y, Z;
            public bool Equals(Point o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public override int GetHashCode() { return (X + 0.0).GetHashCode() * 31 * 31 + (Y + 0.0).GetHashCode() * 31 + (Z + 0.0).GetHashCode(); }
        }

        public class Hull { public double[][] P; public int[][] T; }

        /// <summary>convex hull of a small point set (grown point by point), triangles wound outward; null when the points are flat</summary>
        static Hull Convex(List<double[]> given)
        {
            var P = new List<double[]>(); var seen = new HashSet<Point>();
            foreach (double[] g in given)
            {
                var p = new Point { X = Round6(g[0]), Y = Round6(g[1]), Z = Round6(g[2]) };
                if (seen.Add(p)) P.Add(new[] { p.X, p.Y, p.Z });
            }
            int n = P.Count, a = 0, b = 0, c = 0, d = 0; double best;
            if (n < 4) return null;
            for (int i = 1; i < n; i++) if (P[i][0] < P[a][0]) a = i;
            best = double.MinValue;
            for (int i = 0; i < n; i++) { double v = Sum3(Sq(P[i][0] - P[a][0]), Sq(P[i][1] - P[a][1]), Sq(P[i][2] - P[a][2])); if (v > best) { best = v; b = i; } }
            double[] ab = Sub(P[b], P[a]);
            if (Dot(ab, ab) < 1e-12) return null;
            best = double.MinValue;
            for (int i = 0; i < n; i++) { double[] x = Cross(ab, Sub(P[i], P[a])); double v = Dot(x, x); if (v > best) { best = v; c = i; } }
            double[] nn = Cross(ab, Sub(P[c], P[a]));
            if (Dot(nn, nn) < 1e-16) return null;
            best = double.MinValue; double scale = 0;
            for (int i = 0; i < n; i++)
            {
                double v = Math.Abs(Dot(nn, Sub(P[i], P[a]))); if (v > best) { best = v; d = i; }
                for (int k = 0; k < 3; k++) if (Math.Abs(P[i][k]) > scale) scale = Math.Abs(P[i][k]);
            }
            if (scale == 0) scale = 1;
            if (Math.Abs(Dot(nn, Sub(P[d], P[a]))) < 1e-9 * scale * Math.Sqrt(Dot(nn, nn))) return null;
            if (Dot(nn, Sub(P[d], P[a])) > 0) { int x = b; b = c; c = x; }
            var faces = new List<int[]>(); var planes = new List<double[]>();
            Action<int, int, int> add = (i, j, k) =>
            {
                double[] m = Cross(Sub(P[j], P[i]), Sub(P[k], P[i])); double l = Math.Sqrt(Dot(m, m)); if (l == 0) l = 1;
                m = new[] { m[0] / l, m[1] / l, m[2] / l }; faces.Add(new[] { i, j, k }); planes.Add(new[] { m[0], m[1], m[2], Dot(m, P[i]) });
            };
            add(a, b, c); add(a, c, d); add(a, d, b); add(b, d, c);
            double tol = 1e-7 * scale + 1e-9;
            for (int i = 0; i < n; i++)
            {
                if (i == a || i == b || i == c || i == d) continue;
                var edges = new List<long>(); var have = new HashSet<long>(); var F2 = new List<int[]>(); var P2 = new List<double[]>();
                for (int k = 0; k < faces.Count; k++)
                {
                    if (Dot(planes[k], P[i]) - planes[k][3] > tol)
                        for (int e = 0; e < 3; e++) { long key = (long)faces[k][e] << 32 | (uint)faces[k][(e + 1) % 3]; if (have.Add(key)) edges.Add(key); }
                    else { F2.Add(faces[k]); P2.Add(planes[k]); }
                }
                if (edges.Count == 0) continue;
                faces = F2; planes = P2;
                foreach (long e in edges) if (!have.Contains(e << 32 | (uint)(e >> 32))) add((int)(e >> 32), (int)(e & 0xFFFFFFFF), i);
            }
            var fresh = new int[n]; foreach (int[] f in faces) foreach (int v in f) fresh[v] = 1;
            var keep = new List<double[]>(); for (int i = 0; i < n; i++) if (fresh[i] == 1) { fresh[i] = keep.Count; keep.Add(P[i]); }
            var h = new Hull { P = keep.ToArray(), T = new int[faces.Count][] };
            for (int k = 0; k < faces.Count; k++) h.T[k] = new[] { fresh[faces[k][0]], fresh[faces[k][1]], fresh[faces[k][2]] };
            return h;
        }

        /// <summary>a closed hull round the points with about that many corners at most; a flat set gets a little thickness</summary>
        public static Hull HullOf(double[] P, int corners)
        {
            if (P.Length == 0) return null;
            List<double[]> E = Extremes(P, corners); Hull h = Convex(E);
            if (h != null) return h;
            var flat = new double[E.Count * 3]; for (int i = 0; i < E.Count; i++) E[i].CopyTo(flat, i * 3);
            double[,] C; Covariance(flat, out C); double[] n = Eigen(C)[0]; var two = new List<double[]>();
            foreach (double[] p in E) for (int s = -1; s < 2; s += 2) two.Add(new[] { p[0] + s * 0.005 * n[0], p[1] + s * 0.005 * n[1], p[2] + s * 0.005 * n[2] });
            return Convex(two);
        }

        public static Hull Box(double[] lo, double[] hi)
        {
            return new Hull
            {
                P = new[] { new[] { lo[0], lo[1], lo[2] }, new[] { hi[0], lo[1], lo[2] }, new[] { hi[0], hi[1], lo[2] }, new[] { lo[0], hi[1], lo[2] },
                            new[] { lo[0], lo[1], hi[2] }, new[] { hi[0], lo[1], hi[2] }, new[] { hi[0], hi[1], hi[2] }, new[] { lo[0], hi[1], hi[2] } },
                T = new[] { new[] { 0, 2, 1 }, new[] { 0, 3, 2 }, new[] { 4, 5, 6 }, new[] { 4, 6, 7 }, new[] { 0, 1, 5 }, new[] { 0, 5, 4 },
                            new[] { 1, 2, 6 }, new[] { 1, 6, 5 }, new[] { 2, 3, 7 }, new[] { 2, 7, 6 }, new[] { 3, 0, 4 }, new[] { 3, 4, 7 } }
            };
        }
    }
}
