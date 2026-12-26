// SeatFit.cs: where the driver and the passengers sit in a model, and what of the model its seats are, told by shape and
// not by names. In every car of the game the place a person sits at (the bone seat_dside_f and its like) stands a set
// way over the cushion and before the back rest, and the clips of that car are made for it. The game car's own
// distances are measured, and the place in the model is the one with the same distances to the model's own seat.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class SeatFit
    {
        static readonly double[] Across = { -0.09, 0, 0.09 }, Along = { 0, 0.08, 0.16 }, Up = { 0.15, 0.25, 0.35, 0.45 };
        static readonly Regex Belt = new Regex("belt", RegexOptions.IgnoreCase);

        // triangles, nine numbers each, sorted into squares of the floor plan so a line meets few of them
        class Shape
        {
            const double Cell = 0.1;
            readonly Dictionary<long, List<int>> flat = new Dictionary<long, List<int>>(), upright = new Dictionary<long, List<int>>();
            readonly List<double[]> tris = new List<double[]>(); public readonly List<int> Of = new List<int>();
            public int Count { get { return tris.Count; } }
            static long Key(int a, int b) { return ((long)(a + 100000) << 32) | (uint)(b + 100000); }
            static int At(double v) { return (int)Math.Floor(v / Cell); }
            static void Put(Dictionary<long, List<int>> to, double[] t, int n, int a, int b)
            {
                int a0 = At(Math.Min(t[a], Math.Min(t[3 + a], t[6 + a]))), a1 = At(Math.Max(t[a], Math.Max(t[3 + a], t[6 + a]))), b0 = At(Math.Min(t[b], Math.Min(t[3 + b], t[6 + b]))), b1 = At(Math.Max(t[b], Math.Max(t[3 + b], t[6 + b])));
                if ((long)(a1 - a0 + 1) * (b1 - b0 + 1) > 4000) return;
                for (int i = a0; i <= a1; i++) for (int j = b0; j <= b1; j++) { List<int> l; long k = Key(i, j); if (!to.TryGetValue(k, out l)) to[k] = l = new List<int>(); l.Add(n); }
            }
            public void Add(double[] P, int a, int b, int c, int of)
            {
                var t = new[] { P[a * 3], P[a * 3 + 1], P[a * 3 + 2], P[b * 3], P[b * 3 + 1], P[b * 3 + 2], P[c * 3], P[c * 3 + 1], P[c * 3 + 2] };
                Put(flat, t, tris.Count, 0, 1); Put(upright, t, tris.Count, 0, 2); tris.Add(t); Of.Add(of);
            }
            /// <summary>the nearest crossing met from `from` downwards (up: true) or backwards along the car, no further than `least`</summary>
            public double Meet(bool down, double u, double v, double from, double least, out int of)
            {
                of = -1; double best = double.NaN; List<int> l; int b = down ? 1 : 2, w = down ? 2 : 1;
                if (!(down ? flat : upright).TryGetValue(Key(At(u), At(v)), out l)) return best;
                foreach (int n in l)
                {
                    double[] t = tris[n]; double D = (t[3] - t[0]) * (t[6 + b] - t[b]) - (t[3 + b] - t[b]) * (t[6] - t[0]); if (Math.Abs(D) < 1e-12) continue;
                    double w0 = ((t[3] - u) * (t[6 + b] - v) - (t[3 + b] - v) * (t[6] - u)) / D, w1 = ((t[6] - u) * (t[b] - v) - (t[6 + b] - v) * (t[0] - u)) / D, w2 = 1 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    double at = w0 * t[w] + w1 * t[3 + w] + w2 * t[6 + w];
                    if (at > from || at < least || (!double.IsNaN(best) && at <= best)) continue;
                    best = at; of = Of[n];
                }
                return best;
            }
        }

        /// <summary>a seat of the game car: its bone, and how far under and behind it the seat's skin is</summary>
        class Profile { public string Name; public double[] At; public double[] Under = new double[Along.Length], Behind = new double[Up.Length]; public bool Whole; }

        static double Middle(List<double> v) { v.Sort(); return v.Count == 0 ? double.NaN : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2; }

        // the usual distances in the game's 129 cars, by how low the car's seats are: used where the game car's own cannot be read
        static readonly double[] UsualUnder = { 0.160, 0.142, 0.122 }, UsualBehind = { 0.190, 0.222, 0.250, 0.268 };

        static Profile Read(Shape s, Bone b)
        {
            var p = new Profile { Name = b.Name, At = b.Pos, Whole = true }; int of;
            for (int i = 0; i < Along.Length; i++)
            {
                var v = new List<double>(); foreach (double x in Across) { double z = s.Meet(true, b.Pos[0] + x, b.Pos[1] + Along[i], b.Pos[2] + 0.08, b.Pos[2] - 0.32, out of); if (!double.IsNaN(z)) v.Add(b.Pos[2] - z); }
                p.Under[i] = v.Count > 0 ? Middle(v) : UsualUnder[i]; if (v.Count == 0) p.Whole = false;
            }
            for (int i = 0; i < Up.Length; i++)
            {
                var v = new List<double>(); foreach (double x in Across) { double y = s.Meet(false, b.Pos[0] + x, b.Pos[2] + Up[i], b.Pos[1] + 0.05, b.Pos[1] - 0.5, out of); if (!double.IsNaN(y)) v.Add(b.Pos[1] - y); }
                p.Behind[i] = v.Count > 0 ? Middle(v) : UsualBehind[i]; if (v.Count == 0) p.Whole = false;
            }
            return p;
        }

        // the seat a designer's own name says: 0 the driver's, 1 the passenger's, 2 the seats behind, 3 none of them, or -1 (told by its place).
        // (By place alone the front of a second row that stands close behind went with the front seat.)
        static int Named(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.StartsWith("seat_base_lf") || n.StartsWith("seat_dside_f") ? 0 : n.StartsWith("seat_base_rf") || n.StartsWith("seat_pside_f") ? 1 : n.StartsWith("seat_rear") || n.StartsWith("seat_third") ? 2 : n.StartsWith("cabin_") ? 3 : -1;
        }

        static bool Cabin(Piece p)
        {
            string r = p.Rigid ?? "";
            return p.T != null && p.T.Length >= 3 && p.Role != "paint" && p.Role != "paintdoor" && p.Role != "glass" && p.Role != "wheel" && p.Role != "drop" && p.Role != "lens" && p.Role != "lightinner" && p.Role != "emissive"
                && !r.Contains("door") && !r.Contains("boot") && !r.Contains("bonnet") && !r.Contains("window") && !r.Contains("steeringwheel") && !r.Contains("shifter") && !Belt.IsMatch(p.Name + " " + p.Texture);
        }

        // the place in the model with the game car's distances to the seat's skin; hits: which pieces that skin is
        static double[] Find(Shape s, Profile p, double[] from, double reach, Dictionary<int, int> hits)
        {
            var at = (double[])from.Clone(); int cushion = 0, back = 0; int of;
            for (int turn = 0; turn < 16; turn++)
            {
                var z = new List<double>(); var y = new List<double>(); bool last = turn == 15;
                for (int i = 0; i < Along.Length; i++) foreach (double x in Across)
                {
                    double v = s.Meet(true, at[0] + x, at[1] + Along[i], at[2] + (turn < 4 ? 0.22 : 0.10), at[2] - (turn < 4 ? 0.65 : 0.40), out of);
                    if (double.IsNaN(v)) continue;
                    z.Add(v + p.Under[i]); if (last) { int had; hits.TryGetValue(of, out had); hits[of] = had + 1; }
                }
                cushion = z.Count; if (z.Count >= 3) at[2] += (Middle(z) - at[2]) * 0.8;
                for (int i = 0; i < Up.Length; i++) foreach (double x in Across)
                {
                    double v = s.Meet(false, at[0] + x, at[2] + Up[i], at[1] + (turn < 4 ? 0.25 : 0.12), at[1] - (turn < 4 ? 0.85 : 0.55), out of);
                    if (double.IsNaN(v)) continue;
                    y.Add(v + p.Behind[i]); if (last) { int had; hits.TryGetValue(of, out had); hits[of] = had + 1; }
                }
                back = y.Count; if (y.Count >= 4) at[1] += (Middle(y) - at[1]) * 0.8;
            }
            if (cushion < 5 || back < 5 || Math.Abs(at[1] - from[1]) > reach || Math.Abs(at[2] - from[2]) > reach) return null;
            return at;
        }

        /// <summary>The places people sit at in the model, by the bone's name. wheel: the middle of the model's steering
        /// wheel; hints: the places the model's own file gives for them (either may be missing).</summary>
        public static bool Met;            // a seat of the model was found under the driver
        public static Dictionary<string, double[]> Places(Stock car, List<Piece> pieces, double[] wheel, Dictionary<string, double[]> hints, Action<string> log, out HashSet<Piece> skin)
        {
            var res = new Dictionary<string, double[]>(); skin = new HashSet<Piece>(); Met = false;
            List<Bone> bones = Zft.Bones(car.Res, car.Drawable); var theirs = new Shape();
            foreach (var gp in car.Parts)
            {
                Part q = gp.Value; int[] bb = gp.Key.Lod == 0 && q.Tris != null ? q.BonesAny() : null; if (bb == null) continue;
                Func<int, bool> on = v => bb[v] >= 0 && bb[v] < bones.Count && bones[bb[v]].Name.StartsWith("seat_") && !Belt.IsMatch(bones[bb[v]].Name);
                for (int t = 0; t + 2 < q.Tris.Length; t += 3) if (on(q.Tris[t]) && on(q.Tris[t + 1]) && on(q.Tris[t + 2])) theirs.Add(q.Points, q.Tris[t], q.Tris[t + 1], q.Tris[t + 2], 0);
            }
            var mine = new Shape(); for (int i = 0; i < pieces.Count; i++) { Piece p = pieces[i]; if (Cabin(p)) for (int t = 0; t + 2 < p.T.Length; t += 3) mine.Add(p.P, p.T[t], p.T[t + 1], p.T[t + 2], i); }
            Bone driver = bones.FirstOrDefault(b => b.Name == "seat_dside_f"), rim = bones.FirstOrDefault(b => b.Name == "steeringwheel");
            if (driver == null || mine.Count == 0) return res;
            double[] first = null; var hits = new Dictionary<int, int>();
            var starts = new List<double[]>(); double[] h;
            if (wheel != null && rim != null) starts.Add(new[] { wheel[0], wheel[1] - (rim.Pos[1] - driver.Pos[1]), wheel[2] - (rim.Pos[2] - driver.Pos[2]) });
            if (wheel != null) starts.Add(new[] { wheel[0], wheel[1] - 0.42, wheel[2] - 0.32 });
            if (hints != null && hints.TryGetValue("seat_dside_f", out h)) starts.Add(new[] { wheel != null ? wheel[0] : h[0], h[1], h[2] });
            if (starts.Count == 0) starts.Add(driver.Pos);
            Profile pd = Read(theirs, driver);
            foreach (double[] s in starts) { hits.Clear(); first = Find(mine, pd, s, 0.45, hits); if (first != null) break; }
            if (first == null)
            {
                // (no seat was met: the wheel tells it alone, else the model's own word)
                first = starts[0];
                // no higher under this roof than the game car's driver under its own, or the head comes out of it
                double[] own = driver.Pos; double over = double.MinValue, top = double.MinValue;
                foreach (var gp in car.Parts) if (gp.Key.Lod == 0 && gp.Value.Points != null) { double[] q = gp.Value.Points; for (int i = 0; i + 2 < q.Length; i += 3) if (Math.Abs(q[i] - own[0]) < 0.2 && q[i + 1] < own[1] + 0.1 && q[i + 1] > own[1] - 0.5) over = Math.Max(over, q[i + 2]); }
                foreach (Piece p in pieces) if (p.Role == "paint") for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    double x0 = 9e9, x1 = -9e9, y0 = 9e9, y1 = -9e9, z = -9e9; for (int c = 0; c < 3; c++) { int v = p.T[t + c] * 3; x0 = Math.Min(x0, p.P[v]); x1 = Math.Max(x1, p.P[v]); y0 = Math.Min(y0, p.P[v + 1]); y1 = Math.Max(y1, p.P[v + 1]); z = Math.Max(z, p.P[v + 2]); }
                    if (x0 < first[0] + 0.2 && x1 > first[0] - 0.2 && y0 < first[1] + 0.1 && y1 > first[1] - 0.5) top = Math.Max(top, z);
                }
                if (over > own[2] + 0.5 && over < own[2] + 1.6 && top > first[2] + 0.3 && first[2] > top - (over - own[2])) first[2] = top - (over - own[2]);
                log(string.Format(CultureInfo.InvariantCulture, "seats: no seat was met near the wheel; the driver goes by the wheel to {0:0.000} {1:0.000} {2:0.000}", first[0], first[1], first[2]));
                res["seat_dside_f"] = first; res["seat_pside_f"] = new[] { -first[0], first[1], first[2] }; return res;
            }
            Met = true; res["seat_dside_f"] = first; Take(skin, pieces, hits);
            log(string.Format(CultureInfo.InvariantCulture, "seats: the driver sits at {0:0.000} {1:0.000} {2:0.000}, {3:0.000} over the cushion as in the game car{4}", first[0], first[1], first[2], pd.Under[0], pd.Whole ? "" : " (partly by the usual car's distances)"));
            foreach (Bone b in bones)
            {
                if (!Regex.IsMatch(b.Name, "^seat_[dp]side_[frm][0-9]?$") || b.Name == "seat_dside_f") continue;
                bool front = b.Name == "seat_pside_f"; hits.Clear(); double[] at = null;
                if (front) at = Find(mine, Read(theirs, b), new[] { -first[0], first[1], first[2] }, 0.2, hits) ?? new[] { -first[0], first[1], first[2] };
                else
                {
                    double[] by = { b.Pos[0], first[1] + b.Pos[1] - driver.Pos[1], first[2] + b.Pos[2] - driver.Pos[2] }; var from = new List<double[]>();
                    if (hints != null && hints.TryGetValue(b.Name, out h)) from.Add(new[] { h[0], h[1], h[2] });
                    from.Add(by); Profile pr = Read(theirs, b);
                    foreach (double[] s in from) { hits.Clear(); at = Find(mine, pr, s, 0.4, hits); if (at != null && first[1] - at[1] > 0.45) break; at = null; }
                    if (at == null) continue;
                }
                res[b.Name] = at; Take(skin, pieces, hits);
                log(string.Format(CultureInfo.InvariantCulture, "seats: {0} at {1:0.000} {2:0.000} {3:0.000}", b.Name, at[0], at[1], at[2]));
            }
            return res;
        }

        static void Take(HashSet<Piece> skin, List<Piece> pieces, Dictionary<int, int> hits)
        {
            int all = hits.Values.Sum(); foreach (var kv in hits) if (kv.Value * 8 >= all) skin.Add(pieces[kv.Key]);
        }

        // the triangles of a piece the test takes, as a piece of their own (null: none)
        public static Piece Pick(Piece p, Func<int, bool> takes)
        {
            var map = new Dictionary<int, int>(); var P = new List<double>(); var N = p.N != null ? new List<double>() : null; var UV = p.UV != null ? new List<double>() : null; var T = new List<int>();
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                if (!takes(t)) continue;
                for (int c = 0; c < 3; c++)
                {
                    int v = p.T[t + c], to;
                    if (!map.TryGetValue(v, out to))
                    {
                        map[v] = to = map.Count; for (int a = 0; a < 3; a++) { P.Add(p.P[v * 3 + a]); if (N != null) N.Add(p.N[v * 3 + a]); }
                        if (UV != null) { UV.Add(p.UV[v * 2]); UV.Add(p.UV[v * 2 + 1]); }
                    }
                    T.Add(to);
                }
            }
            if (T.Count == 0) return null;
            return new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, Role = p.Role, Rigid = p.Rigid, Part = p.Part, Image = p.Image, OnSheet = p.OnSheet, P = P.ToArray(), N = N != null ? N.ToArray() : null, UV = UV != null ? UV.ToArray() : null, T = T.ToArray() };
        }

        /// <summary>The seats' own material is what a person sits on: every piece with that picture is upholstery (it follows
        /// the garage's), and what stands in the room of a front seat goes with that seat (the garage's seats take its place).</summary>
        public static void Upholster(List<Piece> pieces, Dictionary<string, double[]> at, HashSet<Piece> skin, Action<string> log)
        {
            double[] driver; if (!at.TryGetValue("seat_dside_f", out driver) || skin.Count == 0) return;
            Func<Piece, string> look = p => (p.Material ?? "") + "|" + (p.Texture ?? ""); var soft = new HashSet<string>(skin.Select(look));
            double[] mate; if (!at.TryGetValue("seat_pside_f", out mate)) mate = new[] { -driver[0], driver[1], driver[2] };
            // the seats' top: over the driver's head rest there is a gap, then the roof's lining, often of the same look
            double top = 0.98; var rows = new bool[64];
            foreach (Piece p in pieces.Where(q => soft.Contains(look(q)))) for (int i = 0; i < p.Verts; i++)
            { double z = p.P[i * 3 + 2] - driver[2]; if (Math.Abs(p.P[i * 3] - driver[0]) < 0.25 && Math.Abs(p.P[i * 3 + 1] - driver[1] + 0.1) < 0.5 && z >= 0 && z < 1.28) rows[(int)(z / 0.02)] = true; }
            for (int i = 27, gap = 0; i < 49; i++) { gap = rows[i] ? 0 : gap + 1; if (gap == 5) { top = (i - 3) * 0.02; break; } }
            // the room of each front seat, and the room behind them for the others
            double tall = 0.98;
            Func<double, double, double, int> room = (x, y, z) =>
            {
                for (int k = 0; k < 2; k++)
                {
                    double[] s = k == 0 ? driver : mate; double half = Math.Min(0.31, Math.Abs(s[0]) - 0.09);
                    if (Math.Abs(x - s[0]) < half && y < s[1] + 0.46 && y > s[1] - 0.62 && z > s[2] - 0.42 && z < s[2] + tall) return k;
                }
                return y < driver[1] - 0.45 && z > driver[2] - 0.45 && z < driver[2] + Math.Min(0.98, top + 0.08) && Math.Abs(x) < Math.Abs(driver[0]) + 0.38 ? 2 : -1;
            };
            int made = 0, cabin = 0, hard = 0;
            foreach (Piece p in pieces.ToList())
            {
                if (!Cabin(p) || p.Role == "decal" && !soft.Contains(look(p))) { if (soft.Contains(look(p)) && (p.Rigid ?? "").Contains("door") && p.Role == "trim") { p.Role = "doorinner"; cabin += p.Tris; } continue; }
                bool leather = soft.Contains(look(p)); tall = leather ? top : 0.98; int named = Named(p.Name); int n = p.Tris; var where = new int[n]; var count = new int[4];
                for (int t = 0; t < n; t++)
                {
                    double x = 0, y = 0, z = 0; for (int c = 0; c < 3; c++) { int v = p.T[t * 3 + c] * 3; x += p.P[v] / 3; y += p.P[v + 1] / 3; z += p.P[v + 2] / 3; }
                    where[t] = named == 3 ? -1 : named >= 0 ? named : room(x, y, z); count[where[t] < 0 ? 3 : where[t]]++;
                }
                if (!leather && count[0] + count[1] == 0) continue;
                // (a plain colour the whole car shares is upholstery only where the seats are)
                bool whole = leather && count[0] + count[1] + count[2] >= 0.4 * n;
                var parts = new List<Piece>();
                for (int k = 0; k < 4; k++)
                {
                    int g = k == 3 ? -1 : k; Piece q = count[k] == 0 ? null : Pick(p, t => where[t / 3] == g); if (q == null) continue;
                    if (k < 2)
                    {
                        // (what is not leather goes with the seat only when nearly all of it, on that side, stands in the seat's room)
                        if (!leather) { int side = 0; for (int t = 0; t < n; t++) if (p.P[p.T[t * 3] * 3] < 0 == (k == 0)) side++; if (count[k] < 0.9 * side) { parts.Add(q); continue; } hard += q.Tris; }
                        else { q.Role = "seats"; made += q.Tris; }
                        q.Rigid = "bone:seat_base_" + (k == 0 ? "lf" : "rf");
                    }
                    else if (leather && k == 2) { q.Role = "seats"; made += q.Tris; }
                    else if (whole) { q.Role = "interior"; cabin += q.Tris; }
                    parts.Add(q);
                }
                pieces.Remove(p); pieces.AddRange(parts);
            }
            // the stitching and badges drawn as thin sheets on a front seat go with it (left on the body they hung in the air as it moved)
            int sewn = 0;
            foreach (string side in new[] { "lf", "rf" })
            {
                var near = new HashSet<long>(); Func<double, double, double, long> cell = (x, y, z) => ((long)Math.Floor(x / 0.05) + 4096) << 40 | ((long)Math.Floor(y / 0.05) + 4096) << 20 | ((long)Math.Floor(z / 0.05) + 4096);
                foreach (Piece p in pieces.Where(q => q.Rigid == "bone:seat_base_" + side && q.Role == "seats"))
                    for (int t = 0; t + 2 < p.T.Length; t += 3) for (int u = 0; u <= 4; u++) for (int v = 0; u + v <= 4; v++)
                    { int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double f = u / 4.0, g = v / 4.0, h = 1 - f - g; near.Add(cell(p.P[a] * h + p.P[b] * f + p.P[c] * g, p.P[a + 1] * h + p.P[b + 1] * f + p.P[c + 1] * g, p.P[a + 2] * h + p.P[b + 2] * f + p.P[c + 2] * g)); }
                if (near.Count == 0) continue;
                foreach (Piece p in pieces.Where(q => q.Role == "decal" && q.Rigid == null && q.Tris > 0).ToList())
                {
                    Func<int, bool> on = t =>
                    {
                        double x = 0, y = 0, z = 0; for (int c = 0; c < 3; c++) { int v = p.T[t + c] * 3; x += p.P[v] / 3; y += p.P[v + 1] / 3; z += p.P[v + 2] / 3; }
                        for (int i = -1; i < 2; i += 2) for (int j = -1; j < 2; j += 2) for (int k = -1; k < 2; k += 2) if (near.Contains(cell(x + i * 0.012, y + j * 0.012, z + k * 0.012))) return true;
                        return false;
                    };
                    Piece q1 = Pick(p, on); if (q1 == null) continue; Piece rest = Pick(p, t => !on(t)); q1.Rigid = "bone:seat_base_" + side; sewn += q1.Tris; pieces.Remove(p); pieces.Add(q1); if (rest != null) pieces.Add(rest);
                }
            }
            if (sewn > 0) log(string.Format("seats: {0} triangles of stitching go with the front seats", sewn));
            // what lies under the cabin's floor, or beside the body's doors, is no cabin (side steps, a frame, mud flaps)
            int under = 0;
            foreach (Piece p in pieces.Where(q => q.Role == "interior" && q.Rigid == null && q.Verts > 0))
            {
                int low = 0; for (int i = 0; i < p.Verts; i++) if (p.P[i * 3 + 2] < driver[2] - 0.45) low++;
                if (low > 0.6 * p.Verts) { p.Role = "trim"; under += p.Tris; }
            }
            if (under > 0) log(string.Format("seats: {0} triangles under the cabin's floor are no upholstery", under));
            log(string.Format("seats: upholstery is {0}: {1} triangles on the seats, {2} elsewhere in the cabin, {3} of the seats' hard parts", string.Join(", ", soft.OrderBy(x => x).ToArray()), made, cabin, hard));
        }
    }
}
