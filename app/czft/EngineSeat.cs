// EngineSeat.cs: where an engine from a game car stands under a model's bonnet, so nothing of it comes through the skin:
// the least move back, down and the least shrinking that keep it 2 cm under the bonnet and behind its front edge.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    class EngineSeat
    {
        const double Cell = 0.04, Room = 0.02;
        readonly Dictionary<long, double> under = new Dictionary<long, double>();      // the bonnet's lowest point over each cell
        double front = double.MinValue; readonly double[] pivot = new double[3];
        public double Back, Down, Scale = 1; public int Before, After, Pressed;

        static long Key(double x, double y) { return ((long)Math.Floor(x / Cell) + 4096) << 20 | ((long)Math.Floor(y / Cell) + 4096); }
        double Lid(double x, double y) { double z; return under.TryGetValue(Key(x, y), out z) ? z - Room : double.MaxValue; }

        /// <summary>Null when the model has no bonnet of its own, or the engine is under it as it stands.</summary>
        public static EngineSeat Find(List<Piece> pieces, List<double[]> engine)
        {
            var s = new EngineSeat(); int n = engine.Sum(p => p.Length / 3); if (n == 0) return null;
            foreach (Piece p in pieces)
            {
                if (p.Rigid == null || !p.Rigid.Contains("bonnet") || p.Role != "paint" && p.Role != "paintdoor") continue;
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double len = 0;
                    for (int k = 0; k < 2; k++) len = Math.Max(len, Math.Max(Math.Abs(p.P[b + k] - p.P[a + k]), Math.Max(Math.Abs(p.P[c + k] - p.P[a + k]), Math.Abs(p.P[c + k] - p.P[b + k]))));
                    int m = 1 + Math.Min(60, (int)(len / (Cell * 0.7)));
                    for (int i = 0; i <= m; i++) for (int j = 0; i + j <= m; j++)
                    {
                        double u = (double)i / m, v = (double)j / m, w = 1 - u - v, x = p.P[a] * w + p.P[b] * u + p.P[c] * v, y = p.P[a + 1] * w + p.P[b + 1] * u + p.P[c + 1] * v, z = p.P[a + 2] * w + p.P[b + 2] * u + p.P[c + 2] * v, old;
                        long k = Key(x, y); if (!s.under.TryGetValue(k, out old) || z < old) s.under[k] = z; s.front = Math.Max(s.front, y);
                    }
                }
            }
            if (s.under.Count < 60) return null;
            // a bonnet's own turned-down edge is not a roof over anything: a cell far lower than what is round it takes its neighbours' height
            foreach (long k in s.under.Keys.ToList())
            {
                var near = new List<double>(); for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) { double z; if (s.under.TryGetValue(k + ((long)i << 20) + j, out z)) near.Add(z); }
                near.Sort(); if (near.Count > 6 && near[near.Count / 2] - s.under[k] > 0.05) s.under[k] = near[near.Count / 2] - 0.02;
            }
            s.front -= 0.03;
            int step = Math.Max(1, n / 4000); var q = new List<double>(); int at = 0;
            foreach (double[] p in engine) for (int i = 0; i + 2 < p.Length; i += 3, at++) if (at % step == 0) { q.Add(p[i]); q.Add(p[i + 1]); q.Add(p[i + 2]); }
            double[] P = q.ToArray(); int m0 = P.Length / 3; s.pivot[0] = 0; s.pivot[1] = double.MaxValue; s.pivot[2] = double.MaxValue;
            for (int i = 0; i < P.Length; i += 3) { s.pivot[1] = Math.Min(s.pivot[1], P[i + 1]); s.pivot[2] = Math.Min(s.pivot[2], P[i + 2]); }      // it shrinks towards its rear and its bottom
            s.Before = s.Out(P); if (s.Before == 0) return null;
            double best = double.MaxValue; double[] take = null;
            for (int c = 0; c <= 6; c++) for (int b = 0; b <= 10; b++) for (int d = 0; d <= 8; d++)
            {
                s.Scale = 1 - 0.05 * c; s.Back = 0.04 * b; s.Down = 0.03 * d;
                double cost = c * 0.9 + b * 0.5 + d * 0.5; if (cost >= best) continue;
                cost += 400.0 * s.Out(P) / m0;
                if (cost < best) { best = cost; take = new[] { s.Scale, s.Back, s.Down }; }
            }
            s.Scale = take[0]; s.Back = take[1]; s.Down = take[2]; s.After = s.Out(P); return s;
        }
        int Out(double[] P)
        {
            int n = 0; for (int i = 0; i < P.Length; i += 3) { double[] p = Move(new[] { P[i], P[i + 1], P[i + 2] }); if (p[1] > front || p[2] > Lid(p[0], p[1])) n++; }
            return n;
        }
        public double[] Move(double[] p) { return new[] { p[0] * Scale, pivot[1] + (p[1] - pivot[1]) * Scale - Back, pivot[2] + (p[2] - pivot[2]) * Scale - Down }; }
        /// <summary>Moves the points; what still comes through is brought to the bonnet's underside.</summary>
        public void Apply(double[] P)
        {
            for (int i = 0; i + 2 < P.Length; i += 3)
            {
                double[] p = Move(new[] { P[i], P[i + 1], P[i + 2] }); double lid;
                if (p[1] > front) { p[1] = front; Pressed++; }
                if (p[2] > (lid = Lid(p[0], p[1]))) { p[2] = lid; Pressed++; }
                P[i] = p[0]; P[i + 1] = p[1]; P[i + 2] = p[2];
            }
        }
    }
}
