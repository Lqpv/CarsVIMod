// LampWords.cs: puts the names of a model's lamps in order before they are used. The word a designer hung a lamp on is
// taken for what it says (head, tail, indicator ...), but where on the car it is, on which side, and whether it is one lamp
// or several is told by the lamp's own place: a piece named after both head lamps is one lamp a side, a "head lamp" on the
// wing is the side repeater, an amber corner of a head lamp is its indicator, a lamp hung on a window's bone is the body's.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    static class LampWords
    {
        static readonly Regex Exact = new Regex(@"^((headlight|taillight|brakelight|reversinglight)_[lr]|indicator_[lr][fr])$");

        /// <summary>a lamp's word and nothing more, its cover's too</summary>
        public static readonly Regex Word = new Regex(@"^((headlight|taillight|brakelight|reversinglight)_[lr]|brakelight_m|(taillight|reversinglight)_m1?|indicator_[lr][frm]|indicator_[lr]r1|foglight_[lr][fr]|drlight_[lr]f)(_glass)?$");

        public static string Head(Piece p) { string n = p.Name ?? ""; int d = n.IndexOf('.'); return d < 0 ? n : n.Substring(0, d); }

        static double Mid(Piece p, int axis) { double s = 0; for (int i = axis; i < p.P.Length; i += 3) s += p.P[i]; return s / Math.Max(1, p.Verts); }

        static Box3 BoxOf(Piece p) { var b = new Box3(); for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]); return b; }

        // A model whose lamps are drawn on their covers, solid and with a picture of the lamp, with nothing that glows behind:
        // such a cover is the lamp itself. Each lamp a piece of its own, or front and back would be judged as one.
        public static void OnlyCovers(List<Piece> pieces, Func<Piece, double, List<Piece>> clusters, bool quiet)
        {
            var lit = pieces.Where(q => q.Verts > 0 && (q.Role == "lightinner" || q.Role == "emissive")).SelectMany(q => clusters(q, 0.06)).Select(BoxOf).ToList(); int made = 0;
            foreach (Piece p in pieces.Where(q => q.Role == "lens" && q.Solid && q.Verts > 0).ToList())
            {
                var parts = clusters(p, 0.03); var lamps = parts.Where(q => { Box3 b = BoxOf(q); return !lit.Any(l => Enumerable.Range(0, 3).All(k => (l.Lo[k] + l.Hi[k]) / 2 > b.Lo[k] - 0.12 && (l.Lo[k] + l.Hi[k]) / 2 < b.Hi[k] + 0.12)); }).ToList();
                if (lamps.Count == 0) continue;
                pieces.Remove(p); foreach (Piece q in lamps) q.Role = "lightinner"; pieces.AddRange(parts); made += lamps.Count;
            }
            if (made > 0 && !quiet) Console.Error.WriteLine("lamps drawn on their covers: " + made);
        }

        // A round dish or glass in the housing of a head lamp, with nothing that glows in it, is the lamp, whatever it is called.
        // (A ring round a lamp has a lamp in it, and a hole.)
        public static void Dishes(List<Piece> pieces, double mid, double len, Func<Piece, double, List<Piece>> clusters, bool quiet)
        {
            var lit = pieces.Where(q => Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0).SelectMany(q => clusters(q, 0.06)).Select(BoxOf).Where(b => (b.Lo[1] + b.Hi[1]) / 2 > mid + 0.25 * len && Math.Abs(b.Lo[0] + b.Hi[0]) / 2 > 0.25).ToList();
            var housings = lit.Where(b => b.Hi[0] - b.Lo[0] > 0.12 && b.Hi[2] - b.Lo[2] > 0.1).ToList(); if (housings.Count == 0) return;
            int made = 0;
            foreach (Piece p in pieces.Where(q => q.Role == "trim" && q.Rigid == null && q.Verts > 0 && q.Tris < 20000).ToList())
            {
                Box3 w = BoxOf(p); if (!housings.Any(h => w.Lo[0] < h.Hi[0] && w.Hi[0] > h.Lo[0] && w.Lo[2] < h.Hi[2] && w.Hi[2] > h.Lo[2] && w.Hi[1] > h.Lo[1])) continue;
                var parts = clusters(p, 0.02); var lamps = parts.Where(q => Dish(q, housings, lit)).ToList(); if (lamps.Count == 0) continue;
                // (one a side, the same: a lamp comes in pairs)
                lamps = lamps.Where(q => parts.Any(o => o != q && lamps.Contains(o) && Math.Abs(Mid(o, 0) + Mid(q, 0)) < 0.05 && Math.Abs(Mid(o, 2) - Mid(q, 2)) < 0.03)).ToList(); if (lamps.Count == 0) continue;
                foreach (Piece q in lamps) { q.Role = "lightinner"; if (Lamps.Kind(Head(q)) == null) q.Name = "headlight_" + (Mid(q, 0) < 0 ? "l." : "r.") + (q.Name ?? ""); }
                pieces.Remove(p); pieces.AddRange(lamps); var rest = parts.Where(q => !lamps.Contains(q)).ToList(); if (rest.Count > 0) pieces.Add(Join(rest)); made += lamps.Count;
            }
            if (made > 0 && !quiet) Console.Error.WriteLine("dishes in the head lamps that are lamps: " + made);
        }

        static bool Dish(Piece q, List<Box3> housings, List<Box3> lit)
        {
            Box3 b = BoxOf(q); double w = b.Hi[0] - b.Lo[0], h = b.Hi[2] - b.Lo[2], x = (b.Lo[0] + b.Hi[0]) / 2, y = (b.Lo[1] + b.Hi[1]) / 2, z = (b.Lo[2] + b.Hi[2]) / 2;
            if (w < 0.07 || w > 0.35 || h < 0.75 * w || h > 1.33 * w || b.Hi[1] - b.Lo[1] > 0.25) return false;
            if (!housings.Any(o => x - 0.4 * w > o.Lo[0] && x + 0.4 * w < o.Hi[0] && z - 0.4 * h > o.Lo[2] && z + 0.4 * h < o.Hi[2] && y > o.Lo[1] - 0.03 && y < o.Hi[1] + 0.05)) return false;
            if (lit.Any(o => (o.Hi[0] - o.Lo[0]) * (o.Hi[2] - o.Lo[2]) < 1.1 * w * h && Math.Abs((o.Lo[0] + o.Hi[0]) / 2 - x) < 0.3 * w && Math.Abs((o.Lo[2] + o.Hi[2]) / 2 - z) < 0.3 * h)) return false;
            // how much of the round is filled, seen head on
            const int N = 24; int full = 0;
            for (int i = 0; i < N; i++) for (int k = 0; k < N; k++)
            {
                double px = b.Lo[0] + (i + 0.5) / N * w, pz = b.Lo[2] + (k + 0.5) / N * h; bool hit = false;
                for (int t = 0; t + 2 < q.T.Length && !hit; t += 3)
                {
                    int a = q.T[t] * 3, c = q.T[t + 1] * 3, d = q.T[t + 2] * 3;
                    double s0 = Side(q, a, c, px, pz), s1 = Side(q, c, d, px, pz), s2 = Side(q, d, a, px, pz); hit = s0 >= 0 && s1 >= 0 && s2 >= 0 || s0 <= 0 && s1 <= 0 && s2 <= 0;
                }
                if (hit) full++;
            }
            return full > 0.68 * N * N && full < 0.93 * N * N;      // (a round fills 0.785 of its square)
        }

        // the share of a piece's surface that looks to the side
        static double Sideways(Piece q)
        {
            double sum = 0, on = 0;
            for (int t = 0; t + 2 < q.T.Length; t += 3)
            {
                int a = q.T[t] * 3, b = q.T[t + 1] * 3, c = q.T[t + 2] * 3; double ux = q.P[b] - q.P[a], uy = q.P[b + 1] - q.P[a + 1], uz = q.P[b + 2] - q.P[a + 2], vx = q.P[c] - q.P[a], vy = q.P[c + 1] - q.P[a + 1], vz = q.P[c + 2] - q.P[a + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z); sum += l; if (Math.Abs(x) > 0.7 * l) on += l;
            }
            return sum > 0 ? on / sum : 0;
        }

        static double Side(Piece q, int a, int b, double x, double z) { return (q.P[b] - q.P[a]) * (z - q.P[a + 2]) - (q.P[b + 2] - q.P[a + 2]) * (x - q.P[a]); }

        public static void Tidy(List<Piece> pieces, CarModel model, double mid, double len, Func<Piece, double, List<Piece>> clusters, bool quiet)
        {
            var told = new SortedDictionary<string, int>(StringComparer.Ordinal); Action<string> tell = s => { int k; told.TryGetValue(s, out k); told[s] = k + 1; };
            Func<Piece, double[]> colour = p => { double[] c; return model.LookOf(p, out c) ? c : new[] { 1.0, 1.0, 1.0 }; };
            Func<double[], bool> red = c => c[0] > 0.3 && c[0] > 2.2 * c[1] && c[0] > 2.2 * c[2], amber = c => !red(c) && c[0] > 0.5 && c[1] > 0.25 * c[0] && c[1] < 0.8 * c[0] && c[2] < 0.45 * c[1];
            // a lamp at the car's end is not in a window or a side door
            foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && Regex.IsMatch(q.Rigid ?? "", @"(^|:)(window|door)")))
                if (Math.Abs(Mid(p, 1) - mid) > 0.3 * len) { p.Rigid = null; tell("off a window or door"); }
            var wide = new List<double>();
            foreach (Piece p in pieces.Where(q => (q.Role == "paint" || q.Role == "paintdoor") && (q.Rigid == null || q.Rigid.Contains("door_")))) for (int i = 0; i < p.P.Length; i += 3) wide.Add(Math.Abs(p.P[i]));
            if (wide.Count == 0) return;
            wide.Sort(); double half = wide[(int)(0.95 * (wide.Count - 1))];

            // several lamps in one piece: one a side, and one a lamp where they stand well apart
            foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && q.Rigid == null && Lamps.Kind(Head(q)) != null).ToList())
            {
                Box3 b = BoxOf(p); bool both = b.Lo[0] < -0.25 && b.Hi[0] > 0.25; if (!both && b.Hi[2] - b.Lo[2] < 0.4 && b.Hi[1] - b.Lo[1] < 0.9) continue;
                List<Piece> parts = clusters(p, 0.06); if (parts.Count < 2 || parts.Count > 400) continue;
                // (the loose bits of one lamp stay one piece: together again by side, end and height)
                bool centre = Head(p).StartsWith("brakelight_m");       // (what stands in the middle of the car stays the middle lamp)
                var sets = parts.GroupBy(q => (centre && Math.Abs(Mid(q, 0)) < 0.35 * half ? "m" : Mid(q, 0) < 0 ? "l" : "r") + (int)Math.Floor((Mid(q, 1) - mid) / (0.27 * len) + 0.5) + "/" + Level(q, parts)).ToList(); if (sets.Count < 2) continue;
                pieces.Remove(p); foreach (var g in sets) pieces.Add(Join(g.ToList())); tell("taken apart");
            }

            var heads = pieces.Where(q => Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0 && q.Rigid == null && Lamps.Kind(Head(q)) == "head" && Mid(q, 1) > mid + 0.25 * len).ToList();
            double headY = heads.Count > 0 ? heads.Max(q => Mid(q, 1)) : mid + 0.42 * len, headZ = double.NaN;
            if (heads.Count > 0) { var zs = heads.SelectMany(q => Enumerable.Repeat(Mid(q, 2), Math.Min(q.Tris, 500))).OrderBy(v => v).ToList(); headZ = zs[zs.Count / 2]; }
            double headSize = heads.Count > 0 ? heads.Max(q => { Box3 b = BoxOf(q); return (b.Hi[0] - b.Lo[0]) * (b.Hi[2] - b.Lo[2]); }) : 0;
            // a lamp in a front door's mirror that goes by a head lamp's or a tail lamp's name flashes as the indicator there
            foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && Regex.IsMatch(q.Rigid ?? "", @"(^door|door_[dp]side_f|mirror_[lr])$") && Lamps.Kind(Head(q)) != null && !(q.Name ?? "").Contains(".@")).ToList())
            {
                Box3 b = BoxOf(p); if (Math.Abs(Mid(p, 0)) < half || Mid(p, 1) < mid - 0.05 * len || b.Hi[0] - b.Lo[0] > 0.35 || b.Hi[1] - b.Lo[1] > 0.35 || b.Hi[2] - b.Lo[2] > 0.25) continue;
                p.Name = "indicator_" + (Mid(p, 0) < 0 ? "l" : "r") + "f.@side." + (p.Name ?? "").Substring(Math.Min((p.Name ?? "").Length, Head(p).Length + 1)); tell("indicator in the mirror");
            }
            foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && q.Rigid == null && !(q.Name ?? "").Contains(".@")).ToList())
            {
                string head = Head(p), kind = Lamps.Kind(head); double x = Mid(p, 0), y = Mid(p, 1), z = Mid(p, 2); Box3 b = BoxOf(p); double[] c = colour(p);
                string side = x < 0 ? "l" : "r", rest = Exact.IsMatch(head) || kind == "fog" ? (p.Name ?? "").Substring(Math.Min((p.Name ?? "").Length, head.Length + 1)) : p.Name ?? "", name = null;
                // the small lamp on the wing or beside the door, behind the head lamps: the side repeater
                bool flank = p.Role != "lens" && Math.Abs(x) > 0.86 * half && b.Hi[0] - b.Lo[0] < 0.08 && b.Hi[1] - b.Lo[1] < 0.3 && b.Hi[2] - b.Lo[2] < 0.2 && y > mid - 0.05 * len && y < headY - 0.45 && (y > mid || !red(c));
                // (American cars carry it at the wing's very end, turned to the side; the game has a lamp of its own for either)
                if (!flank && p.Role != "lens" && kind == "ind" && y > mid && Math.Abs(x) > 0.86 * half && b.Hi[0] - b.Lo[0] < 0.06 && b.Hi[1] - b.Lo[1] < 0.3 && b.Hi[2] - b.Lo[2] < 0.2 && Sideways(p) > 0.6) flank = true;
                bool told_ = head == "indicator_lm" || head == "indicator_rm";
                if (told_ && y > mid - 0.05 * len) { name = "indicator_" + side + "f.@side." + (p.Role == "lens" ? "@cover." : "") + rest; tell("side repeater by its name"); }
                else if (flank && (kind == null || kind == "head" || kind == "ind")) { name = "indicator_" + side + "f.@side." + rest; tell("side repeater"); }
                else if (head.StartsWith("brakelight_m") && Math.Abs(x) > 0.35 * half && y < mid) { name = "brakelight_" + side + "." + (p.Name ?? "").Substring(Math.Min((p.Name ?? "").Length, head.Length + 1)); tell("brake lamp of one side"); }
                else if (kind == null || head.StartsWith("brakelight_m") || Math.Abs(x) < 0.12) continue;
                else if (kind == "head" && y > mid && amber(c) && (b.Hi[0] - b.Lo[0]) * (b.Hi[2] - b.Lo[2]) < 0.5 * headSize) { name = "indicator_" + side + "f." + rest; tell("amber by the head lamp: indicator"); }
                else if ((kind == "head" || kind == "fog") && y > mid && !double.IsNaN(headZ) && z < headZ - 0.25 && !amber(c)) { name = "foglight_" + side + "f." + rest; if (kind != "fog") tell("fog lamp by its place"); }
                else if (kind == "fog" || kind == "drl") continue;
                else
                {
                    string word = kind == "head" ? "headlight_" + side : kind == "ind" ? "indicator_" + side + (y > mid ? "f" : "r") : (head.StartsWith("taillight") ? "taillight_" : head.StartsWith("brakelight") ? "brakelight_" : "reversinglight_") + side;
                    if (word == head) continue;
                    name = word + "." + rest; tell("named by its side");
                }
                p.Name = name;
            }
            // an indicator well behind another one of its side and end is the repeater, wherever on the wing it sits
            foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && Lamps.Kind(Head(q)) == "ind" && !(q.Name ?? "").Contains(".@")).ToList())
            {
                double x = Mid(p, 0), y = Mid(p, 1); Box3 b = BoxOf(p); if (y < mid || Math.Abs(x) < 0.7 * half || b.Hi[1] - b.Lo[1] > 0.3) continue;
                if (!pieces.Any(q => q != p && Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0 && Lamps.Kind(Head(q)) == "ind" && (Mid(q, 0) < 0) == (x < 0) && Mid(q, 1) > y + 0.45)) continue;
                p.Name = "indicator_" + (x < 0 ? "l" : "r") + "f.@side." + (p.Role == "lens" ? "@cover." : "") + (p.Name ?? "").Substring(Math.Min((p.Name ?? "").Length, Head(p).Length + 1)); tell("side repeater behind the front one");
            }
            // tail lamps that are a thin strip in a large brake lamp gave hardly any light at night: the two are one lamp, dim for
            // the tail and bright for the brake, as most of the game's own cars have it
            Func<string, double> lit = s => pieces.Where(q => (q.Role == "lightinner" || q.Role == "emissive") && q.Tris > 0 && Regex.IsMatch(Head(q), "^" + s + "_[lr]$")).Sum(q => Area(q));
            double tails = lit("taillight"), brakes = lit("brakelight");
            if (tails > 0 && tails < 0.45 * brakes)
                foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && Regex.IsMatch(Head(q), "^brakelight_[lr]$")).ToList()) { p.Name = "tail" + p.Name.Substring(5); tell("brake and tail in one lamp"); }
            if (!quiet && told.Count > 0) Console.Error.WriteLine("lamp names put in order: " + string.Join(", ", told.Select(kv => kv.Key + " " + kv.Value).ToArray()));
        }

        // 0: with the topmost lamp of its side and end, 1: more than a quarter of a metre under it
        static int Level(Piece q, List<Piece> all)
        {
            double top = double.MinValue; foreach (Piece o in all) if ((Mid(o, 0) < 0) == (Mid(q, 0) < 0) && Math.Abs(Mid(o, 1) - Mid(q, 1)) < 0.9) top = Math.Max(top, Mid(o, 2));
            return Mid(q, 2) < top - 0.25 ? 1 : 0;
        }

        // The game draws a lamp's face that is not lit as bright metal, whatever its picture: the colour by day is that of the
        // red or amber glass its own cars have in front. A model whose tail lamps or indicators are only coloured faces gets
        // that glass: the face once more, a few millimetres out.
        public static void Tint(List<Piece> pieces, CarModel model, bool quiet)
        {
            const double off = 0.004; bool pane; int made = 0;
            var lit = pieces.Where(p => (p.Role == "lightinner" || p.Role == "emissive") && p.Tris > 0).Select(p => new { P = p, B = ScratchSkeleton.LampOf(p, out pane) }).Where(x => x.B != null && Regex.IsMatch(x.B, "^(taillight|brakelight|indicator)")).ToList();
            var over = new Dictionary<string, double>(); foreach (Piece p in pieces.Where(q => q.Role == "lens" && q.Tris > 0)) { string b = ScratchSkeleton.LampOf(p, out pane); if (b == null) continue; double a; over.TryGetValue(b, out a); over[b] = a + Area(p); }
            List<Piece> rear = pieces.Where(q => { if (q.Role != "lens" || q.Tris == 0) return false; string b = ScratchSkeleton.LampOf(q, out pane); return b != null && Regex.IsMatch(b, "^(taillight|brakelight)"); }).ToList();
            foreach (var set in lit.GroupBy(x => x.B).ToList())
            {
                double had; over.TryGetValue(set.Key, out had); if (had > 0.4 * set.Sum(x => Area(x.P))) continue;
                bool turn = set.Key.StartsWith("indicator"); if (!turn && Behind(set.Select(x => x.P), rear) > 0.6) continue;        // (one glass over the whole rear lamp, named for one of its lights only)
                foreach (var x in set)
                {
                    Piece p = x.P; double[] c; if (!model.LookOf(p, out c)) continue;
                    bool red = c[0] > 0.12 && c[0] > 1.7 * c[1] && c[0] > 1.7 * c[2] && c[1] < 0.35 * c[0] + 0.02, amber = !red && c[0] > 0.3 && c[1] > 0.25 * c[0] && c[1] < 0.85 * c[0] && c[2] < 0.6 * c[1];
                    if (turn ? !amber : !red && !(c[0] > 0.12 && c[0] > 1.7 * c[1] && c[0] > 1.7 * c[2])) continue;
                    var n = new double[p.P.Length];
                    for (int t = 0; t + 2 < p.T.Length; t += 3)
                    {
                        int i = p.T[t] * 3, j = p.T[t + 1] * 3, k = p.T[t + 2] * 3; double ux = p.P[j] - p.P[i], uy = p.P[j + 1] - p.P[i + 1], uz = p.P[j + 2] - p.P[i + 2], vx = p.P[k] - p.P[i], vy = p.P[k + 1] - p.P[i + 1], vz = p.P[k + 2] - p.P[i + 2];
                        double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; foreach (int v in new[] { i, j, k }) { n[v] += nx; n[v + 1] += ny; n[v + 2] += nz; }
                    }
                    var P = (double[])p.P.Clone();
                    for (int v = 0; v < P.Length; v += 3) { double l = Math.Sqrt(n[v] * n[v] + n[v + 1] * n[v + 1] + n[v + 2] * n[v + 2]); if (l > 0) for (int a = 0; a < 3; a++) P[v + a] += off * n[v + a] / l; }
                    pieces.Add(new Piece { Name = p.Name, Material = p.Material, Texture = "", Bone = p.Bone, Role = "lens", Rigid = p.Rigid, P = P, N = p.N == null ? null : (double[])p.N.Clone(), UV = p.UV == null ? null : (double[])p.UV.Clone(), T = (int[])p.T.Clone() }); made++;
                    if (turn && model.Textures != null)        // (amber light through amber glass on an amber picture came out red)
                    {
                        const string plain = "colour 0.900 0.880 0.840"; model.Textures[plain] = new[] { 0.9, 0.88, 0.84, 0 }; p.Texture = plain;
                    }
                }
            }
            if (made > 0 && !quiet) Console.Error.WriteLine("lamps given a coloured glass: " + made);
        }

        // The share of these rear lamp faces with one of the glasses up to 15 cm behind them, seen straight from behind the car.
        static double Behind(IEnumerable<Piece> faces, List<Piece> glasses)
        {
            double all = 0, under = 0;
            foreach (Piece p in faces)
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int i = p.T[t] * 3, j = p.T[t + 1] * 3, k = p.T[t + 2] * 3; double x = (p.P[i] + p.P[j] + p.P[k]) / 3, y = (p.P[i + 1] + p.P[j + 1] + p.P[k + 1]) / 3, z = (p.P[i + 2] + p.P[j + 2] + p.P[k + 2]) / 3;
                    double w = Math.Abs((p.P[j] - p.P[i]) * (p.P[k + 2] - p.P[i + 2]) - (p.P[j + 2] - p.P[i + 2]) * (p.P[k] - p.P[i])); if (w <= 0) continue; all += w;
                    if (glasses.Any(g => Over(g, x, y, z))) under += w;
                }
            return all > 0 ? under / all : 0;
        }

        static bool Over(Piece g, double x, double y, double z)
        {
            for (int t = 0; t + 2 < g.T.Length; t += 3)
            {
                int i = g.T[t] * 3, j = g.T[t + 1] * 3, k = g.T[t + 2] * 3; double ax = g.P[i] - x, az = g.P[i + 2] - z, bx = g.P[j] - x, bz = g.P[j + 2] - z, cx = g.P[k] - x, cz = g.P[k + 2] - z;
                double u = bx * cz - bz * cx, v = cx * az - cz * ax, w = ax * bz - az * bx, s = u + v + w; if (Math.Abs(s) < 1e-12 || !(u >= 0 && v >= 0 && w >= 0 || u <= 0 && v <= 0 && w <= 0)) continue;
                double at = (u * g.P[i + 1] + v * g.P[j + 1] + w * g.P[k + 1]) / s; if (at < y + 0.001 && at > y - 0.15) return true;
            }
            return false;
        }

        static double Area(Piece p)
        {
            double sum = 0;
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int i = p.T[t] * 3, j = p.T[t + 1] * 3, k = p.T[t + 2] * 3; double ux = p.P[j] - p.P[i], uy = p.P[j + 1] - p.P[i + 1], uz = p.P[j + 2] - p.P[i + 2], vx = p.P[k] - p.P[i], vy = p.P[k + 1] - p.P[i + 1], vz = p.P[k + 2] - p.P[i + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; sum += Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
            }
            return sum;
        }

        // Many models lay a lamp's glowing face exactly on the body's own face (the first game added its light to what was
        // under it). Here both are solid: which of the two shows is chance, and the lamp stayed dark. A lamp's face that lies on
        // another surface looking the same way is lifted a few millimetres off it.
        public static void Clear(List<Piece> pieces, bool quiet)
        {
            const double near = 0.0016, stand = 0.003, cell = 0.03; int lifted = 0;
            var lamps = pieces.Where(p => (p.Role == "lightinner" || p.Role == "emissive") && p.Tris > 0 && Lamps.BoneOf(p) != null).ToList(); if (lamps.Count == 0) return;
            var want = new HashSet<long>(); foreach (Piece p in lamps) for (int t = 0; t + 2 < p.T.Length; t += 3) Cells(p, t, cell, near, k => want.Add(k));
            var grid = new Dictionary<long, List<KeyValuePair<Piece, int>>>();
            foreach (Piece q in pieces)
            {
                if (q.Tris == 0 || q.Role == "lens" || q.Role == "glass" || q.Role == "lightinner" || q.Role == "emissive") continue;
                for (int t = 0; t + 2 < q.T.Length; t += 3) { int at = t; Cells(q, t, cell, near, k => { if (!want.Contains(k)) return; List<KeyValuePair<Piece, int>> l; if (!grid.TryGetValue(k, out l)) grid[k] = l = new List<KeyValuePair<Piece, int>>(); l.Add(new KeyValuePair<Piece, int>(q, at)); }); }
            }
            foreach (Piece p in lamps)
            {
                var need = new Dictionary<string, double>();
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    double[] a = Point(p, p.T[t]), b = Point(p, p.T[t + 1]), c = Point(p, p.T[t + 2]), n = Cross(a, b, c); double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l < 1e-12) continue;
                    for (int k = 0; k < 3; k++) n[k] /= l; double up = 0;
                    foreach (double[] w in Spots)
                    {
                        var m = new double[3]; for (int k = 0; k < 3; k++) m[k] = a[k] * w[0] + b[k] * w[1] + c[k] * w[2];
                        List<KeyValuePair<Piece, int>> list; if (!grid.TryGetValue(Key((int)Math.Floor(m[0] / cell), (int)Math.Floor(m[1] / cell), (int)Math.Floor(m[2] / cell)), out list)) continue;
                        foreach (var kv in list)
                        {
                            double[] x = Point(kv.Key, kv.Key.T[kv.Value]), y = Point(kv.Key, kv.Key.T[kv.Value + 1]), z = Point(kv.Key, kv.Key.T[kv.Value + 2]), f = Cross(x, y, z);
                            double fl = Math.Sqrt(f[0] * f[0] + f[1] * f[1] + f[2] * f[2]), dot = f[0] * n[0] + f[1] * n[1] + f[2] * n[2]; if (fl < 1e-12 || dot < 0.7 * fl) continue;
                            double h = (f[0] * (x[0] - m[0]) + f[1] * (x[1] - m[1]) + f[2] * (x[2] - m[2])) / dot; if (Math.Abs(h) > near || h + stand <= up) continue;
                            var at = new[] { m[0] + n[0] * h, m[1] + n[1] * h, m[2] + n[2] * h };
                            if (Same(x, y, at, f) && Same(y, z, at, f) && Same(z, x, at, f)) up = h + stand;
                        }
                    }
                    if (up <= 0) continue;
                    for (int c2 = 0; c2 < 3; c2++) { string k = Place(p, p.T[t + c2]); double was; need.TryGetValue(k, out was); if (up > was) need[k] = up; }
                }
                if (need.Count == 0) continue; lifted++;
                var way = new Dictionary<string, double[]>();       // (one way for all the points at a place, so no edge opens)
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    double[] n = Cross(Point(p, p.T[t]), Point(p, p.T[t + 1]), Point(p, p.T[t + 2]));
                    for (int c = 0; c < 3; c++) { string k = Place(p, p.T[t + c]); if (!need.ContainsKey(k)) continue; double[] s; if (!way.TryGetValue(k, out s)) way[k] = s = new double[3]; for (int i = 0; i < 3; i++) s[i] += n[i]; }
                }
                var keys = new string[p.P.Length / 3]; for (int v = 0; v < keys.Length; v++) keys[v] = Place(p, v);
                p.P = (double[])p.P.Clone();
                for (int v = 0; v < keys.Length; v++)
                {
                    double up; double[] s; if (!need.TryGetValue(keys[v], out up) || !way.TryGetValue(keys[v], out s)) continue; double l = Math.Sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]); if (l < 1e-15) continue;
                    for (int i = 0; i < 3; i++) p.P[v * 3 + i] += s[i] / l * up;
                }
            }
            if (!quiet && lifted > 0) Console.Error.WriteLine("lamp faces lifted off the surface they lay on: " + lifted + " pieces");
        }

        static readonly double[][] Spots = { new[] { 0.334, 0.333, 0.333 }, new[] { 0.8, 0.1, 0.1 }, new[] { 0.1, 0.8, 0.1 }, new[] { 0.1, 0.1, 0.8 } };
        static double[] Point(Piece p, int v) { return new[] { p.P[v * 3], p.P[v * 3 + 1], p.P[v * 3 + 2] }; }
        static string Place(Piece p, int v) { return Math.Round(p.P[v * 3] * 1e4) + " " + Math.Round(p.P[v * 3 + 1] * 1e4) + " " + Math.Round(p.P[v * 3 + 2] * 1e4); }
        static double[] Cross(double[] a, double[] b, double[] c) { double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2]; return new[] { uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx }; }
        static bool Same(double[] a, double[] b, double[] at, double[] f) { double[] n = Cross(a, b, at); return n[0] * f[0] + n[1] * f[1] + n[2] * f[2] >= 0; }
        static long Key(int x, int y, int z) { return ((long)(x + 4096) << 40) | ((long)(y + 4096) << 20) | (long)(z + 4096); }
        static void Cells(Piece p, int t, double cell, double pad, Action<long> each)
        {
            var lo = new int[3]; var hi = new int[3];
            for (int k = 0; k < 3; k++) { double a = p.P[p.T[t] * 3 + k], b = p.P[p.T[t + 1] * 3 + k], c = p.P[p.T[t + 2] * 3 + k]; lo[k] = (int)Math.Floor((Math.Min(a, Math.Min(b, c)) - pad) / cell); hi[k] = (int)Math.Floor((Math.Max(a, Math.Max(b, c)) + pad) / cell); }
            for (int x = lo[0]; x <= hi[0]; x++) for (int y = lo[1]; y <= hi[1]; y++) for (int z = lo[2]; z <= hi[2]; z++) each(Key(x, y, z));
        }

        static Piece Join(List<Piece> l)
        {
            Piece a = l[0]; if (l.Count == 1) return a; var P = new List<double>(); var N = new List<double>(); var UV = new List<double>(); var T = new List<int>();
            foreach (Piece q in l) { int at = P.Count / 3; P.AddRange(q.P); if (q.N != null) N.AddRange(q.N); if (q.UV != null) UV.AddRange(q.UV); T.AddRange(q.T.Select(v => v + at)); }
            return new Piece { Name = a.Name, Material = a.Material, Texture = a.Texture, Bone = a.Bone, Role = a.Role, Rigid = a.Rigid, Part = a.Part, Image = a.Image, OnSheet = a.OnSheet,
                P = P.ToArray(), N = a.N != null ? N.ToArray() : null, UV = a.UV != null ? UV.ToArray() : null, T = T.ToArray() };
        }
    }
}
