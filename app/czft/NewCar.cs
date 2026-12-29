// NewCar.cs: a converted car as a car of its own, beside the game's cars (nothing of the game's is replaced).
//
// The game knows a car by these things, and a new one needs all of them at once:
//   1. its five records (vehicleinfo, lights, hullinfo, handlinginfo, vehicleinfostr), named <car>/<record>. They
//      are the game car's own, with the car's name changed inside: its text, its 64-bit name hash and its 32-bit one.
//      The new name is as long as the game car's, so the text fits where it is. Every named thing inside them
//      gets a name of its own too.
//      The game makes its cars from one record of all cars and a list of their names (both in the records
//      archive), so the car's vehicleinfo and lights are put inside that record (CarRecord.cs) and its name in
//      the list; the other three records are asked of the game by carloader.
//   2. its three model files (<car>, <car>_hi, <car>_mid).
//   3. a row in the asset map of the vehicle archive it belongs to (an entry named like the archive itself):
//      without it the game stops soon after the world loads.
//   4. a row in the handling table (data/vehiclehandling in data.rpf): without it the game stops when the car is
//      spawned.
// The files go to mods\CarsVIMod\cars\new (carloader's addon.rs says the layout, and hands them to the game). The
// tables, the list and the one record are written whole, from the game's own each time, with every new car in
// that folder.
//
// The two tables are "PSIN" files: "PSIN", the data's size (big-endian), the root's type and size, then one
// 16-byte line a block { 8 bytes 0xAA, type, size } closed by a 0x70 line; the root; the blocks, each from a
// multiple of 16; then the schema and names (kept as they are); last a "CHKS" block whose third word is the
// file's length (big-endian). A pointer is 64 bits: offset << 20 | block number (1 = the root, n + 2 = block n).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Czft
{
    class Psin
    {
        public uint RootType; public byte[] Root;
        public readonly List<uint> Types = new List<uint>();
        public readonly List<byte[]> Blocks = new List<byte[]>();
        byte[] head8, closing, rest;

        static uint Be(byte[] d, int at) { return (uint)(d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3]); }
        static void PutBe(byte[] d, int at, uint v) { d[at] = (byte)(v >> 24); d[at + 1] = (byte)(v >> 16); d[at + 2] = (byte)(v >> 8); d[at + 3] = (byte)v; }
        static int Up(int x) { return (x + 15) / 16 * 16; }

        public Psin(byte[] d)
        {
            if (d.Length < 0x40 || d[0] != 'P' || d[1] != 'S' || d[2] != 'I' || d[3] != 'N') throw new Failure(Two.T("ملف من ملفات اللعبة مو بالصيغة المعروفة (PSIN)", "A game file is not in the known form (PSIN)"));
            int psin = (int)Be(d, 4);
            RootType = BitConverter.ToUInt32(d, 8);
            int rootSize = BitConverter.ToInt32(d, 12);
            var sizes = new List<int>();
            int o = 0x10;
            while (o + 16 <= d.Length && Enumerable.Range(o, 8).All(i => d[i] == 0xAA))
            {
                Types.Add(BitConverter.ToUInt32(d, o + 8)); sizes.Add(BitConverter.ToInt32(d, o + 12)); o += 16;
            }
            if (Types.Count == 0 || Types[Types.Count - 1] != 0x70707070) throw new Failure(Two.T("ملف من ملفات اللعبة مو بالصيغة المعروفة (PSIN: القائمة)", "A game file is not in the known form (PSIN: list)"));
            Types.RemoveAt(Types.Count - 1); sizes.RemoveAt(sizes.Count - 1);
            head8 = Part(d, 0, 8); closing = Part(d, o - 16, 16);
            Root = Part(d, o, rootSize);
            int p = o + rootSize;
            foreach (int size in sizes) { p = Up(p); Blocks.Add(Part(d, p, size)); p += size; }
            if (Up(p) != psin) throw new Failure(Two.T("ملف من ملفات اللعبة مو بالصيغة المعروفة (PSIN: الحجم)", "A game file is not in the known form (PSIN: size)"));
            rest = Part(d, psin, d.Length - psin);
            if (rest.Length < 20 || Encoding.ASCII.GetString(rest, rest.Length - 20, 4) != "CHKS") throw new Failure(Two.T("ملف من ملفات اللعبة مو بالصيغة المعروفة (PSIN: النهاية)", "A game file is not in the known form (PSIN: end)"));
        }

        static byte[] Part(byte[] d, int at, int n)
        {
            if (at < 0 || n < 0 || at + n > d.Length) throw new Failure(Two.T("ملف من ملفات اللعبة مو بالصيغة المعروفة (PSIN: ناقص)", "A game file is not in the known form (PSIN: incomplete)"));
            var r = new byte[n]; Buffer.BlockCopy(d, at, r, 0, n); return r;
        }

        public byte[] Build()
        {
            var m = new MemoryStream();
            m.Write(head8, 0, 8);
            m.Write(BitConverter.GetBytes(RootType), 0, 4); m.Write(BitConverter.GetBytes(Root.Length), 0, 4);
            for (int i = 0; i < Blocks.Count; i++)
            {
                for (int k = 0; k < 8; k++) m.WriteByte(0xAA);
                m.Write(BitConverter.GetBytes(Types[i]), 0, 4); m.Write(BitConverter.GetBytes(Blocks[i].Length), 0, 4);
            }
            m.Write(closing, 0, 16);
            m.Write(Root, 0, Root.Length);
            foreach (byte[] b in Blocks) { while (m.Length % 16 != 0) m.WriteByte(0); m.Write(b, 0, b.Length); }
            while (m.Length % 16 != 0) m.WriteByte(0);
            int psin = (int)m.Length;
            m.Write(rest, 0, rest.Length);
            byte[] res = m.ToArray();
            PutBe(res, 4, (uint)psin);
            PutBe(res, res.Length - 12, (uint)res.Length);
            return res;
        }

        public int Block(uint type)
        {
            int i = Types.IndexOf(type);
            if (i < 0 || Types.LastIndexOf(type) != i) throw new Failure(Two.T("ملف من ملفات اللعبة مو مثل المعروف (PSIN: جزء ", "A game file is not as expected (PSIN: part ") + type.ToString("x8") + ")");
            return i;
        }

        public static ulong Ptr(int block, int offset) { return (ulong)offset << 20 | (uint)block; }
        public static int BlockOf(ulong p) { return (int)(p & 0xFFFFF); }
        public static int OffsetOf(ulong p) { return (int)(p >> 20); }

        public byte[] Grow(int block, byte[] more)
        {
            byte[] b = block < 0 ? Root : Blocks[block];
            var r = new byte[b.Length + more.Length];
            Buffer.BlockCopy(b, 0, r, 0, b.Length); Buffer.BlockCopy(more, 0, r, b.Length, more.Length);
            if (block < 0) Root = r; else Blocks[block] = r;
            return r;
        }

        static void Check(bool ok, string what) { if (!ok) throw new Failure(Two.T("ملف من ملفات اللعبة مو مثل المعروف (", "A game file is not as expected (") + what + ")"); }
        static byte[] Words(params ulong[] v) { var r = new byte[v.Length * 8]; for (int i = 0; i < v.Length; i++) Buffer.BlockCopy(BitConverter.GetBytes(v[i]), 0, r, i * 8, 8); return r; }

        // A vehicle archive's asset map: rows of its own for the new car (the car, its model, its detail levels and
        // their names), copied from the game car's with the names changed; the rest stays shared with it.
        // `names`: the game car's file name hashes -> the new car's.
        // A car's glowing lamp strips: 16-byte rows (x, y, z, how far along the strip) the game draws by itself, in the
        // block of type 0x34; the car's model row has their count (twice) at +0x70 and their place at +0x78.
        public byte[] Leds(ulong car)
        {
            int bm = Block(0x35113883), bv = Block(0x34);
            byte[] models = Blocks[bm], rows = Blocks[bv];
            for (int i = 0; i + 0xb0 <= models.Length; i += 0xb0)
            {
                if (BitConverter.ToUInt64(models, i + 8) != car) continue;
                int n = BitConverter.ToInt32(models, i + 0x70);
                ulong p = BitConverter.ToUInt64(models, i + 0x78);
                if (n <= 0 || BlockOf(p) != bv + 2 || OffsetOf(p) + n * 16 > rows.Length) return new byte[0];
                return Part(rows, OffsetOf(p), n * 16);
            }
            return new byte[0];
        }

        public void AddCar(Dictionary<ulong, ulong> names, ulong donor, byte[] leds = null)
        {
            int bm = Block(0x35113883), bl = Block(0xa73568b2), bk = Block(0x4f), bp = Block(7), bt = Block(0x70a06c31);
            byte[] models = Blocks[bm], lods = Blocks[bl], keys = Blocks[bk];
            var car = Enumerable.Range(0, Root.Length / 0x38).Select(i => i * 0x38).Where(i => BitConverter.ToUInt64(Root, i + 8) == donor).ToList();
            var mod = Enumerable.Range(0, models.Length / 0xb0).Select(i => i * 0xb0).Where(i => BitConverter.ToUInt64(models, i + 8) == donor).ToList();
            Check(car.Count == 1 && mod.Count == 1, Two.T("خريطة الباقة: صف السيارة", "pack map: car row"));
            ulong p = BitConverter.ToUInt64(models, mod[0] + 0x18);
            Check(BitConverter.ToUInt32(models, mod[0] + 0x10) == 1 && BlockOf(p) == bl + 2 && OffsetOf(p) + 0x18 <= lods.Length, Two.T("خريطة الباقة: مستويات التفاصيل", "pack map: detail levels"));
            int lod = OffsetOf(p);
            int n = BitConverter.ToInt32(lods, lod + 8);
            p = BitConverter.ToUInt64(lods, lod + 0x10);
            Check(n > 0 && n < 16 && BlockOf(p) == bk + 2 && OffsetOf(p) + n * 8 <= keys.Length, Two.T("خريطة الباقة: أسماء الملفات", "pack map: file names"));
            var old = Enumerable.Range(0, n).Select(i => BitConverter.ToUInt64(keys, OffsetOf(p) + i * 8)).ToArray();
            Check(old.All(names.ContainsKey) && old.Distinct().Count() == names.Count, Two.T("خريطة الباقة: ملفات السيارة", "pack map: car files"));

            int newKeys = keys.Length; Grow(bk, Words(old.Select(k => names[k]).ToArray()));
            int newLod = lods.Length;
            var row = Part(lods, lod, 0x18); Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bk + 2, newKeys)), 0, row, 0x10, 8); Grow(bl, row);
            int newMod = models.Length;
            row = Part(models, mod[0], 0xb0);
            Buffer.BlockCopy(BitConverter.GetBytes(names[donor]), 0, row, 8, 8); Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bl + 2, newLod)), 0, row, 0x18, 8);
            // The row's list of points (count twice at +0x70, pointer at +0x78) is the game car's glowing lamp strips,
            // which the game draws by itself on whatever model the row names: the new car gets none of them, or
            // its own, the game car's strips set on the model's lamps (Lamps.Strips).
            Array.Clear(row, 0x70, 16);
            if (leds != null && leds.Length >= 16 && Types.IndexOf(0x34) >= 0)
            {
                int bv = Block(0x34), at = Blocks[bv].Length;
                Check(at % 16 == 0, Two.T("خريطة الباقة: نقاط الأنوار", "pack map: lamp points"));
                Grow(bv, leds);
                Buffer.BlockCopy(BitConverter.GetBytes(leds.Length / 16), 0, row, 0x70, 4); Buffer.BlockCopy(BitConverter.GetBytes(leds.Length / 16), 0, row, 0x74, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bv + 2, at)), 0, row, 0x78, 8);
            }
            Grow(bm, row);
            int newCar = Root.Length;
            row = Part(Root, car[0], 0x38); Buffer.BlockCopy(BitConverter.GetBytes(names[donor]), 0, row, 8, 8); Grow(-1, row);
            // the list of every row there is, and how many
            byte[] top = Blocks[bt];
            int count = BitConverter.ToInt32(top, 0x28);
            Check(top.Length >= 0x38 && BitConverter.ToInt32(top, 0x2c) == count && BitConverter.ToUInt64(top, 0x30) == Ptr(bp + 2, 0) && count * 8 == Blocks[bp].Length, Two.T("خريطة الباقة: القائمة", "pack map: list"));
            Grow(bp, Words(Ptr(1, newCar), Ptr(bm + 2, newMod)));
            Buffer.BlockCopy(BitConverter.GetBytes(count + 2), 0, top, 0x28, 4); Buffer.BlockCopy(BitConverter.GetBytes(count + 2), 0, top, 0x2c, 4);
        }

        // The rims' archive's asset map: rows for a rim of its own (its model and its three files' names), copied from the game rim's.
        public void AddRim(string donor, string name)
        {
            int bm = Block(0x35113883), bl = Block(0xccc5bbe5), bk = Block(0x4f), bp = Block(7), bt = Block(0x70a06c31);
            byte[] models = Blocks[bm], lods = Blocks[bl], keys = Blocks[bk], top = Blocks[bt]; ulong was = Hashes.Name64(donor); string what = Two.T("خريطة الجنوط", "rims map");
            var mod = Enumerable.Range(0, models.Length / 0xb0).Select(i => i * 0xb0).Where(i => BitConverter.ToUInt64(models, i + 8) == was).ToList(); Check(mod.Count == 1, what);
            ulong p = BitConverter.ToUInt64(models, mod[0] + 0x18); Check(BlockOf(p) == bl + 2 && OffsetOf(p) + 0x18 <= lods.Length, what); int lod = OffsetOf(p);
            int n = BitConverter.ToInt32(lods, lod + 8); p = BitConverter.ToUInt64(lods, lod + 0x10); Check(n == 3 && BlockOf(p) == bk + 2 && OffsetOf(p) + n * 8 <= keys.Length, what);
            var names = RimMaker.Suffixes.ToDictionary(s => Hashes.Name64(donor + s), s => Hashes.Name64(name + s)); var old = Enumerable.Range(0, n).Select(i => BitConverter.ToUInt64(keys, OffsetOf(p) + i * 8)).ToArray(); Check(old.All(names.ContainsKey), what);
            int newKeys = keys.Length; Grow(bk, Words(old.Select(k => names[k]).ToArray()));
            int newLod = lods.Length; var row = Part(lods, lod, 0x18); Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bk + 2, newKeys)), 0, row, 0x10, 8); Grow(bl, row);
            int newMod = models.Length; row = Part(models, mod[0], 0xb0); Buffer.BlockCopy(BitConverter.GetBytes(Hashes.Name64(name)), 0, row, 8, 8); Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bl + 2, newLod)), 0, row, 0x18, 8); Grow(bm, row);
            int count = BitConverter.ToInt32(top, 0x28); Check(BitConverter.ToInt32(top, 0x2c) == count && BitConverter.ToUInt64(top, 0x30) == Ptr(bp + 2, 0) && count * 8 == Blocks[bp].Length, what);
            Grow(bp, Words(Ptr(bm + 2, newMod))); Buffer.BlockCopy(BitConverter.GetBytes(count + 1), 0, top, 0x28, 4); Buffer.BlockCopy(BitConverter.GetBytes(count + 1), 0, top, 0x2c, 4);
        }

        // The handling table: a row of its own for the new car's short name, sharing the game car's parts. The
        // list of rows is at the start of its block and cannot grow there, so it is written anew at the block's end.
        // The kinds of a row's parts that are the engine and what it drives (88d3a1a3: the engine, its inertia,
        // torque and rev limit; c746f5ed, 82173b9e: the gearbox and the driven axles; 70317f27: its charger).
        static readonly uint[] Drive = { 0x88d3a1a3, 0xc746f5ed, 0x82173b9e, 0x70317f27 };

        int RowOf(uint car)
        {
            byte[] rows = Blocks[Block(0x90779a14)];
            var at = Enumerable.Range(0, rows.Length / 0x48).Select(i => i * 0x48).Where(i => BitConverter.ToUInt32(rows, i + 8) == car).ToList();
            Check(at.Count == 1, Two.T("جدول القيادة: صف السيارة", "handling table: car row"));
            return at[0];
        }

        List<ulong> PartsOf(int row)
        {
            byte[] rows = Blocks[Block(0x90779a14)];
            int n = BitConverter.ToInt32(rows, row + 0x10);
            ulong p = BitConverter.ToUInt64(rows, row + 0x18);
            var res = new List<ulong>();
            if (n == 0) return res;
            Check(n > 0 && n < 64 && BlockOf(p) >= 2 && BlockOf(p) - 2 < Blocks.Count && Types[BlockOf(p) - 2] == 7 && OffsetOf(p) + n * 8 <= Blocks[BlockOf(p) - 2].Length, Two.T("جدول القيادة: أجزاء الصف", "handling table: row parts"));
            for (int i = 0; i < n; i++) res.Add(BitConverter.ToUInt64(Blocks[BlockOf(p) - 2], OffsetOf(p) + i * 8));
            Check(res.All(q => BlockOf(q) >= 2 && BlockOf(q) - 2 < Blocks.Count), Two.T("جدول القيادة: جزء", "handling table: part"));
            return res;
        }

        // The new car's row drives with another game car's engine and gearbox: its parts of those kinds in place
        // of the row's own.
        public void EngineOf(uint name, uint engine)
        {
            int row = RowOf(name), from = RowOf(engine);
            var mine = PartsOf(row).Where(q => !Drive.Contains(Types[BlockOf(q) - 2])).ToList();
            var theirs = PartsOf(from).Where(q => Drive.Contains(Types[BlockOf(q) - 2])).ToList();
            Check(theirs.Any(q => Types[BlockOf(q) - 2] == 0x88d3a1a3), Two.T("جدول القيادة: محرك السيارة المختارة", "handling table: engine of the chosen car"));
            mine.AddRange(theirs);
            int bp = Block(7);
            if (Blocks[bp].Length % 8 != 0) Grow(bp, new byte[8 - Blocks[bp].Length % 8]);
            int list = Blocks[bp].Length;
            Grow(bp, Words(mine.ToArray()));
            byte[] rows = Blocks[Block(0x90779a14)];
            Buffer.BlockCopy(BitConverter.GetBytes(mine.Count), 0, rows, row + 0x10, 4); Buffer.BlockCopy(BitConverter.GetBytes(mine.Count), 0, rows, row + 0x14, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bp + 2, list)), 0, rows, row + 0x18, 8);
        }

        public void AddHandling(uint donor, uint name)
        {
            int br = Block(0x90779a14), bp = Block(7), bt = Block(0xc182020b);
            byte[] rows = Blocks[br], top = Blocks[bt];
            var at = Enumerable.Range(0, rows.Length / 0x48).Select(i => i * 0x48).Where(i => BitConverter.ToUInt32(rows, i + 8) == donor).ToList();
            Check(at.Count == 1, Two.T("جدول القيادة: صف السيارة", "handling table: car row"));
            Check(!Enumerable.Range(0, rows.Length / 0x48).Any(i => BitConverter.ToUInt32(rows, i * 0x48 + 8) == name), Two.T("جدول القيادة: الاسم موجود", "handling table: name already there"));
            ulong p = BitConverter.ToUInt64(top, 0);
            int n = BitConverter.ToUInt16(top, 8);
            Check(top.Length >= 12 && BitConverter.ToUInt16(top, 10) == n && n < 0xFFF0 && BlockOf(p) == bp + 2 && OffsetOf(p) + n * 8 <= Blocks[bp].Length, Two.T("جدول القيادة: القائمة", "handling table: list"));
            byte[] list = Part(Blocks[bp], OffsetOf(p), n * 8);
            Check(Enumerable.Range(0, n).All(i => BlockOf(BitConverter.ToUInt64(list, i * 8)) == br + 2), Two.T("جدول القيادة: صفوف القائمة", "handling table: list rows"));
            var row = Part(rows, at[0], 0x48); Buffer.BlockCopy(BitConverter.GetBytes(name), 0, row, 8, 4);
            int newRow = rows.Length; Grow(br, row);
            if (Blocks[bp].Length % 8 != 0) Grow(bp, new byte[8 - Blocks[bp].Length % 8]);
            int newList = Blocks[bp].Length;
            Grow(bp, list); Grow(bp, Words(Ptr(br + 2, newRow)));
            Buffer.BlockCopy(BitConverter.GetBytes(Ptr(bp + 2, newList)), 0, top, 0, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(n + 1)), 0, top, 8, 2); Buffer.BlockCopy(BitConverter.GetBytes((ushort)(n + 1)), 0, top, 10, 2);
        }

        public bool HasHandling(uint name)
        {
            byte[] rows = Blocks[Block(0x90779a14)];
            return Enumerable.Range(0, rows.Length / 0x48).Any(i => BitConverter.ToUInt32(rows, i * 0x48 + 8) == name);
        }
    }

    class NewCarInfo { public string Name, Donor, Group, Title, Dir; public long Size; public Dictionary<string, string> Made = new Dictionary<string, string>(); }

    static class NewCars
    {
        public const string Folder = "new";
        public static readonly string[] Records = { "vehicleinfo", "lights", "hullinfo", "handlinginfo", "vehicleinfostr" };
        public static readonly string[] Suffixes = { "", "_hi", "_mid" };
        // The archive of the vehicles' records inside packs.rpf (its name hash).
        const ulong RecordsArchive = 0x323df7ea46ec4c21UL;
        // In it: the game's list of cars, and its one record of all cars.
        const ulong CarList = 0xfbdbcf412c1e487fUL, AllCars = 0x6c515f365f7bdf08UL;

        static bool NameChar(char c) { return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'; }

        // The name the car gets in the game: what was asked, in the game's letters, made as long as the game car's
        // name (its records hold the name in a place of that length), and not one already there.
        public static string Fit(string wanted, string donor, Func<string, bool> taken)
        {
            var s = new StringBuilder();
            foreach (char c0 in (wanted ?? "").ToLowerInvariant()) { char c = c0 == ' ' || c0 == '-' ? '_' : c0; if (NameChar(c)) s.Append(c); }
            while (s.Length > 0 && !(s[0] >= 'a' && s[0] <= 'z')) s.Remove(0, 1);
            if (s.Length == 0) s.Append("car");
            int len = donor.Length;
            string name = s.Length > len ? s.ToString(0, len) : s.ToString().PadRight(len, '_');
            if (!taken(name)) return name;
            for (int i = 2; i < 1000; i++)
            {
                string d = i.ToString();
                if (d.Length >= len) break;
                string t = name.Substring(0, len - d.Length).TrimEnd('_').PadRight(len - d.Length, '_') + d;
                if (!taken(t)) return t;
            }
            throw new Failure(Two.T("ما لقيت اسم فاضي للسيارة الجديدة: اختر اسم ثاني", "No free name was found for the new car: pick another name"));
        }

        static byte[] ReadGame(string game, string dataDir, string archive, Func<Rpf9, Rpf9> inside, Func<Rpf9, RpfEntry> pick, string what)
        {
            Directory.CreateDirectory(Path.Combine(dataDir, "cache"));
            var exe = new GameExe(Path.Combine(game, "game_scarlett_master.exe"), Path.Combine(dataDir, "cache", "exe.json"));
            string file = Path.Combine(game, archive);
            if (!File.Exists(file)) throw new Failure(Two.T("ما لقيت ", "Could not find ") + archive + Two.T(" في مجلد ملفات اللعبة", " in the game's files folder"));
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Rpf9 a = inside(new Rpf9(exe, f, 0));
                RpfEntry e = a == null ? null : pick(a);
                if (e == null) throw new Failure(Two.T("ما لقيت ", "Could not find ") + what + Two.T(" في ملفات اللعبة", " in the game's files"));
                return a.Read(e);
            }
        }

        static byte[] GroupMap(string game, string dataDir, string group)
        {
            return ReadGame(game, dataDir, "levels.rpf", a => { RpfEntry g = a.Find("levels/americas/vehicles/" + group); return g == null ? null : a.Nested(g); },
                v => { RpfEntry e = v.Find(group); return e != null && e.Rsc == null ? e : null; }, Two.T("خريطة باقة السيارات ", "map of the car pack ") + group);
        }

        static byte[] Handling(string game, string dataDir)
        {
            return ReadGame(game, dataDir, "data.rpf", a => a, a => { RpfEntry e = a.Find("data/vehiclehandling"); return e != null && e.Rsc == null ? e : null; }, Two.T("جدول قيادة السيارات", "car handling table"));
        }

        // The game car's five records with the car's name changed inside, as loose files in `dir`.
        static void WriteRecords(string game, string dataDir, string donor, string name, string dir)
        {
            if (name.Length != donor.Length) throw new Failure(Two.T("اسم السيارة الجديدة لازم يكون بطول اسم سيارة اللعبة", "The new car's name must be as long as the game car's name"));
            Directory.CreateDirectory(Path.Combine(dataDir, "cache"));
            var exe = new GameExe(Path.Combine(game, "game_scarlett_master.exe"), Path.Combine(dataDir, "cache", "exe.json"));
            string file = Path.Combine(game, "packs.rpf");
            if (!File.Exists(file)) throw new Failure(Two.T("ما لقيت packs.rpf في مجلد ملفات اللعبة", "packs.rpf was not found in the game's files folder"));
            byte[] oldKey = BitConverter.GetBytes(Hashes.Name64(donor)), newKey = BitConverter.GetBytes(Hashes.Name64(name));
            byte[] oldShort = BitConverter.GetBytes(Gta5.Joaat(donor)), newShort = BitConverter.GetBytes(Gta5.Joaat(name));
            byte[] oldText = Encoding.ASCII.GetBytes(donor), newText = Encoding.ASCII.GetBytes(name);
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var packs = new Rpf9(exe, f, 0);
                RpfEntry ve = packs.Entries.FirstOrDefault(x => x.Name == RecordsArchive);
                if (ve == null) throw new Failure(Two.T("ما لقيت سجلات السيارات في packs.rpf (نسخة لعبة ثانية؟)", "The car records were not found in packs.rpf (another game version?)"));
                Rpf9 v = packs.Nested(ve);
                var data = new List<byte[]>(); var rsc = new List<byte[]>();
                foreach (string record in Records)
                {
                    RpfEntry e = v.Find(donor + "/" + record);
                    if (e == null || e.Rsc == null) throw new Failure(Two.T("ما لقيت سجل ", "Could not find the record ") + record + Two.T(" لسيارة اللعبة ", " of the game car ") + donor);
                    byte[] d = v.Read(e);
                    int keys = 0, shorts = 0, texts = 0;
                    for (int i = 0; i + 8 <= d.Length; i++)
                        if (Same(d, i, oldKey)) { Buffer.BlockCopy(newKey, 0, d, i, 8); keys++; i += 7; }
                    for (int i = 0; i + 4 <= d.Length; i += 4)
                        if (Same(d, i, oldShort)) { Buffer.BlockCopy(newShort, 0, d, i, 4); shorts++; }
                    // the name as text: whole (not the tail of a longer word), whatever its capitals
                    for (int i = 0; i + oldText.Length < d.Length; i++)
                    {
                        if (d[i + oldText.Length] != 0 || (i > 0 && NameChar((char)(d[i - 1] | 0x20)) && d[i - 1] != 0)) continue;
                        bool same = true;
                        for (int k = 0; k < oldText.Length && same; k++) same = char.ToLowerInvariant((char)d[i + k]) == (char)oldText[k];
                        if (same) { Buffer.BlockCopy(newText, 0, d, i, newText.Length); texts++; }
                    }
                    if (record == "vehicleinfo")
                    {
                        // the sound: the car's the game car was given (named by a short name the renaming above took),
                        // or that of the car asked for
                        byte[] from = v.Read(e);
                        if (!string.IsNullOrEmpty(Sound) && Sound != donor)
                        {
                            RpfEntry se = v.Find(Sound + "/vehicleinfo");
                            if (se == null || se.Rsc == null) throw new Failure(Two.T("ما لقيت سجل سيارة اللعبة ", "Could not find the record of the game car ") + Sound + Two.T(" عشان آخذ صوتها", " to take its sound"));
                            from = v.Read(se);
                        }
                        int was = SoundAt(new CarRecord(from)), now = SoundAt(new CarRecord(d));
                        if (was >= 0 && now >= 0) Buffer.BlockCopy(from, was, d, now, 4);
                    }
                    if (record == "vehicleinfo" && (texts == 0 || keys == 0 || shorts == 0)) throw new Failure(Two.T("سجل سيارة اللعبة ", "The record of the game car ") + donor + Two.T(" مو مثل المعروف: ما تنفع كأساس لسيارة جديدة", " is not as expected: it cannot be the base of a new car"));
                    data.Add(d); rsc.Add(e.Rsc);
                }
                // Every named thing in the car's records gets a name of its own: the game finds things by name, so
                // with the game car's names it would find the game car's, and no two cars share one in the game.
                var main = new CarRecord(data[0]); var lights = new CarRecord(data[1]);
                main.NoBodyParts();   // the game car's bumpers, roofs and the like would sit on top of the new body
                CarRecord.SeenFurther(data[0]);  // the garage's quality out on the road too
                Rider.Sit(main);  // the driver sits so that the hands reach the wheel
                GarageFit.Apply(main);  // its garage parts hang where this car's shape has them
                CarRecord.BumpersAsBody(data[4]); CarRecord.OwnTables(data[4], name);  // its bumpers in the body's paint
                Lamps.MoveLights(main);  // the light of its lamps comes from the model's lamps
                var renamed = new Dictionary<uint, uint>();
                uint car = BitConverter.ToUInt32(newShort, 0);
                foreach (uint h in main.OwnNames(car).Concat(lights.OwnNames(car)))
                    if (!renamed.ContainsKey(h)) renamed[h] = Gta5.Joaat(name + "_" + h.ToString("x8"));
                // (the look of its own livery too: with the game car's, all the cars made on one game car would share one picture)
                uint look = ManualVI.Liveries.LookOf(donor); if (look != 0 && !renamed.ContainsKey(look)) renamed[look] = Gta5.Joaat(name + "_" + look.ToString("x8"));
                if (renamed.Count == 0) throw new Failure(Two.T("سجل سيارة اللعبة ", "The record of the game car ") + donor + Two.T(" مو مثل المعروف (ما فيه أسماء): ما تنفع كأساس لسيارة جديدة", " is not as expected (no names): it cannot be the base of a new car"));
                for (int r = 0; r < Records.Length; r++)
                {
                    var rec = new CarRecord(data[r]); rec.Rename(renamed); rec.SettleMaps();
                    byte[] wide = r == 0 ? CarRecord.StylesWithBodyBumpers(CarRecord.WithLights(data[r], CarRecord.MissingLights(data[r], Lamps.Plan == null || Lamps.Plan.Model == null ? null : Lamps.Plan.Model.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key)))) : data[r];
                    if (r == 0) CarRecord.LedLights(wide, Lamps.Led);
                    if (r == 0 && LampSeam.Brake) wide = CarRecord.BrakeOnLid(wide, Record(game, dataDir, SharedLights, true, "lights"), name);
                    if (wide.Length != data[r].Length) CarRecord.WriteLoose(Path.Combine(dir, Records[r] + ".zmt"), wide);
                    else Zft.WriteLoose(Path.Combine(dir, Records[r] + ".zmt"), data[r], rsc[r]);
                }
            }
        }

        // The game car's main record as the game has it.
        public static byte[] MainRecord(string game, string dataDir, string donor)
        {
            return ReadGame(game, dataDir, "packs.rpf", a => { RpfEntry ve = a.Entries.FirstOrDefault(x => x.Name == RecordsArchive); return ve == null ? null : a.Nested(ve); },
                v => { RpfEntry e = v.Find(donor + "/" + Records[0]); return e != null && e.Rsc != null ? e : null; }, Records[0]);
        }

        const ulong SharedLights = 0xf7117741e5cb4d2e;        // the light sets all cars share
        // A record of the vehicle records archive by its name hash.
        static byte[] Record(string game, string dataDir, ulong name, bool resource, string what)
        {
            return ReadGame(game, dataDir, "packs.rpf", a => { RpfEntry ve = a.Entries.FirstOrDefault(x => x.Name == RecordsArchive); return ve == null ? null : a.Nested(ve); },
                v => { RpfEntry e = v.Entries.FirstOrDefault(x => x.Name == name); return e != null && (e.Rsc != null) == resource ? e : null; }, what);
        }

        // The game's list of cars with a name added: after the last of the cars' names (the list's other parts
        // follow it in the same block, so what points behind it moves on by one), and its short name at the end.
        static void ListCar(Psin list, string name)
        {
            string what = Two.T("قائمة السيارات", "car list");
            if (list.Blocks.Count != 5 || list.Root.Length < 0x18 || list.Blocks[3].Length < 0x90 || list.Blocks[0].Length < 0x30) throw new Failure(Two.T("ملف من ملفات اللعبة مو مثل المعروف (", "A game file is not as expected (") + what + ")");
            byte[] head = list.Blocks[3];
            int count = BitConverter.ToInt32(head, 0x40);
            ulong p = BitConverter.ToUInt64(head, 0x48);
            int at = Psin.OffsetOf(p) + count * 16;
            if (Psin.BlockOf(p) != 3 || BitConverter.ToInt32(head, 0x44) != count || count <= 0 || at > list.Blocks[1].Length || list.Blocks[1].Length % 16 != 0) throw new Failure(Two.T("ملف من ملفات اللعبة مو مثل المعروف (", "A game file is not as expected (") + what + Two.T(": الأسماء)", ": names)"));
            var row = new byte[16];
            byte[] text = Encoding.ASCII.GetBytes(name);
            if (text.Length <= 15) { Buffer.BlockCopy(text, 0, row, 0, text.Length); row[15] = (byte)(0x80 + text.Length); }
            else
            {
                int off = list.Blocks[2].Length;
                list.Grow(2, text.Concat(new byte[] { 0 }).ToArray());
                Buffer.BlockCopy(BitConverter.GetBytes(Psin.Ptr(4, off)), 0, row, 0, 8);
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)text.Length), 0, row, 8, 2); Buffer.BlockCopy(BitConverter.GetBytes((ushort)(text.Length + 1)), 0, row, 10, 2);
                row[12] = 1;
            }
            byte[] names = list.Blocks[1];
            var grown = new byte[names.Length + 16];
            Buffer.BlockCopy(names, 0, grown, 0, at); Buffer.BlockCopy(row, 0, grown, at, 16); Buffer.BlockCopy(names, at, grown, at + 16, names.Length - at);
            list.Blocks[1] = grown;
            Buffer.BlockCopy(BitConverter.GetBytes(count + 1), 0, head, 0x40, 4); Buffer.BlockCopy(BitConverter.GetBytes(count + 1), 0, head, 0x44, 4);
            // every pointer into the names block at or behind the new row
            foreach (byte[] b in new[] { list.Blocks[0], head })
                for (int q = 0; q + 8 <= b.Length; q += 8)
                {
                    ulong v = BitConverter.ToUInt64(b, q);
                    if (Psin.BlockOf(v) == 3 && v >> 40 == 0 && Psin.OffsetOf(v) >= at && Psin.OffsetOf(v) < names.Length && Psin.OffsetOf(v) % 16 == 0 && q >= 8 && BitConverter.ToUInt32(b, q - 8) == BitConverter.ToUInt32(b, q - 4) && BitConverter.ToUInt32(b, q - 8) != 0)
                        Buffer.BlockCopy(BitConverter.GetBytes(Psin.Ptr(3, Psin.OffsetOf(v) + 16)), 0, b, q, 8);
                }
            int shorts = BitConverter.ToInt32(list.Root, 8);
            ulong sp = BitConverter.ToUInt64(list.Root, 0x10);
            if (BitConverter.ToInt32(list.Root, 12) != shorts || Psin.BlockOf(sp) != 6 || Psin.OffsetOf(sp) != 0 || list.Blocks[4].Length != shorts * 4) throw new Failure(Two.T("ملف من ملفات اللعبة مو مثل المعروف (", "A game file is not as expected (") + what + Two.T(": الأسماء القصيرة)", ": short names)"));
            list.Grow(4, BitConverter.GetBytes(Gta5.Joaat(name)));
            Buffer.BlockCopy(BitConverter.GetBytes(shorts + 1), 0, list.Root, 8, 4); Buffer.BlockCopy(BitConverter.GetBytes(shorts + 1), 0, list.Root, 12, 4);
        }

        // A model file with the game car's name inside it changed to the new car's (its own name and its file's
        // name, each a whole word: after a zero, before a zero, "_hi", "_mid" or ".#ft").
        static byte[] Named(byte[] d, string donor, string name)
        {
            byte[] from = Encoding.ASCII.GetBytes(donor), to = Encoding.ASCII.GetBytes(name);
            if (from.Length != to.Length) return d;
            string[] ends = { "\0", "_hi\0", "_mid\0", ".#ft\0", "_hi.#ft\0", "_mid.#ft\0" };
            for (int i = 17; i + from.Length + 10 < d.Length; i++)
            {
                if (d[i] != from[0] || d[i - 1] != 0 || !Same(d, i, from)) continue;
                int e = i + from.Length;
                if (ends.Any(x => Same(d, e, Encoding.ASCII.GetBytes(x)))) Buffer.BlockCopy(to, 0, d, i, to.Length);
            }
            return d;
        }

        static bool Same(byte[] d, int at, byte[] v) { for (int i = 0; i < v.Length; i++) if (d[at + i] != v[i]) return false; return true; }

        // A folder of this program's own beside the cars while it works on one: the mod takes no such name for a car.
        const string Aside = "~";

        // Every file a new car needs is in its folder.
        static bool WholeCar(string dir)
        {
            string name = Path.GetFileName(dir).ToLowerInvariant();
            if (name.StartsWith(Aside)) return false;
            var need = Suffixes.Select(s => name + s + ".zft").Concat(Records.Select(r => r + ".zmt")).Concat(new[] { "car.txt" });
            return need.All(f => { var i = new FileInfo(Path.Combine(dir, f)); return i.Exists && i.Length > 0; });
        }

        // The tables' own list of the cars they were made with, written after them (the mod looks at it too).
        const string TableNames = "tables.txt", RimNames = "rims.txt";

        // What is wrong with the new cars of a mods folder: `broken` cars whose files are not all there, and whether the tables
        // are not those of the cars that are. Null when all is well.
        public class Trouble { public List<string> Broken = new List<string>(); public bool Tables; }

        // The new cars version 1.2.0 made: their rear wheels hang on the chassis itself, without the arms of a suspension, so the
        // wheels do not move apart from the body and a wheel kit does not sit on the road. Only installing them again puts that right.
        public static List<string> Stiff(string modsDir)
        {
            var res = new List<string>();
            foreach (NewCarInfo c in List(modsDir))
                try
                {
                    byte[] raw = File.ReadAllBytes(Path.Combine(modsDir, "CarsVIMod", "cars", Folder, c.Name, c.Name + ".zft")), d = new byte[raw.Length - 16];
                    Buffer.BlockCopy(raw, 16, d, 0, d.Length);
                    var r = new Res(d, (int)(BitConverter.ToUInt32(raw, 8) & 0x7FFFFFF0)); List<Bone> all = Zft.Bones(r, Zft.Drawable(r));
                    Func<string, string> on = n => { int i = all.FindIndex(b => b.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); return i < 0 || all[i].Parent < 0 ? "" : all[all[i].Parent].Name.ToLowerInvariant(); };
                    if (on("camber_lr") == "chassis" && on("spacer_sus_lr") == "chassis") res.Add(string.IsNullOrEmpty(c.Title) ? c.Name : c.Title);
                }
                catch (Exception) { }                // (a file that cannot be read is told of elsewhere)
            return res;
        }

        // Another mod with cars of its own (Vehicle Workshop, Meerab cars...) has its own copy of the game's one record of all cars and
        // of its handling table, and only one copy of each is in the game. So beside our own tables we keep ones made of that mod's
        // file with our cars added (with-merged.zmt, with-vehiclehandling.zmt); with.txt marks the files they were made of.
        // The mod (addon.rs) takes them only when the other mod's are there, and the same as marked.
        const string WithNote = "with.txt";
        static string OtherRecord(string modsDir)
        {
            string dir = Path.Combine(modsDir, "stream");
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "lights_and_vehicleinfo.zmt", SearchOption.AllDirectories).OrderBy(f => f.ToLowerInvariant(), StringComparer.Ordinal).FirstOrDefault();
        }
        static string OtherHandling(string modsDir)
        {
            string f = Path.Combine(modsDir, "platform", "data", "vehiclehandling.zmt");
            return File.Exists(f) ? f : null;
        }

        static readonly Dictionary<string, string> marks = new Dictionary<string, string>();
        static string Mark(byte[] d)
        {
            ulong h = 0xcbf29ce484222325UL;
            for (int i = 0; i + 8 <= d.Length; i += 8) { h = unchecked((h ^ BitConverter.ToUInt64(d, i)) * 0x100000001b3UL); h = h << 23 | h >> 41; }
            return d.Length + "|" + h.ToString("x16");
        }
        static string Mark(string file)
        {
            var i = new FileInfo(file);
            string key = file + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks, mark;
            lock (marks) if (marks.TryGetValue(key, out mark)) return mark;
            mark = Mark(File.ReadAllBytes(file));
            lock (marks) marks[key] = mark;
            return mark;
        }

        // What with.txt must say for the other mods' files there now.
        static List<string> With(string modsDir)
        {
            var res = new List<string>();
            string r = OtherRecord(modsDir), h = OtherHandling(modsDir);
            if (r != null) res.Add("merged=" + Mark(r));
            if (h != null) res.Add("vehiclehandling=" + Mark(h));
            return res;
        }

        public static Trouble Check(string modsDir)
        {
            string root = Path.Combine(modsDir, "CarsVIMod", "cars", Folder);
            var rims = Rims.List(modsDir);
            if (!Directory.Exists(root)) return rims.Count > 0 ? new Trouble { Tables = true } : null;
            var t = new Trouble();
            var cars = List(modsDir);
            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir).ToLowerInvariant();
                if (!name.StartsWith(Aside) && !cars.Any(c => c.Name == name)) t.Broken.Add(name);
            }
            var tables = new[] { "vehiclehandling", "vehiclelist", "merged" }.Concat(cars.Select(c => c.Group)).Distinct().Select(n => new FileInfo(Path.Combine(root, n + ".zmt"))).ToList();
            string names = Path.Combine(root, TableNames), rimNames = Path.Combine(root, RimNames);
            if (rims.Count > 0) tables.Add(new FileInfo(Path.Combine(root, Rims.Group + ".zmt")));
            if (cars.Count + rims.Count > 0)
            {
                if (!rims.Select(r => r.Name).SequenceEqual(File.Exists(rimNames) ? File.ReadAllLines(rimNames).Select(l => l.Trim()).Where(l => l != "").OrderBy(l => l, StringComparer.Ordinal) : new string[0].AsEnumerable())) t.Tables = true;
                if (tables.Any(f => !f.Exists || f.Length == 0)) t.Tables = true;
                else if (t.Tables) { }
                else if (cars.Count == 0) t.Tables = File.Exists(names);
                else if (File.Exists(names)) t.Tables = !cars.Select(c => c.Name).SequenceEqual(File.ReadAllLines(names).Select(l => l.Trim()).Where(l => l != "").OrderBy(l => l, StringComparer.Ordinal));
                else
                {
                    // tables of an earlier version of this program: the list of cars by the short names in it, and the one record, the last
                    // to be written, not older than the list
                    byte[] list = File.ReadAllBytes(Path.Combine(root, "vehiclelist.zmt"));
                    t.Tables = cars.Any(c => !Holds(list, BitConverter.GetBytes(Gta5.Joaat(c.Name))))
                        || File.GetLastWriteTimeUtc(Path.Combine(root, "merged.zmt")) < File.GetLastWriteTimeUtc(Path.Combine(root, "vehiclelist.zmt")).AddSeconds(-2);
                }
                // another mod's cars came, changed or went since the tables were made
                string note = Path.Combine(root, WithNote);
                try { if (!t.Tables) t.Tables = !With(modsDir).SequenceEqual(File.Exists(note) ? File.ReadAllLines(note).Where(l => l != "" && l[0] != '#') : new string[0]); }
                catch (IOException) { }
            }
            return t.Tables || t.Broken.Count > 0 ? t : null;
        }

        static bool Holds(byte[] d, byte[] v)
        {
            for (int i = 0; i + v.Length <= d.Length; i += v.Length) if (Same(d, i, v)) return true;
            return false;
        }

        // Puts the new cars right: folders that are not whole go to the Recycle Bin, and the tables are made anew. The names of the
        // cars taken out (to be installed again).
        public static List<string> Mend(string game, string dataDir, List<string> modsDirs)
        {
            var gone = new List<string>();
            foreach (string mods in modsDirs)
            {
                string root = Path.Combine(mods, "CarsVIMod", "cars", Folder);
                if (!Directory.Exists(root) && Rims.List(mods).Count == 0) continue;
                Sweep(root);
                Trouble t = Check(mods);
                if (t != null)
                    foreach (string name in t.Broken)
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(Path.Combine(root, name), Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        if (!gone.Contains(name)) gone.Add(name);
                    }
                Tables(game, dataDir, mods);
            }
            return gone;
        }

        // What an earlier run that was cut short left beside the cars (this program's own working folders).
        static void Sweep(string root)
        {
            if (!Directory.Exists(root)) return;
            foreach (string dir in Directory.GetDirectories(root, Aside + "*")) try { Directory.Delete(dir, true); } catch { }
            foreach (string f in Directory.GetFiles(root, "*.zmt.tmp")) try { File.Delete(f); } catch { }
        }

        // A car's folder out of the way, whole or not at all (with a file of it in use the folder stays as it is). Its new path.
        static string MoveAside(string dir)
        {
            string to = Path.Combine(Path.GetDirectoryName(dir), Aside + "old-" + Path.GetFileName(dir));
            if (Directory.Exists(to)) Directory.Delete(to, true);
            try { Directory.Move(dir, to); }
            catch (IOException) { throw new Failure(Two.T("ملفات السيارة ", "The files of the car ") + Path.GetFileName(dir) + Two.T(" مستخدمة الحين: سكّر اللعبة وجرّب مرة ثانية", " are in use now: close the game and try again")); }
            catch (UnauthorizedAccessException) { throw new Failure(Two.T("ملفات السيارة ", "The files of the car ") + Path.GetFileName(dir) + Two.T(" مستخدمة الحين: سكّر اللعبة وجرّب مرة ثانية", " are in use now: close the game and try again")); }
            return to;
        }

        public static List<NewCarInfo> List(string modsDir)
        {
            var res = new List<NewCarInfo>();
            string root = Path.Combine(modsDir, "CarsVIMod", "cars", Folder);
            if (!Directory.Exists(root)) return res;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string info = Path.Combine(dir, "car.txt");
                // (one that is not whole goes in no table: the game would stop over it)
                if (!WholeCar(dir)) continue;
                var c = new NewCarInfo { Name = Path.GetFileName(dir).ToLowerInvariant(), Dir = dir };
                foreach (string line in File.ReadAllLines(info, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), val = line.Substring(eq + 1).Trim();
                    if (k == "group") c.Group = val.ToLowerInvariant(); else if (k == "donor") c.Donor = val.ToLowerInvariant(); else if (k == "title") c.Title = val;
                    else c.Made[k] = val;
                }
                if (string.IsNullOrEmpty(c.Group) || string.IsNullOrEmpty(c.Donor)) continue;
                try { c.Size = Directory.GetFiles(dir).Sum(x => new FileInfo(x).Length); } catch { }
                res.Add(c);
            }
            return res.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        }

        // A handling table, and a record of all cars, with the new cars added.
        static byte[] HandlingWith(byte[] from, List<NewCarInfo> cars)
        {
            var table = new Psin(from);
            foreach (var c in cars)
            {
                table.AddHandling(Gta5.Joaat(c.Donor), Gta5.Joaat(c.Name));
                string motor;
                if (c.Made.TryGetValue("motor", out motor) && motor != "" && motor != c.Donor && table.HasHandling(Gta5.Joaat(motor)))
                    table.EngineOf(Gta5.Joaat(c.Name), Gta5.Joaat(motor));
            }
            return table.Build();
        }
        static byte[] RecordWith(byte[] from, List<NewCarInfo> cars, List<RimInfo> rims, CarRecord rimRecords)
        {
            var all = new CarRecord(from);
            foreach (var c in cars)
                foreach (string record in new[] { "vehicleinfo", "lights" })
                {
                    // (a car whose own rim is there comes with it on; the garage changes it as any)
                    byte[] own = CarRecord.ReadLoose(Path.Combine(c.Dir, record + ".zmt")); RimInfo rim = record == "vehicleinfo" ? rims.FirstOrDefault(r => r.Car == c.Name) : null;
                    all.Add(new CarRecord(rim == null ? own : CarRecord.StylesWithRim(own, rim.Name)));
                }
            foreach (var r in rims) all.AddRim(rimRecords, Rims.Donor, r.Name, r.Item);
            return all.Build();
        }

        // The tables, the list and the one record for the new cars now in a mods folder, from the game's own; none
        // left when no car is.
        public static void Tables(string game, string dataDir, string modsDir)
        {
            string root = Path.Combine(modsDir, "CarsVIMod", "cars", Folder);
            var cars = List(modsDir); var rims = Rims.List(modsDir);
            if (cars.Count + rims.Count > 0) Directory.CreateDirectory(root);
            var want = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            byte[] merged = null, beside = null;
            var with = new List<string>();
            if (cars.Count + rims.Count > 0)
            {
                CarRecord rimRecords = rims.Count == 0 ? null : new CarRecord(Record(game, dataDir, Rims.Records, true, Two.T("سجل جنوط اللعبة", "the game's rim records")));
                if (rims.Count > 0) { var wheels = new Psin(GroupMap(game, dataDir, Rims.Group)); foreach (var r in rims) wheels.AddRim(Rims.Donor, r.Name); want[Rims.Group + ".zmt"] = wheels.Build(); }
                want["vehiclehandling.zmt"] = HandlingWith(Handling(game, dataDir), cars);
                foreach (var g in cars.GroupBy(c => c.Group))
                {
                    var map = new Psin(GroupMap(game, dataDir, g.Key));
                    foreach (var c in g)
                    {
                        string ledFile = Path.Combine(root, c.Name, LedFile);
                        map.AddCar(Suffixes.ToDictionary(s => Hashes.Name64(c.Donor + s), s => Hashes.Name64(c.Name + s)), Hashes.Name64(c.Donor),
                            File.Exists(ledFile) ? File.ReadAllBytes(ledFile) : null);
                    }
                    want[g.Key + ".zmt"] = map.Build();
                }
                var list = new Psin(Record(game, dataDir, CarList, false, Two.T("قائمة سيارات اللعبة", "the game's car list")));
                foreach (var c in cars) ListCar(list, c.Name);
                want["vehiclelist.zmt"] = list.Build();
                merged = RecordWith(Record(game, dataDir, AllCars, true, Two.T("سجل سيارات اللعبة", "the game's car record")), cars, rims, rimRecords);
                // the same two on top of another mod's (one that cannot be read is left out: the new cars then stay out of the game
                // while that mod's is in it, and nothing else changes)
                string o = OtherRecord(modsDir), h = OtherHandling(modsDir);
                if (h != null) try { want["with-vehiclehandling.zmt"] = HandlingWith(File.ReadAllBytes(h), cars); } catch (Exception e) { with.Add("# vehiclehandling: " + e.Message); }
                if (o != null) try { beside = RecordWith(CarRecord.ReadLoose(o), cars, rims, rimRecords); } catch (Exception e) { with.Add("# merged: " + e.Message); }
                with.InsertRange(0, With(modsDir));
            }
            if (!Directory.Exists(root)) return;
            // All of them written first, and only then put in place together: the game must never read half a table, nor
            // tables of two different days.
            foreach (var w in want) File.WriteAllBytes(Path.Combine(root, w.Key + ".tmp"), w.Value);
            if (merged != null)
            {
                CarRecord.WriteLoose(Path.Combine(root, "merged.zmt.tmp"), merged);
                want["merged.zmt"] = null;
            }
            if (beside != null)
            {
                CarRecord.WriteLoose(Path.Combine(root, "with-merged.zmt.tmp"), beside);
                want["with-merged.zmt"] = null;
            }
            string note = Path.Combine(root, WithNote);
            if (File.Exists(note)) File.Delete(note);
            string names = Path.Combine(root, TableNames);
            if (File.Exists(names)) File.Delete(names);
            string rimNames = Path.Combine(root, RimNames); if (File.Exists(rimNames)) File.Delete(rimNames);
            foreach (string k in want.Keys)
            {
                string to = Path.Combine(root, k);
                if (File.Exists(to)) File.Delete(to);
                File.Move(to + ".tmp", to);
            }
            foreach (string f in Directory.GetFiles(root, "*.zmt"))
                if (!want.ContainsKey(Path.GetFileName(f))) File.Delete(f);
            if (with.Count > 0) File.WriteAllLines(note, with.ToArray(), new UTF8Encoding(false));
            if (cars.Count > 0) File.WriteAllLines(names, cars.Select(c => c.Name).ToArray(), new UTF8Encoding(false));
            if (rims.Count > 0) File.WriteAllLines(rimNames, rims.Select(r => r.Name).ToArray(), new UTF8Encoding(false));
            if (cars.Count + rims.Count == 0 && Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root);
        }

        // Names a new car may not take: the game's cars (every row of its handling table) and the new cars there.
        public static Func<string, bool> Taken(string game, string dataDir, IEnumerable<string> modsDirs, IEnumerable<string> listed, string replacing)
        {
            var table = new Psin(Handling(game, dataDir));
            var names = new HashSet<string>(listed, StringComparer.OrdinalIgnoreCase);
            foreach (string mods in modsDirs) foreach (var c in List(mods)) if (c.Name != replacing) names.Add(c.Name);
            return n => names.Contains(n) || table.HasHandling(Gta5.Joaat(n));
        }

        // Puts a new car in every mods folder: `models` are its three loose model files by suffix ("", "_hi", "_mid"),
        // `pictures` its picture sheet or null.
        const string LedFile = "leds.bin";
        // The game cars whose engine with gearbox, and whose sound, the next new car takes (--motor, --sound);
        // null: the game car it is built on.
        public static string Motor, Sound;
        // The field of a car's record that names the car whose sound it has.
        const uint SoundField = 0x120e5836;

        static int SoundAt(CarRecord r)
        {
            CarRecord.Shape s;
            if (!r.Shapes.TryGetValue(CarRecord.CarObject, out s)) return -1;
            var f = s.Fields.FirstOrDefault(x => x.Name == SoundField && x.Kind == 74);
            var at = r.ElementsOf(CarRecord.CarObject);
            return f == null || at.Count != 1 ? -1 : at[0] + f.Offset;
        }

        public static string Install(string game, string dataDir, List<string> modsDirs, Car donor, string name, string title,
            Dictionary<string, string> models, string pictures, Action<string> log)
        {
            if (Suffixes.Any(s => !models.ContainsKey(s) || !File.Exists(models[s]))) throw new Failure(Two.T("ملفات الموتر الثلاثة ما اكتملت: ما أقدر أركّبه كسيارة جديدة", "The model's three files are not complete: it cannot be installed as a new car"));
            if (!new Psin(Handling(game, dataDir)).HasHandling(Gta5.Joaat(donor.Name)))
                throw new Failure(Two.T("سيارة اللعبة ", "The game car ") + donor.Name + Two.T(" ما لها صف في جدول القيادة: اختر سيارة ثانية كأساس للسيارة الجديدة", " has no row in the handling table: pick another car as the base"));
            string first = null;
            foreach (string mods in modsDirs)
            {
                string home = Path.Combine(mods, "CarsVIMod", "cars", Folder, name);
                if ((home + "\\" + name + "_hi.zft").Length > 230 || home.Any(c => c > 126))
                    throw new Failure(Two.T("مسار مجلد المودات طويل أو فيه حروف غير إنجليزية، واللعبة ما تقرأ منه سيارة جديدة:\r\n", "The path of the mods folder is long or has non-English letters, and the game cannot read a new car from it:\r\n") + home);
                // Made whole in a folder of its own first, then put in its place at once: an install cut short leaves no half car.
                Sweep(Path.GetDirectoryName(home));
                string dir = Path.Combine(Path.GetDirectoryName(home), Aside + name);
                Directory.CreateDirectory(dir);
                foreach (string s in Suffixes) File.WriteAllBytes(Path.Combine(dir, name + s + ".zft"), Named(File.ReadAllBytes(models[s]), donor.Name, name));
                if (pictures != null) File.Copy(pictures, Path.Combine(dir, name + ".ctex"), true);
                WriteRecords(game, dataDir, donor.Name, name, dir);
                // the game car's glowing strips, set on this model's lamps: kept beside the car, for the map is made anew
                // with every car that is installed or taken out
                byte[] leds = Lamps.Strips(new Psin(GroupMap(game, dataDir, donor.Group)).Leds(Hashes.Name64(donor.Name)));
                if (leds != null && leds.Length > 0) File.WriteAllBytes(Path.Combine(dir, LedFile), leds);
                else if (File.Exists(Path.Combine(dir, LedFile))) File.Delete(Path.Combine(dir, LedFile));
                File.WriteAllText(Path.Combine(dir, "car.txt"), "group=" + donor.Group + "\r\ndonor=" + donor.Name + "\r\ntitle=" + (title ?? "").Replace("\r", " ").Replace("\n", " ") + "\r\n"
                    + (string.IsNullOrEmpty(Motor) ? "" : "motor=" + Motor + "\r\n") + (string.IsNullOrEmpty(Sound) ? "" : "sound=" + Sound + "\r\n"), new UTF8Encoding(false));
                string old = Directory.Exists(home) ? MoveAside(home) : null;
                Directory.Move(dir, home);
                dir = home;
                try { Tables(game, dataDir, mods); }
                catch
                {
                    // (the tables are still those of before: so are the cars)
                    try { Directory.Delete(home, true); if (old != null) Directory.Move(old, home); } catch { }
                    throw;
                }
                if (old != null) try { Directory.Delete(old, true); } catch { }
                log("new car " + name + " (from " + donor.Name + ", " + donor.Group + ") in " + dir);
                if (first == null) first = dir;
            }
            return first;
        }

        public static void Remove(string game, string dataDir, List<string> modsDirs, IEnumerable<string> names)
        {
            foreach (string mods in modsDirs)
            {
                var moved = new Dictionary<string, string>();
                try
                {
                    foreach (string name in names)
                    {
                        string dir = Path.Combine(mods, "CarsVIMod", "cars", Folder, name);
                        if (Directory.Exists(dir)) moved[dir] = MoveAside(dir);
                    }
                    Tables(game, dataDir, mods);
                }
                catch
                {
                    foreach (var m in moved) try { Directory.Move(m.Value, m.Key); } catch { }
                    throw;
                }
                foreach (var m in moved) try { Directory.Delete(m.Value, true); } catch { }
                string root = Path.Combine(mods, "CarsVIMod", "cars", Folder);
                if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root);
            }
        }
    }
}
