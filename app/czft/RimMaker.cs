// RimMaker.cs: a rim of a model (a car's own, or one from a file of its own) as the game's rim files.
//
// The game keeps every rim as three files (<name>, <name>_hi, <name>_mid) of one form: a wheel of the size one (radius 0.5,
// from -0.25 to 0.25 across, its outer face to the low x), on a small skeleton that stretches it to the car's own wheel:
// bone 8 the face, bone 13 the inner edge, bones 3 to 7 the five parts of the outer lip that a hit bends. One material does
// the whole rim; a number on every vertex (slot 24, last byte) says which part it is, and by it the garage paints it.
// So a new rim is a game rim's file with its shape changed: everything else in it stays as the game made it.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using M = Czft.ScratchMath;

namespace Czft
{
    static class RimMaker
    {
        public static readonly string[] Suffixes = { "", "_hi", "_mid" };
        // The parts a rim's vertices can be (what the garage paints, and how).
        public const byte Face = 0xf4, Barrel = 0xef, Nuts = 0xf7, Cap = 0xfe;
        const int Bones = 15, FaceBone = 8, InnerBone = 13, LipBone = 3;
        // Triangles of each file's levels: the garage's, the road's two, the far one.
        const int Fine = 50000, Near = 24000, Mid = 4500, Far = 1400;

        const string WTyre = @"tire|tyre|reifen|pneu|rubber|sidewall|tread", WBrake = @"brake|calip|rotor|dis[ck](?![a-z])|knuckle|suspen|(?:^|[^a-z])hub(?![a-z_]*cap)|(?:^|[^a-z])axle|(?:^|[^a-z])arch",
            WNut = @"(?:^|[^a-z])(?:lug|nut|bolt|screw|stud)s?(?:[^a-z]|$)|lug_?nut", WCap = @"cap(?:[^a-z]|$)|logo|badge|emblem", WWheel = @"wheel|(?:^|[^a-z])rims?(?:[^a-z]|$)|felge|jant|alloy";

        // The rim's shape, in the game's own form.
        public class Shape { public List<Piece> Parts = new List<Piece>(); public int Tris { get { return Parts.Sum(p => p.Tris); } } public double Width, Share; }      // Share: of the tyre's radius, 0 not known

        static string Words(Piece p) { return (p.Name + " " + p.Material + " " + (p.Texture ?? "")).ToLowerInvariant(); }
        static bool Has(string s, string words) { return Regex.IsMatch(s, words); }

        // The front left wheel's rim of a car (`m`: its measures, by Roles.Study), or null when it has none.
        public static Shape OfCar(CarModel model, Measures m)
        {
            bool apart = !(m.Radius > 0) && model.WheelPieces.Count > 0; double r = apart ? model.WheelRadius : m.Radius; if (!(r > 0) || m.FrontAxle == null) return null;
            int side = m.FrontLow ? 1 : -1;
            // (the wheel of the side that is the car's left; a car with no pieces there gives its other one)
            foreach (int s in new[] { side, -side })
                foreach (bool front in new[] { true, false })
                {
                    double[] axle = front ? m.FrontAxle : m.RearAxle; double track = front ? m.TrackFront : m.TrackRear; if (!(track > 0)) track = m.Track;
                    if (axle == null) continue;
                    var c = new[] { axle[0] + s * track / 2, axle[1], axle[2] }; var mine = new List<Piece>();
                    foreach (Piece p in apart ? model.WheelPieces : model.Pieces)
                    {
                        if (p.Tris == 0 || !apart && p.Role != "wheel" && !Inside(p, c, r)) continue;
                        if (p.Role == "drop") continue;
                        Piece q = Within(p, c, r * 1.12); if (q != null) mine.Add(q);
                    }
                    Shape got = Make(model, mine, c, 0, s, r); if (got != null) return got;
                }
            return null;
        }

        // The rim of a file that holds one wheel (or a whole car: its front left one). `turn`: the user's word that the face is the other side.
        public static Shape OfFile(CarModel model, bool turn)
        {
            double[] lo, hi; model.Box(out lo, out hi); var e = new[] { hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2] }; int thin = e[0] <= e[1] && e[0] <= e[2] ? 0 : e[1] <= e[2] ? 1 : 2;
            double a = e[(thin + 1) % 3], b = e[(thin + 2) % 3], big = Math.Max(a, b);
            if (big > 0 && Math.Abs(a - b) < 0.12 * big && e[thin] < 0.85 * big)
            {
                var c = new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2 };
                return Make(model, model.Pieces.Where(p => p.Tris > 0).Select(Copy).ToList(), c, thin, turn ? 2 : 0, 0);
            }
            Measures m = Roles.Study(model); return OfCar(model, m);
        }

        static Piece Copy(Piece p) { return new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, UV = p.UV, P = (double[])p.P.Clone(), N = p.N == null || p.N.Length != p.P.Length ? null : (double[])p.N.Clone(), T = p.T }; }

        static bool Inside(Piece p, double[] c, double r)
        {
            int step = Math.Max(1, p.Verts / 300);
            for (int i = 0; i < p.Verts; i += step)
            {
                double x = p.P[i * 3] - c[0], y = p.P[i * 3 + 1] - c[1], z = p.P[i * 3 + 2] - c[2];
                if (y * y + z * z > r * r * 0.95 || Math.Abs(x) > r * 0.62) return false;
            }
            return true;
        }

        // The triangles of a piece that are at this wheel, as a piece of their own.
        static Piece Within(Piece p, double[] c, double r)
        {
            var keep = new List<int>();
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                double x = 0, y = 0, z = 0; for (int k = 0; k < 3; k++) { int v = p.T[t + k] * 3; x += p.P[v] / 3; y += p.P[v + 1] / 3; z += p.P[v + 2] / 3; }
                x -= c[0]; y -= c[1]; z -= c[2]; if (y * y + z * z < r * r && Math.Abs(x) < r) { keep.Add(p.T[t]); keep.Add(p.T[t + 1]); keep.Add(p.T[t + 2]); }
            }
            return keep.Count == 0 ? null : Pick(p, keep);
        }

        static Piece Pick(Piece p, List<int> corners)
        {
            var to = new Dictionary<int, int>(); var P = new List<double>(); var N = p.N != null && p.N.Length == p.P.Length ? new List<double>() : null; var UV = p.UV != null && p.UV.Length * 3 == p.P.Length * 2 ? new List<double>() : null; var T = new int[corners.Count];
            for (int i = 0; i < T.Length; i++)
            {
                int v = corners[i], n;
                if (!to.TryGetValue(v, out n))
                {
                    to[v] = n = to.Count; for (int k = 0; k < 3; k++) { P.Add(p.P[v * 3 + k]); if (N != null) N.Add(p.N[v * 3 + k]); }
                    if (UV != null) { UV.Add(p.UV[v * 2]); UV.Add(p.UV[v * 2 + 1]); }
                }
                T[i] = n;
            }
            return new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, P = P.ToArray(), N = N == null ? null : N.ToArray(), UV = UV == null ? null : UV.ToArray(), T = T };
        }

        // The separate shells of a piece (what hangs together by its corners' places).
        static List<Piece> Shells(Piece p)
        {
            int n = p.Verts; var up = new int[n]; var at = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                string k = Math.Round(p.P[i * 3] * 20000) + "," + Math.Round(p.P[i * 3 + 1] * 20000) + "," + Math.Round(p.P[i * 3 + 2] * 20000); int w;
                if (at.TryGetValue(k, out w)) up[i] = w; else { at[k] = i; up[i] = i; }
            }
            Func<int, int> root = i => { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; };
            for (int t = 0; t + 2 < p.T.Length; t += 3) for (int k = 1; k < 3; k++) { int a = root(p.T[t]), b = root(p.T[t + k]); if (a != b) up[b] = a; }
            var sets = new Dictionary<int, List<int>>();
            for (int t = 0; t + 2 < p.T.Length; t += 3) { int r = root(p.T[t]); List<int> l; if (!sets.TryGetValue(r, out l)) sets[r] = l = new List<int>(); l.Add(p.T[t]); l.Add(p.T[t + 1]); l.Add(p.T[t + 2]); }
            return sets.Count < 2 ? new List<Piece> { p } : sets.Values.Select(l => Pick(p, l)).ToList();
        }

        // How far from the axle the shape goes all the way round, and (within `lo`..`hi` of that) how far it goes to each side.
        static double Reach(IEnumerable<Piece> parts)
        {
            double most = 0; foreach (Piece p in parts) for (int i = 0; i < p.P.Length; i += 3) most = Math.Max(most, p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]);
            most = Math.Sqrt(most); if (!(most > 0)) return 0; var seen = new int[101];
            foreach (Piece p in parts) Along(p, (x, y, z) => { double r = Math.Sqrt(y * y + z * z); seen[Math.Min(100, (int)(r / most * 100))] |= 1 << Math.Min(15, (int)((Math.Atan2(z, y) + Math.PI) / (2 * Math.PI) * 16)); });
            for (int k = 100; k > 0; k--) if (Count16(seen[k] | seen[k - 1]) >= 14) { double r = 0; double cap = (k + 1) / 100.0 * most; foreach (Piece p in parts) for (int i = 0; i < p.P.Length; i += 3) { double q = Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]); if (q <= cap && q > r) r = q; } return r; }
            return 0;
        }
        static int Count16(int v) { int n = 0; for (int i = 0; i < 16; i++) n += v >> i & 1; return n; }
        // corners and the middles of the sides (a wheel of few triangles has too few corners to tell a ring by)
        static void Along(Piece p, Action<double, double, double> say)
        {
            for (int t = 0; t + 2 < p.T.Length; t += 3)
                for (int k = 0; k < 3; k++) { int a = p.T[t + k] * 3, b = p.T[t + (k + 1) % 3] * 3; say(p.P[a], p.P[a + 1], p.P[a + 2]); say((p.P[a] + p.P[b]) / 2, (p.P[a + 1] + p.P[b + 1]) / 2, (p.P[a + 2] + p.P[b + 2]) / 2); }
        }

        // A wheel that stands turned or leaning in its model (a car made with its wheels steered) is put straight: its axle along x, through zero.
        // The axle is first the way the whole shape is alike all round, then the line through the middles of its two lips.
        static void Straight(List<Piece> parts)
        {
            double area = 0; var c = new double[3]; var C = new double[3, 3];
            for (int pass = 0; pass < 2; pass++)
                foreach (Piece p in parts) for (int t = 0; t + 2 < p.T.Length; t += 3)
                    {
                        double s = Size(p, t); var q = new double[3]; for (int k = 0; k < 3; k++) for (int j = 0; j < 3; j++) q[j] += p.P[p.T[t + k] * 3 + j] / 3;
                        if (pass == 0) { area += s; for (int j = 0; j < 3; j++) c[j] += s * q[j]; } else for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) C[i, j] += s * (q[i] - c[i] / area) * (q[j] - c[j] / area);
                    }
            if (!(area > 0)) return; for (int j = 0; j < 3; j++) c[j] /= area;
            var L = new List<double>(); foreach (Piece p in parts) L.AddRange(p.P); double[] P = L.ToArray(); double size = 0; for (int i = 0; i < P.Length; i += 3) size = Math.Max(size, Math.Sqrt(P[i + 1] * P[i + 1] + P[i + 2] * P[i + 2]));
            double worst; if (Lips(P, out worst) == null) worst = double.MaxValue; double before = worst;
            // the main direction nearest to x, by turning toward it again and again
            double[] ax = Main(C); double[,] best = null; double[] mid = null; var tries = new List<double[]> { new[] { 1.0, 0, 0 } }; if (ax != null && ax[0] > 0.8) tries.Add(ax);
            foreach (double[] start in tries)
            {
                double[,] M3 = Frame(start); double[] o = start[0] == 1 ? new double[3] : (double[])c.Clone(); double[] Q = Turned(P, M3, o);
                for (int it = 0; it < 8; it++)
                {
                    double w; double[] l = Lips(Q, out w); if (l == null) break;
                    if (w < worst * 0.98) { worst = w; best = M3; mid = o; }
                    // l: the two lips' middles
                    double dx = l[0] - l[3], dy = l[1] - l[4], dz = l[2] - l[5]; if (Math.Abs(dx) < 0.05 * size) break; if (dx < 0) { dx = -dx; dy = -dy; dz = -dz; } double n = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    double[,] F = Frame(new[] { dx / n, dy / n, dz / n }); var at = new double[3]; for (int j = 0; j < 3; j++) at[j] = o[j] + M3[1, j] * (l[1] - l[0] * dy / dx) + M3[2, j] * (l[2] - l[0] * dz / dx);
                    var G = new double[3, 3]; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) G[i, j] += F[i, k] * M3[k, j]; M3 = G; o = at; Q = Turned(P, M3, o);
                }
            }
            if (best == null || worst > 0.03 * size || worst > before * 0.7) return;
            foreach (Piece p in parts) { p.P = Turned(p.P, best, mid); if (p.N != null) p.N = Turned(p.N, best, new double[3]); }
        }

        static double[] Turned(double[] P, double[,] F, double[] o)
        {
            var Q = new double[P.Length]; for (int i = 0; i < P.Length; i += 3) for (int k = 0; k < 3; k++) Q[i + k] = F[k, 0] * (P[i] - o[0]) + F[k, 1] * (P[i + 1] - o[1]) + F[k, 2] * (P[i + 2] - o[2]); return Q;
        }

        // Rows x, y, z of a frame whose x is `x`, turned from the plain one no more than it has to be.
        static double[,] Frame(double[] x)
        {
            double k = 1 / (1 + x[0]); return new[,] { { x[0], x[1], x[2] }, { -x[1], 1 - k * x[1] * x[1], -k * x[1] * x[2] }, { -x[2], -k * x[1] * x[2], 1 - k * x[2] * x[2] } };
        }

        // The main direction (of a matrix of spreads) that lies nearest to x, or null when it is not told apart from the others.
        static double[] Main(double[,] A)
        {
            var V = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } }; A = (double[,])A.Clone();
            for (int sweep = 0; sweep < 30; sweep++) for (int p = 0; p < 2; p++) for (int q = p + 1; q < 3; q++)
                    {
                        if (Math.Abs(A[p, q]) < 1e-15) continue; double a = 0.5 * Math.Atan2(2 * A[p, q], A[q, q] - A[p, p]), cs = Math.Cos(a), sn = Math.Sin(a);
                        for (int k = 0; k < 3; k++) { double x = A[k, p], y = A[k, q]; A[k, p] = cs * x - sn * y; A[k, q] = sn * x + cs * y; }
                        for (int k = 0; k < 3; k++) { double x = A[p, k], y = A[q, k]; A[p, k] = cs * x - sn * y; A[q, k] = sn * x + cs * y; }
                        for (int k = 0; k < 3; k++) { double x = V[k, p], y = V[k, q]; V[k, p] = cs * x - sn * y; V[k, q] = sn * x + cs * y; }
                    }
            int b = 0; for (int k = 1; k < 3; k++) if (Math.Abs(V[0, k]) > Math.Abs(V[0, b])) b = k; int u = (b + 1) % 3, v = (b + 2) % 3; double other = (A[u, u] + A[v, v]) / 2;
            if (Math.Abs(A[u, u] - A[v, v]) > 0.25 * other || Math.Abs(A[b, b] - other) < 0.2 * other) return null;
            double s = V[0, b] < 0 ? -1 : 1; return new[] { s * V[0, b], s * V[1, b], s * V[2, b] };
        }

        // The middles of the two lips' circles (high x's, then low x's), and how far the lips are from round and flat; null when there are not two.
        static double[] Lips(double[] P, out double worst)
        {
            worst = double.MaxValue; int n = P.Length / 3; if (n < 60) return null; var r = new double[n]; for (int i = 0; i < n; i++) r[i] = Math.Sqrt(P[i * 3 + 1] * P[i * 3 + 1] + P[i * 3 + 2] * P[i * 3 + 2]);
            var sorted = (double[])r.Clone(); Array.Sort(sorted); double top = sorted[Math.Min(n - 1, (int)(n * 0.998))], hi = double.MinValue, lo = double.MaxValue; for (int i = 0; i < n; i++) if (r[i] > 0.86 * top) { hi = Math.Max(hi, P[i * 3]); lo = Math.Min(lo, P[i * 3]); }
            if (!(hi - lo > 0.15 * top)) return null; var res = new double[6]; double bad = 0;
            for (int s = 0; s < 2; s++)
            {
                var at = new int[60]; for (int k = 0; k < 60; k++) at[k] = -1;
                for (int i = 0; i < n; i++)
                {
                    if (r[i] <= 0.86 * top || (s == 0 ? hi - P[i * 3] : P[i * 3] - lo) > 0.14 * top) continue; int k = Math.Min(59, (int)((Math.Atan2(P[i * 3 + 2], P[i * 3 + 1]) + Math.PI) / (2 * Math.PI) * 60)); if (at[k] < 0 || r[i] > r[at[k]]) at[k] = i;
                }
                var l = at.Where(i => i >= 0).ToList(); if (l.Count < 14) return null; double cy = 0, cz = 0, R = 0;
                for (int pass = 0; pass < 4; pass++)
                {
                    // the circle through them, by least squares
                    double a = 0, b = 0, c = 0, d = 0, e = 0, f = 0, g = 0, h = 0; foreach (int i in l) { double y = P[i * 3 + 1], z = P[i * 3 + 2], q = y * y + z * z; a += y * y; b += y * z; c += z * z; d += y; e += z; f += y * q; g += z * q; h += q; } double m = l.Count;
                    double A = a - d * d / m, B = b - d * e / m, D = c - e * e / m, F = (f - d * h / m) / 2, G = (g - e * h / m) / 2, det = A * D - B * B; if (Math.Abs(det) < 1e-18) return null; cy = (F * D - G * B) / det; cz = (A * G - B * F) / det;
                    R = l.Average(i => Math.Sqrt(Math.Pow(P[i * 3 + 1] - cy, 2) + Math.Pow(P[i * 3 + 2] - cz, 2))); if (pass == 3) break;
                    var off = l.OrderBy(i => Math.Abs(Math.Sqrt(Math.Pow(P[i * 3 + 1] - cy, 2) + Math.Pow(P[i * 3 + 2] - cz, 2)) - R)).ToList(); l = off.Take(Math.Max(12, off.Count * 4 / 5)).ToList();
                }
                double mx = l.Average(i => P[i * 3]); res[s * 3] = mx; res[s * 3 + 1] = cy; res[s * 3 + 2] = cz;
                bad = Math.Max(bad, l.Max(i => Math.Abs(Math.Sqrt(P[i * 3 + 1] * P[i * 3 + 1] + P[i * 3 + 2] * P[i * 3 + 2]) - R))); bad = Math.Max(bad, Math.Sqrt(l.Average(i => Math.Pow(P[i * 3] - mx, 2))));
            }
            worst = bad; return res;
        }

        // `thin`: the axis the axle lies along; `side`: +1 / -1 the outer face looks to the high / low side, 0 tell it, 2 tell it and take the other.
        // `tyre`: the tyre's radius when it is known.
        static Shape Make(CarModel model, List<Piece> all, double[] c, int thin, int side, double tyre)
        {
            var parts = new List<Piece>();
            foreach (Piece p in all)
            {
                string w = Words(p); if (Has(w, "steer|spare")) continue;
                // (the tyre and the brakes are the game's own; a piece called by the tyre and the rim both is told by its material)
                // (GTA V draws tyre and rim with one shader, called by the tyre: there only the picture's name says something)
                string made = model.Kind == "gta5" ? (p.Texture ?? "").ToLowerInvariant() : p.Material.ToLowerInvariant(), called = model.Kind == "gta5" ? "" : p.Name.ToLowerInvariant();
                if (Has(made, WTyre) || Has(called, WTyre) && !Has(made, WWheel)) { if (tyre == 0) tyre = -1; continue; }
                if (Has(called, WBrake) || Has(made, WBrake)) continue;
                for (int i = 0; i < p.P.Length; i += 3)
                {
                    double x = p.P[i + thin] - c[thin], y = p.P[i + (thin + 1) % 3] - c[(thin + 1) % 3], z = p.P[i + (thin + 2) % 3] - c[(thin + 2) % 3]; p.P[i] = x; p.P[i + 1] = y; p.P[i + 2] = z;
                    if (p.N != null) { x = p.N[i + thin]; y = p.N[i + (thin + 1) % 3]; z = p.N[i + (thin + 2) % 3]; p.N[i] = x; p.N[i + 1] = y; p.N[i + 2] = z; }
                }
                parts.Add(p);
            }
            if (parts.Count == 0) return null;
            Straight(parts); double whole = Reach(parts); if (!(whole > 0)) return null;
            // a tyre that no name tells: what goes round at the outside and nowhere near the middle, while the rest goes round well inside it
            var shells = parts.SelectMany(Shells).ToList();
            var rubber = shells.Where(q => { double least = double.MaxValue, most = 0; for (int i = 0; i < q.P.Length; i += 3) { double r = Math.Sqrt(q.P[i + 1] * q.P[i + 1] + q.P[i + 2] * q.P[i + 2]); least = Math.Min(least, r); most = Math.Max(most, r); } return most > 0.93 * Math.Max(whole, tyre) && least > 0.5 * whole; }).ToList();
            if (rubber.Count > 0)
            {
                var rest = shells.Except(rubber).ToList(); double inner = rest.Count == 0 ? 0 : Reach(rest);
                if (inner > 0.5 * whole && inner < 0.93 * whole) shells = rest;
            }
            double R = Reach(shells); if (!(R > 0) || tyre > 0 && R < 0.4 * tyre) return null;
            // (what stands out past the rim's edge is not the rim's)
            shells = shells.Where(q => { double most = 0; for (int i = 0; i < q.P.Length; i += 3) most = Math.Max(most, Math.Sqrt(q.P[i + 1] * q.P[i + 1] + q.P[i + 2] * q.P[i + 2])); return most < 1.06 * R; }).ToList();
            double lo = double.MaxValue, hi = double.MinValue; foreach (Piece p in shells) for (int i = 0; i < p.P.Length; i += 3) if (Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]) > 0.9 * R) { lo = Math.Min(lo, p.P[i]); hi = Math.Max(hi, p.P[i]); }
            if (!(hi > lo)) return null;
            if (side == 0 || side == 2)
            {
                // the spokes and the middle are nearer the outer face
                double sum = 0, area = 0;
                foreach (Piece p in shells) for (int t = 0; t + 2 < p.T.Length; t += 3)
                    {
                        double x = 0, y = 0, z = 0; for (int k = 0; k < 3; k++) { x += p.P[p.T[t + k] * 3] / 3; y += p.P[p.T[t + k] * 3 + 1] / 3; z += p.P[p.T[t + k] * 3 + 2] / 3; }
                        double r = Math.Sqrt(y * y + z * z); if (r > 0.75 * R) continue; double s = Size(p, t); sum += s * x; area += s;
                    }
                side = (area > 0 && sum / area > (lo + hi) / 2 ? 1 : -1) * (side == 2 ? -1 : 1);
            }
            // outer face to the low x, by a half turn round the upright where it looks the other way (never mirrored)
            if (side > 0) { foreach (Piece p in shells) for (int i = 0; i < p.P.Length; i += 3) { p.P[i] = -p.P[i]; p.P[i + 1] = -p.P[i + 1]; if (p.N != null) { p.N[i] = -p.N[i]; p.N[i + 1] = -p.N[i + 1]; } } double was = lo; lo = -hi; hi = -was; }
            // (the tyre begins at the outer lip: the rim is as large as that is, and nothing behind it stands out past it)
            double lip = 0; foreach (Piece p in shells) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i] < lo + 0.12 * (hi - lo)) lip = Math.Max(lip, Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]));
            if (lip < 0.9 * R) lip = R;
            double scale = 0.5 / lip, width = (hi - lo) * scale; var shape = new Shape { Width = width, Share = tyre > 0 ? lip / tyre : 0 };
            // the rim's own width to the game's: the face keeps its shape, what is behind it stretches
            double keep = Math.Min(0.22, 0.5 * width); bool bare = width < 0.27;
            Func<double, double> across = x => { double d = (x - lo) * scale; if (bare) return -0.25 + d; return -0.25 + (d <= keep ? d : keep + (d - keep) * (0.5 - keep) / (width - keep)); };
            var groups = new Dictionary<byte, List<Piece>>(); var kinds = Kinds(model, shells);
            foreach (Piece p in shells)
            {
                for (int i = 0; i < p.P.Length; i += 3) { p.P[i] = Math.Max(-0.36, Math.Min(0.25, across(p.P[i]))); double k = scale * Math.Min(1, lip / Math.Max(1e-9, Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]))); p.P[i + 1] *= k; p.P[i + 2] *= k; }
                if (p.N == null) Creased(p);
                byte kind = kinds[p]; List<Piece> l; if (!groups.TryGetValue(kind, out l)) groups[kind] = l = new List<Piece>(); l.Add(p);
            }
            Clear(shells); foreach (var g in groups) shape.Parts.Add(Join(g.Value, ((int)g.Key).ToString()));
            if (bare) shape.Parts.Add(Hoop(-0.25 + width));
            return shape.Tris < 60 ? null : shape;
        }

        // The game's largest brakes reach as far out as its own deepest rims' faces leave room for: a face that lies deeper comes out by what it lacks.
        static void Clear(List<Piece> shells)
        {
            const double Room = -0.12, From = 0.18, To = 0.38; var face = new double[10]; for (int k = 0; k < 10; k++) face[k] = double.MaxValue;
            foreach (Piece p in shells) for (int i = 0; i < p.P.Length; i += 3) { double r = Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]); if (r < From || r >= To) continue; int k = (int)((r - From) / (To - From) * 10); face[k] = Math.Min(face[k], p.P[i]); }
            var seen = face.Where(x => x < double.MaxValue).ToList(); if (seen.Count == 0) return; double lack = Math.Min(0.06, seen.Max() - Room); if (lack <= 0.002) return;
            foreach (Piece p in shells) for (int i = 0; i < p.P.Length; i += 3) { double r = Math.Sqrt(p.P[i + 1] * p.P[i + 1] + p.P[i + 2] * p.P[i + 2]), k = Math.Max(0, Math.Min(1, (0.46 - r) / 0.06)); p.P[i] = Math.Max(-0.36, p.P[i] - lack * k * k * (3 - 2 * k)); }
        }

        static double Size(Piece p, int t)
        {
            int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx; return Math.Sqrt(x * x + y * y + z * z) / 2;
        }

        // Which of the rim's parts each piece is.
        static Dictionary<Piece, byte> Kinds(CarModel model, List<Piece> shells)
        {
            var res = new Dictionary<Piece, byte>();
            foreach (Piece p in shells)
            {
                string w = model.Kind == "gta5" ? (p.Texture ?? "").ToLowerInvariant() : Words(p), m = model.Kind == "gta5" ? w : (p.Material ?? "").ToLowerInvariant(); double[] c; bool known = model.LookOf(p, out c);
                double light = known ? 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2] : 0.5;
                res[p] = Has(w, WNut) ? Nuts : Has(w, WCap) && light < 0.12 ? Cap : Has(w, WCap) && !Has(m, "chrom") ? Face : Has(m, "chrom|polish") ? Shiny : Has(m, "black|plast") || known && light < 0.06 && !Has(m, "alloy|rim|wheel|paint") ? Dark : Face;
            }
            // (a rim all in one: its main part is the one that is painted, whatever its colour)
            if (!res.Values.Contains(Face)) { var most = res.Where(k => k.Value == Dark || k.Value == Shiny).GroupBy(k => k.Value).OrderByDescending(g => g.Sum(k => k.Key.Tris)).FirstOrDefault(); if (most != null) foreach (Piece p in most.Select(k => k.Key).ToList()) res[p] = Face; }
            return res;
        }
        public const byte Dark = 0xfd, Shiny = Nuts;

        static Piece Join(List<Piece> l, string name)
        {
            var P = new List<double>(); var N = new List<double>(); var T = new List<int>();
            foreach (Piece p in l) { int at = P.Count / 3; P.AddRange(p.P); N.AddRange(p.N); T.AddRange(p.T.Select(v => v + at)); }
            return new Piece { Name = name, P = P.ToArray(), N = N.ToArray(), T = T.ToArray() };
        }

        // Normals of a piece whose file has none: smooth but over edges sharper than 40 degrees.
        static void Creased(Piece p)
        {
            int nt = p.T.Length / 3; var face = new double[nt * 3]; var at = new Dictionary<string, List<int>>();
            for (int t = 0; t < nt; t++)
            {
                int a = p.T[t * 3] * 3, b = p.T[t * 3 + 1] * 3, c = p.T[t * 3 + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                face[t * 3] = uy * vz - uz * vy; face[t * 3 + 1] = uz * vx - ux * vz; face[t * 3 + 2] = ux * vy - uy * vx;
                for (int k = 0; k < 3; k++) { string q = Spot(p.P, p.T[t * 3 + k]); List<int> l; if (!at.TryGetValue(q, out l)) at[q] = l = new List<int>(); l.Add(t); }
            }
            var P = new double[nt * 9]; var N = new double[nt * 9]; var T = new int[nt * 3];
            for (int i = 0; i < nt * 3; i++)
            {
                int v = p.T[i], t = i / 3; T[i] = i; double x = 0, y = 0, z = 0, l = Math.Sqrt(face[t * 3] * face[t * 3] + face[t * 3 + 1] * face[t * 3 + 1] + face[t * 3 + 2] * face[t * 3 + 2]);
                foreach (int o in at[Spot(p.P, v)])
                {
                    double q = Math.Sqrt(face[o * 3] * face[o * 3] + face[o * 3 + 1] * face[o * 3 + 1] + face[o * 3 + 2] * face[o * 3 + 2]);
                    if (o == t || face[o * 3] * face[t * 3] + face[o * 3 + 1] * face[t * 3 + 1] + face[o * 3 + 2] * face[t * 3 + 2] > 0.766 * l * q) { x += face[o * 3]; y += face[o * 3 + 1]; z += face[o * 3 + 2]; }
                }
                P[i * 3] = p.P[v * 3]; P[i * 3 + 1] = p.P[v * 3 + 1]; P[i * 3 + 2] = p.P[v * 3 + 2]; N[i * 3] = x; N[i * 3 + 1] = y; N[i * 3 + 2] = z;
            }
            CarModel.Normalise(N); p.P = P; p.N = N; p.T = T;
        }
        static string Spot(double[] P, int v) { return Math.Round(P[v * 3] * 20000) + "," + Math.Round(P[v * 3 + 1] * 20000) + "," + Math.Round(P[v * 3 + 2] * 20000); }

        // A plain barrel for a rim that is only a face: from its edge to the inner edge, seen from both sides.
        static Piece Hoop(double from)
        {
            const int Round = 64; double[,] line = { { from - 0.01, 0.485 }, { from + 0.03, 0.455 }, { 0.2, 0.455 }, { 0.225, 0.48 }, { 0.25, 0.5 } }; int rows = line.GetLength(0); var P = new List<double>(); var N = new List<double>(); var T = new List<int>();
            for (int s = 0; s < 2; s++)
            {
                int first = P.Count / 3;
                for (int k = 0; k < rows; k++) for (int i = 0; i < Round; i++)
                    {
                        double a = i * 2 * Math.PI / Round; int k0 = Math.Max(0, k - 1), k1 = Math.Min(rows - 1, k + 1); double dx = line[k1, 0] - line[k0, 0], dr = line[k1, 1] - line[k0, 1], l = Math.Sqrt(dx * dx + dr * dr), f = s == 0 ? -1 : 1;
                        P.Add(line[k, 0]); P.Add(Math.Cos(a) * (line[k, 1] + (s == 0 ? -0.004 : 0))); P.Add(Math.Sin(a) * (line[k, 1] + (s == 0 ? -0.004 : 0))); N.Add(f * -dr / l); N.Add(f * dx / l * Math.Cos(a)); N.Add(f * dx / l * Math.Sin(a));
                    }
                for (int k = 0; k + 1 < rows; k++) for (int i = 0; i < Round; i++)
                    {
                        int a = first + k * Round + i, b = first + k * Round + (i + 1) % Round, c = a + Round, d = b + Round;
                        foreach (int v in s == 0 ? new[] { a, c, b, b, c, d } : new[] { a, b, c, b, d, c }) T.Add(v);
                    }
            }
            return new Piece { Name = ((int)Barrel).ToString(), P = P.ToArray(), N = N.ToArray(), T = T.ToArray() };
        }

        // The shape with about that many triangles (its parts share them by their own counts).
        static List<Piece> Less(Shape s, int target)
        {
            double part = Math.Min(1, target / (double)Math.Max(1, s.Tris)); var res = new List<Piece>();
            foreach (Piece p in s.Parts) { var q = new Piece { Name = p.Name, P = (double[])p.P.Clone(), N = (double[])p.N.Clone(), T = (int[])p.T.Clone() }; if (part < 1) Simplify.Reduce(q, Math.Max(24, (int)(q.Tris * part))); if (q.Tris > 0) res.Add(q); }
            return res;
        }

        // How open each vertex is to the light, 0 to 1: rays over the half ball in front of it against a plain copy of the shape.
        static double[] Open(double[] P, double[] N, double[] SP, int[] ST)
        {
            int n = P.Length / 3, nt = ST.Length / 3; var res = new double[n]; const int Rays = 26; var dirs = new double[Rays * 3];
            for (int i = 0; i < Rays; i++) { double z = Math.Sqrt((i + 0.5) / Rays), r = Math.Sqrt(1 - z * z), a = i * 2.399963; dirs[i * 3] = r * Math.Cos(a); dirs[i * 3 + 1] = r * Math.Sin(a); dirs[i * 3 + 2] = z; }
            var T = new double[nt * 13];
            for (int t = 0; t < nt; t++)
            {
                int a = ST[t * 3] * 3, b = ST[t * 3 + 1] * 3, c = ST[t * 3 + 2] * 3, o = t * 13; double far = 0;
                for (int k = 0; k < 3; k++) { T[o + k] = SP[a + k]; T[o + 3 + k] = SP[b + k] - SP[a + k]; T[o + 6 + k] = SP[c + k] - SP[a + k]; T[o + 9 + k] = (SP[a + k] + SP[b + k] + SP[c + k]) / 3; }
                foreach (int v in new[] { a, b, c }) { double d = 0; for (int k = 0; k < 3; k++) d += (SP[v + k] - T[o + 9 + k]) * (SP[v + k] - T[o + 9 + k]); far = Math.Max(far, d); }
                T[o + 12] = Math.Sqrt(far);
            }
            const double Range = 0.3;
            Parallel.For(0, n, i =>
            {
                double nx = N[i * 3], ny = N[i * 3 + 1], nz = N[i * 3 + 2], l = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (l < 1e-9) { res[i] = 1; return; } nx /= l; ny /= l; nz /= l;
                double s = nz >= 0 ? 1 : -1, q = -1 / (s + nz), w = nx * ny * q, ax = 1 + s * nx * nx * q, ay = s * w, az = -s * nx, bx = w, by = s + ny * ny * q, bz = -ny;
                double px = P[i * 3] + nx * 0.008, py = P[i * 3 + 1] + ny * 0.008, pz = P[i * 3 + 2] + nz * 0.008; var near = new List<int>();
                for (int t = 0; t < nt; t++) { int o = t * 13; double x = T[o + 9] - px, y = T[o + 10] - py, z = T[o + 11] - pz, d = Range + T[o + 12]; if (x * x + y * y + z * z < d * d && x * nx + y * ny + z * nz > -T[o + 12]) near.Add(o); }
                double open = 0;
                for (int r = 0; r < Rays; r++)
                {
                    double u = dirs[r * 3], v = dirs[r * 3 + 1], h = dirs[r * 3 + 2], dx = ax * u + bx * v + nx * h, dy = ay * u + by * v + ny * h, dz = az * u + bz * v + nz * h, best = Range;
                    foreach (int o in near)
                    {
                        double e1x = T[o + 3], e1y = T[o + 4], e1z = T[o + 5], e2x = T[o + 6], e2y = T[o + 7], e2z = T[o + 8], hx = dy * e2z - dz * e2y, hy = dz * e2x - dx * e2z, hz = dx * e2y - dy * e2x, det = e1x * hx + e1y * hy + e1z * hz; if (det > -1e-14 && det < 1e-14) continue;
                        double f = 1 / det, sx = px - T[o], sy = py - T[o + 1], sz = pz - T[o + 2], uu = f * (sx * hx + sy * hy + sz * hz); if (uu < 0 || uu > 1) continue;
                        double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x, vv = f * (dx * qx + dy * qy + dz * qz); if (vv < 0 || uu + vv > 1) continue;
                        double at = f * (e2x * qx + e2y * qy + e2z * qz); if (at > 0.002 && at < best) best = at;
                    }
                    open += best / Range;
                }
                res[i] = open / Rays;
            });
            return res;
        }

        // Triangles in an order that keeps neighbours together (the file draws them in groups of 128).
        static int[] Neighbours(int[] T, int verts)
        {
            int nt = T.Length / 3; var first = new int[verts + 1]; foreach (int v in T) first[v + 1]++; for (int i = 0; i < verts; i++) first[i + 1] += first[i];
            var of = new int[T.Length]; var fill = (int[])first.Clone(); for (int i = 0; i < T.Length; i++) of[fill[T[i]]++] = i / 3;
            var used = new bool[nt]; var res = new List<int>(T.Length); var stamp = new int[verts]; int group = 0, seed = 0, done = 0;
            while (done < nt)
            {
                while (used[seed]) seed++;
                group++; var line = new Queue<int>(); line.Enqueue(seed); int count = 0, nv = 0;
                while (count < 128 && line.Count > 0)
                {
                    int t = line.Dequeue(); if (used[t]) continue; int fresh = 0; for (int k = 0; k < 3; k++) if (stamp[T[t * 3 + k]] != group) fresh++; if (nv + fresh > 128) break;
                    used[t] = true; done++; count++;
                    for (int k = 0; k < 3; k++) { int v = T[t * 3 + k]; res.Add(v); if (stamp[v] != group) { stamp[v] = group; nv++; } }
                    for (int k = 0; k < 3; k++) { int v = T[t * 3 + k]; for (int j = first[v]; j < first[v + 1]; j++) if (!used[of[j]]) line.Enqueue(of[j]); }
                }
            }
            return res.ToArray();
        }

        static uint Bytes(int a, int b, int c, int d) { return (uint)(a | b << 8 | c << 16) | (uint)d << 24; }

        // One level as the file's one geometry. `plain`: the shape the light is told by.
        static ZftWriter.Packed Pack(List<Piece> parts, Piece plain, byte[] id)
        {
            Piece all = Join(parts, ""); int nv = all.P.Length / 3; if (nv > 65000) throw new Failure(Two.T("الجنط تفاصيله أكثر من اللي تتحمله اللعبة", "The rim has more detail than the game can hold")); double[] P = all.P; CarModel.Normalise(all.N);
            all.T = Neighbours(all.T, nv); var number = new byte[nv]; int at = 0; foreach (Piece p in parts) { byte z = byte.Parse(p.Name); for (int i = 0; i < p.Verts; i++) number[at++] = z; }
            // a palette of numbers by turns round the wheel, for telling them apart in the game
            string test = Environment.GetEnvironmentVariable("CZFT_RIMTEST");
            if (!string.IsNullOrEmpty(test)) { byte[] list = test.Split(',').Select(x => Convert.ToByte(x, 16)).ToArray(); for (int i = 0; i < nv; i++) number[i] = list[Math.Min(list.Length - 1, (int)((Math.Atan2(P[i * 3 + 2], P[i * 3 + 1]) + Math.PI) / (2 * Math.PI) * list.Length))]; }
            double[] open = Open(P, all.N, plain.P, plain.T); var uv = new double[nv * 2];
            ulong[] s0 = new ulong[nv]; uint[] s16 = new uint[nv], s20 = new uint[nv], s24 = new uint[nv], s25 = new uint[nv], s26 = new uint[nv], s28 = new uint[nv], s29 = new uint[nv], s30 = new uint[nv];
            for (int i = 0; i < nv; i++)
            {
                double x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2], r = Math.Sqrt(y * y + z * z);
                s0[i] = ZwStream.PackPosition((uint)M.Clamp((z + 0.52) / 1.04 * 0xFFFFFF, 0, 0xFFFFFF), (uint)M.Clamp((y + 0.52) / 1.04 * 0xFFFFFF, 0, 0xFFFFFF), (uint)M.Clamp((x + 0.38) / 0.64 * 0xFFFF, 0, 0xFFFF));
                // the inner edge goes with the wheel's width, the outer lip with the bends of a hit, the rest with the face
                double back = Math.Max(0, Math.Min(1, (x + 0.03) / 0.28)); int w = r > 0.3 ? (int)Math.Round(back * 255) : 0;
                if (w > 0) { s16[i] = Bytes(255 - w, w, 0, 0); s20[i] = Bytes(FaceBone, InnerBone, 0, 0); }
                else
                {
                    int bend = r > 0.44 ? (int)Math.Round(73 * Math.Min(1, (r - 0.44) / 0.04)) : 0; double turn = Math.Atan2(-y, z) / (2 * Math.PI) * 5; int part = ((int)Math.Round(turn) % 5 + 5) % 5;
                    s16[i] = Bytes(255 - bend, bend, 0, 0); s20[i] = Bytes(FaceBone, bend > 0 ? LipBone + part : 0, 0, 0);
                }
                byte num = number[i]; if (num == Face && x > 0.0 && r > 0.38) num = Barrel;
                s24[i] = Bytes(0, 0, 0, num); s25[i] = Bytes(M.Clamp(55 + 137 * Math.Pow(open[i], 0.8), 0, 255), 128, 128, num == 0xfb ? 252 : 63); s26[i] = Bytes(255, 0, 61, 61);
                uv[i * 2] = 0.4 + y * 0.6; uv[i * 2 + 1] = 0.64 + z * 0.33;
                s28[i] = 53u | 7964u << 16; s29[i] = (uint)M.Clamp(uv[i * 2] * 8192, 0, 32767) | (uint)M.Clamp(uv[i * 2 + 1] * 8192, 0, 32767) << 16; s30[i] = 8192u << 16;
            }
            uint[] w4, w9; ScratchCar.Frames(P, all.N, uv, all.T, nv, out w4, out w9);
            var g = new ZwGeometry { Id = id, PositionMode = 0, PositionOffset = new[] { -0.52f, -0.52f, -0.38f }, PositionScale = new[] { (float)(1.04 / 0xFFFFFF), (float)(1.04 / 0xFFFFFF), (float)(0.64 / 0xFFFF) }, Triangles = all.T };
            g.Streams.Add(ZwStream.From(0, 8, 16, s0)); g.Streams.Add(ZwStream.From(4, 4, 41, w4)); g.Streams.Add(ZwStream.From(9, 4, 24, w9)); g.Streams.Add(ZwStream.From(16, 4, 28, s16)); g.Streams.Add(ZwStream.From(20, 4, 30, s20));
            g.Streams.Add(ZwStream.From(24, 4, 28, s24)); g.Streams.Add(ZwStream.From(25, 4, 28, s25)); g.Streams.Add(ZwStream.From(26, 4, 28, s26));
            g.Streams.Add(ZwStream.From(28, 4, 38, s28)); g.Streams.Add(ZwStream.From(29, 4, 38, s29)); g.Streams.Add(ZwStream.From(30, 4, 38, s30)); g.Streams.Add(ZwStream.From(31, 4, 38, (uint[])s30.Clone()));
            return ZftWriter.PackOne(g, Bones);
        }

        // The rim's three files by suffix, each on the game rim's file of the same suffix (`stock`: image and virtual size).
        public static Dictionary<string, byte[]> Files(Shape s, string name, Dictionary<string, KeyValuePair<byte[], int>> stock)
        {
            Piece plain = Join(Less(s, 2600), ""); ulong h = Hashes.Name64(name); var res = new Dictionary<string, byte[]>();
            var want = new Dictionary<string, int[]> { { "_hi", new[] { Fine } }, { "_mid", new[] { Near, Mid } }, { "", new[] { Far } } };
            foreach (var w in want)
            {
                int k = 0; var made = new List<ZftWriter.Packed>();
                foreach (int target in w.Value) { byte[] id = BitConverter.GetBytes(h ^ (ulong)(w.Key.Length * 16 + k + 1) * 0x9E3779B97F4A7C15UL).Take(7).ToArray(); made.Add(Pack(Less(s, target), plain, id)); k++; }
                res[w.Key] = Onto(stock[w.Key].Key, stock[w.Key].Value, made, h, name, w.Key);
            }
            return res;
        }

        // The rim on a tyre at a wheel's middle, for the picture of the car: `radius` the tyre's, `mark` a ring of this colour on the tyre when it is not empty.
        // `less`: the rim made light (Lighter), the same for all the wheels.
        public static List<Solid> OnTyre(List<Piece> less, double share, double[] c, double radius, System.Drawing.Color mark)
        {
            double h = radius * 0.32, rr = radius * (share > 0.4 && share < 0.85 ? share : 0.64), turn = c[0] > 0 ? -1 : 1; var res = new List<Solid>();
            Action<double[,], System.Drawing.Color> ring = (line, colour) =>
            {
                const int Round = 48; int rows = line.GetLength(0); var P = new List<double>(); var T = new List<int>();
                for (int k = 0; k < rows; k++) for (int i = 0; i < Round; i++) { double a = i * 2 * Math.PI / Round; P.Add(c[0] + turn * line[k, 0]); P.Add(c[1] + turn * line[k, 1] * Math.Cos(a)); P.Add(c[2] + line[k, 1] * Math.Sin(a)); }
                for (int k = 0; k + 1 < rows; k++) for (int i = 0; i < Round; i++) { int j = (i + 1) % Round, a = k * Round + i, b = k * Round + j, d = a + Round, e = b + Round; T.AddRange(new[] { a, b, d, b, e, d }); }
                res.Add(new Solid { Colour = colour, P = P.ToArray(), N = Normals.OfFaces(P.ToArray(), T.ToArray()), T = T.ToArray() });
            };
            ring(new[,] { { -h * 0.9, rr }, { -h, rr + (radius - rr) * 0.45 }, { -h * 0.82, radius * 0.985 }, { -h * 0.4, radius }, { h * 0.4, radius }, { h * 0.82, radius * 0.985 }, { h, rr + (radius - rr) * 0.45 }, { h * 0.9, rr } }, System.Drawing.Color.FromArgb(29, 29, 31));
            if (!mark.IsEmpty) ring(new[,] { { -h * 1.02, rr + (radius - rr) * 0.35 }, { -h * 1.02, rr + (radius - rr) * 0.55 } }, mark);
            foreach (Piece p in less)
            {
                var P = new double[p.P.Length]; var N = new double[p.P.Length];
                for (int i = 0; i < P.Length; i += 3)
                {
                    P[i] = c[0] + turn * p.P[i] / 0.25 * h * 0.92; P[i + 1] = c[1] + turn * p.P[i + 1] / 0.5 * rr; P[i + 2] = c[2] + p.P[i + 2] / 0.5 * rr;
                    N[i] = turn * p.N[i]; N[i + 1] = turn * p.N[i + 1]; N[i + 2] = p.N[i + 2];
                }
                res.Add(new Solid { Colour = Look(p.Name), P = P, N = N, T = (int[])p.T.Clone() });
            }
            return res;
        }
        public static List<Piece> Lighter(Shape s) { return Less(s, 12000); }

        static System.Drawing.Color Look(string k) { switch (byte.Parse(k)) { case Dark: return System.Drawing.Color.FromArgb(38, 38, 40); case Shiny: return System.Drawing.Color.FromArgb(226, 228, 232); case Cap: return System.Drawing.Color.FromArgb(96, 98, 102); case Barrel: return System.Drawing.Color.FromArgb(90, 91, 94); default: return System.Drawing.Color.FromArgb(176, 178, 182); } }

        // The shape as a picture file of the 3D view (Solid).
        public static void Picture(Shape s, string path)
        {
            Func<string, System.Drawing.Color> look = Look;
            Solid.Save(path, Less(s, 60000).Select(p => new Solid { P = p.P, N = p.N, T = p.T, Colour = look(p.Name) }).ToList());
        }

        // The rim as the program's page shows it, a little from the side.
        public static byte[] Portrait(Shape s)
        {
            const int Side = 248; string mesh = System.IO.Path.GetTempFileName();
            try
            {
                Picture(s, mesh); var shot = new Shot(Side, Side, System.Drawing.Color.FromArgb(23, 23, 25), 3); shot.Look(new[] { -3.0, -1.15, 0.35 }, new[] { 0.0, 0.0, 0.0 }); shot.Ortho(1.22);
                foreach (Solid p in Solid.Load(mesh)) shot.Draw(p.P, p.N, p.T, p.Colour, null, null, 0.5, false);
                using (var b = shot.Picture()) using (var m = new System.IO.MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); return m.ToArray(); }
            }
            finally { try { System.IO.File.Delete(mesh); } catch { } }
        }

        // The rim as the garage's list shows the game's own: grey metal with nothing behind it, its face turned a little to
        // the right. `TileSide` squared pixels of four bytes (red, green, blue, how much is covered).
        public const int TileSide = 256;
        public static byte[] Tile(Shape s)
        {
            const int Ss = 4, W = TileSide * Ss; var depth = new float[W * W]; var shade = new float[W * W];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.MaxValue;
            // The camera: in front of the face, a little to its side and above.
            double[] f = Unit(3.0, -1.5, -0.42), r = Unit(f[1], -f[0], 0), u = Cross(r, f);
            var parts = Less(s, 160000); double lowX = 9, highX = -9, lowY = 9, highY = -9;
            foreach (Piece p in parts) for (int i = 0; i + 2 < p.P.Length; i += 3)
                { double x = Dot(r, p.P, i), y = Dot(u, p.P, i); lowX = Math.Min(lowX, x); highX = Math.Max(highX, x); lowY = Math.Min(lowY, y); highY = Math.Max(highY, y); }
            double k = W * 0.86 / Math.Max(1e-6, Math.Max(highX - lowX, highY - lowY)), mx = (lowX + highX) / 2, my = (lowY + highY) / 2;
            foreach (Piece p in parts)
            {
                byte kind; byte.TryParse(p.Name, out kind); float tone = kind == Dark ? 0.22f : kind == Shiny ? 1.12f : kind == Cap ? 0.72f : kind == Barrel ? 0.62f : 1f;
                int n = p.P.Length / 3; var q = new float[n * 3]; var l = new float[n];
                for (int i = 0; i < n; i++)
                {
                    q[i * 3] = (float)(W / 2.0 + (Dot(r, p.P, i * 3) - mx) * k); q[i * 3 + 1] = (float)(W / 2.0 - (Dot(u, p.P, i * 3) - my) * k); q[i * 3 + 2] = (float)Dot(f, p.P, i * 3);
                    double nx = Dot(r, p.N, i * 3), ny = Dot(u, p.N, i * 3), nz = -Dot(f, p.N, i * 3); if (nz < 0) { nx = -nx; ny = -ny; nz = -nz; }
                    double len = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (len < 1e-9) { nz = 1; len = 1; } nx /= len; ny /= len; nz /= len;
                    // (what the metal mirrors: a room light above, a wide lamp before the face, a darker floor)
                    double ry = 2 * nz * ny, rx = 2 * nz * nx, rz = 2 * nz * nz - 1, lamp = Math.Max(0, 0.50 * rx + 0.45 * ry + 0.74 * rz), key = Math.Max(0, 0.42 * nx + 0.42 * ny + 0.80 * nz);
                    l[i] = tone * (float)(0.07 + 0.60 * key * key + 0.16 * (0.5 + 0.5 * ry) + 0.30 * Math.Pow(lamp, 6));
                }
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t], b = p.T[t + 1], c = p.T[t + 2]; float ax = q[a * 3], ay = q[a * 3 + 1], bx = q[b * 3], by = q[b * 3 + 1], cx = q[c * 3], cy = q[c * 3 + 1], area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                    if (Math.Abs(area) < 1e-6f) continue;
                    int x0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.5f)), x1 = Math.Min(W - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - 0.5f)), y0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)) - 0.5f)), y1 = Math.Min(W - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy)) - 0.5f));
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f, wb = ((px - ax) * (cy - ay) - (py - ay) * (cx - ax)) / area, wc = ((bx - ax) * (py - ay) - (by - ay) * (px - ax)) / area, wa = 1 - wb - wc;
                        if (wa < 0 || wb < 0 || wc < 0) continue; float z = wa * q[a * 3 + 2] + wb * q[b * 3 + 2] + wc * q[c * 3 + 2]; int at = y * W + x;
                        if (z < depth[at]) { depth[at] = z; shade[at] = wa * l[a] + wb * l[b] + wc * l[c]; }
                    }
                }
            }
            // What stands close in front of a place takes its light (the depth of the barrel, the feet of the spokes).
            var res = new byte[TileSide * TileSide * 4]; var ring = new List<int[]>();
            for (int i = 0; i < 16; i++) foreach (double o in new[] { 0.012, 0.03, 0.065 }) ring.Add(new[] { (int)Math.Round(Math.Cos(i * Math.PI / 8) * o * W), (int)Math.Round(Math.Sin(i * Math.PI / 8) * o * W) });
            Parallel.For(0, TileSide, ty =>
            {
                for (int tx = 0; tx < TileSide; tx++)
                {
                    float sum = 0; int seen = 0;
                    for (int j = 0; j < Ss; j++) for (int i = 0; i < Ss; i++)
                    {
                        int x = tx * Ss + i, y = ty * Ss + j, at = y * W + x; float z = depth[at]; if (z == float.MaxValue) continue; float hid = 0;
                        foreach (int[] o in ring) { int X = x + o[0], Y = y + o[1]; if (X < 0 || Y < 0 || X >= W || Y >= W) continue; float d = z - depth[Y * W + X]; if (d > 0.012f) hid += d < 0.25f ? 1f : 0.7f; }
                        sum += shade[at] * (1 - 0.78f * hid / ring.Count); seen++;
                    }
                    int g = seen == 0 ? 0 : (int)Math.Round(255 * Math.Pow(Math.Min(1, Math.Max(0, sum / seen)), 0.7)), e = (ty * TileSide + tx) * 4;
                    res[e] = (byte)g; res[e + 1] = (byte)g; res[e + 2] = (byte)Math.Min(255, g + 2); res[e + 3] = (byte)(255 * seen / (Ss * Ss));
                }
            });
            // (where nothing is, the colour of what is beside it: the smaller picture mixes its pixels)
            for (int step = 0; step < 6; step++)
            {
                var was = (byte[])res.Clone();
                for (int y = 0; y < TileSide; y++) for (int x = 0; x < TileSide; x++)
                {
                    int e = (y * TileSide + x) * 4; if (was[e + 3] != 0 || was[e] != 0) continue; int sum = 0, count = 0;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { int X = x + i, Y = y + j; if (X < 0 || Y < 0 || X >= TileSide || Y >= TileSide) continue; int o = (Y * TileSide + X) * 4; if (was[o] != 0) { sum += was[o]; count++; } }
                    if (count > 0) res[e] = res[e + 1] = res[e + 2] = (byte)(sum / count);
                }
            }
            return res;
        }
        static double[] Unit(double x, double y, double z) { double l = Math.Sqrt(x * x + y * y + z * z); return new[] { x / l, y / l, z / l }; }
        static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        static double Dot(double[] a, double[] p, int i) { return a[0] * p[i] + a[1] * p[i + 1] + a[2] * p[i + 2]; }

        static void Need(bool ok) { if (!ok) throw new Failure(Two.T("ملف جنوط اللعبة مو بالصيغة المعروفة", "The game's rim file is not in the known form")); }

        // A game rim's file with other geometries, one a level.
        static byte[] Onto(byte[] stock, int virt, List<ZftWriter.Packed> made, ulong hash, string name, string suffix)
        {
            // (the file's own name, told inside it, at the end of its first part)
            byte[] word = Encoding.ASCII.GetBytes(name + suffix + ".#dr"); int old = virt; virt = old + (word.Length + 16) / 16 * 16;
            var r = new Res(stock, old); var d = new byte[virt]; Buffer.BlockCopy(stock, 0, d, 0, old); word.CopyTo(d, old); Zft.Put64(d, 0xa8, Res.VBase + (ulong)old); var phys = new List<byte>(); var moved = new HashSet<int>(); int level = 0;
            float[] lo = { 9, 9, 9 }, hi = { -9, -9, -9 }; foreach (var g in made) for (int k = 0; k < 3; k++) { lo[k] = Math.Min(lo[k], g.Min[k]); hi[k] = Math.Max(hi[k], g.Max[k]); }
            int tabs = r.Ptr(0xb0), page = r.Ptr(8); Need(tabs >= 0 && page >= 0 && r.U16(tabs + 0x48) == made.Count && r.U16(tabs + 8) == made.Count * 4);
            int density = r.Ptr(tabs), boxes = r.Ptr(tabs + 0x40);
            foreach (var g in made)
            {
                int lod = r.Ptr(0x50 + level * 8); Need(lod >= 0 && r.U16(lod + 8) == 1); int model = r.Ptr(r.Ptr(lod)); Need(model >= 0 && r.U16(model + 0x10) == 1); int geo = r.Ptr(r.Ptr(model + 8)), box = r.Ptr(model + 0x18);
                int vb = r.Ptr(geo + 8), ml = r.Ptr(geo + 0x40), mb = r.Ptr(ml), lay = r.Ptr(vb + 0x40); Need(vb >= 0 && ml >= 0 && mb >= 0 && lay >= 0 && box >= 0);
                while (phys.Count % 16 != 0) phys.Add(0); ulong v = Res.PBase + (ulong)phys.Count; phys.AddRange(g.Verts);
                while (phys.Count % 16 != 0) phys.Add(0); ulong m = Res.PBase + (ulong)phys.Count; phys.AddRange(g.Meshes);
                Zft.Put32(d, vb + 8, (uint)g.Verts.Length / 4); Zft.Put64(d, vb + 0x18, v); Zft.Put32(d, mb + 8, (uint)g.Meshes.Length / 4); Zft.Put64(d, mb + 0x18, m); moved.Add(vb + 0x18); moved.Add(mb + 0x18);
                for (int i = 0; i < 52; i++) { Zft.Put32(d, lay + i * 4, (uint)g.At[i]); d[lay + 208 + i] = g.Sizes[i]; d[lay + 260 + i] = g.Formats[i]; }
                Zft.Put64(d, lay + 312, 1 | (ulong)g.Stride << 2 | (ulong)g.Count << 10);
                Zft.Put16(d, ml + 8, g.Meshlets); Zft.Put16(d, ml + 10, g.Triangles & 0xFFFF); d[ml + 12] = (byte)g.F1; Zft.Put16(d, ml + 13, g.References & 0xFFFF); d[ml + 15] = (byte)(g.Tail != 0 ? 0x80 : 0);
                byte[] id = BitConverter.GetBytes(hash ^ (ulong)(suffix.Length * 16 + level + 1) * 0x9E3779B97F4A7C15UL); Buffer.BlockCopy(id, 0, d, geo + 0x31, 7);
                for (int k = 0; k < 4; k++) { int a = k == 3 ? 0 : k; Zft.PutF(d, box + k * 4, g.Min[a]); Zft.PutF(d, box + 16 + k * 4, g.Max[a]); Zft.PutF(d, density + (level * 4 + k) * 4, g.Density[k]); }
                int o = boxes + level * 80; for (int k = 0; k < 20; k++) Zft.PutF(d, o + k * 4, 0); for (int k = 0; k < 3; k++) { Zft.PutF(d, o + k * 4, g.Min[k]); Zft.PutF(d, o + 16 + k * 4, g.Max[k]); Zft.PutF(d, o + 32 + k * 20, 1); }
                level++;
            }
            // what else of the game's file lies in its second part (the paints' small table of colours): it goes along
            var ends = Enumerable.Range(0, old / 8).Select(i => BitConverter.ToUInt64(stock, i * 8)).Where(p => p >= Res.PBase && p < Res.PBase + (ulong)(stock.Length - old)).Select(p => (int)(p - Res.PBase)).Concat(new[] { stock.Length - old }).Distinct().OrderBy(x => x).ToList(); int kept = 0;
            for (int i = 0; i + 8 <= old; i += 8)
            {
                ulong p = BitConverter.ToUInt64(stock, i); if (p < Res.PBase || p >= Res.PBase + (ulong)(stock.Length - old) || moved.Contains(i)) continue;
                int from = (int)(p - Res.PBase), size = Math.Min(0x1000, ends.First(x => x > from) - from); while (phys.Count % 0x100 != 0) phys.Add(0); kept++;
                Zft.Put64(d, i, Res.PBase + (ulong)phys.Count); for (int k = 0; k < size; k++) phys.Add(stock[old + from + k]);
            }
            Need(kept == 1);
            double far = 0; for (int k = 0; k < 3; k++) { Zft.PutF(d, 0x20 + k * 4, (lo[k] + hi[k]) / 2); Zft.PutF(d, 0x30 + k * 4, lo[k]); Zft.PutF(d, 0x40 + k * 4, hi[k]); far += (hi[k] - lo[k]) * (hi[k] - lo[k]); } Zft.PutF(d, 0x2c, Math.Sqrt(far) / 2);
            // (a buffer that lies across the file's last 64 KiB line is not read: a file over one line is filled up to the next)
            while (phys.Count % (phys.Count < 0x10000 ? 16 : 0x10000) != 0) phys.Add(0); Need((d[page + 8] == 1 || d[page + 8] == 2) && (d[page + 9] == 1 || d[page + 9] == 2)); d[page + 9] = (byte)((phys.Count & 0xFFFF) == 0 || phys.Count < 0x10000 ? 1 : 2);
            var res = new byte[16 + virt + phys.Count]; Encoding.ASCII.GetBytes("RSC8").CopyTo(res, 0); Zft.Put32(res, 4, 0x1FB1); Zft.Put32(res, 8, (uint)virt | 0xB); Zft.Put32(res, 12, (uint)phys.Count | 1);
            Buffer.BlockCopy(d, 0, res, 16, virt); phys.CopyTo(res, 16 + virt); return res;
        }
    }
}
