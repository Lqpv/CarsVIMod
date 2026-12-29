// Roles.cs: what each piece of a model is (paint, trim, glass ...), where its wheels are, and which way it faces.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    // The model's measures, in its own units.
    class Measures
    {
        public double Wheelbase, Track, Radius;
        public double TrackFront, TrackRear;
        public double SeatY = double.NaN;           // the front seats' place along the car, when the file tells
        public double SeatZ = double.NaN;           // and their height
        public double[] FrontAxle, RearAxle;        // the middle of each axle
        public bool FrontLow;                       // the front is at the low y end
        public int Doors;
    }

    static class Roles
    {
        const string Sep = @"(?:^|[^a-z])", End = @"(?:[^a-z]|$)";
        const string WWheel = @"tire|tyre|reifen|pneu|wheel|" + Sep + @"rims?" + End + @"|caliper|rotor|brake_?disc|hubcap|lugnut|lug_nut";
        const string WInterior = Sep + @"(?:int|in|inner|inside|interior)" + End + @"|interior|leather|alcantara|dash|steer|pedal|floor|carpet|headlin|roofline|roof_lin|"
                               + @"console|gear|shifter|speaker|stitch|vent|cluster|gauge|seatbelt|sunvisor|visor|airbag|glovebox|" + Sep + "mat" + End;
        // (and the same words as Arabic designers write them in Latin letters)
        const string WSeat = @"seat|" + Sep + "(?:mrat+e?b|marat+[ie]b|kursi|karasi|krasi)" + End;
        const string WGlass = @"glass|window|windscreen|windshield|" + Sep + "(?:glas|g[ie]?zaz|q[ie]?zaz|zu?jaj)" + End;
        const string WLight = @"light|lamp|head_?l|tail_?l|indicator|blinker|signal|fog|lens|led" + End + @"|drl|" + Sep + "(?:noor|nour|anwar|kash+af(?:at)?|[ie]?s[6t]a?bat?|lamba[ht]?|isharat?)" + End;
        const string WLens = @"lens|frost|clear|cover";
        const string WGlow = @"glow|emissive|emit|illum|neon";
        const string WPaint = @"paint|body_?col|carp(?:aint)?_?0?$|exterior_?col|" + Sep + "body" + End;
        const string WPlate = @"licen|" + Sep + "plate" + End;
        const string WSkipDoor = @"moon|sun|roof|glove|fuel|gas_?cap|charge|port";

        static bool Has(string text, string words) { return Regex.IsMatch(text, words); }

        // By the words in a piece's names (models that are not from a game).
        public static string OfNames(string objName, string matName)
        {
            string o = objName.ToLowerInvariant(), m = matName.ToLowerInvariant(), both = o + " " + m;
            if (Has(both, WWheel) && !Has(both, "steer")) return "wheel";
            if (Has(both, WPlate)) return "drop";
            bool isDoor = Has(o, "door") && !Has(o, WSkipDoor);
            if (Has(m, WGlass) || (Has(o, WGlass) && !Has(m, WPaint)))
                return Has(both, WLight) && !Has(m, "window|windscreen|windshield") ? "lens" : "glass";
            if (Has(m, WLight) && Has(m, WLens)) return "lens";
            if (Has(both, WGlow)) return "emissive";
            if (Has(m, WSeat) || (Has(o, WSeat) && !Has(m, WPaint))) return "seats";
            if (Has(m, WInterior) || (Has(o, WInterior) && !Has(m, WPaint))) return isDoor ? "doorinner" : "interior";
            if (Has(m, WPaint)) return isDoor || RigidOfName(objName) != null ? "paintdoor" : "paint";
            if (Has(o, WLight) || Has(m, WLight) || Has(m, "reflector|chrome_?light")) return "lightinner";
            return "trim";
        }

        public static string RigidOfName(string objName)
        {
            string o = objName.ToLowerInvariant();
            if (Has(o, "boot|trunk|tailgate|hatch")) return "boot";
            if (Has(o, "hood|bonnet")) return "bonnet";
            if (Has(o, "door") && !Has(o, WSkipDoor)) return "door";
            // the game's own names for what hangs on a door: its pane, its handle, its mirror
            if (Has(o, @"^(?:window_[lr][fr]|handle_[dp]side_[fr]|mirror(?:glass)?_[lr])(?:$|[^a-z])")) return "door";
            return null;
        }

        // What draws with the window's shader but has a picture with nothing see-through in it (a black frame, a grille over the
        // pane, a bonnet's liner) is plastic, not glass; a bone's only pane stays glass whatever its picture says.
        static void SolidGlass(CarModel m)
        {
            var solid = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Func<Piece, bool> isSolid = p =>
            {
                string t = p.Texture ?? ""; bool s; Func<Pic> get; if (m.Pictures == null || t == "" || !m.Pictures.TryGetValue(t, out get)) return false;
                if (!solid.TryGetValue(t, out s))
                {
                    Pic q = null; try { q = get(); } catch (Exception) { } long a = 0; if (q != null) for (int i = 3; i < q.D.Length; i += 4) a += q.D[i];
                    solid[t] = s = q != null && a >= 250L * q.W * q.H;
                }
                return s;
            };
            var glass = m.Pieces.Where(p => p.Role == "glass").ToList(); var clear = new HashSet<string>(glass.Where(p => !isSolid(p)).Select(p => p.Bone ?? ""));
            foreach (Piece p in glass) if (isSolid(p) && (clear.Contains(p.Bone ?? "") || !Has(p.Bone ?? "", "window|windscreen|bodyshell|chassis|door|boot"))) p.Role = "trim";
        }

        const string InteriorShader = "interior|cloth|dash";

        // A Grand Theft Auto V piece: by its shader, its bone and its texture's colour.
        static string OfGta5(Piece p, CarModel m, HashSet<Piece> inside)
        {
            string sh = p.Material, bone = p.Bone ?? "", tex = (p.Texture ?? "").ToLowerInvariant();
            if (Regex.IsMatch(bone, @"^(wheel|wheelmesh|hub)_|_l[1-9]$|_ng$|lowlod|dummy")) return "wheel";
            if (Regex.IsMatch(bone, @"^(suspension|transmission)_")) return "drop";       // the game car keeps its own running gear
            if (Has(sh, "badges|decal") && Regex.IsMatch(tex, @"^(clear_?)?glass") && Regex.IsMatch((p.Name ?? "") + bone, "glass|light")) return "glass";      // (a lamp's clear cover drawn with the badges' shader)
            if (Has(sh, "badges|decal")) return "decal";          // logos and lettering laid over the body: kept when the game car can draw them (Engine.cs)
            if (Has(sh, "licenseplate|blurredrotor|nowater|track")) return "drop";
            bool door = p.Rigid != null;
            if (sh.StartsWith("vehicle_tire")) return "trim";
            if (Has(sh, "vehglass|^glass")) return Has(bone, "light|indicator") || Has(tex, "light") ? "lens" : "glass";
            if (Has(sh, "lightsemissive|^emissive|emissive_"))
            {
                // (a glowing gauge or screen in the cabin is cabin, not a lamp)
                // (drawn with its own picture, never with the upholstery: the garage's upholstery changed the dials)
                if (bone == "dials" || Regex.IsMatch(tex, @"dial|spe+do|gauge|dash|radio|clock|screen")) return "trim";
                if (bone == "steeringwheel") return "interior";
                return "lightinner";
            }
            if (sh.StartsWith("vehicle_paint") || sh == "vehicle_shuts")
            {
                double[] c;
                bool textured = !Regex.IsMatch(sh, @"paint[12](_|$)") && sh != "vehicle_shuts";
                if (textured && m.Textures != null && m.Textures.TryGetValue(p.Texture ?? "", out c) && 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2] < 0.22) return "trim";
                // (a door's skin goes with the game car's doors; the bonnet's and the boot's with the body, where the game
                // car has its own: a patterned paint job is not drawn on a boot that sits in the doors' part)
                return door && p.Rigid.Contains("door") ? "paintdoor" : "paint";
            }
            // (a bumper the model names by its bone is the car's bumper, plastic or painted: the garage paints it and
            // changes its material as a game car's)
            if (Regex.IsMatch(bone, @"^bumper_[fr]$") && p.Verts >= 300 && !Has(sh, "mesh|chrome|interior")) return "paint";
            if (Has(sh, InteriorShader))
            {
                if (bone.StartsWith("seat_")) return "seats";
                if (bone == "dials") return "trim";
                if (bone == "steeringwheel") return "interior";
                return inside == null || inside.Contains(p) ? (door ? "doorinner" : "interior") : "trim";
            }
            return "trim";
        }

        // What is upholstered (and follows the garage's upholstery) is the leather: the seats, the doors' cards, the
        // cabin's padded panels. Many converted cars draw their leather with a plain shader and keep the interior
        // shader for speakers, vents and gauges: by the shader alone the upholstery went on the speakers and the
        // dials, and the seats kept their picture. When the model's pictures name its leather, those names decide.
        const string WLeather = @"leather|seat(?!_?belt)|kozh|koja|alcantara|cloth|fabric|velour|suede|nappa|upholst|obivk|leder|cuir|salon";
        const string WHard = @"speaker|dynam|audio|grill|vent|dial|gauge|spe+do|radio|clock|screen|button|knob|plast|carbon|wood|chrome|metal|alum|steel|rubber|carpet|floor|belt";
        static void LeatherByName(CarModel m)
        {
            Func<Piece, bool> open = p => (p.Role == "trim" || p.Role == "interior" || p.Role == "doorinner" || p.Role == "seats")
                && (p.Bone ?? "") != "steeringwheel" && (p.Bone ?? "") != "dials" && !p.Material.StartsWith("vehicle_tire");
            Func<Piece, bool> soft = p => { string t = (p.Texture ?? "").ToLowerInvariant(); return Has(t, WLeather) && !Has(t, WHard); };
            if (!m.Pieces.Any(p => open(p) && soft(p) && p.Verts >= 200)) return;
            foreach (var p in m.Pieces)
            {
                if (!open(p)) continue;
                string bone = p.Bone ?? "", t = (p.Texture ?? "").ToLowerInvariant();
                // (a rack, a bar or a side step drawn with a picture named after leather stands outside the cabin all the same)
                if (p.Name.EndsWith(".out", StringComparison.Ordinal)) p.Role = "trim";
                else if (soft(p)) p.Role = bone.StartsWith("seat_") || Has(t, "seat") ? "seats" : p.Rigid != null && p.Rigid.Contains("door") ? "doorinner" : "interior";
                else if (!bone.StartsWith("seat_")) p.Role = "trim";
            }
        }

        struct Key3 : IEquatable<Key3>
        {
            public int X, Y, Z;
            public bool Equals(Key3 o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public override int GetHashCode() { return unchecked(X * 73856093 ^ Y * 19349663 ^ Z * 83492791); }
        }

        static int Root(int[] up, int i)
        {
            while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; }
            return i;
        }

        // Converted cars often use the interior shader for outside things too (bumpers, racks, bars). So every piece
        // with that shader is taken apart into its separate shells, and a shell counts as inside the cabin when the
        // body and the glass are around it (seen along at least four of the six axis directions). Returns the pieces
        // that are inside, or null when the car has no body or glass to judge by.
        static HashSet<Piece> SplitInside(CarModel m)
        {
            var occ = new List<double>();
            foreach (var p in m.Pieces)
            {
                string sh = p.Material;
                if (!(sh.StartsWith("vehicle_paint") || sh == "vehicle_shuts" || Has(sh, "vehglass|^glass"))) continue;
                for (int t = 0; t < p.T.Length; t++) { int v = p.T[t]; occ.Add(p.P[v * 3]); occ.Add(p.P[v * 3 + 1]); occ.Add(p.P[v * 3 + 2]); }
            }
            int nt = occ.Count / 9;
            if (nt < 200) return null;
            double[] O = occ.ToArray();
            var lo = new double[nt * 3]; var hi = new double[nt * 3];
            for (int t = 0; t < nt; t++)
                for (int a = 0; a < 3; a++)
                {
                    double x = O[t * 9 + a], y = O[t * 9 + 3 + a], z = O[t * 9 + 6 + a];
                    lo[t * 3 + a] = Math.Min(x, Math.Min(y, z)); hi[t * 3 + a] = Math.Max(x, Math.Max(y, z));
                }
            var inside = new HashSet<Piece>();
            var res = new List<Piece>();
            var hit = new bool[6];
            foreach (var p in m.Pieces)
            {
                string bone = p.Bone ?? "";
                if (!Has(p.Material, InteriorShader) || bone.StartsWith("seat_") || bone == "steeringwheel" || bone == "dials" || p.Tris == 0) { res.Add(p); continue; }
                // shells: vertices at one place are one, triangles join their corners
                int nv = p.Verts;
                var up = new int[nv];
                var at = new Dictionary<Key3, int>();
                for (int i = 0; i < nv; i++)
                {
                    var k = new Key3 { X = (int)Math.Round(p.P[i * 3] * 10000), Y = (int)Math.Round(p.P[i * 3 + 1] * 10000), Z = (int)Math.Round(p.P[i * 3 + 2] * 10000) };
                    int w;
                    if (at.TryGetValue(k, out w)) up[i] = w; else { at[k] = i; up[i] = i; }
                }
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = Root(up, p.T[t]), b = Root(up, p.T[t + 1]), c = Root(up, p.T[t + 2]);
                    if (b != a) up[b] = a;
                    c = Root(up, c);
                    if (c != a) up[c] = a;
                }
                var members = new Dictionary<int, List<int>>();
                for (int i = 0; i < nv; i++)
                {
                    int r = Root(up, i);
                    List<int> l;
                    if (!members.TryGetValue(r, out l)) members[r] = l = new List<int>();
                    l.Add(i);
                }
                var shellIn = new Dictionary<int, bool>();
                foreach (var kv in members)
                {
                    var l = kv.Value;
                    int samples = Math.Min(6, l.Count), good = 0;
                    for (int sIdx = 0; sIdx < samples; sIdx++)
                    {
                        int v = l[(int)((long)sIdx * l.Count / samples)];
                        double x = p.P[v * 3], y = p.P[v * 3 + 1], z = p.P[v * 3 + 2];
                        Array.Clear(hit, 0, 6);
                        for (int t = 0; t < nt; t++)
                        {
                            bool ix = x >= lo[t * 3] && x <= hi[t * 3], iy = y >= lo[t * 3 + 1] && y <= hi[t * 3 + 1], iz = z >= lo[t * 3 + 2] && z <= hi[t * 3 + 2];
                            if (iy && iz) Along(O, t, 0, x, y, z, hit);
                            if (ix && iz) Along(O, t, 1, x, y, z, hit);
                            if (ix && iy) Along(O, t, 2, x, y, z, hit);
                        }
                        int n = 0;
                        for (int i = 0; i < 6; i++) if (hit[i]) n++;
                        if (n >= 4) good++;
                    }
                    shellIn[kv.Key] = good * 2 > samples;
                }
                // two pieces again: the shells inside, the shells outside
                for (int side = 0; side < 2; side++)
                {
                    bool want = side == 0;
                    var map = new Dictionary<int, int>(); var P = new List<double>(); var N = p.N != null ? new List<double>() : null; var T = new List<int>();
                    var UV = p.UV != null ? new List<double>() : null;
                    for (int t = 0; t + 2 < p.T.Length; t += 3)
                    {
                        if (shellIn[Root(up, p.T[t])] != want) continue;
                        for (int k = 0; k < 3; k++)
                        {
                            int v = p.T[t + k], ni;
                            if (!map.TryGetValue(v, out ni))
                            {
                                ni = map.Count; map[v] = ni;
                                P.Add(p.P[v * 3]); P.Add(p.P[v * 3 + 1]); P.Add(p.P[v * 3 + 2]);
                                if (N != null) { N.Add(p.N[v * 3]); N.Add(p.N[v * 3 + 1]); N.Add(p.N[v * 3 + 2]); }
                                if (UV != null) { UV.Add(p.UV[v * 2]); UV.Add(p.UV[v * 2 + 1]); }
                            }
                            T.Add(ni);
                        }
                    }
                    if (T.Count == 0) continue;
                    var q = new Piece { Name = p.Name + (want ? "" : ".out"), Material = p.Material, Texture = p.Texture, Bone = p.Bone, Rigid = p.Rigid,
                                        P = P.ToArray(), N = N != null ? N.ToArray() : null, UV = UV != null ? UV.ToArray() : null, Image = p.Image, T = T.ToArray() };
                    res.Add(q);
                    if (want) inside.Add(q);
                }
            }
            m.Pieces.Clear();
            m.Pieces.AddRange(res);
            return inside;
        }

        // Does the line through the point along one axis cross triangle t, and on which side of the point?
        static void Along(double[] O, int t, int a, double x, double y, double z, bool[] hit)
        {
            int u = (a + 1) % 3, v = (a + 2) % 3, o = t * 9;
            double pu = u == 0 ? x : u == 1 ? y : z, pv = v == 0 ? x : v == 1 ? y : z, pa = a == 0 ? x : a == 1 ? y : z;
            double ax = O[o + u], ay = O[o + v], bx = O[o + 3 + u], by = O[o + 3 + v], cx = O[o + 6 + u], cy = O[o + 6 + v];
            double area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (area > -1e-12 && area < 1e-12) return;
            double w0 = ((bx - pu) * (cy - pv) - (by - pv) * (cx - pu)) / area;
            double w1 = ((cx - pu) * (ay - pv) - (cy - pv) * (ax - pu)) / area;
            double w2 = 1 - w0 - w1;
            if (w0 < 0 || w1 < 0 || w2 < 0) return;
            double h = w0 * O[o + a] + w1 * O[o + 3 + a] + w2 * O[o + 6 + a];
            if (h > pa + 0.002) hit[a * 2] = true;
            else if (h < pa - 0.002) hit[a * 2 + 1] = true;
        }

        // Four wheel centres and the tyre radius, from the tyre pieces (models that do not tell).
        static bool FindWheels(CarModel m, out double[][] centres, out double radius, out int longAxis)
        {
            centres = null; radius = 0; longAxis = 1;
            List<Piece> hit = null;
            foreach (string words in new[] { "tire|tyre|reifen|pneu", "wheel|" + Sep + "rims?" + End })
            {
                hit = m.Pieces.Where(p => { string n = (p.Name + " " + p.Material).ToLowerInvariant(); return Has(n, words) && !Has(n, "steer|spare"); }).ToList();
                if (hit.Sum(p => p.Verts) >= 32) break;
                hit = null;
            }
            if (hit == null) return false;
            var lo = new[] { 1e30, 1e30, 1e30 }; var hi = new[] { -1e30, -1e30, -1e30 };
            foreach (var p in hit)
                for (int i = 0; i < p.P.Length; i++) { int a = i % 3; lo[a] = Math.Min(lo[a], p.P[i]); hi[a] = Math.Max(hi[a], p.P[i]); }
            longAxis = hi[0] - lo[0] > hi[1] - lo[1] ? 0 : 1;
            double cx = (lo[0] + hi[0]) / 2, cy = (lo[1] + hi[1]) / 2;
            var gl = new double[4][]; var gh = new double[4][];
            foreach (var p in hit)
                for (int i = 0; i < p.Verts; i++)
                {
                    int g = (p.P[i * 3] > cx ? 1 : 0) + (p.P[i * 3 + 1] > cy ? 2 : 0);
                    if (gl[g] == null) { gl[g] = new[] { 1e30, 1e30, 1e30 }; gh[g] = new[] { -1e30, -1e30, -1e30 }; }
                    for (int a = 0; a < 3; a++) { gl[g][a] = Math.Min(gl[g][a], p.P[i * 3 + a]); gh[g][a] = Math.Max(gh[g][a], p.P[i * 3 + a]); }
                }
            if (gl.Any(g => g == null)) return false;
            centres = new double[4][];
            for (int g = 0; g < 4; g++)
            {
                centres[g] = new[] { (gl[g][0] + gh[g][0]) / 2, (gl[g][1] + gh[g][1]) / 2, (gl[g][2] + gh[g][2]) / 2 };
                radius = Math.Max(radius, (gh[g][2] - gl[g][2]) / 2);
            }
            return true;
        }

        // Gives every piece its role, turns the model so its length runs along Y, and measures it.
        public static Measures Study(CarModel m)
        {
            var res = new Measures();
            if (m.Kind == "gta5" && m.Wheels != null)
            {
                double[] lf = m.Wheels[0], rf = m.Wheels[1], lr = m.Wheels[2], rr = m.Wheels[3];
                res.FrontAxle = new[] { (lf[0] + rf[0]) / 2, (lf[1] + rf[1]) / 2, (lf[2] + rf[2]) / 2 };
                res.RearAxle = new[] { (lr[0] + rr[0]) / 2, (lr[1] + rr[1]) / 2, (lr[2] + rr[2]) / 2 };
                res.Wheelbase = Math.Abs(res.FrontAxle[1] - res.RearAxle[1]);
                res.Track = Math.Abs(rf[0] - lf[0]);
                res.TrackFront = res.Track; res.TrackRear = Math.Abs(rr[0] - lr[0]);
                double[] seat;
                if (m.Bones != null && m.Bones.TryGetValue("seat_dside_f", out seat)) { res.SeatY = seat[1]; res.SeatZ = seat[2]; }
                res.Radius = m.Radius;
                res.FrontLow = res.FrontAxle[1] < res.RearAxle[1];
                res.Doors = m.Doors;
                if (res.Wheelbase < 0.5) throw new Failure(Two.T("عظام العجلات في ملف قراند 5 مو في مكانها (قاعدة العجلات صفر)", "The wheel bones in the GTA V file are not in place (wheelbase is zero)"));
                HashSet<Piece> inside = SplitInside(m);
                foreach (var p in m.Pieces) p.Role = OfGta5(p, m, inside);
                LeatherByName(m); SolidGlass(m);
                return res;
            }
            foreach (var p in m.Pieces)
            {
                p.Role = OfNames(p.Name, p.Material);
                // (a window's frame, seal or strip goes by the window's name, and is plastic, rubber or chrome all the same)
                if (p.Role == "glass" && !Has(p.Material.ToLowerInvariant(), WGlass) && (p.Solid || Has(p.Material.ToLowerInvariant(), "plast|chrom|rubber|metal|black|trim|gum|alu"))) p.Role = "trim";
                p.Rigid = RigidOfName(p.Name);
            }
            double[][] cs; double radius; int longAxis;
            bool found = FindWheels(m, out cs, out radius, out longAxis);
            if (found)
            {
                // wheels that do not sit on one level: the file is Z up, not Y up
                double zs = cs.Max(c => c[2]) - cs.Min(c => c[2]), span = Math.Max(cs.Max(c => c[0]) - cs.Min(c => c[0]), cs.Max(c => c[1]) - cs.Min(c => c[1]));
                if (zs > 0.3 * span) found = false;
            }
            if (!found && m.Kind == "obj")
            {
                m.Transform(new double[] { 1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0 });       // back to the file's own axes
                found = FindWheels(m, out cs, out radius, out longAxis);
            }
            if (!found) throw new Failure(Two.T("ما لقيت العجلات: لازم يكون في الموتر قطع اسمها أو خامتها فيها tire أو tyre أو wheel", "Wheels not found: the model must have pieces with tire, tyre or wheel in their name or material"));
            if (longAxis == 0)                                                    // length along X: a quarter turn
            {
                m.Transform(new double[] { 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0 });
                if (!FindWheels(m, out cs, out radius, out longAxis)) throw new Failure(Two.T("ما لقيت العجلات بعد تدوير الموتر", "Wheels not found after turning the model"));
            }
            var ys = cs.Select(c => c[1]).OrderBy(y => y).ToArray();
            double mid = (ys[1] + ys[2]) / 2;
            var low = cs.Where(c => c[1] < mid).ToList(); var high = cs.Where(c => c[1] >= mid).ToList();
            if (low.Count == 0 || high.Count == 0) throw new Failure(Two.T("ما قدرت أحدد محاور العجلات", "The wheels' axles could not be told"));
            double[] L = Mean(low), H = Mean(high);
            res.Wheelbase = H[1] - L[1];
            res.Track = low.Count == 2 ? Math.Abs(low[0][0] - low[1][0]) : 0;
            res.Radius = radius;
            // where the front is: headlights / front pieces versus tail lights / rear pieces
            double fsum = 0, rsum = 0; int fn = 0, rn = 0;
            foreach (var p in m.Pieces)
            {
                string n = (p.Name + " " + p.Material).ToLowerInvariant();
                bool f = Has(n, "head_?l|headlight|front|grill|grille|bonnet|hood"), r = Has(n, "tail_?l|taillight|rear|boot|trunk|exhaust");
                if (!f && !r) continue;
                for (int i = 0; i < p.Verts; i += 50)
                {
                    if (f) { fsum += p.P[i * 3 + 1]; fn++; }
                    if (r) { rsum += p.P[i * 3 + 1]; rn++; }
                }
            }
            res.FrontLow = fn > 0 && rn > 0 ? fsum / fn < rsum / rn : true;
            res.FrontAxle = res.FrontLow ? L : H; res.RearAxle = res.FrontLow ? H : L;
            double tl = low.Count == 2 ? Math.Abs(low[0][0] - low[1][0]) : res.Track, th = high.Count == 2 ? Math.Abs(high[0][0] - high[1][0]) : res.Track;
            if (res.Track == 0) res.Track = th;
            res.TrackFront = res.FrontLow ? tl : th; res.TrackRear = res.FrontLow ? th : tl;
            double[] lo, hi;
            m.Box(out lo, out hi);
            res.Doors = CountDoors(m, (lo[0] + hi[0]) / 2);
            return res;
        }

        // Doors, a side at a time: its door pieces' reach along the car, those that lie over one another being one door.
        // (Where a piece's middle is tells nothing: a two-door's handle and lock are behind the middle of the car.) The
        // painted skins tell when there are any, and what is short beside the longest, a handle or a mirror, does not.
        static int CountDoors(CarModel m, double cx)
        {
            int doors = 0;
            for (int side = 0; side < 2; side++)
            {
                var all = new List<KeyValuePair<Piece, double[]>>();
                foreach (var p in m.Pieces)
                {
                    if (p.Rigid != "door" || p.Verts == 0) continue;
                    double x, y, z;
                    p.Centre(out x, out y, out z);
                    if ((x > cx ? 1 : 0) != side) continue;
                    double a = double.MaxValue, b = double.MinValue;
                    for (int i = 1; i < p.P.Length; i += 3) { a = Math.Min(a, p.P[i]); b = Math.Max(b, p.P[i]); }
                    all.Add(new KeyValuePair<Piece, double[]>(p, new[] { a, b }));
                }
                if (all.Count == 0) continue;
                var skins = all.Where(q => q.Key.Role == "paintdoor").ToList();
                if (skins.Count == 0) skins = all.Where(q => q.Key.Role != "glass").ToList();
                if (skins.Count == 0) skins = all;
                double longest = skins.Max(q => q.Value[1] - q.Value[0]);
                var found = new List<double[]>();
                foreach (var q in skins.Select(v => v.Value).Where(v => v[1] - v[0] >= 0.4 * longest).OrderByDescending(v => v[1] - v[0]))
                    if (!found.Any(d => Math.Min(d[1], q[1]) - Math.Max(d[0], q[0]) > 0.5 * (q[1] - q[0]))) found.Add(q);
                doors += Math.Min(2, found.Count);
            }
            return doors;
        }

        static double[] Mean(List<double[]> l)
        {
            return new[] { l.Average(c => c[0]), l.Average(c => c[1]), l.Average(c => c[2]) };
        }
    }
}
