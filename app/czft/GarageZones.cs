// GarageZones.cs: the garage changes a part's finish by a number the part's vertices carry, the same number on every game
// car: 45 and 47 the mirrors, 5e the grille, 5f its details, 78 the badges, 0c the bright strips, 4a to 4d the door
// handles, 11 the exhaust's tips, 22 the mirrors' glass, 39 the cabin's bright trim. Here the model's own pieces are told by where they sit and what
// they look like, whatever their names, and take these numbers, so the garage's carbon, chrome and paint act on them.
// Only pieces of one plain colour are taken: a piece with a real picture on it keeps its picture.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Czft
{
    static class GarageZones
    {
        public enum Look { None, Paint, Chrome, Metal, Black }
        const int MirrorL = 0x45, MirrorR = 0x47, MirrorGlass = 0x22, Grille = 0x5e, GrilleDetail = 0x5f, Badge = 0x78, Strip = 0x0c, Tips = 0x11, Inner = 0x39, BumperF = 2, BumperR = 3;
        static readonly string[] Doors = { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r" };       // the handles' numbers from 4a on, in this order

        /// <summary>what the numbered parts of the car just made look like, for its records (Finish); a number that is not here is not on the car</summary>
        public static readonly Dictionary<int, Look> Looks = new Dictionary<int, Look>();

        // a finish of the garage: its group, the numbers it acts on, and its options by look
        class Group { public uint Key; public string Name; public int[] Numbers; }
        static readonly Group[] Groups = {
            new Group { Key = 0x0d18aab9, Name = "EXT_MIRRORS", Numbers = new[] { MirrorL, MirrorR } }, new Group { Key = 0x24ca341c, Name = "EXT_GRILL", Numbers = new[] { Grille } },
            new Group { Key = 0xd24d2e65, Name = "EXT_GRILL_DETAIL", Numbers = new[] { GrilleDetail } }, new Group { Key = 0x341c88ca, Name = "EXT_BADGE", Numbers = new[] { Badge } },
            new Group { Key = 0x2d2757fb, Name = "EXT_TRIM1", Numbers = new[] { Strip } }, new Group { Key = 0x35c7e31d, Name = "EXT_DOOR_HANDLE", Numbers = new[] { 0x4a, 0x4b, 0x4c, 0x4d } },
            new Group { Key = 0xa4148d12, Name = "ENG_EXH_TIPS", Numbers = new[] { Tips } }, new Group { Key = 0xf9391309, Name = "INT_TRIM1", Numbers = new[] { Inner } } };

        /// <summary>the finishes the car comes with, as its model has them: pairs of the garage's group and option</summary>
        public static List<uint[]> Finish()
        {
            var res = new List<uint[]>();
            foreach (int n in new[] { BumperF, BumperR })            // (painted ones: CarRecord.StylesWithBodyBumpers)
            {
                // (the garage has no black for bumpers: 0, the car says nothing of them and the panel table's black shows)
                Look l; if (Looks.TryGetValue(n, out l)) res.Add(new[] { n == BumperF ? 0x0c11ae5au : 0x18ec47fbu, l == Look.Black ? 0 : Gta5.Joaat(n == BumperF ? "CMN_RESPRAY_EXT_BUMPER_F_METAL_CHROME" : "CMN_RESPRAY_EXT_BUMPER_R_METAL_CHROME") });
            }
            foreach (Group g in Groups)
            {
                Look l = Look.None; foreach (int n in g.Numbers) if (l == Look.None) Looks.TryGetValue(n, out l);
                string end = l == Look.Paint ? "PAINT1" : l == Look.Chrome ? "METAL_CHROME" : l == Look.Metal ? "METAL_CHROME_SATIN" : l == Look.Black ? "PLASTIC_SHINY_BLACK" : null;
                if (g.Numbers[0] == Tips && l != Look.None) end = "METAL_CHROME";
                if (end != null) res.Add(new[] { g.Key, Gta5.Joaat("CMN_RESPRAY_" + g.Name + "_" + end) });
            }
            return res;
        }

        static Box3 BoxOf(Piece p) { var b = new Box3(); for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]); return b; }
        static double Mid(Box3 b, int a) { return (b.Lo[a] + b.Hi[a]) / 2; }
        static double Size(Box3 b, int a) { return b.Hi[a] - b.Lo[a]; }
        static double Out(Box3 b) { return Math.Max(-b.Lo[0], b.Hi[0]); }
        static bool OnDoor(Piece p) { return p.Rigid != null && p.Rigid.Contains("door_") || p.Role == "paintdoor"; }
        static bool Skin(Piece p) { return p.Role == "paint" || p.Role == "paintdoor"; }

        static double Area(Piece p)
        {
            double sum = 0;
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx; sum += Math.Sqrt(x * x + y * y + z * z) / 2;
            }
            return sum;
        }

        // the car's half width without what stands out of its doors, and its ends
        static void Extent(List<Piece> pieces, out double half, out double front, out double rear, out double low, out double high)
        {
            var body = pieces.Where(p => p.Tris > 0 && Skin(p)).ToList(); var box = new Box3(); var xs = new List<double>();
            foreach (Piece p in body) { Box3 b = BoxOf(p); box.Add(b); if (!OnDoor(p)) for (int i = 0; i < p.Verts; i += 3) xs.Add(Math.Abs(p.P[i * 3])); }
            if (xs.Count < 30) foreach (Piece p in body) for (int i = 0; i < p.Verts; i += 3) xs.Add(Math.Abs(p.P[i * 3]));
            xs.Sort(); half = xs.Count == 0 ? 1 : xs[(int)((xs.Count - 1) * 0.985)]; front = box.Count == 0 ? 0 : box.Hi[1]; rear = box.Count == 0 ? 0 : box.Lo[1]; low = box.Count == 0 ? 0 : box.Lo[2]; high = box.Count == 0 ? 0 : box.Hi[2];
        }

        static bool AtMirror(Box3 b, double half, double front, double low, double high)
        {
            return (b.Lo[0] > half - 0.30 || b.Hi[0] < -half + 0.30) && Out(b) > half + 0.04 && Size(b, 0) < 0.45 && Size(b, 1) < 0.55 && Size(b, 2) > 0.05 && Size(b, 2) < 0.55
                && Mid(b, 2) > low + 0.38 * (high - low) && b.Hi[1] < front - 0.5 && b.Hi[2] < high;
        }

        // a mirror by its name, wherever its maker put it: on old cars it stands far forward on the wing
        static bool NamedMirror(Piece p, Box3 b, double half, double front, double low, double high)
        {
            string n = p.Name ?? ""; return Regex2(n, "mirror") && !Regex2(n, "inner|inside|interior|cabin|rear.?view|centre|center|lamp|light|indicator") && Out(b) > 0.8 * half && b.Lo[0] * b.Hi[0] > 0 && Size(b, 0) < 0.45 && Size(b, 1) < 0.55 && Size(b, 2) < 0.55 && Mid(b, 2) > low + 0.35 * (high - low) && b.Hi[1] < front - 0.1;
        }

        static bool AtGrille(Box3 b, double half, double front, double low, double high, double wide = 0.82)
        {
            return b.Hi[1] > front - 0.40 && Size(b, 1) < 0.45 && b.Lo[0] > -wide * half && b.Hi[0] < wide * half && Mid(b, 2) > low + 0.15 * (high - low) && Mid(b, 2) < low + 0.62 * (high - low);
        }

        static bool AsHandle(Box3 b, Box3 door)
        {
            return Size(b, 1) > 0.10 && Size(b, 1) < 0.34 && Size(b, 2) > 0.012 && Size(b, 2) < 0.13 && Size(b, 0) < 0.13 && Mid(b, 2) > door.Lo[2] + 0.35 * Size(door, 2) && Mid(b, 2) < door.Lo[2] + 0.92 * Size(door, 2)
                && Mid(b, 1) < door.Lo[1] + 0.5 * Size(door, 1);
        }

        /// <summary>Mirrors and handles that are one piece with their door are made pieces of their own. Before the pieces get their numbers.</summary>
        public static void Split(List<Piece> pieces)
        {
            double half, front, rear, low, high; Extent(pieces, out half, out front, out rear, out low, out high);
            // the dark parts between the front lamps: often one piece with the rest of the car's black, and joined to it, so taken triangle by triangle
            double between = 0.82 * half; foreach (Piece p in pieces) if (p.Role == "lens" && p.Tris > 0) { Box3 l = BoxOf(p); if (l.Hi[1] > front - 0.6 && l.Lo[0] * l.Hi[0] > 0) { double x = Math.Min(Math.Abs(l.Lo[0]), Math.Abs(l.Hi[0])); if (x > 0.3 * half && Mid(l, 2) > low + 0.25 * (high - low)) between = Math.Min(between, x + 0.02); } }
            foreach (Piece p in pieces.ToList())
            {
                if (p.Role != "trim" || p.Tris < 24 || Regex(p, "bumper") || Regex2(p.Rigid, "bumper|bonnet|light")) continue; Box3 whole = BoxOf(p); if (whole.Hi[1] < front - 0.40 || Size(whole, 1) < 0.45) continue;
                Func<int, bool> at = t => { for (int c = 0; c < 3; c++) { int i = p.T[t + c] * 3; if (p.P[i + 1] < front - 0.40 || Math.Abs(p.P[i]) > between || p.P[i + 2] < low + 0.15 * (high - low) || p.P[i + 2] > low + 0.62 * (high - low)) return false; } return true; };
                Piece grille = SeatFit.Pick(p, at), rest = SeatFit.Pick(p, t => !at(t)); if (grille == null || rest == null) continue; pieces[pieces.IndexOf(p)] = rest; pieces.Add(grille);
            }
            foreach (Piece p in pieces.ToList())
            {
                if (p.Tris < 24 || !(Skin(p) || p.Role == "trim")) continue;
                Box3 whole = BoxOf(p); bool door = OnDoor(p), mixed = p.Role == "paint" && !door && !Regex(p, "bumper") && !Regex2(p.Rigid, "bumper|bonnet") && whole.Hi[1] > front - 0.40 && Size(whole, 1) > 0.45;          // mixed: a grille's bars may be one piece with the body
                if (AtMirror(whole, half, front, low, high) || !door && !mixed && Out(whole) < half + 0.04) continue;
                List<Box3> b; int[] of = PanelCut.Shells(p, out b); if (b.Count < 2 || b.Count > 20000) continue;
                var nose = b.Select(x => mixed && AtGrille(x, half, front, low, high, 0.75)).ToArray(); var takes = b.Select((x, i) => nose[i] || AtMirror(x, half, front, low, high) || door && AsHandle(x, whole)).ToArray();
                // of what has a handle's shape only the one that stands out most, and what lies on it: the rest is scraps of the door's own skin
                Func<int, bool> grip = i => takes[i] && !nose[i] && !AtMirror(b[i], half, front, low, high); int main = -1;
                for (int i = 0; i < b.Count; i++) if (grip(i) && Size(b[i], 0) > 0.012 && (main < 0 || Out(b[i]) > Out(b[main]))) main = i;
                for (int i = 0; i < b.Count; i++)
                    if (grip(i) && (main < 0 || Size(b[i], 0) < 0.012 || Out(b[i]) < Out(b[main]) - 0.03 || Mid(b[i], 1) < b[main].Lo[1] - 0.05 || Mid(b[i], 1) > b[main].Hi[1] + 0.05 || Mid(b[i], 2) < b[main].Lo[2] - 0.03 || Mid(b[i], 2) > b[main].Hi[2] + 0.03)) takes[i] = false;
                if (!takes.Any(x => x) || takes.All(x => x)) continue;
                Piece mine = SeatFit.Pick(p, t => takes[of[t / 3]]), rest = SeatFit.Pick(p, t => !takes[of[t / 3]]); int at = pieces.IndexOf(p); if (mine == null || rest == null) continue;
                pieces[at] = rest;
                // each thing apart: the two mirrors, or a mirror and a handle, may have been one piece
                foreach (int kind in new[] { 0, 1, 2, 3 }) { int want = kind; Piece q = SeatFit.Pick(p, t => { int s = of[t / 3]; return takes[s] && (nose[s] ? 3 : AtMirror(b[s], half, front, low, high) ? (Mid(b[s], 0) < 0 ? 0 : 1) : 2) == want; }); if (q != null) pieces.Add(q); }
            }
        }

        // What a piece looks like: its paint, or its picture's colour where the piece takes it from; None: a real picture, or a colour of its own.
        static Look LookOf(Piece p, Sheet sheet, HashSet<int> onSheet)
        {
            if (Skin(p)) return Look.Paint; if (p.Role == "trim" && Regex(p, "chrom") && !Regex(p, "black.?chrom")) return Look.Chrome;       // (its maker says so, whatever its picture reflects)
            if (p.Role != "trim" || sheet == null || sheet.Picture == null || p.Image < 0 || !onSheet.Contains(p.Image)) return Look.None;
            var c = new Piece { P = p.P, N = p.N, UV = p.UV, T = p.T, Image = p.Image, OnSheet = p.OnSheet }; sheet.Apply(c); Pic q = sheet.Picture; double n = 0, sum = 0, sq = 0, tint = 0;
            for (int t = 0; t + 2 < c.T.Length; t += 3)
            {
                int i = c.T[t] * 2, j = c.T[t + 1] * 2, k = c.T[t + 2] * 2; double ax = c.P[c.T[t + 1] * 3] - c.P[c.T[t] * 3], ay = c.P[c.T[t + 1] * 3 + 1] - c.P[c.T[t] * 3 + 1], az = c.P[c.T[t + 1] * 3 + 2] - c.P[c.T[t] * 3 + 2];
                double w = 1e-6 + ax * ax + ay * ay + az * az;
                foreach (double[] m in Spots)
                {
                    int x = Math.Max(0, Math.Min(q.W - 1, (int)((c.UV[i] * m[0] + c.UV[j] * m[1] + c.UV[k] * m[2]) * q.W))), y = Math.Max(0, Math.Min(q.H - 1, (int)((c.UV[i + 1] * m[0] + c.UV[j + 1] * m[1] + c.UV[k + 1] * m[2]) * q.H))), o = (y * q.W + x) * 4;
                    if (q.D[o + 3] < 128) return Look.None;          // see-through places: a mesh, or letters on a clear sheet
                    double r = q.D[o], g = q.D[o + 1], b = q.D[o + 2], v = (r + g + b) / 3; n += w; sum += v * w; sq += v * v * w; tint += (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) * w;
                }
            }
            if (n <= 0) return Look.None; double mean = sum / n, spread = Math.Sqrt(Math.Max(0, sq / n - mean * mean)); if (mean <= 75 && spread <= 32 && tint / n <= 22 && Regex(p, "black|plastic|rubber")) return Look.Black; if (spread > 16 || tint / n > 22) return Look.None;
            // a light plain colour is metal only when its maker calls it so: it may as well be white leather or plastic
            bool chrome = Regex(p, "chrom"), metal = chrome || Regex(p, "metal|steel|alumin|silver|nickel|mirror");
            return mean <= 62 && !chrome ? Look.Black : metal && mean >= 90 ? chrome || mean >= 210 ? Look.Chrome : Look.Metal : Look.None;
        }
        static readonly double[][] Spots = { new[] { 1 / 3.0, 1 / 3.0, 1 / 3.0 }, new[] { 0.8, 0.1, 0.1 }, new[] { 0.1, 0.8, 0.1 }, new[] { 0.1, 0.1, 0.8 } };

        // How far out the car reaches, by place on one of its faces: a piece at that depth is seen from outside, one behind it is not.
        class Face
        {
            const double Cell = 0.03; readonly int across, up, deep; readonly double sign; readonly Dictionary<long, double> at = new Dictionary<long, double>();
            public Face(int across, int up, int deep, double sign) { this.across = across; this.up = up; this.deep = deep; this.sign = sign; }
            static long Key(double u, double v) { return ((long)Math.Floor(u / Cell) + 4096) << 20 | (long)Math.Floor(v / Cell) + 4096; }
            public void Add(Piece p)
            {
                for (int t = 0; t + 2 < p.T.Length; t += 3)          // (points all over each triangle, closer than the cells are wide)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double far = 0;
                    foreach (int k in new[] { across, up }) far = Math.Max(far, Math.Max(Math.Abs(p.P[a + k] - p.P[b + k]), Math.Max(Math.Abs(p.P[b + k] - p.P[c + k]), Math.Abs(p.P[c + k] - p.P[a + k]))));
                    int n = Math.Max(1, Math.Min(100, (int)Math.Ceiling(far / (Cell * 0.7))));
                    for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++)
                    {
                        double x = i / (double)n, y = j / (double)n, z = 1 - x - y, d = (p.P[a + deep] * x + p.P[b + deep] * y + p.P[c + deep] * z) * sign; if (d < 0) continue;
                        long k = Key(p.P[a + across] * x + p.P[b + across] * y + p.P[c + across] * z, p.P[a + up] * x + p.P[b + up] * y + p.P[c + up] * z); double was; if (!at.TryGetValue(k, out was) || was < d) at[k] = d;
                    }
                }
            }
            /// <summary>the share of the piece's corners within `near` of the outermost thing there</summary>
            public double Seen(Piece p, double near)
            {
                int n = 0, yes = 0; for (int i = 0; i < p.Verts; i += Math.Max(1, p.Verts / 400)) { double d = p.P[i * 3 + deep] * sign, far; n++; if (at.TryGetValue(Key(p.P[i * 3 + across], p.P[i * 3 + up]), out far) && d > far - near) yes++; }
                return n == 0 ? 0 : yes / (double)n;
            }
        }

        /// <summary>the garage number of each piece that has one; bone: what each piece is drawn on, by its place in the list</summary>
        public static Dictionary<Piece, int> Of(List<Piece> pieces, string[] bone, Sheet sheet, HashSet<int> onSheet, List<string> notes)
        {
            var res = new Dictionary<Piece, int>(); Looks.Clear(); double half, front, rear, low, high; Extent(pieces, out half, out front, out rear, out low, out high); if (front - rear < 1) return res;
            var box = new Dictionary<Piece, Box3>(); var on = new Dictionary<Piece, string>(); var door = new Dictionary<string, Box3>(); var lamps = new List<Box3>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece p = pieces[i]; if (p.Tris == 0) continue; Box3 b = box[p] = BoxOf(p); on[p] = bone[i] ?? "";
                if (Skin(p) && on[p].StartsWith("door_") && !AtMirror(b, half, front, low, high)) { Box3 d; if (!door.TryGetValue(on[p], out d)) door[on[p]] = d = new Box3(); d.Add(b); }
                if ((p.Role == "lens" || p.Role == "lightinner" || p.Role == "emissive") && on[p].Contains("light")) lamps.Add(b);
            }
            var looks = new Dictionary<Piece, Look>(); foreach (Piece p in box.Keys) looks[p] = LookOf(p, sheet, onSheet);
            Action<Piece, int> give = (p, n) => { res[p] = n; };

            // the mirrors: their shell (paint before chrome before the rest), and the glass, a flat bright piece that looks back
            var side = new[] { new List<Piece>(), new List<Piece>() }; foreach (Piece p in box.Keys) if ((AtMirror(box[p], half, front, low, high) || NamedMirror(p, box[p], half, front, low, high)) && (on[p].StartsWith("door_") || on[p].StartsWith("mirror") || on[p] == "bodyshell" || on[p] == "chassis" || on[p].StartsWith("wing_"))) side[Mid(box[p], 0) < 0 ? 0 : 1].Add(p);
            Look shell = Look.None; foreach (Look l in new[] { Look.Paint, Look.Chrome, Look.Metal, Look.Black }) if (shell == Look.None && side.Any(s => s.Where(p => looks[p] == l).Sum(p => Area(p)) > 0.015)) shell = l;
            int mirrors = 0, glass = 0;
            for (int s = 0; s < 2; s++)
                foreach (Piece p in side[s])
                {
                    if (LooksBack(p) && (looks[p] == Look.Chrome || (p.Name ?? "").IndexOf("mirror", StringComparison.OrdinalIgnoreCase) >= 0 && looks[p] != Look.None && looks[p] != Look.Paint)) { give(p, MirrorGlass); glass++; }
                    else if (shell != Look.None && looks[p] == shell) { give(p, s == 0 ? MirrorL : MirrorR); mirrors++; }
                }
            if (mirrors > 0) Looks[MirrorL] = Looks[MirrorR] = shell;

            // the door handles: the larger look of what has a handle's shape at the outside of each door
            var left = new Face(1, 2, 0, -1); var right = new Face(1, 2, 0, 1); var ahead = new Face(0, 2, 1, 1); var behind = new Face(0, 2, 1, -1); double middle = (front + rear) / 2;
            foreach (Piece p in box.Keys) if (p.Role != "wheel" && p.Role != "drop" && p.Role != "decal") { if (!side[0].Contains(p) && !side[1].Contains(p)) { left.Add(p); right.Add(p); } ahead.Add(p); behind.Add(p); }
            Func<Piece, bool> outside = p => { Box3 b = box[p]; double x = Mid(b, 0); return (b.Lo[0] < -0.8 * half && b.Hi[0] > 0.8 * half ? left.Seen(p, 0.05) + right.Seen(p, 0.05) : (x < 0 ? left : right).Seen(p, 0.05)) > 0.5; };      // (both sides' in one piece: each half on its own)
            var grips = new Dictionary<Piece, int>(); Look grip = Look.None;
            for (int d = 0; d < Doors.Length; d++) { Box3 of; if (door.TryGetValue(Doors[d], out of)) foreach (Piece p in box.Keys) if (on[p] == Doors[d] && looks[p] != Look.None && !res.ContainsKey(p) && AsHandle(box[p], of) && outside(p)) grips[p] = 0x4a + d; }
            double most = 0; foreach (Look l in new[] { Look.Paint, Look.Chrome, Look.Metal, Look.Black }) { double a = grips.Keys.Where(p => looks[p] == l).Sum(p => Area(p)); if (a > most * 1.2) { most = a; grip = l; } }
            int handles = 0; foreach (var kv in grips) if (looks[kv.Key] == grip) { give(kv.Key, kv.Value); Looks[kv.Value] = grip; handles++; }

            // the front: the grille, dark, and its bright bars; the badges; the bright strips; the exhaust's own tips
            Func<Piece, bool> inLamp = p => { Box3 b = box[p]; return lamps.Any(l => Mid(b, 0) > l.Lo[0] - 0.02 && Mid(b, 0) < l.Hi[0] + 0.02 && Mid(b, 1) > l.Lo[1] - 0.06 && Mid(b, 1) < l.Hi[1] + 0.06 && Mid(b, 2) > l.Lo[2] - 0.02 && Mid(b, 2) < l.Hi[2] + 0.02 && Size(b, 0) < Size(l, 0) + 0.1 && Size(b, 2) < Size(l, 2) + 0.1); };
            // the frame of the windscreen or of the rear window leans, and is at none of the car's sides or ends: as wide as the glass, about as high, and nothing over it
            Func<Piece, Box3, bool> aroundGlass = (p, b) => Size(b, 0) > 1.1 * half && Size(b, 2) > 0.18 * (high - low) && Mid(b, 2) > low + 0.5 * (high - low) && Math.Max(ahead.Seen(p, 0.10), behind.Seen(p, 0.10)) > 0.35 && !Regex2(p.Name, "wiper");
            var dark = new List<Piece>(); var bright = new List<Piece>(); int badges = 0, strips = 0, tips = 0, inner = 0;
            // the bumpers that are not painted: chrome or black as a whole, by what most of each is
            string bumped = "";
            foreach (bool ahead_ in new[] { true, false })
            {
                var of = box.Keys.Where(p => !res.ContainsKey(p) && (p.Role == "trim" || Skin(p)) && looks[p] != Look.None && (on[p] == (ahead_ ? "bumper_f" : "bumper_r") || Regex2(p.Name, "bumper") && Mid(box[p], 1) > middle == ahead_)).ToList();
                double paint = of.Where(p => looks[p] == Look.Paint).Sum(p => Area(p)), chrome = of.Where(p => looks[p] == Look.Chrome || looks[p] == Look.Metal).Sum(p => Area(p)), black = of.Where(p => looks[p] == Look.Black).Sum(p => Area(p));
                Look l = chrome > 0.12 && chrome > paint && chrome > 0.5 * black ? Look.Chrome : black > 0.2 && black > 4 * (paint + chrome) ? Look.Black : Look.None; if (l == Look.None) continue;
                if (l == Look.Black) { bumped += (ahead_ ? " front " : " rear ") + "black, as the model has it"; continue; }     // (no black among the garage's finishes: with the number the game picks one itself, chrome as a rule)
                int n = ahead_ ? BumperF : BumperR; Looks[n] = l; bumped += (ahead_ ? " front " : " rear ") + l;
                foreach (Piece p in of) if (looks[p] == l || l == Look.Chrome && looks[p] == Look.Metal) give(p, n);
            }
            foreach (Piece p in box.Keys)
            {
                Look l = looks[p]; Box3 b = box[p]; if (res.ContainsKey(p) || p.Role != "trim" || l == Look.None || l == Look.Paint || inLamp(p) && !Regex2(p.Name, "trim|ring|bezel|frame|surround")) continue; string at = on[p]; bool shine = l == Look.Chrome || l == Look.Metal;
                bool cabin = at == "interior" || at.StartsWith("seat") || at.StartsWith("steering") || at.StartsWith("shifter") || Within(b, half, door) && !outside(p);
                if (cabin) { if (shine) { give(p, Inner); if (!Looks.ContainsKey(Inner) || l == Look.Chrome) Looks[Inner] = l; inner++; } continue; }
                bool nose = b.Hi[1] > front - 0.40 && ahead.Seen(p, 0.10) > 0.35, tail = b.Lo[1] < rear + 0.40 && behind.Seen(p, 0.05) > 0.5;
                if (shine && Regex2(p.Name, "badge|emblem|logo") || shine && (nose || tail) && !Regex(p, "bumper|grill|lamp|light") && Size(b, 0) < 0.40 && Size(b, 2) < 0.20 && Size(b, 1) < 0.10 && Mid(b, 2) > low + 0.25 * (high - low) && (tail || Math.Abs(Mid(b, 0)) < 0.10)) { give(p, Badge); if (!Looks.ContainsKey(Badge) || l == Look.Chrome) Looks[Badge] = l; badges++; }
                else if ((nose || !shine && b.Hi[1] > front - 0.40 && ahead.Seen(p, 0.10) > 0.1) && at != "bumper_f" && !Regex(p, "bumper") && AtGrille(b, half, front, low, high)) (shine ? bright : dark).Add(p);
                else if (shine && Regex(p, "exhaust|tailpipe|muffler") && b.Lo[1] < rear + 0.6) { give(p, Tips); Looks[Tips] = l; tips++; }
                else if (shine && (nose || tail || outside(p) || aroundGlass(p, b)) && Mid(b, 2) > low) { give(p, Strip); if (!Looks.ContainsKey(Strip) || l == Look.Chrome) Looks[Strip] = l; strips++; }
            }
            bool two = dark.Sum(p => Area(p)) > 0.01;          // (a grille of bright bars alone is the grille itself)
            if (two && bright.Count == 0)         // bars in the body's colour before a dark grille
                foreach (Piece p in box.Keys)
                    if (Skin(p) && on[p] == "bodyshell" && !res.ContainsKey(p) && AtGrille(box[p], half, front, low, high, 0.92) && Size(box[p], 0) > 0.6 * half && ahead.Seen(p, 0.10) > 0.35 && dark.Any(d => Mid(box[d], 2) > box[p].Lo[2] && Mid(box[d], 2) < box[p].Hi[2])) bright.Add(p);
            foreach (Piece p in dark) if (two) give(p, Grille); if (two) Looks[Grille] = Look.Black;
            foreach (Piece p in bright) { int n = two ? GrilleDetail : Grille; if (two && looks[p] == Look.Paint) continue; give(p, n);       // (painted bars are the body's skin: under this number they came out silver)
                if (!Looks.ContainsKey(n) || looks[p] == Look.Chrome) Looks[n] = looks[p]; }
            notes.Add(string.Format("the garage's finishes: mirrors {0} ({1}; {2} with a mirror's glass), handles {3} ({4}), grille {5} and {6} bright, badges {7}, bright strips {8}, exhaust tips {9}, the cabin's trim {10}, bumpers{11}", mirrors, shell, glass, handles, grip, two ? dark.Count : 0, bright.Count, badges, strips, tips, inner, bumped == "" ? " painted" : bumped));
            return res;
        }

        // between the doors, and no further forward or back than they reach by much: the cabin
        static bool Within(Box3 b, double half, Dictionary<string, Box3> door)
        {
            if (door.Count == 0) return false; double lo = door.Values.Min(d => d.Lo[1]), hi = door.Values.Max(d => d.Hi[1]), floor = door.Values.Min(d => d.Lo[2]);
            return b.Lo[1] > lo - 0.3 && b.Hi[1] < hi && b.Lo[2] > floor && Out(b) < 0.9 * half;
        }

        static bool Regex2(string s, string what) { return System.Text.RegularExpressions.Regex.IsMatch(s ?? "", what, System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
        static bool Regex(Piece p, string what) { return System.Text.RegularExpressions.Regex.IsMatch(((p.Name ?? "") + " " + (p.Material ?? "") + " " + (p.Texture ?? "")).Replace("vehicle_mesh", ""), what, System.Text.RegularExpressions.RegexOptions.IgnoreCase); }

        // the piece is a flat face turned to the rear
        static bool LooksBack(Piece p)
        {
            double sum = 0, back = 0;
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z); sum += l; back -= y;
            }
            return sum > 0 && back / sum > 0.75;
        }
    }
}
