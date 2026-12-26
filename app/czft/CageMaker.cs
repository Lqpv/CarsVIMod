// CageMaker.cs: the crash cage of a car, made from its own model, and the place of every vertex in it.
//   Prepare   the bones, the model's triangles per bone and a car file without a cage -> the cage's tables
//   Rider     the slot 33 record of a vertex: a cell of the cage and three fractions along its edges
//   Attach    puts the cage and its skinning table into the car file (root +0xA0 and +0xE8)
// It is a copy of a builder written in Python (cagebuild.py, cagecore.py, lat.py, cageextra.py) and gives the same bytes.
// Python's own arithmetic is therefore copied where it shows in the last digit: sum() of floats carries its rounding
// error along (Total), math.dist works with more digits than a double (Dist), round() is exact and half to even
// (Rounded), and the order in which a set gives its members back (PySet) chooses the points a panel is fitted to.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Czft
{
    static class CageMaker
    {
        public const int None = 65535;

        // ------------------------------------------------------------------------------------------ what goes in and out
        public class Bone
        {
            public string Name;
            public int Parent;                 // -1 for the root; a parent comes before its children
            public double[] Rot;               // x y z w, against the parent
            public double[] Pos;               // x y z, against the parent
        }

        public class BoneRow
        {
            public int Kind, Parent, Group, Own, Cell, U, V, W;
            public double[] Place, Rot;        // in the car's space
            public uint Root;
        }
        public class ShapeRow
        {
            public double[] Pos, Rot;
            public int Comp, Group, Flags;
            public byte[] Tail;                // 12 bytes: vertex count and first vertex of a mesh, else three sizes
            public uint Type;
        }
        public class Sheet
        {
            public List<int[]> Points = new List<int[]>(), Ring = new List<int[]>(), Quads = new List<int[]>();
            public int[] Flip, Edge;
            public double Depth = 0;
            public int Cells, Tail = 0;
        }
        public class Distances { public double Min, Max; public double[] V; }
        public class Row                       // one record of a live body: node numbers, floats, constants as they are stored
        {
            public int[] I; public double[] F; public uint[] C;
        }
        public class Joint
        {
            public int Elem, Group, Cell, M;
            public int[] Nodes;
            public double[] W, R, S, Lim, Soft, Soft2, Ang, Str, Rng;
            public uint Hash;
        }
        public class LiveBody
        {
            public double Mass;
            public int Kind, T5, T6;
            public int[] Touch;
            public List<Row> Nodes = new List<Row>(), Quads = new List<Row>(), Hexes = new List<Row>(), Areas = new List<Row>(),
                Bends = new List<Row>(), Shell = new List<Row>(), Points = new List<Row>();
            public List<Joint> Joints = new List<Joint>();
        }
        public class Region { public double[] Frac; public P3[] Shift; public int[] Nodes, Cells; }
        public class CrushTable
        {
            public P3[] Box;                   // least and greatest corner
            public P3[][] Boxes;
            public Region[] Regions;
            public P3[][] Levels;
        }
        public class Skinning { public uint Junk = 0; public List<byte[]> Rows; public List<int[]> Bones, Groups; }

        /// <summary>A finished cage: the core tables, then the secondary ones.</summary>
        public class Crash
        {
            public string[] Names;             // the bones, in the file's order
            public int Mode = 0;                   // 0: a whole car
            public uint Hash;
            public BoneRow[] Rows;
            public List<int[]> Groups = new List<int[]>();          // 11 numbers
            public P3[] Nodes;
            public int[] BodyCell;
            public int[][] Cells;                                   // 8 corners, 6 neighbours, their count, 0
            public List<int[]> GroupNodes = new List<int[]>();      // cell, u, v, w (Verts and Inner too)
            public List<int[]> ShapeGroups = new List<int[]>();
            public List<ShapeRow> Shapes = new List<ShapeRow>();
            public List<int[]> Verts = new List<int[]>(), Inner = new List<int[]>();
            public int[] ChildShape;
            public uint[][] Boxes;                                  // the bits of 8 floats
            public Sheet[] Sheets;                                  // null where a group has none

            public List<Distances> Sdf;
            public List<LiveBody> Live;
            public CrushTable Crush;
            public double[] Tune;
            public Skinning Gpu;
        }

        // ------------------------------------------------------------------------------------------ Python's arithmetic
        /// <summary>sum() of floats: Neumaier's sum, as in Python 3.12 and later.</summary>
        internal struct Total
        {
            double hi, lo;
            public void Add(double x)
            {
                double t = hi + x;
                if (Math.Abs(hi) >= Math.Abs(x)) lo += (hi - t) + x; else lo += (x - t) + hi;
                hi = t;
            }
            public double Value { get { return lo != 0 && !double.IsNaN(lo) && !double.IsInfinity(lo) ? hi + lo : hi; } }
        }
        static double Max(double a, double b) { return b > a ? b : a; }       // the first one when they are equal, as Python's
        static double Min(double a, double b) { return b < a ? b : a; }
        static double Unit(double t) { t = t > 0 ? t : 0; return t < 1 ? t : 1; }      // min(1, max(0, t))
        static double Between01(double t) { return Min(Max(t, 0), 1); }                // min(max(t, 0), 1): keeps a minus zero
        static double F32(double x) { return (double)(float)x; }
        static uint Bits(double x) { return BitConverter.ToUInt32(BitConverter.GetBytes((float)x), 0); }
        static double FromBits(uint u) { return BitConverter.ToSingle(BitConverter.GetBytes(u), 0); }

        // a * b exactly, as the rounded product and what was lost
        static double Product(double a, double b, out double lost)
        {
            double p = a * b, t = 134217729.0 * a, ah = t - (t - a), al = a - ah;
            t = 134217729.0 * b;
            double bh = t - (t - b), bl = b - bh;
            lost = ((ah * bh - p) + ah * bl + al * bh) + al * bl;
            return p;
        }

        /// <summary>round(x, digits) as a whole number of units of the last digit; scale is 10^digits.</summary>
        internal static long Rounded(double x, double scale)
        {
            double lost, p = Product(x, scale, out lost), k = Math.Round(p, MidpointRounding.ToEven), d = p - k;
            if (d == 0.5 && lost > 0) k += 1;
            else if (d == -0.5 && lost < 0) k -= 1;
            return (long)k;
        }

        /// <summary>math.dist of two points.</summary>
        internal static double Dist(P3 p, P3 q)
        {
            double a = Math.Abs(p.X - q.X), b = Math.Abs(p.Y - q.Y), c = Math.Abs(p.Z - q.Z), m = a;
            if (b > m) m = b;
            if (c > m) m = c;
            if (m == 0 || double.IsInfinity(m) || double.IsNaN(m)) return m;
            if (m < 2.2250738585072014e-308) return 2.2250738585072014e-308 * Norm(a / 2.2250738585072014e-308, b / 2.2250738585072014e-308, c / 2.2250738585072014e-308, m / 2.2250738585072014e-308);
            return Norm(a, b, c, m);
        }
        static double Norm(double a, double b, double c, double max)
        {
            int e = (int)((BitConverter.DoubleToInt64Bits(max) >> 52) & 0x7FF) - 1022;
            double scale = BitConverter.Int64BitsToDouble((long)(1023 - e) << 52), csum = 1, f1 = 0, f2 = 0, lost, hi, s;
            for (int i = 0; i < 3; i++)
            {
                double x = (i == 0 ? a : i == 1 ? b : c) * scale;
                hi = Product(x, x, out lost);
                s = csum + hi; f2 += hi - (s - csum); csum = s; f1 += lost;
            }
            double h = Math.Sqrt(csum - 1.0 + (f1 + f2));
            hi = Product(-h, h, out lost);
            s = csum + hi; f2 += hi - (s - csum); csum = s; f1 += lost;
            h += (csum - 1.0 + (f1 + f2)) / (2.0 * h);
            return h / scale;
        }

        /// <summary>A Python set: its members come back in the same order as there.</summary>
        internal class PySet<T> where T : IEquatable<T>
        {
            readonly Func<T, long> hashOf;
            T[] key = new T[8]; long[] hash = new long[8]; byte[] use = new byte[8];      // use: 0 never, 1 taken, 2 taken away
            int mask = 7, fill, used;
            public PySet(Func<T, long> hashOf) { this.hashOf = hashOf; }

            // the member's place, or where it would go: the last place of a removed member on the way, else the first empty one
            int Find(T k, long h, out bool there)
            {
                int left = -1; ulong perturb = (ulong)h; ulong i = perturb & (ulong)mask;
                while (true)
                {
                    int at = (int)i, probes = at + 9 <= mask ? 9 : 0;
                    do
                    {
                        if (use[at] == 0) { there = false; return left >= 0 ? left : at; }
                        if (use[at] == 2) left = at;
                        if (use[at] == 1 && hash[at] == h && key[at].Equals(k)) { there = true; return at; }
                        at++;
                    } while (probes-- > 0);
                    perturb >>= 5; i = (i * 5 + 1 + perturb) & (ulong)mask;
                }
            }
            public bool Has(T k) { bool there; Find(k, hashOf(k), out there); return there; }
            public void Add(T k)
            {
                bool there; long h = hashOf(k); int at = Find(k, h, out there);
                if (there) return;
                bool again = use[at] == 2; key[at] = k; hash[at] = h; use[at] = 1; used++;
                if (again) return;
                fill++;
                if ((long)fill * 5 < (long)mask * 3) return;
                int least = used > 50000 ? used * 2 : used * 4, size = 8;
                while (size <= least) size <<= 1;
                var ok = key; var oh = hash; var ou = use;
                key = new T[size]; hash = new long[size]; use = new byte[size]; mask = size - 1; fill = used;
                for (int j = 0; j < ok.Length; j++)
                    if (ou[j] == 1) { int to = Free(oh[j]); key[to] = ok[j]; hash[to] = oh[j]; use[to] = 1; }
            }
            int Free(long h)
            {
                ulong perturb = (ulong)h; ulong i = perturb & (ulong)mask;
                while (true)
                {
                    int at = (int)i, probes = at + 9 <= mask ? 9 : 0;
                    do { if (use[at] == 0) return at; at++; } while (probes-- > 0);
                    perturb >>= 5; i = (i * 5 + 1 + perturb) & (ulong)mask;
                }
            }
            public void Remove(T k)
            {
                bool there; int at = Find(k, hashOf(k), out there);
                if (there) { use[at] = 2; used--; }
            }
            public List<T> Items()
            {
                var o = new List<T>(used);
                for (int i = 0; i < key.Length; i++) if (use[i] == 1) o.Add(key[i]);
                return o;
            }
        }
        // hash() of a float, an int and a tuple
        static long HashOf(double v)
        {
            if (v == 0) return 0;
            long b = BitConverter.DoubleToInt64Bits(v); int e = (int)((b >> 52) & 0x7FF); ulong f = (ulong)b & 0xFFFFFFFFFFFFFUL;
            if (e == 0) e = 1; else f |= 1UL << 52;
            // |v| = f * 2^(e - 1075), taken modulo 2^61 - 1, where 2^61 is 1
            int s = (e - 1075) % 61; if (s < 0) s += 61;
            const ulong M = (1UL << 61) - 1;
            f = s == 0 ? f : ((f << s) & M) | (f >> (61 - s));
            if (f == M) f = 0;
            long h = b < 0 ? -(long)f : (long)f;
            return h == -1 ? -2 : h;
        }
        static ulong Mix(ulong acc, long lane)
        {
            unchecked
            {
                acc += (ulong)lane * 14029467366897019727UL; acc = (acc << 31) | (acc >> 33);
                return acc * 11400714785074694791UL;
            }
        }
        static long HashEnd(ulong acc, ulong n)
        {
            unchecked { acc += n ^ (2870177450012600261UL ^ 3527539UL); return acc == ulong.MaxValue ? 1546275796 : (long)acc; }
        }
        internal static long HashOf(P3 p) { return HashEnd(Mix(Mix(Mix(2870177450012600261UL, HashOf(p.X)), HashOf(p.Y)), HashOf(p.Z)), 3); }
        internal static long HashOf(Pair p) { return HashEnd(Mix(Mix(2870177450012600261UL, p.A), p.B), 2); }

        internal struct Pair : IEquatable<Pair>
        {
            public int A, B;
            public Pair(int a, int b) { A = a; B = b; }
            public bool Equals(Pair o) { return A == o.A && B == o.B; }
            public override int GetHashCode() { return A * 65599 + B; }
        }
        struct Spot : IEquatable<Spot>            // a point rounded to some digits (and the group it is looked for in)
        {
            readonly long g, x, y, z;
            public Spot(long g, P3 p, double scale) { this.g = g; x = Rounded(p.X, scale); y = Rounded(p.Y, scale); z = Rounded(p.Z, scale); }
            public bool Equals(Spot o) { return g == o.g && x == o.x && y == o.y && z == o.z; }
            public override int GetHashCode() { unchecked { return (int)(((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) + g * 7919); } }
        }

        // ------------------------------------------------------------------------------------------ points
        public struct P3 : IEquatable<P3>
        {
            public double X, Y, Z;
            public P3(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double this[int a]
            {
                get { return a == 0 ? X : a == 1 ? Y : Z; }
                set { if (a == 0) X = value; else if (a == 1) Y = value; else Z = value; }
            }
            public bool Equals(P3 o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public static P3 operator +(P3 a, P3 b) { return new P3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
            public static P3 operator -(P3 a, P3 b) { return new P3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
            public static P3 operator *(P3 a, double s) { return new P3(a.X * s, a.Y * s, a.Z * s); }
        }
        static double Dot(P3 a, P3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        static P3 Cross(P3 a, P3 b) { return new P3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        static double Len(P3 a) { return Math.Sqrt(Dot(a, a)); }
        static P3 Unit(P3 a) { double l = Len(a); return a * (1 / (l == 0 ? 1 : l)); }
        static P3 F32(P3 p) { return new P3(F32(p.X), F32(p.Y), F32(p.Z)); }
        static P3 Pt(double[] p) { return new P3(p[0], p[1], p[2]); }
        static double[] Arr(P3 p) { return new[] { p.X, p.Y, p.Z }; }
        // the least and the greatest corner of some points
        static P3[] Ends(IList<P3> P)
        {
            P3 lo = P[0], hi = P[0];
            for (int i = 1; i < P.Count; i++)
                for (int a = 0; a < 3; a++) { double v = P[i][a]; if (v < lo[a]) lo[a] = v; if (v > hi[a]) hi[a] = v; }
            return new[] { lo, hi };
        }
        static Exception Bad(string why) { return new InvalidDataException("crash cage: " + why); }

        static double[] QMul(double[] a, double[] b)
        {
            double ax = a[0], ay = a[1], az = a[2], aw = a[3], bx = b[0], by = b[1], bz = b[2], bw = b[3];
            return new[] { aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz };
        }
        static P3 QRot(double[] q, P3 p)
        {
            double x = q[0], y = q[1], z = q[2], w = q[3], t0 = 2 * (y * p.Z - z * p.Y), t1 = 2 * (z * p.X - x * p.Z), t2 = 2 * (x * p.Y - y * p.X);
            return new P3(p.X + w * t0 + y * t2 - z * t1, p.Y + w * t1 + z * t0 - x * t2, p.Z + w * t2 + x * t1 - y * t0);
        }

        // ------------------------------------------------------------------------------------------ inside a cell
        // corner k of a cell: u = bit 2, v = bit 1, w = bit 0
        static P3 At(P3[] P, double u, double v, double w)
        {
            double a = 1 - u, b = 1 - v, c = 1 - w, ab = a * b, av = a * v, ub = u * b, uv = u * v;
            double w0 = ab * c, w1 = ab * w, w2 = av * c, w3 = av * w, w4 = ub * c, w5 = ub * w, w6 = uv * c, w7 = uv * w;
            Total x = new Total(), y = new Total(), z = new Total();
            x.Add(w0 * P[0].X); y.Add(w0 * P[0].Y); z.Add(w0 * P[0].Z); x.Add(w1 * P[1].X); y.Add(w1 * P[1].Y); z.Add(w1 * P[1].Z);
            x.Add(w2 * P[2].X); y.Add(w2 * P[2].Y); z.Add(w2 * P[2].Z); x.Add(w3 * P[3].X); y.Add(w3 * P[3].Y); z.Add(w3 * P[3].Z);
            x.Add(w4 * P[4].X); y.Add(w4 * P[4].Y); z.Add(w4 * P[4].Z); x.Add(w5 * P[5].X); y.Add(w5 * P[5].Y); z.Add(w5 * P[5].Z);
            x.Add(w6 * P[6].X); y.Add(w6 * P[6].Y); z.Add(w6 * P[6].Z); x.Add(w7 * P[7].X); y.Add(w7 * P[7].Y); z.Add(w7 * P[7].Z);
            return new P3(x.Value, y.Value, z.Value);
        }
        static P3 Slope(P3[] P, double a, double b, double c, double d, int step)
        {
            // one column of the cell's derivative: four weights, each against the corner on the other side
            Total x = new Total(), y = new Total(), z = new Total();
            for (int k = 0; k < 8; k++)
            {
                int side = step == 4 ? k & 3 : step == 2 ? (k >> 1 & 2) | (k & 1) : k >> 1;
                double f = side == 0 ? a : side == 1 ? b : side == 2 ? c : d;
                if ((k & step) == 0) f = -f;
                x.Add(f * P[k].X); y.Add(f * P[k].Y); z.Add(f * P[k].Z);
            }
            return new P3(x.Value, y.Value, z.Value);
        }
        static double Det(double a0, double a1, double a2, double b0, double b1, double b2, double c0, double c1, double c2)
        {
            return a0 * (b1 * c2 - b2 * c1) - a1 * (b0 * c2 - b2 * c0) + a2 * (b0 * c1 - b1 * c0);
        }
        /// <summary>The place in a cell nearest to a point (its fractions), and how far that is from it.</summary>
        static double Solve(P3[] P, P3 x, int it, out P3 place)
        {
            double u = 0.5, v = 0.5, w = 0.5;
            for (int n = 0; n < it; n++)
            {
                double a = 1 - u, b = 1 - v, c = 1 - w;
                P3 f = At(P, u, v, w) - x;
                P3 du = Slope(P, b * c, b * w, v * c, v * w, 4), dv = Slope(P, a * c, a * w, u * c, u * w, 2), dw = Slope(P, a * b, a * v, u * b, u * v, 1);
                double det = Det(du.X, dv.X, dw.X, du.Y, dv.Y, dw.Y, du.Z, dv.Z, dw.Z);
                if (Math.Abs(det) < 1e-14) break;
                double s0 = Det(-f.X, dv.X, dw.X, -f.Y, dv.Y, dw.Y, -f.Z, dv.Z, dw.Z) / det, s1 = Det(du.X, -f.X, dw.X, du.Y, -f.Y, dw.Y, du.Z, -f.Z, dw.Z) / det,
                    s2 = Det(du.X, dv.X, -f.X, du.Y, dv.Y, -f.Y, du.Z, dv.Z, -f.Z) / det;
                u = Unit(u + s0); v = Unit(v + s1); w = Unit(w + s2);
                if (Max(Max(Math.Abs(s0), Math.Abs(s1)), Math.Abs(s2)) < 1e-9) break;
            }
            place = new P3(u, v, w);
            return Dist(At(P, u, v, w), x);
        }
        static int Q16(double x) { double t = x * 65535; return t >= None ? None : t <= 0 ? 0 : (int)t; }
        static int[] Packed(int c, P3 s) { return new[] { c, Q16(s.X), Q16(s.Y), Q16(s.Z) }; }

        static P3[] Corners(IList<P3> nodes, int[] cell)
        {
            var P = new P3[8];
            for (int i = 0; i < 8; i++) P[i] = nodes[cell[i]];
            return P;
        }
        // cell, u, v, w: the first cell of the range that holds the point, else the nearest one
        static int[] Place(IList<P3> nodes, IList<int[]> cells, int first, int count, P3 p)
        {
            double best = 0; int bc = -1; P3 bs = new P3(), s;
            for (int near = 1; near >= 0; near--)
                for (int c = first; c < first + count; c++)
                {
                    var P = Corners(nodes, cells[c]);
                    if (near == 1)
                    {
                        var e = Ends(P); bool outside = false;
                        for (int a = 0; a < 3 && !outside; a++) outside = p[a] < e[0][a] - 1e-4 || p[a] > e[1][a] + 1e-4;
                        if (outside) continue;
                    }
                    double d = Solve(P, p, 25, out s);
                    if (d < 1e-5) return Packed(c, s);
                    if (near == 0 && (bc < 0 || d < best)) { best = d; bc = c; bs = s; }
                }
            if (bc < 0) throw Bad("a group without cells");
            return Packed(bc, bs);
        }

        // ------------------------------------------------------------------------------------------ bone names
        static Dictionary<string, string> habits;
        static bool Habit(string low, char what)
        {
            var h = habits;
            if (h == null)
            {
                h = new Dictionary<string, string>(StringComparer.Ordinal); string kind = "";
                foreach (string row in CageNames.Table)
                    if (row[0] != ' ') kind = row;
                    else foreach (string n in row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) h[n] = kind;
                habits = h;
            }
            string k;
            return h.TryGetValue(low, out k) && k.IndexOf(what) >= 0;
        }
        static bool Wanted(string low) { return Habit(low, 'o') || low == "mirror_l" || low == "mirror_r"; }
        static bool Starts(string s, string with) { return s.StartsWith(with, StringComparison.Ordinal); }
        static bool Starts(string s, string[] with) { foreach (string w in with) if (Starts(s, w)) return true; return false; }
        static uint Joaat(byte[] s)
        {
            unchecked
            {
                uint h = 0;
                foreach (byte c in s) { h += c; h += h << 10; h ^= h >> 6; }
                h += h << 3; h ^= h >> 11; return h + (h << 15);
            }
        }

        // ------------------------------------------------------------------------------------------ the car file without a cage
        class Kid                               // a collision shape of the file, as the core and as the secondary tables see it
        {
            public int Group, Bone, Comp, Type = -1;
            public double[] Pos, Rot, Size;
            public List<P3> V = new List<P3>(), Inner = new List<P3>();
            public double Mass;
            public int BoneB; public List<P3> VB = new List<P3>(); public List<int[]> Tris = new List<int[]>();
        }
        class FileReader
        {
            public readonly byte[] D; readonly int vs;
            public FileReader(byte[] d)
            {
                D = d;
                if (d.Length < 16 || BitConverter.ToUInt32(d, 0) != 0x38435352) throw Bad("not a car file");
                vs = (int)(BitConverter.ToUInt32(d, 8) & 0x7FFFFFF0);
            }
            public int Ptr(int o)
            {
                ulong q = BitConverter.ToUInt64(D, o);
                if (q == 0) return -1;
                return 16 + (int)(q & 0xFFFFFFF) + ((q >> 28) == 6 ? vs : 0);
            }
            public int U16(int o) { return BitConverter.ToUInt16(D, o); }
            public int S16(int o) { return BitConverter.ToInt16(D, o); }
            public int I32(int o) { return BitConverter.ToInt32(D, o); }
            public double F(int o) { return BitConverter.ToSingle(D, o); }
            public double[] Fs(int o, int n) { var r = new double[n]; for (int i = 0; i < n; i++) r[i] = F(o + 4 * i); return r; }
        }

        /// <summary>The bones of a car file, in its order.</summary>
        public static List<Bone> ReadBones(byte[] file)
        {
            var f = new FileReader(file); int sk = f.Ptr(f.Ptr(16 + 0x18) + 0x18), bo = f.Ptr(sk + 0x28), n = f.U16(sk + 0x6C); var o = new List<Bone>();
            for (int i = 0; i < n; i++)
            {
                int b = bo + 0x50 * i, a = f.Ptr(b + 0x30), e = a; string name = "";
                if (a >= 0) { while (file[e] != 0) e++; name = Encoding.UTF8.GetString(file, a, e - a); }
                o.Add(new Bone { Name = name, Parent = f.S16(b + 0x46), Rot = f.Fs(b, 4), Pos = f.Fs(b + 16, 3) });
            }
            return o;
        }

        static P3 Through(double[] M, P3 p)
        {
            return new P3(p.X * M[0] + p.Y * M[4] + p.Z * M[8] + M[12], p.X * M[1] + p.Y * M[5] + p.Z * M[9] + M[13], p.X * M[2] + p.Y * M[6] + p.Z * M[10] + M[14]);
        }
        static List<Kid> ReadKids(byte[] file)
        {
            var f = new FileReader(file); var o = new List<Kid>(); int cr = f.Ptr(16 + 0x28);
            if (cr < 0) return o;
            int ar = f.Ptr(16 + 0x10), co = ar < 0 ? -1 : f.Ptr(ar + 0x20), ch = co < 0 ? -1 : f.Ptr(co + 0x70), tm = co < 0 ? -1 : f.Ptr(co + 0x78), gr = f.Ptr(16 + 0x20), n = f.U16(16 + 0x36);
            for (int i = 0; i < n; i++)
            {
                int row = cr + 80 * i; var k = new Kid { Group = f.U16(row + 0x48), Comp = f.U16(row + 0x4A), Rot = f.Fs(row, 4), Pos = f.Fs(row + 16, 3), Mass = f.F(row + 0x2C) }; o.Add(k);
                k.Bone = f.U16(gr + 0x70 * k.Group + 0x10); k.BoneB = f.I32(gr + 0x70 * k.Group + 0x10);
                if (k.Comp != None && ch >= 0)
                {
                    int b = f.Ptr(ch + 8 * k.Comp); k.Type = f.D[b + 0x10]; k.Size = f.Fs(b + 0x20, 3);
                    if (k.Type == 4)
                    {
                        double[] M = f.Fs(tm + 64 * k.Comp, 16), q = f.Fs(b + 0x90, 3), c = f.Fs(b + 0xA0, 3); int a = f.Ptr(b + 0xB0), m = f.I32(b + 0xD0);
                        for (int j = 0; j < m; j++) k.V.Add(Through(M, Small(f, a + 6 * j, q, c)));
                        a = f.Ptr(b + 0x78); m = f.I32(b + 0x84);
                        for (int j = 0; j < m; j++) k.Inner.Add(Through(M, Small(f, a + 6 * j, q, c)));
                    }
                }
                // the secondary tables take the shape at the child's own place in the list
                int s = ch < 0 ? -1 : f.Ptr(ch + 8 * i);
                if (s < 0 || f.D[s + 0x10] != 4) continue;
                {
                    double[] M = f.Fs(tm + 64 * i, 16), q = f.Fs(s + 0x90, 3), c = f.Fs(s + 0xA0, 3); int a = f.Ptr(s + 0xB0), m = f.I32(s + 0xD0), t = f.Ptr(s + 0x88), nt = f.I32(s + 0xD4);
                    for (int j = 0; j < m; j++)
                    {
                        P3 p = Small(f, a + 6 * j, q, c), r = new P3();
                        for (int e = 0; e < 3; e++) { var z = new Total(); z.Add(p.X * M[e]); z.Add(p.Y * M[4 + e]); z.Add(p.Z * M[8 + e]); r[e] = z.Value + M[12 + e]; }
                        k.VB.Add(r);
                    }
                    for (int j = 0; j < nt; j++) k.Tris.Add(new[] { f.U16(t + 16 * j + 4), f.U16(t + 16 * j + 6), f.U16(t + 16 * j + 8) });
                }
            }
            return o;
        }
        static P3 Small(FileReader f, int at, double[] q, double[] c) { return new P3(f.S16(at) * q[0] + c[0], f.S16(at + 2) * q[1] + c[1], f.S16(at + 4) * q[2] + c[2]); }

        // ------------------------------------------------------------------------------------------ cells round the car's parts
        class Lattice { public int Bone; public List<P3> Nodes; public List<int[]> Cells; public bool? Twin; public bool Empty; }

        /// <summary>
        /// The groups of a game car's cage, in its order. A garage part holds the NUMBER of the group it rides on and takes as
        /// many nodes from there as that game car's group has: with other numbers or fewer nodes the game reads past the end
        /// (seen: a garage exhaust, which rides on group 44, crashed the game). So a car that takes a game car's garage parts
        /// has its groups numbered and divided the same.
        /// </summary>
        public class Frame
        {
            public class Group { public string Bone; public List<P3> Nodes; public List<int[]> Cells; public bool Twin; public P3 Shift; public bool Moved; }
            public readonly List<Group> Groups = new List<Group>();
            readonly List<Bone> bones; readonly int[] at;
            public Frame(byte[] file)
            {
                var f = new FileReader(file); int c = f.Ptr(16 + 0xA0); bones = ReadBones(file); at = new int[bones.Count];
                if (c < 0) return;
                int g = f.Ptr(c + 0x30), n = f.U16(c + 0x38), no = f.Ptr(c + 0x40), ce = f.Ptr(c + 0x60);
                for (int i = 0; i < at.Length; i++) at[i] = -1;
                for (int i = 0; i < n; i++)
                {
                    int r = g + 22 * i, fl = f.U16(r), first = f.U16(r + 6);
                    if ((fl & 16) != 0) break;                 // the detached halves follow, in the same order
                    var e = new Group { Bone = bones[f.U16(r + 12)].Name.ToLowerInvariant(), Twin = (fl & 8) != 0, Nodes = new List<P3>(), Cells = new List<int[]>() };
                    for (int k = 0; k < f.U16(r + 4); k++) e.Nodes.Add(Pt(f.Fs(no + 12 * (first + k), 3)));
                    for (int k = 0; k < f.U16(r + 8); k++) { var q = new int[8]; for (int j = 0; j < 8; j++) q[j] = f.U16(ce + 32 * (f.U16(r + 10) + k) + 2 * j) - first; e.Cells.Add(q); }
                    at[f.U16(r + 12)] = Groups.Count; Groups.Add(e);
                }
            }
            /// <summary>The bones the groups belong to, by name.</summary>
            public IEnumerable<string> Owners { get { foreach (var g in Groups) yield return g.Bone; } }
            /// <summary>A bone the garage hangs parts on now stands elsewhere: the nodes it rides on go with it, so the part keeps its shape.</summary>
            public void Move(IDictionary<string, P3> shifts)
            {
                var sum = new P3[Groups.Count]; var many = new int[Groups.Count];
                for (int i = 0; i < bones.Count; i++)
                {
                    P3 d; if (!shifts.TryGetValue(bones[i].Name, out d)) continue;
                    int b = i; while (b >= 0 && at[b] < 0) b = bones[b].Parent;
                    if (b < 0) continue;
                    sum[at[b]] = sum[at[b]] + d; many[at[b]]++;
                }
                for (int i = 0; i < many.Length; i++) if (many[i] > 0) { Groups[i].Moved = true; Groups[i].Shift = sum[i] * (1.0 / many[i]); }
            }
        }
        static bool SameCells(List<int[]> a, List<int[]> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) for (int j = 0; j < 8; j++) if (a[i][j] != b[i][j]) return false;
            return true;
        }
        static List<P3> Stretched(List<P3> from, P3[] a, P3[] b)      // from box a to box b
        {
            return from.ConvertAll(p =>
            {
                var q = new P3(); for (int k = 0; k < 3; k++) { double w = a[1][k] - a[0][k]; q[k] = w < 1e-6 ? p[k] - a[0][k] + b[0][k] : b[0][k] + (p[k] - a[0][k]) / w * (b[1][k] - b[0][k]); }
                return q;
            });
        }
        // Where every node of a full block of cells stands in it, counted along the corners' three ways (null: not a full block).
        static int[][] Places(List<int[]> cells, int nodes, out int[] size)
        {
            var at = new int[nodes][]; size = null; var todo = new Queue<int>(); var seen = new bool[cells.Count]; var of = new List<int>[nodes];
            for (int n = 0; n < nodes; n++) of[n] = new List<int>();
            for (int c = 0; c < cells.Count; c++) foreach (int n in cells[c]) of[n].Add(c);
            if (cells.Count == 0) return null;
            at[cells[0][0]] = new int[3]; todo.Enqueue(0); seen[0] = true;
            while (todo.Count > 0)
            {
                var c = cells[todo.Dequeue()]; int k = 0; while (at[c[k]] == null) k++;
                int[] o = { at[c[k]][0] - (k >> 2), at[c[k]][1] - (k >> 1 & 1), at[c[k]][2] - (k & 1) };
                for (int q = 0; q < 8; q++)
                {
                    int[] p = { o[0] + (q >> 2), o[1] + (q >> 1 & 1), o[2] + (q & 1) }, was = at[c[q]];
                    if (was == null) at[c[q]] = p; else if (was[0] != p[0] || was[1] != p[1] || was[2] != p[2]) return null;
                    foreach (int x in of[c[q]]) if (!seen[x]) { seen[x] = true; todo.Enqueue(x); }
                }
            }
            if (Array.Exists(at, p => p == null)) return null;
            int[] lo = { int.MaxValue, int.MaxValue, int.MaxValue }, hi = { int.MinValue, int.MinValue, int.MinValue };
            foreach (var p in at) for (int i = 0; i < 3; i++) { lo[i] = Math.Min(lo[i], p[i]); hi[i] = Math.Max(hi[i], p[i]); }
            foreach (var p in at) for (int i = 0; i < 3; i++) p[i] -= lo[i];
            size = new[] { hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2] };
            return size[0] * size[1] * size[2] == cells.Count && (size[0] + 1) * (size[1] + 1) * (size[2] + 1) == nodes ? at : null;
        }
        // The groups of the game's cars made of the body's cells (doors, engine, hatch, exhaust) stand on the body's very nodes, in
        // every game car looked at. Nodes of their own beside the body's tear such a part out of shape at the first dent: seen, a
        // pickup whose doors, bonnet and engine were wrecked by a bump at 14 km/h.
        // So such a group takes the body's nodes, at the place in the body where its cells hold the most of the model's part.
        static List<P3> OnBody(Frame.Group g, List<P3> gameBody, int[][] at, int[] size, List<P3> body, List<P3> part)
        {
            var on = new int[g.Nodes.Count][];
            for (int n = 0; n < on.Length; n++)
            {
                int b = gameBody.FindIndex(p => Dist(p, g.Nodes[n]) < 0.004); if (b < 0) return null;
                on[n] = at[b];
            }
            var node = new Dictionary<int, P3>(); for (int b = 0; b < at.Length; b++) node[at[b][0] << 20 | at[b][1] << 10 | at[b][2]] = body[b];
            Func<int, int, int, List<P3>> moved = (x, y, z) =>
            {
                var r = new List<P3>();
                foreach (var p in on)
                {
                    int a = p[0] + x, b = p[1] + y, c = p[2] + z; if (a < 0 || b < 0 || c < 0 || a > size[0] || b > size[1] || c > size[2]) return null;
                    r.Add(node[a << 20 | b << 10 | c]);
                }
                return r;
            };
            var best = moved(0, 0, 0); if (part == null) return best;
            var e = Ends(part); double top = -1; int far = 0;
            for (int x = -size[0]; x <= size[0]; x++) for (int y = -size[1]; y <= size[1]; y++) for (int z = -size[2]; z <= size[2]; z++)
                    {
                        var r = moved(x, y, z); if (r == null) continue;
                        double held = 0; int d = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
                        foreach (var c in g.Cells)
                        {
                            P3 l = r[c[2]], h = r[c[5]]; double v = 1;      // corner 2: low y, low x, low z; corner 5: the other end
                            for (int i = 0; i < 3; i++) v *= Math.Max(0, Math.Min(h[i], e[1][i]) - Math.Max(l[i], e[0][i]));
                            held += v;
                        }
                        if (held > top + 1e-6 || held > top - 1e-6 && d < far) { top = Math.Max(top, held); far = d; best = r; }
                    }
            return best;
        }
        // the car's own groups put in the order, and divided the way, of the game car's
        static List<Lattice> Framed(List<Lattice> own, Frame frame, string[] low, IList<string> notes)
        {
            var o = new List<Lattice>(); var used = new HashSet<int>(); int same = 0, cut = 0, empty = 0;
            P3[] from = Ends(frame.Groups[0].Nodes), to = Ends(own[0].Nodes); int[] size; int onBody = 0;
            var whole = Places(frame.Groups[0].Cells, frame.Groups[0].Nodes.Count, out size); List<P3> body = null;
            if (whole != null)
            {
                double[] U = Steps(to[0].Y, to[1].Y, size[0]), V = Steps(to[1].X, to[0].X, size[1]), W = Steps(to[0].Z, to[1].Z, size[2]);
                body = new List<P3>(Array.ConvertAll(whole, q => new P3(V[q[1]], U[q[0]], W[q[2]])));
            }
            foreach (var g in frame.Groups)
            {
                int b = o.Count == 0 ? 0 : Array.IndexOf(low, g.Bone); if (b < 0) throw Bad("no bone " + g.Bone + " for a group of the garage's");
                var mine = own.Find(l => l.Bone == b); Lattice r; List<P3> nodes = null;
                if (body != null) nodes = b == 0 ? body : OnBody(g, frame.Groups[0].Nodes, whole, size, body, mine == null ? null : mine.Nodes);
                if (nodes != null) { r = new Lattice { Bone = b, Cells = g.Cells, Nodes = nodes, Empty = mine == null }; onBody++; }
                else if (mine != null && mine.Nodes.Count == g.Nodes.Count && SameCells(mine.Cells, g.Cells)) { r = mine; same++; }
                else if (mine != null) { r = new Lattice { Bone = b, Cells = g.Cells, Nodes = Stretched(g.Nodes, Ends(g.Nodes), Ends(mine.Nodes)) }; cut++; }
                else { r = new Lattice { Bone = b, Cells = g.Cells, Nodes = g.Moved ? g.Nodes.ConvertAll(p => p + g.Shift) : Stretched(g.Nodes, from, to), Empty = true }; empty++; }
                r.Twin = g.Twin; used.Add(b); o.Add(r);
            }
            if (notes != null)
            {
                notes.Add(string.Format("groups numbered as the garage's: {3} on the body's own nodes, {0} as they were, {1} divided anew, {2} without anything of the model's", same, cut, empty, onBody));
                foreach (var l in own) if (!used.Contains(l.Bone)) notes.Add("no group of its own: " + low[l.Bone]);
            }
            return o;
        }

        static double[] Steps(double lo, double hi, int n)
        {
            var o = new double[n + 1];
            for (int i = 0; i <= n; i++) o[i] = lo + (hi - lo) * i / n;
            return o;
        }
        // a regular block: its nodes as step numbers, in the order they are first used, and its cells
        static void Block(int nu, int nv, int nw, Func<int, int, int, bool> take, out List<int[]> P, out List<int[]> C)
        {
            P = new List<int[]>(); C = new List<int[]>(); var ix = new Dictionary<int, int>();
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                    for (int k = 0; k < nw; k++)
                    {
                        if (take != null && !take(i, j, k)) continue;
                        var c = new int[8];
                        for (int q = 0; q < 8; q++)
                        {
                            int a = i + (q >> 2), b = j + (q >> 1 & 1), d = k + (q & 1), key = a << 20 | b << 10 | d, n;
                            if (!ix.TryGetValue(key, out n)) { ix[key] = n = P.Count; P.Add(new[] { a, b, d }); }
                            c[q] = n;
                        }
                        C.Add(c);
                    }
        }
        static readonly string[] Volume = { "door_", "engineblock", "exhaust_", "wheel_", "axle_", "hatch" };      // groups made of the body's own cells
        static readonly string[] PlanKey = { "bonnet", "boot", "wing", "bumper", "sill", "sllis", "splitter", "skirt", "sidestep" };
        static readonly int[][] PlanCells = { new[] { 4, 4 }, new[] { 3, 3 }, new[] { 2, 2 }, new[] { 3, 1 }, new[] { 2, 1 }, new[] { 2, 1 }, new[] { 2, 1 }, new[] { 2, 1 }, new[] { 2, 1 } };
        static readonly string[] AxesKey = { "bonnet", "wing", "bumper", "seat_back" };
        static readonly int[][] AxesOf = { new[] { 0, 1, 1, 1, 2, 1 }, new[] { 1, 1, 2, 1, 0, 1 }, new[] { 0, 1, 2, -1, 1, 1 }, new[] { 2, 1, 0, -1, 1, -1 } };
        static P3 Corner(double[] t, int at) { return new P3(t[at], t[at + 1], t[at + 2]); }

        // points on the triangles, about `step` apart
        static List<P3> Samples(List<double[]> parts, double step)
        {
            var o = new List<P3>(); long total = 0;
            foreach (var t in parts) total += t.Length / 9;
            long sk = Math.Max(1, total / 20000), g = 0;
            foreach (var t in parts)
                for (int i = 0; i + 9 <= t.Length; i += 9, g++)
                {
                    if (g % sk != 0) continue;
                    P3 a = Corner(t, i), b = Corner(t, i + 3), c = Corner(t, i + 6);
                    int n = (int)Math.Min(12, Math.Max(1, Math.Ceiling(Max(Max(Dist(a, b), Dist(b, c)), Dist(c, a)) / step)));
                    for (int q = 0; q <= n; q++)
                        for (int r = 0; r <= n - q; r++)
                        {
                            double s = (double)q / n, u = (double)r / n;
                            o.Add(new P3(a.X + s * (b.X - a.X) + u * (c.X - a.X), a.Y + s * (b.Y - a.Y) + u * (c.Y - a.Y), a.Z + s * (b.Z - a.Z) + u * (c.Z - a.Z)));
                        }
                }
            return o;
        }
        static int RoundInt(double x) { return (int)Math.Round(x, MidpointRounding.ToEven); }
        static double Sum2(double a, double b) { var t = new Total(); t.Add(a); t.Add(b); return t.Value; }

        // The groups of cells: a grid round the body, blocks of its cells for the doors, the engine and the exhaust, fitted
        // sheets for the bonnet, the boot and the wings, boxes for the rest.
        static List<Lattice> Lattices(IDictionary<string, double[]> tris, string[] low, int[] par, IList<string> notes)
        {
            const double pad = 0.01; double[] margin = { 0.10, 0.05, 0.06 }; int N = low.Length;
            var T = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (var kv in tris) if (kv.Value != null && kv.Value.Length >= 9) T[kv.Key.ToLowerInvariant()] = kv.Value;
            if (T.Count == 0) throw Bad("the model has no triangles");
            var kid = new List<int>[N];
            for (int i = 0; i < N; i++) kid[i] = new List<int>();
            for (int i = 0; i < N; i++) if (par[i] >= 0) kid[par[i]].Add(i);
            Func<int, List<int>> tree = null;
            tree = b => { var r = new List<int> { b }; foreach (int k in kid[b]) r.AddRange(tree(k)); return r; };
            var has = new List<int>(); var H = new HashSet<int>();
            for (int b = 1; b < N; b++) if (Wanted(low[b]) && tree(b).Exists(x => T.ContainsKey(low[x]))) { has.Add(b); H.Add(b); }
            Func<int, List<double[]>> stuff = b =>
            {
                var r = new List<double[]>(); var st = new List<int> { b }; double[] t;
                while (st.Count > 0)
                {
                    int x = st[st.Count - 1]; st.RemoveAt(st.Count - 1);
                    if (T.TryGetValue(low[x], out t)) r.Add(t);
                    foreach (int k in kid[x]) if (!H.Contains(k)) st.Add(k);
                }
                if (r.Count == 0) foreach (int x in tree(b)) if (T.TryGetValue(low[x], out t)) r.Add(t);
                return r;
            };
            // the car's size without its few outermost points
            var all = new[] { new List<double>(), new List<double>(), new List<double>() };
            foreach (var t in T.Values)
            {
                int n = t.Length / 9, sk = Math.Max(1, n / 20000);
                for (int i = 0; i < n; i += sk) for (int c = 0; c < 9; c++) all[c % 3].Add(t[9 * i + c]);
            }
            double[] lo = new double[3], hi = new double[3], L = new double[3];
            for (int a = 0; a < 3; a++)
            {
                var v = all[a]; v.Sort(); int n = v.Count; double q0 = v[(int)(n * .0005)], q1 = v[Math.Min(n - 1, (int)(n * .9995))], m = margin[a];
                lo[a] = Max(v[0] - m, q0 - 3 * m); hi[a] = Min(v[n - 1] + m, q1 + 3 * m); L[a] = hi[a] - lo[a];
            }
            int[] nb = { Math.Min(9, Math.Max(4, RoundInt(L[1] / 1.05))), L[0] < 2.6 ? 3 : Math.Min(5, RoundInt(L[0] / 0.75)), L[2] < 2.05 ? 2 : Math.Min(5, RoundInt(L[2] / 0.75)) };
            double[] U = Steps(lo[1], hi[1], nb[0]), V = Steps(hi[0], lo[0], nb[1]), W = Steps(lo[2], hi[2], nb[2]);      // u = +y, v = -x, w = +z
            Func<int[], P3> xyz = q => new P3(V[q[1]], U[q[0]], W[q[2]]);
            List<int[]> P, C; var o = new List<Lattice>();
            Block(nb[0], nb[1], nb[2], null, out P, out C); o.Add(new Lattice { Bone = 0, Nodes = P.ConvertAll(q => xyz(q)), Cells = C });
            if (notes != null) notes.Add(string.Format(CultureInfo.InvariantCulture, "body {0}x{1}x{2} cells of {3:F2} x {4:F2} x {5:F2} m", nb[0], nb[1], nb[2], U[1] - U[0], V[0] - V[1], W[1] - W[0]));
            Func<double, double[], int, int> step1 = (x, A, n) => Math.Min(n - 1, Math.Max(0, (int)((x - A[0]) / (A[A.Length - 1] - A[0]) * n)));
            foreach (int b in has)
            {
                var S = stuff(b); string nm = low[b];
                if (Starts(nm, Volume))
                {
                    var cnt = new int[nb[0], nb[1], nb[2]]; var Q = Samples(S, 0.12); int[] r0 = { 99, 99, 99 }, r1 = { -1, -1, -1 };
                    foreach (var p in Q) cnt[step1(p.Y, U, nb[0]), step1(p.X, V, nb[1]), step1(p.Z, W, nb[2])]++;
                    for (int i = 0; i < nb[0]; i++) for (int j = 0; j < nb[1]; j++) for (int k = 0; k < nb[2]; k++)
                            if (cnt[i, j, k] > 0 && cnt[i, j, k] >= 0.02 * Q.Count)
                            { r0[0] = Math.Min(r0[0], i); r1[0] = Math.Max(r1[0], i); r0[1] = Math.Min(r0[1], j); r1[1] = Math.Max(r1[1], j); r0[2] = Math.Min(r0[2], k); r1[2] = Math.Max(r1[2], k); }
                    if (r1[0] < 0) throw Bad("no cell holds enough of " + nm);
                    Block(nb[0], nb[1], nb[2], (i, j, k) => r0[0] <= i && i <= r1[0] && r0[1] <= j && j <= r1[1] && r0[2] <= k && k <= r1[2], out P, out C);
                    o.Add(new Lattice { Bone = b, Nodes = P.ConvertAll(q => xyz(q)), Cells = C }); continue;
                }
                int key = Array.FindIndex(PlanKey, k => Starts(nm, k)), axk = Array.FindIndex(AxesKey, k => Starts(nm, k)); string kn = key < 0 ? "" : PlanKey[key]; int nt = 0;
                var set = new PySet<P3>(HashOf);
                foreach (var t in S) { nt += t.Length / 9; for (int i = 0; i + 3 <= t.Length; i += 3) set.Add(Corner(t, i)); }
                var pts = set.Items(); var ends = Ends(pts); P3 l = ends[0], h = ends[1]; int[] ax = axk < 0 ? null : AxesOf[axk];
                if (kn == "boot")                 // a lid lies flat, a tailgate stands
                {
                    var A = new double[3];
                    foreach (var t in S)
                        for (int i = 0; i + 9 <= t.Length; i += 9)
                        {
                            P3 a = Corner(t, i), e = Corner(t, i + 3) - a, f = Corner(t, i + 6) - a;
                            for (int k = 0; k < 3; k++) A[k] += Math.Abs(e[(k + 1) % 3] * f[(k + 2) % 3] - e[(k + 2) % 3] * f[(k + 1) % 3]);
                        }
                    ax = A[2] >= A[1] ? AxesOf[0] : AxesOf[2];
                }
                if (ax == null)
                {
                    int[] s = { 0, 1, 2 };        // longest side first, equal ones as they stand
                    for (int i = 1; i < 3; i++) for (int j = i; j > 0 && l[s[j]] - h[s[j]] < l[s[j - 1]] - h[s[j - 1]]; j--) { int x = s[j]; s[j] = s[j - 1]; s[j - 1] = x; }
                    bool odd = (s[1] - s[0] + 3) % 3 == 1; ax = new[] { s[0], 1, s[1], odd ? 1 : -1, s[2], 1 };
                }
                int[] c2 = kn == "bumper" && nt > 0 && h.X - l.X > 2.3 ? new[] { 4, 1 } : key < 0 ? new[] { 1, 1 } : PlanCells[key];
                double[] r_0 = new double[3], r_1 = new double[3];
                for (int i = 0; i < 3; i++)
                {
                    int a = ax[2 * i], s = ax[2 * i + 1];
                    if (s > 0) { r_0[i] = l[a] - pad; r_1[i] = h[a] + pad; } else { r_0[i] = h[a] + pad; r_1[i] = l[a] - pad; }
                    if (Math.Abs(r_1[i] - r_0[i]) < 0.04) { double m = Sum2(r_0[i], r_1[i]) / 2, d = s > 0 ? 0.02 : -0.02; r_0[i] = m - d; r_1[i] = m + d; }
                }
                double[] us = Steps(r_0[0], r_1[0], c2[0]), vs = Steps(r_0[1], r_1[1], c2[1]); Block(c2[0], c2[1], 1, null, out P, out C); double[, ,] z = null;
                if (kn == "bonnet" || kn == "boot" || kn == "wing") z = Fitted(pts, us, vs, ax, c2, pad);      // one layer that follows the panel
                var nodes = new List<P3>();
                foreach (var q in P)
                {
                    var p = new P3(); p[ax[0]] = us[q[0]]; p[ax[2]] = vs[q[1]]; p[ax[4]] = z != null ? z[q[0], q[1], q[2]] : q[2] == 0 ? r_0[2] : r_1[2]; nodes.Add(p);
                }
                o.Add(new Lattice { Bone = b, Nodes = nodes, Cells = C });
            }
            return o;
        }
        // the low and the high side of a one-layer panel at every step
        static double[, ,] Fitted(List<P3> pts, double[] us, double[] vs, int[] ax, int[] c2, double pad)
        {
            var z = new double[c2[0] + 1, c2[1] + 1, 2]; int step = Math.Max(1, pts.Count / 5000); int uu = ax[0], vv = ax[2], ww = ax[4]; var loc = new List<P3>();
            for (int i = 0; i < pts.Count; i += step)
            {
                P3 p = pts[i]; loc.Add(new P3((p[uu] - us[0]) / (us[us.Length - 1] - us[0]) * c2[0], (p[vv] - vs[0]) / (vs[vs.Length - 1] - vs[0]) * c2[1], p[ww]));
            }
            for (int i = 0; i <= c2[0]; i++)
                for (int j = 0; j <= c2[1]; j++)
                {
                    double a = 0, b = 0; bool any = false;
                    for (double r = 0.5; !any; r += 0.25)
                        foreach (var q in loc)
                            if (Math.Abs(q.X - i) <= r && Math.Abs(q.Y - j) <= r)
                            {
                                if (!any) { a = b = q.Z; any = true; }
                                else if (q.Z < a) a = q.Z;
                                else if (q.Z > b) b = q.Z;
                            }
                    a -= pad; b += pad;
                    if (b - a < 0.05) { double m = Sum2(a, b) / 2; a = m - 0.025; b = m + 0.025; }
                    z[i, j, 0] = a; z[i, j, 1] = b;
                }
            for (int turn = 0; turn < 40; turn++)      // push the corners out until every point is inside
            {
                var push = new double[c2[0] + 1, c2[1] + 1, 2]; bool any = false; var k = new double[4];
                foreach (var q in loc)
                {
                    int i = Math.Min(c2[0] - 1, (int)q.X), j = Math.Min(c2[1] - 1, (int)q.Y); double s = q.X - i, t = q.Y - j;
                    k[0] = (1 - s) * (1 - t); k[1] = s * (1 - t); k[2] = (1 - s) * t; k[3] = s * t;
                    for (int e = 0; e < 2; e++)
                    {
                        var sum = new Total();
                        for (int c = 0; c < 4; c++) sum.Add(z[i + (c & 1), j + (c >> 1), e] * k[c]);
                        double d = (e == 0 ? -1 : 1) * (q.Z - sum.Value) + pad / 2;
                        if (!(d > 0)) continue;
                        any = true;
                        for (int c = 0; c < 4; c++) push[i + (c & 1), j + (c >> 1), e] = Max(push[i + (c & 1), j + (c >> 1), e], d * k[c]);
                    }
                }
                if (!any) break;
                for (int i = 0; i <= c2[0]; i++) for (int j = 0; j <= c2[1]; j++) { z[i, j, 0] += -push[i, j, 0]; z[i, j, 1] += push[i, j, 1]; }
            }
            return z;
        }

        // ------------------------------------------------------------------------------------------ the core tables
        static readonly int[][] Faces = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 4, 5 }, new[] { 2, 3, 6, 7 }, new[] { 0, 2, 4, 6 }, new[] { 1, 3, 5, 7 } };
        static readonly string[] Outer = { "bonnet", "boot", "bumper", "wing" };

        // the cells of one group with their neighbours, moved to the group's first node and first cell
        static List<int[]> Neighbours(List<int[]> cells, int n0, int c0)
        {
            var m = new Dictionary<string, List<int>>(StringComparer.Ordinal); var o = new List<int[]>();
            Func<int[], int[], string> name = (c, f) => { var t = new[] { c[f[0]], c[f[1]], c[f[2]], c[f[3]] }; Array.Sort(t); return t[0] + " " + t[1] + " " + t[2] + " " + t[3]; };
            for (int i = 0; i < cells.Count; i++)
                foreach (var f in Faces) { string k = name(cells[i], f); List<int> l; if (!m.TryGetValue(k, out l)) m[k] = l = new List<int>(); l.Add(i); }
            for (int i = 0; i < cells.Count; i++)
            {
                var r = new int[16]; int n = 0;
                for (int k = 0; k < 8; k++) r[k] = cells[i][k] + n0;
                for (int k = 0; k < 6; k++)
                {
                    int j = -1;
                    foreach (int x in m[name(cells[i], Faces[k])]) if (x != i) { j = x; break; }
                    r[8 + k] = j < 0 ? None : j + c0; if (j >= 0) n++;
                }
                r[14] = n; o.Add(r);
            }
            return o;
        }

        static Crash Core(IList<Bone> bones, P3[] place, double[][] rot, List<Lattice> lattices, List<Kid> kids)
        {
            int N = bones.Count; var low = new string[N]; var par = new int[N]; var k = new Crash { Names = new string[N] };
            for (int i = 0; i < N; i++) { k.Names[i] = bones[i].Name; low[i] = bones[i].Name.ToLowerInvariant(); par[i] = bones[i].Parent; }
            int A = lattices.Count; var own = new int[N]; var det = new bool[A]; var tw = new int[A]; var zi = new Dictionary<int, int>(); int twins = 0;
            for (int i = 0; i < N; i++) own[i] = -1;
            for (int i = 0; i < A; i++) { own[lattices[i].Bone] = i; det[i] = i > 0 && (lattices[i].Twin ?? Habit(low[lattices[i].Bone], 't')); tw[i] = det[i] ? A + twins++ : i; }
            Func<int, int> up = b => { do b = par[b]; while (own[b] < 0); return own[b]; };      // the group of the nearest bone above that has one
            for (int i = 0; i < A; i++) if (!lattices[i].Empty && Habit(low[lattices[i].Bone], 'z')) zi[tw[i]] = zi.Count;
            var act = new bool[N];
            for (int b = 0; b < N; b++) act[b] = (own[b] >= 0 && det[own[b]]) || (b > 0 && act[par[b]]);
            var nodes = new List<P3>(); var cells = new List<int[]>(); var G = k.Groups;
            for (int turn = 0; turn < 2; turn++)
                for (int i = 0; i < A; i++)
                {
                    bool t = turn == 1;
                    if (t && !det[i]) continue;
                    var g = lattices[i]; int n0 = nodes.Count, c0 = cells.Count, me = t ? tw[i] : i, p = i == 0 ? None : up(g.Bone), z;
                    foreach (var q in g.Nodes) nodes.Add(F32(q));
                    cells.AddRange(Neighbours(g.Cells, n0, c0));
                    if (t) p = tw[p];
                    string nm = low[g.Bone];
                    int fl = (i == 0 ? 2 : 0) | (zi.ContainsKey(me) ? 4 : 0) | (det[i] ? (t ? 16 : 8) : 0) | (det[i] && !act[par[g.Bone]] ? 32 : 0) | (nm == "mirror_l" || nm == "mirror_r" ? 128 : 0);
                    G.Add(new[] { fl, Habit(nm, 's') ? 2 : 3, g.Nodes.Count, n0, g.Cells.Count, c0, g.Bone, p, zi.TryGetValue(me, out z) ? z : None, None, det[i] ? (t ? i : tw[i]) : None });
                }
            k.Nodes = nodes.ToArray(); k.Cells = cells.ToArray();
            Func<int, P3, int[]> into = (g, p) => Place(k.Nodes, k.Cells, G[g][5], G[g][4], p);
            // bones
            var rig = new bool[N]; uint root = Joaat(Encoding.UTF8.GetBytes(low[0])); k.Rows = new BoneRow[N];
            for (int b = 0; b < N; b++)
            {
                int p = par[b]; bool mine = own[b] >= 0, off = mine && det[own[b]];
                rig[b] = b > 0 && (rig[p] || (!mine && Habit(low[b], 'r')));
                bool held = b > 0 && !rig[p] && low[b] != "chassis_dummy";
                int kind = (held ? 1 : 0) | (act[b] ? 2 : 0) | (off && !act[p] ? 4 : 0) | (rig[b] ? 0x200 : 0) | (b > 0 && (off || (!mine && Habit(low[b], 'j'))) ? 0x400 : 0);
                int g = held ? tw[up(b)] : None; var at = held ? into(g, place[b]) : new[] { None, 0, 0, 0 };
                k.Rows[b] = new BoneRow { Kind = kind, Parent = p < 0 ? None : p, Group = g, Own = mine ? own[b] : None, Cell = at[0], U = at[1], V = at[2], W = at[3], Place = Arr(F32(place[b])), Root = b > 0 ? root : 0,
                    Rot = new[] { F32(rot[b][0]), F32(rot[b][1]), F32(rot[b][2]), F32(rot[b][3]) } };
            }
            // the nodes of the other groups inside their parent's cells
            for (int g = 1; g < G.Count; g++) for (int n = G[g][3]; n < G[g][3] + G[g][2]; n++) k.GroupNodes.Add(into(G[g][7], k.Nodes[n]));
            // collision shapes
            var cs = new int[kids.Count]; var by = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < kids.Count; i++)
            {
                cs[i] = None;
                if (kids[i].Type < 0 || rig[kids[i].Bone]) continue;
                List<int> l; if (!by.TryGetValue(kids[i].Group, out l)) by[kids[i].Group] = l = new List<int>(); l.Add(i);
            }
            foreach (var pg in by)
            {
                int b = kids[pg.Value[0]].Bone, g = tw[own[b] >= 0 ? own[b] : up(b)]; k.ShapeGroups.Add(new[] { 3, pg.Key, b, g, pg.Value.Count, k.Shapes.Count }); G[g][0] |= 1;
                foreach (int i in pg.Value)
                {
                    var c = kids[i]; cs[i] = k.Shapes.Count; bool mesh = c.Type == 4 || c.Type == 5; var tail = new Buf();
                    if (mesh)
                    {
                        if (c.V.Count != c.Inner.Count) throw Bad("a collision mesh with other inner points");
                        tail.U16(c.V.Count); tail.U16(k.Verts.Count); tail.Zero(8);
                        foreach (var p in c.V) k.Verts.Add(into(g, p));
                        foreach (var p in c.Inner) k.Inner.Add(into(g, p));
                    }
                    else foreach (double s in c.Size) tail.F32(s);
                    k.Shapes.Add(new ShapeRow { Pos = mesh ? new double[3] : c.Pos, Rot = mesh ? new double[] { 0, 0, 0, 1 } : c.Rot, Comp = c.Comp, Group = k.ShapeGroups.Count - 1,
                        Flags = (mesh ? 4 : 0) | (mesh && own[b] >= 0 && Starts(low[b], Outer) ? 8 : 0), Tail = tail.ToArray(), Type = mesh ? 14u : c.Type == 3 ? 6u : c.Type == 1 ? 1u : 0u });
                }
            }
            k.ChildShape = k.ShapeGroups.Count > 0 ? cs : new int[0];
            k.Boxes = new uint[k.Cells.Length][];
            for (int c = 0; c < k.Cells.Length; c++)
            {
                var e = Ends(Corners(k.Nodes, k.Cells[c]));
                k.Boxes[c] = new[] { Bits(e[0].X), Bits(e[0].Y), Bits(e[0].Z), Bits(e[0].X), Bits(e[1].X), Bits(e[1].Y), Bits(e[1].Z), Bits(e[1].X) };
            }
            // the surface sheets of the one-layer groups that are live bodies
            k.Sheets = new Sheet[G.Count]; P3 m0 = Middle(k, G[0]);
            for (int i = 0; i < G.Count; i++)
            {
                var g = G[i];
                if (g[8] == None || g[1] != 2) continue;
                P3 m = Middle(k, g), w = new P3(); var e = new PySet<Pair>(HashOf);
                for (int c = g[5]; c < g[5] + g[4]; c++) for (int j = 0; j < 8; j += 2) e.Add(new Pair(k.Cells[c][j], k.Cells[c][j + 1]));
                for (int a = 0; a < 3; a++) { var t = new Total(); foreach (var x in e.Items()) t.Add(k.Nodes[x.B][a] - k.Nodes[x.A][a]); w[a] = t.Value; }
                var s = new Total(); for (int a = 0; a < 3; a++) s.Add(w[a] * (m[a] - m0[a]));
                k.Sheets[i] = SheetOf(k, g, G[0], s.Value > 0);
            }
            k.BodyCell = new int[k.Cells.Length];
            for (int c = 0; c < k.BodyCell.Length; c++) k.BodyCell[c] = c < G[0][4] ? c : None;
            var hex = new StringBuilder();
            foreach (var t in Encode(k)) foreach (byte b in t.Data) hex.Append("0123456789abcdef"[b >> 4]).Append("0123456789abcdef"[b & 15]);
            k.Hash = Joaat(Encoding.ASCII.GetBytes(hex.ToString()));
            return k;
        }
        static P3 Middle(Crash k, int[] g)
        {
            var o = new P3();
            for (int a = 0; a < 3; a++) { var t = new Total(); for (int n = g[3]; n < g[3] + g[2]; n++) t.Add(k.Nodes[n][a]); o[a] = t.Value / g[2]; }
            return o;
        }

        // The middle sheet of a one-layer group and a skirt round it, bound to the body's cells.
        static Sheet SheetOf(Crash k, int[] g, int[] body, bool outward)
        {
            const double skirt = 0.12; var idx = new Dictionary<int, int>(); var quads = new List<int[]>(); var P = new List<P3>();
            for (int i = g[5]; i < g[5] + g[4]; i++)
            {
                var c = k.Cells[i];
                foreach (int lo in new[] { 0, 2, 6, 4 })
                    if (!idx.ContainsKey(c[lo])) { idx[c[lo]] = P.Count; P3 x = k.Nodes[c[lo]], y = k.Nodes[c[lo + 1]]; P.Add(new P3((x.X + y.X) / 2, (x.Y + y.Y) / 2, (x.Z + y.Z) / 2)); }
                quads.Add(new[] { idx[c[0]], idx[c[4]], idx[c[2]], idx[c[6]] });
            }
            // border edges, round each quad: u-low, v-high, u-high, v-low
            int Q = quads.Count; var cnt = new Dictionary<Pair, int>(); var edge = new int[4 * Q]; int border = 0; var nxt = new Dictionary<int, int[]>(); var use = new int[P.Count];
            var cyc = quads.ConvertAll(q => new[] { q[0], q[2], q[3], q[1] });
            Func<int[], int, Pair> side = (q, j) => new Pair(Math.Min(q[j], q[(j + 1) % 4]), Math.Max(q[j], q[(j + 1) % 4]));
            foreach (var q in cyc) for (int j = 0; j < 4; j++) { int n; cnt.TryGetValue(side(q, j), out n); cnt[side(q, j)] = n + 1; use[q[j]]++; }
            for (int i = 0; i < Q; i++) for (int j = 0; j < 4; j++) if (cnt[side(cyc[i], j)] == 1) { edge[4 * i + j] = 1; border++; nxt[cyc[i][j]] = new[] { cyc[i][(j + 1) % 4], i }; }
            var ring = new List<int[]>(); int s = 0;
            do { var n = nxt[s]; ring.Add(new[] { s, n[0], n[1], 0 }); s = n[0]; if (ring.Count > border) break; } while (s != 0);
            int R = ring.Count; if (R != border || use[0] != 1) throw Bad("a panel's edge is not one ring");
            var D = new P3[R];
            for (int i = 0; i < R; i++)           // outward direction of a border edge, in the sheet
            {
                int a = ring[i][0], b = ring[i][1]; var q = quads[ring[i][2]]; P3 d = new P3(), e = P[b] - P[a];
                for (int t = 0; t < 3; t++) { var c = new Total(); foreach (int v in q) c.Add(P[v][t]); d[t] = (P[a][t] + P[b][t]) / 2 - c.Value / 4; }
                double L = Dot3(e, e), f = Dot3(d, e) / (L == 0 ? 1 : L); d = new P3(d.X - f * e.X, d.Y - f * e.Y, d.Z - f * e.Z); double n = Math.Sqrt(Dot3(d, d)); if (n == 0) n = 1; D[i] = new P3(d.X / n, d.Y / n, d.Z / n);
            }
            var pts = new List<P3>(P); var extra = new List<int[]>(); Func<P3, int> fresh = p => { pts.Add(p); return pts.Count - 1; };
            Func<P3, P3, P3> away = (p, d) => new P3(p.X + skirt * d.X, p.Y + skirt * d.Y, p.Z + skirt * d.Z);
            int first = fresh(away(P[0], D[0])), last = first; bool skip = false;
            for (int i = 0; i < R; i++)
            {
                int a = ring[i][0], b = ring[i][1], j = (i + 1) % R; bool kept = skip;
                ring[i][3] = Q + extra.Count - (skip ? 1 : 0); skip = false;      // the second edge of an inner corner shares the quad
                if (use[b] == 3) { extra.Add(new[] { a, b, last, ring[j][1] }); skip = true; continue; }
                if (use[b] == 1)
                {
                    int e = last;
                    if (!kept) { e = fresh(away(P[b], D[i])); extra.Add(new[] { a, b, last, e }); }
                    int co = fresh(away(P[b], new P3(Sum2(D[i].X, D[j].X), Sum2(D[i].Y, D[j].Y), Sum2(D[i].Z, D[j].Z)))), n = j == 0 ? first : fresh(away(P[b], D[j]));
                    extra.Add(new[] { b, n, e, co }); last = n;
                }
                else
                {
                    var m = new P3((D[i].X + D[j].X) / 2, (D[i].Y + D[j].Y) / 2, (D[i].Z + D[j].Z) / 2); double l = Math.Sqrt(Dot3(m, m)); if (l == 0) l = 1;
                    int e = fresh(away(P[b], new P3(m.X / l, m.Y / l, m.Z / l))); extra.Add(new[] { a, b, last, e }); last = e;
                }
            }
            var o = new Sheet { Ring = ring, Edge = edge, Cells = Q };
            foreach (var p in pts) o.Points.Add(Place(k.Nodes, k.Cells, body[5], body[4], p));
            o.Quads.AddRange(quads); o.Quads.AddRange(extra); o.Flip = new int[o.Quads.Count];
            for (int i = 0; i < o.Flip.Length; i++) o.Flip[i] = outward ? 1 : 0;
            return o;
        }
        static double Dot3(P3 a, P3 b) { var t = new Total(); t.Add(a.X * b.X); t.Add(a.Y * b.Y); t.Add(a.Z * b.Z); return t.Value; }

        // ------------------------------------------------------------------------------------------ distance to the collision
        class Mesh { public P3[] T; public P3 Lo, Hi; public P3[] Mid; public double[] Reach; }
        class Hull                               // the collision shapes together, each taken as a solid
        {
            public readonly List<Mesh> M = new List<Mesh>();
            public Hull(IEnumerable<Kid> kids)
            {
                foreach (var c in kids)
                {
                    if (c.Tris.Count == 0) continue;
                    int n = c.Tris.Count; var e = Ends(c.VB); var m = new Mesh { T = new P3[3 * n], Lo = e[0], Hi = e[1], Mid = new P3[n], Reach = new double[n] }; M.Add(m);
                    for (int i = 0; i < n; i++)
                    {
                        for (int j = 0; j < 3; j++) m.T[3 * i + j] = c.VB[c.Tris[i][j]];
                        P3 g = m.Mid[i] = (m.T[3 * i] + m.T[3 * i + 1] + m.T[3 * i + 2]) * (1.0 / 3);
                        m.Reach[i] = Max(Max(Len(m.T[3 * i] - g), Len(m.T[3 * i + 1] - g)), Len(m.T[3 * i + 2] - g));
                    }
                }
            }
            static bool In(Mesh m, P3 p)
            {
                if (!(m.Lo.X < p.X && p.X < m.Hi.X && m.Lo.Y < p.Y && p.Y < m.Hi.Y && m.Lo.Z < p.Z && p.Z < m.Hi.Z)) return false;
                double w = 0;
                for (int i = 0; i < m.T.Length; i += 3)
                {
                    P3 a = m.T[i] - p, b = m.T[i + 1] - p, c = m.T[i + 2] - p; double la = Len(a), lb = Len(b), lc = Len(c);
                    w += Math.Atan2(Dot(a, Cross(b, c)), la * lb * lc + Dot(a, b) * lc + Dot(b, c) * la + Dot(c, a) * lb);
                }
                return w / 2 / Math.PI > .5;
            }
            static double Off(Mesh m, P3 p)
            {
                return Len(new P3(Max(Max(m.Lo.X - p.X, 0), p.X - m.Hi.X), Max(Max(m.Lo.Y - p.Y, 0), p.Y - m.Hi.Y), Max(Max(m.Lo.Z - p.Z, 0), p.Z - m.Hi.Z)));
            }
            /// <summary>Metres to the outer surface, negative inside.</summary>
            public double Distance(P3 p)
            {
                int n = M.Count; bool ins = false; double best = 1e9; var off = new double[n]; var order = new int[n];
                for (int i = 0; i < n; i++) { if (!ins && In(M[i], p)) ins = true; off[i] = Off(M[i], p); order[i] = i; }
                for (int i = 1; i < n; i++) for (int j = i; j > 0 && off[order[j]] < off[order[j - 1]]; j--) { int x = order[j]; order[j] = order[j - 1]; order[j - 1] = x; }
                foreach (int mi in order)
                {
                    var m = M[mi];
                    if (off[mi] >= best) continue;
                    for (int t = 0; t < m.Mid.Length; t++)
                    {
                        if (Len(p - m.Mid[t]) - m.Reach[t] >= best) continue;
                        P3 q = Closest(p, m.T[3 * t], m.T[3 * t + 1], m.T[3 * t + 2]); double d = Len(p - q);
                        if (!(d < best)) continue;
                        bool hidden = false;
                        if (ins) for (int o = 0; o < n && !hidden; o++) hidden = o != mi && In(M[o], q);
                        if (!hidden) best = d;
                    }
                }
                return ins ? -best : best;
            }
        }
        static double Or1(double d) { return d == 0 ? 1 : d; }
        static P3 Closest(P3 p, P3 a, P3 b, P3 c)
        {
            P3 ab = b - a, ac = c - a, ap = p - a; double d1 = Dot(ab, ap), d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            P3 bp = p - b; double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / Or1(d1 - d3));
            P3 cp = p - c; double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / Or1(d2 - d6));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 >= d3 && d5 >= d6) return b + (c - b) * ((d4 - d3) / Or1((d4 - d3) + (d5 - d6)));
            double s = va + vb + vc;
            return s != 0 ? a + (ab * (vb / s) + ac * (vc / s)) : a;
        }

        // the point of a cell at three fractions (plain sums, unlike At)
        static P3 Tri(P3[] P, double u, double v, double w)
        {
            var r = new P3();
            for (int k = 0; k < 8; k++) r = r + P[k] * ((k >= 4 ? u : 1 - u) * ((k & 2) != 0 ? v : 1 - v) * ((k & 1) != 0 ? w : 1 - w));
            return r;
        }
        static P3[] DTri(P3[] P, P3 u)
        {
            var o = new P3[3];
            for (int a = 0; a < 3; a++) { P3 p = u, q = u; p[a] = 1; q[a] = 0; o[a] = Tri(P, p.X, p.Y, p.Z) - Tri(P, q.X, q.Y, q.Z); }
            return o;
        }
        // 4 x 4 x 4 distances in every cell of the body
        static List<Distances> Grids(Crash k, Hull solid)
        {
            var g = k.Groups[0]; var memo = new Dictionary<Spot, int>(); var pts = new List<P3>(); var at = new int[g[4], 64];
            for (int c = 0; c < g[4]; c++)
            {
                var P = Corners(k.Nodes, k.Cells[g[5] + c]);
                for (int i = 0; i < 64; i++)
                {
                    P3 p = Tri(P, (i >> 4) / 3.0, (i >> 2 & 3) / 3.0, (i & 3) / 3.0); var key = new Spot(0, p, 1e5); int n;
                    if (!memo.TryGetValue(key, out n)) { memo[key] = n = pts.Count; pts.Add(p); }
                    at[c, i] = n;
                }
            }
            var d = new double[pts.Count];
            Parallel.For(0, d.Length, i => { d[i] = F32(solid.Distance(pts[i])); });
            var o = new List<Distances>();
            for (int c = 0; c < g[4]; c++)
            {
                var e = new Distances { V = new double[64] };
                for (int i = 0; i < 64; i++) { double x = e.V[i] = d[at[c, i]]; if (i == 0 || x < e.Min) e.Min = x; if (i == 0 || x > e.Max) e.Max = x; }
                o.Add(e);
            }
            return o;
        }

        // ------------------------------------------------------------------------------------------ the crush table
        struct Three : IEquatable<Three>
        {
            public int A, B, C;
            public Three(int a, int b, int c) { A = a; B = b; C = c; }
            public bool Equals(Three o) { return A == o.A && B == o.B && C == o.C; }
            public override int GetHashCode() { return (A * 1031 + B) * 1031 + C; }
        }
        static P3 Out(IList<P3> P, Three t) { return Cross(P[t.B] - P[t.A], P[t.C] - P[t.A]); }
        static double HullVolume(List<P3> P)
        {
            int n = P.Count, i0 = 0, i1 = 0, i2 = 0, i3 = 0; if (n < 4) return 0;
            for (int i = 1; i < n; i++) if (P[i].X < P[i0].X) i0 = i;
            double b = -1, v; for (int i = 0; i < n; i++) { v = Len(P[i] - P[i0]); if (v > b) { b = v; i1 = i; } }
            P3 d = P[i1] - P[i0]; b = -1; for (int i = 0; i < n; i++) { v = Len(Cross(d, P[i] - P[i0])); if (v > b) { b = v; i2 = i; } }
            P3 N = Cross(d, P[i2] - P[i0]); b = -1; for (int i = 0; i < n; i++) { v = Math.Abs(Dot(N, P[i] - P[i0])); if (v > b) { b = v; i3 = i; } }
            if (b < 1e-12) return 0;
            P3 c = ((P[i0] + P[i1]) + (P[i2] + P[i3])) * .25; var F = new List<Three>();
            foreach (var t in new[] { new Three(i0, i1, i2), new Three(i0, i1, i3), new Three(i0, i2, i3), new Three(i1, i2, i3) }) F.Add(Dot(Out(P, t), P[t.A] - c) > 0 ? t : new Three(t.A, t.C, t.B));
            for (int i = 0; i < n; i++)
            {
                if (i == i0 || i == i1 || i == i2 || i == i3) continue;
                var vis = F.FindAll(t => Dot(Out(P, t), P[i] - P[t.A]) > 1e-12); if (vis.Count == 0) continue;
                var E = new PySet<Pair>(HashOf);
                foreach (var t in vis)
                    foreach (var h in new[] { new Pair(t.A, t.B), new Pair(t.B, t.C), new Pair(t.C, t.A) }) { var r = new Pair(h.B, h.A); if (E.Has(r)) E.Remove(r); else E.Add(h); }
                var gone = new HashSet<Three>(vis); F = F.FindAll(t => !gone.Contains(t)); foreach (var e in E.Items()) F.Add(new Three(e.A, e.B, i));
            }
            var s = new Total(); foreach (var t in F) s.Add(Dot(P[t.A], Cross(P[t.B], P[t.C]))); return s.Value / 6;
        }
        static readonly double[] LevelT = { .04, .17, .35, .71 };

        // the step numbers (along, across, up) of the body grid's nodes, from the neighbours its cells name
        static Three[] StepsOf(Crash k, int nodes, int cells)
        {
            var pos = new Dictionary<int, Three>(); var st = new List<int> { 0 }; pos[0] = new Three(); var N = new Three[nodes]; var known = new bool[nodes];
            while (st.Count > 0)
            {
                int c = st[st.Count - 1]; st.RemoveAt(st.Count - 1); var p = pos[c];
                for (int j = 0; j < 6; j++)
                {
                    int q = k.Cells[c][8 + j], s = (j & 1) == 0 ? -1 : 1;
                    if (q < cells && !pos.ContainsKey(q)) { pos[q] = new Three(p.A + (j < 2 ? s : 0), p.B + (j == 2 || j == 3 ? s : 0), p.C + (j > 3 ? s : 0)); st.Add(q); }
                }
            }
            if (pos.Count != cells) throw Bad("the body's cells are not one grid");
            foreach (var c in pos)
                for (int b = 0; b < 8; b++)
                {
                    int n = k.Cells[c.Key][b]; var t = new Three(c.Value.A + (b >> 2), c.Value.B + (b >> 1 & 1), c.Value.C + (b & 1));
                    if (known[n] && !N[n].Equals(t)) throw Bad("the body's cells are not a regular grid");
                    N[n] = t; known[n] = true;
                }
            int a0 = int.MaxValue, b0 = a0, c0 = a0;
            foreach (var t in N) { a0 = Math.Min(a0, t.A); b0 = Math.Min(b0, t.B); c0 = Math.Min(c0, t.C); }
            for (int i = 0; i < nodes; i++) N[i] = new Three(N[i].A - a0, N[i].B - b0, N[i].C - c0);
            return N;
        }
        static CrushTable CrushOf(Crash k)
        {
            var g = k.Groups[0]; int nn = g[2], nc = g[4]; if (g[3] != 0 || g[5] != 0) throw Bad("the body is not the first group");
            var N = new P3[nn]; Array.Copy(k.Nodes, N, nn); var e = Ends(N); P3 lo = e[0], hi = e[1]; double[] X = { lo.X, (lo.X + hi.X) / 2, hi.X }, Y = new double[4];
            for (int i = 0; i < 3; i++) Y[i] = lo.Y + (hi.Y - lo.Y) * i / 3; Y[3] = hi.Y;
            var lat = StepsOf(k, nn, nc); var at = new Dictionary<Three, int>(); int m0 = 0, m1 = 0, m2 = 0;
            for (int i = 0; i < nn; i++) { at[lat[i]] = i; m0 = Math.Max(m0, lat[i].A); m1 = Math.Max(m1, lat[i].B); m2 = Math.Max(m2, lat[i].C); }
            var o = new CrushTable { Box = e, Boxes = new P3[6][], Regions = new Region[6], Levels = new P3[4][] };
            for (int l = 0; l < 4; l++) o.Levels[l] = new P3[nn];
            for (int i = 0; i < nn; i++)
            {
                int y = lat[i].A, x = lat[i].B, z = lat[i].C, q; P3 G = N[i], w = new P3();
                if (!at.TryGetValue(new Three(Math.Min(Math.Max(y, 1), m0 - 1), Math.Min(Math.Max(x, 1), m1 - 1), Math.Min(z, m2 - 1)), out q)) q = i;
                P3 A = N[q];
                if (x == 1 && z == m2 && (y == 0 || y == m0) && at.TryGetValue(new Three(y, 1, z - 1), out q)) w = A - N[q];
                for (int l = 0; l < 4; l++) { double t = LevelT[l]; o.Levels[l][i] = F32((G + (A - G) * t) - w * (t * (1 - t))); }
            }
            var of = new List<int>[nn];
            for (int i = 0; i < nn; i++) of[i] = new List<int>();
            for (int c = 0; c < nc; c++) for (int j = 0; j < 8; j++) of[k.Cells[c][j]].Add(c);
            double[] su = { 0, .025, .0625, .1 }, sw = { 0, .05, .125, .2 };
            for (int yi = 0; yi < 3; yi++)
                for (int xi = 0; xi < 2; xi++)
                {
                    P3 a = F32(new P3(X[xi], Y[yi], lo.Z)), b = F32(new P3(X[xi + 1], Y[yi + 1], hi.Z)); var nd = new List<int>(); var cl = new List<int>();
                    for (int i = 0; i < nn; i++) { P3 p = N[i]; if (a.X <= p.X && p.X <= b.X && a.Y <= p.Y && p.Y <= b.Y && a.Z <= p.Z && p.Z <= b.Z) nd.Add(i); }
                    foreach (int i in nd) foreach (int q in of[i]) if (!cl.Contains(q)) cl.Add(q);
                    double v = HullVolume(nd.ConvertAll(i => N[i])); var fr = new double[5];
                    for (int l = 0; l < 4; l++) { var lv = o.Levels[l]; fr[l + 1] = v != 0 ? F32(1 - HullVolume(nd.ConvertAll(i => lv[i])) / v) : 0; }
                    double sx = (b.X - a.X) * (xi == 0 ? 1 : -1), sy = (b.Y - a.Y) * (yi == 0 ? 1 : yi == 1 ? 0 : -1); var sh = new P3[16];
                    for (int j = 0; j < 16; j++) sh[j] = new P3(F32(sx * su[j & 3]), F32(sy * sw[j >> 2]), 0);
                    int r = yi * 2 + xi; o.Boxes[r] = new[] { a, b }; o.Regions[r] = new Region { Frac = fr, Shift = sh, Nodes = nd.ToArray(), Cells = cl.ToArray() };
                }
            return o;
        }

        // the cage once more, for the graphics card
        static Skinning SkinningOf(Crash k)
        {
            var w = new Buf(); var o = new Skinning { Rows = new List<byte[]>(), Bones = new List<int[]>(), Groups = new List<int[]>() }; var G = k.Groups; int n = k.Nodes.Length;
            foreach (int x in new[] { k.Rows.Length, G.Count, n, k.Cells.Length, 2, 2 + n, -1, -1 }) w.U32((uint)x);
            w.Points(k.Nodes); foreach (var c in k.Cells) for (int i = 0; i < 8; i++) w.U16(c[i]);
            var b = w.ToArray(); for (int i = 0; i < b.Length; i += 16) { var r = new byte[Math.Min(16, b.Length - i)]; Array.Copy(b, i, r, 0, r.Length); o.Rows.Add(r); }
            foreach (var r in k.Rows)
            {
                int q = r.Own != None ? r.Own : r.Group;
                if (q != None && (G[q][0] & 8) != 0) q = G[q][10];
                o.Bones.Add(q != None && (r.Kind & 0x200) == 0 ? new[] { q, G[q][5], r.Own, r.Parent } : new[] { None, None, r.Own, r.Parent });
            }
            foreach (var g in G) o.Groups.Add(new[] { (g[0] & 8) != 0 ? 1 : 0, g[10], g[4], g[5] });
            return o;
        }

        // ------------------------------------------------------------------------------------------ live bodies
        class Role
        {
            public uint[] Hex, Quad, Bend; public uint Area; public double K; public int[] Tail;
        }
        static readonly Role Body = new Role { Hex = new uint[] { 0x4b66f2b9, 0x3bfae148, 0x3f800000, 0x3c23d705, 0x40000000, 0x461c4000 }, K = 2e-11, Bend = new uint[] { 0, 0, 0x3f800000, 0 }, Tail = new[] { 0xFF, 0x00, 0x59 } };
        static readonly Role Bonnet = new Role { Quad = new uint[] { 0x4e6e6b20, 0x3cfae148, 0x3d4ccccf, 0x3c23d70a, 0x3f000000, 0 }, Area = 0x32abcc7c, K = 2e-8, Bend = new uint[] { 0, 0x3ba3d70a, 0x3f000000, 0x459c4000 }, Tail = new[] { 1, 0, 0x59 } };
        static readonly Role Bumper = new Role { Quad = new uint[] { 0x497423fc, 0x3cfae148, 0x3e99999a, 0x3dcccccf, 0x3f000000, 0x461c4000 }, Area = 0x37a7c5af, K = 2e-5, Bend = new uint[] { 0, 0x3dcccccd, 0x3f000000, 0x461c4000 }, Tail = new[] { 0, 0x66, 0x59 } };
        static readonly Role Side = new Role { Quad = Bonnet.Quad, Area = Bonnet.Area, K = 2e-8, Bend = Bonnet.Bend, Tail = new[] { 0, 0x66, 0x4C } };
        static readonly Role Mirror = new Role { Hex = new uint[] { 0x4b18967d, 0, 0x3f800000, 0x3c23d705, 0x40000000, 0x461c4000 }, Tail = new[] { 0, 0, 0x59 } };
        class JointKind { public double Soft, S0, S1; public int M; public JointKind(double soft, double s0, double s1, int m) { Soft = soft; S0 = s0; S1 = s1; M = m; } }
        static JointKind KindOf(uint h)
        {
            switch (h)
            {
                case 0x6d59eb8c: case 0xa21aa3ac: return new JointKind(-1, 100, 20000, 0);
                case 0xd06206b8: return new JointKind(-1, 100, 2000, 0);
                case 0x550bf7c8: case 0x89cfa887: return new JointKind(1e-4, 100, 2000, 10);
                case 0x1e318ee3: return new JointKind(.01, 50, 1000, 0);
                case 0x03efc21c: case 0x40c96fb3: return new JointKind(.01, 100, 1500, 0);
                default: return new JointKind(0, 100, 2000, 0);      // the mirrors
            }
        }
        class PanelKind { public string Start; public Role Role; public uint[] Hash; public double[][] Place; public bool Left; }
        // Where a panel is held to the car: fractions of its box (the mean of eight cars). In the order the names are tried.
        static readonly PanelKind[] Panels =
        {
            new PanelKind { Start = "bonnet", Role = Bonnet, Hash = new uint[] { 0x6d59eb8c, 0xa21aa3ac, 0xd06206b8 }, Place = new[] { new[] { .066, .171, .779 }, new[] { .934, .171, .779 }, new[] { .5, .925, .081 } } },
            new PanelKind { Start = "bumper_f", Role = Bumper, Hash = new uint[] { 0x550bf7c8, 0x89cfa887 }, Place = new[] { new[] { .046, .5, .689 }, new[] { .954, .5, .689 } } },
            new PanelKind { Start = "bumper_r", Role = Bumper, Hash = new uint[] { 0x550bf7c8, 0x89cfa887 }, Place = new[] { new[] { .035, .5, .769 }, new[] { .965, .5, .769 } } },
            new PanelKind { Start = "mirror_l", Role = Mirror, Left = true, Hash = new uint[] { 0xaf5c2af5 }, Place = new[] { new[] { .68, .58, .354 } } },
            new PanelKind { Start = "mirror_r", Role = Mirror, Hash = new uint[] { 0x92cd71d8 }, Place = new[] { new[] { .367, .58, .354 } } },
            new PanelKind { Start = "wing_l", Role = Side, Hash = new uint[] { 0x1e318ee3, 0x03efc21c, 0x40c96fb3 }, Place = new[] { new[] { .72, .80, .707 }, new[] { .80, .13, .897 }, new[] { .58, .113, .131 } } },
            new PanelKind { Start = "wing_r", Role = Side, Hash = new uint[] { 0x1e318ee3, 0x03efc21c, 0x40c96fb3 }, Place = new[] { new[] { .28, .80, .707 }, new[] { .20, .13, .897 }, new[] { .42, .113, .131 } } },
        };

        static P3 Bil(P3[] Q, double u, double v) { return (Q[0] * ((1 - u) * (1 - v)) + Q[1] * (u * (1 - v))) + (Q[2] * ((1 - u) * v) + Q[3] * (u * v)); }
        static void DBil(P3[] Q, double u, double v, out P3 du, out P3 dv)
        {
            du = (Q[1] - Q[0]) * (1 - v) + (Q[3] - Q[2]) * v; dv = (Q[2] - Q[0]) * (1 - u) + (Q[3] - Q[1]) * u;
        }
        static P3[] Inverse(P3[] J)               // rows J -> columns c with c[q].J[z] = (q == z)
        {
            double d = Dot(J[0], Cross(J[1], J[2])); if (d == 0) d = 1e-30;
            return new[] { Cross(J[1], J[2]) * (1 / d), Cross(J[2], J[0]) * (1 / d), Cross(J[0], J[1]) * (1 / d) };
        }
        static double HexVolume(P3[] p)
        {
            int[] r = { 1, 3, 2, 6, 4, 5 }; var s = new Total();
            for (int k = 0; k < 6; k++) s.Add(Math.Abs(Dot(p[7] - p[0], Cross(p[r[k]] - p[0], p[r[(k + 1) % 6]] - p[0]))) / 6);
            return s.Value;
        }
        static Row BendOf(P3[] P, Role role, params int[] h)
        {
            P3 b0 = P[h[2]], E = P[h[3]] - b0, u = Unit(E), pa = (P[h[0]] + P[h[1]]) * .5 - b0, pc = (P[h[4]] + P[h[5]]) * .5 - b0;
            pa = pa - u * Dot(pa, u); pc = pc - u * Dot(pc, u); double ha = Len(pa), hc = Len(pc), an = Math.Atan2(Dot(u, Cross(Unit(pc), Unit(pa) * -1)), -Dot(Unit(pa), Unit(pc)));
            return new Row { I = h, F = new[] { F32(2 / (ha + hc)), F32(-Math.Tan(an / 2) / Math.Sqrt(2)), F32(role.K / Len(E)) }, C = role.Bend };
        }
        // the place on a quad nearest to a point
        static double OnQuad(P3[] Q, P3 A, out P3 place)
        {
            double best = 0; bool any = false; place = new P3(); double[] su = { .5, 0, 1, 0, 1 }, sv = { .5, 0, 1, 1, 0 };
            for (int s = 0; s < 5; s++)
            {
                double u = su[s], v = sv[s];
                for (int it = 0; it < 40; it++)
                {
                    P3 du, dv; DBil(Q, u, v, out du, out dv); P3 D = A - Bil(Q, u, v); double a = Dot(du, du), b = Dot(du, dv), c = Dot(dv, dv), e = Dot(D, du), g = Dot(D, dv), w = a * c - b * b; if (w == 0) w = 1e-30;
                    double nu = u + (e * c - g * b) / w, nv = v + (a * g - b * e) / w;
                    if (!(0 <= nu && nu <= 1)) { nu = Between01(nu); nv = v + (g - b * (nu - u)) / Or1(c); }
                    if (!(0 <= nv && nv <= 1)) { nv = Between01(nv); nu = Between01(u + (e - b * (nv - v)) / Or1(a)); }
                    double moved = Math.Abs(nu - u) + Math.Abs(nv - v); u = nu; v = nv;
                    if (moved < 1e-10) break;
                }
                double d = Len(A - Bil(Q, u, v));
                if (!any || d < best - 1e-9) { any = true; best = d; place = new P3(u, v, 0); }
            }
            return best;
        }
        // the place in a cell nearest to a point
        static double InCell(P3[] P, P3 A, out P3 u)
        {
            u = new P3(.5, .5, .5);
            for (int it = 0; it < 40; it++)
            {
                var c = Inverse(DTri(P, u)); P3 D = A - Tri(P, u.X, u.Y, u.Z), n = new P3(Between01(u.X + Dot(c[0], D)), Between01(u.Y + Dot(c[1], D)), Between01(u.Z + Dot(c[2], D)));
                var s = new Total(); s.Add(Math.Abs(n.X - u.X)); s.Add(Math.Abs(n.Y - u.Y)); s.Add(Math.Abs(n.Z - u.Z)); u = n;
                if (s.Value < 1e-10) break;
            }
            return Len(A - Tri(P, u.X, u.Y, u.Z));
        }
        static double[] Fs(params double[] v) { var o = new double[v.Length]; for (int i = 0; i < v.Length; i++) o[i] = F32(v[i]); return o; }

        // One joint: a point of the car tied to the panel's nearest element and to the nearest cell of another group.
        static Joint JointOf(Crash k, LiveBody e, P3[] P, P3 A, uint h, int target)
        {
            var kind = KindOf(h); bool quad = e.Quads.Count > 0; var list = quad ? e.Quads : e.Hexes; long bk = 0; int el = -1; P3 u = new P3(); P3[] Q = null;
            for (int i = 0; i < list.Count; i++)
            {
                var q = Array.ConvertAll(list[i].I, x => P[x]); P3 pl; double d = quad ? OnQuad(q, A, out pl) : InCell(q, A, out pl); long r = Rounded(d, 1e6);
                if (el < 0 || r < bk) { bk = r; el = i; u = pl; Q = q; }
            }
            double[] w; P3[] J; P3 at;
            if (quad)
            {
                double a = u.X, b = u.Y; P3 du, dv; w = Fs((1 - a) * (1 - b), a * (1 - b), (1 - a) * b, a * b); DBil(Q, a, b, out du, out dv); J = new[] { dv, du, Cross(dv, du) }; at = Bil(Q, a, b);
            }
            else
            {
                w = new double[8]; for (int i = 0; i < 8; i++) w[i] = F32((i >= 4 ? u.X : 1 - u.X) * ((i & 2) != 0 ? u.Y : 1 - u.Y) * ((i & 1) != 0 ? u.Z : 1 - u.Z));
                J = DTri(Q, u); at = Tri(Q, u.X, u.Y, u.Z);
            }
            var c = Inverse(J); P3 D = A - at; var R = new double[16]; var S = new double[15];
            for (int r = 0; r < 3; r++) for (int q = 0; q < 3; q++) R[4 * r + q] = F32(c[q][r]);
            for (int q = 0; q < 3; q++) R[12 + q] = F32(Dot(c[q], D));
            var g = k.Groups[target]; int tc = -1; P3 t = new P3(); P3[] C = null;
            for (int i = g[5]; i < g[5] + g[4]; i++)
            {
                var q = Corners(k.Nodes, k.Cells[i]); P3 pl; long r = Rounded(InCell(q, A, out pl), 1e6);
                if (tc < 0 || r < bk) { bk = r; tc = i; t = pl; C = q; }
            }
            c = Inverse(DTri(C, t)); D = A - Tri(C, t.X, t.Y, t.Z);
            for (int r = 0; r < 3; r++) { for (int q = 0; q < 3; q++) S[4 * r + q] = F32(c[q][r]); S[4 * r + 3] = F32(t[r]); }
            for (int q = 0; q < 3; q++) S[12 + q] = F32(Dot(c[q], D));
            bool left = h == 0xaf5c2af5, mir = left || h == 0x92cd71d8; double s2 = mir ? .03 : 1e-4;
            return new Joint { Elem = el, Nodes = list[el].I, W = w, R = R, S = S, Group = target, Cell = tc, Hash = h, M = kind.M,
                Lim = !mir ? new double[8] : left ? Fs(-.1, -.075, -.1, 0, .05, .075, .05, 0) : Fs(-.05, -.075, -.1, 0, .1, .075, .05, 0), Soft = Fs(kind.Soft, kind.Soft, kind.Soft, kind.Soft), Soft2 = Fs(s2, s2, s2, s2),
                Ang = mir ? Fs(0, 0, 0, 0, 0, -.5235988, 0, 0, 0, .5235988, 0, 0) : new double[12], Str = new[] { kind.S0, kind.S1, -1.0, -1.0 }, Rng = mir ? Fs(.33, .66) : new double[2] };
        }
        // the contact spheres of a panel: an even grid on every quad, moved along its normal onto the panel's own collision surface
        static void Contacts(LiveBody e, P3[] P, Hull solid)
        {
            const int cap = 64; int n = Math.Max(1, (int)Math.Sqrt((double)cap / e.Quads.Count));
            for (int i = 0; i < e.Quads.Count; i++)
            {
                if (e.Points.Count + n * n > cap) break;
                var Q = Array.ConvertAll(e.Quads[i].I, x => P[x]); P3 nr = Unit(Cross(Q[2] - Q[1], Q[3] - Q[0]));
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < n; b++)
                    {
                        int v = RoundInt((a + .5) / n * 255), u = RoundInt((b + .5) / n * 255); P3 x = Bil(Q, u / 255.0, v / 255.0); double best = 0; bool any = false;
                        foreach (var m in solid.M)
                            for (int t = 0; t < m.T.Length; t += 3)
                            {
                                P3 E1 = m.T[t + 1] - m.T[t], E2 = m.T[t + 2] - m.T[t], h = Cross(nr, E2); double d = Dot(E1, h);
                                if (Math.Abs(d) < 1e-12) continue;
                                P3 s = x - m.T[t]; double uu = Dot(s, h) / d; P3 q = Cross(s, E1); double vv = Dot(nr, q) / d;
                                if (!(uu >= 0 && vv >= 0 && uu + vv <= 1)) continue;
                                double z = Dot(E2, q) / d;
                                if (!any || Math.Abs(z) < Math.Abs(best)) { best = z; any = true; }
                            }
                        double off = any ? Math.Round(best * 1000, MidpointRounding.ToEven) + 128 : 128;
                        e.Points.Add(new Row { I = new[] { i << 3 | 2, v, u, 0, 50, 128, 128, (int)Math.Min(Math.Max(off, 0), 255), 127, 127, 127 } });
                    }
            }
        }
        // the shapes on the bone, or on a bone below it that has no group of its own
        static double PanelMass(Crash k, List<Kid> kids, int bone)
        {
            double m = 0;
            foreach (var c in kids)
            {
                int b = c.BoneB;
                while (b != None && b != bone && b < k.Rows.Length && k.Rows[b].Own == None) b = k.Rows[b].Parent;
                if (b == bone) m += c.Mass;
            }
            return m;
        }
        class Face4 { public int[] Q; public int X = -1, Y = -1; }

        static List<LiveBody> LiveBodies(Crash k, List<Kid> kids)
        {
            var o = new List<LiveBody>(); var live = k.Groups.FindAll(g => (g[0] & 4) != 0); live.Sort((a, b) => a[8].CompareTo(b[8]));
            foreach (var g in live)
            {
                if (g[8] != o.Count) throw Bad("the live bodies are not in order");
                PanelKind pk = null; Role ro = Body; string nm = k.Names[g[6]].ToLowerInvariant();
                if (g[8] != 0)
                {
                    pk = Array.Find(Panels, p => Starts(nm, p.Start)); if (pk == null) throw Bad("no rule for a live body on " + nm);
                    ro = pk.Role;
                }
                bool mirror = ro == Mirror; var e = new LiveBody();
                if (pk == null) { var t = new Total(); foreach (var c in kids) t.Add(c.Mass); e.Mass = F32(t.Value); } else e.Mass = F32(mirror ? 30 : PanelMass(k, kids, g[6]));
                Func<int[], int, int> near = (c, at) => g[5] <= c[at] && c[at] < g[5] + g[4] ? c[at] - g[5] : -1; var quads = new List<Face4>(); P3[] P;
                if (g[1] == 3)
                {
                    if (ro.Hex == null) throw Bad("a panel that is not one layer: " + nm);
                    P = new P3[g[2]]; Array.Copy(k.Nodes, g[3], P, 0, g[2]);
                    for (int i = g[5]; i < g[5] + g[4]; i++)
                    {
                        var c = k.Cells[i]; var l = new int[8]; for (int j = 0; j < 8; j++) l[j] = c[j] - g[3];
                        e.Hexes.Add(new Row { I = l, F = new[] { F32(HexVolume(Array.ConvertAll(l, x => P[x]))) }, C = ro.Hex });
                        quads.Add(near(c, 12) >= 0 ? null : new Face4 { Q = new[] { l[0], l[4], l[2], l[6] }, X = near(c, 11), Y = near(c, 9) });
                    }
                }
                else
                {
                    if (ro.Quad == null) throw Bad("a mirror of one layer");
                    var idx = new Dictionary<Pair, int>(); var pairs = new List<Pair>();
                    for (int i = g[5]; i < g[5] + g[4]; i++)
                    {
                        var c = k.Cells[i];
                        foreach (int a in new[] { 0, 2, 6, 4 }) { var p = new Pair(c[a], c[a + 1]); if (!idx.ContainsKey(p)) { idx[p] = pairs.Count; pairs.Add(p); } }
                        var q = new int[4]; for (int j = 0; j < 4; j++) { int a = j == 0 ? 0 : j == 1 ? 4 : j == 2 ? 2 : 6; q[j] = idx[new Pair(c[a], c[a + 1])]; }
                        quads.Add(new Face4 { Q = q, X = near(c, 11), Y = near(c, 9) });
                    }
                    P = pairs.ConvertAll(p => F32((k.Nodes[p.A] + k.Nodes[p.B]) * .5)).ToArray(); var first = new int[P.Length]; for (int i = 0; i < first.Length; i++) first[i] = -1;
                    for (int i = 0; i < quads.Count; i++)
                    {
                        var q = quads[i].Q; P3 p0 = P[q[0]], p1 = P[q[1]], p2 = P[q[2]], p3 = P[q[3]], n = Cross(p3 - p0, p2 - p1); double A = F32(Len(n));
                        e.Quads.Add(new Row { I = q, F = new[] { A }, C = ro.Quad });
                        e.Areas.Add(new Row { I = q, F = new[] { A, F32(-Dot(p1 - p0, Cross(p2 - p0, p3 - p0)) / A) }, C = new uint[] { ro.Area, 0 } });
                        foreach (int x in q) if (first[x] < 0) first[x] = i;
                    }
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        var q = quads[first[i]].Q; P3 n = Unit(Cross(P[q[3]] - P[q[0]], P[q[2]] - P[q[1]])), h = (k.Nodes[pairs[i].B] - k.Nodes[pairs[i].A]) * .5, X = new P3(-1, 0, 0), Y = new P3(0, -1, 0);
                        if (1 - n.Z > 1e-6) { double s = 1 / (1 - n.Z); X = new P3(n.X * n.X * s - 1, n.X * n.Y * s, -n.X); Y = new P3(n.X * n.Y * s, n.Y * n.Y * s - 1, -n.Y); }
                        e.Shell.Add(new Row { F = new[] { F32(Dot(h, X)), F32(Dot(h, Y)), F32(Dot(h, n)), 0 }, I = new[] { i, first[i], pairs[i].A, pairs[i].B } });
                    }
                }
                double w = F32(P.Length / e.Mass); foreach (var p in P) e.Nodes.Add(new Row { F = new[] { p.X, p.Y, p.Z, w } });
                if (ro.Bend != null)
                    foreach (var x in quads)
                    {
                        if (x == null) continue;
                        var q = x.Q; int[] r;
                        if (x.X >= 0 && quads[x.X] != null) { r = quads[x.X].Q; e.Bends.Add(BendOf(P, ro, q[1], q[0], q[3], q[2], r[3], r[2])); }
                        if (x.Y >= 0 && quads[x.Y] != null) { r = quads[x.Y].Q; e.Bends.Add(BendOf(P, ro, q[0], q[2], q[1], q[3], r[1], r[3])); }
                    }
                e.Kind = ro.Tail[0]; e.T5 = ro.Tail[1]; e.T6 = ro.Tail[2]; int par = mirror ? g[7] : 0; var touch = new List<int>();
                if (par == None) throw Bad("a panel without a group above it");
                if (mirror) for (int i = 0; i < kids.Count && touch.Count < 4; i++) if (kids[i].BoneB == k.Groups[par][6]) touch.Add(i);
                e.Touch = touch.ToArray();
                if (pk != null)
                {
                    var b = Ends(P); P3 lo = b[0], hi = b[1];
                    for (int j = 0; j < pk.Hash.Length; j++)
                    {
                        var t = pk.Place[j]; e.Joints.Add(JointOf(k, e, P, new P3(lo.X + (hi.X - lo.X) * t[0], lo.Y + (hi.Y - lo.Y) * t[1], lo.Z + (hi.Z - lo.Z) * t[2]), pk.Hash[j], par));
                    }
                    if (mirror) e.Points.Add(new Row { I = new[] { 3, 127, 127, 127, 50, 128, 128, 128, pk.Left ? 0 : 254, 127, 127 } });
                    else Contacts(e, P, new Hull(kids.FindAll(c => c.BoneB == g[6])));
                }
                o.Add(e);
            }
            return o;
        }

        // ------------------------------------------------------------------------------------------ all of it
        /// <summary>
        /// The cage of a car. bones: the base file's (null: they are read from it; then they are the floats the file holds).
        /// triangles: bone name -> nine numbers a triangle, in the car's space. baseFile: the car file without a cage, whose
        /// collision shapes the cage carries. notes may be null.
        /// </summary>
        public static Crash Prepare(IList<Bone> bones, IDictionary<string, double[]> triangles, byte[] baseFile, IList<string> notes, Frame frame = null)
        {
            var there = ReadBones(baseFile);
            if (bones == null) bones = there;
            if (bones.Count != there.Count) throw Bad("the file and the model have other bones");
            int n = bones.Count; var place = new P3[n]; var rot = new double[n][]; var low = new string[n]; var par = new int[n];
            for (int i = 0; i < n; i++)
            {
                var b = bones[i]; int p = par[i] = b.Parent; low[i] = b.Name.ToLowerInvariant();
                if (b.Name != there[i].Name) throw Bad("the file and the model have other bones: " + b.Name);
                if (p >= i || (p < 0) != (i == 0)) throw Bad("bones out of order");
                if (p < 0) { rot[i] = b.Rot; place[i] = Pt(b.Pos); }
                else { place[i] = QRot(rot[p], Pt(b.Pos)) + place[p]; rot[i] = QMul(rot[p], b.Rot); }
            }
            var kids = ReadKids(baseFile); var groups = Lattices(triangles, low, par, notes);
            if (frame != null && frame.Groups.Count > 0) groups = Framed(groups, frame, low, notes);
            var k = Core(bones, place, rot, groups, kids);
            k.Sdf = Grids(k, new Hull(kids)); k.Live = LiveBodies(k, kids); k.Crush = CrushOf(k); k.Tune = Fs(.3, .45, .15); k.Gpu = SkinningOf(k);
            if (notes != null) notes.Add(string.Format(CultureInfo.InvariantCulture, "{0} groups, {1} cells, {2} live bodies", k.Groups.Count, k.Cells.Length, k.Live.Count));
            return k;
        }

        // ------------------------------------------------------------------------------------------ writing
        internal class Buf
        {
            byte[] b = new byte[256]; int n;
            public int Length { get { return n; } }
            void Room(int more) { if (n + more > b.Length) Array.Resize(ref b, Math.Max(2 * b.Length, n + more)); }
            public void U8(int v) { Room(1); b[n++] = (byte)v; }
            public void U16(int v) { Room(2); b[n++] = (byte)v; b[n++] = (byte)(v >> 8); }
            public void U32(uint v) { Room(4); for (int i = 0; i < 4; i++) b[n++] = (byte)(v >> 8 * i); }
            public void U64(ulong v) { U32((uint)v); U32((uint)(v >> 32)); }
            public void F32(double v) { U32(CageMaker.Bits(v)); }
            public void F32s(IEnumerable<double> v) { foreach (double x in v) F32(x); }
            public void U16s(IEnumerable<int> v) { foreach (int x in v) U16(x); }
            public void Zero(int m) { Room(m); n += m; }
            public void Raw(byte[] d) { Room(d.Length); Array.Copy(d, 0, b, n, d.Length); n += d.Length; }
            public int Put(byte[] d) { Zero(-n & 15); int o = n; Raw(d); return o; }
            public void Set16(int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
            public void Set64(int at, ulong v) { for (int i = 0; i < 8; i++) b[at + i] = (byte)(v >> 8 * i); }
            public ulong Get64(int at) { return BitConverter.ToUInt64(b, at); }
            public void Set8(int at, int v) { b[at] = (byte)v; }
            public void Points(IEnumerable<P3> ps) { foreach (var p in ps) { F32(p.X); F32(p.Y); F32(p.Z); F32(p.X); } }      // w is x once more
            public byte[] ToArray() { var o = new byte[n]; Array.Copy(b, o, n); return o; }
        }
        internal class Table { public int At, Count; public byte[] Data; }

        static Table TableOf(int at, int count, Action<Buf> write) { var b = new Buf(); write(b); return new Table { At = at, Count = count, Data = b.ToArray() }; }
        static Table TableOf(int at, ICollection<int[]> rows) { return TableOf(at, rows.Count, b => { foreach (var r in rows) b.U16s(r); }); }
        /// <summary>The core arrays as the file holds them, with the place of their pointer in the cage's header.</summary>
        internal static List<Table> Encode(Crash k)
        {
            return new List<Table>
            {
                TableOf(0x20, k.Rows.Length, b => { foreach (var r in k.Rows) { b.U16s(new[] { r.Kind, r.Parent, r.Group, r.Own, r.Cell, r.U, r.V, r.W }); b.F32s(r.Place); b.U32(r.Root); b.F32s(r.Rot); } }),
                TableOf(0x30, k.Groups),
                TableOf(0x40, k.Nodes.Length, b => { foreach (var p in k.Nodes) { b.F32(p.X); b.F32(p.Y); b.F32(p.Z); } }),
                TableOf(0x50, k.BodyCell.Length, b => b.U16s(k.BodyCell)),
                TableOf(0x60, k.Cells), TableOf(0x70, k.GroupNodes), TableOf(0x80, k.ShapeGroups),
                TableOf(0x90, k.Shapes.Count, b => { foreach (var s in k.Shapes) { b.F32s(s.Pos); b.U16(s.Comp); b.U8(s.Group); b.U8(s.Flags); b.F32s(s.Rot); b.Raw(s.Tail); b.U32(s.Type); } }),
                TableOf(0xA0, k.Verts), TableOf(0xB0, k.Inner),
                TableOf(0xC0, k.ChildShape.Length, b => b.U16s(k.ChildShape)),
                TableOf(0xD0, k.Boxes.Length, b => { foreach (var r in k.Boxes) foreach (uint x in r) b.U32(x); }),
            };
        }
        internal static byte[] Header(Crash k)
        {
            var b = new Buf(); int G = k.Groups.Count, t = k.Groups.FindAll(g => (g[0] & 8) != 0).Count;
            b.U16(675); b.U16(k.Mode); foreach (uint x in new[] { (uint)k.Rows.Length, (uint)G, (uint)(G - t), (uint)t, k.Hash, 0u, 0u }) b.U32(x);
            return b.ToArray();
        }
        static byte[] BitRow(int[] v)
        {
            var w = new uint[(v.Length + 31) / 32]; for (int i = 0; i < v.Length; i++) w[i >> 5] |= (uint)v[i] << (i & 31);
            var b = new Buf(); foreach (uint x in w) b.U32(x); return b.ToArray();
        }
        // a sheet's 120-byte row with empty pointers, and what each pointer leads to
        static byte[] SheetRow(Sheet s, List<Table> parts)
        {
            var b = new Buf(); if (s == null) { b.Zero(120); return b.ToArray(); }
            uint n = (uint)s.Points.Count, r = (uint)s.Ring.Count; int q = s.Quads.Count;
            b.U32(n); b.U32(n); b.U64(0); b.U32(r); b.U32(r); b.U64(0); b.U64(0); b.U16((q + 31) / 32); b.U16(q); b.U32(0); b.U64(0); b.U16((4 * s.Cells + 31) / 32); b.U16(4 * s.Cells); b.U32(0);
            b.U32((uint)q); b.U32((uint)q); b.U64(0); b.F32(s.Depth); b.U16(s.Cells); b.U16(s.Tail); b.Zero(120 - b.Length);
            parts.Add(TableOf(8, s.Points)); parts.Add(TableOf(0x18, s.Ring)); parts.Add(new Table { At = 0x20, Data = BitRow(s.Flip) }); parts.Add(new Table { At = 0x30, Data = BitRow(s.Edge) }); parts.Add(TableOf(0x48, s.Quads));
            return b.ToArray();
        }

        // ---- the secondary tables, written as one block for a place in the file
        class Blob
        {
            public readonly Buf B = new Buf(); readonly int at;
            public int Sdf = -1, Live = -1, Crush = -1, Tune = -1, Gpu = -1;      // where each begins, in the file
            public Blob(int at) { this.at = at; }
            public int Put(Buf d) { return B.Put(d.ToArray()); }
            public void Link(int from, int to) { B.Set64(from, 0x50000000UL + (ulong)(at + to)); }
            public int Real(int o) { return at + o; }
        }
        static void Pairs(Buf b, int n) { b.U32((uint)n); b.U32((uint)n); b.U64(0); }
        static Buf SideBoxes(CrushTable c)         // the fourth number of a right-hand box is the left-hand one's x
        {
            var b = new Buf(); for (int i = 0; i < 6; i++) for (int k = 0; k < 2; k++) { P3 p = c.Boxes[i][k]; b.F32(p.X); b.F32(p.Y); b.F32(p.Z); b.F32(c.Boxes[i & 6][k].X); }
            return b;
        }
        static Buf ShiftRows(CrushTable c, int i)
        {
            var b = new Buf(); var s = c.Regions[i].Shift; for (int j = 0; j < s.Length; j++) { b.F32(s[j].X); b.F32(s[j].Y); b.F32(s[j].Z); b.F32(i % 2 == 0 || s[j].X == 0 ? s[j].X : -c.Regions[i - 1].Shift[j].X); }
            return b;
        }
        static Buf JointBytes(Joint j)
        {
            var b = new Buf(); bool four = j.Nodes.Length == 4; b.U8(j.Nodes.Length); b.U8(four ? 2 : 3); b.U16(j.Elem); b.U32(0); b.U16s(j.Nodes); if (four) b.Zero(8); b.F32s(j.W); if (four) b.Zero(16); b.Zero(8);
            b.F32s(j.R); b.F32s(j.S); b.U16(j.Group); b.U16(j.Cell); b.F32s(j.Lim); b.F32s(j.Soft); b.F32s(j.Soft2); b.F32s(j.Ang); b.F32s(j.Str); b.F32s(j.Rng); b.U32(j.Hash); b.U8(j.M); b.Zero(3);
            if (b.Length != 336) throw Bad("joint size"); return b;
        }
        static Blob Secondary(Crash k, int at)
        {
            var B = new Blob(at); Buf b; int o;
            if (k.Sdf.Count > 0)
            {
                b = new Buf();
                foreach (var e in k.Sdf)
                {
                    b.F32s(new double[] { 1, 1, 1, 1 }); foreach (uint x in new uint[] { 4, 4, 4, 16, 0x3eaaaaab, 0x3eaaaaab, 0x3eaaaaab, 0 }) b.U32(x); b.F32s(new double[] { 3, 3, 3, 0 }); b.U32(0x3f13cd3b);
                    b.F32(e.Min); b.F32(e.Max); b.U32(64); b.U32(27); b.U32(0); b.U64(0); b.U32(64); b.U32(64); b.U64(0);
                }
                o = B.Put(b); B.Sdf = B.Real(o);
                for (int i = 0; i < k.Sdf.Count; i++) { b = new Buf(); b.F32s(k.Sdf[i].V); B.Link(o + 0x70 * i + 0x58, B.Put(b)); }
            }
            if (k.Live.Count > 0)
            {
                b = new Buf(); foreach (var e in k.Live) LiveHead(b, e);
                o = B.Put(b); B.Live = B.Real(o);
                for (int i = 0; i < k.Live.Count; i++)
                {
                    var e = k.Live[i]; int h = o + 0x168 * i; Action<int, List<Row>, bool> rows = (a, l, floatsFirst) =>
                    {
                        if (l.Count == 0) return;
                        var d = new Buf(); foreach (var r in l) { if (floatsFirst) d.F32s(r.F); if (r.I != null) d.U16s(r.I); if (!floatsFirst && r.F != null) d.F32s(r.F); if (r.C != null) foreach (uint x in r.C) d.U32(x); if (a == 0x130) d.Zero(8); }
                        B.Link(h + a, B.Put(d));
                    };
                    rows(0x00, e.Nodes, true); rows(0x30, e.Quads, false); rows(0x50, e.Hexes, false); rows(0x70, e.Areas, false); rows(0x80, e.Bends, false); rows(0x130, e.Shell, true);
                    if (e.Points.Count > 0) { b = new Buf(); foreach (var r in e.Points) { b.U16(r.I[0]); for (int j = 1; j < 11; j++) b.U8(r.I[j]); b.Zero(4); } B.Link(h + 0x140, B.Put(b)); }
                    if (e.Joints.Count > 0) { b = new Buf(); foreach (var j in e.Joints) b.Raw(JointBytes(j).ToArray()); B.Link(h + 0x150, B.Put(b)); }
                }
            }
            var c = k.Crush; b = new Buf(); b.Points(c.Box); Pairs(b, 6); Pairs(b, 6); foreach (var l in c.Levels) Pairs(b, l.Length);
            o = B.Put(b); B.Crush = B.Real(o); B.Link(o + 0x28, B.Put(SideBoxes(c))); b = new Buf();
            foreach (var r in c.Regions) { Pairs(b, r.Frac.Length); Pairs(b, r.Shift.Length); Pairs(b, r.Nodes.Length); Pairs(b, r.Cells.Length); }
            int t = B.Put(b); B.Link(o + 0x38, t);
            for (int i = 0; i < 6; i++)
            {
                var r = c.Regions[i]; b = new Buf(); b.F32s(r.Frac); B.Link(t + 0x40 * i + 8, B.Put(b)); B.Link(t + 0x40 * i + 0x18, B.Put(ShiftRows(c, i)));
                b = new Buf(); b.U16s(r.Nodes); B.Link(t + 0x40 * i + 0x28, B.Put(b)); b = new Buf(); b.U16s(r.Cells); B.Link(t + 0x40 * i + 0x38, B.Put(b));
            }
            for (int i = 0; i < 4; i++) { b = new Buf(); b.Points(c.Levels[i]); B.Link(o + 0x48 + 16 * i, B.Put(b)); }
            b = new Buf(); b.F32s(k.Tune); b.Zero(500); B.Tune = B.Real(B.Put(b));
            var g = k.Gpu; b = new Buf(); b.U16(1001); b.U16(0); b.U32(g.Junk); b.Zero(0x78); o = B.Put(b); B.Gpu = B.Real(o);
            b = new Buf(); foreach (var r in g.Rows) b.Raw(r); B.Link(o + 0x10, B.Put(b)); B.B.Set16(o + 0x18, g.Rows.Count); B.B.Set16(o + 0x1A, g.Rows.Count);
            b = new Buf(); foreach (var r in g.Bones) b.U16s(r); B.Link(o + 0x20, B.Put(b)); B.B.Set16(o + 0x28, g.Bones.Count); B.B.Set16(o + 0x2A, g.Bones.Count);
            b = new Buf(); foreach (var r in g.Groups) b.U16s(r); B.Link(o + 0x30, B.Put(b)); B.B.Set16(o + 0x38, g.Groups.Count); B.B.Set16(o + 0x3A, g.Groups.Count);
            B.B.Zero(-B.B.Length & 15); return B;
        }
        static void LiveHead(Buf b, LiveBody e)
        {
            int s = b.Length; b.Zero(0x168); int[] at = { 0x00, 0x30, 0x50, 0x70, 0x80, 0x130, 0x140, 0x150 }, n = { e.Nodes.Count, e.Quads.Count, e.Hexes.Count, e.Areas.Count, e.Bends.Count, e.Shell.Count, e.Points.Count, e.Joints.Count };
            for (int i = 0; i < 8; i++) { b.Set16(s + at[i] + 8, n[i]); b.Set16(s + at[i] + 10, n[i]); }
            Action<int, uint> set = (o, v) => { b.Set16(s + o, (int)(v & 0xFFFF)); b.Set16(s + o + 2, (int)(v >> 16)); };
            set(0xC4, 0x358637bd); set(0xC8, Bits(1e6)); set(0xCC, Bits(1)); if (e.Bends.Count > 0) set(0xF8, 0x01000000); set(0x118, Bits(e.Mass));
            b.Set8(s + 0x160, e.Kind); for (int i = 0; i < 4; i++) b.Set8(s + 0x161 + i, i < e.Touch.Length ? e.Touch[i] : 255); b.Set8(s + 0x165, e.T5); b.Set8(s + 0x166, e.T6);
        }

        // ---- into the file
        /// <summary>
        /// The car file with the cage in it. The game loads the file as two pieces of memory, the whole 64 KiB of its size and
        /// the rest, so no block may cross the line between them (seen in the game: the inner collision points crossed it and
        /// the first ram read past the end). The line moves with the size, so it is tried again until nothing crosses it.
        /// </summary>
        public static byte[] Attach(byte[] baseFile, Crash cage) { bool filled; return Attach(baseFile, cage, out filled); }

        /// <summary>filled: the size went back and forth between two lines, where the Python builder gives up; the end was filled up to the line.</summary>
        internal static byte[] Attach(byte[] baseFile, Crash cage, out bool filled)
        {
            filled = false;
            new FileReader(baseFile); uint vw = BitConverter.ToUInt32(baseFile, 8); int vs = (int)(vw & 0x7FFFFFF0), cut = 0, line; var seen = new HashSet<int>(); Buf v;
            if (16 + vs > baseFile.Length) throw Bad("the file is cut short");
            var old = new byte[vs]; Array.Copy(baseFile, 16, old, 0, vs);
            while (true)
            {
                List<int[]> blocks; v = Laid(old, cage, cut, out blocks); line = v.Length & ~0xFFFF;
                if (!blocks.Exists(b => b[0] < line && line < b[1])) break;
                if (!seen.Add(line)) { filled = true; break; }
                cut = line;
            }
            if (filled)
            {
                foreach (int l in seen) cut = Math.Max(cut, l);
                while (true)
                {
                    List<int[]> blocks; v = Laid(old, cage, cut, out blocks);
                    if (v.Length < cut) v.Zero(cut - v.Length);
                    line = v.Length & ~0xFFFF;
                    if (!blocks.Exists(b => b[0] < line && line < b[1])) break;
                    cut = line;                    // only ever further on
                }
            }
            int pages = (int)(v.Get64(8) & 0xFFFFFFF); v.Set8(pages + 8, line == 0 || line == v.Length ? 1 : 2);
            var o = new Buf(); var head = new byte[8]; Array.Copy(baseFile, head, 8); o.Raw(head); o.U32((uint)v.Length | (vw & 15)); o.U32(BitConverter.ToUInt32(baseFile, 12)); o.Raw(v.ToArray());
            var rest = new byte[baseFile.Length - 16 - vs]; Array.Copy(baseFile, 16 + vs, rest, 0, rest.Length); o.Raw(rest);
            return o.ToArray();
        }
        static Buf Laid(byte[] old, Crash k, int cut, out List<int[]> blocks)
        {
            const ulong A = 0x50000000; var v = new Buf(); v.Raw(old); var bl = blocks = new List<int[]>();
            Func<int, int> room = n =>
            {
                v.Zero(-v.Length & 15);
                if (cut > 0 && v.Length < cut && cut < v.Length + n) v.Zero(cut - v.Length);
                bl.Add(new[] { v.Length, v.Length + n }); return v.Length;
            };
            Func<byte[], int> put = b => { int q = room(b.Length); v.Raw(b); return q; };
            var h = new Buf(); h.Raw(Header(k)); h.Zero(0x150 - 0x20); int c = put(h.ToArray());
            foreach (var t in Encode(k)) if (t.Count > 0) { int q = put(t.Data); v.Set64(c + t.At, A + (ulong)q); v.Set16(c + t.At + 8, t.Count); v.Set16(c + t.At + 10, t.Count); }
            var rows = new Buf(); var parts = new List<List<Table>>(); foreach (var s in k.Sheets) { var p = new List<Table>(); rows.Raw(SheetRow(s, p)); parts.Add(p); }
            int a = put(rows.ToArray()); v.Set64(c + 0x128, A + (ulong)a); v.Set16(c + 0x130, parts.Count); v.Set16(c + 0x132, parts.Count);
            for (int i = 0; i < parts.Count; i++) foreach (var t in parts[i]) { int q = put(t.Data); v.Set64(a + 120 * i + t.At, A + (ulong)q); }
            int at = room(Secondary(k, 0).B.Length); var x = Secondary(k, at); v.Raw(x.B.ToArray());
            if (x.Sdf >= 0) v.Set64(c + 0xE0, A + (ulong)x.Sdf); v.Set16(c + 0xE8, k.Sdf.Count); v.Set16(c + 0xEA, k.Sdf.Count);
            if (x.Live >= 0) v.Set64(c + 0xF0, A + (ulong)x.Live); v.Set16(c + 0xF8, k.Live.Count); v.Set16(c + 0xFA, k.Live.Count);
            v.Set64(c + 0x100, A + (ulong)x.Crush); v.Set64(c + 0x108, A + (ulong)x.Tune); v.Set64(0xA0, A + (ulong)c); v.Set64(0xE8, A + (ulong)x.Gpu); v.Zero(-v.Length & 15);
            return v;
        }

        // ------------------------------------------------------------------------------------------ a vertex in the cage
        /// <summary>
        /// A vertex rides the cells of its bone's own group, else of the group above it (the detached copy where there is one);
        /// a vertex of a rigid bone rides the bone. Vertices at the same place (to a tenth of a millimetre) get the first one's
        /// record, so the answers depend on the order of the calls in the last digits. One Rider serves one thread.
        /// </summary>
        public class Rider
        {
            /// <summary>Vertices more than 1 cm outside their cells, by bone (each place once).</summary>
            public readonly Dictionary<string, int> Far = new Dictionary<string, int>();
            readonly string[] names; readonly int[] first, count; readonly P3[][] P; readonly P3[] lo, hi; readonly P3[][] box;      // box: three edges and what gives the fractions; null for a bent cell
            readonly Dictionary<Spot, ulong> memo = new Dictionary<Spot, ulong>();

            public Rider(Crash k)
            {
                names = k.Names; int n = k.Rows.Length, m = k.Cells.Length; first = new int[n]; count = new int[n]; P = new P3[m][]; lo = new P3[m]; hi = new P3[m]; box = new P3[m][];
                for (int b = 0; b < n; b++)
                {
                    var r = k.Rows[b]; int g = r.Own != None ? r.Own : r.Group; first[b] = -1;
                    if ((r.Kind & 0x200) != 0 || g == None) continue;
                    if ((k.Groups[g][0] & 8) != 0) g = k.Groups[g][10];
                    first[b] = k.Groups[g][5]; count[b] = k.Groups[g][4];
                }
                for (int c = 0; c < m; c++)
                {
                    P[c] = Corners(k.Nodes, k.Cells[c]); var e = Ends(P[c]); box[c] = BoxOf(P[c]);
                    lo[c] = new P3(e[0].X - 1e-4, e[0].Y - 1e-4, e[0].Z - 1e-4); hi[c] = new P3(e[1].X + 1e-4, e[1].Y + 1e-4, e[1].Z + 1e-4);
                }
            }
            static P3[] BoxOf(P3[] P)             // of a cell whose edges are square and parallel
            {
                P3 o = P[0]; P3[] E = { P[4] - o, P[2] - o, P[1] - o }; double[] L = { Dot3(E[0], E[0]), Dot3(E[1], E[1]), Dot3(E[2], E[2]) };
                if (Min(Min(L[0], L[1]), L[2]) < 1e-10) return null;
                for (int i = 0; i < 8; i++)
                    for (int a = 0; a < 3; a++) if (Math.Abs(o[a] + (i >> 2 & 1) * E[0][a] + (i >> 1 & 1) * E[1][a] + (i & 1) * E[2][a] - P[i][a]) > 1e-5) return null;
                for (int i = 0; i < 3; i++) { int a = i == 2 ? 1 : 0, b = i == 0 ? 1 : 2; if (Math.Abs(Dot3(E[a], E[b])) > 1e-5 * Math.Sqrt(L[a] * L[b])) return null; }
                return new[] { E[0], E[1], E[2], Over(E[0], L[0]), Over(E[1], L[1]), Over(E[2], L[2]) };
            }
            static P3 Over(P3 e, double l) { return new P3(e.X / l, e.Y / l, e.Z / l); }
            double Off(int c, P3 p, out P3 q)
            {
                var b = box[c];
                if (b == null) return Solve(P[c], p, 12, out q);
                P3 r = p - P[c][0]; q = new P3(Unit(Dot(r, b[3])), Unit(Dot(r, b[4])), Unit(Dot(r, b[5])));
                return Len(new P3(r.X - q.X * b[0].X - q.Y * b[1].X - q.Z * b[2].X, r.Y - q.X * b[0].Y - q.Y * b[1].Y - q.Z * b[2].Y, r.Z - q.X * b[0].Z - q.Y * b[1].Z - q.Z * b[2].Z));
            }
            /// <summary>The slot 33 record of a point (the car's space) of a bone; false when the vertex rides the bone itself.</summary>
            public bool Slot33(int bone, double x, double y, double z, out ulong record)
            {
                record = 0; int f = first[bone]; if (f < 0) return false;
                var p = new P3(x, y, z); var key = new Spot(f, p, 1e4);
                if (memo.TryGetValue(key, out record)) return true;
                int end = f + count[bone], bc = -1; double best = 0; P3 bq = new P3(), q;
                for (int c = f; c < end; c++)
                {
                    P3 l = lo[c], h = hi[c];
                    if (!(l.X <= x && x <= h.X && l.Y <= y && y <= h.Y && l.Z <= z && z <= h.Z)) continue;
                    double d = Off(c, p, out q);
                    if (bc < 0 || d < best) { best = d; bc = c; bq = q; }
                    if (d < 2e-4) break;
                }
                if (bc < 0 || best > 1e-3)
                    for (int c = f; c < end; c++) { double d = Off(c, p, out q); if (bc < 0 || d < best) { best = d; bc = c; bq = q; } }
                if (best > 0.01) { int n; Far.TryGetValue(names[bone], out n); Far[names[bone]] = n + 1; }
                record = (uint)bc | (ulong)Q16(bq.X) << 16 | (ulong)Q16(bq.Y) << 32 | (ulong)Q16(bq.Z) << 48; memo[key] = record; return true;
            }
        }
    }
}
