// BumperCut.cs: some models' bumpers reach up to the lamps, higher than the garage's own bumpers. When the garage puts one
// on, the game hides the model's bumper whole and the car would be open above the new one. So what is higher than the
// garage's bumpers at the corners is cut off here and stays on the body.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    static class BumperCut
    {
        const double Least = 0.04;           // metres: a bumper less than this above the garage's stays whole

        /// <summary>Cuts the pieces on each bumper at its height; the upper halves are added to the pieces. Returns them with their end.</summary>
        public static Dictionary<Piece, string> Make(List<Piece> pieces, Dictionary<Piece, string> ends, Dictionary<string, double> tops, List<string> notes)
        {
            var res = new Dictionary<Piece, string>(); if (tops == null) return res;
            foreach (var t in tops)
            {
                var on = ends.Where(kv => kv.Value == t.Key).Select(kv => kv.Key).ToList(); if (on.Count == 0) continue;
                double hi = double.MinValue; foreach (Piece p in on) for (int i = 2; i < p.P.Length; i += 3) hi = Math.Max(hi, p.P[i]);
                if (hi < t.Value + Least) continue;
                int tris = 0;
                foreach (Piece p in on)
                {
                    double lo = double.MaxValue, top = double.MinValue; for (int i = 2; i < p.P.Length; i += 3) { lo = Math.Min(lo, p.P[i]); top = Math.Max(top, p.P[i]); }
                    if (top <= t.Value + 0.005) continue;
                    if (lo >= t.Value - 0.005) { p.Name = "above." + p.Name; p.Bone = null; ends.Remove(p); res[p] = t.Key; tris += p.Tris; continue; }
                    Piece up = Half(p, t.Value, true), down = Half(p, t.Value, false); if (up.Tris == 0 || down.Tris == 0) continue;
                    p.P = down.P; p.N = down.N; p.UV = down.UV; p.T = down.T; pieces.Add(up); res[up] = t.Key; tris += up.Tris;
                }
                notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}: {1:0.00} m of it is higher than the garage's bumpers and stays on the body ({2} triangles)", t.Key, hi - t.Value, tris));
            }
            return res;
        }

        // the part of a piece over (or under) a height, its triangles cut there
        static Piece Half(Piece p, double z, bool over)
        {
            var P = new List<double>(); var N = p.N == null ? null : new List<double>(); var UV = p.UV == null ? null : new List<double>(); var T = new List<int>();
            var old = new Dictionary<int, int>(); var cut = new Dictionary<long, int>();
            Func<int, double> side = v => over ? p.P[v * 3 + 2] - z : z - p.P[v * 3 + 2];
            Func<int, int> keep = v =>
            {
                int n; if (old.TryGetValue(v, out n)) return n;
                old[v] = n = P.Count / 3; for (int k = 0; k < 3; k++) { P.Add(p.P[v * 3 + k]); if (N != null) N.Add(p.N[v * 3 + k]); }
                if (UV != null) { UV.Add(p.UV[v * 2]); UV.Add(p.UV[v * 2 + 1]); } return n;
            };
            Func<int, int, int> between = (a, b) =>
            {
                if (a > b) { int s = a; a = b; b = s; } long key = (long)a << 32 | (uint)b; int n; if (cut.TryGetValue(key, out n)) return n;
                double u = side(a) / (side(a) - side(b)); cut[key] = n = P.Count / 3;
                for (int k = 0; k < 3; k++) { P.Add(p.P[a * 3 + k] + (p.P[b * 3 + k] - p.P[a * 3 + k]) * u); if (N != null) N.Add(p.N[a * 3 + k] + (p.N[b * 3 + k] - p.N[a * 3 + k]) * u); }
                if (UV != null) for (int k = 0; k < 2; k++) UV.Add(p.UV[a * 2 + k] + (p.UV[b * 2 + k] - p.UV[a * 2 + k]) * u); return n;
            };
            var poly = new List<int>(4);
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                poly.Clear();
                for (int k = 0; k < 3; k++)
                {
                    int a = p.T[t + k], b = p.T[t + (k + 1) % 3]; bool ia = side(a) >= 0, ib = side(b) >= 0;
                    if (ia) poly.Add(keep(a)); if (ia != ib) poly.Add(between(a, b));
                }
                for (int k = 2; k < poly.Count; k++) { T.Add(poly[0]); T.Add(poly[k - 1]); T.Add(poly[k]); }
            }
            return new Piece { Name = "above." + p.Name, Material = p.Material, Texture = p.Texture, Role = p.Role, Part = p.Part, Image = p.Image, OnSheet = p.OnSheet,
                P = P.ToArray(), N = N == null ? null : N.ToArray(), UV = UV == null ? null : UV.ToArray(), T = T.ToArray() };
        }
    }
}
