// CarRecord.cs: the game's vehicle records, and putting a new car inside the one record the game makes its cars from.
//
// A vehicle record ("0DRP" at +0x10; the same form for a car's own `vehicleinfo` or `lights` record and for the
// game's one record of all cars) is a memory image whose addresses start at 0x50000000:
//   +0x20  the number of the root block (1 = the first block)
//   +0x28  four addresses: the structure table, the enum table, the block table, a fourth table
//   +0x48  how many rows each has (16 bits each)
// Structure table: 32-byte rows { name (64 bits; its low half is what blocks carry), flags, address of its fields,
// size, -, number of fields }. A field is 16 bytes { name, offset, kind, -, -, the structure it is (kind 5) }.
// Block table: 16-byte rows { type, size in bytes, address }. A block is one array of its type: of a structure
// (type = the structure's short name) or of plain values, at most 1 MB, each element at a multiple of its size.
// Inside the data nothing is an address: a pointer is offset << 20 | (block number), block numbers from 1.
// The root is a structure with one array at +0x28 { count, capacity, pointer }: a list of pointers to the
// record's objects. Every object has its name (32 bits) at +8, and the game finds objects by name.
//
// The game makes its cars from the one record of all cars. So a new car goes inside it: every object of the new
// car's `vehicleinfo` and `lights` records is copied to the end of the block of its type (with all it points at),
// and a pointer to it is added to the root's list. Each copied object first gets a name of its own (no object is
// shared between two cars in the game's own record), changed wherever the car's records use it.
// The result is the old image as it was, then every block that grew written anew, then a new block table.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Czft
{
    class CarRecord
    {
        public const long Base = 0x50000000;
        // The car's own object: its +8 is a pointer to its name's text, not a name.
        public const uint CarObject = 0xe59aa857;
        const int BlockMax = 0x100000;

        public class Field { public uint Name; public int Offset; public int Kind, Ref; public uint Of; }
        public class Shape { public int Size; public Field[] Fields; }
        public class Block { public uint Type; public byte[] Data; public long At; public bool Grown; }

        public byte[] Image;
        public readonly Dictionary<uint, Shape> Shapes = new Dictionary<uint, Shape>();
        public readonly List<Block> Blocks = new List<Block>();
        int root;

        static Failure Bad(string what) { return new Failure(Two.T("سجل من سجلات سيارات اللعبة مو بالصيغة المعروفة (", "One of the game's car records is not in the known form (") + what + ")"); }

        static int PlainSize(uint type)
        {
            switch (type)
            {
                case 0x1: case 0x10: case 0x11: return 1;
                case 0x15: case 0x4a: case 0x4d: return 4;
                case 0x7: case 0x17: case 0x4f: return 8;
                case 0x33: case 0x5c: return 16;
            }
            throw Bad(Two.T("نوع جزء ", "part type ") + type.ToString("x"));
        }

        int At(long address, int need)
        {
            long a = address - Base;
            if (a < 0 || a + need > Image.Length) throw Bad(Two.T("عنوان", "address"));
            return (int)a;
        }

        public CarRecord(byte[] image)
        {
            Image = image;
            if (image.Length < 0x60 || image[0x10] != '0' || image[0x11] != 'D' || image[0x12] != 'R' || image[0x13] != 'P') throw Bad(Two.T("البداية", "start"));
            int shapes = BitConverter.ToUInt16(image, 0x48), blocks = BitConverter.ToUInt16(image, 0x4c);
            int st = At(BitConverter.ToInt64(image, 0x28), shapes * 32), bt = At(BitConverter.ToInt64(image, 0x38), blocks * 16);
            for (int i = 0; i < shapes; i++)
            {
                int r = st + i * 32;
                int n = BitConverter.ToUInt16(image, r + 30);
                var s = new Shape { Size = BitConverter.ToInt32(image, r + 24), Fields = new Field[n] };
                int f = n == 0 ? 0 : At(BitConverter.ToInt64(image, r + 16), n * 16);
                for (int k = 0; k < n; k++)
                    s.Fields[k] = new Field { Name = BitConverter.ToUInt32(image, f + k * 16), Offset = BitConverter.ToInt32(image, f + k * 16 + 4), Kind = image[f + k * 16 + 8], Ref = BitConverter.ToUInt16(image, f + k * 16 + 10), Of = BitConverter.ToUInt32(image, f + k * 16 + 12) };
                if (s.Size <= 0) throw Bad(Two.T("حجم بنية", "structure size"));
                Shapes[BitConverter.ToUInt32(image, r)] = s;
            }
            for (int i = 0; i < blocks; i++)
            {
                int r = bt + i * 16;
                int size = BitConverter.ToInt32(image, r + 4);
                long at = BitConverter.ToInt64(image, r + 8) - Base;
                if (size < 0 || at < 0 || at + size > image.Length) throw Bad(Two.T("جزء", "part"));
                Blocks.Add(new Block { Type = BitConverter.ToUInt32(image, r), At = at });
            }
            root = BitConverter.ToInt32(image, 0x20) - 1;
            if (root < 0 || root >= Blocks.Count || !Shapes.ContainsKey(Blocks[root].Type) || Shapes[Blocks[root].Type].Size < 0x38) throw Bad(Two.T("الجذر", "root"));
        }

        int SizeOf(int block) { return BitConverter.ToInt32(Image, At(BitConverter.ToInt64(Image, 0x38), Blocks.Count * 16) + block * 16 + 4); }
        int ElementSize(uint type) { Shape s; return Shapes.TryGetValue(type, out s) ? s.Size : PlainSize(type); }

        // The record's objects: (block, offset inside it).
        public List<KeyValuePair<int, int>> Objects()
        {
            int r = (int)Blocks[root].At;
            int count = BitConverter.ToInt32(Image, r + 0x28);
            ulong p = BitConverter.ToUInt64(Image, r + 0x30);
            var res = new List<KeyValuePair<int, int>>();
            if (count == 0) return res;
            int lb = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
            if (lb < 0 || lb >= Blocks.Count || Blocks[lb].Type != 7 || off + count * 8 > SizeOf(lb)) throw Bad(Two.T("قائمة الأشياء", "list of things"));
            for (int i = 0; i < count; i++)
            {
                ulong v = BitConverter.ToUInt64(Image, (int)Blocks[lb].At + off + i * 8);
                int b = (int)(v & 0xFFFFF) - 1, o = (int)(v >> 20);
                if (b < 0 || b >= Blocks.Count || !Shapes.ContainsKey(Blocks[b].Type) || o + Shapes[Blocks[b].Type].Size > SizeOf(b)) throw Bad(Two.T("شي في القائمة", "a thing in the list"));
                res.Add(new KeyValuePair<int, int>(b, o));
            }
            return res;
        }

        // Where each element of the blocks of one structure starts in the image.
        public List<int> ElementsOf(uint type)
        {
            var res = new List<int>();
            Shape s;
            if (!Shapes.TryGetValue(type, out s)) return res;
            for (int b = 0; b < Blocks.Count; b++)
            {
                if (Blocks[b].Type != type) continue;
                int n = SizeOf(b) / s.Size;
                for (int i = 0; i < n; i++) res.Add((int)Blocks[b].At + i * s.Size);
            }
            return res;
        }

        public uint NameOf(KeyValuePair<int, int> obj) { return BitConverter.ToUInt32(Image, (int)Blocks[obj.Key].At + obj.Value + 8); }
        public uint TypeOf(KeyValuePair<int, int> obj) { return Blocks[obj.Key].Type; }

        // The names of the record's objects that a new car must have for itself.
        public IEnumerable<uint> OwnNames(uint car)
        {
            foreach (var o in Objects())
            {
                uint n = NameOf(o);
                if (TypeOf(o) != CarObject && n >= 0x10000 && n != car) yield return n;
            }
        }

        // A car's own tuning parts with models (bumpers, roofs, bonnets, bull bars...) were shaped for the game
        // car's body. The game deals them out by weighted lists of {part, weight}; every such part in the lists
        // becomes the game's own "nothing here", and so does its name in the plain lists that fix the parts of
        // a look, so a car with another body comes without them. The one kind that every car has exactly once
        // (its base set) stays. Returns how many places changed.
        /// <summary>A list of names kept as {count, room, pointer}, and where it starts in the image.</summary>
        public List<uint> Names(int field, out int at)
        {
            var res = new List<uint>(); at = -1; int n = BitConverter.ToInt32(Image, field); ulong p = BitConverter.ToUInt64(Image, field + 8); int b = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
            if (n <= 0 || b < 0 || b >= Blocks.Count || Blocks[b].Type != 0x4a || off + n * 4 > SizeOf(b)) return res;
            at = (int)Blocks[b].At + off;
            for (int i = 0; i < n; i++) res.Add(BitConverter.ToUInt32(Image, at + i * 4));
            return res;
        }
        public List<uint> Names(int field) { int at; return Names(field, out at); }

        public const uint Part = 0x0caef606, PartRow = 0x6442e507, BaseSet = 0xd418625e, Nothing = 0x3adb3357;
        const uint Exhaust = 0x80116e55;
        public int NoBodyParts()
        {
            Shape part;
            if (!Shapes.TryGetValue(Part, out part) || part.Size < 48) return 0;
            var withModels = new HashSet<uint>();
            // (an exhaust that brings a bonnet comes out through a hole in it: a choice in the garage, never what a car comes with)
            var lids = new HashSet<uint>(); foreach (int o in ElementsOf(0x77f2b89e)) if (Names(o + 16).Contains(Gta5.Joaat("bonnet_mesh"))) lids.Add(BitConverter.ToUInt32(Image, o + 8));
            foreach (var o in Objects())
            {
                if (TypeOf(o) != Part) continue;
                int at = (int)Blocks[o.Key].At + o.Value;
                uint cat = BitConverter.ToUInt32(Image, at + 12);
                // (the exhausts stay: the garage changes them on a new car as on a game car)
                if (cat != BaseSet && (cat != Exhaust || Names(at + 32).Any(x => lids.Contains(x))) && BitConverter.ToInt32(Image, at + 32) > 0) withModels.Add(NameOf(o));
            }
            int n = 0;
            for (int b = 0; b < Blocks.Count; b++)
            {
                // the weighted rows, and the plain lists of names that fix a look's parts
                int step = Blocks[b].Type == PartRow ? 8 : Blocks[b].Type == 0x4a ? 4 : 0;
                if (step == 0) continue;
                int at = (int)Blocks[b].At, size = SizeOf(b);
                for (int i = 0; i + step <= size; i += step)
                    if (withModels.Contains(BitConverter.ToUInt32(Image, at + i))) { Buffer.BlockCopy(BitConverter.GetBytes(Nothing), 0, Image, at + i, 4); n++; }
            }
            return n;
        }

        // How far (metres) the car is drawn from each of its files: the finest file first (kept in memory to the first number, drawn to
        // the second), then the middle file's two levels, then the far file's two. The game's cars have 15 15 30 70 140 500: a car
        // looked poorer from 15 m on than in the garage. A level already set further than this stays.
        public static readonly float[] Near = { 60, 60, 150, 300, 450, 750 };
        const int NearAt = 0x1bc;
        public static bool SeenFurther(byte[] image)
        {
            var r = new CarRecord(image); Shape s; bool any = false;
            if (!r.Shapes.TryGetValue(CarObject, out s) || s.Size != 1152) return false;
            foreach (int at in r.ElementsOf(CarObject))
            {
                var now = new float[Near.Length]; bool good = true;
                for (int i = 0; i < now.Length; i++) { now[i] = BitConverter.ToSingle(image, at + NearAt + i * 4); if (!(now[i] >= 1 && now[i] <= 10000) || (i > 1 && now[i] < now[i - 1])) good = false; }
                if (!good) continue;
                for (int i = 0; i < now.Length; i++) if (now[i] < Near[i]) { Buffer.BlockCopy(BitConverter.GetBytes(Near[i]), 0, image, at + NearAt + i * 4, 4); any = true; }
            }
            return any;
        }

        // What each numbered panel is made of as the car comes (record vehicleinfostr: 256 rows of 36 bytes, one per panel number,
        // the material's name first). A game car may come with chrome bumpers (the dorado does): the new car's painted bumpers
        // (numbers 2 and 3) start in the body's paint instead. The garage still changes them.
        const uint PanelSet = 0x578f6a03, PanelRow = 0xf5908771, PanelTable = 0x8b464cf4, ChromePanel = 0x5bc39423, BlackPanel = 0xf63e35b8;
        public static int BumpersAsBody(byte[] image)
        {
            var r = new CarRecord(image); Shape s; int n = 0;
            if (!r.Shapes.TryGetValue(PanelRow, out s) || s.Size != 36 || !r.Shapes.TryGetValue(PanelSet, out s) || s.Size != 0x28) return 0;
            foreach (int set in r.ElementsOf(PanelSet))
            {
                ulong p = BitConverter.ToUInt64(image, set + 8); int count = BitConverter.ToInt32(image, set), b = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
                if (count < 4 || b < 0 || b >= r.Blocks.Count || r.Blocks[b].Type != PanelRow || off + count * 36 > r.SizeOf(b)) continue;
                int at = (int)r.Blocks[b].At + off;
                // (and every other panel of the skin: an open game car's roof is cloth)
                foreach (int panel in new[] { 1, 2, 3, 4, 5, 0x3b, 0x3c, 0x3d, 0x3e, 0x3f, 0x40 })
                    if (panel < count && BitConverter.ToUInt32(image, at + panel * 36) != BitConverter.ToUInt32(image, at)) { Buffer.BlockCopy(image, at, image, at + panel * 36, 4); n++; }
                // the numbers the model's mirrors, grille, badges... took (GarageZones.cs): of what they are on the model
                foreach (var z in GarageZones.Looks)
                {
                    uint made = z.Value == GarageZones.Look.Paint ? BitConverter.ToUInt32(image, at) : z.Value == GarageZones.Look.Black ? BlackPanel : z.Value == GarageZones.Look.None ? 0 : ChromePanel;
                    if (made != 0 && z.Key < count && BitConverter.ToUInt32(image, at + z.Key * 36) != made) { Buffer.BlockCopy(BitConverter.GetBytes(made), 0, image, at + z.Key * 36, 4); n++; }
                }
            }
            return n;
        }

        // The game finds these tables by their names (every game car's differ). With the donor's names kept, of several new cars
        // from one donor only the last got its own tables and the rest the donor's: each car's tables get names of its own.
        public static int OwnTables(byte[] image, string name)
        {
            var r = new CarRecord(image); Shape s; var own = new Dictionary<uint, uint>(); int n = 0;
            if (!r.Shapes.TryGetValue(PanelSet, out s) || s.Size != 0x28 || !r.Shapes.TryGetValue(PanelTable, out s) || s.Size != 0x40) return 0;
            var places = r.ElementsOf(PanelSet).Select(a => a + 0x20).Concat(r.ElementsOf(PanelTable).SelectMany(a => new[] { a + 0x30, a + 0x34 })).ToList();
            foreach (int a in places) { uint h = BitConverter.ToUInt32(image, a); if (h >= 0x10000) own[h] = Gta5.Joaat(name + "_" + h.ToString("x8")); }
            foreach (int a in places)
            { uint to; if (own.TryGetValue(BitConverter.ToUInt32(image, a), out to)) { Buffer.BlockCopy(BitConverter.GetBytes(to), 0, image, a, 4); n++; } }
            return n;
        }

        // What a car appears with is drawn from its styles: each lists slots, a slot its options with their weights. With no slot for
        // the bumpers' finish the game picks one itself, often chrome, whatever the table above says. The game's own cars that want
        // them painted say so with a slot of one option of weight 100: so do these. (The keys are the same on every game car.)
        const uint StyleObject = 0xfc1c7000, SlotObject = 0x3aace08d, OptionObject = 0x6442e507;
        public static byte[] StylesWithBodyBumpers(byte[] image)
        {
            var bumpers = new[] { new uint[] { 0x0c11ae5a, 0xb0ce883c }, new uint[] { 0x18ec47fb, 0x3a5e7f0c } };   // slot, option: front, rear
            List<uint[]> told = GarageZones.Finish();        // the model's mirrors, grille, badges..., and its bumpers when they are not painted
            return StylesWith(image, bumpers.Where(f => !told.Any(g => g[0] == f[0])).Concat(told).ToArray());
        }
        // Every look of a car comes with this rim.
        public static byte[] StylesWithRim(byte[] image, string rim) { return StylesWith(image, new[] { new[] { RimKind, ScratchCar.Joaat(rim) } }); }
        // `finish`: slot (the options' category), option (0: the slot goes).
        static byte[] StylesWith(byte[] image, uint[][] finish)
        {
            var ours = new HashSet<uint>(finish.Select(f => f[0])); finish = finish.Where(f => f[1] != 0).ToArray();
            var r = new CarRecord(image); Shape s; byte[] one = null; var styles = new List<int>(); var lists = new List<byte[]>(); var counts = new List<int>();
            if (!r.Shapes.TryGetValue(StyleObject, out s) || s.Size != 240 || !r.Shapes.TryGetValue(SlotObject, out s) || s.Size != 64 || !r.Shapes.TryGetValue(OptionObject, out s) || s.Size != 8) return image;
            foreach (int style in r.ElementsOf(StyleObject))
            {
                int count = BitConverter.ToInt32(image, style + 0x30); ulong p = BitConverter.ToUInt64(image, style + 0x38);
                int b = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
                if (count <= 0 || b < 0 || b >= r.Blocks.Count || r.Blocks[b].Type != SlotObject || off + (long)count * 64 > r.SizeOf(b)) continue;
                var list = new byte[count * 64]; Buffer.BlockCopy(image, (int)r.Blocks[b].At + off, list, 0, list.Length);
                // a slot with a single option is the pattern: its table of draws serves the new ones
                for (int i = 0; i < count && one == null; i++)
                    if (BitConverter.ToInt32(list, i * 64 + 8) == 1 && BitConverter.ToInt32(list, i * 64 + 0x18) == 1 && BitConverter.ToInt32(list, i * 64 + 0x28) == 0 && BitConverter.ToInt32(list, i * 64 + 0x38) == 0)
                    { one = new byte[64]; Buffer.BlockCopy(list, i * 64, one, 0, 64); }
                var kept = new List<byte>();
                for (int i = 0; i < count; i++)
                {
                    uint k = BitConverter.ToUInt32(list, i * 64);
                    if (!ours.Contains(k)) kept.AddRange(new ArraySegment<byte>(list, i * 64, 64));          // (what the game car's own mirrors or grille are made of says nothing of the model's)
                }
                styles.Add(style); lists.Add(kept.ToArray());
            }
            if (one == null || styles.Count == 0) return image;
            int blocks = r.Blocks.Count; var m = new MemoryStream(); m.Write(image, 0, image.Length);
            while (m.Length % 16 != 0) m.WriteByte(0);
            long options = m.Length;
            foreach (uint[] f in finish) { m.Write(BitConverter.GetBytes(f[1]), 0, 4); m.Write(BitConverter.GetBytes(100f), 0, 4); }
            long slots = m.Length; var starts = new List<int>();
            for (int l = 0; l < lists.Count; l++)
            {
                byte[] list = lists[l]; starts.Add((int)(m.Length - slots)); m.Write(list, 0, list.Length);
                for (int k = 0; k < finish.Length; k++)
                {
                    var slot = (byte[])one.Clone(); Buffer.BlockCopy(BitConverter.GetBytes(finish[k][0]), 0, slot, 0, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(((ulong)(k * 8) << 20) | (ulong)(blocks + 1)), 0, slot, 0x10, 8); m.Write(slot, 0, 64);
                }
                counts.Add((int)(m.Length - slots - starts[l]) / 64);
            }
            int size = (int)(m.Length - slots); long table = m.Length;
            m.Write(image, r.At(BitConverter.ToInt64(image, 0x38), blocks * 16), blocks * 16);
            m.Write(BitConverter.GetBytes(OptionObject), 0, 4); m.Write(BitConverter.GetBytes(finish.Length * 8), 0, 4); m.Write(BitConverter.GetBytes(options + Base), 0, 8);
            m.Write(BitConverter.GetBytes(SlotObject), 0, 4); m.Write(BitConverter.GetBytes(size), 0, 4); m.Write(BitConverter.GetBytes(slots + Base), 0, 8);
            byte[] res = m.ToArray();
            Buffer.BlockCopy(BitConverter.GetBytes(table + Base), 0, res, 0x38, 8); Buffer.BlockCopy(BitConverter.GetBytes((ushort)(blocks + 2)), 0, res, 0x4c, 2);
            for (int i = 0; i < styles.Count; i++)
            {
                byte[] count = BitConverter.GetBytes(counts[i]);
                Buffer.BlockCopy(count, 0, res, styles[i] + 0x30, 4); Buffer.BlockCopy(count, 0, res, styles[i] + 0x34, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(((ulong)starts[i] << 20) | (ulong)(blocks + 2)), 0, res, styles[i] + 0x38, 8);
            }
            return res;
        }

        // The sets of lights a car's main part lists (each: which lamp bones shine, with which signal, and how). A game car
        // without side repeaters or day lamps lists no set for them, and a model's own then never shine.
        public const uint PartObject = 0xda592d57, SideLights = 0x57b2dfc6, DayLights = 0xf7da74a0;
        // The game's shared sets by lamp: the group's name, the model's lamps it needs, and its sets (first: the one to give).
        // A game car whose tail lamps belong to its bed lists none for them with its body, and a model's stayed dark on it.
        // Only what is missing is given, and only for lamps the model has: a second set of a group, or one for a lamp that
        // is not there, shone on its own (a strong yellow light at the back of a car without fog lamps).
        static readonly string[,] LampSets = {
            { "f2f2c98b", "taillight", "93c5cfcd 2e0e0ec9 63ac267d d5a76d61 7ba9fe70 d84428db 6b9a1add d98599ca f59269c9" },
            { "3bfdca20", "taillight", "de96c561 75a1f609 0db39fa1 2c8e4080 20816ac1 d482efc2 f2e669b9 d347021b e10f5983 d81a091d bc809569 b0ee652a" },
            { "7f93c8a3", "brakelight_m", "ee242f0a dbf83090 c15521f8 86eb1167" },
            { "998545c4", "taillight", "09e9d67c acb4b8ab 3e1d8698 3788f6f6" },
            { "fcb5ce0a", "indicator_lr|indicator_rr", "251c2940 9d5ebd3a 870c2e0f bdb01b77 bc4c9f31 6ff06648 a98dffab ab3d3396" },
            { "2fc72b89", "indicator_lf|indicator_rf", "ae7de710 83204734 1c9f6816" },
            { "fd337276", "reversinglight", "9b80dbf4 370f2290 c8e4b5d0" },
            { "78ac02bc", "headlight", "f9d9cf8d d5f3c569 60aac6de 468a453e 5aebf57a cc41456d 4fcd970c 8cdc649f c46244b3 d736058e 1690ad5d 1e8ea06a 8f20161a ea0a9d70 c0a2fbcf 0de6f977 a5109749 d93ebc2e 21d3f651 eeffdd86 2706fcb5 3297d7d4 e1d3ef8d 6f4252fa f145db0b ba4eac9b e7ccd468 e5b33d4d 3a8d0423 95f32cdc 5a92e310 57e114e2 ff3904ae 8df8a2da 8ae7c62d 926b3065 c6f68b0f 420dfe70 8032cb10 b822fe2f 24c8d707 b674c156 a7950775 7ccb4ef9 3ef33d38 4a248c40 7600fbb7 5d790877 0a762c1e 685acb8d 97fd6a1e 8d95ec62 5b9361e2 7e761b86 b54dcc2d eb60e04a 76911cc3 58efbf5e aec936e3 ed5b7362 338202e9 53c64eb7 e64deb8e 2fed0bd9 3789c35e d9895b93 38288f5d 88041952 02938882 7dd4dbe6 0fe64201 8a9fef12 4e318068 4695878b 4d227d0b c2946419 c7500e81 1404a8db 71634416 5054d41f" },
            { "00c86367", "foglight", "15a80ced a8c72911 f4d81869 6c500f1c" },
        };
        public static uint[] MissingLights(byte[] image, IEnumerable<string> lamps)
        {
            var r = new CarRecord(image); var give = new List<uint> { SideLights, DayLights }; var own = new Dictionary<uint, uint>(); Shape s;
            if (lamps == null || !r.Shapes.TryGetValue(PartObject, out s)) return give.ToArray();
            foreach (int at in r.ElementsOf(0x865400aa)) own[BitConverter.ToUInt32(image, at + 8)] = BitConverter.ToUInt32(image, at + 16);
            var listed = new HashSet<uint>(); foreach (int at in r.ElementsOf(PartObject)) foreach (uint n in r.Names(at + 0x10)) listed.Add(n);
            for (int i = 0; i < LampSets.GetLength(0); i++)
            {
                uint group = Convert.ToUInt32(LampSets[i, 0], 16); string[] need = LampSets[i, 1].Split('|'); var sets = LampSets[i, 2].Split(' ').Select(x => Convert.ToUInt32(x, 16)).ToList();
                if (!lamps.Any(l => need.Any(l.StartsWith)) || sets.Any(listed.Contains) || listed.Any(n => { uint g; return own.TryGetValue(n, out g) && g == group; })) continue;
                give.Add(sets[0]);
            }
            return give.ToArray();
        }
        // The game's shared brake sets shine on the tail lamps of the body or on brake lamps of their own, none on both a wing's lamp
        // and the lid's. A car with a lamp on each gets a set of its own: the one it lists, with the same rows again for the lid's
        // bones. `shared`: the game's record of its shared sets, which also has the two structures a car's own record lacks.
        const uint SetObject = 0x865400aa, SetRow = 0xba860a07, Brakes = 0x3bfdca20;
        public static byte[] BrakeOnLid(byte[] image, byte[] shared, string car)
        {
            var r = new CarRecord(image); var g = new CarRecord(shared); Shape s;
            if (!g.Shapes.TryGetValue(SetObject, out s) || s.Size != 0x28 || !g.Shapes.TryGetValue(SetRow, out s) || s.Size != 0x40 || !r.Shapes.ContainsKey(PartObject)) return image;
            var from = new Dictionary<uint, KeyValuePair<byte[], int>>();
            foreach (var k in new[] { g, r }) foreach (int at in k.ElementsOf(SetObject)) if (BitConverter.ToUInt32(k.Image, at + 0x10) == Brakes) from[BitConverter.ToUInt32(k.Image, at + 8)] = new KeyValuePair<byte[], int>(k.Image, at);
            int place = -1; uint most = 0;
            foreach (int at in r.ElementsOf(PartObject))
            { int first; List<uint> names = r.Names(at + 0x10, out first); if (names.Count <= most) continue; int i = names.FindIndex(from.ContainsKey); if (i >= 0) { most = (uint)names.Count; place = first + i * 4; } }
            if (place < 0) return image;
            // the rows
            var had = from[BitConverter.ToUInt32(image, place)]; CarRecord of = had.Key == image ? r : g; int n = BitConverter.ToInt32(had.Key, had.Value + 0x18); ulong p = BitConverter.ToUInt64(had.Key, had.Value + 0x20);
            int start = (int)of.Blocks[(int)(p & 0xFFFFF) - 1].At + (int)(p >> 20); var rows = new List<byte[]>();
            for (int i = 0; i < n; i++) { var row = new byte[64]; Buffer.BlockCopy(had.Key, start + i * 64, row, 0, 64); rows.Add(row); }
            // (a lamp key lights one bone, the last row's: each lamp added takes a key of its own, one of the middle lamps the car lacks)
            int spare = 6;
            foreach (string[] w in new[] { new[] { "taillight_l", "brakelight_l", "taillight_m" }, new[] { "taillight_r", "brakelight_r", "taillight_m1" } })
            {
                byte[] like = rows.FirstOrDefault(x => BitConverter.ToUInt32(x, 4) == Gta5.Joaat(w[0])), own = like ?? rows.FirstOrDefault(x => BitConverter.ToUInt32(x, 4) == Gta5.Joaat(w[1])); if (own == null) return image;
                foreach (string bone in like == null ? new[] { w[0], w[2] } : new[] { w[2] }) { uint key = Gta5.Joaat("brakelight_m" + spare--); rows.RemoveAll(x => BitConverter.ToUInt32(x, 0) == key); var row = (byte[])own.Clone(); BitConverter.GetBytes(key).CopyTo(row, 0); BitConverter.GetBytes(Gta5.Joaat(bone)).CopyTo(row, 4); rows.Add(row); }
            }
            // the car's list of its objects, one longer
            int root = (int)r.Blocks[r.root].At, count = BitConverter.ToInt32(image, root + 0x28); ulong lp = BitConverter.ToUInt64(image, root + 0x30); int lb = (int)(lp & 0xFFFFF) - 1;
            if (count <= 0 || lb < 0 || lb >= r.Blocks.Count || r.Blocks[lb].Type != 7) return image;
            int blocks = r.Blocks.Count, kinds = BitConverter.ToUInt16(image, 0x48); var m = new MemoryStream(); m.Write(image, 0, image.Length); Action even = () => { while (m.Length % 16 != 0) m.WriteByte(0); }; even();
            uint name = Gta5.Joaat(car + "_brake_on_lid");
            long rowsAt = m.Length; foreach (byte[] row in rows) m.Write(row, 0, 64);
            long setAt = m.Length; var set = new byte[0x28]; BitConverter.GetBytes(name).CopyTo(set, 8); BitConverter.GetBytes(Brakes).CopyTo(set, 0x10); BitConverter.GetBytes(rows.Count).CopyTo(set, 0x18); BitConverter.GetBytes(rows.Count).CopyTo(set, 0x1c); BitConverter.GetBytes((ulong)(blocks + 1)).CopyTo(set, 0x20);
            m.Write(set, 0, set.Length); even();
            long listAt = m.Length; m.Write(image, (int)r.Blocks[lb].At + (int)(lp >> 20), count * 8); m.Write(BitConverter.GetBytes((ulong)(blocks + 2)), 0, 8); even();
            // the structures the record lacks, with their fields
            var more = new List<byte[]>(); int theirs = g.At(BitConverter.ToInt64(shared, 0x28), BitConverter.ToUInt16(shared, 0x48) * 32);
            for (int i = 0; i < BitConverter.ToUInt16(shared, 0x48); i++)
            {
                uint kind = BitConverter.ToUInt32(shared, theirs + i * 32); if ((kind != SetObject && kind != SetRow) || r.Shapes.ContainsKey(kind)) continue;
                var row = new byte[32]; Buffer.BlockCopy(shared, theirs + i * 32, row, 0, 32); int fields = BitConverter.ToUInt16(row, 30) * 16, fa = g.At(BitConverter.ToInt64(row, 16), fields);
                BitConverter.GetBytes(m.Length + Base).CopyTo(row, 16); m.Write(shared, fa, fields); more.Add(row);
            }
            even(); long kindsAt = m.Length; m.Write(image, r.At(BitConverter.ToInt64(image, 0x28), kinds * 32), kinds * 32); foreach (byte[] row in more) m.Write(row, 0, 32);
            long table = m.Length; m.Write(image, r.At(BitConverter.ToInt64(image, 0x38), blocks * 16), blocks * 16);
            foreach (var b in new[] { new { K = SetRow, S = rows.Count * 64, A = rowsAt }, new { K = SetObject, S = 0x28, A = setAt }, new { K = 7u, S = (count + 1) * 8, A = listAt } })
            { m.Write(BitConverter.GetBytes(b.K), 0, 4); m.Write(BitConverter.GetBytes(b.S), 0, 4); m.Write(BitConverter.GetBytes(b.A + Base), 0, 8); }
            byte[] res = m.ToArray();
            BitConverter.GetBytes(kindsAt + Base).CopyTo(res, 0x28); BitConverter.GetBytes((ushort)(kinds + more.Count)).CopyTo(res, 0x48); BitConverter.GetBytes(table + Base).CopyTo(res, 0x38); BitConverter.GetBytes((ushort)(blocks + 3)).CopyTo(res, 0x4c);
            BitConverter.GetBytes(count + 1).CopyTo(res, root + 0x28); BitConverter.GetBytes(count + 1).CopyTo(res, root + 0x2c); BitConverter.GetBytes((ulong)(blocks + 3)).CopyTo(res, root + 0x30);
            BitConverter.GetBytes(name).CopyTo(res, place);
            new CarRecord(res).Objects(); return res;
        }
        // The LED set of a group in place of the one with bulbs; `kinds`: which lamps are LED ("head stop fog").
        static readonly string[,] LedSets = { { "head", "78ac02bc", "4fcd970c" }, { "stop", "f2f2c98b", "2e0e0ec9" }, { "stop", "3bfdca20", "75a1f609" }, { "fog", "00c86367", "a8c72911" } };
        public static int LedLights(byte[] image, string kinds)
        {
            if (string.IsNullOrEmpty(kinds)) return 0; var r = new CarRecord(image); Shape s; int done = 0; if (!r.Shapes.TryGetValue(PartObject, out s) || s.Size != 0x50) return 0;
            var own = new Dictionary<uint, uint>(); foreach (int at in r.ElementsOf(0x865400aa)) own[BitConverter.ToUInt32(image, at + 8)] = BitConverter.ToUInt32(image, at + 16);
            for (int i = 0; i < LedSets.GetLength(0); i++)
            {
                if (Array.IndexOf(kinds.Split(' '), LedSets[i, 0]) < 0) continue; uint group = Convert.ToUInt32(LedSets[i, 1], 16), led = Convert.ToUInt32(LedSets[i, 2], 16); var bulbs = new HashSet<uint>();
                for (int k = 0; k < LampSets.GetLength(0); k++) if (LampSets[k, 0] == LedSets[i, 1]) foreach (string n in LampSets[k, 2].Split(' ')) bulbs.Add(Convert.ToUInt32(n, 16));
                foreach (int at in r.ElementsOf(PartObject))
                {
                    int first; List<uint> names = r.Names(at + 0x10, out first); if (names.Contains(led)) continue;
                    int n = names.FindIndex(x => { uint g; return bulbs.Contains(x) || own.TryGetValue(x, out g) && g == group; }); if (n < 0) continue;
                    BitConverter.GetBytes(led).CopyTo(image, first + n * 4); done++;
                }
            }
            return done;
        }
        public static byte[] WithLights(byte[] image, params uint[] sets)
        {
            var r = new CarRecord(image); Shape s; int best = -1; uint most = 0;
            if (!r.Shapes.TryGetValue(PartObject, out s) || s.Size != 0x50) return image;
            foreach (int at in r.ElementsOf(PartObject)) { uint c = BitConverter.ToUInt32(image, at + 0x10); if (c > most && c < 200) { most = c; best = at; } }
            if (best < 0) return image;
            ulong p = BitConverter.ToUInt64(image, best + 0x18); int b = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
            if (b < 0 || b >= r.Blocks.Count || r.Blocks[b].Type != 0x4a || off + most * 4 > r.SizeOf(b)) return image;
            var names = new List<uint>(); for (int i = 0; i < most; i++) names.Add(BitConverter.ToUInt32(image, (int)r.Blocks[b].At + off + i * 4));
            int had = names.Count; foreach (uint n in sets) if (!names.Contains(n)) names.Add(n);
            if (names.Count == had) return image;
            var m = new MemoryStream(); m.Write(image, 0, image.Length);
            while (m.Length % 16 != 0) m.WriteByte(0);
            long list = m.Length; foreach (uint n in names) m.Write(BitConverter.GetBytes(n), 0, 4);
            while (m.Length % 16 != 0) m.WriteByte(0);
            long table = m.Length; m.Write(image, r.At(BitConverter.ToInt64(image, 0x38), r.Blocks.Count * 16), r.Blocks.Count * 16);
            m.Write(BitConverter.GetBytes(0x4au), 0, 4); m.Write(BitConverter.GetBytes(names.Count * 4), 0, 4); m.Write(BitConverter.GetBytes(list + Base), 0, 8);
            while (m.Length % 16 != 0) m.WriteByte(0);
            byte[] res = m.ToArray();
            Buffer.BlockCopy(BitConverter.GetBytes(table + Base), 0, res, 0x38, 8); Buffer.BlockCopy(BitConverter.GetBytes((ushort)(r.Blocks.Count + 1)), 0, res, 0x4c, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(names.Count), 0, res, best + 0x10, 4); Buffer.BlockCopy(BitConverter.GetBytes(names.Count), 0, res, best + 0x14, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((ulong)(r.Blocks.Count + 1)), 0, res, best + 0x18, 8);
            return res;
        }

        // A map keyed by names keeps each entry in the group its name says ((name >> 7) mod groups, marked with its low
        // seven bits): after a change of names the entries are put where the new names belong. Returns how many moved.
        public int SettleMaps()
        {
            int moved = 0;
            for (int b = 0; b < Blocks.Count; b++)
            {
                Shape s;
                if (!Shapes.TryGetValue(Blocks[b].Type, out s) || Blocks[b].Type < 0x1000) continue;
                for (int k = 0; k < SizeOf(b) / s.Size; k++) moved += Settle(s, (int)Blocks[b].At + k * s.Size);
            }
            return moved;
        }
        int Settle(Shape s, int a)
        {
            int moved = 0;
            foreach (Field f in s.Fields)
            {
                Shape inner;
                if (f.Name == 0x100) continue;
                if (f.Kind == 5) { if (Shapes.TryGetValue(f.Of, out inner)) moved += Settle(inner, a + f.Offset); continue; }
                if (f.Kind != 0x75) continue;
                int groups = BitConverter.ToInt32(Image, a + f.Offset); ulong v = BitConverter.ToUInt64(Image, a + f.Offset + 8); int b = (int)(v & 0xFFFFF) - 1; Shape g, pair;
                if (v == 0 || groups <= 0 || b < 0 || b >= Blocks.Count || !Shapes.TryGetValue(Blocks[b].Type, out g)) continue;
                Field[] fx = g.Fields.Where(x => x.Kind == 0x50).ToArray();
                if (fx.Length != 2 || fx[1].Ref >= g.Fields.Length || !Shapes.TryGetValue(g.Fields[fx[1].Ref].Of, out pair) || (pair.Fields[0].Kind != 0x4a && pair.Fields[0].Kind != 0x4d)) continue;
                int at = (int)Blocks[b].At + (int)(v >> 20), key = pair.Fields[0].Offset, marks = fx[0].Offset, items = fx[1].Offset;
                if (at + (long)groups * g.Size > Image.Length) continue;
                var all = new List<byte[]>(); var fill = new int[groups]; bool right = true;
                for (int i = 0; i < groups; i++) for (int j = 0; j < 16; j++)
                {
                    int mark = Image[at + i * g.Size + marks + j];
                    if ((mark & 0x80) != 0) continue;
                    var e = new byte[pair.Size]; Buffer.BlockCopy(Image, at + i * g.Size + items + j * pair.Size, e, 0, e.Length); all.Add(e);
                    uint name = BitConverter.ToUInt32(e, key); fill[(name >> 7) % groups]++;
                    if ((name >> 7) % groups != i || (name & 0x7F) != mark) { right = false; moved++; }
                }
                if (right || fill.Any(x => x > 16)) continue;
                for (int i = 0; i < groups; i++) { fill[i] = 0; for (int j = 0; j < 16; j++) Image[at + i * g.Size + marks + j] = 0x80; Array.Clear(Image, at + i * g.Size + items, 16 * pair.Size); }
                foreach (byte[] e in all)
                {
                    uint name = BitConverter.ToUInt32(e, key); int i = (int)((name >> 7) % groups), j = fill[i]++;
                    Image[at + i * g.Size + marks + j] = (byte)(name & 0x7F); Buffer.BlockCopy(e, 0, Image, at + i * g.Size + items + j * pair.Size, e.Length);
                }
            }
            return moved;
        }

        // Changes names wherever the record's data has them (whole 32-bit words, at multiples of 4 in each block).
        public void Rename(Dictionary<uint, uint> names)
        {
            for (int b = 0; b < Blocks.Count; b++)
            {
                int at = (int)Blocks[b].At, size = SizeOf(b);
                for (int q = at; q + 4 <= at + size; q += 4)
                {
                    uint to;
                    if (names.TryGetValue(BitConverter.ToUInt32(Image, q), out to)) Buffer.BlockCopy(BitConverter.GetBytes(to), 0, Image, q, 4);
                }
            }
        }

        // ---- putting another record's objects inside this one ----

        void Open()
        {
            if (Blocks[0].Data != null) return;
            for (int b = 0; b < Blocks.Count; b++)
            {
                var d = new byte[SizeOf(b)];
                Buffer.BlockCopy(Image, (int)Blocks[b].At, d, 0, d.Length);
                Blocks[b].Data = d;
            }
        }

        ulong Put(uint type, byte[] data, int align)
        {
            int target = -1, off = 0;
            for (int i = Blocks.Count - 1; i >= 0; i--)
            {
                if (Blocks[i].Type != type) continue;
                off = (Blocks[i].Data.Length + align - 1) / align * align;
                if (off + data.Length <= BlockMax) target = i;
                break;
            }
            if (target < 0)
            {
                if (data.Length > BlockMax || Blocks.Count >= 0xFFFF0) throw new Failure(Two.T("سجل السيارات امتلأ: ما يكفي لسيارة جديدة ثانية", "The car record is full: no room for another new car"));
                Blocks.Add(new Block { Type = type, Data = new byte[0] }); target = Blocks.Count - 1; off = 0;
            }
            var b = Blocks[target];
            var grown = new byte[off + data.Length];
            Buffer.BlockCopy(b.Data, 0, grown, 0, b.Data.Length); Buffer.BlockCopy(data, 0, grown, off, data.Length);
            b.Data = grown; b.Grown = true;
            return (ulong)off << 20 | (uint)(target + 1);
        }

        class Copier
        {
            public CarRecord To, From;
            public readonly Dictionary<string, ulong> Done = new Dictionary<string, ulong>();

            void FixStruct(uint type, byte[] buf, int o)
            {
                foreach (Field f in From.Shapes[type].Fields)
                {
                    if (f.Name == 0x100 && f.Offset == 0) continue;   // an array's element kind, not a field
                    int at = o + f.Offset;
                    if (f.Kind == 5)
                    {
                        if (!From.Shapes.ContainsKey(f.Of)) throw Bad(Two.T("بنية داخل بنية", "structure inside a structure"));
                        FixStruct(f.Of, buf, at);
                    }
                    else if (f.Kind == 92)
                    {
                        uint count = BitConverter.ToUInt32(buf, at), cap = BitConverter.ToUInt32(buf, at + 4);
                        ulong p = BitConverter.ToUInt64(buf, at + 8);
                        if (p != 0) Buffer.BlockCopy(BitConverter.GetBytes(Copy(p, (int)Math.Max(count, cap))), 0, buf, at + 8, 8);
                    }
                    else if (f.Kind == 82)
                    {
                        ulong p = BitConverter.ToUInt64(buf, at);
                        int n = Math.Max(BitConverter.ToUInt16(buf, at + 8), BitConverter.ToUInt16(buf, at + 10));
                        if (p != 0) Buffer.BlockCopy(BitConverter.GetBytes(Copy(p, n)), 0, buf, at, 8);
                    }
                    else if (f.Kind == 7 || f.Kind == 66)
                    {
                        ulong p = BitConverter.ToUInt64(buf, at);
                        if (p != 0) Buffer.BlockCopy(BitConverter.GetBytes(Copy(p, f.Kind == 7 ? 1 : -1)), 0, buf, at, 8);
                    }
                }
            }

            // Copies `n` elements (-1: a text up to its zero) from the other record; gives their pointer here.
            public ulong Copy(ulong p, int n)
            {
                string key = p.ToString("x") + ":" + n;
                ulong done;
                if (Done.TryGetValue(key, out done)) return done;
                int b = (int)(p & 0xFFFFF) - 1, off = (int)(p >> 20);
                if (b < 0 || b >= From.Blocks.Count) throw Bad(Two.T("مؤشر", "pointer"));
                uint type = From.Blocks[b].Type;
                int es = From.ElementSize(type), at = (int)From.Blocks[b].At + off, size = From.SizeOf(b);
                if (n == -1)
                {
                    n = 1;
                    while (off + n <= size && From.Image[at + n - 1] != 0) n++;
                }
                if (n < 0 || n > BlockMax || off + (long)n * es > size) throw Bad(Two.T("مصفوفة", "array"));
                var buf = new byte[n * es];
                Buffer.BlockCopy(From.Image, at, buf, 0, buf.Length);
                if (From.Shapes.ContainsKey(type))
                {
                    for (int k = 0; k < n; k++) FixStruct(type, buf, k * es);
                }
                else if (type == 0x7)
                {
                    for (int k = 0; k < n; k++)
                    {
                        ulong v = BitConverter.ToUInt64(buf, k * 8);
                        if (v != 0) Buffer.BlockCopy(BitConverter.GetBytes(Copy(v, 1)), 0, buf, k * 8, 8);
                    }
                }
                else if (type == 0x5c)
                {
                    for (int k = 0; k < n; k++)
                    {
                        uint count = BitConverter.ToUInt32(buf, k * 16), cap = BitConverter.ToUInt32(buf, k * 16 + 4);
                        ulong v = BitConverter.ToUInt64(buf, k * 16 + 8);
                        if (v != 0) Buffer.BlockCopy(BitConverter.GetBytes(Copy(v, (int)Math.Max(count, cap))), 0, buf, k * 16 + 8, 8);
                    }
                }
                ulong r = To.Put(type, buf, es);
                Done[key] = r;
                return r;
            }
        }

        readonly List<ulong> added = new List<ulong>();
        HashSet<ulong> have;

        // Adds every object of `other` (a car's own record) to this record. An object whose type and name are here
        // already is a mistake in the names: two things of one name would hide each other.
        public int Add(CarRecord other)
        {
            Open();
            foreach (var s in other.Shapes)
            {
                Shape mine;
                if (!Shapes.TryGetValue(s.Key, out mine) || mine.Size != s.Value.Size || mine.Fields.Length != s.Value.Fields.Length) throw Bad(Two.T("بنية مو في السجل الكبير", "a structure not in the main record"));
            }
            if (have == null)
            {
                have = new HashSet<ulong>();
                foreach (var o in Objects()) if (TypeOf(o) != CarObject) have.Add((ulong)TypeOf(o) << 32 | NameOf(o));
            }
            var copier = new Copier { To = this, From = other };
            int n = 0;
            foreach (var o in other.Objects())
            {
                uint type = other.TypeOf(o);
                if (type != CarObject && !have.Add((ulong)type << 32 | other.NameOf(o))) throw new Failure(Two.T("اسم داخل سجل السيارة الجديدة موجود في اللعبة: غيّر اسم السيارة", "A name inside the new car's record is already in the game: change the car's name"));
                added.Add(copier.Copy((ulong)o.Value << 20 | (uint)(o.Key + 1), 1));
                n++;
            }
            return n;
        }

        // A rim's two records (the tuning option, and what it draws), copied from the game rim `donor` of the rims' records under a
        // name of its own; `item`: the shop's rim whose tag it carries.
        const uint DrawnPart = 0x77f2b89e, RimKind = 0x5fbd8e4d;
        public void AddRim(CarRecord rims, string donor, string name, uint item)
        {
            Open(); Shape a, b; string what = Two.T("سجل الجنط", "rim record");
            if (!rims.Shapes.TryGetValue(Part, out a) || a.Size != 0x48 || !rims.Shapes.TryGetValue(DrawnPart, out b) || b.Size != 0x30 || !Shapes.ContainsKey(Part) || Shapes[Part].Size != 0x48 || !Shapes.ContainsKey(DrawnPart) || Shapes[DrawnPart].Size != 0x30) throw Bad(what);
            uint key = ScratchCar.Joaat(name), drawn = ScratchCar.Joaat(name + "_part"), was = ScratchCar.Joaat(donor);
            int mod = rims.ElementsOf(Part).Where(o => BitConverter.ToUInt32(rims.Image, o + 8) == was).DefaultIfEmpty(-1).First(); if (mod < 0 || BitConverter.ToUInt32(rims.Image, mod + 12) != RimKind) throw Bad(what);
            int list; List<uint> parts = rims.Names(mod + 0x20, out list); if (parts.Count != 1) throw Bad(what);
            int part = rims.ElementsOf(DrawnPart).Where(o => BitConverter.ToUInt32(rims.Image, o + 8) == parts[0]).DefaultIfEmpty(-1).First(); if (part < 0 || BitConverter.ToUInt64(rims.Image, part + 0x20) != Hashes.Name64(donor)) throw Bad(what);
            if (have == null) { have = new HashSet<ulong>(); foreach (var o in Objects()) if (TypeOf(o) != CarObject) have.Add((ulong)TypeOf(o) << 32 | NameOf(o)); }
            if (!have.Add((ulong)Part << 32 | key) || !have.Add((ulong)DrawnPart << 32 | drawn)) throw new Failure(Two.T("اسم الجنط موجود في اللعبة: غيّر اسمه", "The rim's name is already in the game: change it"));
            byte[] keepMod = rims.Image.Skip(mod).Take(0x48).ToArray(), keepPart = rims.Image.Skip(part).Take(0x30).ToArray(), d = rims.Image;
            try
            {
                Zft.Put32(d, mod + 8, key); Zft.Put32(d, mod + 0x10, item); Zft.Put32(d, mod + 0x14, 0); Zft.Put32(d, mod + 0x18, 0); Zft.Put32(d, list, drawn); Zft.Put32(d, part + 8, drawn); Zft.Put64(d, part + 0x20, Hashes.Name64(name));
                foreach (int o in new[] { mod, part })
                {
                    int bi = rims.Blocks.FindIndex(q => o >= q.At && o < q.At + rims.SizeOf(rims.Blocks.IndexOf(q)) && q.Type == (o == mod ? Part : DrawnPart));
                    added.Add(new Copier { To = this, From = rims }.Copy((ulong)(o - rims.Blocks[bi].At) << 20 | (uint)(bi + 1), 1));
                }
            }
            finally { keepMod.CopyTo(d, mod); keepPart.CopyTo(d, part); Zft.Put32(d, list, parts[0]); }
        }

        // The whole record again, with what was added.
        public byte[] Build()
        {
            Open();
            Block rb = Blocks[root];
            int count = BitConverter.ToInt32(rb.Data, 0x28);
            ulong p = BitConverter.ToUInt64(rb.Data, 0x30);
            int lb = (int)(p & 0xFFFFF) - 1;
            // the list is the whole of its block, so it grows where it is
            if (p >> 20 != 0 || lb < 0 || Blocks[lb].Type != 7 || Blocks[lb].Data.Length != count * 8 || (count + added.Count) * 8 > BlockMax) throw Bad(Two.T("قائمة الأشياء: المكان", "list of things: place"));
            var list = new byte[(count + added.Count) * 8];
            Buffer.BlockCopy(Blocks[lb].Data, 0, list, 0, count * 8);
            for (int i = 0; i < added.Count; i++) Buffer.BlockCopy(BitConverter.GetBytes(added[i]), 0, list, (count + i) * 8, 8);
            Blocks[lb].Data = list; Blocks[lb].Grown = true;
            Buffer.BlockCopy(BitConverter.GetBytes(count + added.Count), 0, rb.Data, 0x28, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(count + added.Count), 0, rb.Data, 0x2c, 4);
            rb.Grown = true;

            var m = new MemoryStream();
            m.Write(Image, 0, Image.Length);
            foreach (Block b in Blocks)
            {
                if (!b.Grown) continue;
                while (m.Length % 16 != 0) m.WriteByte(0);
                b.At = m.Length; m.Write(b.Data, 0, b.Data.Length);
            }
            while (m.Length % 16 != 0) m.WriteByte(0);
            long table = m.Length;
            foreach (Block b in Blocks)
            {
                m.Write(BitConverter.GetBytes(b.Type), 0, 4); m.Write(BitConverter.GetBytes(b.Data.Length), 0, 4); m.Write(BitConverter.GetBytes(b.At + Base), 0, 8);
            }
            while (m.Length % 0x10000 != 0) m.WriteByte(0);
            byte[] res = m.ToArray();
            Buffer.BlockCopy(BitConverter.GetBytes(table + Base), 0, res, 0x38, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)Blocks.Count), 0, res, 0x4c, 2);
            return res;
        }

        // A loose record file: "RSC8", the version word, the image's size, 3, then the image.
        public static void WriteLoose(string path, byte[] image)
        {
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(f))
            {
                w.Write(Encoding.ASCII.GetBytes("RSC8")); w.Write((uint)0x1F03); w.Write((uint)image.Length); w.Write((uint)3);
                w.Write(image);
            }
        }

        public static byte[] ReadLoose(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            if (d.Length < 0x70 || d[0] != 'R' || d[1] != 'S' || d[2] != 'C' || d[3] != '8') throw new Failure(Two.T("ملف سجل السيارة الجديدة تالف: ", "The new car's record file is damaged: ") + path);
            var r = new byte[d.Length - 16]; Buffer.BlockCopy(d, 16, r, 0, r.Length); return r;
        }
    }
}
