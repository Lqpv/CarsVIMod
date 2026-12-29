// Rims.cs: rims of the player's own in the game's garage, beside the game's (nothing of the game's is replaced).
//
// A new rim is, as a new car, several things at once:
//   1. its three files (RimMaker.cs), in mods\CarsVIMod\cars\rims\<name>, with rim.txt: its title, and the shop's own rim whose
//      price tag it carries in the garage (the shop's list of goods is only in the running game);
//   2. a row in the asset map of the rims' archive (Psin.AddRim), written with the cars' maps;
//   3. two records, the tuning option and what it draws, in the game's one record of all cars (CarRecord.AddRim).
// The tables are made with the new cars' (NewCars.Tables): there is one copy of each in the game.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Czft
{
    class RimInfo { public string Name, Title, Source, Car, Dir; public uint Item; public bool Turn; public long Size; }

    static class Rims
    {
        public const string Group = "vehicles_wheels", Folder = "rims", Aside = "~", Picture = "rim.png", Tile = "tile.rgba";
        // The game's rim that new ones are made on, and its record's names.
        public const string Donor = "rim_uni_10_sports_001";
        // The rims' records in the archive of the vehicles' records.
        public const ulong Records = 0xd5ad9b21ad36303aUL;
        // Rims the shop has and no car offers: a new one goes under the name of one of these there.
        static readonly uint[] Items = { 0xc592f2e0, 0xe279a477, 0xf09e40c0, 0x07846e8c, 0x14c6090f, 0x2c1f37c1, 0x3959d236, 0x4cbbf8fa, 0x454f9dd5, 0x09be7984, 0x97009402, 0x17a2154b, 0x25c0b188, 0x343bce7e, 0x42756af1, 0x17c71591,
            0x57559865, 0x3e5f667d, 0x2c90c2e0, 0x22a3af06, 0x111e0bfb, 0x7bc3cfbd, 0x8786e73f, 0x75c043b2, 0x63f9a025, 0xd2437cb7, 0xd790812d, 0xd699157e, 0x4eb39db7, 0x906a7df0, 0x3eea28ba, 0x25fef986, 0x593f7234, 0x9e4ddce4, 0x2499dec8, 0x805d5680, 0x6c96f98c, 0xfd5ef1be };
        // How many the garage's list has room for.
        public const int Most = 38, Plain = 1000;

        public static string Root(string modsDir) { return Path.Combine(modsDir, "CarsVIMod", "cars", Folder); }

        static bool Whole(string dir)
        {
            string name = Path.GetFileName(dir).ToLowerInvariant(); if (name.StartsWith(Aside)) return false;
            return RimMaker.Suffixes.Select(s => name + s + ".zdr").Concat(new[] { "rim.txt" }).All(f => { var i = new FileInfo(Path.Combine(dir, f)); return i.Exists && i.Length > 0; });
        }

        public static List<RimInfo> List(string modsDir)
        {
            var res = new List<RimInfo>(); string root = Root(modsDir); if (!Directory.Exists(root)) return res;
            foreach (string dir in Directory.GetDirectories(root))
            {
                if (!Whole(dir)) continue;
                var r = new RimInfo { Name = Path.GetFileName(dir).ToLowerInvariant(), Dir = dir };
                foreach (string line in File.ReadAllLines(Path.Combine(dir, "rim.txt"), Encoding.UTF8))
                {
                    int eq = line.IndexOf('='); if (eq <= 0) continue; string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "title") r.Title = v; else if (k == "source") r.Source = v; else if (k == "car") r.Car = v; else if (k == "turn") r.Turn = v == "1";
                    else if (k == "item") uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out r.Item);
                }
                if (r.Item == 0) continue;
                try { r.Size = Directory.GetFiles(dir).Sum(x => new FileInfo(x).Length); } catch { }
                res.Add(r);
            }
            return res.OrderBy(r => r.Name, StringComparer.Ordinal).ToList();
        }

        // A free name for a rim: "cvm_" and the words of its title in the game's letters.
        public static string Fit(string title, ICollection<string> taken)
        {
            var s = new StringBuilder(); foreach (char c0 in (title ?? "").ToLowerInvariant()) { char c = c0 == ' ' || c0 == '-' ? '_' : c0; if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_') s.Append(c); }
            string stem = "cvm_rim_" + s.ToString().Trim('_'); if (stem.Length > 30) stem = stem.Substring(0, 30); stem = stem.TrimEnd('_');
            for (int i = 1; ; i++) { string t = i == 1 ? stem : stem + "_" + i; if (t != "cvm_rim" && !taken.Contains(t)) return t; }
        }

        // The game rim's three files, out of the game's archive.
        static Dictionary<string, KeyValuePair<byte[], int>> Stock(string game, string dataDir)
        {
            Directory.CreateDirectory(Path.Combine(dataDir, "cache")); var res = new Dictionary<string, KeyValuePair<byte[], int>>();
            var exe = new GameExe(Path.Combine(game, "game_scarlett_master.exe"), Path.Combine(dataDir, "cache", "exe.json"));
            using (var f = new FileStream(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var a = new Rpf9(exe, f, 0); RpfEntry g = a.Find("levels/americas/vehicles/" + Group); if (g == null) throw new Failure(Two.T("ما لقيت جنوط اللعبة في ملفاتها", "The game's rims were not found in its files"));
                Rpf9 v = a.Nested(g);
                foreach (string s in RimMaker.Suffixes) { RpfEntry e = v.Find(Donor + s); if (e == null || e.Rsc == null) throw new Failure(Two.T("ما لقيت جنوط اللعبة في ملفاتها", "The game's rims were not found in its files")); res[s] = new KeyValuePair<byte[], int>(v.Read(e), e.Virt); }
            }
            return res;
        }

        static readonly object once = new object(); static Dictionary<string, KeyValuePair<byte[], int>> stock;

        // Makes the rim's files and puts them in every mods folder; the tables are the caller's to make after (`NewCars.Tables`).
        // `name`: the rim to take the place of, or null for a new one. Its name.
        public static string Put(string game, string dataDir, List<string> modsDirs, RimMaker.Shape shape, string name, string title, string source, string car, bool turn, Action<string> log, string wish = null)
        {
            lock (once) if (stock == null) stock = Stock(game, dataDir);
            var all = modsDirs.SelectMany(List).ToList(); if (name == null && wish != null && !all.Any(r => r.Name == wish)) name = wish; if (name == null) name = Fit(title, all.Select(r => r.Name).ToList());
            RimInfo old = all.FirstOrDefault(r => r.Name == name); uint item = old != null ? old.Item : 0;
            if (old == null && all.Select(r => r.Name).Distinct().Count() >= Most) throw new Failure(Two.T("القراج ما ياخذ أكثر من ", "The garage has no room for more than ") + Most + Two.T(" جنط مضاف: احذف واحد قبل", " added rims: remove one first"));
            if (item == 0) item = Items.OrderBy(i => all.Count(r => r.Item == i)).First();
            var files = RimMaker.Files(shape, name, stock); byte[] picture = RimMaker.Portrait(shape), tile = RimMaker.Tile(shape); if (string.IsNullOrEmpty(car) && old != null) car = old.Car;
            foreach (string mods in modsDirs)
            {
                string root = Root(mods), home = Path.Combine(root, name), dir = Path.Combine(root, Aside + name);
                if ((home + "\\" + name + "_mid.zdr").Length > 230 || home.Any(c => c > 126)) throw new Failure(Two.T("مسار مجلد المودات طويل أو فيه حروف غير إنجليزية، واللعبة ما تقرأ منه:\r\n", "The path of the mods folder is long or has letters that are not English, and the game cannot read from it:\r\n") + home);
                if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
                foreach (var f in files) File.WriteAllBytes(Path.Combine(dir, name + f.Key + ".zdr"), f.Value);
                File.WriteAllBytes(Path.Combine(dir, Picture), picture); File.WriteAllBytes(Path.Combine(dir, Tile), tile);
                Func<string, string> line = x => (x ?? "").Replace("\r", " ").Replace("\n", " ");
                File.WriteAllText(Path.Combine(dir, "rim.txt"), "title=" + line(title) + "\r\nitem=" + item.ToString("x8") + "\r\nsource=" + line(source) + "\r\ncar=" + line(car) + "\r\nturn=" + (turn ? "1" : "0") + "\r\n", new UTF8Encoding(false));
                if (Directory.Exists(home)) Directory.Delete(home, true); Directory.Move(dir, home);
            }
            log("rim " + name + " " + files["_hi"].Length + "/" + files["_mid"].Length + "/" + files[""].Length + " bytes, width " + shape.Width.ToString("0.00"));
            return name;
        }

        // The rim of a new car's own model, in the garage's list and on the car as it comes. The rim's name, or null when the model has none.
        public static string OfCar(string game, string dataDir, List<string> modsDirs, CarModel model, Measures m, string car, string title, string source, string over, Action<string> log)
        {
            RimMaker.Shape shape = RimMaker.OfCar(model, m); if (shape == null) { log("rim of " + car + ": the model has no wheel of its own that can be told"); return null; }
            // (a wheel that is a picture on a plain disc makes no rim: the car keeps the one the game gives it)
            if (shape.Tris < Plain) { log("rim of " + car + ": only " + shape.Tris + " triangles, a picture on a disc: left out"); return null; }
            RimInfo old = modsDirs.SelectMany(List).FirstOrDefault(r => r.Car != null && r.Car != "" && (r.Car == car || r.Car == over));
            string name = Put(game, dataDir, modsDirs, shape, old == null ? null : old.Name, old != null && !string.IsNullOrEmpty(old.Title) ? old.Title : (string.IsNullOrEmpty(title) ? car : title).Replace('_', ' ').Trim(), source, car, false, log, "cvm_rim_" + car);
            foreach (string mods in modsDirs) NewCars.Tables(game, dataDir, mods);
            return name;
        }

        // A rim's name in the garage; the game reads it as it starts.
        public static void Rename(List<string> modsDirs, string name, string title)
        {
            foreach (string mods in modsDirs)
            {
                string file = Path.Combine(Root(mods), name, "rim.txt"); if (!File.Exists(file)) continue;
                var lines = File.ReadAllLines(file, Encoding.UTF8).Where(l => !l.StartsWith("title=")).ToList(); lines.Insert(0, "title=" + title.Replace("\r", " ").Replace("\n", " "));
                File.WriteAllText(file + ".new", string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false)); File.Replace(file + ".new", file, null);
            }
        }

        // Installed cars without a rim of theirs in the garage, but those whose model was found to have none (kept in the program's folder).
        static string NoneFile(string dataDir) { return Path.Combine(dataDir, "norims2.txt"); }
        static string Mark(NewCarInfo c) { string s; c.Made.TryGetValue("source", out s); long t = 0; try { t = File.GetLastWriteTimeUtc(s).Ticks; } catch { } return c.Name + "|" + t; }
        public static List<NewCarInfo> Lacking(List<string> modsDirs, string dataDir)
        {
            var have = new HashSet<string>(modsDirs.SelectMany(List).Select(r => r.Car ?? "")); var none = new HashSet<string>(File.Exists(NoneFile(dataDir)) ? File.ReadAllLines(NoneFile(dataDir)) : new string[0]);
            return modsDirs.SelectMany(NewCars.List).GroupBy(c => c.Name).Select(g => g.First()).Where(c => { string s; return !have.Contains(c.Name) && c.Made.TryGetValue("source", out s) && File.Exists(s) && !none.Contains(Mark(c)); }).ToList();
        }
        public static void HasNone(string dataDir, NewCarInfo c) { File.AppendAllText(NoneFile(dataDir), Mark(c) + "\r\n"); }

        public static void Remove(string game, string dataDir, List<string> modsDirs, IEnumerable<string> names)
        {
            foreach (string mods in modsDirs)
            {
                foreach (string n in names) { string dir = Path.Combine(Root(mods), n); if (n != "" && Directory.Exists(dir)) Directory.Delete(dir, true); }
                NewCars.Tables(game, dataDir, mods); string root = Root(mods);
                if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root);
            }
        }
    }
}
