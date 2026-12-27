// GameSheet.cs: the sheet the garage's liveries are painted on, as the game car a new car is made from has it.
// Every game car has a livery sheet of its own (vertex slot 30), and the garage's stripes and wraps for that car are
// pictures painted for it: a stripe is in the middle of the bonnet because the sheet has the bonnet's middle there. A car
// made from other files takes the liveries of the game car it is made from, so its body has to lie on that same sheet. The
// sheet is read from the game car itself: each side of its body (the top, the two sides, the front bumper, the tail and the
// rear bumper) lies on a stretch of the sheet, told by how the places on the sheet follow the places on the car. A point of
// the new car is first brought to the game car's proportions (its length by the axles, its width, its height), and then to
// that stretch.
// The garage's picture wraps lie the same way on a plan of their own (vertex slot 29, which the dirt follows too): the car
// unfolded once more, at another place on every game car. It is read and laid just like the livery sheet.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    class GameSheet
    {
        public const int Top = 0, Left = 2, Right = 3, Front = 4, Rear = 5, None = 6, RearBumper = 7;
        const double Round = 0.7;               // a bumper goes round its corner: how much of the way back counts as width

        /// <summary>what a body is measured by: along the car (tail, rear axle, front axle, nose), its half width, its foot and its top</summary>
        public class Size
        {
            public double[] Y; public double Half, Low, High;
            public static Size Of(List<double> xs, List<double> ys, List<double> zs, double frontAxle, double rearAxle)
            {
                if (xs.Count < 30) return null; xs.Sort(); ys.Sort(); zs.Sort(); Func<List<double>, double, double> at = (l, f) => l[(int)((l.Count - 1) * f)];
                var r = new Size { Half = at(xs, 0.985), Low = at(zs, 0.005), High = at(zs, 0.998) }; double tail = at(ys, 0.002), nose = at(ys, 0.998);
                if (nose - tail < 0.5 || r.Half < 0.15 || r.High - r.Low < 0.3) return null;
                r.Y = rearAxle > tail + 0.1 && frontAxle > rearAxle + 0.5 && nose > frontAxle + 0.1 ? new[] { tail, rearAxle, frontAxle, nose } : new[] { tail, tail + (nose - tail) / 3, tail + (nose - tail) * 2 / 3, nose };
                return r;
            }
        }

        class Side { public double[] U, V; public double U0 = 9, U1 = -9, V0 = 9, V1 = -9, Share; }
        readonly Dictionary<int, Side> sides = new Dictionary<int, Side>(); readonly Size game;
        public int Found { get { return sides.Count; } }
        public string Told = "";

        class Tri { public double[] S = new double[3], T = new double[3], U = new double[3], V = new double[3]; public double Area; }

        static void Flat(int side, double nose, double tail, double x, double y, double z, out double s, out double t)
        {
            switch (side)
            {
                case Top: s = y; t = x; break;
                case Left: case Right: s = y; t = z; break;
                case Front: s = x + Math.Sign(x) * Round * Math.Max(0, nose - y); t = z; break;
                case RearBumper: s = x + Math.Sign(x) * Round * Math.Max(0, y - tail); t = z; break;
                default: s = x; t = z; break;
            }
        }

        /// <summary>null: the game car's sheet cannot be told</summary>
        public static GameSheet Of(LiverySurface car, int slot, double frontAxle, double rearAxle)
        {
            if (car == null) return null; var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>(); var p = new double[9]; var uv = new double[6]; var n = new double[3]; int number;
            for (int k = 0; k < car.Count; k++) { car.Triangle(k, slot, p, uv, n, out number); for (int c = 0; c < 3; c++) { xs.Add(Math.Abs(p[c * 3])); ys.Add(p[c * 3 + 1]); zs.Add(p[c * 3 + 2]); } }
            Size size = Size.Of(xs, ys, zs, frontAxle, rearAxle); if (size == null) return null;
            var r = new GameSheet(size); double nose = size.Y[3], tail = size.Y[0]; var all = new Dictionary<int, List<Tri>>(); var loose = new Dictionary<int, List<Tri>>();
            for (int k = 0; k < car.Count; k++)
            {
                car.Triangle(k, slot, p, uv, n, out number); if (uv.Any(a => double.IsNaN(a) || a < 0 || a > 1)) continue; double cx = (p[0] + p[3] + p[6]) / 3, cy = (p[1] + p[4] + p[7]) / 3; int side = None; bool sure = true;
                if (number == 2) side = Front; else if (number == 3) side = RearBumper;
                else if (number == 5) { if (n[1] < -0.6) side = Rear; }
                else if (n[2] > 0.75) { side = Top; sure = number == 0 || number == 1 || number == 4; if (!sure) side = None; }
                else if (Math.Abs(n[0]) > 0.6 && n[0] * cx > 0 && Math.Abs(cx) > 0.5 * size.Half && !(number >= 0x45 && number <= 0x48)) side = cx < 0 ? Left : Right;
                else if (n[1] > 0.6 && cy > nose - 0.6) { side = Front; sure = false; } else if (n[1] < -0.6 && cy < tail + 0.6) { side = Rear; sure = false; }
                if (side == None) continue;
                var t = new Tri(); for (int c = 0; c < 3; c++) { Flat(side, nose, tail, p[c * 3], p[c * 3 + 1], p[c * 3 + 2], out t.S[c], out t.T[c]); t.U[c] = uv[c * 2]; t.V[c] = uv[c * 2 + 1]; }
                t.Area = Math.Abs((t.S[1] - t.S[0]) * (t.T[2] - t.T[0]) - (t.S[2] - t.S[0]) * (t.T[1] - t.T[0])) / 2; if (t.Area < 1e-8) continue;
                var into = sure ? all : loose; List<Tri> l; if (!into.TryGetValue(side, out l)) into[side] = l = new List<Tri>(); l.Add(t);
            }
            foreach (int side in new[] { Top, Left, Right, Front, Rear, RearBumper })
            {
                List<Tri> l; Side f = null; if (all.TryGetValue(side, out l)) f = Fit(l); if (f == null && loose.TryGetValue(side, out l)) f = Fit(l);
                if (f != null) r.sides[side] = f; r.Told += (r.Told == "" ? "" : ", ") + new[] { "top", "", "left", "right", "front", "tail", "", "rear bumper" }[side] + (f == null ? " none" : string.Format(System.Globalization.CultureInfo.InvariantCulture, " {0:0}% u {1:0.00}-{2:0.00} v {3:0.00}-{4:0.00}", f.Share * 100, f.U0, f.U1, f.V0, f.V1));
            }
            return r.sides.ContainsKey(Top) && r.sides.ContainsKey(Left) && r.sides.ContainsKey(Right) ? r : null;
        }
        GameSheet(Size s) { game = s; }

        // The largest stretch of a side on which the sheet follows the car evenly.
        static Side Fit(List<Tri> l)
        {
            double total = l.Sum(t => t.Area); if (l.Count < 12 || total < 0.02) return null; const double Off = 0.03;
            var order = l.OrderByDescending(t => t.Area).ToList(); double[] bu = null, bv = null; double best = 0;
            Func<double[], double[], Tri, bool> on = (u, v, t) => { for (int c = 0; c < 3; c++) if (Math.Abs(u[0] + u[1] * t.S[c] + u[2] * t.T[c] - t.U[c]) > Off || Math.Abs(v[0] + v[1] * t.S[c] + v[2] * t.T[c] - t.V[c]) > Off) return false; return true; };
            for (int seed = 0; seed < 60; seed++)
            {
                Tri a = order[seed < 20 ? Math.Min(seed, order.Count - 1) : (int)((long)seed * 7919 % order.Count)];
                var near = l.Where(t => Math.Abs(t.S[0] - a.S[0]) < 0.4 && Math.Abs(t.T[0] - a.T[0]) < 0.4 && Math.Abs(t.U[0] - a.U[0]) < 0.12 && Math.Abs(t.V[0] - a.V[0]) < 0.12).ToList(); if (near.Count < 4) continue;
                double[] u = Plane(near, true), v = Plane(near, false); if (u == null || v == null) continue;
                List<Tri> hit = null; for (int pass = 0; pass < 4; pass++) { hit = l.Where(t => on(u, v, t)).ToList(); if (hit.Count < 4) break; double[] u2 = Plane(hit, true), v2 = Plane(hit, false); if (u2 == null || v2 == null) break; u = u2; v = v2; }
                double area = l.Where(t => on(u, v, t)).Sum(t => t.Area); if (Math.Abs(u[1] * v[2] - u[2] * v[1]) < 1e-3) continue;
                if (area > best) { best = area; bu = u; bv = v; }
            }
            if (bu == null || best < 0.35 * total) return null; var r = new Side { U = bu, V = bv, Share = best / total };
            foreach (Tri t in l) if (on(bu, bv, t)) for (int c = 0; c < 3; c++) { r.U0 = Math.Min(r.U0, t.U[c]); r.U1 = Math.Max(r.U1, t.U[c]); r.V0 = Math.Min(r.V0, t.V[c]); r.V1 = Math.Max(r.V1, t.V[c]); }
            return r;
        }

        // the even spread a + b s + c t nearest to the corners' places, by area
        static double[] Plane(List<Tri> l, bool u)
        {
            double w = 0, s = 0, t = 0, q = 0; foreach (Tri a in l) for (int c = 0; c < 3; c++) { double g = a.Area; w += g; s += g * a.S[c]; t += g * a.T[c]; q += g * (u ? a.U[c] : a.V[c]); }
            if (w <= 0) return null; s /= w; t /= w; q /= w; double ss = 0, st = 0, tt = 0, sq = 0, tq = 0;
            foreach (Tri a in l) for (int c = 0; c < 3; c++) { double g = a.Area, x = a.S[c] - s, y = a.T[c] - t, z = (u ? a.U[c] : a.V[c]) - q; ss += g * x * x; st += g * x * y; tt += g * y * y; sq += g * x * z; tq += g * y * z; }
            double d = ss * tt - st * st; if (d < 1e-9 * w * w) return null; double b = (sq * tt - tq * st) / d, e = (tq * ss - sq * st) / d; return new[] { q - b * s - e * t, b, e };
        }

        // a model's place along, across and up the car, as the game car's
        double Along(Size m, double y)
        {
            int i = y < m.Y[1] ? 0 : y < m.Y[2] ? 1 : 2; return game.Y[i] + (y - m.Y[i]) * (game.Y[i + 1] - game.Y[i]) / (m.Y[i + 1] - m.Y[i]);
        }

        public bool Has(int side) { return sides.ContainsKey(side); }

        /// <summary>the side of the sheet a triangle lies on. view: the way it looks (OwnSheet); number: its panel's paint number</summary>
        public int Of(int view, int number, double nx, double nz, double cx, double half)
        {
            if (view == None) return None; int side = cx < 0 ? Left : Right;
            if (number == 2 && sides.ContainsKey(Front)) return Front;
            if (number == 3 && sides.ContainsKey(RearBumper)) return RearBumper;
            if (number == 5) return sides.ContainsKey(Rear) ? Rear : Top;
            if (number == 1 || number == 4) return Top;
            if (number >= 0x3b && number <= 0x48 && number != 0x3d && number != 0x3e) return side;                      // doors, mirrors
            if (view == Rear && number == 0 && sides.ContainsKey(Rear)) return Rear;
            if (view == Front || view == Rear) return nz > 0.35 && Math.Abs(nx) < nz ? Top : Math.Abs(nx) > 0.2 || Math.Abs(cx) > 0.5 * half ? side : Top;
            return view;
        }

        /// <summary>the place of a point of the model on a side of the sheet</summary>
        /// <summary>(mirror: its front and back are spread along the side too)</summary>
        public void At(int side, bool mirror, Size m, double x, double y, double z, out double u, out double v)
        {
            if (mirror) y += m.Half - Math.Abs(x);
            Side f = sides[side]; double s, t; Flat(side, game.Y[3], game.Y[0], x * game.Half / m.Half, Along(m, y), game.Low + (z - m.Low) * (game.High - game.Low) / (m.High - m.Low), out s, out t);
            u = f.U[0] + f.U[1] * s + f.U[2] * t; v = f.V[0] + f.V[1] * s + f.V[2] * t; const double Over = 0.012;
            u = Math.Max(Math.Max(0, f.U0 - Over), Math.Min(Math.Min(1, f.U1 + Over), u)); v = Math.Max(Math.Max(0, f.V0 - Over), Math.Min(Math.Min(1, f.V1 + Over), v));
        }
    }
}
