// BodyZones.cs: where each painted triangle of a car stands on the garage's wraps. Every game car carries the same plan for
// them: texture set 31 is the car unfolded into one square (the top along the middle, a side above and below it, the front at
// one end and the rear at the other), and the last byte of vertex slot 25 names the part of that plan, left and right apart.
// A vertex without a part (3f) stays plain under a wrap. Here both are told from the model's own shape, so a wrap covers the
// whole of any body, whichever game car it was made from. The roof is told here too (paint number 4).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    class BodyZones
    {
        public const uint Blank = 13 | 8169 << 16;              // the plan's blank corner
        public const int Roof = 4;
        enum Chart { Top, Left, Right, Front, Rear }

        /// <summary>a place on the plan: the paint number, the part, and how the part is unfolded</summary>
        public struct Place : IEquatable<Place>
        {
            public int Number, Zone, Unfold;
            public bool Equals(Place o) { return Number == o.Number && Zone == o.Zone && Unfold == o.Unfold; }
            public override int GetHashCode() { return Number << 16 | Zone << 8 | Unfold; }
        }

        double half = 1, front, rear, low, high, belt, roofFrom = double.MaxValue, scale, middle;
        public bool HasRoof { get { return roofFrom < double.MaxValue; } }

        static bool Skin(Piece p) { return p.Role == "paint" || p.Role == "paintdoor"; }

        public BodyZones(List<Piece> pieces)
        {
            var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>();
            foreach (Piece p in pieces) if (Skin(p)) for (int i = 0; i < p.Verts; i++) { xs.Add(Math.Abs(p.P[i * 3])); ys.Add(p.P[i * 3 + 1]); zs.Add(p.P[i * 3 + 2]); }
            if (xs.Count < 30) return;
            xs.Sort(); ys.Sort(); zs.Sort(); Func<List<double>, double, double> at = (l, f) => l[(int)((l.Count - 1) * f)];
            half = at(xs, 0.985); rear = at(ys, 0.002); front = at(ys, 0.998); low = at(zs, 0.005); high = at(zs, 0.998); middle = (front + rear) / 2;
            // 0.155 of the plan a metre, as on the game's cars; a larger car is laid smaller, so that it stays on it
            scale = Math.Min(0.155, Math.Min(0.92 / Math.Max(1, front - rear), Math.Min(0.23 / Math.Max(0.4, high - low), 0.22 / half)));
            // the windows' lower edge, and the top of the glass
            var sides = new List<double>(); double glass = double.MinValue;
            foreach (Piece p in pieces)
            {
                if (p.Role != "glass" || p.Verts == 0) continue;
                var b = new Box3(); for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]);
                if (b.Hi[2] < low + 0.45 * (high - low)) continue;           // (a lamp's)
                glass = Math.Max(glass, b.Hi[2]);
                if (Math.Max(-b.Lo[0], b.Hi[0]) > 0.55 * half && b.Hi[1] - b.Lo[1] > 0.25 && b.Hi[1] - b.Lo[1] < 1.6) sides.Add(b.Lo[2]);
            }
            sides.Sort(); belt = sides.Count > 0 ? sides[sides.Count / 2] : low + 0.6 * (high - low);
            // the roof: the highest skin that looks up, over the glass and wide enough; an open car has none
            var up = new List<double[]>();
            foreach (Piece p in pieces)
            {
                if (p.Role != "paint" || Panel(p)) continue;
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                    double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, l = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (l < 1e-12 || Math.Abs(nz) < 0.8 * l) continue;
                    up.Add(new[] { (p.P[a + 2] + p.P[b + 2] + p.P[c + 2]) / 3, l / 2 });
                }
            }
            if (up.Count == 0) return; up.Sort((a, b) => b[0].CompareTo(a[0])); double seen = 0, top = up[0][0];
            foreach (double[] u in up) { seen += u[1]; if (seen > 0.05) { top = u[0]; break; } }
            double area = up.Where(u => u[0] > top - 0.22).Sum(u => u[1]);
            if (area > 0.35 && top > (glass > double.MinValue ? glass - 0.08 : low + 0.75 * (high - low))) roofFrom = top - 0.22;
        }

        // hung on a panel of its own
        static bool Panel(Piece p) { return p.Rigid != null && !p.Rigid.EndsWith("roof") && !p.Rigid.EndsWith("bodyshell") && !p.Rigid.EndsWith("chassis"); }

        /// <summary>the place of a triangle: its middle and the way it looks (length one). free: it hangs on no panel, so it may be the roof</summary>
        public Place Of(int number, bool free, double x, double y, double z, double nx, double ny, double nz)
        {
            var r = new Place { Number = number }; bool left = x < 0; Chart side = left ? Chart.Left : Chart.Right, c;
            double end = y > middle ? front : rear; bool ahead = y > middle;
            if (number == 2 || number == 3) c = ahead ? Chart.Front : Chart.Rear;
            else if (Math.Abs(nz) > 0.72) c = Chart.Top;
            else if (Math.Abs(ny) > Math.Abs(nx) * 1.2 && Math.Abs(y - end) < 0.7) c = ahead ? Chart.Front : Chart.Rear;
            else if (Math.Abs(nx) > 0.35 || Math.Abs(x) > 0.8 * half) c = side;
            else c = Chart.Top;
            if (number == 0 && free && z > roofFrom && nz > 0.8) { r.Number = Roof; c = Chart.Top; }
            switch (r.Number)
            {
                case 1: r.Zone = left ? 0x00 : 0x01; c = Chart.Top; break;
                case 2: r.Zone = left ? 0x0c : 0x0d; break;
                case 3: r.Zone = Math.Abs(nx) > 0.75 && Math.Abs(x) > 0.6 * half ? (left ? 0x12 : 0x15) : left ? 0x13 : 0x14; break;
                case Roof: double along = (y - rear) / (front - rear); r.Zone = (along > 0.52 ? 0x33 : along > 0.34 ? 0x35 : 0x37) + (left ? 0 : 1); break;
                case 5: if (c != Chart.Rear && c != Chart.Top) c = Math.Abs(ny) > 0.5 ? Chart.Rear : Chart.Top; r.Zone = (c == Chart.Rear ? 0x08 : 0x06) + (left ? 0 : 1); break;
                case 0x3b: r.Zone = z > belt ? 0x18 : 0x19; c = Chart.Left; break;
                case 0x3c: r.Zone = z > belt ? 0x20 : 0x21; c = Chart.Right; break;
                case 0x3f: r.Zone = z > belt ? 0x1c : 0x1d; c = Chart.Left; break;
                case 0x40: r.Zone = z > belt ? 0x24 : 0x25; c = Chart.Right; break;
                case 0x3d: r.Zone = 0x53; if (c != Chart.Top) c = Chart.Left; break;
                case 0x3e: r.Zone = 0x57; if (c != Chart.Top) c = Chart.Right; break;
                case 0x45: case 0x46: r.Zone = 0x5b; c = Chart.Left; break;
                case 0x47: case 0x48: r.Zone = 0x5c; c = Chart.Right; break;
                default:
                    if (c == Chart.Front) r.Zone = left ? 0x2c : 0x2d; else if (c == Chart.Rear) r.Zone = left ? 0x08 : 0x09;
                    else if (z > belt + 0.03 && c != Chart.Top) r.Zone = left ? 0x32 : 0x39;                                  // the pillars
                    else if (y > front - 0.27 * (front - rear) && c != Chart.Top) r.Zone = left ? 0x44 : 0x46;          // wings that are one with the body
                    else if (c == Chart.Top && y > middle) r.Zone = left ? 0x43 : 0x45; else r.Zone = left ? 0x47 : 0x4d; break;
            }
            r.Unfold = (int)c; if (c == Chart.Front || c == Chart.Rear) r.Unfold |= Math.Abs(nx) > 0.75 && Math.Abs(x) > 0.6 * half ? left ? 8 : 16 : 0;       // round the corner
            return r;
        }

        /// <summary>the place of a point on the plan, as vertex slot 31 has it: two numbers, 8192 for one</summary>
        public uint At(Place p, double x, double y, double z)
        {
            double u, v; Chart c = (Chart)(p.Unfold & 7);
            if (c == Chart.Top) { u = 0.475 - scale * (y - middle); v = 0.75 - scale * x; }
            else if (c == Chart.Left || c == Chart.Right) { u = 0.475 - scale * (y - middle); double w = scale * (z - low); v = c == Chart.Left ? 0.975 - w : 0.525 + w; }
            else
            {
                double w = scale * (z - low); u = c == Chart.Front ? 0.04 + w : 0.955 - w; v = 0.75 - scale * x;
                double round = scale * Math.Max(0, c == Chart.Front ? front - y : y - rear); if ((p.Unfold & 8) != 0) v += round; else if ((p.Unfold & 16) != 0) v -= round;
            }
            u = Math.Max(0.02, Math.Min(0.98, u)); v = Math.Max(0.51, Math.Min(0.99, v));
            return (uint)Math.Round(u * 8192) | (uint)Math.Round(v * 8192) << 16;
        }
    }
}
