// HeadGlass.cs: a head lamp that is only a white face. The game draws a lamp's face that is not lit as bright metal: a white
// dome looks like a painted ball. Such a lamp is taken apart into what a real one is made of: its own dome becomes the clear
// glass, behind it comes a hollow mirror, and in the middle of that the bulb.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class HeadGlass
    {
        const int Round = 48, Rings = 10; const string Mirror = "czft lamp mirror";

        public static void Make(List<Piece> pieces, CarModel model, Func<Piece, double, List<Piece>> clusters, bool quiet)
        {
            bool pane; int made = 0; var left = new Dictionary<string, int>();
            Func<Piece, Regex, bool> lamp = (p, r) => { string b = p.Tris > 0 ? ScratchSkeleton.LampOf(p, out pane) : null; return b != null && r.IsMatch(b); };
            var head = new Regex("^(headlight|foglight_[lr]f)"); var heads = pieces.Where(p => p.Role == "lightinner" && p.Rigid == null && !Lamps.IsLed(p) && lamp(p, head) && Plain(p, model)).ToList(); if (heads.Count == 0) return;
            double all = 0; int n = 0; foreach (Piece p in pieces) for (int i = 1; i < p.P.Length; i += 3) { all += p.P[i]; n++; } double mid = all / Math.Max(1, n);
            foreach (Piece p in heads)
            {
                var parts = clusters(p, 0.010); var keep = new List<Piece>(); var add = new List<Piece>();
                foreach (Piece q in parts)
                {
                    string no = One(q, p, pieces, model, Middle(q, 1) > mid ? 1 : -1, add); if (no == null) made++; else { keep.Add(q); no = no.Split(new[] { " (" }, StringSplitOptions.None)[0]; int c; left.TryGetValue(no, out c); left[no] = c + 1; }
                }
                if (keep.Count == parts.Count) continue;
                pieces.Remove(p); foreach (Piece q in keep) { q.Name = p.Name; q.Role = p.Role; pieces.Add(q); } pieces.AddRange(add);
            }
            if (made > 0 && model.Textures != null) { model.Textures[Mirror] = new[] { 0.86, 0.87, 0.88, 0 }; if (model.Pictures != null) model.Pictures[Mirror] = Picture; }
            if (!quiet) Console.Error.WriteLine("plain head lamps given a mirror, a bulb and a glass: " + made + (left.Count == 0 ? "" : ", left as they are: " + string.Join(", ", left.Select(kv => kv.Value + " " + kv.Key).ToArray())));
        }

        static bool Plain(Piece p, CarModel model)
        {
            double[] c; if (!model.LookOf(p, out c) || Math.Min(c[0], Math.Min(c[1], c[2])) < 0.45) return false;
            string t = p.Texture ?? ""; return p.UV == null || t == "" || t.StartsWith("colour ") || model.Pictures == null || !model.Pictures.ContainsKey(t);
        }

        static double Middle(Piece p, int axis) { double lo = double.MaxValue, hi = double.MinValue; for (int i = axis; i < p.P.Length; i += 3) { lo = Math.Min(lo, p.P[i]); hi = Math.Max(hi, p.P[i]); } return (lo + hi) / 2; }

        // null: done; else why this one stays as it is
        static string One(Piece q, Piece whole, List<Piece> pieces, CarModel model, int f, List<Piece> add)
        {
            double cx = Middle(q, 0), cz = Middle(q, 2), w = 0, h = 0; for (int i = 0; i < q.P.Length; i += 3) { w = Math.Max(w, 2 * Math.Abs(q.P[i] - cx)); h = Math.Max(h, 2 * Math.Abs(q.P[i + 2] - cz)); }
            if (Math.Min(w, h) < 0.05 || Math.Max(w, h) > 0.40 || Math.Max(w, h) > 2.5 * Math.Min(w, h)) return "size";
            // its outline as it is seen from the front, one point every few degrees, and how far forward the face is there
            var rim = new double[Round]; var at = new double[Round]; List<double[]> tri = Triangles(q); double area = 0;
            foreach (double[] t in tri) area += Math.Abs((t[3] - t[0]) * (t[8] - t[2]) - (t[5] - t[2]) * (t[6] - t[0])) / 2;
            for (int a = 0; a < Round; a++)
            {
                double dx = Math.Cos(2 * Math.PI * a / Round), dz = Math.Sin(2 * Math.PI * a / Round), lo = 0, hi = Math.Max(w, h), y; bool any = false;
                for (int k = 0; k < 40; k++) { double r = hi * (k + 0.5) / 40; if (Hit(tri, cx + dx * r, cz + dz * r, f, out y)) { lo = r; any = true; } else if (any) { hi = r; break; } }
                if (!any) return "hollow";
                for (int k = 0; k < 14; k++) { double r = (lo + hi) / 2; if (Hit(tri, cx + dx * r, cz + dz * r, f, out y)) { lo = r; at[a] = y; } else hi = r; }
                if (at[a] == 0) Hit(tri, cx + dx * lo * 0.995, cz + dz * lo * 0.995, f, out at[a]);
                rim[a] = lo;
            }
            double seen = 0; for (int a = 0; a < Round; a++) seen += rim[a] * rim[(a + 1) % Round] * Math.Sin(2 * Math.PI / Round) / 2;
            if (seen < 0.6 * w * h) return "shape"; if (at.Max() - at.Min() > 0.05) return "turned"; if (area > 3.4 * seen) return "layers";
            // nothing of the model's own may be in front of it (it has a glass) or closer behind it than a mirror is deep
            double small = Math.Min(w, h), deep = 0.34 * small, centre; if (!Hit(tri, cx, cz, f, out centre)) return "hollow";
            var near = pieces.Where(o => o != whole && o.Tris > 0 && o.Role != "drop").Select(o => new { P = o, T = Triangles(o, cx - w / 2, cx + w / 2, cz - h / 2, cz + h / 2, centre) }).Where(o => o.T.Count > 0).ToList();
            foreach (var o in near)
                for (int a = 0; a < Round; a += 3) for (int k = 0; k < 6; k++)
                {
                    double s = k * 0.16, r = rim[a] * s, x = cx + Math.Cos(2 * Math.PI * a / Round) * r, z = cz + Math.Sin(2 * Math.PI * a / Round) * r, y = at[a];
                    foreach (double d in Hits(o.T, x, z))
                    {
                        double front = (d - centre) * f; if (front > 0.0 && front < 0.12 && (o.P.Role == "lens" || o.P.Role == "glass")) return "has a glass";
                        double back = (y - d) * f; if (back > -0.002 && back < 0.3) deep = Math.Min(deep, (back - 0.004) / Math.Max(0.05, 1 - s * s));
                    }
                }
            // (where a car has only a black plate close behind its lamps the hollow is shallow, and lit as if it were deep)
            double full = 0.34 * small; if (deep < 0.004) return string.Format(CultureInfo.InvariantCulture, "no room ({0:0.0} cm)", deep * 100);
            string bone = LampWords.Head(whole);
            // the glass: the lamp's own face
            add.Add(new Piece { Name = bone + ".@cover." + whole.Name, Material = whole.Material, Texture = "", Bone = whole.Bone, Role = "lens", P = (double[])q.P.Clone(), N = q.N == null ? null : (double[])q.N.Clone(), UV = q.UV == null ? null : (double[])q.UV.Clone(), T = (int[])q.T.Clone() });
            // the mirror: a hollow from just inside the outline to its full depth in the middle
            add.Add(Dish(whole, model, f, cx, cz, a => rim[a] * 0.985, a => at[a] - f * 0.003, (a, s) => -deep * (1 - s * s), full / deep));
            // the bulb: a small round cap standing in it
            double b = 0.13 * small, top = 0.55 * deep, seat = at.Average() - f * 0.003;
            add.Add(Dish(whole, model, f, cx, cz, a => b, a => seat, (a, s) => -deep + top * Math.Sqrt(Math.Max(0, 1 - s * s * s * s)), Math.Max(1, 0.8 * b / top)));
            return null;
        }

        // a round surface looking forward: how wide it is each way, where its edge is, and how far forward of that it stands at each share of the way out
        static Piece Dish(Piece like, CarModel model, int f, double cx, double cz, Func<int, double> wide, Func<int, double> edge, Func<int, double, double> stand, double bend)
        {
            var P = new double[(1 + Round * Rings) * 3]; var UV = new double[(1 + Round * Rings) * 2]; var T = new List<int>(); double middle = 0; for (int a = 0; a < Round; a++) middle += edge(a) / Round;
            P[0] = cx; P[1] = middle + f * stand(0, 0); P[2] = cz; UV[0] = UV[1] = 0.5;
            for (int k = 1; k <= Rings; k++) for (int a = 0; a < Round; a++)
            {
                double s = k / (double)Rings, dx = Math.Cos(2 * Math.PI * a / Round), dz = Math.Sin(2 * Math.PI * a / Round); int v = 1 + (k - 1) * Round + a;
                P[v * 3] = cx + dx * wide(a) * s; P[v * 3 + 1] = middle + (edge(a) - middle) * s + f * stand(a, s); P[v * 3 + 2] = cz + dz * wide(a) * s; UV[v * 2] = 0.5 + 0.49 * s * dx; UV[v * 2 + 1] = 0.5 - 0.49 * s * dz;
            }
            Action<int, int, int> t = (i, j, k) => { double y = (P[j * 3 + 2] - P[i * 3 + 2]) * (P[k * 3] - P[i * 3]) - (P[j * 3] - P[i * 3]) * (P[k * 3 + 2] - P[i * 3 + 2]); T.Add(i); if (y * f > 0) { T.Add(j); T.Add(k); } else { T.Add(k); T.Add(j); } };
            for (int a = 0; a < Round; a++)
            {
                int b = (a + 1) % Round; t(0, 1 + a, 1 + b);
                for (int k = 1; k < Rings; k++) { int i = 1 + (k - 1) * Round, o = 1 + k * Round; t(i + a, o + a, o + b); t(i + a, o + b, i + b); }
            }
            var N = new double[P.Length]; var S = (double[])P.Clone(); for (int v = 1; v < S.Length; v += 3) S[v] *= bend;      // (lit as if it stood that many times as deep)
            for (int i = 0; i < T.Count; i += 3)
            {
                int p = T[i] * 3, q = T[i + 1] * 3, r = T[i + 2] * 3; double ux = S[q] - S[p], uy = S[q + 1] - S[p + 1], uz = S[q + 2] - S[p + 2], vx = S[r] - S[p], vy = S[r + 1] - S[p + 1], vz = S[r + 2] - S[p + 2];
                foreach (int v in new[] { p, q, r }) { N[v] += uy * vz - uz * vy; N[v + 1] += uz * vx - ux * vz; N[v + 2] += ux * vy - uy * vx; }
            }
            for (int v = 0; v < N.Length; v += 3) { double l = Math.Sqrt(N[v] * N[v] + N[v + 1] * N[v + 1] + N[v + 2] * N[v + 2]); if (l > 0) { N[v] /= l; N[v + 1] /= l; N[v + 2] /= l; } }
            return new Piece { Name = like.Name, Material = like.Material, Texture = Mirror, Bone = like.Bone, Role = "lightinner", P = P, N = N, UV = UV, T = T.ToArray(), Solid = true };
        }

        // the mirror's picture: brightest in the middle, with the fine upright steps of a head lamp's mirror
        static Pic Picture()
        {
            const int n = 256; var p = new Pic(n, n);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                double u = (x + 0.5) / n * 2 - 1, v = (y + 0.5) / n * 2 - 1, r = Math.Min(1, Math.Sqrt(u * u + v * v)), g = 1 - 0.30 * r * r;
                g *= 0.93 + 0.07 * Math.Cos(Math.Atan2(v, u) * 32) * Math.Min(1, r * 3); if (r > 0.30 && r < 0.34 || r > 0.94) g *= 0.72;
                byte b = (byte)(255 * Math.Max(0, Math.Min(1, g))); int i = (y * n + x) * 4; p.D[i] = b; p.D[i + 1] = b; p.D[i + 2] = (byte)Math.Min(255, b + 3); p.D[i + 3] = 255;
            }
            return p;
        }

        static List<double[]> Triangles(Piece p, double x0 = -99, double x1 = 99, double z0 = -99, double z1 = 99, double y = double.NaN)
        {
            var res = new List<double[]>();
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int i = p.T[t] * 3, j = p.T[t + 1] * 3, k = p.T[t + 2] * 3; double[] P = p.P;
                if (Math.Max(P[i], Math.Max(P[j], P[k])) < x0 || Math.Min(P[i], Math.Min(P[j], P[k])) > x1 || Math.Max(P[i + 2], Math.Max(P[j + 2], P[k + 2])) < z0 || Math.Min(P[i + 2], Math.Min(P[j + 2], P[k + 2])) > z1) continue;
                if (!double.IsNaN(y) && Math.Min(Math.Abs(P[i + 1] - y), Math.Min(Math.Abs(P[j + 1] - y), Math.Abs(P[k + 1] - y))) > 1.0) continue;
                res.Add(new[] { P[i], P[i + 1], P[i + 2], P[j], P[j + 1], P[j + 2], P[k], P[k + 1], P[k + 2] });
            }
            return res;
        }

        static IEnumerable<double> Hits(List<double[]> tri, double x, double z)
        {
            foreach (double[] t in tri)
            {
                double ax = t[0] - x, az = t[2] - z, bx = t[3] - x, bz = t[5] - z, cx = t[6] - x, cz = t[8] - z, u = bx * cz - bz * cx, v = cx * az - cz * ax, w = ax * bz - az * bx, s = u + v + w;
                if (Math.Abs(s) < 1e-14 || !(u >= 0 && v >= 0 && w >= 0 || u <= 0 && v <= 0 && w <= 0)) continue; yield return (u * t[1] + v * t[4] + w * t[7]) / s;
            }
        }

        // the foremost place of the face there
        static bool Hit(List<double[]> tri, double x, double z, int f, out double y)
        {
            y = 0; bool any = false; foreach (double d in Hits(tri, x, z)) if (!any || (d - y) * f > 0) { y = d; any = true; } return any;
        }
    }
}
