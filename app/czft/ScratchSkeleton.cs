// ScratchSkeleton.cs: the car's own skeleton, made from the model: which bones, their parents, places, flags, joint
// limits; the bone every piece is drawn on; the lamp bones.
// Which bones: those nearly every stock car has (95 % of the surveyed cars), and those the model has parts for, each
// with the stock parents it needs. Parent, flags, limit: per bone name, what most stock cars have. Place: from the model
// where the model shows it (hinges, lamps, panes, wheels, steering wheel), else where stock cars have it on average,
// in the car's own frame (axles, track, roof).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using M = Czft.ScratchMath;

namespace Czft
{
    /// <summary>What the builder needs of job.json.</summary>
    class ScratchJob
    {
        public double FrontAxle, RearAxle, HalfFront, HalfRear, AxleZ;          // y of the axles, half the track of each, their height
        public Dictionary<string, double[]> Bones = new Dictionary<string, double[]>();      // bone places the user or the converter set
        /// <summary>places for the garage's own parts (exhaust, engine, plaque ...): bones the model says nothing about, in the car's space, a parent before its children</summary>
        public List<PlacedBone> Placed = new List<PlacedBone>();
        /// <summary>the game car's door windows: which way each pane faces, in the car's space</summary>
        public Dictionary<string, double[]> Panes = new Dictionary<string, double[]>();
        /// <summary>the same panes' points, and where their movers stand</summary>
        public Dictionary<string, double[]> PaneClouds = new Dictionary<string, double[]>(), PaneMovers = new Dictionary<string, double[]>();
        public Dictionary<string, double> BumperTops;      // how high the garage's bumpers reach at the corners, by bumper bone
        /// <summary>radius and half width of the game car's wheels and brake discs, by bone</summary>
        public Dictionary<string, double[]> Discs = new Dictionary<string, double[]>();
        /// <summary>the game car's wheel suspension, whole: every bone from the chassis to the wheels, in that car's space, a parent before its children</summary>
        public List<PlacedBone> Suspension = new List<PlacedBone>();
        /// <summary>the game car's livery sheet; null: not told</summary>
        public GameSheet Sheet, Wraps;
        public string Donor = "dorado";                                         // the game car whose records the car uses

        /// <summary>from the parsed job.json (JavaScriptSerializer)</summary>
        public static ScratchJob From(Dictionary<string, object> job)
        {
            var r = new ScratchJob(); double[] a = Numbers(job["axles"]); object o;
            r.FrontAxle = a[0]; r.RearAxle = a[1]; r.HalfFront = a[2]; r.HalfRear = a[3]; r.AxleZ = M.Exact(job["axle_z"]);
            if (job.TryGetValue("bones", out o) && o != null) foreach (var kv in (Dictionary<string, object>)o) r.Bones[kv.Key] = Numbers(kv.Value);
            if (job.TryGetValue("plate_r", out o) && o != null && !r.Bones.ContainsKey("plate_r")) { double[] p = Numbers(o); for (int i = 0; i < 3; i++) p[i] += Engine.PlateExtra[3 + i]; r.Bones["plate_r"] = p; }
            if (job.TryGetValue("donor", out o) && !string.IsNullOrEmpty(o as string)) r.Donor = (string)o;
            return r;
        }
        static double[] Numbers(object o) { return ((System.Collections.IEnumerable)o).Cast<object>().Select(M.Exact).ToArray(); }
    }

    class PlacedBone { public string Name, Parent; public double[] Pos, Rot; public uint Flags; }

    /// <summary>A bone of the donor car's own file: its parent's name (null: none), own translation and rotation (x y z w).</summary>
    class DonorBone { public string Parent; public double[] Translation, Rotation; }

    class ScratchSkeleton
    {
        static readonly string[] Lamps = { "headlight_l", "headlight_r", "taillight_l", "taillight_r", "brakelight_l", "brakelight_r", "brakelight_m", "reversinglight_l", "reversinglight_r",
            "indicator_lf", "indicator_rf", "indicator_lr", "indicator_rr", "indicator_lm", "indicator_rm", "drlight_lf", "drlight_rf", "foglight_lf", "foglight_rf", "foglight_lr", "foglight_rr", "platelight",
            "taillight_m", "taillight_m1", "reversinglight_m", "reversinglight_m1", "indicator_lr1", "indicator_rr1" };      // (the halves on the boot lid: LampSeam.cs)
        const double Share = 0.95;                              // "every stock car has it"
        static readonly string[] Steer = { "steer_parent", "steer_reach_mover", "steer_rake_mover", "steeringcolumn", "steeringwheel" };
        static readonly string[] Doors = { "dside_f", "pside_f", "dside_r", "pside_r" };

        public readonly List<ZwBone> Bones = new List<ZwBone>();
        public readonly List<ZwJoint> Joints = new List<ZwJoint>();
        public readonly Dictionary<string, int> Index = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Parent = new Dictionary<string, string>(StringComparer.Ordinal);     // null: the root
        public readonly Dictionary<string, double[]> Pos = new Dictionary<string, double[]>(StringComparer.Ordinal), Rot = new Dictionary<string, double[]>(StringComparer.Ordinal);    // in the car's space
        public readonly string[] PieceBone;                     // by piece number; null: a piece without triangles
        public readonly List<string> UsedBones = new List<string>();                // bones with pieces, in the order the pieces name them
        public readonly Dictionary<string, List<Piece>> ByBone = new Dictionary<string, List<Piece>>(StringComparer.Ordinal);
        public readonly List<string> LampBones = new List<string>();
        public double[] Lo, Hi;                                 // the car's box without thin things that stick out
        public readonly List<string> Notes = new List<string>();

        static bool Starts(string s, string with) { return s.StartsWith(with, StringComparison.Ordinal); }
        static bool Ends(string s, string with) { return s.EndsWith(with, StringComparison.Ordinal); }

        /// <summary>a place in the car, in the bone's own frame</summary>
        public double[] ToLocal(string bone, double[] p) { return M.QRot(M.QConj(Rot[bone]), M.Sub(p, Pos[bone])); }

        /// <summary>the triangles drawn on each bone, nine numbers a triangle, in the car's space (what CageMaker.Prepare takes)</summary>
        public Dictionary<string, double[]> BoneTriangles()
        {
            var res = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (string b in UsedBones)
            {
                var v = new double[ByBone[b].Sum(p => p.Tris) * 9]; int at = 0;
                foreach (Piece p in ByBone[b]) for (int i = 0; i < p.Tris * 3; i++) for (int k = 0; k < 3; k++) v[at++] = p.P[p.T[i] * 3 + k];
                res[b] = v;
            }
            return res;
        }

        /// <summary>is there a bone among this one and its parents that the test takes?</summary>
        public string FirstUp(string bone, Func<string, bool> test)
        {
            for (string b = bone; b != null; ) { if (test(b)) return b; string p; b = Parent.TryGetValue(b, out p) ? p : null; }
            return null;
        }

        static void BoxOf(IEnumerable<Piece> pieces, out double[] lo, out double[] hi)
        {
            lo = new[] { 1e30, 1e30, 1e30 }; hi = new[] { -1e30, -1e30, -1e30 };
            foreach (Piece p in pieces)
                for (int k = 0; k < 3; k++)
                    for (int i = k; i < p.P.Length; i += 3) { double v = p.P[i]; if (v < lo[k]) lo[k] = v; if (v > hi[k]) hi[k] = v; }
        }

        // per axis what lies between the 0.1 % and the 99.9 % point of all vertices (an aerial, a whip do not count)
        void RobustBox(List<Piece> pieces)
        {
            int n = pieces.Sum(p => p.Verts); var lo = new double[3]; var hi = new double[3];
            Parallel.For(0, 3, k =>
            {
                var v = new double[n]; int at = 0;
                foreach (Piece p in pieces) for (int i = k; i < p.P.Length; i += 3) v[at++] = p.P[i];
                Array.Sort(v);
                lo[k] = v[(int)(n * 0.001)]; hi[k] = v[Math.Min(n - 1, (int)(n * (1 - 0.001)))];
            });
            Lo = lo; Hi = hi;
        }

        static string RigidOf(Piece p) { return string.IsNullOrEmpty(p.Rigid) ? null : Starts(p.Rigid, "bone:") ? p.Rigid.Substring(5) : p.Rigid; }

        static string Head(Piece p) { int i = p.Name.IndexOf('.'); return i < 0 ? p.Name : p.Name.Substring(0, i); }

        /// <summary>the lamp bone of a lamp piece named by the converter ("headlight_l. ...", covers ".@cover.", side repeaters ".@side."), or null</summary>
        public static string LampOf(Piece p, out bool glass)
        {
            glass = false;
            if (p.Role != "lens" && p.Role != "lightinner" && p.Role != "emissive") return null;
            string head = Head(p);
            if (Array.IndexOf(Lamps, head) < 0) return null;
            if (p.Name.Contains(".@side.")) head = Mean(p, 0, false) < 0 ? "indicator_lm" : "indicator_rm";
            glass = p.Role == "lens" || p.Name.Contains(".@cover.");
            return head;
        }

        static double Mean(Piece p, int axis, bool divide)
        {
            var s = new M.Sum(); for (int i = axis; i < p.P.Length; i += 3) s.Add(p.P[i]);
            return divide ? s.Value / p.Verts : s.Value;
        }

        // area, mean normal (largest area direction) and middle of a piece
        static double PaneOf(Piece p, out double nx0, out double[] mid)
        {
            double ax = 0, ay = 0, az = 0, ar = 0; double[] P = p.P; int[] T = p.T;
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
                double ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                ar += Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2; ax += Math.Abs(nx); ay += Math.Abs(ny); az += Math.Abs(nz);
            }
            double l = Math.Sqrt(ax * ax + ay * ay + az * az); if (l == 0) l = 1;
            nx0 = ax / l; mid = new[] { Mean(p, 0, true), Mean(p, 1, true), Mean(p, 2, true) };
            return ar;
        }

        // the fixed panes (glass the converter put on no bone): the one across the car at the front is the windscreen, the
        // one at the rear the rear screen, the largest pane of each side and end a quarter window; the rest stays on the body
        // (a sunroof lies flat: it is neither screen, though a GTA V file may hang it on the rear one's bone)
        static bool Roof(Piece p) { return p.Role == "glass" && p.Facing()[2] > 0.93; }
        static Dictionary<Piece, string> ClassifyGlass(List<Piece> pieces, double[] lo, double[] hi)
        {
            var res = new Dictionary<Piece, string>(); var cand = new List<KeyValuePair<double, Piece>>(); double w = hi[0] - lo[0], middle = (lo[1] + hi[1]) / 2;
            var glass = pieces.Where(p => p.Role == "glass" && RigidOf(p) == null && p.Tris > 0).ToList();
            foreach (Piece p in glass)
            {
                double x0 = double.MaxValue, x1 = double.MinValue;
                for (int i = 0; i < p.P.Length; i += 3) { if (p.P[i] < x0) x0 = p.P[i]; if (p.P[i] > x1) x1 = p.P[i]; }
                if (x0 < -0.15 * w && x1 > 0.15 * w && !Roof(p)) cand.Add(new KeyValuePair<double, Piece>(Mean(p, 1, true), p));
            }
            var front = cand.Where(c => c.Key > middle).ToList(); var rear = cand.Where(c => c.Key <= middle).ToList();
            if (front.Count > 0) { double y = front.Max(c => c.Key); foreach (var c in front) if (Math.Abs(c.Key - y) < 0.35) res[c.Value] = "windscreen"; }
            if (rear.Count > 0) { double y = rear.Min(c => c.Key); foreach (var c in rear) if (Math.Abs(c.Key - y) < 0.35) res[c.Value] = "windscreen_r"; }
            var best = new Dictionary<string, KeyValuePair<double, Piece>>();
            foreach (Piece p in glass)
            {
                if (res.ContainsKey(p)) continue;
                double nx; double[] c; double area = PaneOf(p, out nx, out c);
                if (area < 0.03 || Math.Abs(nx) < 0.6 || Math.Abs(c[0]) < 0.25 * w) continue;
                string name = "window_quarter_" + (c[0] < 0 ? "l" : "r") + (c[1] < middle ? "r" : "f"); KeyValuePair<double, Piece> b;
                if (!best.TryGetValue(name, out b) || area > b.Key) best[name] = new KeyValuePair<double, Piece>(area, p);
            }
            foreach (var kv in best) res[kv.Value.Value] = kv.Key;
            return res;
        }

        // The bumpers and the side steps, by shape: a garage part for one of them makes the game hide the bone it stands on, so
        // these must be on it. With a bumper goes what is set into it: trim that lies in its box and close to its skin.
        static Dictionary<Piece, string> Outside(List<Piece> pieces, double yf, double yr)
        {
            var res = new Dictionary<Piece, string>(); foreach (var kv in Fitting.BumpersOf(pieces)) res[kv.Key] = kv.Value;
            Func<Piece, bool> loose = p => p.Tris > 0 && RigidOf(p) == null && !res.ContainsKey(p) && p.Role != "glass" && p.Role != "interior" && p.Role != "seats" && p.Role != "doorinner" && p.Role != "lens" && p.Role != "lightinner" && p.Role != "emissive";
            // a bumper that takes no paint (chrome, bare plastic) is one all the same: across the car, low, its very end
            {
                double[] cl, ch; BoxOf(pieces.Where(p => p.Tris > 0 && p.Role != "wheel" && p.Role != "drop"), out cl, out ch);
                foreach (string end in new[] { "bumper_f", "bumper_r" })
                {
                    if (res.ContainsValue(end)) continue;
                    foreach (Piece p in pieces.Where(q => loose(q) && q.Role == "trim" && q.Verts >= 24).ToList())
                    {
                        double[] a, b; BoxOf(new[] { p }, out a, out b); double w = ch[0] - cl[0];
                        if (b[0] - a[0] < 0.6 * w || b[2] > cl[2] + 0.55 * (ch[2] - cl[2]) || b[1] - a[1] > 0.2 * (ch[1] - cl[1]) || b[2] - a[2] < 0.08) continue;
                        if (end == "bumper_f" ? b[1] > ch[1] - 0.15 : a[1] < cl[1] + 0.15) res[p] = end;
                    }
                }
            }
            foreach (string end in new[] { "bumper_f", "bumper_r" })
            {
                var skin = res.Where(kv => kv.Value == end).Select(kv => kv.Key).ToList(); if (skin.Count == 0) continue;
                double[] lo, hi; BoxOf(skin, out lo, out hi); const double cell = 0.06; var near = new HashSet<long>();
                Func<double, double, double, long> key = (x, y, z) => ((long)Math.Floor(x / cell) + 1000) << 40 | ((long)Math.Floor(y / cell) + 1000) << 20 | ((long)Math.Floor(z / cell) + 1000);
                foreach (Piece p in skin)
                    for (int t = 0; t + 2 < p.T.Length; t += 3)      // the skin's cells, large triangles filled in
                    {
                        int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double len = 0;
                        for (int k = 0; k < 3; k++) len = Math.Max(len, Math.Max(Math.Abs(p.P[b + k] - p.P[a + k]), Math.Abs(p.P[c + k] - p.P[a + k])));
                        int n = Math.Min(20, 1 + (int)(len / cell));
                        for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++)
                        {
                            double u = (double)i / n, v = (double)j / n, w = 1 - u - v;
                            near.Add(key(p.P[a] * w + p.P[b] * u + p.P[c] * v, p.P[a + 1] * w + p.P[b + 1] * u + p.P[c + 1] * v, p.P[a + 2] * w + p.P[b + 2] * u + p.P[c + 2] * v));
                        }
                    }
                foreach (Piece p in pieces.Where(loose).ToList())
                {
                    int inside = 0, close = 0;
                    for (int i = 0; i < p.Verts; i++)
                    {
                        double x = p.P[i * 3], y = p.P[i * 3 + 1], z = p.P[i * 3 + 2];
                        if (x < lo[0] - 0.03 || y < lo[1] - 0.05 || z < lo[2] - 0.05 || x > hi[0] + 0.03 || y > hi[1] + 0.05 || z > hi[2] + 0.01) continue;
                        inside++; bool c = false;
                        for (int a = -1; a <= 1 && !c; a++) for (int b = -1; b <= 1 && !c; b++) for (int d = -1; d <= 1 && !c; d++) c = near.Contains(key(x + a * cell, y + b * cell, z + d * cell));
                        if (c) close++;
                    }
                    if (inside >= 0.95 * p.Verts && close >= 0.6 * p.Verts) res[p] = end;
                }
            }
            double wide = 0, low = double.MaxValue; foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i < p.Verts; i++) { wide = Math.Max(wide, Math.Abs(p.P[i * 3])); low = Math.Min(low, p.P[i * 3 + 2]); }
            foreach (Piece p in pieces.Where(loose).ToList())      // a step: long, flat, low, outside, between the wheels
            {
                double[] lo, hi; BoxOf(new[] { p }, out lo, out hi); double most = Math.Max(Math.Abs(lo[0]), Math.Abs(hi[0]));
                if (hi[1] - lo[1] < 1.0 || lo[1] < yr || hi[1] > yf || hi[2] - lo[2] > 0.22 || hi[2] > low + 0.32 || most < 0.75 * wide) continue;
                bool both = lo[0] < -0.5 * wide && hi[0] > 0.5 * wide; if (!both && Math.Min(Math.Abs(lo[0]), Math.Abs(hi[0])) < 0.5 * wide) continue;
                res[p] = lo[0] < 0 ? "sllis_l" : "sllis_r";
            }
            return res;
        }

        readonly ScratchVocab V;
        readonly HashSet<string> want = new HashSet<string>(StringComparer.Ordinal);

        static string Majority(List<KeyValuePair<string, int>> parents, string none)
        {
            string best = none; int n = int.MinValue;
            foreach (var kv in parents) if (kv.Value > n) { n = kv.Value; best = kv.Key; }
            return best;
        }
        string MajorityParent(string n) { ScratchVocab.BoneInfo e; return V.Bones.TryGetValue(n, out e) ? Majority(e.Parents, "chassis") : "chassis"; }
        int Seen(string n) { ScratchVocab.BoneInfo e; return V.Bones.TryGetValue(n, out e) ? e.N : 0; }

        // a bone the model needs, with the stock parents that come with it (those at least half the cars with this bone have)
        void Want(string n, int depth)
        {
            if (want.Contains(n) || depth > 6) return;
            want.Add(n);
            if (!V.Bones.ContainsKey(n)) return;
            string par = MajorityParent(n);
            if (!string.IsNullOrEmpty(par) && V.Bones.ContainsKey(par) && V.Bones[n].Parents.First(kv => kv.Key == par).Value * 2 >= V.Bones[n].N) Want(par, depth + 1);
        }

        List<string> Sorted() { var l = want.ToList(); l.Sort(StringComparer.Ordinal); return l; }

        void Put(string bone, Piece p)
        {
            List<Piece> l;
            if (!ByBone.TryGetValue(bone, out l)) { ByBone[bone] = l = new List<Piece>(); UsedBones.Add(bone); }
            l.Add(p);
        }

        static readonly Regex CornerName = new Regex("_(lf|rf|lr|rr)(?=_|$)", RegexOptions.CultureInvariant);
        static readonly string[] CornerParts = { "spacer_", "wheel_", "hub_", "camber_", "sus_", "brakedisc_" };
        // names only a wheel suspension has: those of other cars are not wanted beside the game car's own
        static readonly Regex Hung = new Regex(@"^(spacer_|wheel_(turn_)?[lr][fr]|hub_|camber_|sus_|suspension|brakedisc|caliper_|shock_|damper_|link_|axle_|drive_?shaft|anti_roll_bar|steer_(fe)?male_|cmn_suspension)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        static readonly Regex Carrier = new Regex("^(chassis|chassis_dummy|bodyshell|body|no_deformation.*|deform_skinbone.*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>The wheel suspension of a car: all that hangs with its wheels under the chassis. The game moves a wheel by these
        /// bones (each kind of suspension has its own names): a wheel that hangs on the chassis itself never moves apart from the body.</summary>
        public static List<PlacedBone> SuspensionOf(List<Bone> all, Func<int, uint> flags)
        {
            var res = new List<PlacedBone>(); var tops = new HashSet<int>(); int wheels = 0;
            Func<int, bool> body = i => i < 0 || Carrier.IsMatch(all[i].Name);
            for (int i = 0; i < all.Count; i++)
            {
                bool wheel = Regex.IsMatch(all[i].Name, "^wheel_[lr][fr]$", RegexOptions.IgnoreCase);
                if (!wheel && !(body(all[i].Parent) && Hung.IsMatch(all[i].Name))) continue;
                if (wheel) wheels++;
                int top = i; while (!body(all[top].Parent)) top = all[top].Parent;
                tops.Add(top);
            }
            if (wheels < 4) return res;
            var inside = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                bool top = tops.Contains(i); if (!top && !inside.Contains(all[i].Parent)) continue;
                inside.Add(i); res.Add(new PlacedBone { Name = all[i].Name, Parent = top ? "chassis" : all[all[i].Parent].Name, Pos = all[i].Pos, Rot = all[i].Rot, Flags = flags(i) });
            }
            return res;
        }

        // The game car's suspension under this car: each corner goes with its wheel as one, so that no arm changes its length;
        // what lies across the middle keeps to it, and a shaft between the axles goes with both.
        static Dictionary<string, PlacedBone> Seat(List<PlacedBone> from, Dictionary<string, double[]> wheel)
        {
            var res = new Dictionary<string, PlacedBone>(StringComparer.Ordinal); if (from.Count == 0) return res;
            Func<string, double[]> old = s => from.First(b => string.Equals(b.Name, "wheel_" + s, StringComparison.OrdinalIgnoreCase)).Pos;
            double[] lf = old("lf"), rf = old("rf"), lr = old("lr"), rr = old("rr");
            double y0 = (lr[1] + rr[1]) / 2, y1 = (lf[1] + rf[1]) / 2, hr = (rr[0] - lr[0]) / 2, hf = (rf[0] - lf[0]) / 2;
            foreach (PlacedBone b in from)
            {
                double t = (b.Pos[1] - y0) / (y1 - y0), reach = 0.9 / Math.Abs(y1 - y0); t = t < reach ? 0 : t > 1 - reach ? 1 : (t - reach) / Math.Max(1e-6, 1 - 2 * reach);
                bool front = b.Pos[1] > (y0 + y1) / 2, right = b.Pos[0] > 0; double half = front ? hf : hr; var p = new double[3];
                double[] f = right ? rf : lf, r = right ? rr : lr, nf = wheel[right ? "rf" : "lf"], nr = wheel[right ? "rr" : "lr"];
                if (Math.Abs(b.Pos[0]) > 0.2 * half) p[0] = (nf[0] - f[0]) * t + (nr[0] - r[0]) * (1 - t);
                for (int k = 1; k < 3; k++) p[k] = (nf[k] - f[k]) * t + (nr[k] - r[k]) * (1 - t);
                res[b.Name] = new PlacedBone { Name = b.Name, Parent = b.Parent, Rot = b.Rot, Flags = b.Flags, Pos = new[] { b.Pos[0] + p[0], b.Pos[1] + p[1], b.Pos[2] + p[2] } };
            }
            return res;
        }

        static string Corner(string n)
        {
            if (!CornerParts.Any(c => Starts(n, c))) return null;
            Match m = CornerName.Match(n); return m.Success ? m.Groups[1].Value : null;
        }

        public readonly Dictionary<Piece, string> Above;           // what was cut off a bumper and stays on the body, with its bumper
        public ScratchSkeleton(ScratchVocab vocab, List<Piece> pieces, ScratchJob job, Dictionary<string, DonorBone> donor)
        {
            V = vocab; Dictionary<Piece, string> ends = Outside(pieces, job.FrontAxle, job.RearAxle); Above = BumperCut.Make(pieces, ends, job.BumperTops, Notes);
            List<Piece> live = pieces.Where(p => p.Tris > 0).ToList(); PieceBone = new string[pieces.Count];
            if (live.Count == 0) throw new Failure(Two.T("الموديل فاضي: ما فيه ولا مثلث", "The model is empty: not a single triangle"));
            RobustBox(live);
            double[] lo = Lo, hi = Hi; double yf = job.FrontAxle, yr = job.RearAxle, hf = job.HalfFront, hr = job.HalfRear, az = job.AxleZ, top = hi[2];
            var wheel = new Dictionary<string, double[]> { { "lf", new[] { -hf, yf, az } }, { "rf", new[] { hf, yf, az } }, { "lr", new[] { -hr, yr, az } }, { "rr", new[] { hr, yr, az } } };
            Dictionary<string, double[]> hinge = job.Bones;

            // ---- the bone each piece is drawn on

            Dictionary<Piece, string> glassBone = ClassifyGlass(pieces, lo, hi); int unnamed = 0;
            var lampNames = new List<string>(); var lampParent = new Dictionary<string, List<KeyValuePair<string, int>>>(StringComparer.Ordinal);
            var number = new Dictionary<Piece, int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece p = pieces[i]; number[p] = i;
                if (p.Tris == 0) continue;
                bool cover; string r = RigidOf(p), lamp = LampOf(p, out cover), head = Head(p), bone;
                if (lamp != null)
                {
                    bone = lamp + (cover ? "_glass" : ""); List<KeyValuePair<string, int>> l;
                    if (!lampParent.TryGetValue(lamp, out l)) { lampParent[lamp] = l = new List<KeyValuePair<string, int>>(); lampNames.Add(lamp); }
                    int at = l.FindIndex(kv => kv.Key == (r ?? ""));
                    if (at < 0) l.Add(new KeyValuePair<string, int>(r ?? "", p.Tris)); else l[at] = new KeyValuePair<string, int>(l[at].Key, l[at].Value + p.Tris);
                }
                else if (r != null && Array.IndexOf(Lamps, r) >= 0) bone = "bodyshell";      // paint and trim round a lamp: the body's
                else if (r != null) bone = r;
                else if (ends.ContainsKey(p)) bone = ends[p];
                else if (glassBone.ContainsKey(p)) bone = glassBone[p];
                else if (p.Role == "interior" || p.Role == "seats" || p.Role == "doorinner") bone = "interior";
                else if (Starts(head, "windscreen") && Roof(p)) bone = "bodyshell";
                else if (head == "engineblock") bone = "bodyshell";       // (GTA V hangs the exhaust and the frame on it too: as the engine they reached from bumper to bumper, and a bump at 14 km/h stopped the car)
                else if (V.Bones.ContainsKey(head) && Array.IndexOf(Lamps, head) < 0 && Seen(head) >= 0.5 * V.Cars && head != "chassis" && head != "chassis_dummy" && !Starts(head, "wheel") && !Starts(head, "hub") && !Starts(head, "camber") && !Starts(head, "brakedisc")) bone = head;
                else bone = "bodyshell";
                if ((p.Role == "lightinner" || p.Role == "emissive" || p.Role == "lens") && lamp == null) unnamed++;
                PieceBone[i] = bone; Put(bone, p);
            }
            // a window bone carries one pane: the largest glass piece on it, and glass in its plane (within 3 cm). Other
            // glass the model hung on the bone (a lamp cover, a bit of trim) moves to the body part the window is in
            int moved = 0;
            foreach (string bone in UsedBones.Where(b => Starts(b, "wind")).ToList())
            {
                List<Piece> gl = ByBone[bone].Where(p => p.Role == "glass").ToList();
                if (gl.Count < 2) continue;
                Piece main = null; double area = 0, nx; double[] c;
                foreach (Piece p in gl) { double a = PaneOf(p, out nx, out c); if (main == null || a > area) { main = p; area = a; } }
                double[,] C; double[] m = M.Covariance(Whole(main.P), out C), nrm = M.Eigen(C)[0];
                string host = bone;
                while (Starts(host, "wind")) host = V.Bones.ContainsKey(host) ? Majority(V.Bones[host].Parents, "bodyshell") : "bodyshell";
                if (host == "chassis") host = "bodyshell";
                foreach (Piece p in gl)
                {
                    if (p == main) continue;
                    double far = 0;
                    for (int i = 0; i + 2 < p.P.Length; i += 3) far = Math.Max(far, Math.Abs((p.P[i] - m[0]) * nrm[0] + (p.P[i + 1] - m[1]) * nrm[1] + (p.P[i + 2] - m[2]) * nrm[2]));
                    if (far > 0.03) { ByBone[bone].Remove(p); Put(host, p); PieceBone[number[p]] = host; moved++; }
                }
            }
            if (moved > 0) Notes.Add(moved + " glass pieces on window bones are not part of the pane: drawn on the part the window is in");
            if (unnamed > 0) Notes.Add(unnamed + " lamp pieces carry no lamp name: drawn with the plain picture material on their body bone, never lit");

            // ---- which bones
            foreach (var kv in V.Bones) if (kv.Value.N >= Share * V.Cars) want.Add(kv.Key);
            foreach (string n in new[] { "chassis", "chassis_dummy", "bodyshell", "interior" }) want.Add(n);
            // bones that carry a collision shape in at least 12 of the 15 fully read stock cars
            foreach (string n in new[] { "chassis_lowlod", "engineblock", "fuel_tank", "radiator", "cargo_volume", "plate_f", "plate_r" }) if (V.Bones.ContainsKey(n)) want.Add(n);
            var custom = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string bone in UsedBones)
            {
                string lamp = Ends(bone, "_glass") ? bone.Substring(0, bone.Length - 6) : null;
                if (lamp != null && Array.IndexOf(Lamps, lamp) >= 0) { Want(lamp, 0); want.Add(bone); custom[bone] = lamp; }
                else Want(bone, 0);
            }
            foreach (string lamp in lampNames)                  // a lamp on a panel that opens hangs on that panel
            {
                string r = Majority(lampParent[lamp], "");
                if (r != "") { Want(r, 0); custom[lamp] = r; }
                else if (lamp == "brakelight_m")                // on the boot only when it is there (on a pickup it is over the cab's window)
                {
                    List<Piece> ps, ms; double[] a, z, c, d; if (!ByBone.TryGetValue(lamp, out ps) && !ByBone.TryGetValue(lamp + "_glass", out ps)) continue;
                    bool there = false; BoxOf(ps, out a, out z);
                    if (ByBone.TryGetValue("boot", out ms)) { BoxOf(ms, out c, out d); there = a[1] < d[1] + 0.05 && z[1] > c[1] - 0.15 && a[2] < d[2] + 0.08 && z[2] > c[2]; }
                    if (!there) custom[lamp] = "chassis";
                }
                else if (lamp == "indicator_lm" || lamp == "indicator_rm")      // a side repeater hangs on the mirror only when it is in the mirror
                {
                    List<Piece> ps, ms; double[] a, z, c, d; bool near = false;
                    if (!ByBone.TryGetValue(lamp, out ps) && !ByBone.TryGetValue(lamp + "_glass", out ps)) continue;
                    BoxOf(ps, out a, out z);
                    if (ByBone.TryGetValue("mirror_" + lamp[10], out ms)) { BoxOf(ms, out c, out d); near = true; for (int k = 0; k < 3; k++) if (a[k] > d[k] + 0.03 || z[k] < c[k] - 0.03) near = false; }
                    // (a model whose mirrors are part of the door: the lamp is in one when a piece of the door reaches as far out
                    // as the lamp and round it; it then opens with the door)
                    string door = lamp[10] == 'l' ? "door_dside_f" : "door_pside_f"; bool onDoor = false;
                    if (!near && ByBone.TryGetValue(door, out ms))
                        foreach (Piece m in ms)
                        {
                            BoxOf(new List<Piece> { m }, out c, out d); bool round = c[1] < a[1] + 0.03 && d[1] > z[1] - 0.03 && c[2] < z[2] + 0.03 && d[2] > a[2] - 0.03;
                            if (round && c[0] < z[0] + 0.03 && d[0] > a[0] - 0.03) { onDoor = true; break; }
                        }
                    if (!near) custom[lamp] = onDoor ? door : "chassis";
                }
            }
            foreach (string d in Doors.OrderBy(x => x, StringComparer.Ordinal)) if (want.Contains("door_" + d) && ByBone.ContainsKey("door_" + d)) Want("door_droop_" + d, 0);
            if (want.Contains("bonnet") && Seen("bonnet_mesh") >= 0.5 * V.Cars) Want("bonnet_mesh", 0);
            foreach (string n in hinge.Keys) if (V.Bones.ContainsKey(n) && (ByBone.ContainsKey(n) || Starts(n, "mod_") || n == "shifter_head" || System.Text.RegularExpressions.Regex.IsMatch(n, "^seat_[dp]side_"))) Want(n, 0);

            Dictionary<string, PlacedBone> hung = Seat(job.Suspension, wheel);
            if (hung.Count > 0)
            {
                want.RemoveWhere(n => Hung.IsMatch(n) && !hung.ContainsKey(n) && !ByBone.ContainsKey(n));
                foreach (string n in hung.Keys) want.Add(n);
                Notes.Add("suspension: " + hung.Count + " bones of the game car's own, " + string.Join(", ", job.Suspension.Where(b => b.Parent == "chassis").Select(b => b.Name).ToArray()));
            }
            else Notes.Add("suspension: the game car's was not found, the wheels hang as stock cars have them on average");

            // ---- parents
            List<string> names = Sorted();
            foreach (string n in names) { PlacedBone b; Parent[n] = hung.TryGetValue(n, out b) ? b.Parent : ParentOf(n, custom); }
            // the rear plate rides what it is on: a lid that opens takes it along, a bumper does not
            {
                double[] at; List<Piece> lid;
                if (Parent.ContainsKey("plate_r") && Parent.ContainsKey("boot") && hinge.TryGetValue("plate_r", out at) && ByBone.TryGetValue("boot", out lid) && lid.Count > 0)
                {
                    double[] l, h; BoxOf(lid, out l, out h);
                    bool on = at[0] > l[0] && at[0] < h[0] && at[2] > l[2] && at[2] < h[2] && at[1] < h[1] && at[1] > l[1] - 0.12;
                    string was = Parent["plate_r"]; if (!on && was != null && Starts(was, "boot")) Parent["plate_r"] = "chassis";
                    if (Parent["plate_r"] != was) Notes.Add("the rear plate is not on the lid: it stays with the body");
                }
                Tailgate = FindTailgate();
                if (Tailgate != null) Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "a pickup's tailgate: hinged at its foot, {0:0.00} {1:0.00}, opens downwards", Tailgate[1], Tailgate[2]));
            }
            foreach (string n in names)                         // no loops: a chain that does not reach the root hangs on the root
            {
                var seen = new HashSet<string>(); string cur = n;
                while (cur != null && seen.Add(cur)) cur = Parent[cur];
                if (cur != null) Parent[n] = "chassis";
            }
            // a wheel corner's bone never hangs on another corner's (solid axle cars mix them): then it hangs on the nearest
            // bone of the chain that names no other corner
            foreach (string n in names)
            {
                if (hung.ContainsKey(n)) continue;
                string p = Parent[n], own = Corner(n);
                while (p != null && own != null && Corner(p) != null && Corner(p) != own) p = Parent[p];
                if (Parent[n] != null) Parent[n] = p ?? "chassis";
            }
            foreach (PlacedBone b in job.Placed)
                if (!Parent.ContainsKey(b.Name)) { want.Add(b.Name); names.Add(b.Name); Parent[b.Name] = b.Parent != null && Parent.ContainsKey(b.Parent) ? b.Parent : "chassis"; }
            // The clip that lowers a door window moves it in the plane the game car's pane lies in. A pane that leans otherwise
            // would come out through the door's skin: its mover hangs on a bone turned by the difference, and slides in its own plane.
            var lean = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (string n in names.Where(x => Starts(x, "window_") && Ends(x, "_mover")).ToList())
            {
                string pane = n.Substring(0, n.Length - 6); double[] theirs; List<Piece> ps; DonorBone d;
                if (donor == null || !donor.TryGetValue(n, out d) || d.Parent != Parent[n] || !job.Panes.TryGetValue(pane, out theirs) || !ByBone.TryGetValue(pane, out ps)) continue;
                double nx; double[] mid; Piece main = null; double area = 0; foreach (Piece p in ps.Where(q => q.Role == "glass")) { double a = PaneOf(p, out nx, out mid); if (main == null || a > area) { main = p; area = a; } }
                if (main == null || main.Verts < 3) continue;
                double[] mine = Facing(main.P); double dot = mine[0] * theirs[0] + mine[1] * theirs[1] + mine[2] * theirs[2]; if (dot < 0) { mine = new[] { -mine[0], -mine[1], -mine[2] }; dot = -dot; }
                double angle = Math.Acos(Math.Min(1, dot)); if (angle > 0.45) continue;
                double[] axis = angle < 1e-4 ? new[] { 0.0, 1, 0 } : M.Unit(M.Cross(theirs, mine)); double h = Math.Sin(angle / 2); string slide = "mod_slide_" + pane.Substring(7);
                lean[n] = new[] { axis[0] * h, axis[1] * h, axis[2] * h, Math.Cos(angle / 2) }; want.Add(slide); names.Add(slide); Parent[slide] = Parent[n]; Parent[n] = slide;
                Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} slides in its own plane, {1:0.0} degrees off the game car's", pane, angle * 180 / Math.PI));
            }
            var kids = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string n in names) kids[n] = new List<string>();
            foreach (string n in names) if (Parent[n] != null) kids[Parent[n]].Add(n);
            var order = new List<string>(); Walk("chassis", kids, order);

            // ---- where each bone is (in the car)
            Func<string, double[]> fromStock = n =>
            {
                ScratchVocab.PlaceInfo e;
                if (!V.Places.TryGetValue(n, out e)) return null;
                string suf = n.Length > 2 ? n.Substring(n.Length - 2) : n;
                if (e.Corner != null && n.Length > 2 && n[n.Length - 3] == '_' && wheel.ContainsKey(suf) && Math.Sqrt(M.Sum3(e.Corner[0] * e.Corner[0], e.Corner[1] * e.Corner[1], e.Corner[2] * e.Corner[2])) < 0.75)
                    return new[] { wheel[suf][0] + e.Corner[0], wheel[suf][1] + e.Corner[1], wheel[suf][2] + e.Corner[2] };
                return new[] { e.Norm[0] * (hf + hr) / 2, yr + e.Norm[1] * (yf - yr), az + e.Norm[2] * (top - az) };
            };
            var at0 = new Dictionary<string, double[]>(StringComparer.Ordinal);         // the places the model gives
            foreach (string n in names)
            {
                List<Piece> ps; ByBone.TryGetValue(n, out ps);
                if (n == "boot" && Tailgate != null) at0[n] = Tailgate;
                else if (hinge.ContainsKey(n)) at0[n] = hinge[n];
                else if (n.Length == 8 && Starts(n, "wheel") && wheel.ContainsKey(n.Substring(6))) at0[n] = wheel[n.Substring(6)];
                else if (n == "plate_f" || n == "plate_r") { double[] c = fromStock(n) ?? new[] { 0.0, 0.0, az + 0.4 }; at0[n] = new[] { 0.0, n == "plate_f" ? hi[1] : lo[1], c[2] }; }
                else if (ps != null && ps.Count > 0)
                {
                    double[] l, h; BoxOf(ps, out l, out h); var c = new[] { (l[0] + h[0]) / 2, (l[1] + h[1]) / 2, (l[2] + h[2]) / 2 };
                    if (Starts(n, "door_"))                     // the hinge: the door's front edge, at its outer side there (a mirror stands further out behind it)
                    {
                        bool left = c[0] < 0; double e = left ? double.MaxValue : double.MinValue;
                        foreach (Piece p in ps) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i + 1] > h[1] - 0.08 && (left ? p.P[i] < e : p.P[i] > e)) e = p.P[i];
                        c = new[] { e, h[1], l[2] + (h[2] - l[2]) / 3 };
                    }
                    else if (n == "bonnet")
                    {
                        double z = double.MinValue; foreach (Piece p in ps) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i + 1] < l[1] + 0.15 && p.P[i + 2] > z) z = p.P[i + 2];
                        c = new[] { 0.0, l[1], z };
                    }
                    else if (n == "boot")                       // a lid that reaches the roof's height is a tailgate hinged at its top; a low one at its front edge
                    {
                        if (Math.Abs(c[0]) > 0.3 * (h[0] - l[0]) && h[2] - l[2] > 0.5)      // one leaf of a pair, on one side of the car: hinged at its outer edge
                        {
                            bool left = c[0] < 0; double y = double.MaxValue; foreach (Piece p in ps) for (int i = 0; i < p.P.Length; i += 3) if ((left ? p.P[i] < l[0] + 0.05 : p.P[i] > h[0] - 0.05) && p.P[i + 1] < y) y = p.P[i + 1];
                            c = new[] { left ? l[0] + 0.01 : h[0] - 0.01, y + 0.02, (l[2] + h[2]) / 2 };
                            Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "the rear door opens to the side: hinged at {0:0.00} {1:0.00}", c[0], c[1]));
                        }
                        else if (h[2] > lo[2] + 0.8 * (hi[2] - lo[2]))
                        {
                            double y = double.MinValue; foreach (Piece p in ps) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i + 2] > h[2] - 0.1 && p.P[i + 1] > y) y = p.P[i + 1];
                            c = new[] { 0.0, y, h[2] };
                        }
                        else c = new[] { 0.0, h[1], h[2] };
                    }
                    else if (n == "bodyshell" || n == "interior") c = null;
                    else if (Array.IndexOf(Lamps, n) >= 0) c = LitSpot(ps) ?? c;
                    if (c != null) at0[n] = c;
                }
            }
            foreach (string d in Doors) if (want.Contains("door_droop_" + d) && at0.ContainsKey("door_" + d)) at0["door_droop_" + d] = at0["door_" + d];
            if (want.Contains("bonnet_mesh") && at0.ContainsKey("bonnet")) at0["bonnet_mesh"] = at0["bonnet"];
            foreach (string n in names) if (Ends(n, "_glass") && at0.ContainsKey(n.Substring(0, n.Length - 6)) && !at0.ContainsKey(n)) at0[n] = at0[n.Substring(0, n.Length - 6)];
            double[] tilt = Tilt(hinge, at0); int placed = 0;
            foreach (string n in order)
            {
                double[] p;
                if (n == "chassis" || n == "chassis_dummy") p = new double[3];
                else if (at0.TryGetValue(n, out p)) placed++;
                else p = fromStock(n) ?? Pos[Parent[n]];
                ScratchVocab.PlaceInfo e; var q = new double[] { 0, 0, 0, 1 };
                if (V.Places.TryGetValue(n, out e) && e.Rotation != null) q = e.Rotation;
                if (n == "plate_r" && Math.Abs(q[2]) < 0.7) q = new[] { 0.0, 0.0, 1.0, 0.0 };        // (faces the back; a game car without one gives no turn, and the plate's blank back was what showed)
                if (tilt != null && Array.IndexOf(Steer, n) >= 0) q = tilt;
                Pos[n] = p; Rot[n] = q;
            }
            if (want.Contains("steeringcolumn") && at0.ContainsKey("steeringwheel"))
                foreach (string n in Steer.Take(4)) if (want.Contains(n) && !at0.ContainsKey(n)) Pos[n] = Pos["steeringwheel"];
            // Bones that stock cars keep on the very spot of their parent: the game sets the child's own offset to nothing when
            // it moves the parent (a window on its mover), so they share one place: the child's if only the child was placed
            // from the model, else the parent's.
            Func<string, bool> same = n => Parent[n] != null && V.Coincide.Contains(Parent[n] + ">" + n);
            for (int i = order.Count - 1; i >= 0; i--)
            {
                string n = order[i], par = Parent[n];
                if (same(n) && par != "chassis" && at0.ContainsKey(n) && !at0.ContainsKey(par)) { Pos[par] = Pos[n]; at0[par] = Pos[n]; }
            }
            // The game moves a door window with the clip of the donor car, and the clip holds the mover's own offset from the
            // door in full: a window's mover stands at that car's offset from this car's hinge. The glass stays where the
            // model has it, for its vertices are bound to wherever the bone stands.
            foreach (string n in order)
            {
                DonorBone d;
                if (!Starts(n, "window_") || !Ends(n, "_mover") || donor == null || !donor.TryGetValue(n, out d)) continue;
                double[] turn; bool own = lean.TryGetValue(n, out turn); string par = own ? Parent[Parent[n]] : Parent[n]; if (d.Parent != par) continue; double[] o = M.QRot(Rot[par], d.Translation), a = Pos[par];
                Pos[n] = new[] { a[0] + o[0], a[1] + o[1], a[2] + o[2] }; Rot[n] = M.QMul(Rot[par], d.Rotation);
                if (!own) continue;
                string s = Parent[n]; Rot[s] = M.QMul(turn, Rot[par]); Pos[s] = M.Sub(Pos[n], M.QRot(Rot[s], d.Translation)); Rot[n] = M.QMul(Rot[s], d.Rotation);
                // ... and where the clip's turn has its line goes by the pane and the door (WindowSlide.cs)
                string pane = n.Substring(0, n.Length - 6); double[] cloud; job.PaneClouds.TryGetValue(pane, out cloud); double[] stood; job.PaneMovers.TryGetValue(n, out stood); List<Piece> of, on;
                WindowClip clip = WindowClip.Of(job.Donor, pane, cloud, stood ?? Pos[n]);
                if (cloud != null && stood != null) { double cu, cv, cr; if (WindowClip.Circle(cloud, out cu, out cv, out cr)) Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}: the game car's glass is bent about a line {1:0.000} in, {2:0.000} up, {3:0.00} m away", pane, cu - Math.Abs(stood[0]), cv - stood[2], cr)); }
                if (clip == null || !ByBone.TryGetValue(pane, out of) || !ByBone.TryGetValue(par, out on)) continue;
                WindowSlide w = WindowSlide.Find(of.Where(g => g.Role == "glass").ToList(), on.Where(g => g.Role != "glass").ToList(), clip, Pos[s], Rot[s], d.Translation, d.Rotation); if (w == null) continue;
                for (int k = 0; k < 3; k++) Pos[s][k] += w.Shift[k]; Rot[s] = w.Rotation; Pos[n] = M.Add(Pos[s], M.QRot(Rot[s], d.Translation)); Rot[n] = M.QMul(Rot[s], d.Rotation);
                Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} goes down inside the door: its bone moved {1:0.00} {2:0.00}, fault {3:0.000} -> {4:0.000}, at most {5:0.0} cm past the skin, {6:0.0} cm over the sill at the end, {7:0.0} cm past the door's end, tipped {8:0.0} and turned {9:0.0} degrees", pane, w.Shift[0], w.Shift[2], w.Before, w.After, w.Out * 100, w.Above * 100, w.Past * 100, w.Pitch * 180 / Math.PI, w.Yaw * 180 / Math.PI));
            }
            foreach (string n in order) if (same(n)) { if (Starts(n, "window_")) Rot[n] = Rot[Parent[n]]; Pos[n] = Pos[Parent[n]]; }
            foreach (PlacedBone b in hung.Values) { Pos[b.Name] = b.Pos; Rot[b.Name] = b.Rot; }
            foreach (PlacedBone b in job.Placed) if (!ByBone.ContainsKey(b.Name) && !hung.ContainsKey(b.Name)) { Pos[b.Name] = b.Pos; Rot[b.Name] = b.Rot; }
            foreach (string n in order)
            {
                string par = Parent[n], lamp = Ends(n, "_glass") ? n.Substring(0, n.Length - 6) : ""; double[] t = Pos[n], q = Rot[n];
                if (par != null) { double[] back = M.QConj(Rot[par]); t = M.QRot(back, M.Sub(t, Pos[par])); q = M.QMul(back, q); }
                ScratchVocab.BoneInfo e; uint flags = V.Bones.TryGetValue(n, out e) || V.Bones.TryGetValue(lamp, out e) ? e.Flags : 0x3c007; PlacedBone sus; if (hung.TryGetValue(n, out sus)) flags = sus.Flags;
                Index[n] = Bones.Count;
                Bones.Add(new ZwBone { Name = n, Parent = par == null ? -1 : Index[par], Rotation = M.Floats(q), Translation = M.Floats(t), Flags = flags & ~0x1008u });
            }
            foreach (string n in order)                         // joint limits: per bone name, the limit most stock cars give it
            {
                ScratchVocab.JointInfo j; ScratchVocab.PlaceInfo e;
                if (V.Joints.TryGetValue(n, out j) && j.N * 2 >= (V.Places.TryGetValue(n, out e) ? e.N : 0))
                {
                    double[] least = j.Min, most = j.Max; List<Piece> ps;
                    if (n == "boot" && ByBone.TryGetValue(n, out ps) && ps.Count > 0)      // a rear door hinged at its side edge swings about the upright axis, away from the car
                    {
                        double[] l, h; BoxOf(ps, out l, out h); double w = h[0] - l[0], a = 0;
                        if (Tailgate != null)                   // (the stock lids turn up: the same turn the other way, until it lies flat)
                        {
                            for (int k = 0; k < 3; k++) a += least[k] + most[k];
                            least = new[] { a > 0 ? -1.5 : 0.0, 0.0, 0.0 }; most = new[] { a > 0 ? 0.0 : 1.5, 0.0, 0.0 }; a = 0;
                        }
                        for (int k = 0; k < 3; k++) a = Math.Max(a, Math.Max(Math.Abs(least[k]), Math.Abs(most[k])));
                        if (Tailgate != null) { }
                        else if (w > 0.3 && Pos[n][0] - l[0] < 0.2 * w) { least = new[] { 0.0, 0.0, -a }; most = new double[3]; }
                        else if (w > 0.3 && h[0] - Pos[n][0] < 0.2 * w) { least = new double[3]; most = new[] { 0.0, 0.0, a }; }
                    }
                    Joints.Add(new ZwJoint { BoneHash = ScratchCar.Joaat(n), Min = M.Floats(least), Max = M.Floats(most) });
                }
            }
            foreach (string n in order)
                if (ByBone.ContainsKey(n) && (Array.IndexOf(Lamps, n) >= 0 || (Ends(n, "_glass") && Array.IndexOf(Lamps, n.Substring(0, n.Length - 6)) >= 0))) LampBones.Add(n);
            int stock = order.Count(n => Seen(n) >= Share * V.Cars);
            Notes.Add(string.Format("{0} bones: {1} that at least 95 % of {2} stock cars have, {3} more for the model's own parts; {4} placed from the model", order.Count, stock, V.Cars, order.Count - stock, placed));
        }

        // Where a lamp's bone stands. The game lights a lamp's face round its bone and the light is gone some ten centimetres
        // away (its own cars have a small bulb right on the bone). The middle of the box is no good: on a lamp bent round the
        // corner, or made of two parts, no face is near it. So: the spot on the faces that has the most of them round it.
        static double[] LitSpot(List<Piece> ps)
        {
            const double reach = 0.1, step = 0.03; var at = new List<double[]>(); var size = new List<double>();
            foreach (Piece p in ps)
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    var c = new double[3][]; for (int k = 0; k < 3; k++) { int v = p.T[t + k] * 3; c[k] = new double[] { p.P[v], p.P[v + 1], p.P[v + 2] }; }
                    double[] u = M.Sub(c[1], c[0]), w = M.Sub(c[2], c[0]); double[] x = { u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0] };
                    double area = Math.Sqrt(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]) / 2, big = Math.Sqrt(Math.Max(u[0] * u[0] + u[1] * u[1] + u[2] * u[2], w[0] * w[0] + w[1] * w[1] + w[2] * w[2])); if (area < 1e-10) continue;
                    int cut = Math.Max(1, Math.Min(12, (int)Math.Ceiling(big / step)));
                    for (int i = 0; i < cut; i++) for (int j = 0; j < cut - i; j++)
                        for (int k = 0; k < (j < cut - i - 1 ? 2 : 1); k++)
                        {
                            double a = (i + (k + 1) / 3.0) / cut, b = (j + (k + 1) / 3.0) / cut;
                            at.Add(new[] { c[0][0] + u[0] * a + w[0] * b, c[0][1] + u[1] * a + w[1] * b, c[0][2] + u[2] * a + w[2] * b }); size.Add(area / cut / cut);
                        }
                }
            if (at.Count == 0) return null;
            int every = Math.Max(1, at.Count / 1500), from = Math.Max(1, at.Count / 6000); double most = -1; double[] best = null;
            for (int i = 0; i < at.Count; i += every)
            {
                double sum = 0; double[] a = at[i];
                for (int j = 0; j < at.Count; j += from) { double[] b = at[j]; double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2], d = x * x + y * y + z * z; if (d < reach * reach) sum += size[j] * (1 - Math.Sqrt(d) / reach); }
                if (sum > most * (1 + 1e-9)) { most = sum; best = a; }
            }
            return best;
        }

        /// <summary>the way a flat surface faces</summary>
        public static double[] Facing(double[] P) { double[,] C; M.Covariance(Whole(P), out C); return M.Unit(M.Eigen(C)[0]); }

        static double[] Whole(double[] P) { return P.Length % 3 == 0 ? P : P.Take(P.Length / 3 * 3).ToArray(); }

        double[] Tailgate;                                      // where a pickup's tailgate turns; null on any other car

        // A pickup's tailgate: a panel that stands across the car's tail, much taller than deep, with nothing of the car
        // above it for a good way forward (behind a hatch or an estate's lower door there is the roof).
        double[] FindTailgate()
        {
            List<Piece> lid; if (!ByBone.TryGetValue("boot", out lid) || lid.Count == 0) return null;
            double[] l, h; BoxOf(lid, out l, out h); double w = h[0] - l[0], deep = h[1] - l[1], tall = h[2] - l[2];
            if (w < 1.0 || Math.Abs(l[0] + h[0]) > 0.2 * w || tall < 0.3 || deep > 0.35 || tall < 1.5 * deep) return null;
            int above = 0;
            foreach (var kv in ByBone) if (kv.Key != "boot") foreach (Piece p in kv.Value) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i + 2] > h[2] + 0.15 && p.P[i + 1] < h[1] + 0.7) above++;
            if (above > 20) return null;
            double y0 = double.MaxValue, y1 = double.MinValue;
            foreach (Piece p in lid) for (int i = 0; i < p.P.Length; i += 3) if (p.P[i + 2] < l[2] + 0.05) { y0 = Math.Min(y0, p.P[i + 1]); y1 = Math.Max(y1, p.P[i + 1]); }
            return new[] { 0.0, (y0 + y1) / 2, l[2] + 0.02 };
        }

        string ParentOf(string n, Dictionary<string, string> custom)
        {
            if (n == "chassis") return null;
            string c; if (custom.TryGetValue(n, out c) && want.Contains(c)) return c;
            var seen = new HashSet<string>(); string cur = n; ScratchVocab.BoneInfo e;
            while (true)
            {
                if (V.Bones.TryGetValue(cur, out e))
                    foreach (var kv in e.Parents.OrderByDescending(x => x.Value)) if (want.Contains(kv.Key) && kv.Key != n) return kv.Key;
                cur = MajorityParent(cur);
                if (string.IsNullOrEmpty(cur) || seen.Contains(cur) || !V.Bones.ContainsKey(cur)) return "chassis";
                if (want.Contains(cur) && cur != n) return cur;
                seen.Add(cur);
            }
        }

        void Walk(string n, Dictionary<string, List<string>> kids, List<string> order)
        {
            order.Add(n); ScratchVocab.BoneInfo e;
            foreach (string k in kids[n].OrderBy(x => V.Bones.TryGetValue(x, out e) ? e.Order : 1.0).ThenBy(x => x, StringComparer.Ordinal)) Walk(k, kids, order);
        }

        // the steering wheel's tilt: the plane of its rim (the thinnest direction of its pieces); null when it shows none
        double[] Tilt(Dictionary<string, double[]> hinge, Dictionary<string, double[]> at0)
        {
            List<Piece> ps;
            if (!ByBone.TryGetValue("steeringwheel", out ps) || ps.Count == 0) return null;
            var pts = new List<double>();
            foreach (Piece p in ps) { int step = Math.Max(1, p.Verts / 400); for (int i = 0; i < p.Verts; i += step) for (int k = 0; k < 3; k++) pts.Add(p.P[i * 3 + k]); }
            if (pts.Count < 36) return null;
            double[,] C; double[] m = M.Covariance(pts.ToArray(), out C), n = M.Eigen(C)[0];
            if (n[1] < 0) n = new[] { -n[0], -n[1], -n[2] };
            if (!(Math.Abs(n[0]) < 0.35 && n[1] > 0.3)) return null;
            double a = M.Atan2(n[2], n[1]);
            if (!hinge.ContainsKey("steeringwheel")) at0["steeringwheel"] = m;
            return new[] { M.Sin(a / 2), 0.0, 0.0, M.Cos(a / 2) };
        }
    }
}
