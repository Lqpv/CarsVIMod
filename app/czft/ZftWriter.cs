// ZftWriter.cs: a whole car model file (.zft) from a description (ZftDesc.cs); nothing is copied from a game file.
//   byte[] file = ZftWriter.Write(desc);
// Everything that follows from the description is computed here: bone matrices and links, collision boxes, volumes,
// inertia and tree, meshlets, boxes, texture density, signatures, and the place of every block.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Czft
{
    public class ZftWriter
    {
        const ulong VBase = 0x50000000, PBase = 0x60000000;

        /// <summary>The file's bytes (header RSC8, virtual block, physical block). Throws ArgumentException or
        /// NotSupportedException, with the reason, on a description it cannot write.</summary>
        public static byte[] Write(CarDesc d) { return new ZftWriter(d).Make(); }

        /// <summary>the game's name hash (lower case)</summary>
        public static uint Joaat(string s)
        {
            unchecked
            {
                uint h = 0;
                foreach (byte c in Latin(s.ToLowerInvariant(), false)) { h += c; h += h << 10; h ^= h >> 6; }
                h += h << 3; h ^= h >> 11; return h + (h << 15);
            }
        }

        // ================================================================== small helpers
        static void Need(bool ok, string why) { if (!ok) throw new ArgumentException("ZftWriter: " + why); }

        static byte[] Latin(string s, bool end)
        {
            byte[] b = new byte[s.Length + (end ? 1 : 0)];
            for (int i = 0; i < s.Length; i++) { Need(s[i] > 0 && s[i] < 128, "name with letters outside ASCII: " + s); b[i] = (byte)s[i]; }
            return b;
        }

        static uint BoneTag(string name)
        {
            uint h = 0;
            foreach (byte c in Latin(name.ToUpperInvariant(), false)) { h = unchecked((h << 4) + c); uint x = h & 0xF0000000; h ^= x >> 24; h &= ~x; }
            return h % 0xFE8F + 0x170;
        }

        static float F(double x) { return Zn.F(x); }

        /// <summary>bytes that grow, little endian; the At functions write inside what is already there</summary>
        class Buf
        {
            public byte[] D; public int N;
            public Buf(int zeros) : this(zeros, Math.Max(zeros, 16)) { }
            public Buf(int zeros, int room) { D = new byte[room]; N = zeros; }
            int Take(int n) { int at = N; if (N + n > D.Length) Array.Resize(ref D, Math.Max(N + n, D.Length * 2)); N += n; return at; }
            public Buf Zeros(int n) { Take(n); return this; }
            public Buf Pad(int to) { return Zeros((to - N % to) % to); }
            public Buf U8(int v) { int at = Take(1); D[at] = checked((byte)v); return this; }
            public Buf U16(int v) { U16At(Take(2), v); return this; }
            public Buf I16(int v) { short s = checked((short)v); int at = Take(2); D[at] = (byte)s; D[at + 1] = (byte)(s >> 8); return this; }
            public Buf U32(uint v) { U32At(Take(4), v); return this; }
            public Buf U64(ulong v) { U64At(Take(8), v); return this; }
            public Buf F32(params float[] v) { int at = Take(v.Length * 4); Buffer.BlockCopy(v, 0, D, at, v.Length * 4); return this; }
            public Buf Half(double v) { return U16(Zn.Half(v)); }
            public Buf Bytes(byte[] v) { int at = Take(v.Length); Buffer.BlockCopy(v, 0, D, at, v.Length); return this; }
            public void U16At(int at, int v) { ushort s = checked((ushort)v); D[at] = (byte)s; D[at + 1] = (byte)(s >> 8); }
            public void U32At(int at, uint v) { D[at] = (byte)v; D[at + 1] = (byte)(v >> 8); D[at + 2] = (byte)(v >> 16); D[at + 3] = (byte)(v >> 24); }
            public void U64At(int at, ulong v) { U32At(at, (uint)v); U32At(at + 4, (uint)(v >> 32)); }
            public void F32At(int at, params float[] v) { Buffer.BlockCopy(v, 0, D, at, v.Length * 4); }
        }

        struct Ref { public int Off; public string Key; public int Add; }

        class Blk
        {
            public string Key; public byte[] D; public int Len, Align, Seq, At; public bool Phys; public int[] Rank; public List<Ref> Refs = new List<Ref>();
            public int Child = -1;                  // number of the collision child the block belongs to (octant lists excepted)
            public int Size { get { return (Len + Align - 1) / Align * Align; } }
            public Blk To(int off, string key, int add) { Refs.Add(new Ref { Off = off, Key = key, Add = add }); return this; }
            public Blk To(int off, string key) { return To(off, key, 0); }
        }

        readonly List<Blk> blocks = new List<Blk>();
        readonly Dictionary<string, Blk> byKey = new Dictionary<string, Blk>();

        /// <summary>rank: where the block stands in the order the game's own builder makes things (decides the order among blocks of one size)</summary>
        Blk Add(string key, Buf b, int align, params int[] rank) { return Add(key, b.D, b.N, align, rank); }
        Blk Add(string key, byte[] d, int len, int align, params int[] rank)
        {
            Blk k = new Blk { Key = key, D = d, Len = len, Align = align, Rank = rank, Seq = blocks.Count };
            blocks.Add(k); byKey.Add(key, k); return k;
        }

        enum Ph { Name, Skel, SkelBones, SkelMap, SkelParents, SkelOwn, SkelInv, SkelTree, SkelName, Sg, SgArray, Mat, Joints, JointRecs, Volumes, Comp, CompBvh, CompNodes, Lod, Mdl,
            CompChildren, CompTransforms, CompFlags, Dr, DrName, DrSkelName, SkelLamps, CompNameMap, CompNameGroups, Tabs, Octants, Extra, ExtraRecords, PageMap, Groups, Children, Glass, Archetype }

        // ================================================================== the car
        readonly CarDesc d; readonly ZwTuning t;
        readonly Dictionary<string, int> bone = new Dictionary<string, int>();
        uint[] boneHash; int nb;
        uint[] flags; int[] sibling, endOf;
        float[][] own, model;                       // 12 numbers a bone for model: rows x, y, z, place
        List<Kid> kids = new List<Kid>(); int[] newNumber; List<int> groupBone;
        float[] compMax, compMin; double[] compCog, compInertia; float compVolume;
        float[] centre, boxMin, boxMax; float radius;
        Geo[][][] geos;                             // level, model, geometry

        ZftWriter(CarDesc desc) { d = desc; t = desc.Tuning; }

        byte[] Make()
        {
            Need(!string.IsNullOrEmpty(d.Name), "the car has no name");
            Need(d.Lods.Count <= 4 && d.Lods.Count > 0 && d.Lods[0] != null && d.Lods[0].Count > 0, "1 to 4 levels, the first with a model in it");
            Need(d.Collision.Count > 0, "a car needs collision shapes");
            Need(t.HeaderMarkA >= 0 && t.HeaderMarkA < 16 && t.HeaderMarkB >= 0 && t.HeaderMarkB < 16, "header marks are 0 to 15");
            PlanBones(); PlanCollision(); PlanGeometries();
            BuildRoot(); BuildDrawable();
            return Assemble();
        }

        // ================================================================== bones
        void PlanBones()
        {
            List<ZwBone> b = d.Bones; nb = b.Count; Need(nb > 0 && nb <= 144 * 8, "1 to 1152 bones");
            boneHash = new uint[nb]; flags = new uint[nb]; sibling = new int[nb]; endOf = new int[nb]; own = new float[nb][]; model = new float[nb][];
            HashSet<uint> limits = new HashSet<uint>(); foreach (ZwJoint j in d.Joints) limits.Add(j.BoneHash);
            int[] last = new int[nb]; bool[] has = new bool[nb];
            for (int i = 0; i < nb; i++)
            {
                Need(!string.IsNullOrEmpty(b[i].Name) && !bone.ContainsKey(b[i].Name), "bone without a name, or two of one name: " + b[i].Name);
                Need(i == 0 ? b[i].Parent == -1 : b[i].Parent >= 0 && b[i].Parent < i, "bone " + b[i].Name + ": the root comes first and a parent before its children");
                Need(b[i].Rotation.Length == 4 && b[i].Translation.Length == 3 && b[i].Scale.Length == 3, "bone " + b[i].Name + ": rotation 4, translation 3, scale 3 numbers");
                bone[b[i].Name] = i; boneHash[i] = Joaat(b[i].Name); sibling[i] = -1; endOf[i] = i + 1; last[i] = -1;
                int p = b[i].Parent;
                if (p >= 0) { has[p] = true; if (last[p] >= 0) sibling[last[p]] = i; last[p] = i; }
                own[i] = OwnMatrix(b[i].Rotation, b[i].Translation);
                float[] o = { own[i][0], own[i][1], own[i][2], own[i][4], own[i][5], own[i][6], own[i][8], own[i][9], own[i][10], own[i][12], own[i][13], own[i][14] };
                model[i] = p < 0 ? o : Times(o, model[p]);
            }
            for (int i = nb - 1; i > 0; i--) if (endOf[i] > endOf[b[i].Parent]) endOf[b[i].Parent] = endOf[i];
            for (int i = 0; i < nb; i++) flags[i] = (b[i].Flags & ~0x1008u) | (has[i] ? 0x1000u : 0) | (limits.Contains(boneHash[i]) ? 8u : 0);
        }

        static float[] OwnMatrix(float[] q, float[] at)
        {
            double x = q[0], y = q[1], z = q[2], w = q[3];
            double x2 = F(x + x), y2 = F(y + y), z2 = F(z + z), w2 = F(w + w), xx = F(x * x2), yy = F(y * y2), zz = F(z * z2), ww = F(w * w2);
            double xy = F(x * y2), xz = F(x * z2), yz = F(y * z2), wx = F(w * x2), wy = F(w * y2), wz = F(w * z2);
            return new float[] { F(F(1 - yy) - zz), F(xy + wz), F(xz - wy), 0,
                                 F(xy - wz), F(F(1 - zz) - xx), F(yz + wx), F(ww + ww),
                                 F(xz + wy), F(yz - wx), F(F(1 - xx) - yy), F(F(1 - ww) - ww), at[0], at[1], at[2] };
        }

        static float[] Times(float[] a, float[] b)          // a, then b
        {
            float[] o = new float[12];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 3; j++)
                {
                    float v = F((double)F((double)F((double)a[i * 3] * b[j]) + F((double)a[i * 3 + 1] * b[3 + j])) + F((double)a[i * 3 + 2] * b[6 + j]));
                    o[i * 3 + j] = i == 3 ? F((double)v + b[9 + j]) : v;
                }
            return o;
        }

        static float[] Inverse(float[] m)
        {
            float[] o = new float[16];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) o[i * 4 + j] = m[j * 3 + i];
            for (int j = 0; j < 3; j++) o[12 + j] = -F((double)F((double)F((double)m[9] * m[j * 3]) + F((double)m[10] * m[j * 3 + 1])) + F((double)m[11] * m[j * 3 + 2]));
            return o;
        }

        void BuildSkeleton()
        {
            Buf recs = new Buf(0, nb * 0x50), s1 = new Buf(0, nb * 8), s3 = new Buf(0, nb * 56), ow = new Buf(0, nb * 64), inv = new Buf(0, nb * 64), par = new Buf(0, nb * 2);
            List<Ref> refs = new List<Ref>(); int n4 = 0;
            for (int i = 0; i < nb; i++)
            {
                ZwBone b = d.Bones[i]; uint h = boneHash[i];
                recs.F32(b.Rotation).F32(b.Translation).U32(h).F32(b.Scale).U32(0).Zeros(16);
                recs.U32(flags[i]).I16(sibling[i]).I16(b.Parent).U16(i).U16(i == 0 ? 0 : (int)BoneTag(b.Name)).U16(i).U16(endOf[i]);
                refs.Add(new Ref { Off = i * 0x50 + 0x30, Key = "skel.name" + i });
                byte[] nm = Latin(b.Name, true); Add("skel.name" + i, nm, nm.Length, 1, (int)Ph.SkelName, i);
                s1.U32(flags[i]).U32(h);
                s3.U32(flags[i]).U32(h).F32(b.Translation).U32(h).F32(b.Rotation).F32(b.Scale).U32(0);
                ow.F32(own[i]).U32(h); inv.F32(Inverse(model[i])); par.I16(b.Parent);
                if ((flags[i] & 0x40000) != 0) n4++;
            }
            Add("skel.bones", recs, 16, (int)Ph.SkelBones).Refs = refs;
            int cap = t.MapSize, keys;
            if (cap == 0) { cap = 32; while (nb * 8 > cap * 3) cap *= 2; }
            Add("skel.map", TagMap(cap, out keys), 16, (int)Ph.SkelMap);
            Add("skel.parents", par, 16, (int)Ph.SkelParents); Add("skel.own", ow, 16, (int)Ph.SkelOwn); Add("skel.inv", inv, 16, (int)Ph.SkelInv);
            Add("skel.tree", NameTree(d.Bones.Select(b => b.Name).ToArray()), 16, (int)Ph.SkelTree);
            if (d.Lamps != null)
            {
                uint nl = (uint)d.Lamps.Count; Buf l = new Buf(0, 0xE0 + d.Lamps.Count * 8);
                l.U32(0x40CCFF40).U32(1).Zeros(16).U32(1).U32(1).U32(t.LampWordA).U32(0xFFFFFFFF);
                l.Zeros(0x18).U32(1).U32(1).U64(8).Zeros(0x18).U32(1).U32(0).U32(2).U32(2).U64(0x28).Zeros(8);
                l.U32(0xFFFF0001).U32(t.LampWordB).U32(0xDB82B1CC).Zeros(12);
                l.U32(0xDB82B1CC).U16(0x18).U16(0xFFFF).Zeros(8).U32(nl).U32(nl).U64(0x28);
                l.U32(0xFAE1878F).U16(0x17).U16(0xFFFF).Zeros(8).U32(nl).U32(nl).U64(8 + nl * 4);
                foreach (ZwLamp x in d.Lamps) { Need(x.Bone >= 0 && x.Bone < nb, "lamp on bone number " + x.Bone); l.U32((uint)x.Bone); }
                foreach (ZwLamp x in d.Lamps) l.F32(x.Value);
                Add("skel.lamps", l, 16, (int)Ph.SkelLamps).To(0x28 + 0x58, "skel.lamps", 0x28);
            }
            Buf s = new Buf(0x80);
            s.U64At(0x10, 1); s.U32At(0x18, (uint)cap); s.U32At(0x1C, (uint)keys);
            s.U32At(0x60, Crc(s1)); s.U32At(0x64, t.Signature2); s.U32At(0x68, Crc(s3));
            for (int k = 0; k < 5; k++) s.U16At(0x6C + k * 2, nb);
            s.U16At(0x76, n4);
            Blk sk = Add("skel", s, 16, (int)Ph.Skel).To(0x20, "skel.map").To(0x28, "skel.bones").To(0x30, "skel.inv").To(0x38, "skel.own").To(0x40, "skel.parents").To(0x48, "skel.tree");
            if (d.Lamps != null) sk.To(0x50, "skel.lamps", 0x28);
        }

        Buf TagMap(int cap, out int keys)       // bone tag and name hash -> bone number
        {
            Need(cap > 0 && (cap & cap - 1) == 0, "the skeleton's map size is a power of two");
            Buf b = new Buf(cap * 8); bool[] full = new bool[cap]; HashSet<uint> have = new HashSet<uint>();
            for (int i = 0; i < cap; i++) b.U32At(i * 8, 0xFFFFFFFF);
            for (int i = 0; i < nb; i++)
                for (int k = 0; k < 2; k++)
                {
                    uint key = k == 1 ? boneHash[i] : i == 0 ? 0 : BoneTag(d.Bones[i].Name);
                    if (!have.Add(key)) continue;
                    Need(have.Count <= cap, "the skeleton's map is too small for its bones");
                    int s = (int)(key & (uint)(cap - 1)); while (full[s]) s = s + 1 & cap - 1;
                    full[s] = true; b.U32At(s * 8, key); b.U32At(s * 8 + 4, (uint)i);
                }
            keys = have.Count; return b;
        }

        class Node { public string Text; public int Value = -1, Pos, First; public List<Node> Kids = new List<Node>(); }

        static bool SameLetter(char a, char b) { return char.ToLowerInvariant(a) == char.ToLowerInvariant(b); }

        static Buf NameTree(string[] names)     // radix tree of the bone names
        {
            List<Node> root = new List<Node>();
            for (int i = 0; i < names.Length; i++)
            {
                List<Node> list = root; string rest = names[i];
                while (true)
                {
                    Node hit = list.FirstOrDefault(c => SameLetter(c.Text[0], rest[0]));
                    if (hit == null) { list.Add(new Node { Text = rest, Value = i }); break; }
                    int n = 0; while (n < hit.Text.Length && n < rest.Length && SameLetter(hit.Text[n], rest[n])) n++;
                    if (n < hit.Text.Length)
                    {
                        Node tail = new Node { Text = hit.Text.Substring(n), Value = hit.Value, Kids = hit.Kids };
                        hit.Text = hit.Text.Substring(0, n); hit.Value = -1; hit.Kids = new List<Node> { tail };
                    }
                    rest = rest.Substring(n);
                    if (rest.Length == 0) { hit.Value = i; break; }
                    list = hit.Kids;
                }
            }
            int pos = 4; List<List<Node>> queue = new List<List<Node>> { root };
            for (int i = 0; i < queue.Count; i++) foreach (Node nd in queue[i]) { nd.Pos = pos; pos += 6 + nd.Text.Length + 1; if (nd.Kids.Count > 0) queue.Add(nd.Kids); }
            List<int> order = new List<int>(); foreach (Node nd in root) Number(nd, order);
            Buf b = new Buf(0, pos + order.Count * 2); b.U16(names.Length).U16(pos);
            foreach (List<Node> list in queue)
                for (int j = 0; j < list.Count; j++)
                {
                    Node nd = list[j]; int rel = pos + nd.First * 2 - nd.Pos;
                    b.U16(j + 1 < list.Count ? 6 + nd.Text.Length + 1 : 0).U16(nd.Kids.Count > 0 ? nd.Kids[0].Pos - nd.Pos : 0).I16(nd.Value >= 0 ? rel : -rel).Bytes(Latin(nd.Text, true));
                }
            foreach (int v in order) b.U16(v);
            return b;
        }
        static void Number(Node nd, List<int> order) { nd.First = order.Count; if (nd.Value >= 0) order.Add(nd.Value); foreach (Node k in nd.Kids) Number(k, order); }

        static uint[] crcTable;
        static uint Crc(Buf b)
        {
            if (crcTable == null)
            {
                uint[] tab = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; tab[i] = c; }
                crcTable = tab;
            }
            uint v = 0xFFFFFFFF; for (int i = 0; i < b.N; i++) v = crcTable[(v ^ b.D[i]) & 255] ^ v >> 8;
            return ~v;
        }

        // ================================================================== collision
        const double MeshBoxPad = 0.001, MeshRadiusPad = 0.04; const int None = 0xFFFF;

        class Kid
        {
            public ZwShape S; public int Bone, Group; public uint Hash;
            public double[] Max, Min, Centroid, Cog, Inertia; public double Radius, Volume, Margin;      // as computed; the file holds them as 32-bit floats
            public int[][] Vertices, Shrunk, Edges, Near; public float[] Quantum, QuantCentre;           // mesh
            public float[] T;                                                                            // place in the car: rows x, y, z, position
        }

        void PlanCollision()
        {
            List<ZwShape> col = d.Collision; HashSet<int> used = new HashSet<int>();
            foreach (ZwShape s in col) { Need(s.Bone != null && bone.ContainsKey(s.Bone), "collision shape on a bone the car does not have: " + s.Bone); used.Add(bone[s.Bone]); }
            // the groups: one a bone with shapes; the root's, then those right under it, then the deeper ones
            groupBone = used.OrderBy(b => { int n = 0; for (int p = ParentGroup(b, used); p >= 0; p = ParentGroup(p, used)) n++; return Math.Min(n, 2); }).ThenBy(b => b).ToList();
            Dictionary<int, int> group = new Dictionary<int, int>(); for (int i = 0; i < groupBone.Count; i++) group[groupBone[i]] = i;
            int[] order = Enumerable.Range(0, col.Count).OrderBy(i => group[bone[col[i].Bone]]).ThenBy(i => i).ToArray();
            newNumber = new int[col.Count]; Kid[] made = new Kid[order.Length];
            for (int i = 0; i < order.Length; i++) newNumber[order[i]] = i;
            Parallel.For(0, order.Length, i =>
            {
                ZwShape s = col[order[i]]; Kid k = MakeKid(s); k.Bone = bone[s.Bone]; k.Group = group[k.Bone]; k.Hash = s.NameHash ?? boneHash[k.Bone];
                if (s.Place == null) k.T = model[k.Bone];
                else { Need(s.Place.Length == 4 && s.Place.All(r => r.Length == 3), "a shape's place is four rows of three numbers"); k.T = s.Place.SelectMany(r => r).ToArray(); }
                made[i] = k;
            });
            kids.AddRange(made);
            // the composite's box, volume, centre of gravity and inertia
            double[] c = new double[3]; double mass = 0; compMax = new float[] { -1e30f, -1e30f, -1e30f }; compMin = new float[] { 1e30f, 1e30f, 1e30f };
            foreach (Kid k in kids)
            {
                float[] lo, hi; WorldBox(k, out lo, out hi); double m = Math.Abs(k.Volume); double[] g = Moved(k.T, k.Cog); mass += m;
                for (int a = 0; a < 3; a++) { if (hi[a] > compMax[a]) compMax[a] = hi[a]; if (lo[a] < compMin[a]) compMin[a] = lo[a]; c[a] += m * g[a]; }
            }
            Need(mass > 0, "the collision shapes have no volume");
            compCog = new double[] { c[0] / mass, c[1] / mass, c[2] / mass }; compInertia = new double[3];
            foreach (Kid k in kids)
            {
                double[] g = Moved(k.T, k.Cog), e = { g[0] - compCog[0], g[1] - compCog[1], g[2] - compCog[2] };
                for (int a = 0; a < 3; a++)
                {
                    double x = k.T[a], y = k.T[3 + a], z = k.T[6 + a]; Zn.Sum s = new Zn.Sum(); for (int j = 0; j < 3; j++) if (j != a) s.Add(e[j] * e[j]);
                    compInertia[a] += Math.Abs(k.Volume) * (Zn.Sum3(k.Inertia[0] * (x * x), k.Inertia[1] * (y * y), k.Inertia[2] * (z * z)) + s.Value);
                }
            }
            for (int a = 0; a < 3; a++) compInertia[a] /= mass;
            foreach (Kid k in kids) compVolume = F((double)compVolume + F(k.Volume));
        }

        int ParentGroup(int b, HashSet<int> used) { int p = d.Bones[b].Parent; while (p >= 0 && !used.Contains(p)) p = d.Bones[p].Parent; return p; }

        static double[] Moved(float[] m, double[] p)
        {
            double[] o = new double[3];
            for (int k = 0; k < 3; k++) o[k] = p[0] * m[k] + p[1] * m[3 + k] + p[2] * m[6 + k] + m[9 + k];
            return o;
        }

        static void WorldBox(Kid b, out float[] lo, out float[] hi)
        {
            hi = new float[] { -1e30f, -1e30f, -1e30f }; lo = new float[] { 1e30f, 1e30f, 1e30f };
            for (int i = 0; i < 8; i++)
            {
                double[] p = Moved(b.T, new double[] { (i & 4) != 0 ? b.Max[0] : b.Min[0], (i & 2) != 0 ? b.Max[1] : b.Min[1], (i & 1) != 0 ? b.Max[2] : b.Min[2] });
                for (int k = 0; k < 3; k++) { float v = F(p[k]); if (v > hi[k]) hi[k] = v; if (v < lo[k]) lo[k] = v; }
            }
        }

        static Kid MakeKid(ZwShape s)
        {
            Kid o = new Kid { S = s, Centroid = new double[3], Cog = new double[3] };
            if (s.Type == 3)
            {
                Need(s.Half != null && s.Half.Length == 3, "box shape without its three half sizes");
                double x = s.Half[0], y = s.Half[1], z = s.Half[2];
                o.Max = new double[] { x, y, z }; o.Radius = Math.Sqrt(x * x + y * y + z * z); o.Margin = s.Margin; o.Volume = 8 * x * y * z;
                o.Inertia = new double[] { (y * y + z * z) / 3, (x * x + z * z) / 3, (x * x + y * y) / 3 };
            }
            else if (s.Type == 8)
            {
                double r = s.Radius, h = s.HalfWidth, w = 2 * h, a = r * r / 4 + w * w / 12;
                o.Max = new double[] { h, r, r }; o.Radius = r; o.Margin = h; o.Volume = Math.PI * r * r * w; o.Inertia = new double[] { a, r * r / 2, a };
            }
            else if (s.Type == 4) { MakeMesh(o); return o; }
            else throw new NotSupportedException("ZftWriter: collision shape kind " + s.Type + " (it makes 3 box, 4 mesh, 8 disc)");
            Need((s.Flags & 2) == 0, "flag 2 (octant lists) is for meshes only");
            o.Min = new double[] { -o.Max[0], -o.Max[1], -o.Max[2] };
            return o;
        }

        static void MakeMesh(Kid o)
        {
            ZwShape s = o.S; double[][] p = s.Points; int[][] tr = s.Triangles; double m = s.Margin;
            Need(p != null && tr != null && p.Length >= 3 && tr.Length > 0 && p.Length < None && tr.Length < None, "collision mesh without points or triangles, or too large: " + s.Bone);
            Need(s.Materials != null && s.Materials.Length > 0 && s.Materials.Length < 256 && s.PolygonMaterials != null && s.PolygonMaterials.Length == tr.Length, "collision mesh: surfaces, and one surface number a triangle: " + s.Bone);
            foreach (int[] x in tr) Need(x.Length == 3 && x.All(v => v >= 0 && v < p.Length), "collision mesh: triangle names a point that is not there: " + s.Bone);
            foreach (byte x in s.PolygonMaterials) Need(x < s.Materials.Length, "collision mesh: surface number " + x + ": " + s.Bone);
            // the sphere, the surface's centre, volume and inertia
            double r; o.Centroid = Zn.MinSphere(p, out r); o.Radius = r + MeshRadiusPad; o.Margin = m;
            o.Cog = SurfaceCentre(p, tr); double[] q; o.Volume = Solid(p, tr, new double[3], out q);
            double v0 = Solid(p, tr, o.Cog, out q); double[] e = v0 != 0 ? new double[] { q[0] / v0, q[1] / v0, q[2] / v0 } : new double[3];
            o.Inertia = new double[] { e[1] + e[2], e[0] + e[2], e[0] + e[1] };
            // the shrunk copy, the box, the 16-bit numbers
            double[][] n = tr.Select(x => Zn.Unit(Zn.Cross(Zn.Sub(p[x[1]], p[x[0]]), Zn.Sub(p[x[2]], p[x[0]])))).ToArray();
            double[][] sh = Shrink(p, tr, n, m);
            o.Max = new double[3]; o.Min = new double[3]; o.QuantCentre = new float[3]; o.Quantum = new float[3];
            for (int k = 0; k < 3; k++)
            {
                double a = p[0][k], b = sh[0][k], c = a, f = b;
                foreach (double[] x in p) { a = Zn.Max(a, x[k]); c = Zn.Min(c, x[k]); }
                foreach (double[] x in sh) { b = Zn.Max(b, x[k]); f = Zn.Min(f, x[k]); }
                o.Max[k] = F(Zn.Max(a, b + m) + MeshBoxPad); o.Min[k] = F(Zn.Min(c, f - m) - MeshBoxPad);
                Quant(o.Max[k], o.Min[k], out o.QuantCentre[k], out o.Quantum[k]);
            }
            o.Vertices = p.Select(x => Numbers(o, x)).ToArray(); o.Shrunk = sh.Select(x => Numbers(o, x)).ToArray();
            // neighbours over each edge, and the edge's angle: 255 none, 0 flat or folded inward, else 1 .. 254 for 0 .. 180 degrees
            Dictionary<long, int> edge = new Dictionary<long, int>();
            for (int j = 0; j < tr.Length; j++) for (int k = 0; k < 3; k++) edge[(long)tr[j][k] << 32 | (uint)tr[j][(k + 1) % 3]] = j;
            o.Near = new int[tr.Length][]; o.Edges = new int[tr.Length][];
            for (int i = 0; i < tr.Length; i++)
            {
                o.Near[i] = new int[3]; o.Edges[i] = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    int a = tr[i][k], b = tr[i][(k + 1) % 3], j; if (!edge.TryGetValue((long)b << 32 | (uint)a, out j)) j = None;
                    o.Near[i][k] = j; if (j == None) { o.Edges[i][k] = 255; continue; }
                    int far = -1; foreach (int v in tr[j]) if (v != a && v != b) { far = v; break; }
                    double c = Zn.Max(-1.0, Zn.Min(1.0, Zn.Dot(n[i], n[j])));
                    if (far < 0 || Zn.Dot(n[i], Zn.Sub(p[far], p[a])) >= 0) continue;
                    o.Edges[i][k] = Math.Max(1, Math.Min(254, (int)(Math.Acos(c) * 255 / Math.PI)));
                }
            }
        }

        static readonly double Step = F(1 / 32767.0);
        static void Quant(double max, double min, out float centre, out float quantum) { centre = F((double)F(max + min) * 0.5); quantum = F((double)F(max - centre) * Step); }
        static int[] Numbers(Kid o, double[] p)
        {
            int[] v = new int[3];
            for (int k = 0; k < 3; k++) v[k] = o.Quantum[k] != 0 ? Zn.Clamp(Zn.Round((p[k] - o.QuantCentre[k]) / o.Quantum[k]), -32767, 32767) : 0;
            return v;
        }

        static double Solid(double[][] v, int[][] tris, double[] o, out double[] s)     // signed volume, second moments about o
        {
            double vol = 0; s = new double[3];
            foreach (int[] x in tris)
            {
                double[] p = Zn.Sub(v[x[0]], o), q = Zn.Sub(v[x[1]], o), r = Zn.Sub(v[x[2]], o);
                double e = p[0] * (q[1] * r[2] - q[2] * r[1]) - p[1] * (q[0] * r[2] - q[2] * r[0]) + p[2] * (q[0] * r[1] - q[1] * r[0]);
                vol += e / 6;
                for (int k = 0; k < 3; k++) s[k] += e * (p[k] * p[k] + q[k] * q[k] + r[k] * r[k] + p[k] * q[k] + p[k] * r[k] + q[k] * r[k]) / 60;
            }
            return vol;
        }

        static double[] SurfaceCentre(double[][] v, int[][] tris)
        {
            double area = 0; double[] c = new double[3];
            foreach (int[] x in tris)
            {
                double[] p = v[x[0]], q = v[x[1]], r = v[x[2]], n = Zn.Cross(Zn.Sub(q, p), Zn.Sub(r, p)); double a = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]) / 2;
                area += a; for (int k = 0; k < 3; k++) c[k] += a * (p[k] + q[k] + r[k]) / 3;
            }
            return area != 0 ? new double[] { c[0] / area, c[1] / area, c[2] / area } : new double[3];
        }

        /// <summary>every vertex moved inward so that its faces lie about a margin further out: where three of its planes, each moved
        /// in, meet; when that point is no good, against the mean of its face normals</summary>
        static double[][] Shrink(double[][] points, int[][] tris, double[][] n, double margin)
        {
            List<double[]>[] inc = new List<double[]>[points.Length]; double[][] o = new double[points.Length][];
            for (int i = 0; i < inc.Length; i++) inc[i] = new List<double[]>();
            for (int i = 0; i < tris.Length; i++) if (n[i][0] != 0 || n[i][1] != 0 || n[i][2] != 0) foreach (int v in tris[i]) inc[v].Add(n[i]);
            for (int v = 0; v < o.Length; v++)
            {
                double[] p = points[v]; List<double[]> ns = inc[v];
                if (ns.Count == 0) { o[v] = p; continue; }
                Zn.Sum[] s = new Zn.Sum[3]; foreach (double[] x in ns) for (int k = 0; k < 3; k++) s[k].Add(x[k]);
                double[] mean = Zn.Unit(new double[] { s[0].Value, s[1].Value, s[2].Value });
                double best = 0; int bi = -1, bj = 0, bk = 0;
                for (int i = 0; i < ns.Count; i++)
                    for (int j = i + 1; j < ns.Count; j++)
                    {
                        double[] cr = Zn.Cross(ns[i], ns[j]);
                        for (int k = j + 1; k < ns.Count; k++) { double e = Zn.Dot(cr, ns[k]); if (bi < 0 || Math.Abs(e) > Math.Abs(best)) { best = e; bi = i; bj = j; bk = k; } }
                    }
                if (bi >= 0 && Math.Abs(best) > 0.05)
                {
                    double[] a = Zn.Cross(ns[bj], ns[bk]), b = Zn.Cross(ns[bk], ns[bi]), c = Zn.Cross(ns[bi], ns[bj]), q = new double[3];
                    for (int k = 0; k < 3; k++) q[k] = p[k] - margin * (a[k] + b[k] + c[k]) / best;
                    double[] back = Zn.Sub(p, q); bool ok = Math.Sqrt(Zn.Dot(back, back)) <= 3 * margin;
                    foreach (double[] x in ns) if (!(Zn.Dot(x, back) >= 0.5 * margin)) { ok = false; break; }
                    if (ok) { o[v] = q; continue; }
                }
                o[v] = new double[] { p[0] - margin * mean[0], p[1] - margin * mean[1], p[2] - margin * mean[2] };
            }
            return o;
        }

        static Buf BoundHead(int size, int type, int flags, int part, float radius, uint hash, double[] max, double margin, double[] min, uint refCount, double[] centroid, uint matLo, double[] cog, uint matHi, double[] inertia, float volume)
        {
            Buf b = new Buf(size); b.D[0x10] = (byte)type; b.D[0x11] = (byte)flags; b.U16At(0x12, part); b.F32At(0x14, radius); b.U32At(0x18, hash);
            b.F32At(0x20, F(max[0]), F(max[1]), F(max[2]), F(margin)); b.F32At(0x30, F(min[0]), F(min[1]), F(min[2])); b.U32At(0x3C, refCount);
            b.F32At(0x40, F(centroid[0]), F(centroid[1]), F(centroid[2])); b.U32At(0x4C, matLo); b.F32At(0x50, F(cog[0]), F(cog[1]), F(cog[2])); b.U32At(0x5C, matHi);
            b.F32At(0x60, F(inertia[0]), F(inertia[1]), F(inertia[2]), volume);
            return b;
        }

        void BuildKid(int i)
        {
            Kid k = kids[i]; ZwShape s = k.S; string key = "comp.c" + i; const int V = (int)Ph.Volumes; int first = blocks.Count;
            Buf h = BoundHead(s.Type == 4 ? 0x130 : s.Type == 8 ? 0x80 : 0x70, s.Type, s.Flags, i, F(k.Radius), k.Hash, k.Max, k.Margin, k.Min, s.RefCount, k.Centroid, s.MaterialLo, k.Cog, s.MaterialHi, k.Inertia, F(k.Volume));
            if (s.Type != 4) { Add(key, h, 16, V, i, 0).Child = i; return; }
            int nv = k.Vertices.Length, np = s.Triangles.Length;
            float c, q; Quant(F(k.Margin), Zn.FromBits(s.RefCount), out c, out q);
            h.U32At(0x84, (uint)nv); h.F32At(0x90, k.Quantum); h.F32At(0x9C, q); h.F32At(0xA0, k.QuantCentre); h.F32At(0xAC, c);
            h.U32At(0xD0, (uint)nv); h.U32At(0xD4, (uint)np); h.D[0xD9] = (byte)(k.Near.All(x => x[0] != None && x[1] != None && x[2] != None) ? 1 : 0); h.D[0xDA] = s.MeshWordDa; h.D[0x120] = (byte)s.Materials.Length;
            Buf v = new Buf(0, nv * 6), sh = new Buf(0, nv * 6), pl = new Buf(0, np * 16), mt = new Buf(0, 0x20), vp = new Buf(nv * 2);
            foreach (int[] x in k.Vertices) v.I16(x[0]).I16(x[1]).I16(x[2]);
            foreach (int[] x in k.Shrunk) sh.I16(x[0]).I16(x[1]).I16(x[2]);
            for (int j = 0; j < np; j++)
            {
                int[] e = k.Edges[j], x = s.Triangles[j], n = k.Near[j]; pl.U8(e[0]).U8(e[1]).U8(e[2]).U8(0).U16(x[0]).U16(x[1]).U16(x[2]).U16(n[0]).U16(n[1]).U16(n[2]);
                foreach (int a in x) vp.U16At(a * 2, j);
            }
            foreach (ulong x in s.Materials) mt.U64(x);
            mt.Pad(16); if (mt.N < 0x20) mt.Zeros(0x20 - mt.N);
            Add(key + ".vertices", v, 16, V, i, 4); Add(key + ".shrunk", sh, 16, V, i, 7); Add(key + ".polygons", pl, 16, V, i, 3); Add(key + ".materials", mt, 16, V, i, 1);
            Add(key + ".polymats", s.PolygonMaterials, np, 16, V, i, 2);
            Buf vo = new Buf(0x30); vo.U32At(0x10, (uint)nv); vo.U32At(0x14, (uint)nv);
            Add(key + ".vpoly", vo, 16, V, i, 5).To(0x18, key + ".vpoly.items"); Add(key + ".vpoly.items", vp, 2, V, i, 6);
            for (int j = first; j < blocks.Count; j++) blocks[j].Child = i;
            bool lists = (s.Flags & 2) != 0;
            if (lists)
            {
                Buf o = new Buf(96); List<Ref> refs = new List<Ref>();
                for (int a = 0; a < 8; a++)
                {
                    int[] l = Octant(k.Shrunk, a); o.U32At(a * 4, (uint)l.Length); refs.Add(new Ref { Off = 32 + a * 8, Key = key + ".octants", Add = o.N });
                    foreach (int x in l) o.U32((uint)x);
                }
                o.Zeros(32); Add(key + ".octants", o, 8, (int)Ph.Octants, i, 0).Refs = refs;
            }
            Blk b = Add(key, h, 16, V, i, 0).To(0xB0, key + ".vertices").To(0x78, key + ".shrunk").To(0x88, key + ".polygons").To(0xF0, key + ".materials").To(0x118, key + ".polymats").To(0x108, key + ".vpoly");
            if (lists) b.To(0xC0, key + ".octants").To(0xC8, key + ".octants", 32);
            b.Child = i;
        }

        static int[] Octant(int[][] s, int o)       // the vertices no other one beats on all three axes towards the octant's corner
        {
            int a = (o & 1) != 0 ? -1 : 1, b = (o & 2) != 0 ? -1 : 1, c = (o & 4) != 0 ? -1 : 1; List<int> keep = new List<int>();
            for (int i = 0; i < s.Length; i++)
            {
                int x = a * s[i][0], y = b * s[i][1], z = c * s[i][2]; bool beaten = false;
                foreach (int[] q in s) { int u = a * q[0], v = b * q[1], w = c * q[2]; if (u >= x && v >= y && w >= z && (u != x || v != y || w != z)) { beaten = true; break; } }
                if (!beaten) keep.Add(i);
            }
            return keep.ToArray();
        }

        void BuildComposite()
        {
            int n = kids.Count; Need(n < 0x7FFF, "too many collision shapes");
            double margin = kids[0].Margin; foreach (Kid k in kids) margin = Zn.Min(margin, k.Margin);
            Blk list = Add("comp.children", new Buf(n * 8), 16, (int)Ph.CompChildren); for (int i = 0; i < n; i++) list.To(i * 8, "comp.c" + i);
            Buf tr = new Buf(0, n * 64), fl = new Buf(0, n * 16);
            foreach (Kid k in kids)
            {
                float[] m = k.T;
                for (int r = 0; r < 3; r++) tr.F32(m[r * 3], m[r * 3 + 1], m[r * 3 + 2], F((double)F(4.0 * m[r * 3 + 1]) - F(3.0 * m[r * 3 + 2])));      // the fourth number: the row applied to (0, 4, -3)
                tr.F32(m[9], m[10], m[11]).U32(boneHash[0]); fl.U64(ChildType).U64(ChildInclude);
            }
            Add("comp.transforms", tr, 16, (int)Ph.CompTransforms); Add("comp.flags", fl, 16, (int)Ph.CompFlags);
            // name table: 16 places a group
            int ng = t.NameMapGroups; Buf names;
            if (ng != 0) { Need(ng > 0 && (ng & ng - 1) == 0, "the name table's group count is a power of two"); names = NameMap(ng); Need(names != null, "the composite's name table is too small"); }
            else for (ng = n <= 51 ? 4 : 8; (names = NameMap(ng)) == null; ng *= 2) Need(ng < 1 << 20, "more than 16 collision shapes of one name");
            Add("comp.namemap", new Buf(0).U32((uint)ng).U32((uint)n).U64(0), 16, (int)Ph.CompNameMap).To(8, "comp.namemap.groups");
            Add("comp.namemap.groups", names, 16, (int)Ph.CompNameGroups);
            // the tree: numbers of the box, first from the margin as computed (that gives 1 / quantum), then from the stored one
            float[] cen = new float[4], qu = new float[4], inv = new float[4]; float w = Zn.FromBits(t.CompositeRefCount), fm = F(margin);
            for (int k = 0; k < 4; k++)
            {
                double max = k < 3 ? compMax[k] : margin, min = k < 3 ? compMin[k] : w;
                Quant(max, min, out cen[k], out qu[k]); inv[k] = F((double)F(1.0 / F(max - cen[k])) * 32767);
            }
            List<int[]> nodes = Tree(cen, inv); Quant(fm, w, out cen[3], out qu[3]);
            Buf nd = new Buf(0, nodes.Count * 16); foreach (int[] x in nodes) { for (int k = 0; k < 6; k++) nd.I16(x[k]); nd.U16(x[6]).U16(x[7]); }
            Buf bv = new Buf(0, 0x70); bv.F32(compMin).U32(t.CompositeRefCount).F32(compMax).F32(fm).F32(cen).F32(inv).F32(qu).U64(0).U32((uint)(2 * n - 1)).U32((uint)(2 * n + 1)).Zeros(16);
            Add("comp.bvh", bv, 16, (int)Ph.CompBvh).To(0x50, "comp.bvh.nodes"); Add("comp.bvh.nodes", nd, 16, (int)Ph.CompNodes);
            for (int i = 0; i < n; i++) BuildKid(i);
            double[] max3 = { compMax[0], compMax[1], compMax[2] }, min3 = { compMin[0], compMin[1], compMin[2] }, mid = new double[3]; Zn.Sum s = new Zn.Sum();
            for (int k = 0; k < 3; k++) { mid[k] = F((double)F(max3[k] + min3[k]) * 0.5); double e = F(max3[k] - min3[k]); s.Add(e * e); }
            Buf h = BoundHead(0xB0, 6, t.CompositeFlags, t.CompositePartIndex, F((double)F(Math.Sqrt(s.Value)) * 0.5), t.CompositeNameHash, max3, margin, min3, t.CompositeRefCount, mid, t.CompositeMaterialLo, compCog, t.CompositeMaterialHi, compInertia, compVolume);
            h.U16At(0x98, n); h.U16At(0x9A, n); h.U32At(0x9C, t.Composite9C);
            Add("comp", h, 16, (int)Ph.Comp).To(0x70, "comp.children").To(0x78, "comp.transforms").To(0x80, "comp.transforms").To(0x88, "comp.flags").To(0x90, "comp.namemap").To(0xA0, "comp.bvh");
        }
        const ulong ChildType = 0x3E, ChildInclude = 0x2007F33E40;       // the same two words on every stock child

        Buf NameMap(int groups)                     // null when a group overflows
        {
            Buf b = new Buf(groups * 144); int[] fill = new int[groups];
            for (int g = 0; g < groups; g++) for (int i = 0; i < 16; i++) b.D[g * 144 + i] = 0x80;
            for (int i = 0; i < kids.Count; i++)
            {
                uint h = kids[i].Hash; int g = (int)(h >> 7 & (uint)(groups - 1)), k = fill[g]++; if (k >= 16) return null;
                b.D[g * 144 + k] = (byte)(h & 0x7F); b.U32At(g * 144 + 16 + k * 8, h); b.U32At(g * 144 + 20 + k * 8, (uint)i);
            }
            return b;
        }

        List<int[]> Tree(float[] cen, float[] inv)  // depth first, split at the median of the box centres on their widest axis
        {
            int n = kids.Count; int[][] leaf = new int[n][]; double[][] mid = new double[n][];
            for (int i = 0; i < n; i++)
            {
                float[] lo, hi; WorldBox(kids[i], out lo, out hi); leaf[i] = new int[] { 0, 0, 0, 0, 0, 0, i, 1 }; mid[i] = new double[3];
                for (int k = 0; k < 3; k++)
                {
                    leaf[i][k] = Zn.Clamp(Math.Floor(((double)lo[k] - cen[k]) * inv[k]), -32767, 32767); leaf[i][k + 3] = Zn.Clamp(Math.Ceiling(((double)hi[k] - cen[k]) * inv[k]), -32767, 32767);
                    mid[i][k] = ((double)lo[k] + hi[k]) * 0.5;
                }
            }
            List<int[]> nodes = new List<int[]>(); Split(Enumerable.Range(0, n).ToArray(), leaf, mid, nodes);
            for (int i = 0; i < 2; i++) nodes.Add(new int[] { 0, 0, 0, 0, 0, 0, 1, 0 });
            return nodes;
        }
        static int[] Split(int[] ids, int[][] leaf, double[][] mid, List<int[]> nodes)
        {
            if (ids.Length == 1) { nodes.Add(leaf[ids[0]]); return leaf[ids[0]]; }
            int ax = 0; double wide = -1;
            for (int k = 0; k < 3; k++) { double w = ids.Max(i => mid[i][k]) - ids.Min(i => mid[i][k]); if (w > wide) { wide = w; ax = k; } }
            ids = ids.OrderBy(i => mid[i][ax]).ThenBy(i => i).ToArray(); int h = ids.Length / 2, at = nodes.Count;
            int[] x = new int[8]; nodes.Add(x); int[] a = Split(ids.Take(h).ToArray(), leaf, mid, nodes), b = Split(ids.Skip(h).ToArray(), leaf, mid, nodes);
            for (int k = 0; k < 3; k++) { x[k] = Math.Min(a[k], b[k]); x[k + 3] = Math.Max(a[k + 3], b[k + 3]); }
            x[6] = nodes.Count - at; return x;
        }

        // ================================================================== root, archetype, groups, children, windows
        void BuildRoot()
        {
            int ng = groupBone.Count, nc = kids.Count; float[] cog = { F(compCog[0]), F(compCog[1]), F(compCog[2]) };
            Buf r = new Buf(0x110); r.U16At(0x30, t.RootU16_30); r.U16At(0x32, t.RootU16_32); r.U16At(0x34, ng); r.U16At(0x36, nc); r.F32At(0x60, cog); r.U32At(0x6C, t.RootCentreW);
            r.F32At(0x80, centre); r.F32At(0x8C, radius); r.F32At(0xB8, t.RootFloatB8); r.F32At(0xC0, Three(t.RootFloatC0)); r.F32At(0xCC, t.RootFloatCC, t.RootFloatD0); r.U16At(0xD8, t.RootU16_D8); r.U32At(0x100, (uint)nb);
            Add("root", r, 16).To(8, "pagemap").To(0x10, "archetype").To(0x18, "dr", 16).To(0x20, "groups", 8).To(0x28, "children", 16).To(0x38, "extra").To(0xA8, "name").To(0xF0, "glass");
            Add("pagemap", new Buf(0x30), 16, (int)Ph.PageMap);
            // masses: 300 x volume. The inertia goes over the sum in 64 bits, the stored mass over 32-bit steps
            float mass = 0; double mass64 = 0; float[] mk = new float[nc];
            for (int i = 0; i < nc; i++) { mk[i] = F(300.0 * Math.Abs((double)F(kids[i].Volume))); mass = F((double)mass + mk[i]); mass64 += mk[i]; }
            float[] ai = new float[3], ii = new float[3]; for (int k = 0; k < 3; k++) { ai[k] = F(compInertia[k] * F(mass64)); ii[k] = F(1.0 / ai[k]); }
            Buf a = new Buf(0, 0xD0); a.Zeros(16).U32(t.ArchType).U32(0).U64(0).U64(0).U64(t.ArchTypeFlags).U64(t.ArchIncludeFlags).U16(t.ArchPropertyFlags).U16(t.ArchRefCount).U16(t.ArchU16_3C).U16(0);
            a.F32(ai).F32(mass).F32(ii).F32(F(1.0 / mass)).F32(t.GravityFactor, t.MaxSpeed, t.MaxAngularSpeed, t.BuoyancyFactor);
            foreach (float[] x in new float[][] { t.DampingLinearC, t.DampingLinearV, t.DampingLinearV2, t.DampingAngularC, t.DampingAngularV, t.DampingAngularV2 }) { Need(x.Length == 4, "damping is four numbers"); a.F32(x); }
            Add("archetype", a, 16, (int)Ph.Archetype).To(0x18, "name").To(0x20, "comp");
            byte[] nm = Latin(d.Name, true); Add("name", nm, nm.Length, 16, (int)Ph.Name);
            BuildGroups(ng);
            Buf c = new Buf(0, 16 + nc * 0x50); c.U64((ulong)nc).U64(0); List<Ref> refs = new List<Ref>();
            for (int i = 0; i < nc; i++)
            {
                Kid k = kids[i]; Need(k.S.RecordRotation.Length == 4 && k.S.RecordOffset.Length == 3, "a shape's record: rotation 4, offset 3 numbers"); refs.Add(new Ref { Off = c.N + 0x30, Key = "comp.c" + i });
                c.F32(k.S.RecordRotation).F32(k.S.RecordOffset).U32(0); for (int j = 0; j < 3; j++) c.F32(F((double)F(k.Inertia[j]) * mk[i]));
                c.F32(mk[i]).U64(0).U64(ChildType).U64(ChildInclude).U16(k.Group).U16(i).U32(0);
            }
            Add("children", c, 16, (int)Ph.Children).Refs = refs;
            BuildComposite();
            Buf e = new Buf(0x20); e.U32At(0xC, t.ExtraU32C); Add("extra", e, 16, (int)Ph.Extra).To(0, "extra.records"); Add("extra.records", new Buf(0), 16, (int)Ph.ExtraRecords);
            Add("glass", Glass(), 16, (int)Ph.Glass);
        }

        static float[] Three(float[] v) { Need(v != null && v.Length == 3, "three numbers expected"); return v; }

        void BuildGroups(int ng)
        {
            Dictionary<int, int> at = new Dictionary<int, int>(); int[] parent = new int[ng]; for (int i = 0; i < ng; i++) at[groupBone[i]] = i;
            HashSet<int> used = new HashSet<int>(groupBone); foreach (string s in d.Groups.Keys) Need(bone.ContainsKey(s) && used.Contains(bone[s]), "group values for a bone without a collision shape: " + s);
            for (int i = 0; i < ng; i++) { int p = ParentGroup(groupBone[i], used); parent[i] = p < 0 ? None : at[p]; }
            Buf b = new Buf(0, 8 + ng * 0x70); b.U64((ulong)ng); int kid = 0;
            for (int i = 0; i < ng; i++)
            {
                ZwGroup g; if (!d.Groups.TryGetValue(d.Bones[groupBone[i]].Name, out g)) g = new ZwGroup();
                int first = Array.IndexOf(parent, i), count = parent.Count(p => p == i), from = kid; while (kid < kids.Count && kids[kid].Group == i) kid++;
                Need(g.Scales4A.Length == 22, "a group's scales are 22 bytes");
                b.U64(0).U32(boneHash[groupBone[i]]).U32(0).U32((uint)groupBone[i]).U16(first < 0 ? None : first).U16(parent[i]).U16(count).U16(from).U16(kid).U16(kid).U16(kid).U16(g.U16_22).U16(g.U16_24).U16(g.U16_26);
                foreach (double x in new double[] { g.Strength, g.ForceTransmissionScaleUp, g.ForceTransmissionScaleDown, g.JointStiffness, g.MinDamageForce, g.DamageHealth, g.Half34, g.Half36, g.Half38, g.Half3A, g.Half3C, g.Half3E, g.Half40, g.Half42, g.Half44, g.Half46, g.Half48 }) b.Half(x);
                b.Bytes(g.Scales4A).U16(g.U16_60).Half(g.Half62).Half(g.Half64).Half(g.Half66).U8(i).U8(0).Half(g.Half6A).Half(g.Half6C).Half(g.Half6E);
            }
            Add("groups", b, 16, (int)Ph.Groups);
        }

        Buf Glass()
        {
            // In rising order of the shapes' numbers: the game goes down this list and gives up at the first number past the one it
            // looks for. A window it does not find has no pane of its own to break in: its glass came off away from the car.
            List<ZwWindow> w = d.Windows.OrderBy(x => x.Child >= 0 && x.Child < newNumber.Length ? newNumber[x.Child] : -1).ToList(); int n = w.Count; Buf b = new Buf(12 + n * 8); b.Pad(16);
            b.D[0] = (byte)'H'; b.D[1] = (byte)'W'; b.D[2] = (byte)'G'; b.D[3] = (byte)'V'; b.U16At(4, 0x70); b.U16At(6, n);
            for (int i = 0; i < n; i++)
            {
                ZwWindow x = w[i]; Need(x.Child >= 0 && x.Child < newNumber.Length && x.Matrix != null && x.Matrix.Length == 15, "window " + i + ": its collision shape and a matrix of 15 numbers");
                int child = newNumber[x.Child], rows = 1; Buf g = new Buf(0);
                if (x.Grid == null) Need(x.Columns == 1, "window " + i + ": without a grid it has one column");
                else
                {
                    rows = x.Grid.Length; Buf cells = new Buf(0); Need(rows > 0, "window " + i + ": empty grid");
                    foreach (ZwRun[] row in x.Grid)
                    {
                        Need(row.Length == 1 || row.Length == 2, "window " + i + ": a row has one or two runs of cells"); g.U16(cells.N);
                        foreach (ZwRun r in row)
                        {
                            Need(r.Cells.Length > 0 && r.Start >= 0 && r.Start < 255 && r.Start + r.Cells.Length <= Math.Min(x.Columns, 256), "window " + i + ": a run of cells outside the grid");
                            cells.U8(r.Start).U8(r.Start + r.Cells.Length - 1).Bytes(r.Cells);
                        }
                        if (row.Length == 1) cells.U8(255);
                    }
                    g.Zeros(cells.N); Buffer.BlockCopy(cells.D, 0, g.D, g.N - cells.N, cells.N);
                }
                b.U32At(12 + i * 8, (uint)child); b.U32At(16 + i * 8, (uint)b.N);
                b.F32(x.Matrix).F32(x.Matrix33).Bytes(new byte[] { (byte)'C', (byte)'W', (byte)'G', (byte)'V' }).U16(child).U16(x.Geometry).U16(x.Columns).U16(rows).U32((uint)g.N).U64(0);
                b.F32(x.Float58, x.Float5C).U16(x.Word60).U16(x.Flags).F32(x.Float64).U64(0);
                int end = b.N + g.N; b.Zeros(g.N); Buffer.BlockCopy(g.D, 0, b.D, end - g.N, g.N); b.Pad(16);
            }
            b.U32At(8, (uint)b.N); return b;
        }

        // ================================================================== geometries
        class Geo
        {
            public ZwGeometry G; public int Count, Tail; public float[] Min, Max, Density; public ZwStream[] Streams; public bool[] OnBone;
            public int Meshlets, Triangles, References, Flags, F1; public Buf Data;           // meshlet data
        }

        // One geometry with bones on every vertex, as a rim's file has it (Rims.cs): its two blocks of data and the numbers that tell of them.
        internal class Packed { public byte[] Verts, Meshes; public int[] At = new int[52]; public byte[] Sizes = new byte[52], Formats = new byte[52]; public int Stride, Count, Meshlets, Triangles, References, F1, Tail; public float[] Min, Max, Density; }
        internal static Packed PackOne(ZwGeometry x, int bones)
        {
            CarDesc one = new CarDesc(); one.Materials.Add(new ZwMaterial()); ZftWriter w = new ZftWriter(one); w.nb = bones; Geo g = w.Plan(x);
            Packed r = new Packed { Count = g.Count, Meshlets = g.Meshlets, Triangles = g.Triangles, References = g.References, F1 = g.F1, Tail = g.Tail, Min = g.Min, Max = g.Max, Density = g.Density, Meshes = Exact(g.Data) };
            r.Verts = Exact(VertexData(g, r.At, r.Sizes, r.Formats, out r.Stride)); return r;
        }
        static byte[] Exact(Buf b) { byte[] r = new byte[b.N]; Buffer.BlockCopy(b.D, 0, r, 0, b.N); return r; }
        static Buf VertexData(Geo g, int[] offs, byte[] sizes, byte[] formats, out int stride)
        {
            for (int i = 0; i < 52; i++) offs[i] = 0x80;
            Buf data = new Buf(0x80, 0x80 + g.Streams.Sum(s => s.Data.Length + 3)); stride = 0;
            foreach (ZwStream s in g.Streams)
            {
                offs[s.Slot] = data.N; sizes[s.Slot] = (byte)s.Size; formats[s.Slot] = (byte)s.Format; stride += s.Size;
                data.U32At(HeadIndex[Array.IndexOf(HeadSlots, s.Slot)] * 4, (uint)(data.N / 2) << 8 | (uint)HeadCode(s.Size, s.Format)); data.Bytes(s.Data).Pad(4);
            }
            data.U32At(0x5C, 0x200); data.F32At(0x60, g.G.PositionOffset); data.U32At(0x6C, (uint)g.G.PositionMode); data.F32At(0x70, g.G.PositionScale); data.F32At(0x7C, 4f);
            return data;
        }

        static readonly int[] HeadSlots = { 0, 24, 4, 28, 29, 16, 20, 9, 25, 26, 30, 31, 33 }, HeadIndex = { 0, 1, 2, 3, 4, 6, 8, 11, 12, 13, 14, 15, 17 };
        static int HeadCode(int size, int format)
        {
            switch (size << 8 | format)
            {
                case 8 << 8 | 16: return 66; case 4 << 8 | 41: return 33; case 4 << 8 | 24: return 39; case 4 << 8 | 28: return 38; case 4 << 8 | 38: return 40;
                case 1 << 8 | 62: return 0; case 2 << 8 | 57: return 0; case 16 << 8 | 3: return 140; case 8 << 8 | 12: return 74; case 4 << 8 | 30: return 37;
            }
            return -1;
        }

        void PlanGeometries()
        {
            geos = d.Lods.Select(l => l == null ? null : l.Select(m => new Geo[m.Geometries.Count]).ToArray()).ToArray();
            List<Action> work = new List<Action>();
            for (int l = 0; l < geos.Length; l++)
                for (int m = 0; geos[l] != null && m < geos[l].Length; m++)
                {
                    Need(geos[l][m].Length > 0, "a model without geometries");
                    for (int g = 0; g < geos[l][m].Length; g++) { Geo[] to = geos[l][m]; int at = g; ZwGeometry x = d.Lods[l][m].Geometries[g]; work.Add(() => { to[at] = Plan(x); }); }
                }
            Parallel.ForEach(work, a => a());
            // the car's box, centre and radius, to 6 decimals
            float[] lo = { float.MaxValue, float.MaxValue, float.MaxValue }, hi = { float.MinValue, float.MinValue, float.MinValue }; Zn.Sum s = new Zn.Sum();
            foreach (Geo[][] l in geos) if (l != null) foreach (Geo[] m in l) foreach (Geo g in m) for (int k = 0; k < 3; k++) { if (g.Min[k] < lo[k]) lo[k] = g.Min[k]; if (g.Max[k] > hi[k]) hi[k] = g.Max[k]; }
            boxMin = new float[3]; boxMax = new float[3]; centre = new float[3];
            for (int k = 0; k < 3; k++)
            {
                boxMin[k] = Zn.Round6(lo[k]); boxMax[k] = Zn.Round6(hi[k]); centre[k] = Zn.Round6(((double)boxMin[k] + boxMax[k]) * 0.5);
                double e = (double)boxMax[k] - boxMin[k]; s.Add(e * e);
            }
            radius = Zn.Round6(Math.Sqrt(s.Value) * 0.5);
        }

        Geo Plan(ZwGeometry x)
        {
            Need(x.Id != null && x.Id.Length == 7, "a geometry's id is 7 bytes"); Need(x.Material >= 0 && x.Material < d.Materials.Count, "geometry with material number " + x.Material);
            Geo g = new Geo { G = x, Streams = x.Streams.OrderBy(s => s.Slot).ToArray() }; Need(g.Streams.Length > 0 && g.Streams[0].Slot == 0 && g.Streams[0].Size == 8, "a geometry starts with its places: slot 0, 8 bytes a vertex");
            int n = g.Count = g.Streams[0].Data.Length / 8; Need(n > 0 && n <= 65536, "a geometry holds 1 to 65536 vertices, not " + n); int before = -1;
            foreach (ZwStream s in g.Streams)
            {
                Need(s.Slot != before, "two streams in slot " + s.Slot); before = s.Slot; Need(s.Data.Length == n * s.Size, "stream length = vertex count (slot " + s.Slot + ")");
                if (Array.IndexOf(HeadSlots, s.Slot) < 0 || HeadCode(s.Size, s.Format) < 0) throw new NotSupportedException("ZftWriter: vertex stream slot " + s.Slot + ", size " + s.Size + ", format " + s.Format);
            }
            // places in metres
            Need(x.PositionMode >= 0 && x.PositionMode <= 2, "position mode " + x.PositionMode); float[] sc = Three(x.PositionScale), of = Three(x.PositionOffset); byte[] pd = g.Streams[0].Data;
            int a0 = x.PositionMode == 2 ? 0 : 2, a1 = x.PositionMode == 1 ? 0 : 1, a2 = x.PositionMode == 2 ? 2 : x.PositionMode == 1 ? 1 : 0; double[] p = new double[n * 3];
            for (int i = 0; i < n; i++)
            {
                ulong q = BitConverter.ToUInt64(pd, i * 8);
                p[i * 3 + a0] = (double)(q >> 8 & 0xFFFFFF) * sc[0] + of[0]; p[i * 3 + a1] = (double)((q & 0xFF) | (q >> 32 & 0xFFFF) << 8) * sc[1] + of[1]; p[i * 3 + a2] = (double)(q >> 48) * sc[2] + of[2];
            }
            g.Min = new float[3]; g.Max = new float[3];
            for (int k = 0; k < 3; k++) { double lo = p[k], hi = p[k]; for (int i = 3 + k; i < p.Length; i += 3) { if (p[i] < lo) lo = p[i]; if (p[i] > hi) hi = p[i]; } g.Min[k] = F(lo); g.Max[k] = F(hi); }
            int[] tr = x.Triangles; Need(tr != null && tr.Length > 0 && tr.Length % 3 == 0, "a geometry without triangles"); foreach (int v in tr) Need(v >= 0 && v < n, "triangle names vertex " + v + " of " + n);
            // bones: the one bone of every vertex, or FFFF when it has several
            ZwStream bs = g.Streams.FirstOrDefault(s => s.Slot == 20); int[] vb = null; g.OnBone = new bool[144 * 8]; g.OnBone[0] = true; bool tail = true;
            if (bs == null) { Need(x.Bone >= 0 && x.Bone < Math.Min(nb, 0x1000), "geometry on bone number " + x.Bone); g.Flags = 0x2000 | x.Bone * 2; g.F1 = 128; g.OnBone[x.Bone] = true; }
            else
            {
                g.Flags = bs.Size == 2 ? 2 : 0; g.F1 = bs.Size <= 2 ? 128 : 0; tail = bs.Size <= 2 || x.Tail; vb = new int[n]; int each = bs.Size <= 2 ? 1 : 4, w = bs.Size / each; Need(bs.Size != 8 || bs.Format == 12, "bone stream of 8 bytes: format 12");
                if (bs.Size == 4 && HeadCode(4, bs.Format) != 38 && HeadCode(4, bs.Format) != 37) throw new NotSupportedException("ZftWriter: bone stream format " + bs.Format);
                for (int i = 0; i < n; i++)
                {
                    long one = -1;
                    for (int k = 0; k < each; k++)
                    {
                        int at = (i * each + k) * w; long v = w == 1 ? bs.Data[at] : w == 2 ? BitConverter.ToUInt16(bs.Data, at) : BitConverter.ToUInt32(bs.Data, at);
                        long b = w == 4 ? v & 0xFFF : v; Need(b < nb, "vertex on bone number " + b); g.OnBone[b] = true; one = k == 0 || one == v ? v : -2;
                    }
                    vb[i] = one < 0 || one > None ? -2 : (int)one;
                }
            }
            MakeMeshlets(g, p, tr, vb, tail); g.Density = new float[4]; for (int k = 0; k < 4; k++) g.Density[k] = DensityOf(g, p, tr, 28 + k);
            return g;
        }

        /// <summary>the median over the triangles of area in space / area in texture space, 0 for a set that is absent or flat</summary>
        static float DensityOf(Geo g, double[] p, int[] tr, int slot)
        {
            ZwStream s = g.Streams.FirstOrDefault(q => q.Slot == slot); if (s == null) return 0;
            int n = g.Count; double[] uv = new double[n * 2];
            if (s.Size == 4) for (int i = 0; i < n * 2; i++) uv[i] = BitConverter.ToInt16(s.Data, i * 2) / 8192.0;
            else if (s.Size == 8 && s.Format == 16) for (int i = 0; i < n * 2; i++) uv[i] = BitConverter.ToSingle(s.Data, i * 4);
            else throw new NotSupportedException("ZftWriter: texture coordinates of size " + s.Size + ", format " + s.Format);
            if (s.Size == 4 && s.Format != 38) throw new NotSupportedException("ZftWriter: texture coordinates of format " + s.Format);
            double[] r = new double[tr.Length / 3]; int m = 0;
            for (int i = 0; i < tr.Length; i += 3)
            {
                int a = tr[i] * 2, b = tr[i + 1] * 2, c = tr[i + 2] * 2;
                double ua = Math.Abs((uv[b] - uv[a]) * (uv[c + 1] - uv[a + 1]) - (uv[c] - uv[a]) * (uv[b + 1] - uv[a + 1])) / 2; if (!(ua > 1e-12)) continue;
                a = tr[i] * 3; b = tr[i + 1] * 3; c = tr[i + 2] * 3;
                double x1 = p[b] - p[a], y1 = p[b + 1] - p[a + 1], z1 = p[b + 2] - p[a + 2], x2 = p[c] - p[a], y2 = p[c + 1] - p[a + 1], z2 = p[c + 2] - p[a + 2];
                double nx = y1 * z2 - z1 * y2, ny = z1 * x2 - x1 * z2, nz = x1 * y2 - y1 * x2, wa = Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
                if (wa > 1e-12) r[m++] = wa / ua;
            }
            if (m == 0) return 0;
            Array.Sort(r, 0, m); return F(r[m / 2]);
        }

        /// <summary>the triangles, in their order, in meshlets of at most 128 vertices and 128 triangles</summary>
        static void MakeMeshlets(Geo g, double[] p, int[] tr, int[] vb, bool tail)
        {
            Buf recs = new Buf(12, 4096), words = new Buf(0, tr.Length / 3 * 4), refs = new Buf(0, g.Count * 3), bones = new Buf(0, 1024);
            int[] local = new int[g.Count], stamp = new int[g.Count], v = new int[128]; int nv = 0, nt = 0, k = 0, t0 = 0, r0 = 0;
            for (int i = 0; ; i += 3)
            {
                bool end = i >= tr.Length; int fresh = 0;
                if (!end)
                {
                    int a = tr[i], b = tr[i + 1], c = tr[i + 2]; if (stamp[a] != k + 1) fresh++; if (b != a && stamp[b] != k + 1) fresh++; if (c != a && c != b && stamp[c] != k + 1) fresh++;
                }
                if (nt > 0 && (end || nt == 128 || nv + fresh > 128))
                {
                    Need(k < 2048, "a geometry with more than 2048 meshlets"); uint[] q = new uint[3]; double far = 0; double[] c = new double[3];
                    for (int a = 0; a < 3; a++)
                    {
                        double lo = p[v[0] * 3 + a], hi = lo; for (int j = 1; j < nv; j++) { double x = p[v[j] * 3 + a]; if (x < lo) lo = x; if (x > hi) hi = x; }
                        q[a] = (uint)Zn.Clamp(Zn.Round(((lo + hi) / 2 + 128) / 256 * 4095), 0, 4095); c[a] = q[a] / 4095.0 * 256 - 128;
                    }
                    for (int j = 0; j < nv; j++) { double x = p[v[j] * 3] - c[0], y = p[v[j] * 3 + 1] - c[1], z = p[v[j] * 3 + 2] - c[2], r = Math.Sqrt(Zn.Sum3(x * x, y * y, z * z)); if (r > far) far = r; }
                    int h = Zn.Half(far); while (Zn.HalfValue(h) < far) h++;
                    recs.U16(nv - 1 | nt - 1 << 7).U16(h).U16(r0 & 0xFFFF).U16(t0 & 0xFFFF).U32(q[0] | q[1] << 12).U32(q[2]);
                    for (int j = 0; j < nv; j++) refs.U16(v[j]);
                    if (tail) { int one = vb == null ? g.G.Bone : vb[v[0]]; if (vb != null) for (int j = 1; j < nv; j++) if (vb[v[j]] != one) one = -2; bones.U16(one < 0 ? None : one); }
                    t0 += nt; r0 += nv; nt = nv = 0; k++;
                }
                if (end) break;
                uint w = (uint)k << 21;
                for (int j = 0; j < 3; j++) { int a = tr[i + j]; if (stamp[a] != k + 1) { stamp[a] = k + 1; local[a] = nv; v[nv++] = a; } w |= (uint)local[a] << 7 * j; }
                words.U32(w); nt++;
            }
            Need(t0 < 65536 && r0 < 65536, "a geometry with more triangles or references than the game's 16-bit numbers hold");
            g.Meshlets = k; g.Triangles = t0; g.References = r0; g.Tail = tail ? 0x4000 : 0;
            recs.U16At(0, k); recs.U16At(2, g.Flags | 0x8000 | g.Tail); recs.U32At(4, (uint)t0); recs.U32At(8, (uint)r0);
            int size = recs.N + words.N + refs.N + (refs.N % 4 == 0 ? 0 : 2) + bones.N; size += (16 - size % 16) % 16; Buf o = g.Data = new Buf(size); int to = 0;
            foreach (Buf b in new Buf[] { recs, words, refs, bones }) { Buffer.BlockCopy(b.D, 0, o.D, to, b.N); to += b.N; }
        }

        // ================================================================== drawable
        static readonly byte[] SideRecord = { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x14, 2, 255, 255, 255, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0 };

        static Buf BufferObject(bool vertex, int bytes, int size)
        {
            Buf o = new Buf(size); o.U32At(8, (uint)bytes / 4); o.U16At(0xC, 4); o.U16At(0xE, vertex ? 9 : 8); o.U32At(0x10, vertex ? 0x1601u : 0x1380u); return o;
        }

        // geometries whose triangles are one and the same list are the same geometry in another level: the data is kept once
        readonly Dictionary<int[], string> drawn = new Dictionary<int[], string>();
        void BuildGeometry(Geo g, int number, int inModel)
        {
            string key = "geo" + number, from; const int M = (int)Ph.Mdl; bool again = drawn.TryGetValue(g.G.Triangles, out from); if (!again) drawn[g.G.Triangles] = from = key; int[] offs = new int[52];
            Buf lay = new Buf(0, 0x140); byte[] sizes = new byte[52], formats = new byte[52]; int stride; Buf data = VertexData(g, offs, sizes, formats, out stride);
            Need(stride < 256, "more than 255 bytes a vertex");
            if (!again) Add(key + ".vdata", data, 16, M, inModel, 1, number, 6).Phys = true;
            foreach (int o in offs) lay.U32((uint)o); lay.Bytes(sizes).Bytes(formats).U64(1 | (ulong)stride << 2 | (ulong)g.Count << 10);
            Add(key + ".layout", lay, 16, M, inModel, 1, number, 2);
            Add(key + ".vb", BufferObject(true, data.N, 0x50), 16, M, inModel, 1, number, 1).To(0x18, from + ".vdata").To(0x28, key + ".vb.side").To(0x40, key + ".layout");
            Add(key + ".vb.side", SideRecord, 0x20, 16, M, inModel, 1, number, 4);
            if (!again) Add(key + ".mdata", g.Data, 16, M, inModel, 1, number, 7).Phys = true;
            Buf mb = BufferObject(false, g.Data.N, 0x60); Buffer.BlockCopy(SideRecord, 0, mb.D, 0x40, 0x20);
            Add(key + ".mb", mb, 16, M, inModel, 1, number, 5).To(0x18, from + ".mdata").To(0x28, key + ".mb", 0x40);
            Buf ml = new Buf(0x20); ml.U16At(8, g.Meshlets); ml.U16At(10, g.Triangles & 0xFFFF); ml.D[12] = (byte)g.F1; ml.U16At(13, g.References & 0xFFFF); ml.D[15] = (byte)(g.Tail != 0 ? 0x80 : 0);
            Add(key + ".ml", ml, 16, M, inModel, 1, number, 3).To(0, key + ".mb");
            Buf go = new Buf(0x50); go.U32At(0x2C, (uint)nb); Buffer.BlockCopy(g.G.Id, 0, go.D, 0x31, 7);
            Add(key, go, 16, M, inModel, 1, number, 0).To(8, key + ".vb").To(0x40, key + ".ml");
        }

        void BuildMaterial(ZwMaterial m, int number)
        {
            string key = "mat" + number; const int M = (int)Ph.Mat; int nt = m.Params.TakeWhile(p => p.IsTexture).Count(), at = 0; Need(m.Params.Skip(nt).All(p => !p.IsTexture), "texture parameters come first");
            Need(m.Bucket < 8 && nt < 256, "material " + number + ": bucket 0 to 7"); Buf list = new Buf(0); list.U8(m.Params.Count > 0 ? 1 : 0).U8(nt).U16(0).U16(m.Params.Count).U8(0).U8(8); Buf cb = new Buf(8);
            for (int k = 0; k < m.Params.Count; k++)
            {
                ZwParam p = m.Params[k]; if (p.IsTexture) { list.U32(p.Name).U32((uint)k * 4); continue; }
                int n = p.Value == null ? 0 : p.Value.Length; Need(n == 4 || n == 8 || n == 12 || n == 16, "a material constant holds 1 to 4 floats");
                if (at / 16 != (at + n - 1) / 16) { int gap = (16 - at % 16) % 16; at += gap; cb.Zeros(gap); }
                Need(at < 0x1000, "material constants over 4096 bytes"); list.U32(p.Name).U32(3u | (uint)at << 8 | (uint)n << 20); cb.Bytes(p.Value); at += n;
            }
            Add(key + ".list", list, 16, M, number, 0, 0, 2); Blk block; int tex = 0;
            if (m.Params.Count == 0) block = Add(key + ".block", new Buf(0x20), 16, M, number, 0, 0, 1);
            else
            {
                cb.Zeros((16 - at % 16) % 16); tex = cb.N; cb.Zeros((nt + 4) * 8); List<Ref> refs = new List<Ref> { new Ref { Off = 0, Key = key + ".block", Add = 8 } };
                for (int k = 0; k < nt; k++)
                {
                    ZwParam p = m.Params[k]; if (!p.HasTexture) continue;
                    string e = key + ".ent" + k, r = key + ".ref" + k; refs.Add(new Ref { Off = tex + k * 8, Key = key + ".tex" + k });
                    Buf x = new Buf(0x50); x.U32At(0x10, 0x980); x.U32At(0x38, 0); x.U32At(0x3C, 0x00010001); x.U32At(0x40, 0x000100FF); x.U32At(0x44, 0x00010000);
                    Add(key + ".tex" + k, x, 16, M, number, 1, k, 3).To(0x30, r);
                    Add(e, new Buf(0).U64(6).U32(p.Hash32).U32(0), 16, M, number, 1, k, 4); Add(r, new Buf(0).U64(0).U64(p.Hash64), 16, M, number, 1, k, 5).To(0, e, 5);
                }
                block = Add(key + ".block", cb, 16, M, number, 0, 0, 1); block.Refs = refs;
            }
            Buf h = new Buf(0x40); h.U32At(0, m.Shader); h.U32At(4, 0x6D657461); h.D[0x18] = m.B18; h.D[0x39] = m.Bucket; h.U16At(0x3A, block.Len); h.D[0x3C] = (byte)(1 << m.Bucket); h.D[0x3D] = 0xFF;
            Blk o = Add(key, h, 16, M, number, 0, 0, 0).To(8, key + ".block").To(0x20, key + ".list"); if (tex != 0) o.To(0x10, key + ".block", tex);
        }

        void BuildDrawable()
        {
            Need(t.LodDistances.Length == 4 && (t.LodMasks == null || t.LodMasks.Length == 4) && t.WordsB8.Length == 3, "4 level distances, 4 level masks, 3 words");
            uint[] masks = t.LodMasks ?? new uint[4];
            if (t.LodMasks == null) for (int l = 0; l < geos.Length; l++) if (geos[l] != null) foreach (Geo[] m in geos[l]) foreach (Geo g in m) masks[l] |= 1u << (d.Materials[g.G.Material].Bucket & 0x7F) | 0xFF00;
            Buf h = new Buf(0x120); const int o = 16; h.U64At(0, 1); h.F32At(o + 0x20, centre); h.F32At(o + 0x2C, radius); h.F32At(o + 0x30, boxMin); h.F32At(o + 0x40, boxMax); h.F32At(o + 0x70, t.LodDistances);
            for (int i = 0; i < 4; i++) h.U32At(o + 0x80 + i * 4, masks[i]);
            for (int i = 0; i < 3; i++) h.U64At(o + 0xB8 + i * 8, t.WordsB8[i]);
            h.U16At(o + 0x100, t.Word100); h.U16At(o + 0x102, t.Word102);
            Blk dr = Add("dr", h, 16, (int)Ph.Dr).To(o + 0x10, "sg").To(o + 0x18, "skel").To(o + 0x90, "joints").To(o + 0xA8, "dr.name").To(o + 0xB0, "tabs").To(o + 0xE8, "dr.skelname");
            for (int i = 0; i < geos.Length; i++) if (geos[i] != null) dr.To(o + 0x50 + i * 8, "lod" + i);
            byte[] nm = Latin(t.DrawableName ?? d.Name + ".#ft", true); Add("dr.name", nm, nm.Length, 1, (int)Ph.DrName); nm = Latin(t.SkeletonName, true); Add("dr.skelname", nm, nm.Length, 1, (int)Ph.DrSkelName);
            int n = d.Materials.Count; Buf sg = new Buf(0x40); sg.U16At(0x18, n); sg.U16At(0x1A, n); Add("sg", sg, 16, (int)Ph.Sg).To(0x10, "sg.array");
            Blk arr = Add("sg.array", new Buf(n * 8), 8, (int)Ph.SgArray); for (int i = 0; i < n; i++) { arr.To(i * 8, "mat" + i); }
            for (int i = 0; i < n; i++) BuildMaterial(d.Materials[i], i);
            BuildSkeleton();
            Buf j = new Buf(0x70); j.U64At(0x10, 1); j.U32At(0x28, (uint)d.Joints.Count); j.U32At(0x2C, (uint)d.Joints.Count); Blk jb = Add("joints", j, 16, (int)Ph.Joints);
            if (d.Joints.Count > 0)
            {
                Buf r = new Buf(0, d.Joints.Count * 0x30); foreach (ZwJoint x in d.Joints) r.F32(Three(x.Min)).F32((float)-Math.PI).F32(Three(x.Max)).F32((float)Math.PI).U32(x.BoneHash).Zeros(12);
                jb.To(0x30, "joints.recs"); Add("joints.recs", r, 16, (int)Ph.JointRecs);
            }
            int mi = 0, gi = 0, boxes = 0; Buf t0 = new Buf(0), t1 = new Buf(0), t2 = new Buf(0), t3 = new Buf(0), t4 = new Buf(0);
            for (int l = 0; l < geos.Length; l++)
            {
                if (geos[l] == null) continue;
                int nm2 = geos[l].Length; Need(nm2 > 0, "a level without models"); Add("lod" + l, new Buf(0).U64(0).U16(nm2).U16(nm2).U32(0), 16, (int)Ph.Lod, l, 1).To(0, "lod" + l + ".models");
                Blk ms = Add("lod" + l + ".models", new Buf(nm2 * 8), 8, (int)Ph.Lod, l, 2); for (int i = 0; i < nm2; i++) ms.To(i * 8, "mdl" + (mi + i));
                t1.U16(mi).U16(mi + nm2);
                foreach (Geo[] md in geos[l])
                {
                    string key = "mdl" + mi; int ng = md.Length; const int M = (int)Ph.Mdl; t2.U16(gi).U16(gi + ng);
                    Buf m = new Buf(0x40); m.U16At(0x10, ng); m.U16At(0x12, ng); m.U32At(0x14, (uint)nb); m.U16At(0x30, 0x3100 + (l << 11) | nb & 255); m.U16At(0x34, 0x1FF); m.U16At(0x36, ng);
                    Add(key, m, 16, M, mi, 0, 0, 0).To(8, key + ".geoms").To(0x18, key + ".boxes").To(0x20, key + ".shaders").To(0x28, key + ".rows");
                    Blk gl = Add(key + ".geoms", new Buf(ng * 8), 8, M, mi, 0, 0, 1); for (int i = 0; i < ng; i++) gl.To(i * 8, "geo" + (gi + i));
                    Buf bx = new Buf(0), sh = new Buf(0), rows = new Buf(ng * 144);
                    if (ng > 1)
                    {
                        float[] lo = (float[])md[0].Min.Clone(), hi = (float[])md[0].Max.Clone();
                        foreach (Geo g in md) for (int k = 0; k < 3; k++) { if (g.Min[k] < lo[k]) lo[k] = g.Min[k]; if (g.Max[k] > hi[k]) hi[k] = g.Max[k]; }
                        bx.F32(lo).F32(lo[0]).F32(hi).F32(hi[0]);
                    }
                    for (int i = 0; i < ng; i++)
                    {
                        Geo g = md[i]; bx.F32(g.Min).F32(g.Min[0]).F32(g.Max).F32(g.Max[0]); sh.U16(g.G.Material); BuildGeometry(g, gi + i, mi);
                        for (int b = 0; b < g.OnBone.Length; b++) if (g.OnBone[b]) rows.D[i * 144 + (b >> 3)] |= (byte)(1 << (b & 7));
                        t0.F32(g.Density); t3.U16(boxes).U16(++boxes);
                        t4.F32(g.Min).F32(0f).F32(g.Max).F32(0f).F32(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f);        // one box in the car's own axes
                    }
                    Add(key + ".boxes", bx, 16, M, mi, 0, 0, 2); Add(key + ".shaders", sh, 16, M, mi, 0, 0, 3); Add(key + ".rows", rows, 16, M, mi, 0, 0, 4); mi++; gi += ng;
                }
            }
            Buf tb = new Buf(0x70); Buf[] tabs = { t0, t1, t2, t3, t4 }; int[] count = { gi * 4, t1.N / 4, t2.N / 4, gi, boxes }, align = { 4, 2, 2, 2, 16 }; Blk tk = null;
            for (int k = 0; k < 5; k++) { tb.U16At(k * 16 + 8, count[k]); tb.U16At(k * 16 + 10, count[k]); Add("tabs.t" + k, tabs[k], align[k], (int)Ph.Tabs, 2, k); }
            tk = Add("tabs", tb, 16, (int)Ph.Tabs, 1); for (int k = 0; k < 5; k++) tk.To(k * 16, "tabs.t" + k);
        }

        // ================================================================== layout
        static int Compare(Blk a, Blk b)            // large before small, then the order of making
        {
            if (a.Size != b.Size) return b.Size.CompareTo(a.Size);
            if (a.Align != b.Align) return b.Align.CompareTo(a.Align);
            for (int i = 0; i < a.Rank.Length && i < b.Rank.Length; i++) if (a.Rank[i] != b.Rank[i]) return a.Rank[i].CompareTo(b.Rank[i]);
            return a.Rank.Length != b.Rank.Length ? a.Rank.Length.CompareTo(b.Rank.Length) : a.Seq.CompareTo(b.Seq);
        }

        /// <summary>two pages: the whole 64 KiB of the size, then the rest; nothing crosses the line between them</summary>
        int Place(bool phys)
        {
            List<Blk> l = blocks.Where(b => b.Phys == phys && b.Key != "root").ToList(); l.Sort(Compare); if (!phys) l.Insert(0, byKey["root"]);
            int pos = 0; foreach (Blk b in l) pos = Up(pos, b.Align) + b.Size;
            for (int line = pos & ~0xFFFF; ; line += 0x10000)
            {
                pos = 0; List<Blk> late = new List<Blk>();
                foreach (Blk b in l) { int at = Up(pos, b.Align); if (at + b.Size <= line) { b.At = at; pos = at + b.Size; } else late.Add(b); }
                pos = line; foreach (Blk b in late) { b.At = Up(pos, b.Align); pos = b.At + b.Size; }
                // (the gap before the line makes the whole longer: past the next 64 KiB the game would draw its line there, through
                // a block, and what lies behind it is not in memory where the pointer says)
                int end = Up(pos, 16); if ((end & ~0xFFFF) == line) return end;
            }
        }
        static int Up(int pos, int align) { return (pos + align - 1) / align * align; }

        /// <summary>The order of the collision shapes as a reader of the first layout finds it: among blocks of one size the earlier
        /// shape stands first; a shape seen only among the blocks that moved up behind the line comes last. The finished file is
        /// laid out by that order (so writing what was read gives the same file again).</summary>
        int[] ShapeRanks()
        {
            int n = kids.Count; List<Blk> seq = blocks.Where(b => !b.Phys).OrderBy(b => b.At).ThenBy(b => b.Seq).ToList();
            Dictionary<long, int> last = new Dictionary<long, int>(); HashSet<int>[] next = new HashSet<int>[n]; int[] waits = new int[n]; bool[] seen = new bool[n]; long prev = long.MaxValue;
            foreach (Blk b in seq.Skip(1))
            {
                long k = (long)b.Size << 8 | (uint)b.Align; if (k > prev) continue;
                prev = k; if (b.Child < 0) continue;
                int c = b.Child, p; seen[c] = true;
                if (last.TryGetValue(k, out p) && p != c) { if (next[p] == null) next[p] = new HashSet<int>(); if (next[p].Add(c)) waits[c]++; }
                last[k] = c;
            }
            SortedSet<int> ready = new SortedSet<int>(Enumerable.Range(0, n).Where(i => seen[i] && waits[i] == 0)); int[] rank = new int[n]; int at = 0;
            while (ready.Count > 0) { int i = ready.Min; ready.Remove(i); rank[i] = at++; if (next[i] != null) foreach (int c in next[i]) if (--waits[c] == 0) ready.Add(c); }
            Need(at == seen.Count(s => s), "the collision shapes have no single order");
            for (int i = 0; i < n; i++) if (!seen[i]) rank[i] = at++;
            return rank;
        }

        byte[] Assemble()
        {
            Place(false); int[] rank = ShapeRanks();
            foreach (Blk b in blocks) if (b.Rank.Length > 1 && (b.Rank[0] == (int)Ph.Volumes || b.Rank[0] == (int)Ph.Octants)) b.Rank[1] = rank[b.Rank[1]];
            int virt = Place(false), phys = Place(true);
            byte[] pm = byKey["pagemap"].D; pm[8] = (byte)Pages(virt); pm[9] = (byte)Pages(phys);
            Need(virt < 0x10000000 && phys < 0x10000000, "the car is too large for one file");
            Buf f = new Buf(16 + virt + phys); f.D[0] = (byte)'R'; f.D[1] = (byte)'S'; f.D[2] = (byte)'C'; f.D[3] = (byte)'8';
            f.U32At(4, (uint)(0x1F00 | t.HeaderMarkA << 4 | t.HeaderMarkB)); f.U32At(8, (uint)(virt | t.HeaderMarkA)); f.U32At(12, (uint)(phys | t.HeaderMarkB));
            foreach (Blk b in blocks)
            {
                int at = 16 + (b.Phys ? virt : 0) + b.At; Buffer.BlockCopy(b.D, 0, f.D, at, b.Len);
                foreach (Ref r in b.Refs) { Blk to = byKey[r.Key]; f.U64At(at + r.Off, (to.Phys ? PBase : VBase) + (ulong)(to.At + r.Add)); }
            }
            virtSize = virt; return f.D;
        }
        static int Pages(int size) { return (size & 0xFFFF) == 0 || size < 0x10000 ? 1 : 2; }

        // ---- for tests: which block a place of the file belongs to
        int virtSize;
        internal static byte[] Write(CarDesc d, out Func<int, string> owner)
        {
            ZftWriter w = new ZftWriter(d); byte[] f = w.Make();
            owner = at =>
            {
                at -= 16; foreach (Blk b in w.blocks) { int o = b.At + (b.Phys ? w.virtSize : 0); if (at >= o && at < o + b.Len) return b.Key + " +0x" + (at - o).ToString("x"); }
                return at < 0 ? "header" : "padding";
            };
            return f;
        }
    }
}
