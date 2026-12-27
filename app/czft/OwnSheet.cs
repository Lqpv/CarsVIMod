// OwnSheet.cs: where the liveries and the window stickers lie on a car made from its own files.
// The livery (vertex slot 30) is one square picture. The car lies on the sheet of the game car it is made from
// (GameSheet.cs), so the garage's own liveries sit on it as they do on that car, and the livery editor reads the same
// places from the car's file. Where that sheet cannot be told, the car has one of its own (cars made before 1.5.2 too): each painted triangle looks to one side of the car, and lies on
// that side's view of the car: the front and the rear in the top row, then the right, the roof and the left, all at one
// scale. The livery editor draws on the same views (CarModel.cs, CarPlan.Unfold), so what is drawn there is what the
// game shows, on every painted face, with nothing carried from the game car's body.
// The window stickers (slot 31 of the glass) are drawn by the game on one picture for all its cars, the same way on
// every one (read from eleven of them): the windscreen's middle at a quarter of the width and the rear window's at three
// quarters, both 0.016 from the top at the glass's upper edge, down to 0.25 at most, a metre 0.26 to 0.37 of the picture.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    class OwnSheet
    {
        /// <summary>the car made last: 2 = it lies on its game car's sheet, 1 = on a sheet of its own, 0 = on none (car.txt: sheet=)</summary>
        public static int Made;
        /// <summary>the game car's sheet, and the model's measures; null: the car's own six views</summary>
        public GameSheet Game; public GameSheet.Size Size;
        /// <summary>the game car's plan for the picture wraps (slot 29); null: not told</summary>
        public GameSheet Wraps; const int WrapSlot = 29, Mirror = 16;
        const int Top = 0, Bottom = 1, Left = 2, Right = 3, Front = 4, Rear = 5, None = 6;
        public const uint Blank = 13 | 8169 << 16;              // the blank corner, for what wears no livery
        const double Gap = 0.08;
        readonly double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 };
        readonly double k1, xl, xf, yFront, yRight, yTop, yLeft, W, midX, midY; readonly bool any;

        public OwnSheet(IEnumerable<Piece> painted)
        {
            foreach (Piece p in painted) for (int i = 0; i < p.P.Length; i++) { int k = i % 3; if (p.P[i] < lo[k]) lo[k] = p.P[i]; if (p.P[i] > hi[k]) hi[k] = p.P[i]; }
            double L = hi[1] - lo[1], H = hi[2] - lo[2]; W = hi[0] - lo[0];
            any = L > 0.5 && W > 0.3 && H > 0.3; if (!any) return;
            double wide = Math.Max(L, 2 * W + Gap) + 2 * Gap, tall = 3 * H + W + 5 * Gap, side = Math.Max(wide, tall); k1 = 1 / side;
            double oy = (side - tall) / 2; xl = (side - L) / 2; xf = (side - (2 * W + Gap)) / 2;
            yFront = oy + Gap; yRight = yFront + H + Gap; yTop = yRight + H + Gap; yLeft = yTop + W + Gap;
            midX = (lo[0] + hi[0]) / 2; midY = (lo[1] + hi[1]) / 2;
        }
        public bool Any { get { return any; } }

        static int Facing(double x, double y, double z)
        {
            double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
            if (az >= ax && az >= ay) return z > 0 ? Top : Bottom;
            if (ax >= ay) return x < 0 ? Left : Right;
            return y > 0 ? Front : Rear;
        }
        static double Along(int view, double[] n, int t)
        {
            switch (view) { case Top: return n[t * 3 + 2]; case Bottom: return -n[t * 3 + 2]; case Left: return -n[t * 3]; case Right: return n[t * 3]; case Front: return n[t * 3 + 1]; default: return -n[t * 3 + 1]; }
        }
        uint At(int view, double x, double y, double z)
        {
            double u, v;
            if (Game != null) { if (view == None) return Blank; Game.At(view & 15, view >= Mirror, Size, x, y, z, out u, out v); return Pack(u, v); }
            switch (view)
            {
                case Top: u = xl + hi[1] - y; v = yTop + hi[0] - x; break;
                case Left: u = xl + hi[1] - y; v = yLeft + hi[2] - z; break;
                case Right: u = xl + y - lo[1]; v = yRight + hi[2] - z; break;
                case Front: u = xf + hi[0] - x; v = yFront + hi[2] - z; break;
                case Rear: u = xf + W + Gap + x - lo[0]; v = yFront + hi[2] - z; break;
                default: return Blank;
            }
            return Pack(u * k1, v * k1);
        }
        static uint Pack(double u, double v) { return (uint)Math.Max(0, Math.Min(8192, Math.Round(u * 8192))) | (uint)Math.Max(0, Math.Min(8192, Math.Round(v * 8192))) << 16; }

        // The views meet along clean lines: each triangle looks the way the surface a hand's breadth around it does, and a
        // scrap of one view inside another goes with what is around it.
        const double Near = 0.05, Scrap = 0.03;
        void Smooth(int[] view, double[] norm, List<int>[] next, int[] T, double[] P)
        {
            int nt = view.Length; var mid = new double[nt * 3]; var size = new double[nt]; Func<int, int, int, long> key = (x, y, z) => ((long)(x + 4096) << 26) | ((long)(y + 4096) << 13) | (long)(z + 4096);
            // cells of like-facing surface: per cell and rough direction the sum of the normals by area, and its middle
            var sums = new Dictionary<long, double[]>();
            for (int t = 0; t < nt; t++)
            {
                if (view[t] == None) continue; int a = T[t * 3] * 3, b = T[t * 3 + 1] * 3, c = T[t * 3 + 2] * 3;
                double ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2], nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                size[t] = Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2; for (int k = 0; k < 3; k++) mid[t * 3 + k] = (P[a + k] + P[b + k] + P[c + k]) / 3;
                long at = key((int)Math.Floor(mid[t * 3] / Near), (int)Math.Floor(mid[t * 3 + 1] / Near), (int)Math.Floor(mid[t * 3 + 2] / Near)) * 8 + Facing(norm[t * 3], norm[t * 3 + 1], norm[t * 3 + 2]); double[] s;
                if (!sums.TryGetValue(at, out s)) sums[at] = s = new double[7]; double w = size[t] + 1e-9; for (int k = 0; k < 3; k++) { s[k] += w * norm[t * 3 + k]; s[3 + k] += w * mid[t * 3 + k]; } s[6] += w;
            }
            for (int t = 0; t < nt; t++)
            {
                if (view[t] == None) continue; double nx = norm[t * 3], ny = norm[t * 3 + 1], nz = norm[t * 3 + 2], sx = 0, sy = 0, sz = 0;
                int cx = (int)Math.Floor(mid[t * 3] / Near), cy = (int)Math.Floor(mid[t * 3 + 1] / Near), cz = (int)Math.Floor(mid[t * 3 + 2] / Near);
                for (int x = cx - 2; x <= cx + 2; x++) for (int y = cy - 2; y <= cy + 2; y++) for (int z = cz - 2; z <= cz + 2; z++) for (int f = 0; f < 6; f++)
                {
                    double[] s; if (!sums.TryGetValue(key(x, y, z) * 8 + f, out s)) continue; double l = Math.Sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]); if (l < 1e-12 || (s[0] * nx + s[1] * ny + s[2] * nz) / l < 0.5) continue;
                    double dx = s[3] / s[6] - mid[t * 3], dy = s[4] / s[6] - mid[t * 3 + 1], dz = s[5] / s[6] - mid[t * 3 + 2], w = Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * Near * Near)); sx += w * s[0]; sy += w * s[1]; sz += w * s[2];
                }
                if (sx * sx + sy * sy + sz * sz < 1e-20) continue; int v = Facing(sx, sy, sz); if (Along(v, norm, t) > 0.22) view[t] = v;
            }
            // scraps, smallest first in the order found
            for (int pass = 0; pass < 3; pass++)
            {
                var seen = new bool[nt]; bool any = false;
                for (int t = 0; t < nt; t++)
                {
                    if (seen[t] || view[t] == None || next[t] == null) continue; var patch = new List<int> { t }; seen[t] = true; double area = 0; var border = new int[7]; double[] n = new double[3];
                    for (int i = 0; i < patch.Count; i++)
                    {
                        int q = patch[i]; area += size[q]; for (int k = 0; k < 3; k++) n[k] += size[q] * norm[q * 3 + k];
                        if (next[q] != null) foreach (int o in next[q]) { if (view[o] != view[t]) border[view[o]]++; else if (!seen[o]) { seen[o] = true; patch.Add(o); } }
                    }
                    if (area > Scrap) continue; int best = -1; for (int v = 0; v < 6; v++) if (border[v] > 0 && (best < 0 || border[v] > border[best])) best = v; if (best < 0) continue;
                    double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l < 1e-12 || Along(best, new[] { n[0] / l, n[1] / l, n[2] / l }, 0) < 0.2) continue;
                    foreach (int q in patch) view[q] = best; any = true;
                }
                if (!any) break;
            }
        }

        /// <summary>Lays a painted geometry on the sheet (slot 30, four bytes). worn: the vertices that wear the livery.
        /// numbers: each vertex's paint number (its panel). normals: which way each vertex's surface looks, out of the car. A vertex where two views meet is made twice.</summary>
        public void Lay(Part q, bool[] worn, double[] normals, int[] numbers = null)
        {
            int nv = q.Count, nt = q.Tris.Length / 3; int[] T = q.Tris; double[] P = q.Points; if (!any || nt == 0) return;
            var view = new int[nt]; var norm = new double[nt * 3]; var spots = new Dictionary<Tuple<int, int, int>, int>(); var spot = new int[nv];
            for (int i = 0; i < nv; i++) { var key = Tuple.Create((int)Math.Round(P[i * 3] * 2000), (int)Math.Round(P[i * 3 + 1] * 2000), (int)Math.Round(P[i * 3 + 2] * 2000)); int s; if (!spots.TryGetValue(key, out s)) spots[key] = s = spots.Count; spot[i] = s; }
            var edges = new Dictionary<long, int>(); var next = new List<int>[nt];
            for (int t = 0; t < nt; t++)
            {
                int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2]; if (!worn[a]) { view[t] = None; continue; }
                double x = normals[a * 3] + normals[b * 3] + normals[c * 3], y = normals[a * 3 + 1] + normals[b * 3 + 1] + normals[c * 3 + 1], z = normals[a * 3 + 2] + normals[b * 3 + 2] + normals[c * 3 + 2], l = Math.Sqrt(x * x + y * y + z * z);
                if (l < 1e-9) { view[t] = None; continue; }
                norm[t * 3] = x / l; norm[t * 3 + 1] = y / l; norm[t * 3 + 2] = z / l; view[t] = Facing(x, y, z);
                for (int e = 0; e < 3; e++)
                {
                    long p0 = spot[T[t * 3 + e]], p1 = spot[T[t * 3 + (e + 1) % 3]]; if (p0 == p1) continue;
                    long key = p0 < p1 ? p0 << 28 | p1 : p1 << 28 | p0; int o;
                    if (!edges.TryGetValue(key, out o)) { edges[key] = t; continue; }
                    (next[t] ?? (next[t] = new List<int>())).Add(o); (next[o] ?? (next[o] = new List<int>())).Add(t);
                }
            }
            Smooth(view, norm, next, T, P);
            // what looks into the car, or from under it, wears nothing: on the views it would lie over the outer skin
            for (int t = 0; t < nt; t++)
            {
                int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2], v = view[t]; double cx = (P[a * 3] + P[b * 3] + P[c * 3]) / 3, cy = (P[a * 3 + 1] + P[b * 3 + 1] + P[c * 3 + 1]) / 3;
                if (v == Bottom || v == Left && cx > midX + W * 0.15 || v == Right && cx < midX - W * 0.15 || v == Front && cy < midY || v == Rear && cy > midY) view[t] = None;
                else if (Game != null) { int number = numbers == null ? 0 : numbers[a]; view[t] = Game.Of(v, number, norm[t * 3], norm[t * 3 + 2], cx - midX, W / 2); if (number >= 0x45 && number <= 0x48) view[t] |= Mirror; }
            }
            var first = new int[nv]; var twin = new Dictionary<long, int>(); var from = new List<int>(); var at = new List<uint>(); for (int i = 0; i < nv; i++) { first[i] = -1; at.Add(Blank); }
            var tris = (int[])T.Clone();
            for (int t = 0; t < nt; t++)
                for (int e = 0; e < 3; e++)
                {
                    int i = T[t * 3 + e], v = view[t], now;
                    if (first[i] == -1) { first[i] = v; at[i] = At(v, P[i * 3], P[i * 3 + 1], P[i * 3 + 2]); }
                    if (first[i] == v) continue;
                    if (!twin.TryGetValue((long)i * 32 + v, out now)) { twin[(long)i * 32 + v] = now = nv + from.Count; from.Add(i); at.Add(At(v, P[i * 3], P[i * 3 + 1], P[i * 3 + 2])); }
                    tris[t * 3 + e] = now;
                }
            if (from.Count > 0)
            {
                foreach (int slot in q.Raw.Keys.ToList())
                {
                    int size = q.Slots[slot].Size; var raw = new byte[(nv + from.Count) * size]; Buffer.BlockCopy(q.Raw[slot], 0, raw, 0, nv * size);
                    for (int i = 0; i < from.Count; i++) Buffer.BlockCopy(q.Raw[slot], from[i] * size, raw, (nv + i) * size, size);
                    q.Raw[slot] = raw;
                }
                var p = new double[(nv + from.Count) * 3]; Array.Copy(P, p, nv * 3); for (int i = 0; i < from.Count; i++) Array.Copy(P, from[i] * 3, p, (nv + i) * 3, 3);
                q.Points = p; q.Count = nv + from.Count;
            }
            q.Tris = tris; Buffer.BlockCopy(at.ToArray(), 0, q.Raw[LiverySurface.Slot], 0, at.Count * 4);
            // the picture wraps' plan, where a vertex wears one (the faces inside keep the even spread the dirt had)
            if (Game == null || Wraps == null || !q.Slots.ContainsKey(WrapSlot) || q.Slots[WrapSlot].Size != 4) return;
            for (int t = 0; t < nt; t++)
            {
                int side = view[t]; if (side == None || !Wraps.Has(side & 15)) continue;
                for (int e = 0; e < 3; e++) { int i = tris[t * 3 + e]; double u, w; Wraps.At(side & 15, side >= Mirror, Size, q.Points[i * 3], q.Points[i * 3 + 1], q.Points[i * 3 + 2], out u, out w); BitConverter.GetBytes(Pack(u, w)).CopyTo(q.Raw[WrapSlot], i * 4); }
            }
        }
    }

    /// <summary>the windscreen and the rear window of a model, and where the game's window stickers lie on them</summary>
    class WindowSheet
    {
        const double Edge = 0.016, Foot = 0.25, Most = 0.37;    // the upper edge, the lowest place, the finest scale (a metre)
        class Pane { public double X, Y, Z, Dy, Dz, Scale; public bool Rear; }
        double midY, lowZ; Pane front, rear; readonly Dictionary<Piece, bool> on = new Dictionary<Piece, bool>();

        /// <summary>bone: each piece's bone</summary>
        public WindowSheet(List<Piece> pieces, IList<string> bone, List<string> notes)
        {
            double y0 = 1e9, y1 = -1e9; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 1; i < p.P.Length; i += 3) { y0 = Math.Min(y0, p.P[i]); y1 = Math.Max(y1, p.P[i]); }
            midY = (y0 + y1) / 2; lowZ = 1e9; foreach (Piece p in pieces) if (p.Role == "glass") for (int i = 2; i < p.P.Length; i += 3) lowZ = Math.Min(lowZ, p.P[i]); if (lowZ > 1e8) lowZ = 0;
            if (y1 - y0 < 0.5) return;
            for (int end = 0; end < 2; end++)
            {
                bool back = end == 1; string name = back ? "windscreen_r" : "windscreen"; var mine = new List<Piece>();
                for (int i = 0; i < pieces.Count; i++) if (pieces[i].Role == "glass" && pieces[i].Tris > 0 && bone[i] == name) mine.Add(pieces[i]);
                // (a rear window that opens with its lid, or a windscreen by another name: glass that looks along the car, across its middle or in two leaves)
                // (and beside a pane told by its name, the other leaf of the same window: across from it, as high, and as far along)
                int named = mine.Count; double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 }; foreach (Piece p in mine) Box(p, lo, hi);
                if (named == 0 || lo[0] > -0.15 || hi[0] < 0.15)
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        Piece p = pieces[i]; if (p.Role != "glass" || p.Tris == 0 || on.ContainsKey(p)) continue;
                        double nx = 0, ny = 0, nz = 0, cy = 0, area = 0;
                        for (int t = 0; t + 2 < p.T.Length; t += 3)
                        {
                            int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                            double x = Math.Abs(uy * vz - uz * vy), y = Math.Abs(uz * vx - ux * vz), z = Math.Abs(ux * vy - uy * vx), s = Math.Sqrt(x * x + y * y + z * z); nx += x; ny += y; nz += z; area += s; cy += s * (p.P[a + 1] + p.P[b + 1] + p.P[c + 1]) / 3;
                        }
                        if (area < 0.12 || ny < 1.5 * nx || ny < 0.25 * area || mine.Contains(p)) continue;
                        if (named > 0) { double[] l = { 1e9, 1e9, 1e9 }, h = { -1e9, -1e9, -1e9 }; Box(p, l, h); if (Math.Min(h[2], hi[2]) - Math.Max(l[2], lo[2]) < 0.6 * (hi[2] - lo[2]) || Math.Min(h[1], hi[1]) - Math.Max(l[1], lo[1]) < 0.5 * (hi[1] - lo[1])) continue; }
                        double along = (cy / area - y0) / (y1 - y0); if (back ? along < 0.35 : along > 0.45) mine.Add(p);
                    }
                Pane made = Of(mine, back); if (made == null) { notes.Add(back ? "stickers: the car has no rear window of its own" : "stickers: the car has no windscreen"); continue; }
                foreach (Piece p in mine) on[p] = back; if (back) rear = made; else front = made;
                notes.Add(string.Format("stickers: the {0}, a metre is {1:0.000} of the picture", back ? "rear window" : "windscreen", made.Scale));
            }
        }

        static void Box(Piece p, double[] lo, double[] hi) { for (int i = 0; i < p.P.Length; i++) { int k = i % 3; if (p.P[i] < lo[k]) lo[k] = p.P[i]; if (p.P[i] > hi[k]) hi[k] = p.P[i]; } }

        // The pane as a leaning plane: its upper edge's middle, the way down, and the scale at which it fits its half.
        static Pane Of(List<Piece> mine, bool back)
        {
            double wide = 0, top = -1e9, foot = 1e9; foreach (Piece p in mine) for (int i = 0; i < p.P.Length; i += 3) { wide = Math.Max(wide, Math.Abs(p.P[i])); top = Math.Max(top, p.P[i + 2]); foot = Math.Min(foot, p.P[i + 2]); }
            if (wide < 0.2 || top - foot < 0.08) return null;
            // (about the car's middle: the corners of a bent screen lie further back)
            double sz = 0, sy = 0, szz = 0, szy = 0, n = 0, mt = -1e9, mf = 1e9;
            for (int pass = 0; pass < 2 && n < 6; pass++) { sz = sy = szz = szy = n = 0; double near = pass == 0 ? wide * 0.35 : 9; foreach (Piece p in mine) for (int i = 0; i < p.P.Length; i += 3) if (Math.Abs(p.P[i]) < near) { double y = p.P[i + 1], z = p.P[i + 2]; n++; sz += z; sy += y; szz += z * z; szy += z * y; mt = Math.Max(mt, z); mf = Math.Min(mf, z); } }
            double d = n * szz - sz * sz; if (n < 3 || d < 1e-9) return null; double slope = (n * szy - sz * sy) / d, at = (sy - slope * sz) / n, l = Math.Sqrt(1 + slope * slope), tall = (mt - mf) * l;
            return new Pane { Rear = back, X = 0, Y = at + slope * mt, Z = mt, Dy = -slope / l, Dz = -1 / l, Scale = Math.Min(Most, Math.Min((Foot - Edge) / wide, (Foot - Edge) / tall)) };
        }

        /// <summary>The bone whose numbers a pane takes: the game's own two windows; null = the pane's own bone.</summary>
        public string Bone(Piece p) { bool back; return on.TryGetValue(p, out back) ? back ? "windscreen_r" : "windscreen" : null; }

        /// <summary>True for the side of a pane that looks into the cabin.</summary>
        public bool Inner(double x, double y, double z, double nx, double ny, double nz)
        {
            double cy = y > midY + 0.3 ? midY + 0.3 : y < midY - 0.3 ? midY - 0.3 : y, d = nx * x + ny * (y - cy) + nz * (z - lowZ);
            return d < 0;
        }

        public Func<double, double, double, uint> For(Piece p)
        {
            bool back; if (!on.TryGetValue(p, out back)) return null; Pane w = back ? rear : front;
            return (x, y, z) =>
            {
                double s = (y - w.Y) * w.Dy + (z - w.Z) * w.Dz, u = back ? 0.75 + w.Scale * x : 0.25 - w.Scale * x, v = Edge + w.Scale * s;
                return (uint)(ushort)(short)Math.Round(Math.Max(-0.2, Math.Min(1.2, u)) * 8192) | (uint)(ushort)(short)Math.Round(Math.Max(-0.2, Math.Min(1.2, v)) * 8192) << 16;
            };
        }
    }
}
