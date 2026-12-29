// Rider.cs: the driver's hands on the model's steering wheel. The game does not reach for the wheel: the hands go where the
// clip of that kind of car has them, a set way before and over the place the driver sits at, and all its own cars are built
// to that (within two centimetres). A model's wheel is wherever its maker put it, and the hands held the air beside it. So
// the wheel and the driver meet here: each goes part of the way, and the wheel takes the lean and the size the hands hold.
// The feet are the clip's too: how far under the seat they stand is another in each way of sitting (the SUVs' some 15 cm
// lower than the sedans'), so the way is chosen, and the driver set, for a floor that is there: through a low car's the
// shoes came out under its sills.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Czft
{
    static class Rider
    {
        /// <summary>the way of sitting the new car takes in place of its game car's own (0: keeps it)</summary>
        public static uint Layout;
        const uint TallCar = 0x2c5c9847; const int LayoutAt = 0x100; const uint CarObject = 0xe59aa857;       // how people sit in the game's SUVs
        static readonly double[] Tall = { 0.418, 0.318, 20 };                               // their wheel: ahead of the driver, over them, its lean
        const double TallFeet = 0.46;                                                       // and their soles, under the driver
        const double WheelUp = 0.065, WheelBack = 0.05, DriverDown = 0.075, DriverAhead = 0.06, DriverBack = 0.03, Turn = 8;

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }

        // the middle, half the width and the lean (degrees) of a wheel's points; null: they are no wheel
        static double[] Look(List<double> P)
        {
            if (P.Count < 90) return null;
            var lo = new[] { 9e9, 9e9, 9e9 }; var hi = new[] { -9e9, -9e9, -9e9 };
            for (int i = 0; i < P.Count; i++) { lo[i % 3] = Math.Min(lo[i % 3], P[i]); hi[i % 3] = Math.Max(hi[i % 3], P[i]); }
            double[,] C; ScratchMath.Covariance(P.ToArray(), out C); double[] n = ScratchMath.Eigen(C)[0]; if (n[1] < 0) n = new[] { -n[0], -n[1], -n[2] };
            double half = (hi[0] - lo[0]) / 2; if (half < 0.12 || half > 0.32 || Math.Abs(n[0]) > 0.35 || n[1] < 0.3) return null;
            return new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2, half, -Math.Atan2(n[2], n[1]) * 180 / Math.PI };
        }

        // how far under the driver the car ends, where the feet are (the lowest skin there); 0: nothing was found
        static double Floor(IEnumerable<KeyValuePair<double[], int[]>> meshes, double[] seat)
        {
            var low = new double[12]; var on = new[] { -0.15, -0.05, 0.05, 0.15 };
            foreach (var m in meshes)
            {
                double[] P = m.Key; int[] T = m.Value; if (P == null || T == null) continue;
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3; double d = (P[b] - P[a]) * (P[c + 1] - P[a + 1]) - (P[b + 1] - P[a + 1]) * (P[c] - P[a]); if (Math.Abs(d) < 1e-10) continue;
                    if (Math.Min(P[a + 1], Math.Min(P[b + 1], P[c + 1])) > seat[1] + 0.8 || Math.Max(P[a + 1], Math.Max(P[b + 1], P[c + 1])) < seat[1] + 0.5) continue;
                    for (int i = 0; i < low.Length; i++)
                    {
                        double x = seat[0] + on[i % 4], y = seat[1] + 0.55 + 0.1 * (i / 4), u = ((P[b] - x) * (P[c + 1] - y) - (P[b + 1] - y) * (P[c] - x)) / d, v = ((P[c] - x) * (P[a + 1] - y) - (P[c + 1] - y) * (P[a] - x)) / d, w = 1 - u - v;
                        if (u >= 0 && v >= 0 && w >= 0) low[i] = Math.Max(low[i], seat[2] - (u * P[a + 2] + v * P[b + 2] + w * P[c + 2]));
                    }
                }
            }
            double[] met = low.Where(z => z > 0.15).OrderBy(z => z).ToArray(); return met.Length < 6 ? 0 : met[met.Length / 2];
        }

        // how the wheel and the driver meet in a way of sitting: the driver goes sy ahead and sz up, the wheel wy and wz;
        // Off: what the hands are left from the wheel, Under: how far the soles come out under the car
        struct Fit { public double Sy, Sz, Wy, Wz, Off, Under; }
        static Fit Try(double farY, double lowZ, double feet, double floor)
        {
            // the driver goes forward (the back rest is behind them, nothing before); the wheel does the rest. Up and down each takes half,
            // but the driver no lower than their feet have room for.
            var f = new Fit(); f.Sy = Clamp(farY, -DriverBack, DriverAhead); f.Wy = Clamp(f.Sy - farY, -WheelBack, WheelBack);
            f.Wz = Clamp(lowZ / 2, -WheelUp, WheelUp); f.Sz = Clamp(f.Wz - lowZ, -DriverDown, DriverDown);
            if (floor > 0 && feet > 0) f.Sz = Math.Max(f.Sz, Math.Min(0, feet - floor));
            f.Wz = Clamp(lowZ + f.Sz, -WheelUp, WheelUp);
            f.Off = Math.Sqrt(Math.Pow(farY - f.Sy + f.Wy, 2) + Math.Pow(lowZ - f.Wz + f.Sz, 2)); f.Under = floor > 0 && feet > 0 ? Math.Max(0, feet - floor - f.Sz) : 0;
            return f;
        }

        /// <summary>Moves the wheel's pieces and the driver's place (in `places`) to one another; returns the wheel's new middle.</summary>
        public static double[] Meet(Stock car, List<Piece> pieces, Dictionary<string, double[]> places, double[] wheel, Action<string> log)
        {
            Layout = 0; double[] seat; var mine = pieces.Where(p => p.Rigid == "bone:steeringwheel" && p.Verts > 0).ToList();
            if (wheel == null || mine.Count == 0 || !places.TryGetValue("seat_dside_f", out seat)) return wheel;
            List<Bone> bones = Zft.Bones(car.Res, car.Drawable); int rim = bones.FindIndex(b => b.Name == "steeringwheel"), sit = bones.FindIndex(b => b.Name == "seat_dside_f"); if (rim < 0 || sit < 0) return wheel;
            var theirs = new List<double>();
            foreach (var gp in car.Parts)
            {
                if (gp.Key.Lod != 0) continue; Part q = gp.Value; int[] bb = q.BonesAny(); if (bb == null || q.Points == null) continue;
                for (int v = 0; v < q.Count; v++) if (bb[v] == rim) for (int k = 0; k < 3; k++) theirs.Add(q.Points[v * 3 + k]);
            }
            var pts = new List<double>(); foreach (Piece p in mine) pts.AddRange(p.P);
            double[] g = Look(theirs), m = Look(pts); if (m == null) return wheel;
            double[] ds = bones[sit].Pos, dr = bones[rim].Pos;
            // where the hands of this game car are, seen from the driver
            double ahead = dr[1] - ds[1], over = dr[2] - ds[2], lean = g != null ? g[4] : 22, half = g != null ? g[3] : m[3]; if (ahead < 0.1 || ahead > 0.7 || over < 0.1 || over > 0.6) return wheel;
            double fromY = m[1] - seat[1], fromZ = m[2] - seat[2];                           // the model's wheel, seen from the driver
            double floor = Floor(pieces.Where(p => p.Role != "drop" && p.Role != "wheel").Select(p => new KeyValuePair<double[], int[]>(p.P, p.T)), seat);
            double feet = Math.Min(TallFeet, Floor(car.Parts.Where(q => q.Key.Lod == 0).Select(q => new KeyValuePair<double[], int[]>(q.Value.Points, q.Value.Tris)), ds));    // the game car is built to its own way's feet
            Fit fit = Try(fromY - ahead, over - fromZ, feet, floor), tall = Try(fromY - Tall[0], Tall[1] - fromZ, TallFeet, floor);
            if (fit.Off + fit.Under > tall.Off + tall.Under + 0.03) { Layout = TallCar; fit = tall; ahead = Tall[0]; over = Tall[1]; lean = Tall[2]; }
            double farY = fromY - ahead, lowZ = over - fromZ, sy = fit.Sy, sz = fit.Sz, wy = fit.Wy, wz = fit.Wz;    // the wheel is this much too far, and this much too low
            double turn = Clamp(lean - m[4], -Turn, Turn) * Math.PI / 180, size = Clamp(half / m[3], 0.92, 1.08), c = Math.Cos(turn), s = Math.Sin(turn), dx = seat[0] - m[0]; if (Math.Abs(dx) > 0.04) dx = 0;
            var at = new[] { m[0], m[1] + wy, m[2] + wz };
            foreach (Piece p in mine)
                for (int i = 0; i + 2 < p.P.Length; i += 3)
                {
                    double x = (p.P[i] - m[0]) * size, y = (p.P[i + 1] - m[1]) * size, z = (p.P[i + 2] - m[2]) * size;
                    p.P[i] = at[0] + x; p.P[i + 1] = at[1] + y * c + z * s; p.P[i + 2] = at[2] - y * s + z * c;
                    if (p.N != null && i + 2 < p.N.Length) { double ny = p.N[i + 1], nz = p.N[i + 2]; p.N[i + 1] = ny * c + nz * s; p.N[i + 2] = -ny * s + nz * c; }
                }
            places["seat_dside_f"] = new[] { seat[0] - dx, seat[1] + sy, seat[2] + sz };
            log(string.Format(CultureInfo.InvariantCulture, "hands: the wheel was {0:0.0} cm too far and {1:0.0} cm too low for them; the wheel goes {2:0.0} up and {3:0.0} along, the driver {4:0.0} up and {5:0.0} ahead; the wheel turned {6:0.0} degrees, size {7:0.00}{8}; left over {9:0.0} cm; the floor is {10:0} cm under the driver now, the feet need {11:0}",
                farY * 100, lowZ * 100, wz * 100, wy * 100, sz * 100, sy * 100, turn * 180 / Math.PI, size, Layout != 0 ? ", sitting as in the SUVs" : "", fit.Off * 100, (floor + sz) * 100, (Layout != 0 ? TallFeet : feet) * 100));
            return at;
        }

        /// <summary>puts the way of sitting in the car's record; only over one that is there</summary>
        public static void Sit(CarRecord r)
        {
            if (Layout == 0) return;
            foreach (int at in r.ElementsOf(CarObject)) if (BitConverter.ToUInt32(r.Image, at + LayoutAt) != 0) BitConverter.GetBytes(Layout).CopyTo(r.Image, at + LayoutAt);
        }
    }
}
