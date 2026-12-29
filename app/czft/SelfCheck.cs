// SelfCheck.cs: the program looks over its own work before anything is installed. The finished car is drawn from every
// side into plain depth pictures, and what those show is measured: is a lamp hidden behind something, does the driver
// see out, is there leather on the outside, does a piece hang in the air, are the two sides alike. What it is not sure
// of is said in plain words with the pieces it is about, and with what one press can put right.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Czft
{
    static class SelfCheck
    {
        // ---- The user's own word on a piece (names.txt of the work folder) -------------------------------------------
        // lamp: it glows; glass; out: left out; hard: neither lamp nor leather, a plain part of the car.
        public static readonly string[] Words = { "lamp", "glass", "out", "hard" };

        static string Plain(string name) { int c = (name ?? "").LastIndexOf(".@cover."); string n = c >= 0 ? name.Substring(c + 8) : name ?? ""; return n.StartsWith("brakelight_m.") ? n.Substring(13) : n; }

        public static void Said(string work, List<Piece> pieces, CarModel model, Action<string> log)
        {
            string file = Path.Combine(work, "names.txt"); if (!File.Exists(file)) return;
            var said = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(file)) { int t = line.LastIndexOf('\t'); if (t > 0 && Array.IndexOf(Words, line.Substring(t + 1).Trim()) >= 0) said[Plain(line.Substring(0, t))] = line.Substring(t + 1).Trim(); }
            if (said.Count == 0) return;
            int n = 0; double y0 = 1e9, y1 = -1e9; foreach (Piece p in pieces) for (int i = 1; i < p.P.Length; i += 3) { y0 = Math.Min(y0, p.P[i]); y1 = Math.Max(y1, p.P[i]); }
            foreach (Piece p in pieces.ToList())
            {
                string to = null, key = Plain(p.Name); for (int turn = 0; turn < 3 && said.ContainsKey(key); turn++)
                {
                    to = said[key]; if (to != "lamp") break;
                    string next = Plain(LampName(p, model, (y0 + y1) / 2) + "." + p.Name); if (!said.ContainsKey(next)) break; key = next;
                }
                if (to == null) continue; n++;
                if (to == "out") pieces.Remove(p);
                else if (to == "glass") { p.Role = "glass"; if (Lamps.Kind(LampWords.Head(p)) != null) p.Name = "glass." + p.Name; }
                else if (to == "hard") { p.Role = "trim"; if (Lamps.Kind(LampWords.Head(p)) != null) p.Name = "part." + p.Name; }
                else { p.Role = "lightinner"; if (Lamps.Kind(LampWords.Head(p)) == null) p.Name = LampName(p, model, (y0 + y1) / 2) + "." + p.Name; }
            }
            if (n > 0) log("by the user's word: " + n + " pieces");
        }

        static string LampName(Piece p, CarModel model, double mid)
        {
            Box3 b = Box(p); double x = (b.Lo[0] + b.Hi[0]) / 2; bool front = (b.Lo[1] + b.Hi[1]) / 2 > mid; double[] c;
            bool got = model.LookOf(p, out c), red = got && c[0] > 0.2 && c[0] > 2.2 * c[1], amber = got && !red && c[0] > 0.4 && c[1] > 0.25 * c[0] && c[1] < 0.8 * c[0] && c[2] < 0.5 * c[1];
            string side = x < 0 ? "l" : "r";
            if (amber) return "indicator_" + side + (front ? "f" : "r");
            if (front) return "headlight_" + side;
            return Math.Abs(x) < 0.2 ? "brakelight_m" : got && !red && c[2] > 0.5 ? "reversinglight_" + side : "taillight_" + side;
        }

        static Box3 Box(Piece p) { var b = new Box3(); for (int i = 0; i + 2 < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]); return b; }

        // ---- A depth picture of the car from one side, a centimetre a point -------------------------------------------
        class View
        {
            public string Name; public double[] To, R, U;           // towards the eye, the picture's right and up
            public int W, H; public double X0, Y0; public float[] Solid, First; public int[] SolidId, FirstId; public bool[] Away;
            public const double Cell = 0.01;

            public View(string name, double yaw, double pitch)
            {
                Name = name; double a = yaw * Math.PI / 180, e = pitch * Math.PI / 180;
                To = new[] { Math.Cos(e) * Math.Sin(a), Math.Cos(e) * Math.Cos(a), Math.Sin(e) }; R = new[] { Math.Cos(a), -Math.Sin(a), 0 };
                U = new[] { R[1] * To[2] - R[2] * To[1], R[2] * To[0] - R[0] * To[2], R[0] * To[1] - R[1] * To[0] }; if (U[2] < 0) U = U.Select(v => -v).ToArray();
            }

            public void Frame(Box3 b)
            {
                double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
                for (int c = 0; c < 8; c++)
                {
                    double x = (c & 1) == 0 ? b.Lo[0] : b.Hi[0], y = (c & 2) == 0 ? b.Lo[1] : b.Hi[1], z = (c & 4) == 0 ? b.Lo[2] : b.Hi[2], u = x * R[0] + y * R[1] + z * R[2], v = x * U[0] + y * U[1] + z * U[2];
                    x0 = Math.Min(x0, u); x1 = Math.Max(x1, u); y0 = Math.Min(y0, v); y1 = Math.Max(y1, v);
                }
                X0 = x0; Y0 = y0; W = Math.Min(1400, (int)((x1 - x0) / Cell) + 2); H = Math.Min(900, (int)((y1 - y0) / Cell) + 2);
                Solid = new float[W * H]; First = new float[W * H]; SolidId = new int[W * H]; FirstId = new int[W * H]; Away = new bool[W * H];
                for (int i = 0; i < W * H; i++) { Solid[i] = First[i] = -1e9f; SolidId[i] = FirstId[i] = -1; }
            }

            public bool At(double x, double y, double z, out int at, out double depth)
            {
                double u = (x * R[0] + y * R[1] + z * R[2] - X0) / Cell, v = (x * U[0] + y * U[1] + z * U[2] - Y0) / Cell; depth = x * To[0] + y * To[1] + z * To[2];
                int i = (int)u, j = (int)v; at = j * W + i; return u >= 0 && v >= 0 && i < W && j < H;
            }

            // Every point of the picture a triangle covers: put(point, depth, turned away from the eye).
            public void Tris(Piece p, Action<int, double, bool> put) { Tris(p, (at, d, away, t) => put(at, d, away)); }
            public void Tris(Piece p, Action<int, double, bool, int> put)
            {
                double[] P = p.P; int[] T = p.T; int n = P.Length / 3; var q = new double[P.Length];
                for (int i = 0; i < n; i++)
                {
                    double x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
                    q[i * 3] = (x * R[0] + y * R[1] + z * R[2] - X0) / Cell; q[i * 3 + 1] = (x * U[0] + y * U[1] + z * U[2] - Y0) / Cell; q[i * 3 + 2] = x * To[0] + y * To[1] + z * To[2];
                }
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
                    double ax = q[a], ay = q[a + 1], bx = q[b], by = q[b + 1], cx = q[c], cy = q[c + 1], area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                    if (Math.Abs(area) < 1e-9) continue;
                    int i0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.5)), i1 = Math.Min(W - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - 0.5));
                    int j0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)) - 0.5)), j1 = Math.Min(H - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy)) - 0.5));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            double x = i + 0.5, y = j + 0.5, wb = ((x - ax) * (cy - ay) - (y - ay) * (cx - ax)) / area, wc = ((bx - ax) * (y - ay) - (by - ay) * (x - ax)) / area, wa = 1 - wb - wc;
                            if (wa < -1e-6 || wb < -1e-6 || wc < -1e-6) continue;
                            put(j * W + i, wa * q[a + 2] + wb * q[b + 2] + wc * q[c + 2], area > 0, t / 3);
                        }
                }
            }
        }

        static bool SeeThrough(Piece p) { return p.Role == "glass" || p.Role == "lens" || p.Role == "decal"; }
        static bool Lit(Piece p) { return p.Role == "lightinner" || p.Role == "emissive"; }
        static string N(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        // ---- The check -----------------------------------------------------------------------------------------------
        public static List<Note> Run(List<Piece> pieces, CarModel model, Dictionary<string, double[]> places, double[] wheelAt, Dictionary<string, object> job, double frontY, double rearY,
            List<double[]> centres, double wheelR, bool seatMet, bool turned, bool backwards, Action<string> log)
        {
            var notes = new List<Note>(); var body = new Box3(); double half = 0;
            foreach (Piece p in pieces) for (int i = 0; i + 2 < p.P.Length; i += 3) body.Add(p.P[i], p.P[i + 1], p.P[i + 2]);
            foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i < p.P.Length; i += 3) half = Math.Max(half, Math.Abs(p.P[i]));
            Action<string, string, string, IEnumerable<int>, string[], double[]> say = (level, tag, text, of, fixes, look) =>
                notes.Add(new Note { Level = level, Tag = tag, Text = text, Cost = 1, Of = (of ?? new int[0]).Distinct().ToArray(), Fixes = fixes ?? new string[0], Look = look });
            var views = new[] { new View("front", 0, 8), new View("rear", 180, 8), new View("right", 90, 4), new View("left", -90, 4), new View("fr", 40, 12), new View("fl", -40, 12), new View("rr", 140, 12), new View("rl", -140, 12), new View("top", 0, 89) };
            Parallel.ForEach(views, v =>
            {
                v.Frame(body);
                for (int k = 0; k < pieces.Count; k++)
                {
                    Piece p = pieces[k]; if (p.Role == "decal") continue; int id = k; bool solid = !SeeThrough(p) && !Lit(p);
                    v.Tris(p, (at, d, away) => { if (d > v.First[at] + 0.002 || d > v.First[at] - 0.002 && v.Away[at] && !away) { v.First[at] = (float)d; v.FirstId[at] = id; v.Away[at] = away; } if (solid && d > v.Solid[at]) { v.Solid[at] = (float)d; v.SolidId[at] = id; } });
                }
            });
            Orders(pieces, places, wheelAt, seatMet, turned, backwards, half, say, log);
            if (backwards) return notes;
            // (many models are drawn a fifth bigger than the real car: beside the game's cars and its driver they look like giants)
            double hips = 0; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i + 1 < p.P.Length; i += 3) if (Math.Abs(p.P[i + 1] - rearY) < 0.6) hips = Math.Max(hips, Math.Abs(p.P[i]));        // (over the rear wheels: no mirrors there)
            if (log != null) log("size: " + N(2 * hips) + " wide over the rear wheels");
            if (2 * hips > 2.2) say(Check.Warn, "size", string.Format(CultureInfo.InvariantCulture, Two.T("الموديل مرسوم أكبر من الحقيقي: عرضه {0:0.00} متر، يناسبه حجم {1}%", "The model is drawn bigger than real: {0:0.00} m wide, a size of {1}% suits it"), 2 * hips, (int)Math.Round(Engine.Size * 100 * 2.12 / (2 * hips))), null, new[] { "size" }, null);
            Lights(pieces, views, body, say, log);
            Sight(pieces, places, say, log);
            { double[] seat; places.TryGetValue("seat_dside_f", out seat); Leather(pieces, views, seat, half, say, log); }
            Loose(pieces, views, centres, wheelR, say, log);
            Panels(pieces, half, say, log);
            Sides(pieces, views, half, say, log);
            Plate(views, pieces, job, say, log);
            return notes;
        }

        // The driver, the wheel, and which way the car faces.
        static void Orders(List<Piece> pieces, Dictionary<string, double[]> places, double[] wheelAt, bool seatMet, bool turned, bool backwards, double half, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            double[] look = { 200, 25 }, seat; places.TryGetValue("seat_dside_f", out seat);
            if (backwards) { say(Check.Bad, "front", Two.T("الموتر معكوس: قدامه صاير ورا", "The model is backwards: its front is at the rear"), null, new[] { "flip" }, null); return; }
            if (wheelAt == null) say(Check.Warn, "driver", Two.T("ما لقيت دركسون في الموتر: السواق ينحط بالتقدير، والدركسون ما يلف", "No steering wheel found in the model: the driver is placed by estimate and the wheel does not turn"), null, new[] { "tags" }, look);
            else if (seat != null)
            {
                double dx = Math.Abs(wheelAt[0] - seat[0]), dy = wheelAt[1] - seat[1], dz = wheelAt[2] - seat[2];
                log("check wheel: " + N(dx) + " across, " + N(dy) + " ahead, " + N(dz) + " over the seat");
                if (dx > 0.12 || dy < 0.22 || dy > 0.75 || dz < 0 || dz > 0.6) say(Check.Warn, "driver", Two.T("الدركسون مو قدام السواق بالضبط: شيّك على مكانه في الصورة", "The steering wheel is not straight before the driver: check its place in the picture"), Enumerable.Range(0, pieces.Count).Where(k => pieces[k].Rigid == "bone:steeringwheel"), new[] { "tags" }, look);
            }
            if (!seatMet) say(wheelAt == null ? Check.Warn : Check.Info, "driver", Two.T("ما لقيت كرسي تحت السواق: مكانه محسوب من الدركسون بس", "No seat found under the driver: the place is worked out from the steering wheel only"), null, null, look);
            if (seat != null)
            {
                // the roof over the driver's head, and the floor under
                double roof = 1e9, side = 0;
                foreach (Piece p in pieces.Where(q => q.Role != "glass" && q.Role != "decal"))
                    for (int t = 0; t + 2 < p.T.Length; t += 3) { double z = Over(p, t, seat[0], seat[1] - 0.02); if (!double.IsNaN(z) && z > seat[2] + 0.45) roof = Math.Min(roof, z); }
                foreach (Piece p in pieces.Where(q => q.Role == "paint" || q.Role == "paintdoor")) for (int i = 0; i + 2 < p.P.Length; i += 3) if (p.P[i] < 0 && Math.Abs(p.P[i + 1] - seat[1]) < 0.3 && p.P[i + 2] > seat[2] && p.P[i + 2] < seat[2] + 0.4) side = Math.Max(side, -p.P[i]);
                log("check driver: roof " + (roof > 1e8 ? "none" : N(roof - seat[2])) + " over the seat, body side " + N(side + seat[0]) + " beside");
                if (roof < seat[2] + 0.72) say(Check.Warn, "driver", Two.T("راس السواق قريب من السقف أو طالع منه: كبّر الموتر شوي أو شيّك على كرسيه", "The driver's head is near the roof or through it: make the model a little bigger or check the seat"), null, null, look);
                if (side > 0 && side + seat[0] < 0.2) say(Check.Warn, "driver", Two.T("السواق لاصق في الباب أو طالع منه", "The driver touches the door or sticks out of it"), null, null, look);
            }
            if (turned) log("check: cabin turned over to the left");
        }

        // The height at which a triangle stands over a point, or NaN.
        static double Over(Piece p, int t, double x, double y)
        {
            int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double[] P = p.P;
            double area = (P[b] - P[a]) * (P[c + 1] - P[a + 1]) - (P[b + 1] - P[a + 1]) * (P[c] - P[a]); if (Math.Abs(area) < 1e-10) return double.NaN;
            double wb = ((x - P[a]) * (P[c + 1] - P[a + 1]) - (y - P[a + 1]) * (P[c] - P[a])) / area, wc = ((P[b] - P[a]) * (y - P[a + 1]) - (P[b + 1] - P[a + 1]) * (x - P[a])) / area;
            return wb < 0 || wc < 0 || wb + wc > 1 ? double.NaN : P[a + 2] + wb * (P[b + 2] - P[a + 2]) + wc * (P[c + 2] - P[a + 2]);
        }

        static readonly string[][] Need = {
            new[] { "head", "f", Two.T("اللمبات الأمامية", "the headlights") }, new[] { "ind", "f", Two.T("الإشارات الأمامية", "the front indicators") }, new[] { "stop", "r", Two.T("لمبات البريك", "the brake lights") }, new[] { "ind", "r", Two.T("الإشارات الخلفية", "the rear indicators") }, new[] { "rev", "r", Two.T("لمبات الريوس", "the reversing lights") } };

        // Every lamp a car has, on both sides, each where it belongs and seen from outside.
        static void Lights(List<Piece> pieces, View[] views, Box3 body, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            double mid = (body.Lo[1] + body.Hi[1]) / 2, len = body.Hi[1] - body.Lo[1]; var line = new List<string>();
            var faces = Enumerable.Range(0, pieces.Count).Where(k => pieces[k].Role != "lens" && pieces[k].Verts > 0 && Lamps.BoneOf(pieces[k]) != null).ToList();
            var box = faces.ToDictionary(k => k, k => Box(pieces[k]));
            Func<int, double> cy = k => (box[k].Lo[1] + box[k].Hi[1]) / 2, cx = k => (box[k].Lo[0] + box[k].Hi[0]) / 2;
            foreach (string[] need in Need)
            {
                bool front = need[1] == "f"; double[] look = front ? new[] { 65.0, 10 } : new[] { -65.0, 10 };
                var here = faces.Where(k => Lamps.Kind(LampWords.Head(pieces[k])) == need[0] && !LampWords.Head(pieces[k]).StartsWith("brakelight_m") && (cy(k) > mid) == front && Math.Abs(cy(k) - mid) > 0.2 * len).ToList();
                // (the repeaters on the sides do not stand for the lamps at the ends)
                var ends = here.Where(k => !(pieces[k].Name ?? "").Contains("@side")).ToList(); if (ends.Count > 0) here = ends;
                var side = new[] { here.Where(k => box[k].Lo[0] < -0.12).ToList(), here.Where(k => box[k].Hi[0] > 0.12).ToList() };
                if (side[0].Count + side[1].Count == 0)
                {
                    line.Add(need[0] + need[1] + " none");
                    bool rev = need[0] == "rev"; say(rev ? Check.Info : Check.Warn, "lamps", Two.T("ما لقيت ", "Could not find ") + need[2] + Two.T(" في الموتر", " in the model") + (rev ? "" : Two.T(": ما بتنور", ": they will not light")), null, new[] { "lamps" }, look); continue;
                }
                if ((side[0].Count == 0 || side[1].Count == 0) && need[0] != "rev")
                {
                    line.Add(need[0] + need[1] + " one side");
                    say(Check.Warn, "lamps", need[2] + Two.T(": لقيتها جهة ", ": found only on the ") + (side[0].Count == 0 ? Two.T("الراكب", "passenger") : Two.T("السواق", "driver")) + Two.T(" بس، والجهة الثانية ما بتنور", " side; the other side will not light"), side[0].Concat(side[1]), new[] { "lamps" }, look); continue;
                }
                // what of it is seen, and what hides it
                var seen = new double[2]; var worst = new int[] { -1, -1 }; var tall = new double[2]; var wide = new double[2]; var turned = new double[2];
                for (int s = 0; s < 2; s++)
                {
                    if (side[s].Count == 0) { seen[s] = 1; continue; }
                    double z0 = side[s].Min(k => box[k].Lo[2]), z1 = side[s].Max(k => box[k].Hi[2]); tall[s] = (z0 + z1) / 2; wide[s] = side[s].Max(k => Math.Max(-box[k].Lo[0], box[k].Hi[0]));
                    foreach (View v in views.Where(w => front ? w.Name == "front" || w.Name == (s == 0 ? "fl" : "fr") || w.Name == (s == 0 ? "left" : "right") : w.Name == "rear" || w.Name == (s == 0 ? "rl" : "rr") || w.Name == (s == 0 ? "left" : "right")))
                    {
                        var at = new Dictionary<int, double>(); var backs = new HashSet<int>();
                        foreach (int k in side[s]) v.Tris(pieces[k], (i, d, away) => { double had; if (!at.TryGetValue(i, out had) || d > had) { at[i] = d; if (away) backs.Add(i); else backs.Remove(i); } });
                        if (at.Count < 6) continue; int open = 0; var over = new Dictionary<int, int>();
                        foreach (var kv in at) { int id = v.SolidId[kv.Key]; if (id < 0 || side[s].Contains(id) || v.Solid[kv.Key] <= kv.Value + 0.004) open++; else over[id] = (over.ContainsKey(id) ? over[id] : 0) + 1; }
                        double share = open / (double)at.Count; if (share <= seen[s]) continue; seen[s] = share; turned[s] = backs.Count / (double)at.Count;
                        worst[s] = over.Count == 0 ? -1 : over.OrderByDescending(kv => kv.Value).First().Key;
                    }
                }
                line.Add(need[0] + need[1] + " " + N(seen[0]) + "/" + N(seen[1]) + (turned[0] + turned[1] > 0.02 ? " (turned " + N(turned[0]) + "/" + N(turned[1]) + ")" : ""));
                for (int s = 0; s < 2; s++)
                    if (seen[s] < 0.28)
                    {
                        var of = new List<int>(); if (worst[s] >= 0) of.Add(worst[s]);
                        if (s == 0 && seen[1] < 0.28) { if (worst[1] >= 0) of.Add(worst[1]); s = 1; }
                        say(Check.Warn, "lamps", need[2] + Two.T(": قدامها قطعة تغطيها", ": a piece in front covers them") + (of.Count > 0 ? Two.T(" (الأحمر في الصورة)", " (red in the picture)") : ""), of, of.Count > 0 ? new[] { "glass", "out" } : new[] { "lamps" }, look);
                    }
                if (side[0].Count > 0 && side[1].Count > 0 && (Math.Abs(tall[0] - tall[1]) > 0.1 || Math.Abs(wide[0] - wide[1]) > 0.12))
                    say(Check.Warn, "lamps", need[2] + Two.T(": اليمين مو مثل اليسار", ": right is not like left"), side[0].Concat(side[1]), new[] { "lamps" }, look);
            }
            // a lamp of the road named, but standing at the wrong end
            var wrong = faces.Where(k => { string w = LampWords.Head(pieces[k]), kind = Lamps.Kind(w); double off = (cy(k) - mid) / len; return kind == "head" && off < -0.2 || (kind == "stop" || kind == "rev") && off > 0.2; }).ToList();
            if (wrong.Count > 0) say(Check.Warn, "lamps", Two.T("لمبات مسمّاة أمامية وهي ورا، أو العكس", "Lamps named front are at the rear, or the other way round"), wrong, new[] { "hard", "lamps" }, null);
            // what glows and is no lamp of the road, outside the cabin
            var unknown = new List<int>(); int[] shown = Shown(views, pieces.Count);
            for (int k = 0; k < pieces.Count; k++) if (Lit(pieces[k]) && Lamps.BoneOf(pieces[k]) == null && shown[k] > 25) unknown.Add(k);
            line.Add("unnamed " + unknown.Count);
            if (unknown.Count > 0) say(Check.Info, "lamps", Two.T("لمبات إضافية ما لها وظيفة في اللعبة (كشافات أو ليد): تبان وما تنور مع أنوار السيارة", "Extra lamps the game has no job for (spotlights or LED bars): they show but do not light with the car's lamps"), unknown, new[] { "lamp", "hard" }, null);
            log("check lamps: " + string.Join(", ", line.ToArray()));
        }

        // How many points of the pictures each piece is the first thing in, at its most.
        static int[] Shown(View[] views, int count)
        {
            var most = new int[count];
            foreach (View v in views) { var n = new int[count]; foreach (int id in v.FirstId) if (id >= 0) n[id]++; for (int k = 0; k < count; k++) most[k] = Math.Max(most[k], n[k]); }
            return most;
        }

        // What the driver sees: through the windscreen ahead and the window beside.
        static void Sight(List<Piece> pieces, Dictionary<string, double[]> places, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            double[] seat; if (!places.TryGetValue("seat_dside_f", out seat)) return;
            double[] eye = { seat[0], seat[1] + 0.08, seat[2] + 0.62 }; var line = new List<string>();
            var ways = new[] { new { Name = Two.T("الزجاج الأمامي", "the windscreen"), Azimuth = 0.0, Look = new[] { 65.0, 15 } }, new { Name = Two.T("قزاز باب السواق", "the driver's window"), Azimuth = -75.0, Look = new[] { 180.0, 10 } }, new { Name = Two.T("قزاز باب الراكب", "the passenger's window"), Azimuth = 68.0, Look = new[] { 0.0, 10 } } };
            foreach (var way in ways)
            {
                int clear = 0, open = 0, all = 0; var over = new Dictionary<int, int>();
                foreach (double az in new[] { -16.0, -8, 0, 8, 16 }) foreach (double el in new[] { 1.0, 5, 10 })
                {
                    double a = (way.Azimuth + az) * Math.PI / 180, e = el * Math.PI / 180; double[] d = { Math.Cos(e) * Math.Sin(a), Math.Cos(e) * Math.Cos(a), Math.Sin(e) }; all++;
                    double glass = 1e9, solid = 1e9; int by = -1;
                    for (int k = 0; k < pieces.Count; k++)
                    {
                        Piece p = pieces[k]; if (p.Role == "decal" || p.Role == "lens" || p.Rigid == "bone:steeringwheel") continue;
                        for (int t = 0; t + 2 < p.T.Length; t += 3)
                        {
                            double hit = Ray(p, t, eye, d); if (hit < 0.12) continue;
                            if (p.Role == "glass") glass = Math.Min(glass, hit); else if (hit < solid) { solid = hit; by = k; }
                        }
                    }
                    if (glass < 1e8) { if (solid > glass + 0.12) clear++; else over[by] = (over.ContainsKey(by) ? over[by] : 0) + 1; }
                    else if (solid > 2.5) open++; else over[by] = (over.ContainsKey(by) ? over[by] : 0) + 1;
                }
                line.Add(N(clear / (double)all) + " clear " + N(open / (double)all) + " open");
                if (clear + open < 0.2 * all && over.Count > 0) say(Check.Warn, "glass", way.Name + Two.T(" مسدود: السواق ما يشوف منه", " is blocked: the driver cannot see through it"), over.OrderByDescending(kv => kv.Value).Take(1).Select(kv => kv.Key), new[] { "glass", "out" }, way.Look);
                else if (open > 0.6 * all) say(way.Azimuth == 0 ? Check.Warn : Check.Info, "glass", way.Name + Two.T(" ما لقيته في الموتر", " was not found in the model"), null, null, way.Look);
            }
            log("check sight (ahead, left, right): " + string.Join("; ", line.ToArray()));
        }

        static double Ray(Piece p, int t, double[] o, double[] d)
        {
            int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double[] P = p.P;
            double e1x = P[b] - P[a], e1y = P[b + 1] - P[a + 1], e1z = P[b + 2] - P[a + 2], e2x = P[c] - P[a], e2y = P[c + 1] - P[a + 1], e2z = P[c + 2] - P[a + 2];
            double hx = d[1] * e2z - d[2] * e2y, hy = d[2] * e2x - d[0] * e2z, hz = d[0] * e2y - d[1] * e2x, det = e1x * hx + e1y * hy + e1z * hz; if (det > -1e-12 && det < 1e-12) return -1;
            double f = 1 / det, sx = o[0] - P[a], sy = o[1] - P[a + 1], sz = o[2] - P[a + 2], u = f * (sx * hx + sy * hy + sz * hz); if (u < 0 || u > 1) return -1;
            double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x, v = f * (d[0] * qx + d[1] * qy + d[2] * qz); if (v < 0 || u + v > 1) return -1;
            return f * (e2x * qx + e2y * qy + e2z * qz);
        }

        // The garage's upholstery belongs inside: leather that is the first thing seen from outside would take its colour.
        static void Leather(List<Piece> pieces, View[] views, double[] seat, double half, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            Func<Piece, bool> soft = p => p.Role == "seats" || p.Role == "interior" || p.Role == "doorinner"; var shown = new int[pieces.Count];
            foreach (View v in views.Where(w => w.Name != "top"))
            {
                var n = new int[pieces.Count];
                for (int j = 0; j < v.H; j++) for (int i = 0; i < v.W; i++)
                {
                    int id = v.FirstId[j * v.W + i]; if (id < 0 || !soft(pieces[id])) continue; double a = v.X0 + (i + 0.5) * View.Cell, b = v.Y0 + (j + 0.5) * View.Cell, d = v.First[j * v.W + i];
                    if (!Within(seat, half, a * v.R[0] + b * v.U[0] + d * v.To[0], a * v.R[1] + b * v.U[1] + d * v.To[1], a * v.R[2] + b * v.U[2] + d * v.To[2])) n[id]++;
                }
                for (int k = 0; k < n.Length; k++) shown[k] = Math.Max(shown[k], n[k]);
            }
            var bare = Enumerable.Range(0, pieces.Count).Where(k => soft(pieces[k]) && shown[k] > 400 && pieces[k].Rigid != "bone:steeringwheel").ToList();
            int leather = pieces.Where(soft).Sum(p => p.Tris);
            log("check leather: " + leather + " triangles, seen bare from outside " + bare.Sum(k => shown[k]) + " cm2: " + string.Join(", ", bare.Select(k => pieces[k].Name + " " + shown[k]).ToArray()));
            if (leather == 0) say(Check.Info, "leather", Two.T("ما عرفت جلد الكراسي: تغيير التنجيد من القراج ما بيبان", "The seat leather was not told: changing the upholstery in the garage will not show"), null, null, new[] { 200.0, 25 });
            if (bare.Count > 0) say(Check.Warn, "leather", Two.T("جلد الداخلية طالع برا السيارة: بيتلون مع التنجيد من القراج", "Cabin leather shows outside the car: it will change colour with the garage's upholstery"), bare, new[] { "hard", "out" }, null);
        }

        // Where people sit: what is seen there from outside is seen through an open window.
        static bool Within(double[] seat, double half, double x, double y, double z) { return seat != null && Math.Abs(x) < half - 0.14 && y < seat[1] + 1.0 && y > seat[1] - 1.6 && z > seat[2] - 0.35 && z < seat[2] + 0.75; }

        /// <summary>Leather is the cabin's: a shell drawn with it that is seen from outside with no glass before it (a side step, a rack, a
        /// bed's lining, a bumper) is a plain part of the car. Without this it took the colour of the garage's upholstery.</summary>
        public static void Bare(List<Piece> pieces, Dictionary<string, double[]> places, double half, Action<string> log)
        {
            Func<Piece, bool> soft = p => (p.Role == "seats" || p.Role == "interior" || p.Role == "doorinner") && p.Rigid != "bone:steeringwheel" && p.Tris > 0;
            if (!pieces.Any(soft)) return;
            var body = new Box3(); foreach (Piece p in pieces) for (int i = 0; i + 2 < p.P.Length; i += 3) body.Add(p.P[i], p.P[i + 1], p.P[i + 2]);
            var ids = new List<Piece>(pieces); var shells = new int[ids.Count][]; var boxes = new List<Box3>[ids.Count]; var best = new double[ids.Count][]; var points = new int[ids.Count][]; var tris = new float[ids.Count][];
            for (int k = 0; k < ids.Count; k++) if (soft(ids[k])) { shells[k] = PanelCut.Shells(ids[k], out boxes[k]); best[k] = new double[boxes[k].Count]; points[k] = new int[boxes[k].Count]; tris[k] = new float[shells[k].Length]; }
            var views = new[] { new View("front", 0, 8), new View("rear", 180, 8), new View("right", 90, 4), new View("left", -90, 4), new View("fr", 40, 12), new View("fl", -40, 12), new View("rr", 140, 12), new View("rl", -140, 12), new View("top", 0, 89) };
            Parallel.ForEach(views, v =>
            {
                v.Frame(body); foreach (Piece p in ids) if (p.Role != "decal") v.Tris(p, (at, d, away) => { if (d > v.First[at]) v.First[at] = (float)d; });
                for (int k = 0; k < ids.Count; k++)
                {
                    if (shells[k] == null) continue; int n = boxes[k].Count; var all = new Dictionary<int, double>[n]; int[] sh = shells[k]; var one = new int[sh.Length]; var bareOne = new int[sh.Length];
                    v.Tris(ids[k], (at, d, away, t) => { var m = all[sh[t]] ?? (all[sh[t]] = new Dictionary<int, double>()); double had; if (!m.TryGetValue(at, out had) || d > had) m[at] = d; one[t]++; if (d > v.First[at] - 0.004) bareOne[t]++; });
                    lock (tris[k]) for (int t = 0; t < one.Length; t++) if (one[t] > 0) tris[k][t] = Math.Max(tris[k][t], bareOne[t] / (float)one[t]);
                    for (int s = 0; s < n; s++) if (all[s] != null && all[s].Count >= 12) { int seen = all[s].Count(kv => kv.Value > v.First[kv.Key] - 0.004); double share = seen / (double)all[s].Count; lock (best) { best[k][s] = Math.Max(best[k][s], share); points[k][s] = Math.Max(points[k][s], seen); } }
                }
            });
            var panes = new List<Box3>(); foreach (Piece g in pieces) if (g.Role == "glass" && g.Tris > 0 && ((g.Rigid ?? "").StartsWith("bone:window_") || g.Rigid == "bone:boot")) { var b = new Box3(); for (int i = 0; i + 2 < g.P.Length; i += 3) b.Add(g.P[i], g.P[i + 1], g.P[i + 2]); panes.Add(b); }
            double[] seat; places.TryGetValue("seat_dside_f", out seat); int moved = 0; var said = new List<string>();
            for (int k = 0; k < ids.Count; k++)
            {
                if (shells[k] == null) continue; Piece p = ids[k];
                // (what stands in the cabin itself stays: an open car shows its seats)
                Func<double, double, double, bool> within = (x, y, z) => Within(seat, half, x, y, z);
                // (a pane goes some way down into its door: what is called leather or a door card is that up to well over the pane's foot)
                double sill = System.Text.RegularExpressions.Regex.IsMatch((p.Name ?? "") + " " + (p.Material ?? "") + " " + (p.Texture ?? ""), "leather|card|cloth|fabric|suede|alcantara", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? 0.15 : 0.01;
                bool panel = (p.Rigid ?? "").Contains("door_") || (p.Rigid ?? "").Contains("boot");
                var bare = Enumerable.Range(0, boxes[k].Count).Select(s =>
                {
                    if (best[k][s] < 0.35 || points[k][s] < 30) return false; Box3 b = boxes[k][s];
                    return !within((b.Lo[0] + b.Hi[0]) / 2, (b.Lo[1] + b.Hi[1]) / 2, (b.Lo[2] + b.Hi[2]) / 2);
                }).ToArray();
                // (one shell that is lining and outside at once: the triangles seen from outside go)
                int[] of = shells[k]; var takes = new bool[of.Length];
                for (int t = 0; t < of.Length; t++)
                {
                    double x = 0, y = 0, z = 0; for (int c = 0; c < 3; c++) { int i = p.T[t * 3 + c] * 3; x += p.P[i] / 3; y += p.P[i + 1] / 3; z += p.P[i + 2] / 3; }
                    // (what frames a door's or a tailgate's glass is no leather on any car: seen through the glass it took the seats' colour)
                    takes[t] = bare[of[t]] || panel && panes.Any(g => y > g.Lo[1] - 0.12 && y < g.Hi[1] + 0.12 && x > g.Lo[0] - 0.15 && x < g.Hi[0] + 0.15 && z > g.Lo[2] + sill); if (takes[t] || tris[k][t] < 0.4) continue; takes[t] = !within(x, y, z);
                }
                if (!takes.Any(x => x)) continue; Piece outer = takes.All(x => x) ? p : SeatFit.Pick(p, t => takes[t / 3]); if (outer == null) continue;
                if (outer != p) { Piece rest = SeatFit.Pick(p, t => !takes[t / 3]); int at = pieces.IndexOf(p); if (rest != null) pieces[at] = rest; else pieces.RemoveAt(at); pieces.Add(outer); }
                outer.Role = "trim"; if (!outer.Name.EndsWith(".out", StringComparison.Ordinal)) outer.Name += ".out"; moved += outer.Tris; said.Add(outer.Name);
            }
            if (moved > 0) log("leather that is seen bare from outside is a plain part: " + moved + " triangles of " + string.Join(", ", said.Take(6).ToArray()));
        }

        // (over it by its middle; behind it by the few places it rests on: a grille is mostly holes)
        static double Gap(List<double> gap) { if (gap.Count == 0) return -1; gap.Sort(); double mid = gap[gap.Count / 2]; return mid > 0 ? mid : Math.Min(0, gap[Math.Min(gap.Count - 1, gap.Count * 4 / 5)]); }

        /// <summary>Does a number plate at this place lie on the body? How far the body stands out over it (under nought: behind it).</summary>
        public static double PlateGap(List<Piece> pieces, double[] at, bool front)
        {
            var b = new Box3(); b.Add(at[0] - 0.2, at[1] - 0.1, at[2] - 0.12); b.Add(at[0] + 0.2, at[1] + 0.1, at[2] + 0.12); var v = new View("", front ? 0 : 180, 0); v.Frame(b);
            foreach (Piece p in pieces) if (!SeeThrough(p) && !Lit(p)) v.Tris(p, (i, d, away) => { if (d > v.Solid[i]) v.Solid[i] = (float)d; });
            var gap = new List<double>(); foreach (double dx in new[] { -0.1, -0.05, 0, 0.05, 0.1 }) foreach (double dz in new[] { -0.04, 0, 0.04 }) { int px; double d; if (v.At(at[0] + dx, at[1], at[2] + dz, out px, out d)) gap.Add(Math.Max(-1, v.Solid[px] - d)); }
            return Gap(gap);
        }

        // What touches nothing: the car is laid out in cells of four centimetres, and what no chain of cells joins to it hangs in the air.
        static void Loose(List<Piece> pieces, View[] views, List<double[]> centres, double wheelR, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            const double cell = 0.04; var of = new Dictionary<long, int>(); var up = new List<int>(); var at = new List<double[]>(); var mine = new List<HashSet<int>>();
            Func<int, int, int, long> key = (x, y, z) => ((long)(x + 4096) << 40) | ((long)(y + 4096) << 20) | (long)(z + 4096);
            foreach (Piece p in pieces)
            {
                var set = new HashSet<int>(); mine.Add(set);
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double far = 0;
                    for (int i = 0; i < 3; i++) far = Math.Max(far, Math.Max(Math.Abs(p.P[a + i] - p.P[b + i]), Math.Max(Math.Abs(p.P[a + i] - p.P[c + i]), Math.Abs(p.P[b + i] - p.P[c + i]))));
                    int n = Math.Min(120, 1 + (int)(far / (cell * 0.7)));
                    for (int i = 0; i <= n; i++) for (int j = 0; j <= n - i; j++)
                    {
                        double u = i / (double)n, v = j / (double)n, w = 1 - u - v, x = w * p.P[a] + u * p.P[b] + v * p.P[c], y = w * p.P[a + 1] + u * p.P[b + 1] + v * p.P[c + 1], z = w * p.P[a + 2] + u * p.P[b + 2] + v * p.P[c + 2];
                        long k = key((int)Math.Floor(x / cell), (int)Math.Floor(y / cell), (int)Math.Floor(z / cell)); int id;
                        if (!of.TryGetValue(k, out id)) { of[k] = id = up.Count; up.Add(id); at.Add(new[] { x, y, z }); }
                        set.Add(id);
                    }
                }
            }
            Func<int, int> root = i => { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; };
            foreach (var kv in of)
            {
                int x = (int)(kv.Key >> 40) - 4096, y = (int)((kv.Key >> 20) & 0xFFFFF) - 4096, z = (int)(kv.Key & 0xFFFFF) - 4096;
                for (int n = 14; n < 27; n++) { int o; if (of.TryGetValue(key(x + n / 9 - 1, y + n / 3 % 3 - 1, z + n % 3 - 1), out o)) { int a = root(kv.Value), b = root(o); if (a != b) up[a] = b; } }
            }
            var groups = Enumerable.Range(0, up.Count).GroupBy(i => root(i)).OrderByDescending(g => g.Count()).Skip(1).Select(g => g.ToList()).ToList(); var loose = new HashSet<int>(); int told = 0;
            foreach (var g in groups)
            {
                if (g.Count < 4 || g.All(i => centres.Any(c => Math.Sqrt(Math.Pow(at[i][0] - c[0], 2) + Math.Pow(at[i][1] - c[1], 2) + Math.Pow(at[i][2] - c[2], 2)) < wheelR * 1.3))) continue;
                bool seen = false; foreach (int i in g) foreach (View v in views) { int px; double d; if (!seen && v.At(at[i][0], at[i][1], at[i][2], out px, out d) && v.First[px] < d + 0.03) seen = true; }
                if (!seen) continue; told++; foreach (int i in g) loose.Add(i);
            }
            var whole = Enumerable.Range(0, pieces.Count).Where(k => mine[k].Count > 0 && mine[k].Count(i => loose.Contains(i)) >= 0.8 * mine[k].Count).ToList();
            log("check loose: " + told + " lumps in the air, " + whole.Count + " whole pieces: " + string.Join(", ", whole.Take(8).Select(k => pieces[k].Name).ToArray()));
            if (whole.Count > 0) say(Check.Warn, "loose", whole.Count == 1 ? Two.T("قطعة طايرة ما هي ماسكة في السيارة", "A floating piece is not attached to the car") : whole.Count + Two.T(" قطع طايرة ما هي ماسكة في السيارة", " floating pieces are not attached to the car"), whole, new[] { "out" }, null);
            else if (told > 0) say(Check.Info, "loose", Two.T("أجزاء صغيرة من الموتر ما هي ماسكة في الهيكل، من رسمة المصمم نفسه", "Small pieces of the model are not attached to the body, drawn so by the designer"), null, null, null);
        }

        // The doors, the bonnet and the boot: there, in pairs, and each piece near the door it moves with.
        static void Panels(List<Piece> pieces, double half, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            var by = Enumerable.Range(0, pieces.Count).GroupBy(k => Engine.TagOf(pieces[k])).ToDictionary(g => g.Key, g => g.ToList()); Func<string, List<int>> get = t => by.ContainsKey(t) ? by[t] : new List<int>();
            Func<string, Box3> skin = t => { var b = new Box3(); foreach (int k in get(t).Where(q => pieces[q].Role == "paintdoor" || pieces[q].Role == "paint")) { Box3 q = Box(pieces[k]); b.Add(q.Lo[0], q.Lo[1], q.Lo[2]); b.Add(q.Hi[0], q.Hi[1], q.Hi[2]); } return b; };
            Box3 lf = skin("door_dside_f"), rf = skin("door_pside_f"), lr = skin("door_dside_r"), rr = skin("door_pside_r"); double[] look = { 200, 15 };
            log("check panels: doors " + string.Join(" ", new[] { lf, rf, lr, rr }.Select(b => b.Count == 0 ? "-" : N(b.Hi[1] - b.Lo[1])).ToArray()) + ", bonnet " + get("bonnet").Count + ", boot " + get("boot").Count);
            if (lf.Count == 0 && rf.Count == 0) say(Check.Warn, "doors", Two.T("ما قدرت أفصل الأبواب عن الهيكل: ما بتفتح", "The doors could not be separated from the body: they will not open"), null, new[] { "tags" }, look);
            else
            {
                foreach (var pair in new[] { new { A = lf, B = rf, Name = Two.T("الأبواب الأمامية", "the front doors"), T = "f" }, new { A = lr, B = rr, Name = Two.T("الأبواب الخلفية", "the rear doors"), T = "r" } })
                {
                    var of = get("door_dside_" + pair.T).Concat(get("door_pside_" + pair.T));
                    if ((pair.A.Count == 0) != (pair.B.Count == 0)) say(Check.Warn, "doors", pair.Name + Two.T(": باب واحد بس انفصل عن الهيكل", ": only one came apart from the body"), of, new[] { "tags" }, look);
                    else if (pair.A.Count > 0 && (Enumerable.Range(1, 2).Any(a => Math.Abs(pair.A.Lo[a] - pair.B.Lo[a]) > 0.1) || Math.Abs(pair.A.Hi[1] - pair.B.Hi[1]) > 0.1)) say(Check.Warn, "doors", pair.Name + Two.T(": اليمين مو بمقاس اليسار", ": right is not the size of left"), of, new[] { "tags" }, look);
                }
                var far = new List<int>();
                foreach (string t in new[] { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r" })
                {
                    Box3 s = t == "door_dside_f" ? lf : t == "door_pside_f" ? rf : t == "door_dside_r" ? lr : rr; if (s.Count == 0) continue;
                    foreach (int k in get(t)) { Box3 b = Box(pieces[k]); double y = (b.Lo[1] + b.Hi[1]) / 2, z = (b.Lo[2] + b.Hi[2]) / 2; if (y < s.Lo[1] - 0.25 || y > s.Hi[1] + 0.25 || z < s.Lo[2] - 0.25 || z > s.Hi[2] + 0.8) far.Add(k); }
                }
                if (far.Count > 0) say(Check.Warn, "doors", Two.T("قطع محسوبة على باب وهي بعيدة عنه: بتتحرك معه إذا انفتح", "Pieces counted with a door are far from it: they will move with it when it opens"), far, new[] { "body" }, look);
            }
            if (get("bonnet").Count == 0) say(Check.Info, "doors", Two.T("الكبوت ما انفصل عن الهيكل: ما بيفتح", "The bonnet did not come apart from the body: it will not open"), null, new[] { "tags" }, new[] { 60.0, 25 });
            if (get("boot").Count == 0) say(Check.Info, "doors", Two.T("الشنطة ما انفصلت عن الهيكل: ما بتفتح", "The boot did not come apart from the body: it will not open"), null, new[] { "tags" }, new[] { -60.0, 20 });
        }

        // One side against the other, and panels whose face looks inwards (the game does not draw a face from behind).
        static void Sides(List<Piece> pieces, View[] views, double half, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            View l = views.First(v => v.Name == "left"), r = views.First(v => v.Name == "right"); int same = 0, off = 0; var odd = new Dictionary<int, int>();
            for (int j = 0; j < l.H; j++) for (int i = 0; i < l.W; i++)
            {
                int a = j * l.W + i; int id = l.SolidId[a]; int at; double d;
                // (the same place of the car on the other side)
                double u = l.X0 + (i + 0.5) * View.Cell, y = u * l.R[1]; int i2 = (int)((y * r.R[1] - r.X0) / View.Cell); if (i2 < 0 || i2 >= r.W || j >= r.H) continue;
                at = j * r.W + i2; int id2 = r.SolidId[at]; if (id < 0 && id2 < 0) continue; d = Math.Abs(l.Solid[a] - r.Solid[at]);
                if (id >= 0 && id2 >= 0 && d < 0.06) { same++; continue; }
                off++; if (id >= 0 && (id2 < 0 || l.Solid[a] > r.Solid[at])) odd[id] = (odd.ContainsKey(id) ? odd[id] : 0) + 1; else if (id2 >= 0) odd[id2] = (odd.ContainsKey(id2) ? odd[id2] : 0) + 1;
            }
            double share = off / (double)Math.Max(1, off + same); int seen = 0, inward = 0; var back = new Dictionary<int, int>();
            foreach (View v in views) for (int i = 0; i < v.FirstId.Length; i++) { int id = v.FirstId[i]; if (id < 0 || pieces[id].Role != "paint" && pieces[id].Role != "paintdoor") continue; seen++; if (v.Away[i]) { inward++; back[id] = (back.ContainsKey(id) ? back[id] : 0) + 1; } }
            log("check sides: " + N(share) + " unlike; paint facing inwards " + N(inward / (double)Math.Max(1, seen)) + ": " + string.Join(", ", back.OrderByDescending(kv => kv.Value).Take(4).Select(kv => pieces[kv.Key].Name + " " + kv.Value).ToArray()));
            if (share > 0.22) say(Check.Warn, "sides", Two.T("جنب السيارة اليمين مو مثل اليسار: ممكن فيه قطعة ناقصة", "The right side is not like the left: a piece may be missing"), odd.OrderByDescending(kv => kv.Value).Take(3).Select(kv => kv.Key), null, new[] { 180.0, 5 });
            if (inward > 0.08 * seen) say(Check.Warn, "sides", Two.T("قطع هيكل وجهها للداخل: بتبان مفتوحة في اللعبة", "Body pieces face inwards: they will look open in the game"), back.Where(kv => kv.Value > 400).Select(kv => kv.Key), null, null);
        }

        // The number plates lie on the body, with nothing over them.
        static void Plate(View[] views, List<Piece> pieces, Dictionary<string, object> job, Action<string, string, string, IEnumerable<int>, string[], double[]> say, Action<string> log)
        {
            foreach (string end in new[] { "plate_f", "plate_r" })
            {
                object o; if (!job.TryGetValue(end, out o)) continue; double[] at = (double[])o; View v = views.First(w => w.Name == (end == "plate_f" ? "front" : "rear"));
                var gap = new List<double>(); int empty = 0; var over = new Dictionary<int, int>();
                foreach (double dx in new[] { -0.1, -0.05, 0, 0.05, 0.1 }) foreach (double dz in new[] { -0.04, 0, 0.04 })
                {
                    int px; double d; if (!v.At(at[0] + dx, at[1], at[2] + dz, out px, out d) || v.SolidId[px] < 0) { empty++; continue; }
                    double g = v.Solid[px] - d; gap.Add(g); if (g > 0.03) over[v.SolidId[px]] = (over.ContainsKey(v.SolidId[px]) ? over[v.SolidId[px]] : 0) + 1;
                }
                double mid = Gap(gap); log("check " + end + ": body " + N(mid) + " over the plate, " + empty + " of 15 open");
                string name = end == "plate_f" ? Two.T("اللوحة الأمامية", "the front plate") : Two.T("اللوحة الخلفية", "the rear plate"); double[] look = { end == "plate_f" ? 68 : -68, 10 };
                if (mid > 0.03) say(Check.Warn, "plate", name + Two.T(" وراها قطعة تغطيها", " has a piece over it that covers it"), over.OrderByDescending(kv => kv.Value).Take(1).Select(kv => kv.Key), new[] { "plate" }, look);
                else if (mid < -0.08 || empty > 8) say(Check.Warn, "plate", name + Two.T(" طايرة عن الهيكل", " floats off the body"), null, new[] { "plate" }, look);
            }
        }

        // ---- What the window shows ------------------------------------------------------------------------------------
        static readonly string[][] Fine = { new[] { "driver", Two.T("السواق والدركسون", "Driver and steering wheel") }, new[] { "lamps", Two.T("الأنوار", "Lamps") }, new[] { "glass", Two.T("الزجاج", "Glass") }, new[] { "leather", Two.T("التنجيد", "Upholstery") }, new[] { "doors", Two.T("الأبواب", "Doors") }, new[] { "plate", Two.T("اللوحات", "Plates") }, new[] { "loose", Two.T("القطع ماسكة", "Pieces attached") }, new[] { "sides", Two.T("الجنبين متطابقين", "Sides match") } };

        public static Dictionary<string, object> Report(List<Note> notes)
        {
            string grade = notes.Any(n => n.Level == Check.Bad) ? Check.Bad : notes.Any(n => n.Level == Check.Warn) ? Check.Warn : Check.Good; int many = notes.Count(n => n.Level == Check.Warn || n.Level == Check.Bad);
            var shown = notes.Where(n => n.Level != Check.Good).OrderBy(n => n.Level == Check.Bad ? 0 : n.Level == Check.Warn ? 1 : 2)
                .Select(n => new Dictionary<string, object> { { "level", n.Level }, { "tag", n.Tag }, { "name", Fine.Where(f => f[0] == n.Tag).Select(f => f[1]).FirstOrDefault() ?? Check.NameOf(n.Tag) }, { "text", n.Text }, { "of", n.Of ?? new int[0] }, { "fixes", n.Fixes ?? new string[0] }, { "look", n.Look ?? new double[0] } }).ToList();
            string fine = string.Join(Two.T("، ", ", "), Fine.Where(f => !notes.Any(n => n.Tag == f[0] && n.Level != Check.Good && n.Level != Check.Info)).Select(f => f[1]).ToArray());
            if (fine != "") shown.Add(new Dictionary<string, object> { { "level", Check.Good }, { "tag", "fine" }, { "name", "" }, { "text", Two.T("تمام: ", "Fine: ") + fine }, { "of", new int[0] }, { "fixes", new string[0] }, { "look", new double[0] } });
            return new Dictionary<string, object> { { "grade", grade }, { "title", grade == Check.Good ? Two.T("الموتر سليم وجاهز للتركيب", "The model is ready to install") : grade == Check.Bad ? Two.T("لا تركبه قبل ما تصلح الأحمر", "Do not install before you fix the red") : many == 1 ? Two.T("فيه ملاحظة وحدة قبل التركيب", "One note before installing") : Two.T("فيه ", "There are ") + many + Two.T(" ملاحظات قبل التركيب", " notes before installing") }, { "notes", shown } };
        }
    }
}
