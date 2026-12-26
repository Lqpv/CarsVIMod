// Fill.cs: puts the new model's pieces into the game car's parts and writes the car file.
// What a new vertex gets: its position and normal from the model; the rest (colours, texture coordinates, tangent's
// sign) from the nearest vertex of the game car's same part. Its bone comes from a vertex of the game car: for a
// door, bonnet or boot piece that panel's bone, for the rest of the body the bone of one that stands still and
// lies in the crash cage's group the bodyshell is in. Its place in the crash cage (slot 33) is then its own,
// worked out in the group of cells its bone uses (Cage.cs). A part drawn with the model's own pictures takes its
// texture coordinates from the model (Tex.cs).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Czft
{
    // Points in a grid of cells, to find the nearest one.
    class Grid
    {
        struct Cell : IEquatable<Cell>
        {
            public int X, Y, Z;
            public bool Equals(Cell o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public override int GetHashCode() { return unchecked(X * 73856093 ^ Y * 19349663 ^ Z * 83492791); }
        }

        readonly double[] pts; readonly int n; readonly double c;
        readonly double[] lo, hi;
        readonly Dictionary<Cell, List<int>> cells = new Dictionary<Cell, List<int>>();

        public Grid(double[] points)
        {
            pts = points; n = points.Length / 3;
            lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue }; hi = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (int i = 0; i < n; i++)
                for (int a = 0; a < 3; a++) { double v = pts[i * 3 + a]; if (v < lo[a]) lo[a] = v; if (v > hi[a]) hi[a] = v; }
            double vol = Math.Max((hi[0] - lo[0]) * (hi[1] - lo[1]) * (hi[2] - lo[2]), 1e-9);
            c = Math.Max(Math.Pow(vol / n * 4, 1.0 / 3), 1e-4);
            for (int i = 0; i < n; i++)
            {
                Cell k = Key(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2]);
                List<int> l;
                if (!cells.TryGetValue(k, out l)) cells[k] = l = new List<int>();
                l.Add(i);
            }
        }

        Cell Key(double x, double y, double z)
        {
            return new Cell { X = (int)Math.Floor(x / c), Y = (int)Math.Floor(y / c), Z = (int)Math.Floor(z / c) };
        }

        // Points at the place of point i (split vertices share one), in number order.
        public List<int> Ties(int i, double eps = 1e-5)
        {
            double x = pts[i * 3], y = pts[i * 3 + 1], z = pts[i * 3 + 2];
            var res = new List<int>();
            List<int> l;
            if (cells.TryGetValue(Key(x, y, z), out l))
                foreach (int k in l)
                    if (Math.Abs(pts[k * 3] - x) < eps && Math.Abs(pts[k * 3 + 1] - y) < eps && Math.Abs(pts[k * 3 + 2] - z) < eps) res.Add(k);
            return res;
        }

        int best; double bd;

        void Try(Cell k, double x, double y, double z)
        {
            List<int> l;
            if (!cells.TryGetValue(k, out l)) return;
            foreach (int i in l)
            {
                double dx = pts[i * 3] - x, dy = pts[i * 3 + 1] - y, dz = pts[i * 3 + 2] - z;
                double d = dx * dx + dy * dy + dz * dz;
                if (d < bd) { best = i; bd = d; }
            }
        }

        public int Nearest(double x, double y, double z)
        {
            Cell k = Key(x, y, z);
            best = -1; bd = 1e30;
            // how far outside the points' box: nothing is nearer than that
            double ox = Math.Max(0, Math.Max(lo[0] - x, x - hi[0])), oy = Math.Max(0, Math.Max(lo[1] - y, y - hi[1])), oz = Math.Max(0, Math.Max(lo[2] - z, z - hi[2]));
            bool far = Math.Sqrt(ox * ox + oy * oy + oz * oz) > 5 * c;
            for (int r = 0; ; r++)
            {
                if (r > 8 || far)
                {
                    // far from every point: look at them all (the lowest number wins a tie, as in the cells)
                    best = -1; bd = 1e30;
                    for (int i = 0; i < n; i++)
                    {
                        double dx = pts[i * 3] - x, dy = pts[i * 3 + 1] - y, dz = pts[i * 3 + 2] - z;
                        double d = dx * dx + dy * dy + dz * dz;
                        if (d < bd) { best = i; bd = d; }
                    }
                    return best;
                }
                // the shell of cells at distance r, in x, y, z order
                for (int cx = k.X - r; cx <= k.X + r; cx++)
                {
                    bool xe = cx == k.X - r || cx == k.X + r;
                    for (int cy = k.Y - r; cy <= k.Y + r; cy++)
                    {
                        if (xe || cy == k.Y - r || cy == k.Y + r)
                        {
                            for (int cz = k.Z - r; cz <= k.Z + r; cz++) Try(new Cell { X = cx, Y = cy, Z = cz }, x, y, z);
                        }
                        else
                        {
                            Try(new Cell { X = cx, Y = cy, Z = k.Z - r }, x, y, z);
                            if (r > 0) Try(new Cell { X = cx, Y = cy, Z = k.Z + r }, x, y, z);
                        }
                    }
                }
                if (best >= 0 && Math.Sqrt(bd) <= r * c) return best;
            }
        }
    }

    class FlatSpec
    {
        public string[] Targets; public string From; public double[] At;
    }

    static class Filler
    {
        // Parts that stand in for another one of the same file (the body's paint over more parts): part -> the part
        // whose material it draws with. Set for the car's nearest file only.
        public static Dictionary<string, string> Alias;
        // The seats, the cabin's leather and the doors' cards take the game car's upholstery numbers (Engine.GameInterior).
        public static bool Upholster;
        // A unit normal as format 0x29 (10-bit octahedral map, bit 31 set); bits 20 to 30 from old.
        static uint OctWord(double x, double y, double z, uint old)
        {
            double s = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
            if (s == 0) s = 1.0;
            x /= s; y /= s; z /= s;
            if (z < 0)
            {
                double nx = (1 - Math.Abs(y)) * (x >= 0 ? 1 : -1), ny = (1 - Math.Abs(x)) * (y >= 0 ? 1 : -1);
                x = nx; y = ny;
            }
            uint fx = (uint)Math.Min(1023, Math.Max(0, Math.Round((x + 1) / 2 * 1023, MidpointRounding.ToEven)));
            uint fy = (uint)Math.Min(1023, Math.Max(0, Math.Round((y + 1) / 2 * 1023, MidpointRounding.ToEven)));
            return (old & 0x7FF00000) | 0x80000000 | fx | fy << 10;
        }

        // Slot 4 of format 0x29 (octahedral map) as unit normals, else null.
        public static double[] StockNormals(Part p)
        {
            if (!p.Slots.ContainsKey(4) || p.Slots[4].Size != 4 || p.Slots[4].Fmt != 0x29) return null;
            var res = new double[p.Count * 3];
            byte[] raw = p.Raw[4];
            for (int i = 0; i < p.Count; i++)
            {
                uint w = BitConverter.ToUInt32(raw, i * 4);
                double x, y;
                if ((w >> 31) != 0) { x = (w & 1023) / 1023.0 * 2 - 1; y = ((w >> 10) & 1023) / 1023.0 * 2 - 1; }
                else { x = (w & 255) / 255.0 * 2 - 1; y = ((w >> 8) & 255) / 255.0 * 2 - 1; }
                double z = 1 - Math.Abs(x) - Math.Abs(y);
                if (z < 0)
                {
                    double nx = x - (x >= 0 ? 1 : -1) * -z, ny = y - (y >= 0 ? 1 : -1) * -z;
                    x = nx; y = ny;
                }
                double l = Math.Sqrt(x * x + y * y + z * z);
                if (l == 0) l = 1;
                res[i * 3] = x / l; res[i * 3 + 1] = y / l; res[i * 3 + 2] = z / l;
            }
            return res;
        }

        // The first bone of each vertex in a bone stream of that form; null for a form not known.
        static int[] MainBones(int size, byte[] b, int count)
        {
            var res = new int[count];
            if (size == 1) for (int i = 0; i < count; i++) res[i] = b[i];
            else if (size == 2) for (int i = 0; i < count; i++) res[i] = BitConverter.ToUInt16(b, i * 2);
            else if (size == 4) for (int i = 0; i < count; i++) res[i] = b[i * 4];
            else if (size == 8) for (int i = 0; i < count; i++) res[i] = BitConverter.ToUInt16(b, i * 8);
            else if (size == 16) for (int i = 0; i < count; i++) res[i] = (int)(BitConverter.ToUInt32(b, i * 16) & 0xFFF);
            else return null;
            return res;
        }

        // Binds vertex i to one bone alone, in whatever form the part keeps its bones. False: the form cannot name it.
        static bool SetBone(Part p, Dictionary<int, byte[]> raw, int i, int bone)
        {
            int size = p.Slots[20].Size;
            byte[] b = raw[20];
            if (size == 1) { if (bone > 255) return false; b[i] = (byte)bone; }
            else if (size == 2) Zft.Put16(b, i * 2, bone);
            else if (size == 4) { if (bone > 255) return false; b[i * 4] = (byte)bone; b[i * 4 + 1] = 0; b[i * 4 + 2] = 0; b[i * 4 + 3] = 0; }
            else if (size == 8) { Zft.Put16(b, i * 8, bone); Zft.Put16(b, i * 8 + 2, 0); Zft.Put16(b, i * 8 + 4, 0); Zft.Put16(b, i * 8 + 6, 0); }
            else if (size == 16)
            {
                uint old = BitConverter.ToUInt32(b, i * 16);
                Zft.Put32(b, i * 16, (old & ~0xFFFu) | (uint)bone); Zft.Put32(b, i * 16 + 4, 0); Zft.Put32(b, i * 16 + 8, 0); Zft.Put32(b, i * 16 + 12, 0);
            }
            if (p.Slots.ContainsKey(16) && p.Slots[16].Size == 4)
            {
                byte[] w = raw[16];
                w[i * 4] = 255; w[i * 4 + 1] = 0; w[i * 4 + 2] = 0; w[i * 4 + 3] = 0;
            }
            foreach (int s in new[] { 17, 21 })
                if (p.Slots.ContainsKey(s)) Array.Clear(raw[s], i * p.Slots[s].Size, p.Slots[s].Size);
            return true;
        }

        class Kind
        {
            public Grid Grid; public List<int> Bone = new List<int>(); public List<double> Pts = new List<double>();
        }

        // Vertices of the game car to take a bone and a place in the dent grid from.
        class Anchors
        {
            public List<int> Bone = new List<int>(); public List<double> Pts = new List<double>(); public List<ulong> Cell = new List<ulong>();
            Grid grid;
            public Grid Grid { get { if (grid == null && Bone.Count > 0) grid = new Grid(Pts.ToArray()); return grid; } }
            public void Add(double[] pts, int k, int bone, ulong cell)
            {
                Pts.Add(pts[k * 3]); Pts.Add(pts[k * 3 + 1]); Pts.Add(pts[k * 3 + 2]);
                Bone.Add(bone); Cell.Add(cell);
            }
        }

        class Ctx
        {
            public List<string> Names; public Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>(); public bool[] Moving; public int Still;
            public Action<string> Log;
            // What a vertex is made of is a number it carries (slot 24). Some of the game car's numbers are its
            // lamps' own (red strip, reflector, lamp housing: they are found only at the lamps) and glow with the
            // lights. A body vertex of the model that stood near a lamp must not carry one: it takes the look of
            // the nearest vertex of the game car that is plain body.
            public HashSet<uint> LampLook = new HashSet<uint>(); public int LampLookFixed;
            // The look number of a lamp's housing: the one number every lamp bone of the game car carries (seen in
            // game: faces with it stay dark). A lamp's glowing face hangs on the same bone with another number.
            public uint GlowLook; public bool HasGlow;
            public Dictionary<int, int> Uses = new Dictionary<int, int>();          // bone -> the game car's vertices on it
            public List<Bone> Bones;
            // The dent grid (slot 33: a cell's number, then the vertex's place in the cell): the cells the bodyshell
            // is in (null when the car has no such grid), the whole car's still vertices in those cells, and the
            // car's vertices bone by bone. A bumper, a wing or a skirt has cells of its own and can hang or fall
            // off; a triangle with one corner on such a bone and another on the body is pulled into a long spike
            // when it does, so nothing but a panel of its own may hang there.
            public HashSet<int> BodyCells;
            public Anchors Body = new Anchors();
            public Dictionary<int, Anchors> OfBone = new Dictionary<int, Anchors>();
            // The crash cage (null when the car has none), the cells of each of its groups, and for every bone the
            // group its vertices of the game car sit in. What was written: vertices in the cage, vertices riding.
            public Cage Cage; public List<int>[] CageCells; public Dictionary<int, int> GroupOf = new Dictionary<int, int>();
            public int InCage, Outside, Riding;
            // The lamp bones the model's own pieces hang on (Lamps.cs), and how many of its lamp vertices found the
            // game car's bone for their lamp.
            public HashSet<string> ModelLamps = new HashSet<string>();
            public int LampsOn, LampsOff;
            // The game car's bone for a lamp on the body: the first of the names that carries vertices of the car
            // and does not open or fall off with a door, the boot or the bonnet. -1: none.
            public int LampBone(string[] names)
            {
                // a lamp on the body first; then one the game car carries on its boot lid or bonnet (a reversing lamp in
                // the tailgate), which rides that lid
                for (int pass = 0; pass < 2; pass++)
                    foreach (string n in names)
                    {
                        int bone = Names.IndexOf(n);
                        if (bone < 0 || !Uses.ContainsKey(bone)) continue;
                        bool loose = false;
                        for (int b = bone, hops = 0; b >= 0 && b < Bones.Count && hops < 12; b = Bones[b].Parent, hops++)
                        {
                            bool lid = Names[b].StartsWith("boot") || Names[b].StartsWith("bonnet");
                            if (pass == 1 && lid) continue;
                            if (IsMoving(b) || Hinge.Hinged.IsMatch(Names[b]) || Names[b].StartsWith("door_") || Names[b].StartsWith("mirror")) { loose = true; break; }
                        }
                        if (!loose) return bone;
                    }
                return -1;
            }
            // What hangs on each bone, for moving the hinges (Hinge.cs); null when nobody asks.
            public Panels Panels;
            // The bone that carries the game car's own panel of that name: the bone itself when vertices of the car
            // hang on it, else the one below it with the most (bonnet_mesh under bonnet). The game gives no place to
            // a bone nothing of the car hangs on, and a piece bound to one is not drawn.
            public int Carrier(string name)
            {
                int bone = Names.IndexOf(name);
                if (bone < 0 || Uses.ContainsKey(bone)) return bone;
                int best = -1;
                foreach (var kv in Uses)
                {
                    bool under = false;
                    for (int b = kv.Key, hops = 0; b >= 0 && b < Bones.Count && hops < 8; b = Bones[b].Parent, hops++) if (b == bone) { under = true; break; }
                    if (under && (best < 0 || kv.Value > Uses[best])) best = kv.Key;
                }
                return best;
            }
            public bool IsMoving(int b) { return b >= 0 && b < Moving.Length && Moving[b]; }
            // The bones the body itself may hang on: the ones that never move by themselves (the shell, the chassis,
            // bumpers, wings, roof, grille, cabin). Anything else (a drive shaft that spins, a suspension link, a
            // seat, a wiper) would carry the model's bodywork with it.
            public bool[] Firm;
            public bool Loose(int b) { return IsMoving(b) || b < 0 || Firm == null || b >= Firm.Length || !Firm[b]; }
        }

        // Replaces a part's vertices and triangles with the pieces'.
        static void Fill(Part p, List<Piece> pieces, Ctx ctx)
        {
            int total = pieces.Sum(q => q.Verts);
            var pts = new double[total * 3]; var nrm = new double[total * 3];
            var tris = new int[pieces.Sum(q => q.T.Length)];
            var start = new int[pieces.Count];
            int at = 0, tat = 0;
            for (int k = 0; k < pieces.Count; k++)
            {
                Piece q = pieces[k];
                start[k] = at;
                Buffer.BlockCopy(q.P, 0, pts, at * 3 * 8, q.P.Length * 8);
                double[] n = q.N ?? Normals.OfFaces(q.P, q.T);
                Buffer.BlockCopy(n, 0, nrm, at * 3 * 8, n.Length * 8);
                for (int i = 0; i < q.T.Length; i++) tris[tat + i] = q.T[i] + at;
                at += q.Verts; tat += q.T.Length;
            }
            double[] stock = p.Points;
            Grid grid = p.Count > 0 ? new Grid(stock) : null;
            var near = new int[total];
            // a lamp glass vertex's place on the game car's glass: three of its vertices and their shares (below)
            var lensMix = new Dictionary<int, KeyValuePair<int[], double[]>>();
            Dictionary<int, List<int>> triOf = null;
            if (grid != null)
                for (int i = 0; i < total; i++) near[i] = grid.Nearest(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2]);
            // among stock vertices at one place, the one whose normal is nearest
            double[] sn = StockNormals(p);
            if (grid != null && sn != null)
                for (int i = 0; i < total; i++)
                {
                    List<int> tie = grid.Ties(near[i]);
                    if (tie.Count < 2) continue;
                    int pick = tie[0]; double bestScore = double.MaxValue;
                    foreach (int t in tie)
                    {
                        double sc = 0.0 - (sn[t * 3] * nrm[i * 3] + sn[t * 3 + 1] * nrm[i * 3 + 1] + sn[t * 3 + 2] * nrm[i * 3 + 2]);
                        if (sc < bestScore) { bestScore = sc; pick = t; }
                    }
                    near[i] = pick;
                }
            // bones. A piece marked rigid moves as one piece on the bone of that kind (door, boot, bonnet) nearest to
            // most of its points, or on the bone it names; other vertices may not take a moving part's bone.
            var skin = new HashSet<int>(new[] { 16, 17, 20, 21 }.Where(p.Slots.ContainsKey));
            var forced = new Dictionary<int, int>();
            var nearSkin = new Dictionary<int, int>();
            if (ctx != null && skin.Count > 0)
            {
                for (int k = 0; k < pieces.Count; k++)
                {
                    Piece q = pieces[k];
                    if (string.IsNullOrEmpty(q.Rigid)) continue;
                    int bone = -1;
                    int[] pane = null; Grid paneGrid = null;
                    if (q.Rigid.StartsWith("bone:"))
                    {
                        string rn = q.Rigid.Substring(5);
                        bone = ctx.Carrier(rn);
                        if (Fitting.Window.IsMatch(rn))
                        {
                            // a door's window: the game car's window of that door, which winds down, and the look of its
                            // pane (the pane's own number: what breaks and what the door's switch moves); a car
                            // without one keeps the glass on the door
                            int[] now = p.BonesAny();
                            var idx = new List<int>();
                            if (bone >= 0 && now != null) for (int s = 0; s < p.Count; s++) if (now[s] == bone) idx.Add(s);
                            if (idx.Count == 0) bone = ctx.Carrier(Fitting.DoorOf(rn));
                            else
                            {
                                var lp = new double[idx.Count * 3];
                                for (int s = 0; s < idx.Count; s++) { lp[s * 3] = stock[idx[s] * 3]; lp[s * 3 + 1] = stock[idx[s] * 3 + 1]; lp[s * 3 + 2] = stock[idx[s] * 3 + 2]; }
                                pane = idx.ToArray(); paneGrid = new Grid(lp);
                            }
                        }
                        if (bone < 0) continue;
                    }
                    else
                    {
                        Kind g;
                        if (!ctx.Kinds.TryGetValue(q.Rigid, out g)) continue;
                        var votes = new Dictionary<int, int>(); var order = new List<int>();
                        int step = Math.Max(1, q.Verts / 300);
                        for (int i = 0; i < q.Verts; i += step)
                        {
                            int v = start[k] + i;
                            int b = g.Bone[g.Grid.Nearest(pts[v * 3], pts[v * 3 + 1], pts[v * 3 + 2])];
                            if (!votes.ContainsKey(b)) { votes[b] = 0; order.Add(b); }
                            votes[b]++;
                        }
                        foreach (int b in order) if (bone < 0 || votes[b] > votes[bone]) bone = b;
                    }
                    if (ctx.Log != null) ctx.Log("   " + q.Name + " -> " + ctx.Names[bone]);
                    for (int i = 0; i < q.Verts; i++)
                    {
                        int v = start[k] + i;
                        forced[v] = bone;
                        if (paneGrid != null) near[v] = pane[paneGrid.Nearest(pts[v * 3], pts[v * 3 + 1], pts[v * 3 + 2])];
                        if (ctx.Panels != null) Panels.Add(ctx.Panels.Model, bone, pts[v * 3], pts[v * 3 + 1], pts[v * 3 + 2]);
                    }
                }
                int[] bonesNow = p.BonesAny();
                // A lamp of the model hangs on the game car's bone for that lamp, and takes its look from the game
                // car's vertices of that lamp, spread over the model's (Lamps.cs).
                var lampFrom = new Dictionary<int, KeyValuePair<int[], Grid>>();
                var lampBox = new Dictionary<int, Box3>();
                for (int k = 0; skin.Contains(20) && bonesNow != null && k < pieces.Count; k++)
                {
                    Piece q = pieces[k];
                    string own = string.IsNullOrEmpty(q.Rigid) ? Lamps.BoneOf(q) : null;
                    if (own == null) continue;
                    if ((q.Name ?? "").Contains(".@side.") && Environment.GetEnvironmentVariable("CZFT_SIDEAS") != null) own = Environment.GetEnvironmentVariable("CZFT_SIDEAS") + (own.EndsWith("lf") || own.EndsWith("lr") ? "l" : "r");
                    bool glass = q.Role == "lens";
                    int tl = 0;
                    foreach (string tv in (Environment.GetEnvironmentVariable("CZFT_LAMPTEST") ?? "").Split(';'))
                    {
                        int eq = tv.IndexOf('='); int n16;
                        if (eq > 0 && (q.Name ?? "").Contains(tv.Substring(0, eq)) && int.TryParse(tv.Substring(eq + 1), System.Globalization.NumberStyles.HexNumber, null, out n16)) tl = n16;
                    }
                    var box = new Box3();
                    for (int i = 0; i < q.Verts; i++) box.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
                    if (ctx.Panels != null)
                    {
                        Box3 all;
                        if (!ctx.Panels.Lamp.TryGetValue(own, out all)) ctx.Panels.Lamp[own] = all = new Box3();
                        // (a side repeater glows with its indicator, but the indicator's light stays at the lamp)
                        if (!(q.Name ?? "").Contains(".@side.")) all.Add(box);
                    }
                    if (q.Role == "trim") continue;          // drawn with its picture: it stays on the body, the lights still go to it
                    int first = ctx.LampBone(Lamps.Wanted(own, glass)), second = -1;
                    // (a car with no middle brake lamp: the model's glows with the tail lamps)
                    if (first < 0 && own == "brakelight_m" && !glass) first = ctx.LampBone(new[] { "taillight_l", "brakelight_l" });
                    // a tail lamp that is the brake lamp too
                    if (!glass && own.StartsWith("taillight_") && !ctx.ModelLamps.Contains("brakelight_" + own.Substring(10)))
                        second = ctx.LampBone(new[] { "brakelight_" + own.Substring(10) });
                    // a head lamp that is the high beam too (the game puts the dipped lamp out when the high beam is on)
                    else if (!glass && (own == "headlight_l" || own == "headlight_r") && !ctx.ModelLamps.Contains("headlight_hi_" + own.Substring(10)))
                        second = ctx.LampBone(new[] { "headlight_hi_" + own.Substring(10) });
                    if (first < 0)
                    {
                        // no bone of the car for it: it hangs on the body and does not glow for another lamp
                        if (!glass) for (int i = 0; i < q.Verts; i++) forced[start[k] + i] = ctx.Still;
                        // (a glass with no lamp glass of the car to look like is folded away: the lamp's own face shows)
                        else for (int i = 1; i < q.Verts; i++) { int v = start[k] + i, v0 = start[k]; pts[v * 3] = pts[v0 * 3]; pts[v * 3 + 1] = pts[v0 * 3 + 1]; pts[v * 3 + 2] = pts[v0 * 3 + 2]; }
                        ctx.LampsOff += q.Verts;
                        if (ctx.Log != null) ctx.Log("   lamp " + own + ": this car has no bone for it on the body");
                        continue;
                    }
                    if (second == first) second = -1;
                    int axis = box.Hi[0] - box.Lo[0] >= box.Hi[2] - box.Lo[2] ? 0 : 2;
                    double mid = (box.Lo[axis] + box.Hi[axis]) / 2;
                    if (ctx.Log != null) ctx.Log("   lamp " + own + " -> " + ctx.Names[first] + (second >= 0 ? " and " + ctx.Names[second] : ""));
                    for (int i = 0; i < q.Verts; i++)
                    {
                        int v = start[k] + i;
                        // (the half nearer the middle of the car brakes, the same on both sides)
                        int bone = second >= 0 && (axis == 0 ? Math.Abs(pts[v * 3]) < Math.Abs(mid) : pts[v * 3 + 2] < mid) ? second : first;
                        forced[v] = bone; ctx.LampsOn++;
                        KeyValuePair<int[], Grid> from;
                        // A lamp of the game car holds a bulb with two filaments (slot 26's third byte 1 and 2, the
                        // same little mesh in every lamp; 0 is its dark base). Taken by the nearest vertex, most of the
                        // model's lamp got the dark base and never lit. Half the lamp takes one filament, half the other.
                        int half = tl != 0 || glass ? 0 : (axis == 0 ? Math.Abs(pts[v * 3]) < Math.Abs(mid) : pts[v * 3 + 2] < mid) ? 2 : 1;
                        int fkey = bone + tl * 65536 + (half << 28);
                        if (!lampFrom.TryGetValue(fkey, out from))
                        {
                            // the car's vertices of this lamp in this part, else of a lamp of its kind
                            var idx = new List<int>();
                            for (int s = 0; s < p.Count; s++) if (bonesNow[s] == bone) idx.Add(s);
                            // (a lamp's glass with none of this lamp's glass in the part would take another lamp's: a rear
                            // lamp under the smoked glass of the middle brake lamp. Left as none: the piece is folded away
                            // below and the lamp's own face shows)
                            if (idx.Count == 0 && !glass)
                                for (int s = 0; s < p.Count; s++)
                                    if (bonesNow[s] >= 0 && bonesNow[s] < ctx.Names.Count && Lamps.Kind(ctx.Names[bonesNow[s]]) == Lamps.Kind(ctx.Names[bone])
                                        && ctx.Names[bonesNow[s]].EndsWith("_glass") == glass) idx.Add(s);
                            // the lamp's glowing face only (the look most of the bone's other vertices carry), not its
                            // housing: the model's lamp glows all over
                            if (tl != 0)
                            {
                                idx.Clear();
                                // (two digits: a look; six: a look and the last two bytes of slot 26)
                                for (int s = 0; s < p.Count; s++)
                                    if (tl <= 0xff ? p.Raw[24][s * 4 + 3] == tl
                                        : p.Raw[24][s * 4 + 3] == (tl >> 16) && p.Slots.ContainsKey(26) && p.Raw[26][s * 4 + 2] == ((tl >> 8) & 0xff) && p.Raw[26][s * 4 + 3] == (tl & 0xff)) idx.Add(s);
                                if (ctx.Log != null) ctx.Log("   test: look " + tl.ToString("x") + " from " + idx.Count + " vertices");
                            }
                            else if (!glass && ctx.HasGlow && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4)
                            {
                                var face = idx.Where(s => BitConverter.ToUInt32(p.Raw[24], s * 4) != ctx.GlowLook)
                                              .GroupBy(s => BitConverter.ToUInt32(p.Raw[24], s * 4)).OrderByDescending(g => g.Count()).FirstOrDefault();
                                if (face != null) idx = face.ToList();
                                if (p.Slots.ContainsKey(26) && p.Slots[26].Size == 4)
                                {
                                    var lit = idx.Where(s => p.Raw[26][s * 4 + 2] == half).ToList();
                                    if (lit.Count == 0) lit = idx.Where(s => p.Raw[26][s * 4 + 2] != 0).ToList();
                                    if (lit.Count > 0) idx = lit;
                                    if (ctx.Log != null) ctx.Log("   lamp " + own + ": filament " + half + " from " + lit.Count + " vertices");
                                }
                            }
                            Grid lg = null; var lb = new Box3();
                            if (idx.Count > 0)
                            {
                                var lp = new double[idx.Count * 3];
                                for (int s = 0; s < idx.Count; s++)
                                {
                                    lp[s * 3] = stock[idx[s] * 3]; lp[s * 3 + 1] = stock[idx[s] * 3 + 1]; lp[s * 3 + 2] = stock[idx[s] * 3 + 2];
                                    lb.Add(lp[s * 3], lp[s * 3 + 1], lp[s * 3 + 2]);
                                }
                                lg = new Grid(lp);
                            }
                            lampFrom[fkey] = from = new KeyValuePair<int[], Grid>(idx.ToArray(), lg); lampBox[fkey] = lb;
                        }
                        if (from.Value == null)
                        {
                            if (glass) { int v0 = start[k]; pts[v * 3] = pts[v0 * 3]; pts[v * 3 + 1] = pts[v0 * 3 + 1]; pts[v * 3 + 2] = pts[v0 * 3 + 2]; }
                            continue;
                        }
                        Box3 sb = lampBox[fkey];
                        var m = new double[3];
                        for (int a = 0; a < 3; a++)
                        {
                            double wide = box.Hi[a] - box.Lo[a];
                            double t = wide > 1e-4 ? (pts[v * 3 + a] - box.Lo[a]) / wide : 0.5;
                            m[a] = sb.Lo[a] + t * (sb.Hi[a] - sb.Lo[a]);
                        }
                        near[v] = from.Key[from.Value.Nearest(m[0], m[1], m[2])];
                        // The game's lamp glass is drawn through its picture coordinates (how see-through it is, its
                        // pattern). Copied whole from the nearest vertex, every triangle of the model's glass had one
                        // coordinate at its three corners: a flat patch, "a sticker", not glass. Each vertex takes its
                        // coordinates from its own place on the game car's glass, between three of its vertices.
                        if (glass && p.Tris != null && Environment.GetEnvironmentVariable("CZFT_NOLENSMIX") == null)
                        {
                            if (triOf == null)
                            {
                                triOf = new Dictionary<int, List<int>>();
                                for (int t = 0; t + 2 < p.Tris.Length; t += 3)
                                    for (int c = 0; c < 3; c++)
                                    {
                                        List<int> l;
                                        if (!triOf.TryGetValue(p.Tris[t + c], out l)) triOf[p.Tris[t + c]] = l = new List<int>();
                                        l.Add(t);
                                    }
                            }
                            List<int> ts; double best = double.MaxValue; int[] bi = null; double[] bw = null;
                            if (triOf.TryGetValue(near[v], out ts))
                                foreach (int t in ts)
                                {
                                    double[] w = new double[3];
                                    double d = OnTriangle(m, stock, p.Tris[t], p.Tris[t + 1], p.Tris[t + 2], w);
                                    if (d < best) { best = d; bi = new[] { p.Tris[t], p.Tris[t + 1], p.Tris[t + 2] }; bw = w; }
                                }
                            if (bi != null) lensMix[v] = new KeyValuePair<int[], double[]>(bi, bw);
                        }
                    }
                }
                if (ctx.BodyCells != null && skin.Contains(20)) { }        // bones and grid places are set together below
                else if (bonesNow != null && grid != null)
                {
                    var allowed = new List<int>();
                    for (int k = 0; k < p.Count; k++) if (!ctx.Loose(bonesNow[k])) allowed.Add(k);
                    Grid agrid = null;
                    if (allowed.Count > 0)
                    {
                        var ap = new double[allowed.Count * 3];
                        for (int k = 0; k < allowed.Count; k++) { ap[k * 3] = stock[allowed[k] * 3]; ap[k * 3 + 1] = stock[allowed[k] * 3 + 1]; ap[k * 3 + 2] = stock[allowed[k] * 3 + 2]; }
                        agrid = new Grid(ap);
                    }
                    for (int i = 0; i < total; i++)
                    {
                        if (forced.ContainsKey(i) || !ctx.Loose(bonesNow[near[i]])) continue;
                        if (agrid != null) nearSkin[i] = allowed[agrid.Nearest(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2])];
                        else forced[i] = ctx.Still;
                    }
                }
            }
            var raw = new Dictionary<int, byte[]>();
            foreach (var kv in p.Slots)
            {
                int size = kv.Value.Size;
                byte[] old = p.Raw[kv.Key];
                var b = new byte[total * size];
                bool sk = skin.Contains(kv.Key);
                if (grid != null)
                    for (int i = 0; i < total; i++)
                    {
                        int src = near[i], alt;
                        if (sk && nearSkin.TryGetValue(i, out alt)) src = alt;
                        Buffer.BlockCopy(old, src * size, b, i * size, size);
                    }
                raw[kv.Key] = b;
            }
            foreach (var mx in lensMix)
                foreach (int sl in new[] { 28, 29, 30, 31 })
                {
                    if (!p.Slots.ContainsKey(sl) || p.Slots[sl].Size != 4) continue;
                    for (int c = 0; c < 2; c++)
                    {
                        double sum = 0;
                        for (int j = 0; j < 3; j++) sum += mx.Value.Value[j] * BitConverter.ToInt16(p.Raw[sl], mx.Value.Key[j] * 4 + c * 2);
                        short val = (short)Math.Max(-32768, Math.Min(32767, Math.Round(sum)));
                        raw[sl][mx.Key * 4 + c * 2] = (byte)(val & 0xff); raw[sl][mx.Key * 4 + c * 2 + 1] = (byte)((val >> 8) & 0xff);
                    }
                }
            if (ctx != null && ctx.LampLook.Count > 0 && grid != null && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4)
            {
                var plain = new List<int>();
                for (int k = 0; k < p.Count; k++) if (!ctx.LampLook.Contains(BitConverter.ToUInt32(p.Raw[24], k * 4))) plain.Add(k);
                Grid pgrid = null;
                var look = new[] { 24, 25, 26, 28, 29, 30, 31 }.Where(p.Slots.ContainsKey).ToArray();
                for (int k = 0; k < pieces.Count && plain.Count > 0; k++)
                {
                    if (Lamps.Glows(pieces[k])) continue;
                    for (int i = start[k]; i < start[k] + pieces[k].Verts; i++)
                    {
                        if (!ctx.LampLook.Contains(BitConverter.ToUInt32(raw[24], i * 4))) continue;
                        if (pgrid == null)
                        {
                            var pp = new double[plain.Count * 3];
                            for (int j = 0; j < plain.Count; j++) { pp[j * 3] = stock[plain[j] * 3]; pp[j * 3 + 1] = stock[plain[j] * 3 + 1]; pp[j * 3 + 2] = stock[plain[j] * 3 + 2]; }
                            pgrid = new Grid(pp);
                        }
                        int src = plain[pgrid.Nearest(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2])];
                        foreach (int sl in look) Buffer.BlockCopy(p.Raw[sl], src * p.Slots[sl].Size, raw[sl], i * p.Slots[sl].Size, p.Slots[sl].Size);
                        ctx.LampLookFixed++;
                    }
                }
            }
            if (skin.Contains(20)) foreach (var kv in forced) SetBone(p, raw, kv.Key, kv.Value);
            if (ctx != null && ctx.BodyCells != null && skin.Contains(20))
            {
                bool cells = p.Slots.ContainsKey(33) && p.Slots[33].Size == 8;
                int[] bonesNow = p.BonesAny();
                // this part's own vertices that stand still in the bodyshell's cells (any that stand still, when the
                // part has no dent grid); a part with none takes the whole car's
                var inBody = new List<int>(); var still = new List<int>();
                if (bonesNow != null)
                    for (int k = 0; k < p.Count; k++)
                    {
                        if (ctx.Loose(bonesNow[k])) continue;
                        still.Add(k);
                        if (cells && ctx.BodyCells.Contains(BitConverter.ToUInt16(p.Raw[33], k * 8))) inBody.Add(k);
                    }
                List<int> own = cells ? inBody : still;
                Grid ogrid = null;
                if (own.Count > 0)
                {
                    var op = new double[own.Count * 3];
                    for (int k = 0; k < own.Count; k++) { op[k * 3] = stock[own[k] * 3]; op[k * 3 + 1] = stock[own[k] * 3 + 1]; op[k * 3 + 2] = stock[own[k] * 3 + 2]; }
                    ogrid = new Grid(op);
                }
                for (int i = 0; i < total; i++)
                {
                    double x = pts[i * 3], y = pts[i * 3 + 1], z = pts[i * 3 + 2];
                    int bone;
                    if (forced.TryGetValue(i, out bone))
                    {
                        Anchors on;
                        if (cells && ctx.OfBone.TryGetValue(bone, out on) && on.Grid != null) Zft.Put64(raw[33], i * 8, on.Cell[on.Grid.Nearest(x, y, z)]);
                    }
                    else if (ogrid != null)
                    {
                        int src = own[ogrid.Nearest(x, y, z)];
                        if (src == near[i]) continue;
                        foreach (int s in skin) Buffer.BlockCopy(p.Raw[s], src * p.Slots[s].Size, raw[s], i * p.Slots[s].Size, p.Slots[s].Size);
                        if (cells) Buffer.BlockCopy(p.Raw[33], src * 8, raw[33], i * 8, 8);
                    }
                    else if (ctx.Body.Grid != null)
                    {
                        int src = ctx.Body.Grid.Nearest(x, y, z);
                        if (SetBone(p, raw, i, ctx.Body.Bone[src]) && cells) Zft.Put64(raw[33], i * 8, ctx.Body.Cell[src]);
                    }
                }
            }
            // Every vertex's own place in the crash cage, in the group of cells its bone uses: the point it is at, or
            // the nearest point of those cells where the model reaches outside them. A vertex of a bone the cage
            // does not hold (a steering wheel, a wiper) rides that bone.
            if (ctx != null && ctx.Cage != null && skin.Contains(20) && p.Slots.ContainsKey(33) && p.Slots[33].Size == 8)
            {
                int[] bone = MainBones(p.Slots[20].Size, raw[20], total);
                var uvw = new double[3];
                for (int i = 0; bone != null && i < total; i++)
                {
                    int g, cell = -1; double off = 0;
                    if (ctx.GroupOf.TryGetValue(bone[i], out g)) cell = ctx.Cage.Best(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2], ctx.CageCells[g], uvw, out off);
                    if (cell >= 0)
                    {
                        Zft.Put64(raw[33], i * 8, Cage.InCell(cell, uvw));
                        if (off <= Cage.Near) ctx.InCage++; else ctx.Outside++;
                    }
                    else
                    {
                        Zft.Put64(raw[33], i * 8, Cage.OnBone(bone[i], pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2]));
                        ctx.Riding++;
                    }
                }
            }
            // A part whose vertices name no bone is the body itself: each takes its place in the bodyshell's group
            // of cells. (Left with the place of the game car's nearest vertex, the far ends of a longer body held
            // on to cells in the middle of the car and did not dent.)
            else if (ctx != null && ctx.Cage != null && !p.Slots.ContainsKey(20) && p.Slots.ContainsKey(33) && p.Slots[33].Size == 8 && ctx.GroupOf.ContainsKey(ctx.Still))
            {
                List<int> body = ctx.CageCells[ctx.GroupOf[ctx.Still]];
                var uvw = new double[3];
                for (int i = 0; i < total; i++)
                {
                    double off;
                    int cell = ctx.Cage.Best(pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2], body, uvw, out off);
                    if (cell < 0) continue;
                    Zft.Put64(raw[33], i * 8, Cage.InCell(cell, uvw));
                    if (off <= Cage.Near) ctx.InCage++; else ctx.Outside++;
                }
            }
            // position
            Slot ps = p.Slots[0];
            if (ps.Size == 8 && ps.Fmt == 0x10)
            {
                byte[] head;
                raw[0] = Zft.PackPositions(pts, out head);
                var h = (byte[])p.Header.Clone();
                Buffer.BlockCopy(head, 0, h, 0x60, 0x20);
                p.Header = h;
            }
            else if (ps.Size == 12 && ps.Fmt == 6)
            {
                var b = new byte[total * 12];
                for (int i = 0; i < total * 3; i++) Zft.PutF(b, i * 4, pts[i]);
                raw[0] = b;
            }
            // normal
            if (p.Slots.ContainsKey(4) && p.Slots[4].Size == 4 && p.Slots[4].Fmt == 0x29)
            {
                byte[] b = raw[4];
                for (int i = 0; i < total; i++)
                    Zft.Put32(b, i * 4, OctWord(nrm[i * 3], nrm[i * 3 + 1], nrm[i * 3 + 2], BitConverter.ToUInt32(b, i * 4)));
            }
            p.Raw = raw; p.Points = pts; p.Tris = tris; p.Count = total; p.Changed = true;
        }

        // A kept part with the engine room pressed under the model's bonnet (Bay.cs).
        // The part is emptied and takes the engine of Bay.Motor: every vertex with all it carries (its look numbers,
        // its places on the pictures), brought to where the base car's engine was: the same middle, the same top.
        // Each vertex rides the bone of the same name. False: nothing of that car's engine fits this part.
        static bool EngineSwap(Part p, int lod, Box3 baseBox, Ctx ctx, Action<string> log)
        {
            Stock m = Bay.Motor;
            List<Bone> mb = Zft.Bones(m.Res, m.Drawable);
            int far = m.Parts.Max(gp => gp.Key.Lod), from = Math.Min(lod, far);
            int fallback = ctx.Names.IndexOf("engine_mesh");
            if (fallback < 0) fallback = ctx.Names.IndexOf(Bay.Engine);
            if (fallback < 0 || baseBox == null || baseBox.Count == 0) return false;
            int[] copied = p.Slots.Keys.Where(k => k != 0 && k != 16 && k != 17 && k != 20 && k != 21).ToArray();
            var pts = new List<double>(); var tris = new List<int>(); var bone = new List<int>();
            var src = new List<KeyValuePair<Part, int>>();
            var box = new Box3(); var room = new Box3();
            foreach (var gp in m.Parts)
            {
                Part sp = gp.Value; int[] bb = gp.Key.Lod != from || sp.Count == 0 || sp.Points == null ? null : sp.BonesAny();
                for (int i = 0; bb != null && i < sp.Count; i++)
                    if (bb[i] >= 0 && bb[i] < mb.Count && Bay.Motor_(mb[bb[i]].Name)) room.Add(sp.Points[i * 3], sp.Points[i * 3 + 1], sp.Points[i * 3 + 2]);
            }
            foreach (var gp in m.Parts)
            {
                Part sp = gp.Value;
                if (gp.Key.Lod != from || sp.Count == 0 || sp.Tris == null || sp.Points == null) continue;
                if (!Texturing.Generic(Zft.ShaderHash(m.Res, m.Drawable, gp.Key.Shader))) continue;
                int[] bb = sp.BonesAny();
                if (bb == null) continue;
                // (a place on the pictures kept another way in that car's part: its next one is the same thing here)
                Func<int, int> twin = k => sp.Slots.ContainsKey(k) && sp.Slots[k].Size == p.Slots[k].Size && sp.Slots[k].Fmt == p.Slots[k].Fmt ? k
                                         : k == 30 && sp.Slots.ContainsKey(31) && sp.Slots[31].Size == p.Slots[k].Size ? 31
                                         : k == 31 && sp.Slots.ContainsKey(30) && sp.Slots[30].Size == p.Slots[k].Size ? 30 : -1;
                if (copied.Any(k => twin(k) < 0)) continue;
                var map = new Dictionary<int, int>();
                for (int t = 0; t + 2 < sp.Tris.Length; t += 3)
                {
                    int b = Bay.TriBone(bb, sp.Tris, t);
                    if (b < 0 || b >= mb.Count) continue;
                    // (the engine itself, and the hoses on the bay's own soft bones that lie in the engine's room)
                    bool hose = !Bay.Motor_(mb[b].Name) && mb[b].Name.StartsWith("deform_skinbone") && room.Count > 0;
                    for (int k = 0; hose && k < 3; k++)
                    {
                        int hv = sp.Tris[t + k] * 3;
                        for (int a3 = 0; a3 < 3; a3++) if (sp.Points[hv + a3] < room.Lo[a3] - 0.05 || sp.Points[hv + a3] > room.Hi[a3] + 0.05) hose = false;
                    }
                    if (!Bay.Motor_(mb[b].Name) && !hose) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = sp.Tris[t + k], to;
                        if (!map.TryGetValue(v, out to))
                        {
                            map[v] = to = bone.Count;
                            pts.Add(sp.Points[v * 3]); pts.Add(sp.Points[v * 3 + 1]); pts.Add(sp.Points[v * 3 + 2]);
                            if (!hose) box.Add(sp.Points[v * 3], sp.Points[v * 3 + 1], sp.Points[v * 3 + 2]);
                            int vb = bb[v] >= 0 && bb[v] < mb.Count ? ctx.Names.IndexOf(mb[bb[v]].Name) : -1;
                            bone.Add(vb >= 0 ? vb : fallback);
                            src.Add(new KeyValuePair<Part, int>(sp, v));
                        }
                        tris.Add(to);
                    }
                }
            }
            if (bone.Count < 3 || bone.Count > 60000) return false;
            // (the same middle across, the same front end behind the grille, the same top under the bonnet)
            double dx = (baseBox.Lo[0] + baseBox.Hi[0]) / 2 - (box.Lo[0] + box.Hi[0]) / 2, dy = baseBox.Hi[1] - box.Hi[1], dz = baseBox.Hi[2] - box.Hi[2];
            if (Environment.GetEnvironmentVariable("CZFT_NOTUB") == null) Tub(box, pts, tris, bone, src, ctx, fallback);
            int n = bone.Count;
            if (lod == 0)
            {
                // the fan turns about its own bone: the bone goes to where that car's fan now is
                Bay.MotorBones = new Dictionary<string, double[]>();
                foreach (Bone fb in mb.Where(x => x.Name.StartsWith("engine_fan") && ctx.Names.Contains(x.Name)))
                    Bay.MotorBones[fb.Name] = new[] { Math.Round(fb.Pos[0] + dx, 4), Math.Round(fb.Pos[1] + dy, 4), Math.Round(fb.Pos[2] + dz, 4) };
            }
            var P = pts.ToArray();
            for (int i = 0; i < n; i++) { P[i * 3] += dx; P[i * 3 + 1] += dy; P[i * 3 + 2] += dz; }
            var raw = new Dictionary<int, byte[]>();
            foreach (var kv in p.Slots) raw[kv.Key] = new byte[kv.Value.Size * n];
            for (int i = 0; i < n; i++)
            {
                Part sp = src[i].Key; int v = src[i].Value;
                foreach (int k in copied)
                {
                    int size = p.Slots[k].Size;
                    int sk = sp.Slots.ContainsKey(k) && sp.Slots[k].Size == size && sp.Slots[k].Fmt == p.Slots[k].Fmt ? k : k == 30 ? 31 : 30;
                    Buffer.BlockCopy(sp.Raw[sk], v * size, raw[k], i * size, size);
                }
            }
            // (what of that car's engine runs on behind the base car's engine, its gearbox under the floor, is left
            // out: this car's cabin floor is the model's own)
            {
                var kept = new List<int>(tris.Count); double back = baseBox.Lo[1] - 0.15;
                for (int t = 0; t + 2 < tris.Count; t += 3)
                    if (P[tris[t] * 3 + 1] >= back || P[tris[t + 1] * 3 + 1] >= back || P[tris[t + 2] * 3 + 1] >= back) { kept.Add(tris[t]); kept.Add(tris[t + 1]); kept.Add(tris[t + 2]); }
                if (kept.Count >= 3) tris = kept;
            }
            p.Count = n; p.Points = P; p.Tris = tris.ToArray(); p.Changed = true;
            foreach (var kv in raw) p.Raw[kv.Key] = kv.Value;
            for (int i = 0; i < n; i++) if (!SetBone(p, p.Raw, i, bone[i])) SetBone(p, p.Raw, i, fallback);
            byte[] head;
            p.Raw[0] = Zft.PackPositions(P, out head);
            var h = (byte[])p.Header.Clone();
            Buffer.BlockCopy(head, 0, h, 0x60, 0x20);
            p.Header = h;
            if (log != null) log(string.Format(" engine: the shape of {0}'s engine, {1} triangles, moved {2:0.00} {3:0.00} {4:0.00} to where the base car's engine was", m.Name, tris.Count / 3, dx, dy, dz));
            return true;
        }

        // The engine's room. A model has nothing under its bonnet: with the bonnet up, the road and the front wheels
        // showed around the engine. A plain open box goes round it (a floor and four walls, between the front
        // wheels), made of the engine's own commonest stuff, each face from an engine vertex that faces its way.
        // The nearest point of a triangle to m: its distance squared, and the three corners' shares of it in w.
        static double OnTriangle(double[] m, double[] pts, int ia, int ib, int ic, double[] w)
        {
            double[] a = { pts[ia * 3], pts[ia * 3 + 1], pts[ia * 3 + 2] }, b = { pts[ib * 3], pts[ib * 3 + 1], pts[ib * 3 + 2] }, c = { pts[ic * 3], pts[ic * 3 + 1], pts[ic * 3 + 2] };
            Func<double[], double[], double[]> sub = (x, y) => new[] { x[0] - y[0], x[1] - y[1], x[2] - y[2] };
            Func<double[], double[], double> dot = (x, y) => x[0] * y[0] + x[1] * y[1] + x[2] * y[2];
            double[] ab = sub(b, a), ac = sub(c, a), ap = sub(m, a);
            double d1 = dot(ab, ap), d2 = dot(ac, ap);
            double[] bp = sub(m, b); double d3 = dot(ab, bp), d4 = dot(ac, bp);
            double[] cp = sub(m, c); double d5 = dot(ab, cp), d6 = dot(ac, cp);
            double vc = d1 * d4 - d3 * d2, vb = d5 * d2 - d1 * d6, va = d3 * d6 - d5 * d4;
            if (d1 <= 0 && d2 <= 0) { w[0] = 1; w[1] = 0; w[2] = 0; }
            else if (d3 >= 0 && d4 <= d3) { w[0] = 0; w[1] = 1; w[2] = 0; }
            else if (vc <= 0 && d1 >= 0 && d3 <= 0) { double t = d1 / (d1 - d3); w[0] = 1 - t; w[1] = t; w[2] = 0; }
            else if (d6 >= 0 && d5 <= d6) { w[0] = 0; w[1] = 0; w[2] = 1; }
            else if (vb <= 0 && d2 >= 0 && d6 <= 0) { double t = d2 / (d2 - d6); w[0] = 1 - t; w[1] = 0; w[2] = t; }
            else if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { double t = (d4 - d3) / ((d4 - d3) + (d5 - d6)); w[0] = 0; w[1] = 1 - t; w[2] = t; }
            else { double den = 1 / (va + vb + vc); w[1] = vb * den; w[2] = vc * den; w[0] = 1 - w[1] - w[2]; }
            double dx = m[0] - (a[0] * w[0] + b[0] * w[1] + c[0] * w[2]), dy = m[1] - (a[1] * w[0] + b[1] * w[1] + c[1] * w[2]), dz = m[2] - (a[2] * w[0] + b[2] * w[1] + c[2] * w[2]);
            return dx * dx + dy * dy + dz * dz;
        }

        static void Tub(Box3 box, List<double> pts, List<int> tris, List<int> bone, List<KeyValuePair<Part, int>> src, Ctx ctx, int fallback)
        {
            if (box.Count == 0 || src.Count == 0) return;
            var zones = new Dictionary<byte, int>();
            Func<KeyValuePair<Part, int>, byte> zoneOf = e => { Slot z = e.Key.Slots[24]; return e.Key.Raw[24][e.Value * z.Size + z.Size - 1]; };
            foreach (var e in src) { if (!e.Key.Slots.ContainsKey(24)) return; byte z = zoneOf(e); zones[z] = (zones.ContainsKey(z) ? zones[z] : 0) + 1; }
            byte most = zones.OrderByDescending(kv => kv.Value).First().Key;
            var normals = new Dictionary<Part, double[]>();
            Func<double, double, double, KeyValuePair<Part, int>> facing = (nx, ny, nz) =>
            {
                var best = src[0]; double bd = -2;
                foreach (var e in src)
                {
                    if (zoneOf(e) != most) continue;
                    double[] N;
                    if (!normals.TryGetValue(e.Key, out N)) normals[e.Key] = N = StockNormals(e.Key);
                    if (N == null) continue;
                    double d = N[e.Value * 3] * nx + N[e.Value * 3 + 1] * ny + N[e.Value * 3 + 2] * nz;
                    if (d > bd) { bd = d; best = e; }
                }
                return best;
            };
            double cx = (box.Lo[0] + box.Hi[0]) / 2, hw = (box.Hi[0] - box.Lo[0]) / 2 + 0.12;
            // (inside the front wheels: they turn)
            int wl = ctx.Names.IndexOf("wheel_lf");
            if (wl >= 0 && ctx.Bones != null && wl < ctx.Bones.Count) hw = Math.Max((box.Hi[0] - box.Lo[0]) / 2 + 0.02, Math.Min(hw, Math.Abs(ctx.Bones[wl].Pos[0]) - 0.26));
            double x0 = cx - hw, x1 = cx + hw, y0 = box.Lo[1] - 0.05, y1 = box.Hi[1] + 0.03, z0 = box.Lo[2] - 0.03, z1 = box.Hi[2] - 0.08;
            int shell = ctx.Names.IndexOf("bodyshell");
            if (shell < 0) shell = fallback;
            Action<double[], double, double, double> face = (q, nx, ny, nz) =>
            {
                var from = facing(nx, ny, nz); int at = bone.Count;
                for (int i = 0; i < 4; i++) { pts.Add(q[i * 3]); pts.Add(q[i * 3 + 1]); pts.Add(q[i * 3 + 2]); bone.Add(shell); src.Add(from); }
                // (both ways round: seen from inside whichever way the game culls)
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }) tris.Add(at + k);
            };
            face(new[] { x0, y0, z0, x1, y0, z0, x1, y1, z0, x0, y1, z0 }, 0, 0, 1);
            face(new[] { x0, y0, z0, x0, y1, z0, x0, y1, z1, x0, y0, z1 }, 1, 0, 0);
            face(new[] { x1, y0, z0, x1, y1, z0, x1, y1, z1, x1, y0, z1 }, -1, 0, 0);
            face(new[] { x0, y0, z0, x1, y0, z0, x1, y0, z1, x0, y0, z1 }, 0, 1, 0);
            // (no wall at the front: behind the grille it showed as a black board once a crash took the bumper off)
        }

        static void PressBay(Part p, BayPlan plan)
        {
            double[] pts = Bay.Press(p, plan);
            if (pts == null) return;
            Slot ps = p.Slots[0];
            if (ps.Size == 8 && ps.Fmt == 0x10)
            {
                byte[] head;
                p.Raw[0] = Zft.PackPositions(pts, out head);
                var h = (byte[])p.Header.Clone();
                Buffer.BlockCopy(head, 0, h, 0x60, 0x20);
                p.Header = h;
            }
            else if (ps.Size == 12 && ps.Fmt == 6)
            {
                var b = new byte[p.Count * 12];
                for (int i = 0; i < p.Count * 3; i++) Zft.PutF(b, i * 4, pts[i]);
                p.Raw[0] = b;
            }
            else return;
            p.Points = pts; p.Changed = true;
        }

        // The far file keeps the game car's shape, and the game draws that file's lamps from near too, over the
        // nearer files: the game car's lamps would glow on the new body, where the model has none. Its triangles
        // on lamp bones are taken out (the model's own lamps, in the nearer files, are what glows). Null when the
        // file has none.
        static readonly Regex LampBone = new Regex(@"(light|indicator)", RegexOptions.IgnoreCase);
        public static byte[] NoLamps(byte[] d, int virt, ref byte[] rsc, Action<string> log)
        {
            var r = new Res(d, virt);
            int dr = Zft.Drawable(r);
            var names = Zft.Bones(r, dr).Select(b => b.Name).ToList();
            var stock = Zft.AllGeometries(r, dr).Select(g => new KeyValuePair<Geometry, Part>(g, Part.Read(r, g))).ToList();
            int gone = 0;
            foreach (var gp in stock)
            {
                Part p = gp.Value;
                int[] bb = p.BonesAny();
                if (bb == null || p.Tris == null || p.Count == 0) continue;
                var left = new List<int>(p.Tris.Length);
                for (int t = 0; t + 2 < p.Tris.Length; t += 3)
                {
                    int n = 0;
                    for (int k = 0; k < 3; k++) { int b = bb[p.Tris[t + k]]; if (b >= 0 && b < names.Count && LampBone.IsMatch(names[b]) && !names[b].StartsWith("interior")) n++; }
                    if (n == 3) { gone++; continue; }
                    left.Add(p.Tris[t]); left.Add(p.Tris[t + 1]); left.Add(p.Tris[t + 2]);
                }
                if (left.Count == p.Tris.Length) continue;
                if (left.Count == 0) p.Clear(); else { p.Tris = left.ToArray(); p.Changed = true; }
            }
            if (gone == 0) return null;
            if (log != null) log(" the game car's lamps of this file: " + gone + " triangles taken out");
            double[] lo, hi;
            return Zft.Rebuild(d, virt, ref rsc, stock, out lo, out hi);
        }

        // The car file: the game car's own, with the parts the pieces name replaced, the parts in keep left as
        // they are, and the others emptied. Returns the bytes of a loose resource's body and the new location record.
        public static byte[] Build(byte[] d, int virt, ref byte[] rsc, List<Piece> pieces, HashSet<string> keep, List<FlatSpec> flat,
                                   Action<string> log, out double[] boxLo, out double[] boxHi, out int used, Texturing tex = null, Cage cage = null,
                                   Panels panels = null)
        {
            var r = new Res(d, virt);
            int dr = Zft.Drawable(r);
            var names = Zft.Bones(r, dr).Select(b => b.Name).ToList();
            var geoms = Zft.AllGeometries(r, dr);
            var stock = geoms.Select(g => new KeyValuePair<Geometry, Part>(g, Part.Read(r, g))).ToList();
            var ctx = new Ctx { Names = names, Log = log, Bones = Zft.Bones(r, dr), Panels = panels };
            LiverySurface livery = LiverySurface.Of(stock);
            string shotDir = Environment.GetEnvironmentVariable("CZFT_LIVERY_SHOT");
            List<double[]> shots = string.IsNullOrEmpty(shotDir) || livery == null ? null : new List<double[]>();
            if (shots != null) LiverySurface.Shot(System.IO.Path.Combine(shotDir, "game-" + stock.Count + ".png"), livery.Own());
            if (log != null && livery != null) log(" liveries: " + livery.Count + " triangles of the game car wear them");
            BayPlan bay = Bay.Plan(stock.Where(gp => gp.Key.Lod == 0).Select(gp => gp.Value), ctx.Bones, pieces);
            foreach (var gp in stock)
            {
                int[] bb = gp.Value.BonesAny();
                if (bb == null) continue;
                foreach (int b in bb) { int n; ctx.Uses.TryGetValue(b, out n); ctx.Uses[b] = n + 1; }
                if (panels != null && gp.Key.Lod == 0)
                    for (int k = 0; k < gp.Value.Count; k++) Panels.Add(panels.Stock, bb[k], gp.Value.Points[k * 3], gp.Value.Points[k * 3 + 1], gp.Value.Points[k * 3 + 2]);
            }
            var kinds = new[] { new[] { "door", @"^door_[dp]side_[fr]$" }, new[] { "boot", @"^boot(_?mesh)?$" }, new[] { "bonnet", @"^bonnet(_?mesh)?$" } };
            foreach (var kr in kinds)
            {
                var kind = new Kind();
                var rx = new Regex(kr[1]);
                foreach (var gp in stock)
                {
                    int[] bb = gp.Value.BonesAny();
                    if (bb == null) continue;
                    for (int k = 0; k < gp.Value.Count; k++)
                    {
                        if (bb[k] >= names.Count || !rx.IsMatch(names[bb[k]])) continue;
                        kind.Pts.Add(gp.Value.Points[k * 3]); kind.Pts.Add(gp.Value.Points[k * 3 + 1]); kind.Pts.Add(gp.Value.Points[k * 3 + 2]);
                        kind.Bone.Add(bb[k]);
                    }
                }
                if (kind.Bone.Count == 0) continue;
                kind.Grid = new Grid(kind.Pts.ToArray());
                ctx.Kinds[kr[0]] = kind;
            }
            // Bones that move in the game: only a piece that is that panel may hang on one. The rest of the body takes
            // the bone of the nearest vertex that stands still, or it would open with a door, turn with the steering
            // wheel or travel with a wheel (and go with it when the wheels are moved to the model's axles).
            var moving = new Regex(@"^(door_[dp]side_[fr]|door_extra_.*|doorcard_.*|boot(_?mesh)?|window_[lr][fr]|steering.*|wiper.*|gas|brake|clutch|shifter.*|handbrake|sunvisor.*|needle.*|wheel_.*|hub_.*|suspension_.*|sus_.*)$");
            var bonnet = new Regex(@"^bonnet(_?mesh)?$");
            bool ownBonnet = pieces.Any(q => q.Rigid != null && q.Rigid.Contains("bonnet"));
            ctx.Moving = new bool[names.Count];
            int[][] axleRoots = Zft.AxleRoots(ctx.Bones);
            for (int i = 0; i < names.Count; i++)
                ctx.Moving[i] = moving.IsMatch(names[i]) || (ownBonnet && bonnet.IsMatch(names[i]))
                    || (axleRoots != null && (Zft.UnderAny(ctx.Bones, i, axleRoots[0]) || Zft.UnderAny(ctx.Bones, i, axleRoots[1])));
            ctx.Still = Math.Max(0, names.IndexOf("bodyshell"));
            var firm = new Regex(@"^(bodyshell|chassis|bumper_[fr]|wing_[lr][fr]|quarter.*|roof.*|grill|interior|centerconsole|dash.*|headlightcase.*|bonnet(_?mesh)?)$");
            ctx.Firm = new bool[names.Count];
            for (int i = 0; i < names.Count; i++) ctx.Firm[i] = firm.IsMatch(names[i]);
            {
                // the numbers found at the lamps only: of the vertices carrying one, most stand within 4 cm of a
                // vertex on a lamp's bone
                const double cell = 0.04;
                var lit = new HashSet<long>();
                Func<double, double, double, long> key = (x, y, z) => ((long)Math.Floor(x / cell) + 4096) | ((long)Math.Floor(y / cell) + 4096) << 16 | ((long)Math.Floor(z / cell) + 4096) << 32;
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    int[] bb = sp.BonesAny();
                    if (bb == null || gp.Key.Lod != 0) continue;
                    for (int k = 0; k < sp.Count; k++)
                        if (bb[k] < names.Count && LampBone.IsMatch(names[bb[k]]) && !names[bb[k]].StartsWith("interior"))
                            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                                lit.Add(key(sp.Points[k * 3] + dx * cell, sp.Points[k * 3 + 1] + dy * cell, sp.Points[k * 3 + 2] + dz * cell));
                }
                var onBones = new Dictionary<uint, HashSet<string>>();
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    int[] bb = sp.BonesAny();
                    if (bb == null || gp.Key.Lod != 0 || !sp.Slots.ContainsKey(24) || sp.Slots[24].Size != 4) continue;
                    for (int k = 0; k < sp.Count; k++)
                    {
                        if (bb[k] < 0 || bb[k] >= names.Count) continue;
                        string bn = names[bb[k]];
                        if (Lamps.Kind(bn) == null || bn.EndsWith("_glass")) continue;
                        uint v = BitConverter.ToUInt32(sp.Raw[24], k * 4);
                        HashSet<string> on; if (!onBones.TryGetValue(v, out on)) onBones[v] = on = new HashSet<string>();
                        on.Add(bn);
                    }
                }
                if (onBones.Count > 0)
                {
                    var top = onBones.OrderByDescending(kv => kv.Value.Count).First();
                    if (top.Value.Count >= 3) { ctx.GlowLook = top.Key; ctx.HasGlow = true; if (log != null) log(" a lamp's housing: look " + top.Key.ToString("x8") + " on " + top.Value.Count + " lamp bones"); }
                }
                var all = new Dictionary<uint, int>(); var close = new Dictionary<uint, int>();
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    uint sh = Zft.ShaderHash(r, dr, gp.Key.Shader);
                    if (gp.Key.Lod != 0 || sp.BonesAny() == null || !sp.Slots.ContainsKey(24) || sp.Slots[24].Size != 4) continue;
                    if (sh == 0x389206d1 || sh == 0xfa9cc069 || sh == 0x29648098) continue;
                    for (int k = 0; k < sp.Count; k++)
                    {
                        uint v = BitConverter.ToUInt32(sp.Raw[24], k * 4); int n;
                        all.TryGetValue(v, out n); all[v] = n + 1;
                        if (!lit.Contains(key(sp.Points[k * 3], sp.Points[k * 3 + 1], sp.Points[k * 3 + 2]))) continue;
                        close.TryGetValue(v, out n); close[v] = n + 1;
                    }
                }
                foreach (var kv in all) { int n; if (kv.Value >= 40 && close.TryGetValue(kv.Key, out n) && n * 10 >= kv.Value * 6) ctx.LampLook.Add(kv.Key); }
                if (log != null && ctx.LampLook.Count > 0) log(" the lamps' own looks: " + string.Join(" ", ctx.LampLook.Select(v => (v >> 24).ToString("x")).ToArray()));
            }
            foreach (Piece q in pieces) { string lamp = Lamps.BoneOf(q); if (lamp != null && q.Role != "lens") ctx.ModelLamps.Add(lamp); }
            // the dent grid: the bodyshell's cells, and the vertices to take a place in it from
            if (names.IndexOf("bodyshell") >= 0)
            {
                var bodyCells = new HashSet<int>();
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    int[] bb = sp.BonesAny();
                    if (bb == null || !sp.Slots.ContainsKey(33) || sp.Slots[33].Size != 8) continue;
                    for (int k = 0; k < sp.Count; k++) if (bb[k] == ctx.Still) bodyCells.Add(BitConverter.ToUInt16(sp.Raw[33], k * 8));
                }
                if (bodyCells.Count > 0)
                {
                    ctx.BodyCells = bodyCells;
                    foreach (var gp in stock)
                    {
                        Part sp = gp.Value;
                        int[] bb = sp.BonesAny();
                        if (bb == null || !sp.Slots.ContainsKey(33) || sp.Slots[33].Size != 8) continue;
                        for (int k = 0; k < sp.Count; k++)
                        {
                            ulong cell = BitConverter.ToUInt64(sp.Raw[33], k * 8);
                            Anchors on;
                            if (!ctx.OfBone.TryGetValue(bb[k], out on)) ctx.OfBone[bb[k]] = on = new Anchors();
                            on.Add(sp.Points, k, bb[k], cell);
                            if (!ctx.Loose(bb[k]) && bodyCells.Contains((int)(cell & 0xFFFF))) ctx.Body.Add(sp.Points, k, bb[k], cell);
                        }
                    }
                    if (log != null) log(string.Format(" dent grid: {0} cells of the bodyshell, {1} vertices to hold on to", bodyCells.Count, ctx.Body.Bone.Count));
                }
            }
            // the crash cage: the group of cells each bone's own vertices sit in (the one most of them name)
            if (cage != null)
            {
                var votes = new Dictionary<int, Dictionary<int, int>>();
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    int[] bb = sp.BonesAny();
                    if (bb == null || !sp.Slots.ContainsKey(33) || sp.Slots[33].Size != 8) continue;
                    for (int k = 0; k < sp.Count; k++)
                    {
                        int c = BitConverter.ToUInt16(sp.Raw[33], k * 8);
                        if (c >= cage.Count) continue;
                        Dictionary<int, int> v;
                        if (!votes.TryGetValue(bb[k], out v)) votes[bb[k]] = v = new Dictionary<int, int>();
                        int n; v.TryGetValue(cage.Group[c], out n); v[cage.Group[c]] = n + 1;
                    }
                }
                foreach (var kv in votes) ctx.GroupOf[kv.Key] = kv.Value.OrderByDescending(e => e.Value).ThenBy(e => e.Key).First().Key;
                ctx.Cage = cage; ctx.CageCells = cage.Cells();
                if (log != null) log(string.Format(" crash cage: {0} cells in {1} groups; {2} bones of this file sit in one", cage.Count, cage.Groups, ctx.GroupOf.Count));
            }
            // the model's own pictures: the material that draws a plain picture
            int sheetMat = -1;
            if (tex != null)
            {
                int sgAt = r.Ptr(dr + 0x10), n = sgAt < 0 ? 0 : r.U16(sgAt + 0x18);
                for (int i = 0; i < n && sheetMat < 0; i++) if (Zft.ShaderHash(r, dr, i) == Texturing.Plain) sheetMat = i;
                if (sheetMat < 0 && log != null) log(" no plain picture material in this file: the parts keep the game's own look");
            }
            // flat texture places: every vertex of those parts takes the texture coordinates of one stock vertex (the
            // one of part From nearest a point): one plain spot of the texture
            var flatOf = new Dictionary<string, Dictionary<int, byte[]>>();
            foreach (var spec in flat)
            {
                Part sp = null;
                foreach (var gp in stock) if (gp.Key.Key == spec.From) { sp = gp.Value; break; }
                if (sp == null || sp.Count == 0) continue;
                int best = 0; double bd = double.MaxValue;
                for (int i = 0; i < sp.Count; i++)
                {
                    double dd = 0;
                    for (int a = 0; a < 3; a++) { double e = sp.Points[i * 3 + a] - spec.At[a]; dd += e * e; }
                    if (dd < bd) { bd = dd; best = i; }
                }
                var one = new Dictionary<int, byte[]>();
                foreach (int s in new[] { 24, 25, 28, 29, 30, 31 })
                    if (sp.Slots.ContainsKey(s))
                    {
                        var b = new byte[sp.Slots[s].Size];
                        Buffer.BlockCopy(sp.Raw[s], best * b.Length, b, 0, b.Length);
                        one[s] = b;
                    }
                foreach (string t in spec.Targets) flatOf[t] = one;
                if (Alias != null) foreach (var kv in Alias) if (spec.Targets.Contains(kv.Value)) flatOf[kv.Key] = one;
                if (log != null) log(string.Format(" flat texture place from part {0} at {1:0.00} {2:0.00} {3:0.00}", spec.From, sp.Points[best * 3], sp.Points[best * 3 + 1], sp.Points[best * 3 + 2]));
            }
            // the game car's vertices of each panel that moves, part by part
            var panelAll = new Dictionary<string, List<int>>(); var panelPart = new Dictionary<string, Part>();
            var panelFit = new Dictionary<string, double[]>();
            var skinCount = new Dictionary<string, int>(); var panelSkin = new Dictionary<string, int>();
            foreach (var gp in stock)
            {
                Part sp = gp.Value; int[] bb = sp.BonesAny();
                if (bb == null || !sp.Slots.ContainsKey(24) || sp.Slots[24].Size != 4 || !Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader))) continue;
                // (the outer skin has all four sets of coordinates; the door shuts and the trim, with other numbers, do not)
                if (!new[] { 28, 29, 30, 31 }.All(sp.Slots.ContainsKey)) continue;
                var of = new Dictionary<string, List<int>>();
                for (int k = 0; k < sp.Count; k++)
                {
                    if (bb[k] >= names.Count || !(Fitting.Panel.IsMatch(names[bb[k]]) || Fitting.Bumper.IsMatch(names[bb[k]]))) continue;
                    // (the panel's skin hangs on the hinge bone in one car and on its _mesh bone in another)
                    string pn = Fitting.PanelName(names[bb[k]]);
                    List<int> l; if (!of.TryGetValue(pn, out l)) of[pn] = l = new List<int>();
                    l.Add(k);
                }
                // (a panel of the model may be drawn by another part than the game car's own: the bonnet with the doors)
                // (of a panel only the vertices with the number most of it carries: a strip of trim along its foot has
                // another, and would paint a patch of the model's panel as trim)
                foreach (string pk in of.Keys.ToList())
                {
                    byte top = of[pk].GroupBy(k => sp.Raw[24][k * 4 + 3]).OrderByDescending(g => g.Count()).First().Key;
                    // (a bumper's painted skin has the bumper's own number, 2 at the front and 3 at the rear: the garage's
                    // bumper materials go by it. Most of a game bumper can be its lower plastic, with another number.)
                    byte own = pk == "bumper_f" ? (byte)2 : pk == "bumper_r" ? (byte)3 : (byte)0;
                    string forced = Environment.GetEnvironmentVariable(pk == "bumper_f" ? "CZFT_BUMPF" : "CZFT_BUMPR");     // test switch
                    if (own != 0 && forced != null) own = Convert.ToByte(forced, 16);
                    if (own != 0 && of[pk].Count(k => sp.Raw[24][k * 4 + 3] == own) >= 12) top = own;
                    // (and of those, the ones whose other three bytes are not all zero: seen in the game, a panel's vertex
                    // with the number alone takes neither the panel's material nor a patterned paint job)
                    of[pk] = of[pk].Where(k => sp.Raw[24][k * 4 + 3] == top).ToList();
                    // A panel's skin and what is set into it (a door's handle and its recess) carry the same number and
                    // differ in the third byte of slot 25. The handle is a few hundred vertices in a hand's width, the
                    // flat skin a few hundred over the whole door: the nearest vertex to most of the model's door was a
                    // handle's, and the door was painted as a handle (plain, no patterned paint job, a livery in shreds).
                    // Only the group that spans the panel is the skin.
                    if (sp.Slots.ContainsKey(25) && sp.Slots[25].Size == 4 && Environment.GetEnvironmentVariable("CZFT_HANDLES") == null)
                    {
                        var span = new Dictionary<byte, Box3>();
                        foreach (int k in of[pk])
                        {
                            byte g = sp.Raw[25][k * 4 + 2];
                            if (!span.ContainsKey(g)) span[g] = new Box3();
                            span[g].Add(sp.Points[k * 3], sp.Points[k * 3 + 1], sp.Points[k * 3 + 2]);
                        }
                        Func<Box3, double> size = b => Math.Sqrt(Math.Pow(b.Hi[0] - b.Lo[0], 2) + Math.Pow(b.Hi[1] - b.Lo[1], 2) + Math.Pow(b.Hi[2] - b.Lo[2], 2));
                        double widest = span.Values.Max(size);
                        var skinOf = new HashSet<byte>(span.Where(e => size(e.Value) >= 0.6 * widest && e.Value.Count >= 12).Select(e => e.Key));
                        if (skinOf.Count > 0 && skinOf.Count < span.Count)
                        {
                            int before = of[pk].Count;
                            of[pk] = of[pk].Where(k => skinOf.Contains(sp.Raw[25][k * 4 + 2])).ToList();
                            if (log != null) log(" panel " + pk + " of part " + gp.Key.Key + ": " + (before - of[pk].Count) + " vertices of what is set into it (a handle) are not its skin");
                        }
                        // The panel's outer skin is what a patterned paint job is laid on: its vertices carry the
                        // panel's own zone (the last byte of slot 25; 3f is "no zone") in full (the third byte ff).
                        // The door's shut faces and inner frame, in another part, carry "no zone" and are far more
                        // vertices than the flat skin: read from them, the whole door of the model became "no zone",
                        // plain under every patterned paint job. Where a part has such skin, only that is the panel.
                        var outer = of[pk].Where(k => sp.Raw[25][k * 4 + 2] == 0xff && sp.Raw[25][k * 4 + 3] != 0x3f).ToList();
                        skinCount[pk + "|" + gp.Key.Key] = outer.Count;
                        if (outer.Count >= 12) of[pk] = outer;
                    }
                }
                foreach (var e in of)
                {
                    // (the part with the most outer skin of the panel wins; with none anywhere, the one with the most vertices)
                    int mySkin; skinCount.TryGetValue(e.Key + "|" + gp.Key.Key, out mySkin); if (mySkin < 12) mySkin = 0;
                    int hadSkin; panelSkin.TryGetValue(e.Key, out hadSkin);
                    if (!panelAll.ContainsKey(e.Key) || mySkin > hadSkin || (mySkin == hadSkin && panelAll[e.Key].Count < e.Value.Count))
                    {
                        panelSkin[e.Key] = mySkin;
                        // (kept apart: the part itself is filled anew below)
                        bool s25 = sp.Slots.ContainsKey(25) && sp.Slots[25].Size == 4;
                        var snap = new Part { Points = new double[e.Value.Count * 3] };
                        var r24 = new byte[e.Value.Count * 4]; var r25 = s25 ? new byte[e.Value.Count * 4] : null;
                        for (int k = 0; k < e.Value.Count; k++)
                        {
                            Array.Copy(sp.Points, e.Value[k] * 3, snap.Points, k * 3, 3);
                            Buffer.BlockCopy(sp.Raw[24], e.Value[k] * 4, r24, k * 4, 4);
                            if (s25) Buffer.BlockCopy(sp.Raw[25], e.Value[k] * 4, r25, k * 4, 4);
                        }
                        snap.Raw[24] = r24; if (s25) snap.Raw[25] = r25;
                        panelAll[e.Key] = Enumerable.Range(0, e.Value.Count).ToList(); panelPart[e.Key] = snap;
                        if (log != null && s25 && Environment.GetEnvironmentVariable("CZFT_MASK") != null)
                            log(" mask: panel " + e.Key + " is read from part " + gp.Key.Key + " (" + e.Value.Count + " vertices): " + string.Join(", ", Enumerable.Range(0, e.Value.Count).GroupBy(k => r25[k * 4 + 2].ToString("x2") + "/" + r25[k * 4 + 3].ToString("x2")).OrderByDescending(g => g.Count()).Take(5).Select(g => g.Key + " x" + g.Count())));
                    }
                }
            }
            // The game car's upholstery: the material most of its seats' vertices draw with, and in it the number
            // most of the seats carry (the first upholstery), the seats' next (the second), and the doors' cards'.
            // Each is kept with every vertex of that material that carries it.
            var leather = new Dictionary<string, Part>(); var leatherGrid = new Dictionary<string, Grid>();
            byte[] flatSpot = null;                 // a plain place of the game car's own baked picture of seams and folds (slot 28)
            double grain = 0;                       // how much of the upholstery's picture a metre of the game car's leather takes
            if (Upholster)
            {
                var seatsOf = new Dictionary<int, int>();
                Func<KeyValuePair<Geometry, Part>, bool> soft = gp => gp.Value.BonesAny() != null && gp.Value.Slots.ContainsKey(24) && gp.Value.Slots[24].Size == 4
                    && gp.Value.Slots.ContainsKey(25) && gp.Value.Slots[25].Size == 4 && Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader));
                foreach (var gp in stock)
                {
                    if (!soft(gp)) continue;
                    int[] bb = gp.Value.BonesAny(); int n = 0;
                    for (int k = 0; k < gp.Value.Count; k++) if (bb[k] < names.Count && names[bb[k]].StartsWith("seat_")) n++;
                    int had; seatsOf.TryGetValue(gp.Key.Shader, out had); seatsOf[gp.Key.Shader] = had + n;
                }
                if (seatsOf.Count > 0 && seatsOf.Values.Max() > 0)
                {
                    int mat = seatsOf.OrderByDescending(e => e.Value).First().Key;
                    var seatNum = new Dictionary<byte, int>(); var doorNum = new Dictionary<byte, int>();
                    foreach (var gp in stock)
                    {
                        if (gp.Key.Shader != mat || !soft(gp)) continue;
                        int[] bb = gp.Value.BonesAny();
                        for (int k = 0; k < gp.Value.Count; k++)
                        {
                            if (bb[k] >= names.Count) continue;
                            byte num = gp.Value.Raw[24][k * 4 + 3]; int had;
                            if (names[bb[k]].StartsWith("seat_")) { seatNum.TryGetValue(num, out had); seatNum[num] = had + 1; }
                            else if (names[bb[k]].StartsWith("doorcard_")) { doorNum.TryGetValue(num, out had); doorNum[num] = had + 1; }
                        }
                    }
                    var order = seatNum.OrderByDescending(e => e.Value).ToList();
                    byte first = order[0].Key, second = order.Count > 1 && order[1].Value * 4 >= order[0].Value ? order[1].Key : first;
                    byte card = doorNum.Count > 0 ? doorNum.OrderByDescending(e => e.Value).First().Key : second;
                    string tc = Environment.GetEnvironmentVariable("CZFT_CABIN"), td = Environment.GetEnvironmentVariable("CZFT_CARD");       // test switches
                    if (tc != null) second = Convert.ToByte(tc, 16);
                    if (td != null) card = Convert.ToByte(td, 16);
                    foreach (var want in new[] { new KeyValuePair<string, byte>("seats", first), new KeyValuePair<string, byte>("interior", second), new KeyValuePair<string, byte>("doorinner", card) })
                    {
                        var pt = new List<double>(); var b24 = new List<byte>(); var b25 = new List<byte>();
                        foreach (var gp in stock)
                        {
                            if (gp.Key.Shader != mat || !soft(gp)) continue;
                            Part sp = gp.Value;
                            for (int k = 0; k < sp.Count; k++)
                            {
                                if (sp.Raw[24][k * 4 + 3] != want.Value) continue;
                                pt.Add(sp.Points[k * 3]); pt.Add(sp.Points[k * 3 + 1]); pt.Add(sp.Points[k * 3 + 2]);
                                for (int a = 0; a < 4; a++) { b24.Add(sp.Raw[24][k * 4 + a]); b25.Add(sp.Raw[25][k * 4 + a]); }
                            }
                        }
                        if (pt.Count == 0) continue;
                        var snap = new Part { Points = pt.ToArray(), Count = pt.Count / 3 };
                        snap.Raw[24] = b24.ToArray(); snap.Raw[25] = b25.ToArray();
                        leather[want.Key] = snap;
                    }
                    // the grain's size: the picture's area over the surface's, on the game car's seats
                    double onPicture = 0, onCar = 0, widest = 0;
                    foreach (var gp in stock)
                    {
                        Part sp = gp.Value;
                        if (gp.Key.Shader != mat || !soft(gp) || sp.Tris == null || !sp.Slots.ContainsKey(29) || sp.Slots[29].Size != 4) continue;
                        int us = 4; byte[] ur = sp.Raw[29];
                        Func<int, int, double> uvAt = (k, a) => us == 8 ? BitConverter.ToSingle(ur, k * 8 + a * 4) : BitConverter.ToInt16(ur, k * 4 + a * 2) / 8192.0;
                        for (int t = 0; t + 2 < sp.Tris.Length; t += 3)
                        {
                            int a = sp.Tris[t], b = sp.Tris[t + 1], c = sp.Tris[t + 2];
                            if (sp.Raw[24][a * 4 + 3] != first || sp.Raw[24][b * 4 + 3] != first || sp.Raw[24][c * 4 + 3] != first) continue;
                            double ux = uvAt(b, 0) - uvAt(a, 0), uy = uvAt(b, 1) - uvAt(a, 1), vx = uvAt(c, 0) - uvAt(a, 0), vy = uvAt(c, 1) - uvAt(a, 1);
                            double ex = sp.Points[b * 3] - sp.Points[a * 3], ey = sp.Points[b * 3 + 1] - sp.Points[a * 3 + 1], ez = sp.Points[b * 3 + 2] - sp.Points[a * 3 + 2];
                            double fx = sp.Points[c * 3] - sp.Points[a * 3], fy = sp.Points[c * 3 + 1] - sp.Points[a * 3 + 1], fz = sp.Points[c * 3 + 2] - sp.Points[a * 3 + 2];
                            double nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx;
                            double area = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                            onPicture += Math.Abs(ux * vy - uy * vx); onCar += area;
                            // The first coordinates (a sheet whose places the game car's seats share; the second ones are even all over, for the grain and the pattern) lay the seats' own folds and seams (made for the game car's
                            // shapes) on the leather: the model's leather takes one plain place of that picture, the
                            // middle of the seats' widest flat triangle.
                            if (area > widest && sp.Slots.ContainsKey(28) && sp.Slots[28].Size == 4)
                            {
                                widest = area; byte[] fr = sp.Raw[28];
                                int fu = (BitConverter.ToInt16(fr, a * 4) + BitConverter.ToInt16(fr, b * 4) + BitConverter.ToInt16(fr, c * 4)) / 3;
                                int fv = (BitConverter.ToInt16(fr, a * 4 + 2) + BitConverter.ToInt16(fr, b * 4 + 2) + BitConverter.ToInt16(fr, c * 4 + 2)) / 3;
                                flatSpot = new byte[4]; Zft.Put16(flatSpot, 0, fu & 0xFFFF); Zft.Put16(flatSpot, 2, fv & 0xFFFF);
                            }
                        }
                    }
                    if (onCar > 0.05 && onPicture > 0) grain = Math.Sqrt(onPicture / onCar);
                    if (log != null) log(string.Format(" upholstery: material {0}, numbers {1:x2} (seats, {2} vertices), {3:x2} (cabin), {4:x2} (doors' cards), its picture {5:0.00} to a metre", mat, first,
                        leather.ContainsKey("seats") ? leather["seats"].Count : 0, second, card, grain));
                }
            }
            var bumpers = Fitting.BumpersOf(pieces);
            if (log != null && bumpers.Count > 0) log(" bumpers: " + string.Join(", ", bumpers.Select(e => e.Key.Name + " = " + e.Value).ToArray()));
            var byPart = new Dictionary<string, List<Piece>>();
            foreach (var q in pieces)
            {
                if (q.Part == null || q.T.Length == 0) continue;
                if (q.Role == "glass" && Environment.GetEnvironmentVariable("CZFT_NOGLASS") != null) continue;      // test: a look into the cabin
                if (q.Rigid != null && q.Rigid.Contains("bonnet") && Environment.GetEnvironmentVariable("CZFT_NOBONNET") != null) continue;     // test: a look at the engine
                // a logo is its picture: without the sheet, or in a part that cannot hold its place on it, it is left out
                if (q.Role == "decal" && (tex == null || q.Image < 0 || !stock.Any(gp => gp.Key.Key == q.Part && Texturing.Holds(gp.Value)))) continue;
                if (!byPart.ContainsKey(q.Part)) byPart[q.Part] = new List<Piece>();
                byPart[q.Part].Add(q);
            }
            var drawn = new HashSet<int>();              // the materials that draw with the sheet in this file
            // A part can draw with one material only. Where pieces with pictures share a part with pieces without
            // (a game car with no trim part of its own puts trim in the paint's), those with pictures move to a part
            // of the same level that nothing else uses.
            if (sheetMat >= 0)
                foreach (string key in byPart.Keys.ToList())
                {
                    List<Piece> all = byPart[key];
                    if (all.All(q => q.Image >= 0) || !all.Any(q => q.Image >= 0)) continue;
                    Geometry from = stock.First(gp => gp.Key.Key == key).Key;
                    var spare = stock.Where(gp => gp.Key.Lod == from.Lod && !byPart.ContainsKey(gp.Key.Key) && !keep.Contains(gp.Key.Key) && Texturing.Holds(gp.Value)
                                                  && gp.Value.Slots.ContainsKey(20) && Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)))
                                     .OrderByDescending(gp => gp.Key.Model == from.Model).ThenByDescending(gp => gp.Value.Count).Select(gp => gp.Key.Key).FirstOrDefault();
                    if (spare == null) { if (log != null) log(" part " + key + " holds pieces with and without pictures and no part is free: they keep the game's look"); continue; }
                    byPart[spare] = all.Where(q => q.Image >= 0).ToList();
                    byPart[key] = all.Where(q => q.Image < 0).ToList();
                    foreach (var q in byPart[spare]) q.Part = spare;
                    if (log != null) log(" pieces with pictures move from part " + key + " to part " + spare);
                }
            used = 0;
            // A car of its own with the engine of another game car: in each level of detail the kept part that holds
            // most of the base car's engine takes the other car's engine in its place (EngineSwap).
            var engineHost = new Dictionary<int, string>(); var engineBox = new Dictionary<int, Box3>();
            Bay.Swapped = false;
            if (Bay.Motor != null)
            {
                var most = new Dictionary<int, int>();
                foreach (var gp in stock)
                {
                    Part sp = gp.Value;
                    if (!keep.Contains(gp.Key.Key) || byPart.ContainsKey(gp.Key.Key) || sp.Count == 0 || sp.Tris == null || sp.Points == null) continue;
                    int[] bb = sp.BonesAny();
                    if (bb == null) continue;
                    int n = 0; Box3 bx;
                    if (!engineBox.TryGetValue(gp.Key.Lod, out bx)) engineBox[gp.Key.Lod] = bx = new Box3();
                    for (int t = 0; t + 2 < sp.Tris.Length; t += 3)
                    {
                        int b = Bay.TriBone(bb, sp.Tris, t);
                        if (b < 0 || b >= ctx.Bones.Count || !Bay.Motor_(ctx.Bones[b].Name)) continue;
                        n++;
                        for (int k = 0; k < 3; k++) { int v = sp.Tris[t + k] * 3; bx.Add(sp.Points[v], sp.Points[v + 1], sp.Points[v + 2]); }
                    }
                    int had;
                    bool fits = Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)) && sp.Slots[0].Size == 8 && sp.Slots[0].Fmt == 0x10 && sp.Slots.ContainsKey(24);
                    if (n > 0 && fits && (!most.TryGetValue(gp.Key.Lod, out had) || n > had)) { most[gp.Key.Lod] = n; engineHost[gp.Key.Lod] = gp.Key.Key; }
                }
                foreach (var gp in stock)
                {
                    string hk;
                    if (!engineHost.TryGetValue(gp.Key.Lod, out hk) || hk != gp.Key.Key) continue;
                    if (!EngineSwap(gp.Value, gp.Key.Lod, engineBox[gp.Key.Lod], ctx, log)) engineHost.Remove(gp.Key.Lod);
                }
                Bay.Swapped = engineHost.Count > 0;
            }
            foreach (var gp in stock)
            {
                string key = gp.Key.Key; Part p = gp.Value;
                List<Piece> mine;
                if (byPart.TryGetValue(key, out mine))
                {
                    if (log != null) log(" part " + key);
                    // a part that stands in for another draws with that one's material
                    string like;
                    if (Alias != null && Alias.TryGetValue(key, out like))
                    {
                        var src = stock.FirstOrDefault(x => x.Key.Key == like);
                        if (src.Key != null)
                        {
                            Zft.Put16(d, r.Ptr(gp.Key.ModelAt + 0x20) + gp.Key.Index * 2, src.Key.Shader);
                            gp.Key.Shader = src.Key.Shader;
                            if (log != null) log("   drawn with the material of part " + like);
                        }
                    }
                    if (log != null && Environment.GetEnvironmentVariable("CZFT_PIECES") != null)
                        foreach (var q in mine) log(string.Format("    piece {0} | {1} | {2} | bone {3} | rigid {4} | {5} tris | image {6}", q.Name, q.Role, q.Texture, q.Bone, q.Rigid, q.Tris, q.Image));
                    // drawn with the model's own pictures: every piece in it has one
                    bool logos = tex != null && mine.All(q => q.Role == "decal");
                    bool own = logos || (sheetMat >= 0 && Texturing.Holds(p) && mine.All(q => q.Image >= 0 && q.Role != "decal"));
                    // the model's lamp faces keep the part's glowing material, which takes the sheet as its picture and as what glows
                    uint shOf = Zft.ShaderHash(r, dr, gp.Key.Shader);
                    bool glow = own && !logos && ((mine.All(q => q.Role == "emissive") && shOf == Texturing.Glowing) || (mine.All(q => q.Role == "lightinner" || q.Role == "emissive") && shOf == Texturing.Lamp));
                    if (own) foreach (var q in mine) tex.Sheet.Apply(q);
                    Fill(p, mine, ctx);
                    used++;
                    if (log != null && Environment.GetEnvironmentVariable("CZFT_BONES") != null && p.Slots.ContainsKey(20))
                    {
                        int[] mb = MainBones(p.Slots[20].Size, p.Raw[20], p.Count); var cnt = new Dictionary<string, int>();
                        var who = new Dictionary<string, string>(); int vat = 0;
                        foreach (var q in mine)
                        {
                            for (int i = vat; mb != null && i < vat + q.Verts && i < p.Count; i++)
                            {
                                string bn = mb[i] >= 0 && mb[i] < names.Count ? names[mb[i]] : "?";
                                int c0; cnt.TryGetValue(bn, out c0); cnt[bn] = c0 + 1;
                                if (!who.ContainsKey(bn)) who[bn] = q.Name + "|" + q.Role + "|" + q.Rigid;
                            }
                            vat += q.Verts;
                        }
                        log("   bones: " + string.Join("; ", cnt.OrderByDescending(e => e.Value).Select(e => e.Key + "=" + e.Value + " (" + who[e.Key] + ")")));
                    }
                    if (own)
                    {
                        int size = p.Slots[28].Size, at = 0;
                        var uv = new byte[p.Count * size];
                        foreach (var q in mine)
                            for (int i = 0; i < q.Verts; i++, at++)
                            {
                                // two floats, or two 16-bit numbers with 8192 for one
                                if (size == 8) { Zft.PutF(uv, at * 8, q.UV[i * 2]); Zft.PutF(uv, at * 8 + 4, q.UV[i * 2 + 1]); }
                                else { Zft.Put16(uv, at * 4, (int)Math.Round(q.UV[i * 2] * 8192) & 0xFFFF); Zft.Put16(uv, at * 4 + 2, (int)Math.Round(q.UV[i * 2 + 1] * 8192) & 0xFFFF); }
                            }
                        p.Raw[28] = uv;
                        // the logos keep their part's see-through material; the rest take the plain picture one
                        if (!logos && !glow) Zft.Put16(d, r.Ptr(gp.Key.ModelAt + 0x20) + gp.Key.Index * 2, sheetMat);
                        drawn.Add(logos || glow ? gp.Key.Shader : sheetMat);
                        tex.Parts++;
                        if (log != null) log(logos ? "   the model's logos, drawn with its pictures" : glow ? "   the model's lamps, glowing with its pictures" : "   drawn with the model's pictures");
                        continue;
                    }
                    Dictionary<int, byte[]> fl;
                    if (flatOf.TryGetValue(key, out fl))
                        foreach (var sb in fl)
                        {
                            if (!p.Slots.ContainsKey(sb.Key) || p.Slots[sb.Key].Size != sb.Value.Length) continue;
                            var all = new byte[sb.Value.Length * p.Count];
                            for (int i = 0; i < p.Count; i++) Buffer.BlockCopy(sb.Value, 0, all, i * sb.Value.Length, sb.Value.Length);
                            p.Raw[sb.Key] = all;
                        }
                    bool twinPainted = true;       // vertices made twice at seams are all of the painted skin
                    if (livery != null && LiverySurface.Has(p))
                    {
                        int at = 0, laid = 0, twice = 0;
                        {
                            // (the roof first: the vertices made twice at seams then carry it too)
                            var skin = new bool[p.Count]; int sat = 0;
                            foreach (var q in mine) { if (q.Role == "paint" && q.Rigid == null) for (int i = 0; i < q.Verts && sat + i < skin.Length; i++) skin[sat + i] = true; sat += q.Verts; }
                            int roofed = livery.RoofByShape(p, skin);
                            if (log != null && roofed > 0) log("   roof: " + roofed + " vertices of the model's roof carry the roof's paint number");
                        }
                        foreach (var q in mine)
                        {
                            if (q.Role == "paint" || q.Role == "paintdoor")
                            {
                                // a panel with a paint number of its own takes its places from the game car's same panel:
                                // the number and the places go together (the boot's number with the bumper's places under
                                // it is painted plain)
                                int only = -1; Part pp; double[] fit = null;
                                string bump;
                                if (q.Rigid == null && bumpers.TryGetValue(q, out bump) && panelPart.TryGetValue(bump, out pp)) only = pp.Raw[24][3];
                                if (q.Rigid != null && panelPart.TryGetValue(Fitting.PanelName(q.Rigid.StartsWith("bone:") ? q.Rigid.Substring(5) : q.Rigid), out pp))
                                {
                                    only = pp.Raw[24][3];
                                    // the model's whole panel (all its painted pieces, in whatever parts) against the game car's
                                    string pn = Fitting.PanelName(q.Rigid.StartsWith("bone:") ? q.Rigid.Substring(5) : q.Rigid);
                                    if (!panelFit.TryGetValue(pn, out fit))
                                    {
                                        var mb = new Box3(); var sbx = new Box3();
                                        foreach (var all in byPart.Values) foreach (var o in all)
                                            if ((o.Role == "paint" || o.Role == "paintdoor") && o.Rigid != null && Fitting.PanelName(o.Rigid.StartsWith("bone:") ? o.Rigid.Substring(5) : o.Rigid) == pn)
                                                for (int i = 0; i < o.Verts; i++) mb.Add(o.P[i * 3], o.P[i * 3 + 1], o.P[i * 3 + 2]);
                                        for (int i = 0; i < pp.Points.Length / 3; i++) sbx.Add(pp.Points[i * 3], pp.Points[i * 3 + 1], pp.Points[i * 3 + 2]);
                                        if (mb.Count > 0 && sbx.Count > 0 && Environment.GetEnvironmentVariable("CZFT_FIT") != null)
                                        {
                                            fit = new[] { mb.Lo[0], mb.Lo[1], mb.Lo[2], mb.Hi[0], mb.Hi[1], mb.Hi[2], sbx.Lo[0], sbx.Lo[1], sbx.Lo[2], sbx.Hi[0], sbx.Hi[1], sbx.Hi[2] };
                                            if (log != null) log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "   liveries: panel {0} of the model ({1:0.00} x {2:0.00} m) is laid over the game car's ({3:0.00} x {4:0.00} m)", pn, mb.Hi[1] - mb.Lo[1], mb.Hi[2] - mb.Lo[2], sbx.Hi[1] - sbx.Lo[1], sbx.Hi[2] - sbx.Lo[2]));
                                        }
                                        panelFit[pn] = fit;
                                    }
                                }
                                twice += livery.Lay(p, at, q.Verts, only, fit); laid += q.Verts;
                            }
                            at += q.Verts;
                        }
                        if (laid > 0) twice += LiverySurface.RoofEdges(p);
                        if (laid > 0 && shots != null) shots.AddRange(LiverySurface.Of(p));
                        if (log != null && laid > 0) log(string.Format("   liveries: {0} vertices take their place on the game car's livery pictures ({1} made twice at seams)", laid, twice));
                        if (log != null && livery.OnPanel + livery.Missed > 0) log("   liveries: of the panels' vertices " + livery.OnPanel + " lie on their own panel's picture and " + livery.Missed + " found none of it so far");
                    }
                    // The model's bumpers take the numbers of the game car's bumpers (nearest vertex of that bumper), so the
                    // garage's bumper materials act on them.
                    if (bumpers.Count > 0 && Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)) && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4)
                    {
                        int bat = 0; var done = new Dictionary<string, int>();
                        foreach (var q in mine)
                        {
                            string bump; Part sp; List<int> of;
                            if (bumpers.TryGetValue(q, out bump) && panelPart.TryGetValue(bump, out sp) && panelAll.TryGetValue(bump, out of) && of.Count > 0)
                            {
                                bool with25 = p.Slots.ContainsKey(25) && p.Slots[25].Size == 4 && sp.Raw.ContainsKey(25);
                                for (int i = bat; i < bat + q.Verts && i < p.Count; i++)
                                {
                                    int best = of[0]; double bd = double.MaxValue;
                                    foreach (int k in of)
                                    {
                                        double dx = sp.Points[k * 3] - p.Points[i * 3], dy = sp.Points[k * 3 + 1] - p.Points[i * 3 + 1], dz = sp.Points[k * 3 + 2] - p.Points[i * 3 + 2];
                                        double dd = dx * dx + dy * dy + dz * dz;
                                        if (dd < bd) { bd = dd; best = k; }
                                    }
                                    Buffer.BlockCopy(sp.Raw[24], best * 4, p.Raw[24], i * 4, 4);
                                    if (with25) Buffer.BlockCopy(sp.Raw[25], best * 4, p.Raw[25], i * 4, 4);
                                }
                                int had; done.TryGetValue(bump, out had); done[bump] = had + q.Verts;
                            }
                            bat += q.Verts;
                        }
                        if (log != null && done.Count > 0) log("   bumpers: " + string.Join(", ", done.Select(e => e.Key + " " + e.Value).ToArray()) + " vertices carry the game car's bumper paint numbers");
                    }
                    // The seats, the cabin's leather and the doors' cards take the game car's upholstery numbers (the
                    // nearest vertex that carries the number of their kind): the garage's interior choices act on them.
                    if (leather.Count > 0 && Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)) && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4)
                    {
                        int lat = 0; var did = new Dictionary<string, int>();
                        bool with25 = p.Slots.ContainsKey(25) && p.Slots[25].Size == 4;
                        foreach (var q in mine)
                        {
                            Part sp;
                            if (q.Image < 0 && q.Role != null && leather.TryGetValue(q.Role, out sp))
                            {
                                Grid lg;
                                if (!leatherGrid.TryGetValue(q.Role, out lg)) leatherGrid[q.Role] = lg = new Grid(sp.Points);
                                for (int i = lat; i < lat + q.Verts && i < p.Count; i++)
                                {
                                    int best = lg.Nearest(p.Points[i * 3], p.Points[i * 3 + 1], p.Points[i * 3 + 2]);
                                    Buffer.BlockCopy(sp.Raw[24], best * 4, p.Raw[24], i * 4, 4);
                                    if (with25) Buffer.BlockCopy(sp.Raw[25], best * 4, p.Raw[25], i * 4, 4);
                                    if (flatSpot != null && p.Slots.ContainsKey(28) && p.Slots[28].Size == 4 && Environment.GetEnvironmentVariable("CZFT_FOLDS") == null)
                                        Buffer.BlockCopy(flatSpot, 0, p.Raw[28], i * 4, 4);
                                }
                                // the model's own unfolding of the piece, at the game leather's grain size
                                double mine2 = 0, car2 = 0;
                                if (grain > 0 && q.UV != null && p.Slots.ContainsKey(29) && p.Slots[29].Size == 4 && Environment.GetEnvironmentVariable("CZFT_FOLDS") == null)
                                    for (int t = 0; t + 2 < q.T.Length; t += 3)
                                    {
                                        int a = q.T[t], b = q.T[t + 1], c = q.T[t + 2];
                                        double ux = q.UV[b * 2] - q.UV[a * 2], uy = q.UV[b * 2 + 1] - q.UV[a * 2 + 1], vx = q.UV[c * 2] - q.UV[a * 2], vy = q.UV[c * 2 + 1] - q.UV[a * 2 + 1];
                                        double ex = q.P[b * 3] - q.P[a * 3], ey = q.P[b * 3 + 1] - q.P[a * 3 + 1], ez = q.P[b * 3 + 2] - q.P[a * 3 + 2];
                                        double fx = q.P[c * 3] - q.P[a * 3], fy = q.P[c * 3 + 1] - q.P[a * 3 + 1], fz = q.P[c * 3 + 2] - q.P[a * 3 + 2];
                                        double nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx;
                                        mine2 += Math.Abs(ux * vy - uy * vx); car2 += Math.Sqrt(nx * nx + ny * ny + nz * nz);
                                    }
                                if (mine2 > 1e-9 && car2 > 1e-6)
                                {
                                    double k = grain / Math.Sqrt(mine2 / car2);
                                    double u0 = double.MaxValue, v0 = double.MaxValue, u1 = double.MinValue, v1 = double.MinValue;
                                    for (int i = 0; i < q.Verts; i++)
                                    {
                                        u0 = Math.Min(u0, q.UV[i * 2]); u1 = Math.Max(u1, q.UV[i * 2]); v0 = Math.Min(v0, q.UV[i * 2 + 1]); v1 = Math.Max(v1, q.UV[i * 2 + 1]);
                                    }
                                    int size = p.Slots[29].Size;
                                    // (16-bit numbers hold less than four pictures either way)
                                    if (size == 4) k = Math.Min(k, 7.6 / Math.Max(1e-6, Math.Max(u1 - u0, v1 - v0)));
                                    double um = (u0 + u1) / 2, vm = (v0 + v1) / 2;
                                    for (int i = 0; i < q.Verts && lat + i < p.Count; i++)
                                    {
                                        double u = (q.UV[i * 2] - um) * k, v = (q.UV[i * 2 + 1] - vm) * k; int at = lat + i;
                                        if (size == 8) { Zft.PutF(p.Raw[29], at * 8, u); Zft.PutF(p.Raw[29], at * 8 + 4, v); }
                                        else { Zft.Put16(p.Raw[29], at * 4, (int)Math.Round(u * 8192) & 0xFFFF); Zft.Put16(p.Raw[29], at * 4 + 2, (int)Math.Round(v * 8192) & 0xFFFF); }
                                    }
                                    int hadU; did.TryGetValue("unfolded", out hadU); did["unfolded"] = hadU + q.Verts;
                                }
                                int had; did.TryGetValue(q.Role, out had); did[q.Role] = had + q.Verts;
                            }
                            lat += q.Verts;
                        }
                        if (log != null && did.Count > 0) log("   upholstery: " + string.Join(", ", did.Select(e => e.Key + " " + e.Value).ToArray()) + " vertices carry the game car's upholstery numbers");
                    }
                    // The bonnet, the boot and each door are painted on their own by the numbers their vertices carry
                    // (slots 24 and 25: the panel's number, and its zone). A vertex of the model on such a bone takes
                    // them from the game car's nearest vertex of that same panel, whatever panel lies nearest in space.
                    if (panelAll.Count > 0 && Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)) && p.Slots.ContainsKey(20) && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4)
                    {
                        int[] nowBones = MainBones(p.Slots[20].Size, p.Raw[20], p.Count); int set = 0; var per = new Dictionary<string, int>();
                        // (only what is painted: the body's and the doors' skin)
                        var painted = new bool[p.Count]; int pat = 0;
                        foreach (var q in mine) { if (q.Role == "paint" || q.Role == "paintdoor") for (int i = 0; i < q.Verts; i++) painted[pat + i] = true; pat += q.Verts; }
                        for (int i = 0; nowBones != null && i < p.Count; i++)
                        {
                            List<int> of;
                            if (i < pat ? !painted[i] : !twinPainted) continue;
                            if (nowBones[i] >= names.Count || !Fitting.Panel.IsMatch(names[nowBones[i]]) || !panelAll.TryGetValue(Fitting.PanelName(names[nowBones[i]]), out of)) continue;
                            Part sp = panelPart[Fitting.PanelName(names[nowBones[i]])];
                            bool with25 = p.Slots.ContainsKey(25) && p.Slots[25].Size == 4 && sp.Raw.ContainsKey(25);
                            int best = of[0]; double bd = double.MaxValue;
                            foreach (int k in of)
                            {
                                double dx = sp.Points[k * 3] - p.Points[i * 3], dy = sp.Points[k * 3 + 1] - p.Points[i * 3 + 1], dz = sp.Points[k * 3 + 2] - p.Points[i * 3 + 2];
                                double dd = dx * dx + dy * dy + dz * dz;
                                if (dd < bd) { bd = dd; best = k; }
                            }
                            Buffer.BlockCopy(sp.Raw[24], best * 4, p.Raw[24], i * 4, 4);
                            if (with25) Buffer.BlockCopy(sp.Raw[25], best * 4, p.Raw[25], i * 4, 4);
                            set++;
                            string pnm = Fitting.PanelName(names[nowBones[i]]); int had; per.TryGetValue(pnm, out had); per[pnm] = had + 1;
                        }
                        if (log != null && Environment.GetEnvironmentVariable("CZFT_MASK") != null && p.Slots.ContainsKey(25))
                        {
                            var mb = new Dictionary<string, Box3>();
                            for (int i = 0; nowBones != null && i < p.Count; i++)
                            {
                                if (i < pat ? !painted[i] : !twinPainted) continue;
                                if (nowBones[i] >= names.Count || !names[nowBones[i]].StartsWith("door_dside_f")) continue;
                                string mk = "top " + p.Raw[24][i * 4 + 3].ToString("x2") + " mask " + p.Raw[25][i * 4 + 2].ToString("x2") + " zone " + p.Raw[25][i * 4 + 3].ToString("x2");
                                if (!mb.ContainsKey(mk)) mb[mk] = new Box3();
                                mb[mk].Add(p.Points[i * 3], p.Points[i * 3 + 1], p.Points[i * 3 + 2]);
                            }
                            foreach (var e in mb.OrderByDescending(x => x.Value.Count).Take(6))
                                log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "   mask: front left door, {0}: {1} vertices, y {2:0.00}..{3:0.00} z {4:0.00}..{5:0.00}", e.Key, e.Value.Count, e.Value.Lo[1], e.Value.Hi[1], e.Value.Lo[2], e.Value.Hi[2]));
                        }
                        if (log != null && set > 0) log("   panels: " + set + " vertices carry their own panel's paint numbers (" + string.Join(", ", per.Select(e => e.Key + " " + e.Value).ToArray()) + ")");
                    }
                    // The three low bytes of a painted vertex's number say how worn and dirty the game car is at that
                    // spot (its wheel arches, the foot of its boot, its rear bumper). On the model they would land in
                    // patches wherever one of those spots happens to be the nearest: paint that looks peeled, and a
                    // livery with holes in it. The model's paint is clean all over.
                    if (Texturing.Generic(Zft.ShaderHash(r, dr, gp.Key.Shader)) && p.Slots.ContainsKey(24) && p.Slots[24].Size == 4 && Environment.GetEnvironmentVariable("CZFT_KEEPWEAR") == null)
                    {
                        int pat = 0, cleaned = 0;
                        foreach (var q in mine)
                        {
                            if (q.Role == "paint" || q.Role == "paintdoor")
                                for (int i = pat; i < pat + q.Verts && i < p.Count; i++)
                                    if (p.Raw[24][i * 4] != 0 || p.Raw[24][i * 4 + 1] != 0 || p.Raw[24][i * 4 + 2] != 0) { p.Raw[24][i * 4] = p.Raw[24][i * 4 + 1] = p.Raw[24][i * 4 + 2] = 0; cleaned++; }
                            pat += q.Verts;
                        }
                        if (twinPainted) for (int i = pat; i < p.Count; i++)
                            if (p.Raw[24][i * 4] != 0 || p.Raw[24][i * 4 + 1] != 0 || p.Raw[24][i * 4 + 2] != 0) { p.Raw[24][i * 4] = p.Raw[24][i * 4 + 1] = p.Raw[24][i * 4 + 2] = 0; cleaned++; }
                        if (log != null && cleaned > 0) log("   paint: " + cleaned + " vertices had taken a worn spot's number (made clean)");
                    }
                }
                else if (!keep.Contains(key)) p.Clear();
                else if (engineHost.ContainsKey(gp.Key.Lod) && engineHost[gp.Key.Lod] == key) PressBay(p, bay);       // the other car's engine, whole
                else if (engineHost.Count > 0 && !engineHost.ContainsKey(gp.Key.Lod) && Bay.Swapped) p.Clear();   // (no engine of the other car this far away)
                else
                {
                    int[] machinery = Bay.Machinery(p, ctx.Bones);
                    if (machinery != null)
                    {
                        if (log != null) log(string.Format(" kept part {0}: {1} triangles of the game car's body left out", key, (p.Tris.Length - machinery.Length) / 3));
                        p.Tris = machinery; p.Changed = true;
                    }
                    if (machinery != null && machinery.Length == 0) p.Clear();     // all of it was taken out
                    else PressBay(p, bay);
                }
            }
            if (tex != null && tex.Parts > 0)
            {
                // what the game car itself drew with those materials would show the sheet at its own places: emptied
                var mineNow = new HashSet<string>(byPart.Keys);
                foreach (var gp in stock)
                    if (drawn.Contains(gp.Key.Shader) && !mineNow.Contains(gp.Key.Key) && gp.Value.Count > 0) gp.Value.Clear();
                foreach (int m in drawn) Texturing.Point(d, r, dr, m, tex.Carrier);
            }
            foreach (var gp in stock)                    // an empty part keeps one hidden triangle: the game's lists stay whole
            {
                Part p = gp.Value;
                if (p.Count != 0) continue;
                p.Points = new double[9];
                foreach (var kv in p.Slots) p.Raw[kv.Key] = new byte[kv.Value.Size * 3];
                if (p.Slots[0].Size == 8)
                {
                    byte[] head;
                    p.Raw[0] = Zft.PackPositions(p.Points, out head);
                    var h = (byte[])p.Header.Clone();
                    Buffer.BlockCopy(head, 0, h, 0x60, 0x20);
                    p.Header = h;
                }
                p.Tris = new[] { 0, 1, 2 };
                p.Count = 3;
            }
            if (shots != null && shots.Count > 0) LiverySurface.Shot(System.IO.Path.Combine(shotDir, "model-" + stock.Count + ".png"), shots);
            if (ctx.Cage != null && log != null) log(string.Format(" crash cage: {0} new vertices in their bone's cells, {1} outside them and bound to the nearest point, {2} ride a bone the cage does not hold", ctx.InCage, ctx.Outside, ctx.Riding));
            if (log != null && ctx.LampLookFixed > 0) log(" body vertices that had taken a lamp's look: " + ctx.LampLookFixed + " (given the body's)");
            return Zft.Rebuild(d, virt, ref rsc, stock, out boxLo, out boxHi);
        }
    }

    static class Fitting
    {
        public static readonly Regex Window = new Regex(@"^window_[lr][fr]$");
        // The door a window is in (GTA V and the game name them alike: l = the driver's side).
        public static string DoorOf(string window) { return "door_" + (window[7] == 'l' ? "dside_" : "pside_") + window[8]; }
        public static string PanelName(string bone) { return bone.Replace("_mesh", ""); }
        // Panels the garage paints on their own: the bonnet, the boot and the doors.
        // The bumpers: painted on their own too (a material of their own in the garage), by their numbers.
        public static readonly Regex Bumper = new Regex(@"^bumper_[fr]$");

        // Which of the model's painted body pieces are its bumpers, told by the model's own shape: a piece across the
        // middle line, most of the car's width wide, at one end of the car and wholly in the lower half of it. Whole
        // pieces, so the edge of the bumper's paint runs along the model's own seam.
        public static Dictionary<Piece, string> BumpersOf(IEnumerable<Piece> pieces)
        {
            var res = new Dictionary<Piece, string>();
            var body = pieces.Where(q => (q.Role == "paint" || q.Role == "paintdoor") && q.P != null && q.Verts > 0).ToList();
            var car = new Box3();
            foreach (var q in body) for (int i = 0; i < q.Verts; i++) car.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
            if (car.Count == 0) return res;
            double wide = car.Hi[0] - car.Lo[0], tall = car.Hi[2] - car.Lo[2];
            foreach (var q in body)
            {
                if (q.Role != "paint" || q.Rigid != null || q.Verts < 24 || (q.Name ?? "").StartsWith("bodyshell_", StringComparison.OrdinalIgnoreCase)) continue;     // (what its maker named the body is the body)
                var b = new Box3();
                for (int i = 0; i < q.Verts; i++) b.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
                if (b.Hi[0] - b.Lo[0] < 0.6 * wide || b.Lo[0] > -0.2 * wide || b.Hi[0] < 0.2 * wide) continue;
                if (b.Hi[2] > car.Lo[2] + 0.55 * tall || b.Hi[1] - b.Lo[1] > 0.35 * (car.Hi[1] - car.Lo[1])) continue;     // (a frame under the whole car is neither)
                if (b.Hi[1] > car.Hi[1] - 0.45) res[q] = "bumper_f";
                else if (b.Lo[1] < car.Lo[1] + 0.45) res[q] = "bumper_r";
            }
            return res;
        }

        public static readonly Regex Panel = new Regex(@"^(bonnet(_?mesh)?|boot(_?mesh)?|door_[dp]side_[fr])$");
    }

    // The model's own pictures for a build: the sheet, and the game's picture it takes the place of.
    class Texturing
    {
        // The shader that draws one plain picture ("standard_vehicle"), and the names of its picture and of its
        // surface relief; the game's flat relief.
        public const uint Plain = 0x412da645, Diffuse = 0xc8e8c282, Bump = 0x1e77bf4c, Glowing = 0x29648098, Emissive = 0x8e0d63ee, Lamp = 0x03b27476;
        const ulong FlatBump = 0xad54f974b44dd962;
        public Sheet Sheet; public ulong Carrier;
        public int Parts;               // the parts drawn with the sheet in the file just built

        // The shaders of the game's all-purpose materials: their parts' vertices suit the plain picture shader too.
        public static bool Generic(uint shader) { return shader == 0x4aa38282 || shader == 0x476ac73a || shader == Plain; }
        // The part has texture coordinates in a form written here.
        public static bool Holds(Part p) { return p.Slots.ContainsKey(28) && (p.Slots[28].Size == 4 || p.Slots[28].Size == 8); }

        // Points a material's picture at the game's picture `carrier` and its relief at the flat one. A material:
        // +0x10 its texture records, +0x20 its list (byte +1: how many textures; from +8 pairs of a name and a
        // place in the records); a record's +0x30 is the texture's entry, whose +8 is the texture's name.
        public static void Point(byte[] d, Res r, int dr, int material, ulong carrier)
        {
            int sg = r.Ptr(dr + 0x10), sp = r.Ptr(sg + 0x10), m = r.Ptr(sp + material * 8);
            int records = r.Ptr(m + 0x10), list = r.Ptr(m + 0x20);
            if (records < 0 || list < 0) return;
            int n = r.U8(list + 1);
            for (int k = 0; k < n; k++)
            {
                uint name = r.U32(list + 8 + k * 8);
                if (name != Diffuse && name != Bump && name != Emissive) continue;
                int rec = r.Ptr(records + (int)r.U32(list + 12 + k * 8) * 2);
                int entry = rec < 0 ? -1 : r.Ptr(rec + 0x30);
                if (entry < 0) continue;
                Zft.Put64(d, entry + 8, name == Bump ? FlatBump : carrier);
            }
        }
    }

    static class Normals
    {
        // Vertex normals from the faces around each vertex.
        public static double[] OfFaces(double[] P, int[] T)
        {
            var acc = new double[P.Length];
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t], b = T[t + 1], c = T[t + 2];
                double ux = P[b * 3] - P[a * 3], uy = P[b * 3 + 1] - P[a * 3 + 1], uz = P[b * 3 + 2] - P[a * 3 + 2];
                double wx = P[c * 3] - P[a * 3], wy = P[c * 3 + 1] - P[a * 3 + 1], wz = P[c * 3 + 2] - P[a * 3 + 2];
                double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
                foreach (int i in new[] { a, b, c }) { acc[i * 3] += nx; acc[i * 3 + 1] += ny; acc[i * 3 + 2] += nz; }
            }
            CarModel.Normalise(acc);
            return acc;
        }
    }
}
