// Zft.cs: reader and writer for the game's model resources (.zft fragments), decoded form.
// A decoded resource is its virtual block followed by its physical block. A pointer is a u64: 0x50000000 + offset
// into the virtual block, or 0x60000000 + offset into the physical one.
// Layout notes: vicerpf docs/FORMAT.md "Models" (MIT, Ethan Aldrich), checked here on real files.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Czft
{
    class Res
    {
        public const ulong VBase = 0x50000000, PBase = 0x60000000;
        public readonly byte[] D; public readonly int Virt, Phys;

        public Res(byte[] data, int virt) { D = data; Virt = virt; Phys = data.Length - virt; }

        public int Off(ulong p)
        {
            if (p >= VBase && p < VBase + (ulong)Virt) return (int)(p - VBase);
            if (p >= PBase && p < PBase + (ulong)Phys) return Virt + (int)(p - PBase);
            return -1;
        }
        public int U8(int o) { return D[o]; }
        public int U16(int o) { return BitConverter.ToUInt16(D, o); }
        public uint U32(int o) { return BitConverter.ToUInt32(D, o); }
        public ulong U64(int o) { return BitConverter.ToUInt64(D, o); }
        public float F32(int o) { return BitConverter.ToSingle(D, o); }
        public int Ptr(int o) { return o < 0 || o + 8 > D.Length ? -1 : Off(U64(o)); }
        public string CStr(int o)
        {
            int e = o;
            while (e < D.Length && D[e] != 0) e++;
            return Encoding.GetEncoding(28591).GetString(D, o, e - o);
        }
    }

    struct Slot
    {
        public int Off, Size, Fmt;
    }

    class Geometry
    {
        public int At, Vb, VData, VLen, DeclAt, Ml, MlBuf, MData, MLen;
        public int Model, Index, Shader, ModelAt, Lod;
        public readonly SortedDictionary<int, Slot> Decl = new SortedDictionary<int, Slot>();
        // "1.0" in the nearest level of detail, "L1:1.0" in the next ...
        public string Key { get { return (Lod == 0 ? "" : "L" + Lod + ":") + Model + "." + Index; } }
    }

    class Bone
    {
        public string Name; public int Parent; public double[] Pos, Rot;
    }

    static class Zft
    {
        static readonly int[][] Axes = { new[] { 2, 1, 0 }, new[] { 2, 0, 1 }, new[] { 0, 1, 2 } };

        // Buffer object: +0x08 u32 length in units, +0x0C u16 (low 12 bits: bytes a unit), +0x18 data.
        static void Buffer_(Res r, int o, out int data, out int len)
        {
            data = r.Ptr(o + 0x18);
            len = (int)r.U32(o + 8) * (r.U16(o + 0xC) & 0xFFF);
        }

        public static Geometry ReadGeometry(Res r, int o)
        {
            var g = new Geometry { At = o };
            g.Vb = r.Ptr(o + 0x08);
            Buffer_(r, g.Vb, out g.VData, out g.VLen);
            g.DeclAt = r.Ptr(g.Vb + 0x40);
            // 52 slots: u32 offsets at +0, u8 sizes at +0xD0, u8 formats at +0x104
            for (int s = 0; s < 52; s++)
            {
                int fmt = r.D[g.DeclAt + 0x104 + s];
                if (fmt != 0) g.Decl[s] = new Slot { Off = (int)r.U32(g.DeclAt + s * 4), Size = r.D[g.DeclAt + 0xD0 + s], Fmt = fmt };
            }
            g.Ml = r.Ptr(o + 0x40);
            g.MlBuf = r.Ptr(g.Ml);
            Buffer_(r, g.MlBuf, out g.MData, out g.MLen);
            return g;
        }

        public static int Drawable(Res r) { return r.Ptr(0x18); }

        // The geometries of a drawable's model list, in order.
        public static List<Geometry> Geometries(Res r, int dr, int lod = 0)
        {
            var res = new List<Geometry>();
            int lp = r.Ptr(dr + 0x50 + lod * 8);
            if (lp < 0) return res;
            int mp = r.Ptr(lp), n = r.U16(lp + 8);
            for (int i = 0; i < n; i++)
            {
                int m = r.Ptr(mp + i * 8);
                int gp = r.Ptr(m + 8), gn = r.U16(m + 0x10), sh = r.Ptr(m + 0x20);
                for (int k = 0; k < gn; k++)
                {
                    var g = ReadGeometry(r, r.Ptr(gp + k * 8));
                    g.Model = i; g.Index = k; g.Shader = r.U16(sh + k * 2); g.ModelAt = m; g.Lod = lod;
                    res.Add(g);
                }
            }
            return res;
        }

        // Every geometry of the file: all its levels of detail, in the file's order.
        public static List<Geometry> AllGeometries(Res r, int dr)
        {
            var res = new List<Geometry>();
            for (int lod = 0; lod < 4; lod++) res.AddRange(Geometries(r, dr, lod));
            return res;
        }

        public static uint ShaderHash(Res r, int dr, int shader)
        {
            int sg = r.Ptr(dr + 0x10), sp = r.Ptr(sg + 0x10);
            return r.U32(r.Ptr(sp + shader * 8));
        }

        static double[] QMulVec(double[] q, double[] v)
        {
            double x = q[0], y = q[1], z = q[2], w = q[3];
            double tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
            return new[] { v[0] + w * tx + (y * tz - z * ty), v[1] + w * ty + (z * tx - x * tz), v[2] + w * tz + (x * ty - y * tx) };
        }

        static double[] QMul(double[] a, double[] b)
        {
            return new[] { a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
                           a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2] };
        }

        // The drawable's bones: name, parent, model-space position and rotation. BoneAt gives a bone's record.
        public static List<Bone> Bones(Res r, int dr)
        {
            var res = new List<Bone>();
            int sk = r.Ptr(dr + 0x18);
            if (sk < 0) return res;
            int n = r.U16(sk + 0x6C), bp = r.Ptr(sk + 0x28);
            for (int i = 0; i < n; i++)
            {
                int b = bp + i * 0x50;
                double[] q = { r.F32(b), r.F32(b + 4), r.F32(b + 8), r.F32(b + 12) };
                double[] t = { r.F32(b + 0x10), r.F32(b + 0x14), r.F32(b + 0x18) };
                int parent = BitConverter.ToInt16(r.D, b + 0x46);
                int np = r.Ptr(b + 0x30);
                var bone = new Bone { Name = np >= 0 ? r.CStr(np) : "", Parent = parent };
                if (parent >= 0 && parent < res.Count)
                {
                    var p = res[parent];
                    double[] rt = QMulVec(p.Rot, t);
                    bone.Pos = new[] { p.Pos[0] + rt[0], p.Pos[1] + rt[1], p.Pos[2] + rt[2] };
                    bone.Rot = QMul(p.Rot, q);
                }
                else { bone.Pos = t; bone.Rot = q; }
                res.Add(bone);
            }
            return res;
        }

        public static int BoneAt(Res r, int dr, int index)
        {
            int sk = r.Ptr(dr + 0x18);
            return r.Ptr(sk + 0x28) + index * 0x50;
        }

        static int Index(List<Bone> bones, string name)
        {
            for (int i = 0; i < bones.Count; i++) if (bones[i].Name == name) return i;
            return -1;
        }

        internal static bool Under(List<Bone> bones, int b, int root)
        {
            for (int hops = 0; b >= 0 && b < bones.Count && hops < 64; b = bones[b].Parent, hops++) if (b == root) return true;
            return false;
        }

        // The bones each axle hangs on, front then rear: for each wheel the bone right under the skeleton's first
        // bone that the wheel is below. One for both wheels on some cars (suspension_f, sus_classic_r), one a wheel
        // on others (sus_dw_modern_suv_lf ...). Null when the skeleton is not laid out that way.
        internal static int[][] AxleRoots(List<Bone> bones)
        {
            var res = new int[2][];
            string[][] wheels = { new[] { "wheel_lf", "wheel_rf" }, new[] { "wheel_lr", "wheel_rr" } };
            for (int a = 0; a < 2; a++)
            {
                var tops = new List<int>();
                foreach (string w in wheels[a])
                {
                    int top = Index(bones, w);
                    if (top < 0) return null;
                    for (int hops = 0; hops < 64 && bones[top].Parent > 0; hops++) top = bones[top].Parent;
                    if (bones[top].Parent != 0) return null;
                    if (!tops.Contains(top)) tops.Add(top);
                }
                res[a] = tops.ToArray();
            }
            return res[0].Intersect(res[1]).Any() ? null : res;
        }

        internal static bool UnderAny(List<Bone> bones, int b, int[] roots)
        {
            foreach (int root in roots) if (Under(bones, b, root)) return true;
            return false;
        }

        // The two axles of the game car as its skeleton has them: front y, rear y, front half track, rear half
        // track. Null when the skeleton is not laid out the way MoveAxles knows.
        public static double[] Axles(Res r, int dr)
        {
            var bones = Bones(r, dr);
            var res = new double[4];
            if (AxleRoots(bones) == null) return null;
            string[][] sets = { new[] { "wheel_lf", "wheel_rf" }, new[] { "wheel_lr", "wheel_rr" } };
            for (int a = 0; a < 2; a++)
            {
                int l = Index(bones, sets[a][0]), rr = Index(bones, sets[a][1]);
                double half = (bones[rr].Pos[0] - bones[l].Pos[0]) / 2;
                if (half < 0.2) return null;
                res[a] = (bones[l].Pos[1] + bones[rr].Pos[1]) / 2; res[2 + a] = half;
            }
            return res;
        }

        // Moves the wheels of the game car to where the new body has its own: every bone of an axle (the wheels,
        // hubs, shock ends ... all that hang under suspension_f or suspension_r) goes along the car with the axle
        // and out or in with the track. Only the bones' places change; the game takes the wheels from them.
        public static bool MoveAxles(byte[] d, int virt, double frontY, double rearY, double frontHalf, double rearHalf)
        {
            var r = new Res(d, virt);
            int dr = Drawable(r);
            double[] now = Axles(r, dr);
            if (now == null) return false;
            var bones = Bones(r, dr);
            var place = new Dictionary<int, double[]>();
            int[][] roots = AxleRoots(bones);
            double[] wantY = { frontY, rearY }, wantHalf = { frontHalf, rearHalf };
            for (int a = 0; a < 2; a++)
            {
                double dy = wantY[a] - now[a], xs = wantHalf[a] / now[2 + a];
                for (int b = 0; b < bones.Count; b++)
                    if (UnderAny(bones, b, roots[a])) place[b] = new[] { bones[b].Pos[0] * xs, bones[b].Pos[1] + dy, bones[b].Pos[2] };
            }
            foreach (var kv in place)
            {
                int p = bones[kv.Key].Parent;
                if (p < 0) continue;
                double[] pw = place.ContainsKey(p) ? place[p] : bones[p].Pos, q = bones[p].Rot;
                double[] local = QMulVec(new[] { -q[0], -q[1], -q[2], q[3] }, new[] { kv.Value[0] - pw[0], kv.Value[1] - pw[1], kv.Value[2] - pw[2] });
                int at = BoneAt(r, dr, kv.Key);
                PutF(d, at + 0x10, local[0]); PutF(d, at + 0x14, local[1]); PutF(d, at + 0x18, local[2]);
            }
            return true;
        }

        // ---- writing ---------------------------------------------------------------------------------------------
        // Packed positions (size 8, format 0x10): the stream, and the 0x20 bytes that go at +0x60 of the vertex data
        // (three offsets, the axis word, three scales, 4.0). The thinnest axis takes the 16-bit field.
        public static byte[] PackPositions(double[] pts, out byte[] head)
        {
            int n = pts.Length / 3;
            var lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue }; var hi = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (int i = 0; i < n; i++)
                for (int a = 0; a < 3; a++) { double v = pts[i * 3 + a]; if (v < lo[a]) lo[a] = v; if (v > hi[a]) hi[a] = v; }
            double[] ext = { hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2] };
            int thin = 0;
            for (int a = 1; a < 3; a++) if (ext[a] < ext[thin]) thin = a;
            int[] axes = Axes[thin];
            double[] bits = { 0xFFFFFF, 0xFFFFFF, 0xFFFF };
            var sc = new double[3]; var of = new double[3];
            for (int i = 0; i < 3; i++)
            {
                sc[i] = (float)(Math.Max(ext[axes[i]], 1e-6) / bits[i]);
                of[i] = (float)lo[axes[i]];
            }
            var stream = new byte[n * 8];
            var f = new ulong[3];
            for (int k = 0; k < n; k++)
            {
                for (int i = 0; i < 3; i++)
                {
                    double q = Math.Round((pts[k * 3 + axes[i]] - of[i]) / sc[i], MidpointRounding.ToEven);
                    f[i] = (ulong)Math.Min(bits[i], Math.Max(0, q));
                }
                ulong word = (f[0] << 8) | (f[1] & 0xFF) | ((f[1] >> 8) << 32) | (f[2] << 48);
                Buffer.BlockCopy(BitConverter.GetBytes(word), 0, stream, k * 8, 8);
            }
            head = new byte[0x20];
            for (int i = 0; i < 3; i++)
            {
                Buffer.BlockCopy(BitConverter.GetBytes((float)of[i]), 0, head, i * 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes((float)sc[i]), 0, head, 0x10 + i * 4, 4);
            }
            Buffer.BlockCopy(BitConverter.GetBytes((uint)thin), 0, head, 0xC, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(4.0f), 0, head, 0x1C, 4);
            return stream;
        }

        static double HalfValue(int h)
        {
            int e = (h >> 10) & 31, m = h & 1023;
            if (e == 0) return m * Math.Pow(2, -24);
            return (1 + m / 1024.0) * Math.Pow(2, e - 15);
        }

        // The smallest half float not below x (x > 0), as its 16 bits.
        public static int HalfUp(double x)
        {
            int e = (int)Math.Floor(Math.Log(x, 2));
            int h;
            if (e < -14) h = 0;
            else if (e > 15) return 0x7BFF;
            else h = ((e + 15) << 10) | (int)Math.Max(0, Math.Min(1023, Math.Floor((x / Math.Pow(2, e) - 1) * 1024)));
            if (h > 0) h--;                                   // start at or below, then walk up
            while (h < 0x7BFF && HalfValue(h) < x) h++;
            return h;
        }

        // The 16-byte header of a loose resource file (the game's own builder 0x1428CED60): 'RSC8',
        // (phys & 0xF) + 0x1F00 + (virt & 0xF) * 16, then the two size words of the location.
        public static void WriteLoose(string path, byte[] data, byte[] rsc)
        {
            uint u0 = BitConverter.ToUInt32(rsc, 0), u1 = BitConverter.ToUInt32(rsc, 4);
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(f))
            {
                w.Write(Encoding.ASCII.GetBytes("RSC8"));
                w.Write((u1 & 0xF) + 0x1F00 + (u0 & 0xF) * 0x10);
                w.Write(u0); w.Write(u1);
                w.Write(data);
            }
        }

        class Item
        {
            public byte[] Bytes; public int PtrAt, LenAt;
        }

        // A new resource from an old one and its geometries' parts (every geometry of the file, in the file's order):
        // the virtual block patched, the physical block laid out again. Returns the decoded bytes; rsc becomes the
        // 20-byte location record with the new sizes.
        public static byte[] Rebuild(byte[] data, int virt, ref byte[] rsc, List<KeyValuePair<Geometry, Part>> parts, out double[] boxLo, out double[] boxHi)
        {
            var v = new byte[virt];
            Buffer.BlockCopy(data, 0, v, 0, virt);
            var r = new Res(data, virt);
            var items = new List<Item>();
            foreach (var gp in parts)
            {
                Geometry g = gp.Key; Part p = gp.Value;
                Dictionary<int, int> offs;
                byte[] blob, md; int nm, nt, nr;
                try { blob = p.Blob(out offs); md = p.MeshletData(out nm, out nt, out nr); }
                catch (TooBig e) { throw new TooBig(e.Message + " [part " + g + "]"); }
                items.Add(new Item { Bytes = blob, PtrAt = g.Vb + 0x18, LenAt = g.Vb + 0x08 });
                items.Add(new Item { Bytes = md, PtrAt = g.MlBuf + 0x18, LenAt = g.MlBuf + 0x08 });
                foreach (var so in offs) Put32(v, g.DeclAt + so.Key * 4, (uint)so.Value);
                if (nt > 0xFFFF || nr > 0xFFFF) throw new TooBig(string.Format("a part holds at most 65,535 triangles and references ({0}, {1})", nt, nr));
                // count, triangles, flag, references, flag
                Put16(v, g.Ml + 8, nm); Put16(v, g.Ml + 10, nt); Put16(v, g.Ml + 13, nr);
                // The geometry's row of bones (its model's table at +0x28, 144 bytes a geometry, a bit a bone): the
                // bones its vertices name now. The game car's own row names the bones the game car's part used; a
                // model's pieces in that part hang on others, and the row was left saying what was no longer true.
                int rows = r.Ptr(g.ModelAt + 0x28);
                if (rows >= 0 && p.Slots.ContainsKey(20) && p.Count > 0)
                {
                    int row = rows + g.Index * 144;
                    Array.Clear(v, row, 144);
                    foreach (int b in BonesUsed(p)) if (b < 1152) v[row + b / 8] |= (byte)(1 << (b % 8));
                }
            }
            items = items.OrderByDescending(it => it.Bytes.Length).ToList();        // a stable sort, as the first tool's
            // Pages: the size's whole 64 KiB, then the rest. Nothing may cross that line, so the small things that fit
            // in under 64 KiB go last, after padding.
            var tail = new List<Item>();
            int tailLen = 0;
            while (items.Count > 0 && tailLen + items[items.Count - 1].Bytes.Length + 16 < 0xF000)
            {
                var it = items[items.Count - 1];
                items.RemoveAt(items.Count - 1);
                tail.Insert(0, it);
                tailLen += it.Bytes.Length + Pad(it.Bytes.Length, 16);
            }
            var phys = new MemoryStream();
            Action<List<Item>> put = group =>
            {
                foreach (var it in group)
                {
                    Zero(phys, Pad((int)phys.Length, 16));
                    Put64(v, it.PtrAt, Res.PBase + (ulong)phys.Length);
                    int unit = BitConverter.ToUInt16(v, it.LenAt + 4) & 0xFFF;
                    if (unit == 0 || it.Bytes.Length % unit != 0) throw new Failure(Two.T("حجم قطعة ما يطابق وحدة ملف اللعبة", "A part's size does not match the game file's unit"));
                    Put32(v, it.LenAt, (uint)(it.Bytes.Length / unit));
                    phys.Write(it.Bytes, 0, it.Bytes.Length);
                }
            };
            put(items);
            Zero(phys, Pad((int)phys.Length, 0x10000));
            put(tail);
            Zero(phys, Pad((int)phys.Length, 16));
            if (phys.Length % 0x10000 == 0) Zero(phys, 16);
            // bounds: each model's boxes (the whole, then one a geometry)
            var models = new List<int>(); var of = new Dictionary<int, List<KeyValuePair<Geometry, Part>>>();
            foreach (var gp in parts)
            {
                if (!of.ContainsKey(gp.Key.ModelAt)) { of[gp.Key.ModelAt] = new List<KeyValuePair<Geometry, Part>>(); models.Add(gp.Key.ModelAt); }
                of[gp.Key.ModelAt].Add(gp);
            }
            boxLo = new[] { 1e30, 1e30, 1e30 }; boxHi = new[] { -1e30, -1e30, -1e30 };
            foreach (int m in models)
            {
                int b = r.Ptr(m + 0x18), n = r.U16(m + 0x10);
                var boxes = new Dictionary<int, double[][]>();
                var lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue }; var hi = new[] { double.MinValue, double.MinValue, double.MinValue };
                bool changed = false;
                foreach (var gp in of[m])
                {
                    double[] l, h;
                    gp.Value.Box(out l, out h);
                    boxes[gp.Key.Index] = new[] { l, h };
                    for (int a = 0; a < 3; a++) { lo[a] = Math.Min(lo[a], l[a]); hi[a] = Math.Max(hi[a], h[a]); }
                    changed |= gp.Value.Changed;
                }
                for (int a = 0; a < 3; a++) { boxLo[a] = Math.Min(boxLo[a], lo[a]); boxHi[a] = Math.Max(boxHi[a], hi[a]); }
                if (!changed || b < 0) continue;
                var rows = new List<double[][]> { new[] { lo, hi } };
                if (n > 1) for (int i = 0; i < n; i++) rows.Add(boxes[i]);
                for (int i = 0; i < rows.Count; i++)
                {
                    double[] l = rows[i][0], h = rows[i][1];
                    float[] fl = { (float)l[0], (float)l[1], (float)l[2], (float)l[0], (float)h[0], (float)h[1], (float)h[2], (float)h[0] };
                    Buffer.BlockCopy(fl, 0, v, b + i * 32, 32);
                }
            }
            byte[] ph = phys.ToArray();
            var res = new byte[virt + ph.Length];
            Buffer.BlockCopy(v, 0, res, 0, virt);
            Buffer.BlockCopy(ph, 0, res, virt, ph.Length);
            uint u1 = BitConverter.ToUInt32(rsc, 4);
            var nrsc = (byte[])rsc.Clone();
            Put32(nrsc, 4, (uint)ph.Length | (u1 & 0xF));
            rsc = nrsc;
            int pm = r.Ptr(8);
            res[pm + 9] = (byte)((ph.Length & 0xFFFF) == 0 || ph.Length < 0x10000 ? 1 : 2);
            return res;
        }

        // Every bone a part's vertices name (slot 20, in whatever form the part keeps them), and bone 0. This is what
        // a geometry's 144-byte row in its model's table at +0x28 holds, a bit a bone: exact in the game's own files.
        // A geometry with no bone slot hangs whole on the one bone its row names (the propeller shaft, the fan).
        public static SortedSet<int> BonesUsed(Part p)
        {
            var used = new SortedSet<int> { 0 };
            if (!p.Slots.ContainsKey(20)) return used;
            int sz = p.Slots[20].Size; byte[] b = p.Raw[20];
            for (int i = 0; i < p.Count; i++)
            {
                if (sz == 1) used.Add(b[i]);
                else if (sz == 2) used.Add(BitConverter.ToUInt16(b, i * 2));
                else if (sz == 4) for (int j = 0; j < 4; j++) used.Add(b[i * 4 + j]);
                else if (sz == 8) for (int j = 0; j < 4; j++) used.Add(BitConverter.ToUInt16(b, i * 8 + j * 2));
                else if (sz == 16) for (int j = 0; j < 4; j++) used.Add((int)(BitConverter.ToUInt32(b, i * 16 + j * 4) & 0xFFF));
            }
            return used;
        }

        // More geometries in the file: each of `src` is made again `copies` times at the end of its own model, as a
        // part of its own (same material, same vertex layout, its own buffers). The game takes a car file with any
        // number of geometries in a model (seen: 99 in one model of a converted car that runs, against 15 here), so a
        // model does not have to be squeezed into the parts the game car happens to have.
        // A geometry is 0x50 bytes with its vertex buffer object (0x50) behind it; that points at a 0x20 record and the
        // 0x140 layout; the geometry's +0x40 is a 0x20 meshlet record whose +0 is a 0x40 buffer object with a 0x20
        // record of its own. A model: +0x08 geometry pointers, +0x10 and +0x12 their count, +0x18 the boxes (the
        // whole, then one a geometry when more than one), +0x20 a u16 material number each, +0x36 the count again.
        // Everything new goes behind the old virtual block, so no old pointer moves.
        public static byte[] Widen(byte[] data, ref int virt, ref byte[] rsc, List<Geometry> src, int copies)
        {
            var r = new Res(data, virt);
            var v = new MemoryStream();
            v.Write(data, 0, virt);
            Func<byte[], int> put = blob =>
            {
                Zero(v, Pad((int)v.Length, 16));
                // (the block is read as its whole 64 KiB and then the rest: nothing may lie across such a line)
                if ((int)v.Length / 0x10000 != ((int)v.Length + blob.Length - 1) / 0x10000) Zero(v, Pad((int)v.Length, 0x10000));
                int at = (int)v.Length; v.Write(blob, 0, blob.Length); return at;
            };
            Func<int, int, byte[]> cut = (at, len) => { var b = new byte[len]; Buffer.BlockCopy(data, at, b, 0, len); return b; };
            var fix = new List<KeyValuePair<int, ulong>>();      // pointers to set once all is laid
            int made = 0;
            foreach (var grp in src.GroupBy(g => g.ModelAt))
            {
                int m = grp.Key, n = r.U16(m + 0x10), gp = r.Ptr(m + 8), bx = r.Ptr(m + 0x18), sh = r.Ptr(m + 0x20);
                var ptrs = new List<ulong>(); var mats = new List<ushort>(); var boxes = new List<byte[]>();
                for (int i = 0; i < n; i++) { ptrs.Add(BitConverter.ToUInt64(data, gp + i * 8)); mats.Add((ushort)r.U16(sh + i * 2)); boxes.Add(cut(bx + (n > 1 ? i + 1 : 0) * 32, 32)); }
                foreach (Geometry g in grp)
                    for (int c = 0; c < copies; c++)
                    {
                        byte[] gb = cut(g.At, 0x50), vb = cut(g.Vb, 0x50), decl = cut(g.DeclAt, 0x140), ml = cut(g.Ml, 0x20), mb = cut(g.MlBuf, 0x40);
                        int vx = r.Ptr(g.Vb + 0x28), mx = r.Ptr(g.MlBuf + 0x28);
                        made++;
                        // (the eight bytes at +0x30 differ in every geometry of every file: kept different)
                        for (int k = 0; k < 4; k++) gb[0x34 + k] ^= (byte)(made * 0x9E3779B1u >> (k * 8));
                        var both = new byte[0xA0]; Buffer.BlockCopy(gb, 0, both, 0, 0x50); Buffer.BlockCopy(vb, 0, both, 0x50, 0x50);
                        int G = put(both), V = G + 0x50, D = put(decl), M = put(ml), B = put(mb);
                        fix.Add(new KeyValuePair<int, ulong>(G + 0x08, Res.VBase + (ulong)V));
                        fix.Add(new KeyValuePair<int, ulong>(V + 0x40, Res.VBase + (ulong)D));
                        fix.Add(new KeyValuePair<int, ulong>(G + 0x40, Res.VBase + (ulong)M));
                        fix.Add(new KeyValuePair<int, ulong>(M, Res.VBase + (ulong)B));
                        if (vx >= 0) fix.Add(new KeyValuePair<int, ulong>(V + 0x28, Res.VBase + (ulong)put(cut(vx, 0x20))));
                        if (mx >= 0) fix.Add(new KeyValuePair<int, ulong>(B + 0x28, Res.VBase + (ulong)put(cut(mx, 0x20))));
                        ptrs.Add(Res.VBase + (ulong)G); mats.Add((ushort)g.Shader); boxes.Add(cut(bx + (n > 1 ? g.Index + 1 : 0) * 32, 32));
                    }
                int N = ptrs.Count;
                // (the rows of bones, 144 bytes a geometry: a new geometry starts with the row of the one it is made from)
                int rw = r.Ptr(m + 0x28);
                if (rw >= 0)
                {
                    var ra = new byte[N * 144];
                    Buffer.BlockCopy(data, rw, ra, 0, n * 144);
                    int at = n;
                    foreach (Geometry g in grp) for (int c = 0; c < copies; c++) Buffer.BlockCopy(data, rw + g.Index * 144, ra, at++ * 144, 144);
                    fix.Add(new KeyValuePair<int, ulong>(m + 0x28, Res.VBase + (ulong)put(ra)));
                }
                var pa = new byte[N * 8]; var ma = new byte[N * 2 + Pad(N * 2, 16)]; var ba = new byte[(N + 1) * 32];
                for (int i = 0; i < N; i++) { Put64(pa, i * 8, ptrs[i]); Put16(ma, i * 2, mats[i]); Buffer.BlockCopy(boxes[i], 0, ba, (i + 1) * 32, 32); }
                Buffer.BlockCopy(data, bx, ba, 0, 32);
                fix.Add(new KeyValuePair<int, ulong>(m + 0x08, Res.VBase + (ulong)put(pa)));
                fix.Add(new KeyValuePair<int, ulong>(m + 0x18, Res.VBase + (ulong)put(ba)));
                fix.Add(new KeyValuePair<int, ulong>(m + 0x20, Res.VBase + (ulong)put(ma)));
                v.Position = m + 0x10; v.Write(BitConverter.GetBytes((ushort)N), 0, 2); v.Write(BitConverter.GetBytes((ushort)N), 0, 2);
                v.Position = m + 0x36; v.Write(BitConverter.GetBytes((ushort)N), 0, 2);
                v.Position = v.Length;
            }
            // The drawable's own tables (+0xB0: five arrays, each a pointer and its count twice): [0] four floats a
            // geometry, [1] a range of models a level of detail, [2] a range of geometries a model, [3] a range of boxes
            // a geometry, [4] the boxes, 80 bytes each (least corner, greatest corner, three axes). All geometries of
            // the file are counted through, model after model, so a new one shifts every one behind it: [0], [2], [3]
            // and [4] are laid out again in the new order, a new geometry with what the one it is made from has.
            int dr = Drawable(r), T = r.Ptr(dr + 0xB0);
            if (T >= 0)
            {
                int a0 = r.Ptr(T), n0 = r.U16(T + 8), a2 = r.Ptr(T + 0x20), n2 = r.U16(T + 0x28), a3 = r.Ptr(T + 0x30), n3 = r.U16(T + 0x38), a4 = r.Ptr(T + 0x40);
                var modelsInOrder = new List<int>();
                for (int lod = 0; lod < 4; lod++)
                {
                    int lp = r.Ptr(dr + 0x50 + lod * 8); if (lp < 0) continue;
                    int mp = r.Ptr(lp), mn = r.U16(lp + 8);
                    for (int i = 0; i < mn; i++) modelsInOrder.Add(r.Ptr(mp + i * 8));
                }
                if (modelsInOrder.Count != n2 || n0 != n3 * 4 || a0 < 0 || a2 < 0 || a3 < 0 || a4 < 0) throw new Failure(Two.T("جداول ملف السيارة ما هي بالشكل المعروف", "The car file's tables are not in the known form"));
                var f0 = new MemoryStream(); var f2 = new MemoryStream(); var f3 = new MemoryStream(); var f4 = new MemoryStream();
                int gAt = 0, bAt = 0;
                Action<int> take = old =>
                {
                    f0.Write(data, a0 + old * 16, 16);
                    int s = r.U16(a3 + old * 4), e = r.U16(a3 + old * 4 + 2);
                    f3.Write(BitConverter.GetBytes((ushort)bAt), 0, 2); bAt += e - s; f3.Write(BitConverter.GetBytes((ushort)bAt), 0, 2);
                    f4.Write(data, a4 + s * 80, (e - s) * 80);
                    gAt++;
                };
                for (int mi = 0; mi < n2; mi++)
                {
                    int s = r.U16(a2 + mi * 4), e = r.U16(a2 + mi * 4 + 2), m = modelsInOrder[mi];
                    f2.Write(BitConverter.GetBytes((ushort)gAt), 0, 2);
                    for (int k = s; k < e; k++) take(k);
                    foreach (Geometry g in src.Where(x => x.ModelAt == m)) for (int c = 0; c < copies; c++) take(s + g.Index);
                    f2.Write(BitConverter.GetBytes((ushort)gAt), 0, 2);
                }
                Action<int, byte[], int> set = (slot, bytes, count) =>
                {
                    fix.Add(new KeyValuePair<int, ulong>(T + slot * 16, Res.VBase + (ulong)put(bytes)));
                    v.Position = T + slot * 16 + 8; v.Write(BitConverter.GetBytes((ushort)count), 0, 2); v.Write(BitConverter.GetBytes((ushort)count), 0, 2);
                    v.Position = v.Length;
                };
                set(0, f0.ToArray(), gAt * 4); set(2, f2.ToArray(), n2); set(3, f3.ToArray(), gAt); set(4, f4.ToArray(), bAt);
            }
            Zero(v, Pad((int)v.Length, 16));
            byte[] nv = v.ToArray();
            foreach (var f in fix) Put64(nv, f.Key, f.Value);
            int phys = data.Length - virt;
            var res = new byte[nv.Length + phys];
            Buffer.BlockCopy(nv, 0, res, 0, nv.Length);
            Buffer.BlockCopy(data, virt, res, nv.Length, phys);
            var nrsc = (byte[])rsc.Clone();
            Put32(nrsc, 0, (uint)nv.Length | (BitConverter.ToUInt32(rsc, 0) & 0x8000000F));
            rsc = nrsc;
            int pm = r.Ptr(8);
            res[pm + 8] = (byte)((nv.Length & 0xFFFF) == 0 || nv.Length < 0x10000 ? 1 : 2);
            virt = nv.Length;
            return res;
        }

        static int Pad(int len, int to) { return (to - len % to) % to; }
        static void Zero(MemoryStream s, int n) { if (n > 0) s.Write(new byte[n], 0, n); }
        public static void Put16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        public static void Put32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        public static void Put64(byte[] b, int o, ulong v) { Put32(b, o, (uint)v); Put32(b, o + 4, (uint)(v >> 32)); }
        public static void PutF(byte[] b, int o, double v) { Buffer.BlockCopy(BitConverter.GetBytes((float)v), 0, b, o, 4); }
    }

    // A part that came out over one of the game's limits: the model is reduced further and tried again.
    class TooBig : Exception
    {
        public TooBig(string text) : base(text) { }
    }

    // A geometry in a form that can be changed and written back: its streams as bytes (one per slot, Count vertices
    // each), its triangles as vertex number triples, and its positions.
    class Part
    {
        public SortedDictionary<int, Slot> Slots;
        public int Count, MlFlags;
        public Dictionary<int, int[]> Head = new Dictionary<int, int[]>();      // slot -> (header entry, code)
        public Dictionary<int, byte[]> Raw = new Dictionary<int, byte[]>();
        public byte[] Header;
        public double[] Points;
        public int[] Tris;
        public bool Changed;

        static readonly int[][] Axes = { new[] { 2, 1, 0 }, new[] { 2, 0, 1 }, new[] { 0, 1, 2 } };

        public static Part Read(Res r, Geometry g)
        {
            var p = new Part { Slots = g.Decl };
            // A stream runs to the next one; each is padded to 4 bytes. The padding hides up to 3 bytes: the largest
            // count that fits all.
            var order = g.Decl.Keys.OrderBy(s => g.Decl[s].Off).ToList();
            int count = int.MaxValue;
            for (int i = 0; i < order.Count; i++)
            {
                Slot s = g.Decl[order[i]];
                int end = i + 1 < order.Count ? g.Decl[order[i + 1]].Off : g.VLen;
                count = Math.Min(count, (end - s.Off) / s.Size);
            }
            p.Count = count;
            for (int i = 0; i < 23; i++)
            {
                uint v = r.U32(g.VData + i * 4);
                if (v == 0) continue;
                int o = (int)(v >> 8) * 2;
                foreach (var kv in g.Decl) if (kv.Value.Off == o) p.Head[kv.Key] = new[] { i, (int)(v & 0xFF) };
            }
            foreach (var kv in g.Decl)
            {
                var b = new byte[count * kv.Value.Size];
                Buffer.BlockCopy(r.D, g.VData + kv.Value.Off, b, 0, b.Length);
                p.Raw[kv.Key] = b;
            }
            int first = g.Decl[0].Off;                                    // 0x80 packed, 0x60 floats
            p.Header = new byte[first];
            Buffer.BlockCopy(r.D, g.VData, p.Header, 0, first);
            p.Points = Positions(r, g, count);
            // meshlets: header, 16-byte records, triangles (vertex number triples), references
            int mb = g.MData;
            int mcount = r.U16(mb);
            p.MlFlags = r.U16(mb + 2);
            int ntri = (int)r.U32(mb + 4), nref = (int)r.U32(mb + 8);
            int triAt = mb + 12 + mcount * 16, refAt = triAt + ntri * 4;
            var firstRef = new int[mcount];
            for (int k = 0; k < mcount; k++) firstRef[k] = r.U16(mb + 12 + k * 16 + 4);
            // the triangles, grouped by meshlet in the meshlets' order
            var groups = new List<int>[mcount];
            for (int k = 0; k < mcount; k++) groups[k] = new List<int>();
            for (int i = 0; i < ntri; i++)
            {
                uint w = r.U32(triAt + i * 4);
                int k = (int)(w >> 21), bs = firstRef[k];
                groups[k].Add(r.U16(refAt + (bs + (int)(w & 0x7F)) * 2));
                groups[k].Add(r.U16(refAt + (bs + (int)((w >> 7) & 0x7F)) * 2));
                groups[k].Add(r.U16(refAt + (bs + (int)((w >> 14) & 0x7F)) * 2));
            }
            var tris = new List<int>(ntri * 3);
            foreach (var grp in groups) tris.AddRange(grp);
            p.Tris = tris.ToArray();
            return p;
        }

        static double[] Positions(Res r, Geometry g, int count)
        {
            Slot s = g.Decl[0];
            int bs = g.VData;
            var res = new double[count * 3];
            if (s.Size == 8 && s.Fmt == 0x10)
            {
                // offsets and scales go by field, not by axis
                double[] o3 = { r.F32(bs + 0x60), r.F32(bs + 0x64), r.F32(bs + 0x68) };
                int mode = (int)r.U32(bs + 0x6C);
                double[] s3 = { r.F32(bs + 0x70), r.F32(bs + 0x74), r.F32(bs + 0x78) };
                int[] ax = Axes[mode];
                for (int i = 0; i < count; i++)
                {
                    ulong w = r.U64(bs + s.Off + i * 8);
                    res[i * 3 + ax[0]] = ((w >> 8) & 0xFFFFFF) * s3[0] + o3[0];
                    res[i * 3 + ax[1]] = ((((w >> 32) & 0xFFFF) << 8) | (w & 0xFF)) * s3[1] + o3[1];
                    res[i * 3 + ax[2]] = (w >> 48) * s3[2] + o3[2];
                }
            }
            else if (s.Size == 12 && s.Fmt == 6)
            {
                for (int i = 0; i < count * 3; i++) res[i] = r.F32(bs + s.Off + i * 4);
            }
            else throw new Failure(string.Format(Two.T("شكل نقاط ما أعرفه في سيارة اللعبة (الحجم {0} والنوع {1:x})", "Unknown point form in the game car (size {0}, type {1:x})"), s.Size, s.Fmt));
            return res;
        }

        // The first bone number of each vertex, whatever the form, or null without bones.
        public int[] BonesAny()
        {
            if (!Slots.ContainsKey(20)) return null;
            int size = Slots[20].Size; byte[] raw = Raw[20];
            var res = new int[Count];
            if (size == 1) for (int i = 0; i < Count; i++) res[i] = raw[i];
            else if (size == 2) for (int i = 0; i < Count; i++) res[i] = BitConverter.ToUInt16(raw, i * 2);
            else if (size == 4) for (int i = 0; i < Count; i++) res[i] = raw[i * 4];
            else if (size == 8) for (int i = 0; i < Count; i++) res[i] = BitConverter.ToUInt16(raw, i * 8);
            else if (size == 16) for (int i = 0; i < Count; i++) res[i] = (int)(BitConverter.ToUInt32(raw, i * 16) & 0xFFF);
            else return null;
            return res;
        }

        // The one bone number of each vertex, or null when vertices are not bound to one bone.
        int[] BonesOne()
        {
            if (!Slots.ContainsKey(20) || (Slots[20].Size != 1 && Slots[20].Size != 2)) return null;
            return BonesAny();
        }

        // Leaves the part without triangles or vertices.
        public void Clear()
        {
            foreach (int s in Slots.Keys) Raw[s] = new byte[0];
            Points = new double[0]; Tris = new int[0]; Count = 0; Changed = true;
        }

        // The vertex data, and each slot's offset in it.
        public byte[] Blob(out Dictionary<int, int> offs)
        {
            var order = Slots.Keys.OrderBy(s => Slots[s].Off).ToList();
            var o = new MemoryStream();
            o.Write(Header, 0, Header.Length);
            offs = new Dictionary<int, int>();
            foreach (int s in order)
            {
                offs[s] = (int)o.Length;
                o.Write(Raw[s], 0, Raw[s].Length);
                int pad = (4 - (int)o.Length % 4) % 4;
                if (pad > 0) o.Write(new byte[pad], 0, pad);
            }
            byte[] res = o.ToArray();
            foreach (var kv in Head) Zft.Put32(res, kv.Value[0] * 4, (uint)((offs[kv.Key] / 2) << 8 | kv.Value[1]));
            return res;
        }

        // The meshlet data: groups of up to 128 triangles on up to 128 vertices, in the triangles' order.
        public byte[] MeshletData(out int meshlets, out int ntris, out int nrefs)
        {
            if (Count > 0x10000) throw new TooBig(string.Format("a part holds at most 65,536 vertices; this one has {0}", Count));
            var groupTris = new List<List<int>>(); var groupVerts = new List<List<int>>();
            var cur = new List<int>(); var verts = new List<int>();
            var local = new Dictionary<int, int>();
            var fresh = new List<int>(3);
            for (int t = 0; t < Tris.Length; t += 3)
            {
                fresh.Clear();
                for (int k = 0; k < 3; k++) { int v = Tris[t + k]; if (!local.ContainsKey(v) && !fresh.Contains(v)) fresh.Add(v); }
                if (cur.Count == 128 * 3 || local.Count + fresh.Count > 128)
                {
                    groupTris.Add(cur); groupVerts.Add(verts);
                    cur = new List<int>(); verts = new List<int>(); local = new Dictionary<int, int>();
                    fresh.Clear();
                    for (int k = 0; k < 3; k++) { int v = Tris[t + k]; if (!fresh.Contains(v)) fresh.Add(v); }
                }
                foreach (int v in fresh) { local[v] = local.Count; verts.Add(v); }
                cur.Add(local[Tris[t]]); cur.Add(local[Tris[t + 1]]); cur.Add(local[Tris[t + 2]]);
            }
            if (cur.Count > 0) { groupTris.Add(cur); groupVerts.Add(verts); }
            if (groupTris.Count > 2047) throw new TooBig(string.Format("a part holds at most 2,047 meshlets; this one needs {0}", groupTris.Count));
            int[] bones = BonesOne();
            var recs = new MemoryStream(); var words = new List<uint>(); var refs = new List<ushort>(); var tail = new List<ushort>();
            var bw = new BinaryWriter(recs);
            for (int k = 0; k < groupTris.Count; k++)
            {
                var vs = groupVerts[k]; var tr = groupTris[k];
                var lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue }; var hi = new[] { double.MinValue, double.MinValue, double.MinValue };
                foreach (int v in vs)
                    for (int a = 0; a < 3; a++) { double x = Points[v * 3 + a]; if (x < lo[a]) lo[a] = x; if (x > hi[a]) hi[a] = x; }
                var q = new int[3]; var c = new double[3];
                for (int a = 0; a < 3; a++)
                {
                    q[a] = (int)Math.Min(4095, Math.Max(0, Math.Round((lo[a] + hi[a]) / 2 * 16, MidpointRounding.ToEven) + 2048));
                    c[a] = (q[a] - 2048) / 16.0;
                }
                double rad = 0;
                foreach (int v in vs)
                {
                    double dx = Points[v * 3] - c[0], dy = Points[v * 3 + 1] - c[1], dz = Points[v * 3 + 2] - c[2];
                    double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (d > rad) rad = d;
                }
                bw.Write((ushort)((vs.Count - 1) | (tr.Count / 3 - 1) << 7));
                bw.Write((ushort)Zft.HalfUp(rad * 1.001 + 1e-4));
                bw.Write((ushort)(refs.Count & 0xFFFF));
                bw.Write((ushort)(words.Count & 0xFFFF));
                bw.Write((uint)(q[0] | q[1] << 12));
                bw.Write((uint)q[2]);
                for (int i = 0; i < tr.Count; i += 3) words.Add((uint)(tr[i] | tr[i + 1] << 7 | tr[i + 2] << 14 | k << 21));
                foreach (int v in vs) refs.Add((ushort)v);
                if (bones != null)
                {
                    int one = bones[vs[0]]; bool same = true;
                    foreach (int v in vs) if (bones[v] != one) { same = false; break; }
                    tail.Add((ushort)(same ? one : 0xFFFF));
                }
                else tail.Add(0xFFFF);
            }
            var o = new MemoryStream(); var ow = new BinaryWriter(o);
            ow.Write((ushort)groupTris.Count); ow.Write((ushort)MlFlags); ow.Write((uint)words.Count); ow.Write((uint)refs.Count);
            ow.Write(recs.ToArray());
            foreach (uint w in words) ow.Write(w);
            foreach (ushort w in refs) ow.Write(w);
            if ((MlFlags & 0x4000) != 0) foreach (ushort w in tail) ow.Write(w);
            int pad = (16 - (int)o.Length % 16) % 16;
            if (pad > 0) ow.Write(new byte[pad]);
            meshlets = groupTris.Count; ntris = words.Count; nrefs = refs.Count;
            return o.ToArray();
        }

        public void Box(out double[] lo, out double[] hi)
        {
            lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue }; hi = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (int i = 0; i < Points.Length; i++)
            {
                int a = i % 3;
                if (Points[i] < lo[a]) lo[a] = Points[i];
                if (Points[i] > hi[a]) hi[a] = Points[i];
            }
        }
    }
}
