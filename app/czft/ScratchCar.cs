// ScratchCar.cs: a car file made wholly from the model: skeleton (ScratchSkeleton.cs), collision and windows
// (ScratchCollision.cs), and here the drawable: geometries, vertex streams, materials, the lamp list. The result is a
// CarDesc for ZftWriter. No stock car is opened: what stock cars taught is in scratchvocab.bin, as numbers and names.
//   var car = new ScratchCar(pieces, job, donor, sheet, pictures, carrier);
//   CarDesc hi = car.Describe("mycar_hi", ScratchLevel.Hi, null);
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using M = Czft.ScratchMath;

namespace Czft
{
    /// <summary>The car's three files: _hi (from near), _mid (from about 12 m), and the far file (from about 80 m).
    /// The game goes from file to file, and in _mid to its second level (about 30 m), by numbers of its own that no file or record moves; without a second level
    /// the car is not drawn there at all. So _mid is as full as _hi, and its second level is the first once more (the writer keeps the data once).</summary>
    enum ScratchLevel { Hi, Mid, Base }

    /// <summary>Vertex slot 33 of a vertex in the crash cage: its cell and place in it; 0 = the vertex rides its bone.
    /// Called from one thread, vertex after vertex in the file's order. bone: number in CarDesc.Bones; x y z in the car.</summary>
    delegate ulong SlotRider(int bone, double x, double y, double z);

    class ScratchCar
    {
        const int Cap = 48000;                                  // vertices a geometry (stock's largest of 490: 51,747)
        const int CapT = 48000, CapR = 56000;                   // triangles and meshlet references: the game counts both in 16 bits (stock's largest: 50,204 triangles)
        const uint Diffuse = 0xc8e8c282, Bump = 0x1e77bf4c, Emissive = 0x8e0d63ee, FlatBump32 = 0x89ae2dd8;       // picture places; the game's flat relief picture
        const ulong FlatBump64 = 0xad54f974b44dd962;
        const uint NoLivery = 13 | 8169 << 16;                  // texture sets 30 / 31 where no livery lies: one blank corner

        // paint numbers of body panels (vertex slot 24, last byte): which of the car's colour / garage zones the vertex follows
        static readonly Dictionary<string, uint> PaintNumber = new Dictionary<string, uint> { { "bodyshell", 0x00 }, { "bonnet", 0x01 }, { "bumper_f", 0x02 }, { "bumper_r", 0x03 }, { "roof", 0x04 }, { "boot", 0x05 },
            { "wing_lf", 0x3d }, { "wing_rf", 0x3e }, { "door_dside_f", 0x3b }, { "door_pside_f", 0x3c }, { "door_dside_r", 0x3f }, { "door_pside_r", 0x40 } };

        // what a vertex is drawn as; the names are part of the geometry numbers and give the geometries' order
        enum Kind { Glass, Lampface, Lens, Paint, Plain, Stitch, Uphol }        // (in the order of the names)
        static readonly string[] KindName = { "glass", "lampface", "lens", "paint", "plain", "stitch", "uphol" };
        static readonly int[] Common = { 0, 4, 9, 20, 24, 25, 28, 29, 30, 31, 33 }, Lit = { 0, 4, 9, 20, 24, 25, 26, 28, 29, 30, 31, 33 }, Simple = { 0, 4, 20, 24, 28, 29, 33 };
        static int[] Layout(Kind k) { return k == Kind.Plain ? Simple : k == Kind.Paint || k == Kind.Uphol ? Common : Lit; }

        class Level
        {
            public double Cell, Drop; public bool All;          // vertices in one cell of a grid become one (m; 0: none), also of lamps and glass; pieces smaller than this are left out
            public int File; public int[] Material;             // the vocabulary's material list, and each kind's number in it
        }
        // material numbers in the order of Kind (stock's own numbers: the game's per-car data names materials by number)
        static readonly Level HiLevel = new Level { File = 0, Material = new[] { 24, 4, 19, 0, 20, 15, 6 } };
        static readonly Level MidLevel = new Level { File = 1, Material = new[] { 24, 3, 19, 0, 20, 15, 6 } };
        static readonly Level BaseLevel = new Level { File = 2, Cell = 0.020, All = true, Drop = 0.03, Material = new[] { 4, -1, 5, 0, 6, -1, 0 } };
        // the far file as the crash cage is made from it: few points
        static readonly Level CageLevel = new Level { File = 2, Cell = 0.12, All = true, Drop = 0.12, Material = new[] { 4, -1, 5, 0, 6, -1, 0 } };

        readonly ScratchVocab V; readonly List<Piece> pieces; readonly Sheet sheet; readonly HashSet<int> onSheet; readonly ulong carrier;
        readonly ScratchSkeleton S; readonly ScratchCollision col;

        public ScratchSkeleton Skeleton { get { return S; } }
        readonly OwnSheet own; readonly WindowSheet windows;     // the livery's sheet, and the window stickers' places
        readonly Stitching seams;                               // the leather's thread
        readonly BodyZones plan;                                // where the garage's wraps lie on this body
        /// <summary>geometry made elsewhere (the engine), by level: drawn on bones by name, with a material of its own</summary>
        public class Own { public Part Part; public string[] Bone; public ZwMaterial Material; }
        public readonly Dictionary<ScratchLevel, List<Own>[]> Added = new Dictionary<ScratchLevel, List<Own>[]>();
        readonly Dictionary<Piece, string> bumpers; readonly Dictionary<Piece, int> zones;       // zones: pieces with a garage number of their own (GarageZones.cs)
        public readonly List<string> Notes = new List<string>();

        /// <param name="pieces">the fitted model as LoadMesh reads it (texture coordinates not yet moved to the sheet); high bumpers are cut in two</param>
        /// <param name="donor">bones of the game car the records come from (job.Donor); null: window movers stand where the model has the glass</param>
        /// <param name="sheet">the car's picture sheet, made from the same pieces; null: no pictures</param>
        /// <param name="pictures">the numbers of the pictures there are (tex\n.pic)</param>
        /// <param name="carrier">the 64-bit name of the game picture the sheet takes the place of; 0: none</param>
        /// <param name="wheelRadius">metres; 0: the stock median</param>
        /// <param name="vocab">null: the program's own table</param>
        public ScratchCar(List<Piece> pieces, ScratchJob job, Dictionary<string, DonorBone> donor, Sheet sheet, IEnumerable<int> pictures, ulong carrier, double wheelRadius = 0, ScratchVocab vocab = null)
        {
            V = vocab ?? ScratchVocab.Stock; this.pieces = pieces; this.sheet = sheet; this.carrier = carrier;
            onSheet = new HashSet<int>(sheet != null && carrier != 0 ? pictures : new int[0]);
            GarageZones.Split(pieces); bumpers = Fitting.BumpersOf(pieces); S = new ScratchSkeleton(V, pieces, job, donor); foreach (var kv in S.Above) bumpers[kv.Key] = kv.Value; Notes.AddRange(S.Notes);
            zones = GarageZones.Of(pieces, S.PieceBone, sheet, onSheet, Notes);
            plan = new BodyZones(pieces); if (!plan.HasRoof) Notes.Add("the car has no roof of its own to paint");
            own = new OwnSheet(pieces.Where(p => p.Role == "paint" || p.Role == "paintdoor")); windows = new WindowSheet(pieces, S.PieceBone, Notes); OwnSheet.Made = own.Any ? 1 : 0;
            if (own.Any && job.Sheet != null)
            {
                var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>(); foreach (Piece p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 0; i < p.Verts; i++) { xs.Add(Math.Abs(p.P[i * 3])); ys.Add(p.P[i * 3 + 1]); zs.Add(p.P[i * 3 + 2]); }
                own.Size = GameSheet.Size.Of(xs, ys, zs, job.FrontAxle, job.RearAxle); if (own.Size != null) { own.Game = job.Sheet; own.Wraps = job.Wraps; OwnSheet.Made = 2; }
            }
            Notes.Add(own.Wraps != null ? "picture wraps: on the game car's plan: " + job.Wraps.Told : "picture wraps: the game car's plan could not be told");
            Notes.Add(OwnSheet.Made == 2 ? "liveries: on the game car's sheet: " + job.Sheet.Told : "liveries: the game car's sheet could not be told, the car has one of its own");
            seams = new Stitching(pieces, S.PieceBone, p => (p.Role == "interior" || p.Role == "seats" || p.Role == "doorinner") && !(p.Image >= 0 && onSheet.Contains(p.Image)));
            Notes.Add(string.Format("the leather's seams: {0} seats, {1} steering wheel, {2} door cards", seams.Seats, seams.Wheels, seams.Cards));
            col = new ScratchCollision(V, S, pieces, wheelRadius, job.Discs);
        }

        /// <summary>the game's 32-bit name hash</summary>
        public static uint Joaat(string s)
        {
            uint h = 0;
            foreach (char c in s.ToLowerInvariant()) { h += (byte)c; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; return h + (h << 15);
        }

        // ================================================================== the description of one file
        /// <summary>name: the file's name without .zft. rider: the car's crash cage, or null; a new one for each file when it
        /// remembers places (its answers must not depend on the file before). Without a rider the three calls may run side by side.</summary>
        public CarDesc Describe(string name, ScratchLevel level, SlotRider rider, bool forCage = false)
        {
            Level near = level == ScratchLevel.Hi ? HiLevel : level == ScratchLevel.Mid ? MidLevel : forCage ? CageLevel : BaseLevel; var area = new Dictionary<string, double>(StringComparer.Ordinal); int glass;
            var d = new CarDesc { Name = name, Bones = S.Bones.ToList(), Joints = S.Joints.ToList(), Collision = col.Shapes.ToList(), Materials = V.Materials(near.File) };
            List<ZwModel> lod0 = Drawn(name, near, rider, area, out glass), lod1 = null;
            List<Own>[] more; if (Added.TryGetValue(level, out more)) if (more.Length > 0) foreach (Own o in more[0]) Append(lod0, o, d.Materials, rider);
            if (level == ScratchLevel.Mid) lod1 = Again(lod0);
            d.Lods.Add(lod0); d.Lods.Add(lod1); d.Lods.Add(null); d.Lods.Add(null);

            // the material list is the stock list whole, in stock order; the kinds that show pictures are pointed at the car's sheet
            if (carrier != 0)
                foreach (int i in new[] { near.Material[(int)Kind.Plain], near.Material[(int)Kind.Lampface] })
                    if (i >= 0)
                        foreach (ZwParam p in d.Materials[i].Params)
                        {
                            if (!p.HasTexture) continue;
                            if (p.Name == Diffuse || p.Name == Emissive) p.Hash64 = carrier;
                            else if (p.Name == Bump) { p.Hash32 = FlatBump32; p.Hash64 = FlatBump64; }
                        }
            if (glass >= 0) d.Windows = col.Windows(glass);

            // the lamp list: the lamp bones the model really has (faces and glass), each with its lit area
            if (level == ScratchLevel.Base) d.Lamps = null;
            else foreach (string b in S.LampBones) { double a; if (area.TryGetValue(b, out a)) d.Lamps.Add(new ZwLamp { Bone = S.Index[b], Value = (float)M.Max(a, 1e-4) }); }

            // ---- tuning: ZwTuning's own values are the constants of the stock cars; here what depends on the file
            ZwTuning t = d.Tuning; t.DrawableName = name + ".#ft";
            // how far each level is drawn, and the bucket bits of every material a level uses
            if (level == ScratchLevel.Hi) t.LodDistances = new float[] { CarRecord.Near[1], 9998, 9998, 9998 };
            if (level == ScratchLevel.Mid) t.LodDistances = new float[] { CarRecord.Near[2], 9998, 9998, 9998 };
            if (level == ScratchLevel.Base) t.LodDistances = new float[] { 9998, 9998, 9998, 9998 };
            t.LodMasks = new uint[] { Mask(lod0, d.Materials), Mask(lod1, d.Materials), 0, 0 };
            t.MapSize = 32; while (S.Bones.Count * 2 > t.MapSize / 4 * 3) t.MapSize *= 2;
            // the composite's name table, 16 places a group: the smallest count the names fit in, never fewer than stock's rule gives
            t.NameMapGroups = d.Collision.Count <= 51 ? 4 : 8;
            while (d.Collision.GroupBy(e => (Joaat(e.Bone) >> 7) & (uint)(t.NameMapGroups - 1)).Any(g => g.Count() > 16)) t.NameMapGroups *= 2;
            foreach (ZwShape e in d.Collision) if (!d.Groups.ContainsKey(e.Bone)) d.Groups[e.Bone] = new ZwGroup();
            return d;
        }

        // the same level once more: geometries of their own number on the same data
        static List<ZwModel> Again(List<ZwModel> lod)
        {
            return lod.Select(m => new ZwModel { Geometries = m.Geometries.Select(g => new ZwGeometry { Id = g.Id.Select((b, i) => i == 4 ? (byte)(b ^ 0x5A) : b).ToArray(), PositionOffset = g.PositionOffset, PositionScale = g.PositionScale,
                PositionMode = g.PositionMode, Material = g.Material, Streams = g.Streams, Triangles = g.Triangles, Bone = g.Bone, Tail = g.Tail }).ToList() }).ToList();
        }

        // a geometry made elsewhere, at the end of the level's last model
        void Append(List<ZwModel> lod, Own o, List<ZwMaterial> materials, SlotRider rider)
        {
            if (lod == null || lod.Count == 0) return;
            Part p = o.Part; int nv = p.Count; byte[] head, packed = Zft.PackPositions(p.Points, out head);
            var g = new ZwGeometry { PositionOffset = new float[3], PositionScale = new float[3], PositionMode = BitConverter.ToInt32(head, 12), Triangles = p.Tris };
            for (int k = 0; k < 3; k++) { g.PositionOffset[k] = BitConverter.ToSingle(head, k * 4); g.PositionScale[k] = BitConverter.ToSingle(head, 16 + k * 4); }
            int m = materials.IndexOf(o.Material); if (m < 0) { m = materials.Count; materials.Add(o.Material); }
            g.Material = m; var bone = new ushort[nv]; for (int i = 0; i < nv; i++) { int b; bone[i] = (ushort)(S.Index.TryGetValue(o.Bone[i], out b) ? b : S.Index["bodyshell"]); }
            foreach (var kv in p.Slots)
            {
                int slot = kv.Key;
                if (slot == 0) g.Streams.Add(new ZwStream(0, 8, 16, packed));
                else if (slot == 20) g.Streams.Add(BoneStream(bone));
                else if (slot == 33)
                {
                    var v = new ulong[nv];
                    for (int i = 0; i < nv; i++) { double x = p.Points[i * 3], y = p.Points[i * 3 + 1], z = p.Points[i * 3 + 2]; if (rider != null) v[i] = rider(bone[i], x, y, z); if (v[i] == 0) v[i] = OnBone(bone[i], x, y, z); }
                    g.Streams.Add(ZwStream.From(33, 8, 16, v));
                }
                else if (slot != 16 && slot != 17 && slot != 21) g.Streams.Add(new ZwStream(slot, kv.Value.Size, kv.Value.Fmt, p.Raw[slot]));
            }
            List<ZwGeometry> to = lod[lod.Count - 1].Geometries; uint crc = Crc32(packed), sum = Adler32(o.Bone[0] + nv);
            g.Id = new[] { (byte)crc, (byte)(crc >> 8), (byte)(crc >> 16), (byte)(crc >> 24), (byte)sum, (byte)(sum >> 8), (byte)(1 + to.Count) }; to.Add(g);
        }
        ZwStream BoneStream(ushort[] bones)
        {
            if (S.Bones.Count > 255) return ZwStream.From(20, 2, 57, bones);
            var v = new byte[bones.Length]; for (int i = 0; i < v.Length; i++) v[i] = (byte)bones[i]; return ZwStream.From(20, 1, 62, v);
        }
        // a vertex that rides its bone (no crash cage cell): the bone, and the vertex's place, 8192 a metre round 32768
        static ulong OnBone(int bone, double x, double y, double z) { return 0x8000u | (uint)bone | (ulong)M.Clamp(32768 + 8192 * x, 0, 65535) << 16 | (ulong)M.Clamp(32768 + 8192 * y, 0, 65535) << 32 | (ulong)M.Clamp(32768 + 8192 * z, 0, 65535) << 48; }

        // One stretch of a paint geometry's vertices: a piece's. Number: its panel's paint number (0: the body).
        class Run { public int First, Count, Number; public bool Skin; }

        // The livery's places on a paint geometry (OwnSheet.cs).
        // A vertex at a seam is made twice, so the geometry may grow.
        void Lay(ZwGeometry g, double[] points, List<Run> runs)
        {
            int nv = points.Length / 3, off = 0; var q = new Part { Slots = new SortedDictionary<int, Slot>(), Count = nv, Points = points, Tris = g.Triangles };
            foreach (ZwStream s in g.Streams) { q.Slots[s.Slot] = new Slot { Off = off, Size = s.Size, Fmt = s.Format }; off += s.Data.Length; q.Raw[s.Slot] = s.Data; }
            double[] normals = Czft.Normals.OfFaces(q.Points, q.Tris);
            // (corners made twice for their textures lie on one surface: one way they look)
            if (q.Raw.ContainsKey(4) && q.Raw[4].Length == nv * 4)
            {
                var same0 = new Dictionary<Tuple<double, double, double, uint>, double[]>(); var one = new double[nv][];
                for (int i = 0; i < nv; i++) { var key = Tuple.Create(points[i * 3], points[i * 3 + 1], points[i * 3 + 2], BitConverter.ToUInt32(q.Raw[4], i * 4)); double[] a; if (!same0.TryGetValue(key, out a)) same0[key] = a = new double[3]; for (int k = 0; k < 3; k++) a[k] += normals[i * 3 + k]; one[i] = a; }
                for (int i = 0; i < nv; i++) for (int k = 0; k < 3; k++) normals[i * 3 + k] = one[i][k]; CarModel.Normalise(normals);
            }
            var worn = new bool[nv]; foreach (Run r in runs) if (r.Skin) for (int i = r.First; i < r.First + r.Count; i++) worn[i] = true;
            var numbers = new int[nv]; foreach (Run r in runs) for (int i = r.First; i < r.First + r.Count; i++) numbers[i] = r.Number;
            own.Lay(q, worn, normals, numbers);
            foreach (Run r in runs) if (r.Skin) for (int i = r.First; i < r.First + r.Count; i++) q.Raw[24][i * 4] = q.Raw[24][i * 4 + 1] = q.Raw[24][i * 4 + 2] = 0;
            for (int i = nv; i < q.Count; i++) q.Raw[24][i * 4] = q.Raw[24][i * 4 + 1] = q.Raw[24][i * 4 + 2] = 0;
            if (q.Count > 65000) return;                        // (too many for the game's 16-bit numbers: left without)
            foreach (ZwStream s in g.Streams) s.Data = q.Raw[s.Slot];
            g.Triangles = q.Tris;
        }

        // a seat's leather and, between its seams, the insert
        IEnumerable<Job> Panels(Job j, double[] edges)
        {
            var s = new Shape { P = j.Shape.P, N = j.Shape.N, UV = j.Shape.UV, T = j.Shape.T }; foreach (double x in edges) Stitching.SplitAt(ref s.P, ref s.N, ref s.UV, ref s.T, x);
            var sets = new[] { new List<int>(), new List<int>() };
            for (int t = 0; t + 2 < s.T.Length; t += 3)
            {
                double x = 0; var n = new double[3]; for (int c = 0; c < 3; c++) { int v = s.T[t + c] * 3; x += s.P[v] / 3; double l = Math.Sqrt(s.N[v] * s.N[v] + s.N[v + 1] * s.N[v + 1] + s.N[v + 2] * s.N[v + 2]); if (l < 1e-12) l = 1; for (int a = 0; a < 3; a++) n[a] += s.N[v + a] / l / 3; }
                bool between = false; for (int e = 0; e + 1 < edges.Length; e += 2) if (x > edges[e] && x < edges[e + 1]) between = true;
                var set = sets[between && Stitching.Faces(n) ? 1 : 0]; set.Add(s.T[t]); set.Add(s.T[t + 1]); set.Add(s.T[t + 2]);
            }
            var whole = new Job { Bone = j.Bone, Lamp = j.Lamp, Kind = j.Kind, Model = j.Model, Piece = j.Piece, Shape = s };
            for (int k = 0; k < 2; k++) if (sets[k].Count > 0) { Job q = Cut(whole, sets[k].ToArray()); q.Cabin = k == 1 ? Stitching.Insert : 0; yield return q; }
        }

        // The cabin's leather by the game's own numbers: the steering wheel, the dashboard (what is ahead of the wheel's middle
        // and no lower than its foot), and the rest. Every game car keeps the three apart, and the garage colours them apart.
        const int WheelNumber = 0x2a, DashNumber = 0x37;
        IEnumerable<Job> Cabins(Job j)
        {
            if (j.Bone == "steeringwheel") { j.Cabin = WheelNumber; return new[] { j }; }
            if (j.Bone != "interior" && j.Bone != "bodyshell" && j.Bone != "chassis") return new[] { j };
            if (ahead == null)
            {
                var w = new Box3(); for (int i = 0; i < pieces.Count; i++) if (S.PieceBone[i] == "steeringwheel") for (int v = 0; v < pieces[i].Verts; v++) w.Add(pieces[i].P[v * 3], pieces[i].P[v * 3 + 1], pieces[i].P[v * 3 + 2]);
                ahead = w.Count == 0 ? new[] { 1e9, 0, 0 } : new[] { (w.Lo[1] + w.Hi[1]) / 2, w.Lo[2] - 0.06, w.Hi[2] + 0.12 };
            }
            double[] P = j.Shape.P; int[] T = j.Shape.T; var sets = new[] { new List<int>(), new List<int>() };
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                double y = 0, z = 0; for (int c = 0; c < 3; c++) { y += P[T[t + c] * 3 + 1] / 3; z += P[T[t + c] * 3 + 2] / 3; }
                var set = sets[y > ahead[0] && z > ahead[1] && z < ahead[2] ? 1 : 0]; set.Add(T[t]); set.Add(T[t + 1]); set.Add(T[t + 2]);
            }
            if (sets[1].Count == 0) return new[] { j };
            return new[] { 0, 1 }.Where(k => sets[k].Count > 0).Select(k => { Job q = Cut(j, sets[k].ToArray()); q.Cabin = k == 1 ? DashNumber : 0; return q; }).ToList();
        }
        double[] ahead;

        static uint Mask(List<ZwModel> lod, List<ZwMaterial> materials)
        {
            uint m = 0;
            if (lod != null) foreach (ZwModel d in lod) foreach (ZwGeometry g in d.Geometries) m |= 1u << (materials[g.Material].Bucket & 0x7F) | 0xFF00;
            return m;
        }

        // ================================================================== geometries
        class Bucket
        {
            public int Model, Serial; public Kind Kind; public int Verts, Refs;
            public readonly List<double> P = new List<double>(), N = new List<double>(), UV0 = new List<double>(), UV1 = new List<double>(), Way = new List<double>();
            public readonly List<Run> Runs = new List<Run>();
            public readonly List<ushort> Bones = new List<ushort>(); public readonly List<uint> S24 = new List<uint>(), S25 = new List<uint>(), S26 = new List<uint>(), S31 = new List<uint>(); public readonly List<int> T = new List<int>();
        }

        class Shape { public double[] P, N, UV; public int[] T; }

        static uint Bytes(int a, int b, int c, int d) { return (uint)(a | b << 8 | c << 16) | (uint)d << 24; }

        // what a piece is drawn as, on which bone, and its geometry data; null: not in this level
        class Job { public string Bone, Lamp; public Kind Kind; public int Model; public Piece Piece; public Shape Shape; public BodyZones.Place? Place; public int Cabin; }

        Job Prepare(int number, Level level)
        {
            Piece p = pieces[number];
            if (p.Tris == 0) return null;
            bool cover; string bone = S.PieceBone[number], lamp = ScratchSkeleton.LampOf(p, out cover), role = p.Role; bool pictured = p.Image >= 0 && onSheet.Contains(p.Image); Kind kind;
            if (role == "glass") kind = Kind.Glass;
            else if (role == "lens") kind = Kind.Lens;
            else if (role == "lightinner" || role == "emissive") kind = lamp != null && pictured ? Kind.Lampface : pictured ? Kind.Plain : Kind.Paint;
            else if (role == "paint" || role == "paintdoor") kind = Kind.Paint;
            else if (role == "interior" || role == "seats" || role == "doorinner") kind = pictured ? Kind.Plain : Kind.Uphol;
            else kind = pictured ? Kind.Plain : Kind.Paint;
            if (zones.ContainsKey(p) && (kind == Kind.Plain || kind == Kind.Paint)) kind = Kind.Paint;          // the garage's finish, not a picture
            // the first model holds glass, lamps and the doors, the second the paint and the outer trim, the third the rest
            bool light = kind == Kind.Glass || kind == Kind.Lens || kind == Kind.Lampface, door = S.FirstUp(bone, b => b.StartsWith("door_", StringComparison.Ordinal)) != null;
            int model = light || door ? 0 : kind == Kind.Paint || role == "trim" || role == "decal" ? 1 : 2;
            if (level.File == 2) { if (kind == Kind.Lampface) return null; model = 0; }
            if (level.Drop > 0 && kind != Kind.Glass)           // a far level leaves out what is too small to be seen from there
            {
                var lo = new[] { 1e30, 1e30, 1e30 }; var hi = new[] { -1e30, -1e30, -1e30 };
                for (int i = 0; i < p.P.Length; i++) { int k = i % 3; if (p.P[i] < lo[k]) lo[k] = p.P[i]; if (p.P[i] > hi[k]) hi[k] = p.P[i]; }
                if (Math.Sqrt(M.Sq(hi[0] - lo[0]) + M.Sq(hi[1] - lo[1]) + M.Sq(hi[2] - lo[2])) < level.Drop) return null;
            }
            var s = new Shape { P = p.P, N = p.N, UV = p.UV, T = p.T };
            if (level.Cell > 0 && (level.All || (!light && p.Verts > 200))) s = Cluster(s, level.Cell);
            if (kind == Kind.Plain || kind == Kind.Lampface)
            {
                var c = new Piece { P = s.P, N = s.N, UV = s.UV, T = s.T, Image = p.Image, OnSheet = p.OnSheet };
                sheet.Apply(c); s = new Shape { P = c.P, N = c.N, UV = c.UV, T = c.T };
            }
            if (s.P.Length < 3 || s.T.Length < 3) return null;
            if (s.N == null) s.N = Normals(s.P, s.T);
            return new Job { Bone = bone, Lamp = lamp, Kind = kind, Model = model, Piece = p, Shape = s };
        }

        // the models of one level, and the lit area of each lamp bone
        List<ZwModel> Drawn(string name, Level level, SlotRider rider, Dictionary<string, double> area, out int glassGeometry)
        {
            var jobs = new Job[pieces.Count]; Parallel.For(0, jobs.Length, i => { jobs[i] = Prepare(i, level); });
            var buckets = new List<Bucket>(); var open = new Dictionary<int, Bucket>();
            foreach (Job j in jobs) if (j != null) foreach (Job k in Places(j)) Fill(k, buckets, open, area);
            if (level.Material[(int)Kind.Stitch] >= 0)
                foreach (Stitching.Strip s in seams.Strips)
                {
                    int i = pieces.IndexOf(s.On); if (jobs[i] == null) continue;
                    Fill(new Job { Bone = jobs[i].Bone, Kind = Kind.Stitch, Model = jobs[i].Model, Piece = s.On, Shape = new Shape { P = s.P.ToArray(), N = s.N.ToArray(), UV = s.UV.ToArray(), T = s.T.ToArray() } }, buckets, open, area);
                }
            buckets = buckets.OrderBy(b => b.Model).ThenBy(b => (int)b.Kind).ThenBy(b => b.Serial).ToList();
            // slot 33 in order, on this thread: a rider may remember what it was asked
            var rides = new ulong[buckets.Count][];
            if (rider != null)
                for (int k = 0; k < rides.Length; k++)
                {
                    Bucket b = buckets[k]; rides[k] = new ulong[b.Verts];
                    for (int i = 0; i < b.Verts; i++) rides[k][i] = rider(b.Bones[i], b.P[i * 3], b.P[i * 3 + 1], b.P[i * 3 + 2]);
                }
            var made = new ZwGeometry[buckets.Count]; Parallel.For(0, made.Length, k => { made[k] = Geometry(buckets[k], level, rides[k]); rides[k] = null; });
            var models = new[] { new ZwModel(), new ZwModel(), new ZwModel() }; glassGeometry = -1;
            for (int k = 0; k < made.Length; k++)
            {
                Bucket b = buckets[k]; List<ZwGeometry> to = models[b.Model].Geometries;
                string key = "(" + b.Model + ", '" + KindName[(int)b.Kind] + "', " + b.Serial + ")"; uint crc = Crc32(Encoding.UTF8.GetBytes(name + " " + key)), sum = Adler32(key);
                made[k].Id = new[] { (byte)crc, (byte)(crc >> 8), (byte)(crc >> 16), (byte)(crc >> 24), (byte)sum, (byte)(sum >> 8), (byte)(1 + to.Count) };       // differs a geometry; the game takes any
                if (b.Kind == Kind.Glass) glassGeometry = to.Count;
                to.Add(made[k]);
            }
            return models.Where(m => m.Geometries.Count > 0).ToList();
        }

        static uint Crc32(byte[] d) { uint c = 0xFFFFFFFF; foreach (byte b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }
        static uint Adler32(string s) { uint a = 1, b = 0; foreach (char c in s) { a = (a + c) % 65521; b = (b + a) % 65521; } return b << 16 | a; }

        // how many vertex references the triangles take, in groups of at most 128 vertices and 128 triangles
        static int References(int[] T, int count)
        {
            var stamp = new int[count]; int k = 1, nv = 0, nt = 0, all = 0;
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t], b = T[t + 1], c = T[t + 2], fresh = (stamp[a] != k ? 1 : 0) + (b != a && stamp[b] != k ? 1 : 0) + (c != a && c != b && stamp[c] != k ? 1 : 0);
                if (nt == 128 || nv + fresh > 128) { all += nv; k++; nv = nt = 0; fresh = a == b ? b == c ? 1 : 2 : c == a || c == b ? 2 : 3; }
                stamp[a] = stamp[b] = stamp[c] = k; nv += fresh; nt++;
            }
            return all + nv;
        }

        // some of a piece's triangles as a piece of their own
        static Job Cut(Job j, int from, int to) { var t = new int[to - from]; Array.Copy(j.Shape.T, from, t, 0, t.Length); return Cut(j, t); }
        static Job Cut(Job j, int[] corners)
        {
            double[] P = j.Shape.P, N = j.Shape.N, UV = j.Shape.UV; var at = new int[P.Length / 3]; var used = new List<int>(); var T = new int[corners.Length];
            for (int i = 0; i < T.Length; i++) { int v = corners[i]; if (at[v] == 0) { used.Add(v); at[v] = used.Count; } T[i] = at[v] - 1; }
            var s = new Shape { P = new double[used.Count * 3], N = new double[used.Count * 3], UV = UV == null ? null : new double[used.Count * 2], T = T };
            for (int i = 0; i < used.Count; i++)
            {
                int v = used[i]; for (int a = 0; a < 3; a++) { s.P[i * 3 + a] = P[v * 3 + a]; s.N[i * 3 + a] = N[v * 3 + a]; }
                if (UV != null) { s.UV[i * 2] = UV[v * 2]; s.UV[i * 2 + 1] = UV[v * 2 + 1]; }
            }
            return new Job { Bone = j.Bone, Lamp = j.Lamp, Kind = j.Kind, Model = j.Model, Piece = j.Piece, Shape = s, Place = j.Place, Cabin = j.Cabin };
        }

        // the paint number of a piece: its garage number, its panel's, or 0 for the body
        int NumberOf(Job j)
        {
            int own; if (zones.TryGetValue(j.Piece, out own)) return own;
            string panel = S.FirstUp(j.Bone, PaintNumber.ContainsKey), bump;
            if ((panel == null || panel == "bodyshell") && bumpers.TryGetValue(j.Piece, out bump)) panel = bump;      // told by its shape, whatever its name
            // (paint beside a bumper that is not painted is the body's: with the bumper's number it came out chrome)
            if (panel != null && panel.StartsWith("bumper_") && GarageZones.Looks.ContainsKey((int)PaintNumber[panel]) && (j.Piece.Role == "paint" || j.Piece.Role == "paintdoor")) return 0;
            return panel == null ? 0 : (int)PaintNumber[panel];
        }

        // a painted piece of the body taken apart by its places on the wraps' plan
        IEnumerable<Job> Places(Job j)
        {
            double[] edges; if (j.Kind == Kind.Uphol && seams.Inserts.TryGetValue(j.Piece, out edges)) return Panels(j, edges);
            if (j.Kind == Kind.Uphol && j.Piece.Role == "interior") return Cabins(j);
            int number = NumberOf(j); bool mirror = number >= 0x45 && number <= 0x48, skin = j.Piece.Role == "paint" || j.Piece.Role == "paintdoor";
            if (j.Kind != Kind.Paint || !(mirror || number == 2 || number == 3 || skin && (number < 6 || number >= 0x3b && number <= 0x40))) return new[] { j };
            bool free = j.Piece.Role == "paint" && (j.Piece.Rigid == null || j.Piece.Rigid.EndsWith("roof") || j.Piece.Rigid.EndsWith("bodyshell"));
            double[] P = j.Shape.P, N = j.Shape.N; int[] T = j.Shape.T; var sets = new Dictionary<BodyZones.Place, List<int>>(); var order = new List<BodyZones.Place>();
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                var m = new double[3]; var n = new double[3];
                for (int c = 0; c < 3; c++)
                {
                    int v = T[t + c] * 3; double l = Math.Sqrt(N[v] * N[v] + N[v + 1] * N[v + 1] + N[v + 2] * N[v + 2]); if (l < 1e-12) l = 1;
                    for (int a = 0; a < 3; a++) { m[a] += P[v + a] / 3; n[a] += N[v + a] / l; }
                }
                double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (len < 1e-9) { n[2] = 1; len = 1; }
                BodyZones.Place at = plan.Of(number, free, m[0], m[1], m[2], n[0] / len, n[1] / len, n[2] / len); List<int> set;
                if (!sets.TryGetValue(at, out set)) { sets[at] = set = new List<int>(); order.Add(at); }
                set.Add(T[t]); set.Add(T[t + 1]); set.Add(T[t + 2]);
            }
            return order.Select(at => { Job k = Cut(j, sets[at].ToArray()); k.Place = at; return k; });
        }

        // Each triangle's texture is laid flat along one axis: the one its own surface looks along most. A corner between
        // triangles of two axes is there once for each. (Taken corner by corner, a triangle at a panel's edge got two ways
        // in one, up to 350 times too much of the paint's texture on it: dark blots along the doors' and the bonnet's edges.)
        static Job Sides(Job j, out int[] axis)
        {
            double[] P = j.Shape.P, N = j.Shape.N, UV = j.Shape.UV; var T = (int[])j.Shape.T.Clone(); int nv = P.Length / 3; var of = Enumerable.Repeat(-1, nv).ToList();
            var twin = new Dictionary<long, int>(); var from = new List<int>();
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
                double ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2];
                double nx = Math.Abs(uy * vz - uz * vy), ny = Math.Abs(uz * vx - ux * vz), nz = Math.Abs(ux * vy - uy * vx); int k = nx >= ny && nx >= nz ? 0 : ny >= nz ? 1 : 2;
                for (int e = 0; e < 3; e++)
                {
                    int v = T[t + e], w; if (of[v] < 0) of[v] = k; if (of[v] == k) continue; long key = (long)v * 4 + k;
                    if (!twin.TryGetValue(key, out w)) { twin[key] = w = nv + from.Count; from.Add(v); of.Add(k); }
                    T[t + e] = w;
                }
            }
            axis = of.ToArray(); if (from.Count == 0) return j; Job q = Cut(j, new int[0]); Func<double[], int, double[]> more = (x, n) => { if (x == null) return null; var y = new double[(nv + from.Count) * n]; Array.Copy(x, y, nv * n); for (int i = 0; i < from.Count; i++) Array.Copy(x, from[i] * n, y, (nv + i) * n, n); return y; };
            q.Shape = new Shape { P = more(P, 3), N = more(N, 3), UV = more(UV, 2), T = T }; return q;
        }

        // a piece goes into the open geometry of its model and kind (a new one when that is full)
        void Fill(Job j, List<Bucket> buckets, Dictionary<int, Bucket> open, Dictionary<string, double> area)
        {
            Kind kind = j.Kind; bool flat = kind == Kind.Paint || kind == Kind.Uphol || kind == Kind.Lens || kind == Kind.Glass || kind == Kind.Plain; int[] axis = null; if (flat) j = Sides(j, out axis);
            double[] P = j.Shape.P, N = j.Shape.N, UV = j.Shape.UV; int[] T = j.Shape.T; int nv = P.Length / 3, slot = j.Model * 16 + (int)kind; string bone = j.Bone, role = j.Piece.Role; Bucket b;
            int refs = References(T, nv);
            if (kind != Kind.Glass && T.Length > 3 && (nv > Cap || T.Length / 3 > CapT || refs > CapR))
            {
                int half = T.Length / 6 * 3; Fill(Cut(j, 0, half), buckets, open, area); Fill(Cut(j, half, T.Length), buckets, open, area); return;
            }
            open.TryGetValue(slot, out b);
            if (b == null || ((b.Verts + nv > Cap || (b.T.Count + T.Length) / 3 > CapT || b.Refs + refs > CapR) && kind != Kind.Glass)) { open[slot] = b = new Bucket { Model = j.Model, Kind = kind, Serial = b == null ? 0 : b.Serial + 1 }; buckets.Add(b); }
            int first = b.Verts; ushort bi = (ushort)S.Index[bone];
            // the values every vertex of the piece shares
            uint v24, v25 = 0, v26 = 0; double sc0 = 0, sc1 = 0;
            if (kind == Kind.Paint)
            {
                int number = j.Place.HasValue ? j.Place.Value.Number : NumberOf(j); v24 = (uint)number << 24; v25 = j.Place.HasValue ? (uint)j.Place.Value.Zone : 0x3f;       // (3f: no place on the wraps' plan)
                b.Runs.Add(new Run { First = first, Count = nv, Number = number, Skin = j.Place.HasValue || role == "paint" || role == "paintdoor" });
                sc0 = 1 / Math.Sqrt(V.PaintDensity[0]); sc1 = 1 / Math.Sqrt(V.PaintDensity[1]);
            }
            else if (kind == Kind.Uphol) { v24 = Bytes(0, 0, 0, j.Cabin != 0 ? j.Cabin : role == "seats" ? V.Seats : role == "doorinner" ? V.Cards : V.Cabin); v25 = Bytes(0, 0x80, 0x80, 0x3f); sc1 = V.Grain; }
            else if (kind == Kind.Stitch) { v24 = Bytes(0, 0, 0, Stitching.Thread); v25 = Bytes(0, 0x80, 0x80, 0x3f); v26 = Bytes(0xff, 0xff, 0xff, 3); }
            else if (kind == Kind.Plain) v24 = 0xFFFFFFFF;
            else if (kind == Kind.Lampface) { v24 = Bytes(0, 0, 0, 0x17); v25 = Bytes(0, 0x80, 0x80, 0x3f); v26 = V.Word("03b27476.26", bone, Bytes(0xff, 0xff, 0, 2)); }
            else if (kind == Kind.Lens)
            {
                v24 = V.Word("389206d1.24", bone, Bytes(0x3f, 0xff, 0xff, 0xff)); v26 = Bytes(0, 0x80, 0x80, 0);
                v25 = bone.StartsWith("taillight", StringComparison.Ordinal) || bone.StartsWith("brakelight", StringComparison.Ordinal) ? 0x0eu : bone.StartsWith("indicator", StringComparison.Ordinal) && !j.Piece.Name.Contains(".@cover.") ? 0x0au : 0x02u;      // red, amber, clear (a clear cover over an amber lamp stays clear: amber over amber shone red)
                sc0 = 1 / Math.Sqrt(V.LensDensity[0]); sc1 = 1 / Math.Sqrt(V.LensDensity[1]);
            }
            else
            {
                string gb = windows.Bone(j.Piece) ?? bone;     // (the rear window of a lid is numbered as the rear window: without that no sticker shows on it)
                v24 = V.Word("fa9cc069.24", gb, Bytes(0x61, 0xff, 0xff, 0xff)); v25 = V.Word("fa9cc069.25", gb, Bytes(0xff, 0xff, 0, 0)) & 0x00FFFFFF; v26 = V.Word("fa9cc069.26", gb, Bytes(0x24, 0xff, 0, 2));
                sc0 = 1 / Math.Sqrt(V.GlassDensity[0]); sc1 = 1 / Math.Sqrt(V.GlassDensity[1]);
            }
            double flatU = V.FlatSpot[0] / 8192.0, flatV = V.FlatSpot[1] / 8192.0; bool lit = kind == Kind.Lampface || kind == Kind.Lens || kind == Kind.Glass || kind == Kind.Stitch;
            Func<double, double, double, uint> pane = kind == Kind.Glass ? windows.For(j.Piece) : null;
            for (int i = 0; i < nv; i++)
            {
                double x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2], nx = N[i * 3], ny = N[i * 3 + 1], nz = N[i * 3 + 2], l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (l > 1e-12) { nx /= l; ny /= l; nz /= l; } else { nx = ny = 0; nz = 1; }
                b.P.Add(x); b.P.Add(y); b.P.Add(z); b.N.Add(nx); b.N.Add(ny); b.N.Add(nz); b.Bones.Add(bi); b.S24.Add(v24);
                if (kind == Kind.Plain || kind == Kind.Lampface) { double u = UV[i * 2], v = UV[i * 2 + 1]; b.UV0.Add(u); b.UV0.Add(v); b.UV1.Add(u); b.UV1.Add(v); if (axis != null) { b.Way.Add(axis[i] == 0 ? y : x); b.Way.Add(axis[i] == 2 ? y : z); } }
                else if (kind == Kind.Stitch) { b.UV0.Add(UV[i * 2]); b.UV0.Add(UV[i * 2 + 1]); b.UV1.Add(0.67); b.UV1.Add(0.1465); }         // (its second set: one place on the game's leather sheet)
                else
                {
                    // texture coordinates of what shows no picture of the model's: laid flat along the axis the surface looks along
                    double s = axis[i] == 0 ? y : x, t = axis[i] == 2 ? y : z;
                    if (kind == Kind.Uphol) { b.UV0.Add(flatU); b.UV0.Add(flatV); } else { b.UV0.Add(s * sc0); b.UV0.Add(t * sc0); }
                    b.UV1.Add(s * sc1); b.UV1.Add(t * sc1);
                }
                if (kind == Kind.Paint) { b.S25.Add(Bytes(M.Clamp(V.PaintAt0 + V.PaintSlope * z, 0, 255), 0x80, 0xfe, (int)v25)); b.S31.Add(j.Place.HasValue ? plan.At(j.Place.Value, x, y, z) : NoLivery); }       // the first byte follows the height
                else if (kind == Kind.Glass) b.S25.Add(v25 | (windows.Inner(x, y, z, nx, ny, nz) ? 0x01000000u : 0));      // the last byte: 0 the side one sees from outside, 1 the cabin's
                else if (kind != Kind.Plain) b.S25.Add(v25);
                if (lit) b.S26.Add(v26);
                if (kind == Kind.Glass) b.S31.Add(pane == null ? NoLivery : pane(x, y, z));
            }
            b.Verts += nv; b.Refs += refs; double sum = 0;
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                b.T.Add(first + T[t]); b.T.Add(first + T[t + 1]); b.T.Add(first + T[t + 2]);
                if (j.Lamp == null) continue;
                int p = T[t] * 3, q = T[t + 1] * 3, r = T[t + 2] * 3; double ux = P[q] - P[p], uy = P[q + 1] - P[p + 1], uz = P[q + 2] - P[p + 2], vx = P[r] - P[p], vy = P[r + 1] - P[p + 1], vz = P[r + 2] - P[p + 2];
                double cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx; sum += Math.Sqrt(cx * cx + cy * cy + cz * cz) / 2;
            }
            if (j.Lamp != null && (kind == Kind.Lampface || kind == Kind.Lens)) { double a; area.TryGetValue(bone, out a); area[bone] = a + sum; }
        }

        internal static double[] Normals(double[] P, int[] T)
        {
            var N = new double[P.Length / 3 * 3];
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
                double ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                for (int k = 0; k < 3; k++) { int i = k == 0 ? a : k == 1 ? b : c; N[i] += nx; N[i + 1] += ny; N[i + 2] += nz; }
            }
            return N;
        }

        struct Cell : IEquatable<Cell>
        {
            public int X, Y, Z;
            public bool Equals(Cell o) { return X == o.X && Y == o.Y && Z == o.Z; }
            public override int GetHashCode() { return X * 73856093 ^ Y * 19349663 ^ Z * 83492791; }
        }

        // fewer vertices: those of a piece that fall in one cell of a grid become one (the first), flat triangles go
        static Shape Cluster(Shape s, double cell)
        {
            int n = s.P.Length / 3; var index = new Dictionary<Cell, int>(); var to = new int[n]; var keep = new List<int>();
            for (int i = 0; i < n; i++)
            {
                var k = new Cell { X = (int)Math.Floor(s.P[i * 3] / cell), Y = (int)Math.Floor(s.P[i * 3 + 1] / cell), Z = (int)Math.Floor(s.P[i * 3 + 2] / cell) }; int j;
                if (!index.TryGetValue(k, out j)) { index[k] = j = keep.Count; keep.Add(i); }
                to[i] = j;
            }
            var T = new List<int>();
            for (int t = 0; t + 2 < s.T.Length; t += 3) { int a = to[s.T[t]], b = to[s.T[t + 1]], c = to[s.T[t + 2]]; if (a != b && b != c && a != c) { T.Add(a); T.Add(b); T.Add(c); } }
            return new Shape { P = Take(s.P, keep, 3), N = Take(s.N, keep, 3), UV = Take(s.UV, keep, 2), T = T.ToArray() };
        }
        static double[] Take(double[] v, List<int> keep, int each)
        {
            if (v == null) return null;
            var r = new double[keep.Count * each]; for (int i = 0; i < keep.Count; i++) for (int k = 0; k < each; k++) r[i * each + k] = v[keep[i] * each + k]; return r;
        }

        // ================================================================== one geometry's vertex streams
        ZwGeometry Geometry(Bucket b, Level level, ulong[] ride)
        {
            int nv = b.Verts; double[] P = b.P.ToArray(), N = b.N.ToArray(), U0 = b.UV0.ToArray(), U1 = b.UV1.ToArray(); int[] T = b.T.ToArray(), full = { 0xFFFFFF, 0xFFFFFF, 0xFFFF };
            var g = new ZwGeometry { PositionMode = 2, PositionOffset = new float[3], PositionScale = new float[3], Material = level.Material[(int)b.Kind], Triangles = T };
            for (int k = 0; k < 3; k++)
            {
                double lo = P[k], hi = P[k]; for (int i = k; i < P.Length; i += 3) { if (P[i] < lo) lo = P[i]; if (P[i] > hi) hi = P[i]; }
                g.PositionOffset[k] = (float)lo; g.PositionScale[k] = (float)(M.Max(hi - (double)g.PositionOffset[k], 1e-6) / full[k]);
            }
            foreach (int slot in Layout(b.Kind))
            {
                if (slot == 0)
                {
                    var v = new ulong[nv]; double ox = g.PositionOffset[0], oy = g.PositionOffset[1], oz = g.PositionOffset[2], sx = g.PositionScale[0], sy = g.PositionScale[1], sz = g.PositionScale[2];
                    for (int i = 0; i < nv; i++) v[i] = ZwStream.PackPosition((uint)M.Clamp((P[i * 3] - ox) / sx, 0, full[0]), (uint)M.Clamp((P[i * 3 + 1] - oy) / sy, 0, full[1]), (uint)M.Clamp((P[i * 3 + 2] - oz) / sz, 0, full[2]));
                    g.Streams.Add(ZwStream.From(0, 8, 16, v));
                }
                else if (slot == 4)
                {
                    // (a plain piece's own texture coordinates may stand on one point or fold back: its frame then turned round between two corners and
                    // the light broke up into facets. Its relief is flat, so the frame is laid along the surface like the paint's; leather's by its grain)
                    uint[] w4, w9; Frames(P, N, b.Kind == Kind.Plain ? b.Way.ToArray() : b.Kind == Kind.Uphol ? U1 : U0, T, nv, out w4, out w9); g.Streams.Add(ZwStream.From(4, 4, 41, w4));
                    if (b.Kind != Kind.Plain) g.Streams.Add(ZwStream.From(9, 4, 24, w9));
                }
                else if (slot == 20)
                {
                    g.Streams.Add(BoneStream(b.Bones.ToArray()));
                }
                else if (slot == 24) g.Streams.Add(ZwStream.From(24, 4, 28, b.S24.ToArray()));
                else if (slot == 25) g.Streams.Add(ZwStream.From(25, 4, 28, b.S25.ToArray()));
                else if (slot == 26) g.Streams.Add(ZwStream.From(26, 4, 28, b.S26.ToArray()));
                else if (slot == 28 && (b.Kind == Kind.Glass || b.Kind == Kind.Stitch)) { var v = new float[nv * 2]; for (int i = 0; i < v.Length; i++) v[i] = (float)U0[i]; g.Streams.Add(ZwStream.From(28, 8, 16, v)); }
                else if (slot == 28 || slot == 29) { double[] u = slot == 28 ? U0 : U1; var v = new short[nv * 2]; for (int i = 0; i < v.Length; i++) v[i] = (short)M.Clamp(u[i] * 8192, -32768, 32767); g.Streams.Add(ZwStream.From(slot, 4, 38, v)); }
                else if (slot == 31 && (b.Kind == Kind.Paint || b.Kind == Kind.Glass)) g.Streams.Add(ZwStream.From(31, 4, 38, b.S31.ToArray()));
                else if (slot == 30 || slot == 31) { var v = new uint[nv]; for (int i = 0; i < nv; i++) v[i] = b.Kind == Kind.Stitch && slot == 30 ? 8192u << 16 : NoLivery; g.Streams.Add(ZwStream.From(slot, 4, 38, v)); }
                else if (slot == 33)
                {
                    ulong[] v = ride ?? new ulong[nv];
                    for (int i = 0; i < nv; i++) if (v[i] == 0) v[i] = OnBone(b.Bones[i], P[i * 3], P[i * 3 + 1], P[i * 3 + 2]);
                    g.Streams.Add(ZwStream.From(33, 8, 16, v));
                }
            }
            if (b.Kind == Kind.Paint) Lay(g, P, b.Runs);
            return g;
        }

        // Slot 4 and slot 9. Slot 4: bit 31 set, bit 30 = mirrored texture frame, bits 20-29 = the tangent's angle round the
        // normal (1024 a turn, clockwise from the first direction of the branch-free basis), bits 10-19 and 0-9 the normal
        // (octahedral map). Slot 9: the tangent as 10:10:10 and 3 (0 when mirrored) in the top two bits.
        internal static void Frames(double[] P, double[] N, double[] U, int[] T, int nv, out uint[] w4, out uint[] w9)
        {
            // tangents from the first texture set: each triangle's two texture directions, summed at its corners
            var tan = new double[nv * 3]; var bit = new double[nv * 3];
            for (int t = 0; t < T.Length; t += 3)
            {
                int a = T[t], b = T[t + 1], c = T[t + 2], pa = a * 3, pb = b * 3, pc = c * 3;
                double du1 = U[b * 2] - U[a * 2], dv1 = U[b * 2 + 1] - U[a * 2 + 1], du2 = U[c * 2] - U[a * 2], dv2 = U[c * 2 + 1] - U[a * 2 + 1], det = du1 * dv2 - du2 * dv1;
                if (Math.Abs(det) < 1e-14) continue;
                double e1x = P[pb] - P[pa], e1y = P[pb + 1] - P[pa + 1], e1z = P[pb + 2] - P[pa + 2], e2x = P[pc] - P[pa], e2y = P[pc + 1] - P[pa + 1], e2z = P[pc + 2] - P[pa + 2], r = 1.0 / det;
                double tx = (e1x * dv2 - e2x * dv1) * r, ty = (e1y * dv2 - e2y * dv1) * r, tz = (e1z * dv2 - e2z * dv1) * r, bx = (e2x * du1 - e1x * du2) * r, by = (e2y * du1 - e1y * du2) * r, bz = (e2z * du1 - e1z * du2) * r;
                double l = Math.Sqrt(M.Sq(tx) + M.Sq(ty) + M.Sq(tz)), m = Math.Sqrt(M.Sq(bx) + M.Sq(by) + M.Sq(bz)); if (l == 0) l = 1; if (m == 0) m = 1;
                tx /= l; ty /= l; tz /= l; bx /= m; by /= m; bz /= m;
                tan[pa] += tx; tan[pa + 1] += ty; tan[pa + 2] += tz; bit[pa] += bx; bit[pa + 1] += by; bit[pa + 2] += bz;
                tan[pb] += tx; tan[pb + 1] += ty; tan[pb + 2] += tz; bit[pb] += bx; bit[pb + 1] += by; bit[pb + 2] += bz;
                tan[pc] += tx; tan[pc + 1] += ty; tan[pc + 2] += tz; bit[pc] += bx; bit[pc + 1] += by; bit[pc + 2] += bz;
            }
            w4 = new uint[nv]; w9 = new uint[nv];
            for (int i = 0; i < nv; i++)
            {
                double nx = N[i * 3], ny = N[i * 3 + 1], nz = N[i * 3 + 2], tx = tan[i * 3], ty = tan[i * 3 + 1], tz = tan[i * 3 + 2];
                double cx = ny * tz - nz * ty, cy = nz * tx - nx * tz, cz = nx * ty - ny * tx;
                bool mirrored = cx * bit[i * 3] + cy * bit[i * 3 + 1] + cz * bit[i * 3 + 2] > 0;       // stock: normal x tangent against the second texture direction is the plain case
                // the normal in two 10-bit fields, and the normal those fields stand for
                double s = Math.Abs(nx) + Math.Abs(ny) + Math.Abs(nz); if (s == 0) s = 1;
                double x = nx / s, y = ny / s, z = nz / s; Fold(ref x, ref y, z);
                int fx = M.Clamp((x + 1) / 2 * 1023, 0, 1023), fy = M.Clamp((y + 1) / 2 * 1023, 0, 1023);
                x = fx / 1023.0 * 2 - 1; y = fy / 1023.0 * 2 - 1; z = 1 - Math.Abs(x) - Math.Abs(y); Fold(ref x, ref y, z);
                double l = Math.Sqrt(x * x + y * y + z * z); if (l == 0) l = 1;
                x /= l; y /= l; z /= l;
                // the two fixed directions across it that the angle is measured from
                double sg = z >= 0 ? 1 : -1, a = -1.0 / (sg + z), b = x * y * a;
                double ax = 1 + sg * x * x * a, ay = sg * b, az = -sg * x, bx = b, by = sg + y * y * a, bz = -y;
                double d = tx * x + ty * y + tz * z; tx -= d * x; ty -= d * y; tz -= d * z;
                l = Math.Sqrt(tx * tx + ty * ty + tz * tz);
                if (l < 1e-9) { tx = ax; ty = ay; tz = az; } else { tx /= l; ty /= l; tz /= l; }
                double turn = -M.Atan2(tx * bx + ty * by + tz * bz, tx * ax + ty * ay + tz * az) / (2 * Math.PI) % 1.0; if (turn < 0) turn += 1.0;
                uint h = (uint)Math.Round(turn * 1024) & 1023;
                w4[i] = 0x80000000 | (mirrored ? 0x40000000u : 0) | h << 20 | (uint)fy << 10 | (uint)fx;
                w9[i] = (uint)M.Clamp((tx + 1) / 2 * 1023, 0, 1023) | (uint)M.Clamp((ty + 1) / 2 * 1023, 0, 1023) << 10 | (uint)M.Clamp((tz + 1) / 2 * 1023, 0, 1023) << 20 | (mirrored ? 0u : 3u << 30);
            }
        }
        // the lower half of the ball lies on the outer triangles of the octahedral map
        static void Fold(ref double x, ref double y, double z)
        {
            if (z >= 0) return;
            double u = (1 - Math.Abs(y)) * (x >= 0 ? 1 : -1); y = (1 - Math.Abs(x)) * (y >= 0 ? 1 : -1); x = u;
        }
    }
}
