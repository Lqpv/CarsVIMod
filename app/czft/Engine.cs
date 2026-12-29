// Engine.cs: the converter itself. Czft.exe runs it as a second copy of its own (Czft.exe --engine ...), so a long
// conversion never freezes the window.
//
//   --engine probe <model file>                    -> work folder, the model's measures, cars ranked
//   --engine prep  <work folder> <car> [--flip] [--stretch]
//                                                  -> the model fitted on that car, two preview pictures
//   --engine runner <runner's folder>               may cars go inside the game's archive on this runner? (Ready)
//   --engine build <work folder> [--install <runner's folder> [--archive]]
//                                                  -> <car>_hi.zft (and into the runner's mods\CarsVIMod\cars; with
//                                                     --archive, inside the game's own levels.rpf: Install.cs)
//   --engine restore [--mods <runner's folder>]    -> the game's own levels.rpf back
//
// Prints @P <percent> <message> while it works, @R <json> at the end, @E <message> on a failure.
// Its files (game files read once, the work folders, settings.json) go in the data folder: CZFT_DATA, or data\
// beside the program.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Czft
{
    class Car
    {
        public string Name, Group; public double Wb, Track, FrontY, AxleZ; public double[] Lo, Hi; public int Doors;
        public double WheelR;               // the radius of its wheels, 0 when the list does not tell
        public double[] Seat;               // the driver's seat bone: y and z, or null
    }

    class PartInfo
    {
        public string Part, Local, Hash; public int Shader, Verts, Tris; public bool Skinned;      // Local: the key without its level
        public bool Uv;                                                                              // texture coordinates in a form Fill.cs writes
        public List<KeyValuePair<string, int>> BoneCount = new List<KeyValuePair<string, int>>();
    }

    class Stock
    {
        public string Name; public byte[] Data; public int Virt; public byte[] Rsc;
        public Res Res; public int Drawable; public List<KeyValuePair<Geometry, Part>> Parts;
    }

    static class Engine
    {
        internal static string App, Data, OutDir, WorkDir;
        static double Detail = 1.0;
        static string LampSpec = "";
        static readonly Dictionary<string, string> LampAs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<Dictionary<string, object>> LampGroups = new List<Dictionary<string, object>>();
        static TextWriter stdout;
        // the plain shader of body, trim and cabin, and its stand-in in the levels of detail seen from further away
        static bool IsGeneric(string hash) { return hash == "4aa38282" || hash == "476ac73a"; }
        // The seats, the cabin's leather and the doors' inner cards are drawn with the game car's upholstery material
        // and its numbers, so the garage's interior choices (material, colour, stitching) act on them as on a game
        // car; "--model-interior" at prep keeps them with the model's own pictures instead. Upholstered: the game
        // car has such a material.
        public static bool GameInterior = true, Upholstered;
        public static readonly string[] Leather = { "seats", "interior", "doorinner" };

        public static int Run(string[] argv)
        {
            stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            App = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            Data = Environment.GetEnvironmentVariable("CZFT_DATA");
            if (string.IsNullOrEmpty(Data)) Data = Path.Combine(App, "data");
            OutDir = Path.Combine(Data, "out"); WorkDir = Path.Combine(Data, "work");
            try
            {
                string cmd = argv.Length > 0 ? argv[0] : "";
                // --collide <front,rear,width,height in cm>: the user's own changes to the collision shape (Collide.cs)
                int cx = Array.IndexOf(argv, "--collide");
                if (cx >= 0 && cx + 1 < argv.Length)
                {
                    string[] w = argv[cx + 1].Split(',');
                    for (int a = 0; a < 4 && a < w.Length; a++)
                    {
                        double v;
                        if (double.TryParse(w[a], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) Collide.Extra[a] = Math.Max(-0.6, Math.Min(0.6, v / 100));
                    }
                }
                // --plate <x,y,z of the front plate, x,y,z of the rear one, in cm>: the user's own shift of the number plates
                int px = Array.IndexOf(argv, "--plate");
                if (px >= 0 && px + 1 < argv.Length)
                {
                    string[] w = argv[px + 1].Split(',');
                    for (int a = 0; a < 6 && a < w.Length; a++)
                    {
                        double v;
                        if (double.TryParse(w[a], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) PlateExtra[a] = Math.Max(-1.5, Math.Min(1.5, v / 100));
                    }
                }
                // --motor <car>, --sound <car>: the game car whose engine with gearbox, and whose sound, a new car takes.
                int mx = Array.IndexOf(argv, "--motor"), sx = Array.IndexOf(argv, "--sound");
                NewCars.Motor = mx >= 0 && mx + 1 < argv.Length ? argv[mx + 1].ToLowerInvariant() : null;
                NewCars.Sound = sx >= 0 && sx + 1 < argv.Length ? argv[sx + 1].ToLowerInvariant() : null;
                int zx = Array.IndexOf(argv, "--size");
                double pct;
                if (zx >= 0 && zx + 1 < argv.Length && double.TryParse(argv[zx + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct))
                    Size = Math.Max(0.5, Math.Min(1.5, pct / 100));
                // --detail <percent>: how much of the room in the game car's parts the model may fill (100: all of it)
                int tx = Array.IndexOf(argv, "--detail");
                double det;
                if (tx >= 0 && tx + 1 < argv.Length && double.TryParse(argv[tx + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out det))
                    Detail = Math.Max(0.2, Math.Min(1.0, det / 100));
                // --lamps <material@end=kind;...>: the user's own word on what lamp a group of the model's lamp pieces is
                // (end f, r or m; kind head, stop, rev, ind or none), over what NameLamps tells by itself
                int lx = Array.IndexOf(argv, "--lamps");
                if (lx >= 0 && lx + 1 < argv.Length)
                {
                    LampSpec = argv[lx + 1];
                    foreach (string one in LampSpec.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = one.LastIndexOf('=');
                        if (eq > 0) LampAs[one.Substring(0, eq)] = one.Substring(eq + 1);
                    }
                }
                if (cmd == "probe" && argv.Length > 1) Probe(argv[1]);
                else if (cmd == "prep" && argv.Length > 2)
                {
                    GameInterior = !argv.Contains("--model-interior") && Environment.GetEnvironmentVariable("CZFT_MODELINT") == null;
                    Upholstered = false;
                    Prep(argv[1], argv[2], argv.Contains("--flip"), argv.Contains("--stretch"), Detail, false);
                }
                else if (cmd == "hit" && argv.Length > 1)
                {
                    // hit <work folder>: only the collision shape's picture again, after the user changed it
                    var job = ReadJson(Path.Combine(argv[1], "job.json"));
                    double gf = Num(job["front_axle_y"]), gr = gf - Num(job["wheelbase"]);
                    double[] ax = job.ContainsKey("axles") ? Seq(job["axles"]).Select(Num).ToArray() : null;
                    Result(new Dictionary<string, object> { { "collide", WriteHit(argv[1], LoadStock(job["name"].ToString()), LoadMesh(Path.Combine(argv[1], "model.mesh")), gf, gr, ax != null ? ax[0] : gf, ax != null ? ax[1] : gr) } });
                }
                else if (cmd == "build" && argv.Length > 1)
                {
                    // --install <the runner's folder>: put the files in its mods. --mods <the same>: only look there
                    // for the pictures other converted cars have taken.
                    int i = Array.IndexOf(argv, "--install"), k = Array.IndexOf(argv, "--mods");
                    // --new <name>: a car of its own beside the game's (NewCar.cs), under that name or the nearest free one.
                    int n = Array.IndexOf(argv, "--new");
                    // --exhaust <x,y,z cm>: the user's own change to where the garage's exhausts sit (out, forward, up)
                    int xx = Array.IndexOf(argv, "--exhaust");
                    ExhaustExtra = new double[3];
                    if (xx >= 0 && xx + 1 < argv.Length)
                    {
                        string[] w = argv[xx + 1].Split(',');
                        for (int xi = 0; xi < 3 && xi < w.Length; xi++) { double v; if (double.TryParse(w[xi], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) ExhaustExtra[xi] = v / 100; }
                    }
                    // --engine-drop <cm>: the user's own change to the height of the game car's engine (Bay.cs)
                    int ed = Array.IndexOf(argv, "--engine-drop");
                    double cm;
                    if (ed >= 0 && ed + 1 < argv.Length && double.TryParse(argv[ed + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cm))
                        Bay.Extra = Math.Max(Bay.Least, Math.Min(Bay.Most, cm / 100));
                    // --over <new car's folder>: the new car made again takes that car's place
                    int ov = Array.IndexOf(argv, "--over");
                    if (ov >= 0 && ov + 1 < argv.Length) Over = argv[ov + 1].ToLowerInvariant();
                    // what the car was made with, kept beside it so the window can open it again as it was
                    foreach (string key in new[] { "--collide", "--drop", "--engine-drop", "--plate", "--exhaust" })
                    {
                        int at = Array.IndexOf(argv, key);
                        if (at >= 0 && at + 1 < argv.Length) Made[key.Substring(2)] = argv[at + 1];
                    }
                    Build(argv[1], i >= 0 && i + 1 < argv.Length ? argv[i + 1] : null, k >= 0 && k + 1 < argv.Length ? argv[k + 1] : null, argv.Contains("--archive"),
                        n >= 0 && n + 1 < argv.Length ? argv[n + 1] : null);
                }
                else if (cmd == "rim" && argv.Length > 2)
                {
                    // rim <the runner's folder> <model file> [--title <text>] [--turn] [--over <rim>]: the rim of a file (one wheel, or a
                    // whole car's) as a rim of its own in the garage. With "-" for the folder it is only shown (--work <folder>).
                    int ti = Array.IndexOf(argv, "--title"), oi = Array.IndexOf(argv, "--over"), wi = Array.IndexOf(argv, "--work"); bool turn = argv.Contains("--turn"); string source = Long(argv[2]);
                    if (!File.Exists(source)) throw new Failure(Two.T("ملف الجنط ما لقيته: ", "The rim's file was not found: ") + argv[2]);
                    Say(5, Two.T("أفتح الجنط", "Opening the rim")); CarModel rm = CarModel.Load(source, Say); if (rm.Pieces.Count == 0) throw new Failure(Two.T("ما في الملف أي مجسم", "There is no mesh in the file"));
                    Say(40, Two.T("أطلع الجنط من الملف", "Taking the rim out of the file")); RimMaker.Shape shape = RimMaker.OfFile(rm, turn);
                    if (shape == null) throw new Failure(Two.T("ما لقيت جنط في الملف: لازم يكون فيه جنط واحد، أو سيارة كاملة بكفراتها", "No rim was found in the file: it must hold one rim, or a whole car with its wheels"));
                    if (wi >= 0 && wi + 1 < argv.Length) { Directory.CreateDirectory(argv[wi + 1]); RimMaker.Picture(shape, Path.Combine(argv[wi + 1], "rim.mesh")); }
                    if (argv[1] == "-") { Say(100, Two.T("خلص", "Done")); Result(new Dictionary<string, object> { { "triangles", shape.Tris } }); return 0; }
                    var mods = Runners.ModsDirs(argv[1], "CarsVIMod.dll", true); if (mods.Count == 0) throw new Failure(Two.T("ما لقيت لانشر للعبة ولا مجلد mods في: ", "No game runner and no mods folder in: ") + argv[1]);
                    UntilClosed(argv[1]); Say(60, Two.T("أسوي ملفات الجنط", "Making the rim's files"));
                    string title = ti >= 0 && ti + 1 < argv.Length ? argv[ti + 1] : Path.GetFileNameWithoutExtension(source), rn = Rims.Put(Game(), Data, mods, shape, oi >= 0 && oi + 1 < argv.Length ? argv[oi + 1].ToLowerInvariant() : null, title, source, "", turn, line => Console.Error.WriteLine(line));
                    Say(85, Two.T("أرتب جداول اللعبة", "Tidying the game's tables")); foreach (string d in mods) { NewCars.Tables(Game(), Data, d); CarsVI.ModFiles.Put(d); }
                    Say(100, Two.T("خلص", "Done")); Result(new Dictionary<string, object> { { "rim", rn } });
                }
                else if (cmd == "carrims" && argv.Length > 1)
                {
                    // carrims <the runner's folder> [<car>...]: the rims of the installed new cars' own models (those named, or every one that has none yet)
                    var mods = Runners.ModsDirs(argv[1], "CarsVIMod.dll", true); UntilClosed(argv[1]); var lack = new HashSet<string>(Rims.Lacking(mods, Data).Select(c => c.Name)); var ask = argv.Skip(2).Select(a => a.ToLowerInvariant()).ToList();
                    var cars = mods.SelectMany(NewCars.List).GroupBy(c => c.Name).Select(g => g.First()).Where(c => ask.Count > 0 ? ask.Contains(c.Name) : lack.Contains(c.Name)).ToList(); var made = new List<string>(); var none = new List<string>(); int i = 0;
                    foreach (var c in cars)
                    {
                        string source; c.Made.TryGetValue("source", out source); source = Long(source); Say(5 + 90 * i++ / cars.Count, Two.T("أطلع جنط: ", "Taking the rim of: ") + (c.Title ?? c.Name));
                        if (string.IsNullOrEmpty(source) || !File.Exists(source)) { none.Add(c.Name + "=file"); continue; }
                        quiet = true; Measures cm; CarModel cmodel; try { cmodel = CarModel.Load(source, Say); cm = Roles.Study(cmodel); } finally { quiet = false; }
                        string got = Rims.OfCar(Game(), Data, mods, cmodel, cm, c.Name, c.Title, source, null, line => Console.Error.WriteLine(line)); if (got != null) made.Add(c.Name + "=" + got); else { none.Add(c.Name + "=none"); Rims.HasNone(Data, c); }
                    }
                    if (made.Count > 0) foreach (string d in mods) CarsVI.ModFiles.Put(d);
                    Say(100, Two.T("خلص", "Done")); Result(new Dictionary<string, object> { { "made", made.ToArray() }, { "none", none.ToArray() } });
                }
                else if (cmd == "unrim" && argv.Length > 2)
                {
                    // unrim <the runner's folder> <rim>...: takes rims out and writes the tables again
                    var mods = Runners.ModsDirs(argv[1], "CarsVIMod.dll", true); UntilClosed(argv[1]);
                    Say(30, Two.T("أحذف الجنط وأرتب جداول اللعبة", "Removing the rim and tidying the game's tables")); Rims.Remove(Game(), Data, mods, argv.Skip(2).Select(a => a.ToLowerInvariant()).ToList());
                    Say(100, Two.T("خلص", "Done")); Result(new Dictionary<string, object> { { "removed", argv.Skip(2).ToArray() } });
                }
                else if (cmd == "unnew" && argv.Length > 2)
                {
                    // unnew <the runner's folder> <car>...: takes new cars out and writes the two tables again
                    var mods = Runners.ModsDirs(argv[1], "CarsVIMod.dll", true);
                    UntilClosed(argv[1]);
                    Say(30, Two.T("أحذف السيارة وأرتب جداول اللعبة", "Removing the car and tidying the game's tables"));
                    NewCars.Remove(Game(), Data, mods, argv.Skip(2).Select(a => a.ToLowerInvariant()).ToList());
                    Say(100, Two.T("خلص", "Done"));
                    Result(new Dictionary<string, object> { { "removed", argv.Skip(2).ToArray() } });
                }
                else if (cmd == "mend" && argv.Length > 1)
                {
                    // mend <the runner's folder>: puts the new cars right (NewCars.Mend)
                    var mods = Runners.ModsDirs(argv[1], "CarsVIMod.dll", true);
                    UntilClosed(argv[1]);
                    Say(30, Two.T("أصلّح السيارات وأرتب جداول اللعبة", "Repairing the cars and tidying the game's tables"));
                    var gone = NewCars.Mend(Game(), Data, mods);
                    Say(100, Two.T("خلص", "Done"));
                    Result(new Dictionary<string, object> { { "removed", gone.ToArray() } });
                }
                else if (cmd == "parts" && argv.Length > 1)
                {
                    // parts <game car file>: what each part of the file is and holds (for looking into a car)
                    Stock st = LoadStock(argv[1]);
                    foreach (var gp in st.Parts)
                    {
                        PartInfo i = Parts(st).First(x => x.Part == gp.Key.Key);
                        stdout.WriteLine(string.Format("{0,-5} {1} mat {2,2} verts {3,6} tris {4,6} skin {5} uv {6} slots {7} | {8}", i.Part, i.Hash, i.Shader, i.Verts, i.Tris, i.Skinned ? 1 : 0, i.Uv ? 1 : 0,
                            string.Join(",", gp.Value.Slots.Select(s => s.Key + ":" + s.Value.Size)), string.Join(" ", i.BoneCount.Take(4).Select(x => x.Key + "=" + x.Value))));
                        if (!i.Skinned && gp.Value.Count > 0)
                        {
                            var bx = new Box3();
                            for (int k = 0; k < gp.Value.Count; k++) bx.Add(gp.Value.Points[k * 3], gp.Value.Points[k * 3 + 1], gp.Value.Points[k * 3 + 2]);
                            stdout.WriteLine(string.Format(CultureInfo.InvariantCulture, "      no bones: x {0:0.00}..{1:0.00} y {2:0.00}..{3:0.00} z {4:0.00}..{5:0.00}  geometry header: {6}", bx.Lo[0], bx.Hi[0], bx.Lo[1], bx.Hi[1], bx.Lo[2], bx.Hi[2], BitConverter.ToString(st.Res.D, gp.Key.At, 0x40)));
                        }
                    }
                }
                else if (cmd == "bits" && argv.Length > 1)
                {
                    // bits <game car file>: each geometry's 144-byte row of the model's table at +0x28, against the bones its vertices hang on
                    Stock st = LoadStock(argv[1]);
                    foreach (var gp in st.Parts)
                    {
                        int row = st.Res.Ptr(gp.Key.ModelAt + 0x28) + gp.Key.Index * 144;
                        var bits = new SortedSet<int>(); for (int b = 0; b < 1152; b++) if ((st.Res.D[row + b / 8] >> (b % 8) & 1) != 0) bits.Add(b);
                        var used = new SortedSet<int>();
                        foreach (int b in Zft.BonesUsed(gp.Value)) used.Add(b);
                        stdout.WriteLine(gp.Key.Key + " size20 " + (gp.Value.Slots.ContainsKey(20) ? gp.Value.Slots[20].Size : 0) + " row bits " + bits.Count + " [" + string.Join(",", bits.Take(14)) + "] used " + used.Count + " [" + string.Join(",", used.Take(14)) + "] same " + bits.SetEquals(used));
                    }
                }
                else if (cmd == "looks" && argv.Length > 1)
                {
                    // looks <game car file>: the look numbers (vertex slot 24) carried on each bone, part by part
                    Stock st = LoadStock(argv[1]);
                    List<Bone> bs = Zft.Bones(st.Res, st.Drawable);
                    foreach (int mAt in st.Parts.Select(x => x.Key.ModelAt).Distinct())
                        { stdout.WriteLine("model at " + mAt.ToString("x") + ": " + BitConverter.ToString(st.Res.D, mAt + 0x10, 0x30)); int t28 = st.Res.Ptr(mAt + 0x28); if (t28 >= 0) stdout.WriteLine("  +28: " + BitConverter.ToString(st.Res.D, t28, 0x40)); }
                    foreach (Bone b0 in bs.Where(x => x.Name.StartsWith("window_") || x.Name.StartsWith("door_dside")))
                        stdout.WriteLine("wbone " + b0.Name + " under " + (b0.Parent >= 0 ? bs[b0.Parent].Name : "-") + " pos " + string.Join(" ", b0.Pos.Select(v => v.ToString("0.000"))) + " rot " + (b0.Rot == null ? "-" : string.Join(" ", b0.Rot.Select(v => v.ToString("0.0000")))));
                    foreach (Bone b0 in bs.Where(x => Lamps.Kind(x.Name) != null))
                    {
                        var chain = new List<string>();
                        for (int b = bs.IndexOf(b0), hops = 0; b >= 0 && b < bs.Count && hops < 12; b = bs[b].Parent, hops++) chain.Add(bs[b].Name);
                        stdout.WriteLine("bone " + string.Join(" < ", chain));
                    }
                    {
                        Res r = st.Res; int dr = st.Drawable;
                        int sg = r.Ptr(dr + 0x10), sp = r.Ptr(sg + 0x10);
                        foreach (int m in st.Parts.Select(x => (int)x.Key.Shader).Distinct().OrderBy(x => x))
                        {
                            int mp = r.Ptr(sp + m * 8), records = r.Ptr(mp + 0x10), list = r.Ptr(mp + 0x20);
                            if (records < 0 || list < 0) continue;
                            int n = r.U8(list + 1);
                            var sb = new StringBuilder("mat " + m + " shader " + Zft.ShaderHash(r, dr, m).ToString("x8") + ":");
                            for (int k = 0; k < n; k++)
                            {
                                uint name = r.U32(list + 8 + k * 8);
                                int rec = r.Ptr(records + (int)r.U32(list + 12 + k * 8) * 2);
                                int entry = rec < 0 ? -1 : r.Ptr(rec + 0x30);
                                if (entry >= 0) sb.Append(" " + name.ToString("x8") + "=" + r.U64(entry + 8).ToString("x16"));
                            }
                            stdout.WriteLine(sb.ToString());
                        }
                    }
                    foreach (var gp in st.Parts)
                    {
                        int[] bb = gp.Value.BonesAny();
                        if (gp.Key.Lod != 0 || !gp.Value.Slots.ContainsKey(24) || gp.Value.Slots[24].Size != 4) continue;
                        var seen = new Dictionary<string, int>();
                        var mem = new Dictionary<string, List<int>>();
                        for (int k = 0; k < gp.Value.Count; k++)
                        {
                            uint v = BitConverter.ToUInt32(gp.Value.Raw[24], k * 4);
                            string key = (bb != null && bb[k] >= 0 && bb[k] < bs.Count ? bs[bb[k]].Name : "-") + " " + v.ToString("x8");
                            seen[key] = (seen.ContainsKey(key) ? seen[key] : 0) + 1;
                            if (!mem.ContainsKey(key)) mem[key] = new List<int>();
                            mem[key].Add(k);
                        }
                        if (argv.Length > 3 && argv[2] == "b2" && argv[3] == gp.Key.Key && gp.Value.Slots.ContainsKey(25))
                        {
                            for (int k = 0; argv.Length > 4 && k < gp.Value.Count; k++)
                            {
                                if (bb == null || bb[k] < 0 || bb[k] >= bs.Count || bs[bb[k]].Name != argv[4]) continue;
                                var pv = gp.Value;
                                stdout.WriteLine(string.Format(CultureInfo.InvariantCulture, "row {0:0.000} {1:0.000} {2:0.000} {3} {4} {5} {6}", pv.Points[k * 3], pv.Points[k * 3 + 1], pv.Points[k * 3 + 2],
                                    BitConverter.ToString(pv.Raw[24], k * 4, 4), BitConverter.ToString(pv.Raw[25], k * 4, 4), BitConverter.ToString(pv.Raw[30], k * 4, 4), BitConverter.ToString(pv.Raw[31], k * 4, 4)));
                            }
                            var boxes = new Dictionary<string, Box3>();
                            for (int k = 0; k < gp.Value.Count; k++)
                            {
                                byte[] s25 = gp.Value.Raw[25];
                                string key = (bb != null && bb[k] >= 0 && bb[k] < bs.Count ? bs[bb[k]].Name : "-") + " b2=" + s25[k * 4 + 2].ToString("x2") + " zone=" + s25[k * 4 + 3].ToString("x2");
                                if (!boxes.ContainsKey(key)) boxes[key] = new Box3();
                                boxes[key].Add(gp.Value.Points[k * 3], gp.Value.Points[k * 3 + 1], gp.Value.Points[k * 3 + 2]);
                            }
                            foreach (var kv in boxes.OrderByDescending(x => x.Value.Count).Take(14))
                                stdout.WriteLine(string.Format(CultureInfo.InvariantCulture, "b2 {0} n {1} x {2:0.00}..{3:0.00} y {4:0.00}..{5:0.00} z {6:0.00}..{7:0.00}", kv.Key, kv.Value.Count, kv.Value.Lo[0], kv.Value.Hi[0], kv.Value.Lo[1], kv.Value.Hi[1], kv.Value.Lo[2], kv.Value.Hi[2]));
                        }
                        bool full = argv.Length > 2 && (argv[2] == "all" || argv[2] == gp.Key.Key);
                        foreach (var kv in seen.OrderByDescending(x => x.Value))
                        {
                            stdout.WriteLine(gp.Key.Key + " " + kv.Key + " " + kv.Value);
                            if (!full) continue;
                            foreach (var sl in gp.Value.Slots.OrderBy(x => x.Key))
                            {
                                int size = sl.Value.Size; if (sl.Key == 24) continue;
                                var vals = new Dictionary<string, int>();
                                foreach (int k in mem[kv.Key])
                                {
                                    string h = BitConverter.ToString(gp.Value.Raw[sl.Key], k * size, size).Replace("-", "");
                                    vals[h] = (vals.ContainsKey(h) ? vals[h] : 0) + 1;
                                }
                                stdout.WriteLine("     slot " + sl.Key + " size " + size + " distinct " + vals.Count + ": " + string.Join(" ", vals.OrderByDescending(x => x.Value).Take(4).Select(x => x.Key + "x" + x.Value)));
                            }
                        }
                    }
                }
                else if (cmd == "runner" && argv.Length > 1) { Ready(argv[1]); Result(new Dictionary<string, object> { { "ready", true } }); }
                else if (cmd == "restore")
                {
                    int k = Array.IndexOf(argv, "--mods");
                    Restore(k >= 0 && k + 1 < argv.Length ? argv[k + 1] : null);
                }
                else throw new Failure(Two.T("أمر غير معروف", "Unknown command"));
                return 0;
            }
            catch (Failure e)
            {
                stdout.WriteLine("@E " + OneLine(e.Message));
                return 2;
            }
            catch (Exception e)
            {
                try { Console.Error.WriteLine(e.ToString()); } catch { }
                stdout.WriteLine("@E " + Two.T("خطأ: ", "Error: ") + OneLine(e.Message));
                return 1;
            }
        }

        static string OneLine(string s) { return s.Replace("\r\n", "  ").Replace("\n", "  "); }
        // The collision shape as the build will make it, for the window to show over the body. "" when it fails.
        static string WriteHit(string work, Stock stock, List<Piece> pieces, double gameFront, double gameRear, double front, double rear)
        {
            string path = Path.Combine(work, "collide.mesh");
            try
            {
                var data = (byte[])stock.Data.Clone();
                Collide.Apply(data, stock.Virt, Collide.Of(pieces, gameFront, gameRear, front, rear), null);
                Solid.Save(path, Collide.Solids(data, stock.Virt));
                return path;
            }
            catch { return ""; }
        }

        // The game notes the sizes of its cars' files as it starts: a file changed under it later is read into a place made for the
        // old one, and the game stops as the car comes out. So nothing is written while a runner of that folder is up. The window
        // asks before it starts, but a car takes a minute or two to make, time enough to start the game.
        static void UntilClosed(string runner)
        {
            for (int i = 0; Runners.Running(runner); i++)
            {
                if (i >= 1800) throw new Failure(Two.T("السيارة جاهزة وما تركّبت لأن اللعبة شغّالة: سكّر اللعبة وركّبها مرة ثانية", "The car is ready but was not installed because the game is running: close the game and install it again"));
                Say(97, Two.T("اللعبة شغّالة: سكّرها وبكمل التركيب لحالي", "The game is running: close it and the install goes on by itself"));
                System.Threading.Thread.Sleep(2000);
            }
        }
        static bool quiet;
        static void Say(int pct, string msg) { if (!quiet) stdout.WriteLine("@P " + pct + " " + OneLine(msg)); }
        static void Result(object v) { stdout.WriteLine("@R " + Js().Serialize(v)); }

        // ---- JSON --------------------------------------------------------------------------------------------
        static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        static Dictionary<string, object> ReadJson(string path) { return Js().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8)); }
        static void WriteJson(string path, object v) { File.WriteAllText(path, Js().Serialize(v), new UTF8Encoding(false)); }
        static double Num(object v) { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
        static List<object> Seq(object v) { return v == null ? new List<object>() : ((IEnumerable)v).Cast<object>().ToList(); }
        static string Str(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v != null ? v.ToString() : ""; }

        // ---- Settings ------------------------------------------------------------------------------------------
        static Dictionary<string, object> Settings()
        {
            string path = Path.Combine(Data, "settings.json");
            return File.Exists(path) ? ReadJson(path) : new Dictionary<string, object>();
        }

        static string Game()
        {
            string game = Str(Settings(), "game");
            if (game == "" || !File.Exists(Path.Combine(game, "levels.rpf")))
                throw new Failure(Two.T("ما لقيت ملفات اللعبة (levels.rpf و game_scarlett_master.exe): حدد مجلدها من الإعدادات", "The game's files were not found (levels.rpf and game_scarlett_master.exe): set their folder in Settings"));
            if (!File.Exists(Path.Combine(game, "game_scarlett_master.exe")))
                throw new Failure(Two.T("ما لقيت game_scarlett_master.exe في مجلد ملفات اللعبة: حدده من الإعدادات", "game_scarlett_master.exe was not found in the game's files folder: set it in Settings"));
            return game;
        }

        // ---- Game cars -------------------------------------------------------------------------------------------
        // The game's cars and their measures (cars.json, made by tools/measure.py; inside the program, or a file
        // beside it).
        internal static List<Car> Cars()
        {
            string text = null;
            foreach (string p in new[] { Path.Combine(App, "cars.json"), Path.Combine(App, "engine", "cars.json") })
                if (File.Exists(p)) { text = File.ReadAllText(p, Encoding.UTF8); break; }
            if (text == null)
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("cars.json"))
                {
                    if (s == null) throw new Failure(Two.T("ما في قائمة سيارات (cars.json)", "There is no car list (cars.json)"));
                    text = new StreamReader(s, Encoding.UTF8).ReadToEnd();
                }
            var res = new List<Car>();
            foreach (object o in Seq(Js().DeserializeObject(text)))
            {
                var d = (Dictionary<string, object>)o;
                var box = Seq(d["box"]);
                res.Add(new Car
                {
                    Name = Str(d, "name"), Group = Str(d, "group"), Wb = Num(d["wb"]), Track = Num(d["track"]), FrontY = Num(d["front_y"]), AxleZ = Num(d["axle_z"]),
                    Lo = Seq(box[0]).Select(Num).ToArray(), Hi = Seq(box[1]).Select(Num).ToArray(), Doors = (int)Num(d["doors"]),
                    WheelR = d.ContainsKey("wheel_r") ? Num(d["wheel_r"]) : 0, Seat = d.ContainsKey("seat") ? Seq(d["seat"]).Select(Num).ToArray() : null
                });
            }
            return res;
        }

        static string HexOf(byte[] b) { var s = new StringBuilder(); foreach (byte x in b) s.Append(x.ToString("x2")); return s.ToString(); }
        static byte[] Unhex(string s) { var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16); return b; }

        // out\<car>_hi.zft.bin + .json (or the car's other files: suffix "" and "_mid"), read from the game files once.
        static string Extract(string game, Car car, string suffix = "_hi", bool must = true)
        {
            string name = car.Name + suffix;
            string bin = Path.Combine(OutDir, name + ".zft.bin"), meta = Path.Combine(OutDir, name + ".json");
            if (File.Exists(bin) && File.Exists(meta)) return name;
            Directory.CreateDirectory(Path.Combine(Data, "cache"));
            var exe = new GameExe(Path.Combine(game, "game_scarlett_master.exe"), Path.Combine(Data, "cache", "exe.json"));
            using (var f = new FileStream(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var a = new Rpf9(exe, f, 0);
                RpfEntry ge = a.Find("levels/americas/vehicles/" + car.Group);
                if (ge == null) throw new Failure(Two.T("ما لقيت مجموعة السيارات ", "Could not find the car group ") + car.Group + Two.T(" في ملفات اللعبة", " in the game's files"));
                Rpf9 v = a.Nested(ge);
                RpfEntry x = v.Find(name);
                if (x == null)
                {
                    if (!must) return null;
                    throw new Failure(Two.T("ما لقيت ملف السيارة ", "Could not find the file of the car ") + name + Two.T(" في اللعبة", " in the game"));
                }
                Directory.CreateDirectory(OutDir);
                File.WriteAllBytes(bin, v.Read(x));
                WriteJson(meta, new Dictionary<string, object> { { "virt", x.Virt }, { "size", x.Size }, { "rsc", HexOf(x.Rsc) } });
            }
            return name;
        }

        public static readonly double[] PlateExtra = new double[6];

        internal static Stock LoadStock(string name)
        {
            var s = new Stock { Name = name };
            if (name.StartsWith("@"))
            {
                // (a loose car file, for looking into one: the 16-byte header, then the memory blocks as they are)
                byte[] all = File.ReadAllBytes(name.Substring(1));
                s.Rsc = new byte[8]; Array.Copy(all, 8, s.Rsc, 0, 8);
                s.Virt = (int)(BitConverter.ToUInt32(all, 8) & 0x7FFFFFF0);
                s.Data = new byte[all.Length - 16]; Array.Copy(all, 16, s.Data, 0, s.Data.Length);
                s.Res = new Res(s.Data, s.Virt);
                s.Drawable = Zft.Drawable(s.Res);
                s.Parts = Zft.Geometries(s.Res, s.Drawable).Select(g => new KeyValuePair<Geometry, Part>(g, Part.Read(s.Res, g))).ToList();
                return s;
            }
            s.Data = File.ReadAllBytes(Path.Combine(OutDir, name + ".zft.bin"));
            var j = ReadJson(Path.Combine(OutDir, name + ".json"));
            s.Virt = (int)Num(j["virt"]); s.Rsc = Unhex(Str(j, "rsc"));
            s.Res = new Res(s.Data, s.Virt);
            s.Drawable = Zft.Drawable(s.Res);
            // (four more of each kind: seen running in the game, and enough for a model of a million triangles; CZFT_WIDE=0 is the old way)
            int wide; if (!int.TryParse(Environment.GetEnvironmentVariable("CZFT_WIDE") ?? "", out wide)) wide = 4;
            if (wide > 0)
            {
                // (more parts of the kinds a model is put into: one of each material's skinned parts, made again)
                var srcs = Zft.Geometries(s.Res, s.Drawable).Where(g => g.Decl.ContainsKey(20) && g.Decl.ContainsKey(28) && IsGeneric(Zft.ShaderHash(s.Res, s.Drawable, g.Shader).ToString("x8")))
                    .GroupBy(g => g.Shader).Select(gr => gr.OrderByDescending(g => g.VLen).First()).ToList();
                if (srcs.Count > 0)
                {
                    s.Data = Zft.Widen(s.Data, ref s.Virt, ref s.Rsc, srcs, wide);
                    s.Res = new Res(s.Data, s.Virt);
                    s.Drawable = Zft.Drawable(s.Res);
                }
            }
            s.Parts = Zft.Geometries(s.Res, s.Drawable).Select(g => new KeyValuePair<Geometry, Part>(g, Part.Read(s.Res, g))).ToList();
            return s;
        }

        // One record a part of the game car: shader, size, and the bones most of its vertices hang on.
        static List<PartInfo> Parts(Stock s, int lod = 0)
        {
            var names = Zft.Bones(s.Res, s.Drawable).Select(b => b.Name).ToList();
            var res = new List<PartInfo>();
            var list = lod == 0 ? s.Parts : Zft.Geometries(s.Res, s.Drawable, lod).Select(x => new KeyValuePair<Geometry, Part>(x, Part.Read(s.Res, x))).ToList();
            foreach (var gp in list)
            {
                Geometry g = gp.Key; Part p = gp.Value;
                var info = new PartInfo { Part = g.Key, Local = g.Model + "." + g.Index, Hash = Zft.ShaderHash(s.Res, s.Drawable, g.Shader).ToString("x8"), Shader = g.Shader, Verts = p.Count, Tris = p.Tris.Length / 3 };
                int[] b = p.BonesAny();
                info.Skinned = b != null;
                info.Uv = Texturing.Holds(p);
                if (b != null)
                {
                    var count = new Dictionary<int, int>(); var order = new List<int>();
                    foreach (int k in b) { if (!count.ContainsKey(k)) { count[k] = 0; order.Add(k); } count[k]++; }
                    foreach (int k in order.OrderByDescending(k => count[k]).Take(40))        // a stable sort: ties keep their order
                        info.BoneCount.Add(new KeyValuePair<string, int>(k < names.Count ? names[k] : k.ToString(), count[k]));
                }
                res.Add(info);
            }
            return res;
        }

        // ---- Which part of the game car each role goes to ------------------------------------------------------------
        const string Mech = @"chassis|subframe|engine|link_|shock|fuel|axle|exhaust|hub|wishbone|strut|spring|diff|driveshaft|transmission|suspension";
        const string Interior = @"^(interior|steering.*|dash.*|gas|brake|clutch|shifter.*|sunvisor.*|mirror_mount|handbrake|gear.*)$";
        static readonly Dictionary<string, int> Caps = new Dictionary<string, int> {
            { "paint", 50000 }, { "paintdoor", 45000 }, { "trim", 45000 }, { "interior", 45000 }, { "seats", 25000 }, { "doorinner", 30000 },
            { "glass", 8000 }, { "lens", 12000 }, { "lightinner", 18000 }, { "emissive", 8000 }, { "decal", 6000 } };

        static int Count(PartInfo p, string rx) { return p.BoneCount.Where(b => Regex.IsMatch(b.Key, rx)).Sum(b => b.Value); }
        static double Share(PartInfo p, string rx)
        {
            int total = p.BoneCount.Sum(b => b.Value);
            return Count(p, rx) / (double)(total == 0 ? 1 : total);
        }

        static string Largest(IEnumerable<PartInfo> cands, Func<PartInfo, double> key)
        {
            PartInfo best = null; double bv = 0;
            foreach (var p in cands)
            {
                double v = key(p);
                if (best == null || v > bv) { best = p; bv = v; }
            }
            return best == null ? null : best.Part;
        }

        static void Plan(List<PartInfo> parts, out Dictionary<string, string> roles, out List<string> keep, out Dictionary<string, int> budget)
        {
            var by = parts.ToDictionary(p => p.Local);
            Func<PartInfo, double> tris = p => p.Tris;
            var r = new Dictionary<string, string>();
            r["glass"] = Largest(parts.Where(p => p.Hash == "fa9cc069"), tris);
            r["lens"] = Largest(parts.Where(p => p.Hash == "389206d1"), tris);
            r["lightinner"] = Largest(parts.Where(p => p.Hash == "03b27476"), tris);
            r["emissive"] = Largest(parts.Where(p => p.Hash == "29648098"), tris) ?? r["lightinner"];
            var gen = parts.Where(p => IsGeneric(p.Hash) && p.Skinned).ToList();
            const string body = @"^(bodyshell|bumper_.*|bonnet.*|boot.*|wing_.*|door_[dp]side_[fr]|quarter.*|roof.*)$";
            PartInfo paint = by.ContainsKey("1.0") && IsGeneric(by["1.0"].Hash) ? by["1.0"] : null;
            r["paint"] = paint != null ? paint.Part : Largest(gen, p => Count(p, body));
            PartInfo trim = by.ContainsKey("1.1") && IsGeneric(by["1.1"].Hash) ? by["1.1"] : null;
            r["trim"] = trim != null ? trim.Part : r["paint"];
            if (r["paint"] == null) throw new Failure(Two.T("سيارة اللعبة هذي ما فيها قطعة هيكل أقدر أركب عليها: اختر سيارة ثانية", "This game car has no body part to build on: pick another car"));
            var used = new HashSet<string> { r["paint"], r["trim"] };
            var keepSet = new HashSet<string>(parts.Where(p => p.Hash == "4d2b05e7").Select(p => p.Part));
            foreach (var p in gen)
                if (!used.Contains(p.Part) && Share(p, Mech) > 0.35 && p.Tris > 5000) keepSet.Add(p.Part);
            var free = gen.Where(p => !used.Contains(p.Part) && !keepSet.Contains(p.Part)).ToList();
            r["interior"] = Largest(free.Where(p => Share(p, Interior) > 0.5), p => Count(p, Interior)) ?? r["trim"];
            r["seats"] = Largest(free.Where(p => Share(p, @"^seat_") > 0.5 && p.Part != r["interior"]), tris) ?? r["interior"];
            r["doorinner"] = Largest(free.Where(p => Share(p, @"^doorcard_") > 0.5 && p.Part != r["interior"] && p.Part != r["seats"]), tris) ?? r["interior"];
            // The upholstery's material is the one most of the seats' vertices draw with: the seats and the cabin's
            // leather go to its largest part, the doors' cards to its next.
            if (GameInterior)
            {
                var mat = free.Where(p => Count(p, @"^seat_") > 0).GroupBy(p => p.Shader).OrderByDescending(g => g.Sum(p => Count(p, @"^seat_"))).FirstOrDefault();
                var lp = mat == null ? new List<PartInfo>() : free.Where(p => p.Shader == mat.Key && p.Uv).OrderByDescending(p => p.Verts).ToList();
                if (lp.Count > 0)
                {
                    r["seats"] = r["interior"] = lp[0].Part;
                    r["doorinner"] = lp.Count > 1 ? lp[1].Part : lp[0].Part;
                    Upholstered = true;
                }
            }
            r["paintdoor"] = Largest(free.Where(p => paint != null && p.Shader == paint.Shader && Share(p, @"^(door_|boot|bonnet)") > 0.4 && !r.Values.Contains(p.Part)), tris) ?? r["paint"];
            foreach (string k in r.Keys.ToList()) if (r[k] == null) r[k] = r["trim"];
            // Logos and lettering (see-through pictures laid over the body) take a part of the see-through material
            // the lights' covers draw with, when the game car has one whose material is not the covers' own. A car
            // without one has no role "decal": those pieces are left out.
            PartInfo lens = parts.FirstOrDefault(p => p.Part == r["lens"] && p.Hash == "389206d1");
            string decal = lens == null ? null : Largest(parts.Where(p => p.Hash == "389206d1" && p.Uv && p.Skinned && p.Shader != lens.Shader), tris);
            if (decal != null) r["decal"] = decal;
            budget = new Dictionary<string, int>();
            foreach (var kv in r)
            {
                int now;
                budget.TryGetValue(kv.Value, out now);
                budget[kv.Value] = Math.Min(55000, Math.Max(now, Caps[kv.Key]));
            }
            roles = r;
            keep = keepSet.OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        // ---- Steps -----------------------------------------------------------------------------------------------
        // The model's units to metres: the factor that puts its wheelbase where a car's is.
        // The user's own word on the model's size (--size, in hundredths): some models are drawn bigger than the car.
        internal static double Size = 1.0;

        static string Over;
        static readonly Dictionary<string, string> Made = new Dictionary<string, string>();

        // The lines that say how a car was made: its model's file, the game car, and the user's own settings.
        static double[] ExhaustExtra = new double[3];
        // How cars are made now, kept beside each one (build=): raised when a change to the making asks for the cars to be
        // installed again. A car with a lower number, or none, was made the old way.
        internal const int MakeNow = 8;

        static string MadeLines(string work, Dictionary<string, object> job, string carName)
        {
            var sb = new StringBuilder();
            try { sb.Append("source=" + Str(ReadJson(Path.Combine(work, "probe_result.json")), "source") + "\r\n"); } catch { }
            sb.Append("car=" + carName + "\r\nbuild=" + MakeNow + "\r\n"); if (OwnSheet.Made > 0) sb.Append("sheet=" + OwnSheet.Made + "\r\n");
            if (GarageZones.Looks.Count > 0) sb.Append("looks=" + string.Join(",", GarageZones.Looks.OrderBy(k => k.Key).Select(k => k.Key.ToString("x") + ":" + k.Value)) + "\r\n");      // (for the livery page's view)
            if (job.ContainsKey("flip") && (bool)job["flip"]) sb.Append("flip=1\r\n");
            if (job.ContainsKey("size")) sb.Append("size=" + ((int)Math.Round(Num(job["size"]) * 100)).ToString() + "\r\n");
            if (job.ContainsKey("detail") && Num(job["detail"]) < 0.995) sb.Append("detail=" + ((int)Math.Round(Num(job["detail"]) * 100)).ToString() + "\r\n");
            if (job.ContainsKey("lamps") && job["lamps"].ToString() != "") sb.Append("lamps=" + job["lamps"] + "\r\n");
            foreach (var kv in Made) sb.Append(kv.Key + "=" + kv.Value + "\r\n");
            return sb.ToString();
        }

        static double RealScale(Measures m)
        {
            double wb = m.Wheelbase, r = m.Radius;
            foreach (double f in new[] { 1, 0.01, 100, 0.0254, 0.3048, 0.1, 10, 0.001, 1000 })
                if (wb * f >= 1.8 && wb * f <= 4.8 && !(r > 0 && (r * f < 0.22 || r * f > 0.75))) return f;
            // (drawn to no unit at all: a car's wheel is about a third of a metre from its middle to the road)
            if (r > 0 && wb > 0) { double f = 0.33 / r; return Math.Max(2.1, Math.Min(4.0, wb * f)) / wb; }
            return wb > 0 && (wb < 1.8 || wb > 4.8) ? 2.7 / wb : 1;
        }

        static CarModel Open(string source, out Measures m)
        {
            CarModel model = CarModel.Load(source, Say);
            if (model.Pieces.Count == 0) throw new Failure(Two.T("ما في الملف أي مجسم", "There is no mesh in the file"));
            m = Roles.Study(model); if (Environment.GetEnvironmentVariable("CZFT_LIST") != null) foreach (var q in model.Pieces) { double[] lk; bool got = model.LookOf(q, out lk); Console.Error.WriteLine("LIST " + q.Bone + " " + q.Role + " " + q.Tris + " " + q.Name + (got ? " look " + string.Join(" ", lk.Select(v => v.ToString("0.00"))) : "")); }
            return model;
        }

        // The full path, in the form Windows takes when it is longer than the old 260 character limit (a mod unpacked
        // into a folder named after its whole download title gets there).
        internal static string Long(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.StartsWith(@"\\")) return path;
                string full = Path.GetFullPath(path);
                return full.Length >= 240 ? @"\\?\" + full : full;
            }
            catch { return path; }
        }

        static void Probe(string source)
        {
            Game();
            source = Long(source);
            if (!File.Exists(source))
                throw new Failure(source.Length >= 240 ? Two.T("مسار الملف طويل وما انفتح: انقل مجلد الموتر لمكان اسمه أقصر وجرب", "The file's path is too long to open: move the model's folder somewhere with a shorter name and try again") : Two.T("الملف مو موجود", "The file does not exist"));
            string stem = Regex.Replace(Path.GetFileNameWithoutExtension(source), @"[^A-Za-z0-9_-]", "_");
            if (stem.Length > 40) stem = stem.Substring(0, 40);
            if (stem == "") stem = "car";
            string work = Path.Combine(WorkDir, stem);
            Directory.CreateDirectory(work);
            Say(5, Two.T("أفتح الموتر", "Opening the model"));
            Measures m;
            CarModel model = Open(source, out m);
            Say(60, Two.T("أصنف القطع", "Sorting the pieces"));
            var roles = new Dictionary<string, object>();
            int triangles = 0;
            foreach (var p in model.Pieces)
            {
                roles[p.Role] = (roles.ContainsKey(p.Role) ? (int)roles[p.Role] : 0) + p.Tris;
                triangles += p.Tris;
            }
            double f = model.Kind == "gta5" ? 1.0 : RealScale(m);
            double wb = m.Wheelbase * f * Size, track = m.Track * f * Size;
            int doors = Math.Max(0, m.Doors);
            var cars = Cars();
            if (cars.Count == 0) throw new Failure(Two.T("ما في قائمة سيارات (cars.json)", "There is no car list (cars.json)"));
            // The game cars, best fit first: by the check every one of them gets (size against the car's own body,
            // which the new one collides as, its wheels against the model's arches, the driver's place, the doors),
            // then by how near the axles are, which the game's wheels are moved to anyway.
            Facts facts = Check.Measure(model, m, false, (model.Kind == "gta5" ? 1.0 : f) * Size);
            var judged = new Dictionary<string, List<Note>>();
            foreach (var c in cars) judged[c.Name] = Check.Fit(facts, c, Check.FrontY(facts, c), true);
            Func<Car, double> far = c => Check.Cost(judged[c.Name]) + 0.15 * Math.Abs(c.Wb - wb) + 0.15 * Math.Abs(c.Track - track);
            var ranked = cars.OrderBy(far).ToList();
            var res = new Dictionary<string, object> {
                { "work", work }, { "source", Path.GetFullPath(source) }, { "kind", model.Kind },
                { "wheelbase", Math.Round(wb, 3) }, { "track", Math.Round(track, 3) }, { "triangles", triangles },
                { "doors", doors }, { "roles", roles }, { "front_low", m.FrontLow }, { "front_known", model.FrontKnown },
                { "facts", new Dictionary<string, object> { { "radius", Math.Round(facts.Radius, 3) }, { "arch", double.IsNaN(facts.Arch) ? -1 : Math.Round(facts.Arch, 3) }, { "front", Math.Round(facts.FrontOver, 3) }, { "rear", Math.Round(facts.RearOver, 3) },
                    { "half_width", Math.Round(facts.HalfWidth, 3) }, { "rise", Math.Round(facts.Rise, 3) },
                    { "seat_back", double.IsNaN(facts.SeatBack) ? -1 : Math.Round(facts.SeatBack, 3) }, { "seat_up", double.IsNaN(facts.SeatUp) ? -1 : Math.Round(facts.SeatUp, 3) } } },
                { "cars", ranked.Select(c => new Dictionary<string, object> { { "name", c.Name }, { "group", c.Group }, { "wb", c.Wb }, { "track", c.Track },
                    { "doors", c.Doors }, { "diff", Math.Round(Math.Abs(c.Wb - wb), 3) }, { "level", Check.Grade(judged[c.Name]) },
                    { "why", string.Join(Two.T("، ", ", "), judged[c.Name].Where(n => n.Level == Check.Bad || n.Level == Check.Warn).Select(n => Check.NameOf(n.Tag)).Distinct().ToArray()) } }).ToList() } };
            WriteJson(Path.Combine(work, "probe_result.json"), res);
            Say(100, Two.T("خلصت الفحص", "Check finished"));
            Result(res);
        }

        static readonly Dictionary<string, Color> RoleColour = new Dictionary<string, Color> {
            { "paint", Color.FromArgb(226, 88, 34) }, { "paintdoor", Color.FromArgb(226, 88, 34) }, { "trim", Color.FromArgb(50, 50, 52) },
            { "glass", Color.FromArgb(130, 120, 160, 190) }, { "lens", Color.FromArgb(236, 238, 242) }, { "lightinner", Color.FromArgb(245, 245, 245) },
            { "emissive", Color.FromArgb(214, 48, 48) }, { "seats", Color.FromArgb(65, 65, 67) }, { "interior", Color.FromArgb(85, 85, 87) }, { "decal", Color.FromArgb(235, 235, 240) },
            { "doorinner", Color.FromArgb(85, 85, 87) } };

        // Two ways to put a model on a game car. The usual one keeps the model's own size and moves the game car's
        // wheels to the model's axles (the wheels' bones in the car's files). When the game car's skeleton is not
        // one whose wheels can be moved, or with --stretch, the model is resized so its wheelbase is the game car's.
        static void Prep(string work, string carName, bool flip, bool stretch, double scale, bool quiet)
        {
            string game = Game();
            Car car = Cars().FirstOrDefault(c => c.Name == carName);
            if (car == null) throw new Failure(Two.T("السيارة ", "The car ") + carName + Two.T(" مو في القائمة", " is not in the list"));
            string probeFile = Path.Combine(work, "probe_result.json");
            if (!File.Exists(probeFile)) throw new Failure(Two.T("مجلد العمل ناقص: افتح الموتر من جديد", "The work folder is incomplete: open the model again"));
            string source = Str(ReadJson(probeFile), "source");
            if (!File.Exists(source)) throw new Failure(Two.T("ملف الموتر انحذف أو انتقل: افتحه من جديد", "The model file was deleted or moved: open it again"));
            if (!quiet) Say(2, Two.T("أطلع ملف ", "Taking the file of ") + carName + Two.T(" من اللعبة", " out of the game"));
            string name = Extract(game, car);
            if (!quiet) Say(8, Two.T("أعرف قطع ", "Reading the parts of ") + carName);
            Stock stock = LoadStock(name);
            Dictionary<string, string> roles; List<string> keep; Dictionary<string, int> budget;
            List<PartInfo> stockParts = Parts(stock);
            Plan(stockParts, out roles, out keep, out budget);
            foreach (string k in budget.Keys.ToList()) budget[k] = (int)(budget[k] * scale);
            if (!quiet) Say(14, Two.T("أفتح الموتر", "Opening the model"));
            Measures m;
            CarModel model = Open(source, out m);
            RimMaker.Shape ownRim = null;
            if (!quiet) try { ownRim = RimMaker.OfCar(model, m); if (ownRim != null && ownRim.Tris < Rims.Plain) ownRim = null; } catch (Exception) { ownRim = null; }
            bool frontLow = m.FrontLow != flip;
            double[] F = flip ? m.RearAxle : m.FrontAxle;
            double[] stockAxles = stretch ? null : Zft.Axles(stock.Res, stock.Drawable);
            double s, frontY = car.FrontY, rearY = car.FrontY - car.Wb, frontHalf = car.Track / 2, rearHalf = car.Track / 2;
            if (stockAxles != null)
            {
                // the model's own size; its axles as near the game car's as the cabin allows
                s = (model.Kind == "gta5" ? 1.0 : RealScale(m)) * Size;
                double wb = m.Wheelbase * s, between = (stockAxles[0] + stockAxles[1]) / 2;
                frontY = between + wb / 2;
                Bone seat = Zft.Bones(stock.Res, stock.Drawable).FirstOrDefault(b => b.Name == "seat_dside_f");
                if (!double.IsNaN(m.SeatY) && seat != null && !flip)
                {
                    // the front seats of both on one line, so the driver sits in the model's seat
                    double behind = (F[1] - m.SeatY) * (frontLow ? -1 : 1) * s;
                    if (behind > 0.3 * wb && behind < 0.8 * wb) frontY = seat.Pos[1] + behind;
                }
                rearY = frontY - wb;
                frontHalf = Math.Max(0.45, Math.Min(1.3, (flip ? m.TrackRear : m.TrackFront) * s / 2));
                rearHalf = Math.Max(0.45, Math.Min(1.3, (flip ? m.TrackFront : m.TrackRear) * s / 2));
            }
            else s = car.Wb / m.Wheelbase;                  // the model's wheelbase made the game car's
            double t = (frontLow ? -1 : 1) * s;
            Facts facts = Check.Measure(model, m, flip, s);
            List<Note> notes = Check.Fit(facts, car, frontY, model.Kind != "gta5");
            if (!quiet) Say(30, Two.T("أشيل العجلات وأركب المقاس", "Taking off the wheels and fitting the size"));
            model.Transform(new[] { t, 0, 0, -t * F[0], 0, t, 0, -t * F[1] + frontY, 0, 0, s, -s * F[2] + car.AxleZ });
            var centres = new List<double[]>();
            foreach (int sign in new[] { -1, 1 })
            {
                centres.Add(new[] { sign * frontHalf, frontY, car.AxleZ });
                centres.Add(new[] { sign * rearHalf, rearY, car.AxleZ });
            }
            double zone = m.Radius * s * 1.15;
            var pieces = new List<Piece>();
            // where the model has its number plates (the largest plate piece at each end): the game hangs its own
            // plate on a bone of the car, which goes there
            var plates = new Dictionary<string, double[]>(); var plateSize = new Dictionary<string, int>();
            foreach (var p in model.Pieces)
            {
                if (p.Role == "drop" && p.Verts > 0 && Regex.IsMatch(p.Material ?? "", "licenseplate"))
                {
                    double px, py, pz; p.Centre(out px, out py, out pz);
                    string end = py > 0 ? "plate_f" : "plate_r"; int had;
                    if (!plateSize.TryGetValue(end, out had) || p.Tris > had) { plateSize[end] = p.Tris; plates[end] = new[] { Math.Round(px, 3), Math.Round(py, 3), Math.Round(pz, 3) }; }
                    // (a front plate sits on the car's middle line: a piece that holds more than the plate does not say where)
                    if (plates.ContainsKey("plate_f") && Math.Abs(plates["plate_f"][0]) > 0.25) plates["plate_f"][0] = 0;
                }
                if (p.Role == "wheel" || p.Role == "drop" || !roles.ContainsKey(p.Role) || p.Tris == 0) continue;
                if (zone > 0)
                {
                    int step = Math.Max(1, p.Verts / 400), picked = 0, inside = 0;
                    for (int i = 0; i < p.Verts; i += step)
                    {
                        picked++;
                        foreach (var c in centres)
                        {
                            double dx = p.P[i * 3] - c[0], dy = p.P[i * 3 + 1] - c[1], dz = p.P[i * 3 + 2] - c[2];
                            if (dx * dx + dy * dy + dz * dz < zone * zone) { inside++; break; }
                        }
                    }
                    if (inside >= 0.97 * picked) continue;
                }
                pieces.Add(p);
            }
            if (pieces.Count == 0) throw new Failure(Two.T("ما بقى من الموتر شي بعد شيل العجلات: أسماء القطع ما انعرفت", "Nothing was left of the model after taking off the wheels: the pieces' names were not understood"));
            // A model's lamps keep the game car's light material (the one that glows) while they fit its light part.
            // The lamps of the model's extras (light bars, spot lamps), and whatever is over that part's room, are
            // drawn as trim with the model's own pictures instead of being crushed into that one part.
            // (a file that names its lamps by their bones is believed; what glows on no lamp's bone, and a lamp piece
            // that runs round the car's corner to the side, is still told by its place and colour)
            Action<string> heard = line => { if (!quiet) Console.Error.WriteLine(line); };
            Straighten.Strays(pieces, frontY, rearY, heard); Straighten.Sheets(pieces, model, heard);
            Straighten.Panes(pieces, heard);
            NameLamps(pieces, model, quiet, model.Kind == "gta5");
            Straighten.Twins(pieces, model, heard);
            Straighten.Tailgate(pieces, rearY, heard);
            SelfCheck.Said(work, pieces, model, heard);
            foreach (string tv in (Environment.GetEnvironmentVariable("CZFT_LAMPTEST") ?? "").Split(';'))
            {
                int eq = tv.IndexOf('='); if (eq <= 0) continue;
                string val = tv.Substring(eq + 1);
                if (val != "lens" && val != "trim") continue;
                foreach (var p in pieces.Where(q => (q.Name ?? "").Contains(tv.Substring(0, eq)))) p.Role = val;
            }
            foreach (string end in new[] { "plate_f", "plate_r" })
            {
                if (plates.ContainsKey(end) || !Zft.Bones(stock.Res, stock.Drawable).Any(b => b.Name == end)) continue;
                double[] pc = PanelCut.Plate(pieces, model, end == "plate_f", end == "plate_f" ? frontY : rearY); if (pc == null) continue;
                plates[end] = pc.Select(v => Math.Round(v, 3)).ToArray(); if (!quiet) Console.Error.WriteLine(end + ": the model's own number plate told by its shape, at " + string.Join(" ", plates[end].Select(v => v.ToString(CultureInfo.InvariantCulture))));
            }
            Bone seatAt = Zft.Bones(stock.Res, stock.Drawable).FirstOrDefault(b => b.Name == "seat_dside_f");
            NameParts(work, pieces, frontY, rearY, model.Kind != "gta5", seatAt == null ? null : seatAt.Pos);
            PanelCut.Undersides(pieces);
            // (what draws with the cabin's leather but lies wholly at the car's very end, a bumper or a lamp's back, is no upholstery:
            // it took the seats' colour)
            {
                double e0 = double.MaxValue, e1 = double.MinValue; foreach (var p in pieces.Where(q => q.Role == "paint" || q.Role == "paintdoor")) for (int i = 0; i < p.Verts; i++) { e0 = Math.Min(e0, p.P[i * 3 + 1]); e1 = Math.Max(e1, p.P[i * 3 + 1]); }
                foreach (var p in pieces.Where(q => (q.Role == "interior" || q.Role == "seats") && q.Rigid == null && q.Verts > 0))
                {
                    double a = double.MaxValue, b = double.MinValue; for (int i = 0; i < p.Verts; i++) { a = Math.Min(a, p.P[i * 3 + 1]); b = Math.Max(b, p.P[i * 3 + 1]); }
                    if (b < e0 + 0.12 * (e1 - e0) || a > e1 - 0.12 * (e1 - e0)) p.Role = "trim";
                }
            }
            // where people sit in it, and what its seats are made of (SeatFit.cs)
            var hints = model.Bones == null ? null : model.Bones.Where(kv => kv.Key.StartsWith("seat_")).ToDictionary(kv => kv.Key, kv => kv.Value);
            HashSet<Piece> sat; Action<string> tell = line => { if (!quiet) Console.Error.WriteLine(line); };
            Dictionary<string, double[]> places = SeatFit.Places(stock, pieces, WheelAt, hints, tell, out sat);
            SeatFit.Upholster(pieces, places, sat, tell);
            { double side = 0; foreach (var p in pieces.Where(q => q.Role == "paint" || q.Role == "paintdoor")) for (int i = 0; i < p.P.Length; i += 3) side = Math.Max(side, Math.Abs(p.P[i])); if (Environment.GetEnvironmentVariable("CZFT_NOBARE") == null) SelfCheck.Bare(pieces, places, side, tell); }
            // the driver's hands on the wheel (Rider.cs)
            WheelAt = Rider.Meet(stock, pieces, places, WheelAt, tell);
            SelfCheck.Said(work, pieces, model, tell);
            if (model.Pictures != null && roles.ContainsKey("trim"))
            {
                // A rear lamp of a GTA V model is a flat face with the lamp's picture on it and no red glass over it:
                // in the game car's light material it would be a grey face. It is drawn with its picture, and the
                // lights of that lamp still start from it.
                // (always: a car file of its own shows every lamp by the model's picture. In place of a game car that has a
                // part for glowing pictures, the lamp part keeps the game's own: tex\glow.txt says so to the build)
                LampSheet = true;
                bool glowPart = roles.ContainsKey("emissive") && roles.ContainsKey("lightinner") && roles["emissive"] != null && roles["emissive"] != roles["lightinner"];
                { string told = Path.Combine(work, "tex", "glow.txt"); if (glowPart) { Directory.CreateDirectory(Path.Combine(work, "tex")); File.WriteAllText(told, ""); } else if (File.Exists(told)) File.Delete(told); }
                foreach (var p in pieces.Where(q => q.Role == "lightinner"))
                {
                    string n = p.Name ?? ""; int dot = n.IndexOf('.'); if (dot >= 0) n = n.Substring(0, dot);
                    string kind = Lamps.Kind(n);
                    bool rear = kind == "stop" || kind == "rev" || (kind == "ind" && (n.EndsWith("_lr") || n.EndsWith("_rr")));
                    // (a game car with no glowing-picture part: the face stays a lamp, and the lamp part itself takes the
                    // model's pictures, LampSheet)
                    if (rear && glowPart && p.UV != null && model.Pictures.ContainsKey(p.Texture ?? "")) p.Role = "emissive";
                }
                // A model's lamp is glass in several layers (outer cover, red glass, inner lens). Each drawn as the
                // game's lamp glass darkens what is under it: the lamp glowed dim. The widest layer of each lamp stays,
                // the layers inside it are left out.
                {
                    var byLamp = new Dictionary<string, List<Piece>>();
                    foreach (var p in pieces.Where(q => q.Role == "lens" && q.Verts > 0 && Lamps.BoneOf(q) != null))
                    {
                        string lb = Lamps.BoneOf(p);
                        if (!byLamp.ContainsKey(lb)) byLamp[lb] = new List<Piece>();
                        byLamp[lb].Add(p);
                    }
                    var gone = new HashSet<Piece>();
                    foreach (var kv in byLamp)
                    {
                        if (kv.Value.Count < 2) continue;
                        Func<Piece, double[]> boxOf = q =>
                        {
                            var bx = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                            for (int i = 0; i < q.Verts; i++) for (int a3 = 0; a3 < 3; a3++) { bx[a3] = Math.Min(bx[a3], q.P[i * 3 + a3]); bx[3 + a3] = Math.Max(bx[3 + a3], q.P[i * 3 + a3]); }
                            return bx;
                        };
                        var boxes = kv.Value.ToDictionary(q => q, boxOf);
                        Func<double[], double> size = bx => (bx[3] - bx[0] + 0.01) * (bx[4] - bx[1] + 0.01) * (bx[5] - bx[2] + 0.01);
                        foreach (var q in kv.Value.OrderByDescending(x => size(boxes[x])))
                        {
                            if (gone.Contains(q)) continue;
                            double[] o = boxes[q];
                            foreach (var w in kv.Value)
                            {
                                if (w == q || gone.Contains(w) || size(boxes[w]) > size(o)) continue;
                                double[] n = boxes[w]; bool inside = true;
                                for (int a3 = 0; a3 < 3; a3++) { double c = (n[a3] + n[3 + a3]) / 2; if (c < o[a3] - 0.02 || c > o[3 + a3] + 0.02) inside = false; }
                                if (inside) gone.Add(w);
                            }
                        }
                    }
                    if (gone.Count > 0) pieces.RemoveAll(gone.Contains);
                }
                int room = (int)(Caps["lightinner"] * scale), held = 0;
                // (the lamps that glow on the road first: tail and brake, head, indicators; then the smallest)
                Func<Piece, int> rank = q =>
                {
                    string n = q.Name ?? ""; int dot = n.IndexOf('.'); if (dot >= 0) n = n.Substring(0, dot);
                    string kind = Lamps.Kind(n);
                    return kind == "stop" ? 0 : kind == "head" ? 1 : kind == "ind" ? 2 : kind == "rev" ? 3 : 4;
                };
                foreach (var p in pieces.Where(q => q.Role == "lightinner").OrderBy(rank).ThenBy(q => q.Tris).ToList())
                {
                    bool extra = Regex.IsMatch(p.Bone ?? "", @"^(extra|misc)_");
                    if (!extra && held + p.Tris <= room) { held += p.Tris; continue; }
                    if (p.UV != null && model.Pictures.ContainsKey(p.Texture ?? "")) p.Role = "trim";
                    else if (!extra) held += p.Tris;
                }
                // A sheet of glass laid over a lamp (the lamp's cover in a GTA V model, part of its window glass) would
                // be drawn as a window: dark, and over the lamp's picture and its glow. It is left out; the lamp's own
                // face shows.
                var lampBoxes = new List<double[]>();
                foreach (var p in pieces.Where(q => q.Role == "lightinner" || q.Role == "emissive"))
                {
                    var bx = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                    for (int i = 0; i < p.Verts; i++) for (int a3 = 0; a3 < 3; a3++) { bx[a3] = Math.Min(bx[a3], p.P[i * 3 + a3] - 0.06); bx[3 + a3] = Math.Max(bx[3 + a3], p.P[i * 3 + a3] + 0.06); }
                    // (one lamp, not a piece that holds the lamps of both sides or all round the car)
                    if (p.Verts > 0 && bx[3] - bx[0] < 0.9 && bx[4] - bx[1] < 0.9 && bx[5] - bx[2] < 0.9) lampBoxes.Add(bx);
                }
                // A decal laid on a lamp's face (the lens pattern of a side repeater) does not glow and hid the lamp's
                // glow under it: seen in the game, the side repeaters stayed dark. It is left out; the lamp's face shows.
                // (a real lamp's face only: the cabin's glowing dials keep their lettering)
                var faceBoxes = new List<double[]>();
                foreach (var p in pieces.Where(q => q.Role == "lightinner" && q.Verts > 0 && Lamps.BoneOf(q) != null))
                {
                    var bx = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                    for (int i = 0; i < p.Verts; i++) for (int a3 = 0; a3 < 3; a3++) { bx[a3] = Math.Min(bx[a3], p.P[i * 3 + a3] - 0.06); bx[3 + a3] = Math.Max(bx[3 + a3], p.P[i * 3 + a3] + 0.06); }
                    if (bx[3] - bx[0] < 0.9 && bx[4] - bx[1] < 0.9 && bx[5] - bx[2] < 0.9) faceBoxes.Add(bx);
                }
                int onLamp = pieces.RemoveAll(p =>
                {
                    if (p.Role != "decal" || p.Verts == 0) return false;
                    int inside = 0;
                    for (int i = 0; i < p.Verts; i++)
                        if (faceBoxes.Any(bx => p.P[i * 3] >= bx[0] + 0.03 && p.P[i * 3] <= bx[3] - 0.03 && p.P[i * 3 + 1] >= bx[1] + 0.03 && p.P[i * 3 + 1] <= bx[4] - 0.03 && p.P[i * 3 + 2] >= bx[2] + 0.03 && p.P[i * 3 + 2] <= bx[5] - 0.03)) inside++;
                    if (inside < 0.9 * p.Verts) return false;
                    if (!quiet) Console.Error.WriteLine("decal over a lamp left out: " + p.Name + " " + p.Tris);
                    return true;
                });
                // (one glass piece may hold the covers of lamps all round the car: each cover is judged on its own)
                double gy0 = 1e9, gy1 = -1e9;
                foreach (var p in pieces) for (int i = 0; i < p.Verts; i++) { gy0 = Math.Min(gy0, p.P[i * 3 + 1]); gy1 = Math.Max(gy1, p.P[i * 3 + 1]); }
                foreach (var p in pieces.Where(q => q.Role == "glass" && q.Rigid == null && q.Verts > 0).ToList())
                {
                    double a0 = 1e9, a1 = -1e9, w0 = 1e9, w1 = -1e9; bool touches = false;
                    for (int i = 0; i < p.Verts; i++)
                    {
                        a0 = Math.Min(a0, p.P[i * 3 + 1]); a1 = Math.Max(a1, p.P[i * 3 + 1]); w0 = Math.Min(w0, p.P[i * 3]); w1 = Math.Max(w1, p.P[i * 3]);
                        if (!touches && lampBoxes.Any(bx => p.P[i * 3] >= bx[0] && p.P[i * 3] <= bx[3] && p.P[i * 3 + 1] >= bx[1] && p.P[i * 3 + 1] <= bx[4] && p.P[i * 3 + 2] >= bx[2] && p.P[i * 3 + 2] <= bx[5])) touches = true;
                    }
                    if (!touches || (a1 - a0 < 0.9 && w1 - w0 < 0.9)) continue;
                    var cl = Clusters(p, 0.12);
                    if (cl.Count < 2) continue;
                    pieces.Remove(p); pieces.AddRange(cl);
                }
                int covers = pieces.RemoveAll(p =>
                {
                    if (p.Role != "glass" || p.Rigid != null || p.Verts == 0) return false;
                    int inside = 0;
                    for (int i = 0; i < p.Verts; i++)
                        if (lampBoxes.Any(bx => p.P[i * 3] >= bx[0] && p.P[i * 3] <= bx[3] && p.P[i * 3 + 1] >= bx[1] && p.P[i * 3 + 1] <= bx[4] && p.P[i * 3 + 2] >= bx[2] && p.P[i * 3 + 2] <= bx[5])) inside++;
                    if (inside < 0.7 * p.Verts) return false;
                    // Seen in the game: its own lamp glass (clear, patterned) over a lamp lets the lamp's glow through
                    // and looks as a game car's lamp does. A cover becomes that glass, as the clear glass of the
                    // reversing lamp (rear) or the head lamp (front) of its side, unless the lamp has a glass already.
                    double cx = 0, cy = 0;
                    for (int i = 0; i < p.Verts; i++) { cx += p.P[i * 3] / p.Verts; cy += p.P[i * 3 + 1] / p.Verts; }
                    string asLamp = (cy < 0 ? "reversinglight_" : "headlight_") + (cx < 0 ? "l" : "r");
                    bool has = pieces.Any(q => q != p && q.Role == "lens" && q.Verts > 0 && Lamps.BoneOf(q) != null && !(q.Name ?? "").Contains(".@cover.")
                        && (q.P[1] < 0) == (cy < 0) && (q.P[0] < 0) == (cx < 0) && Math.Abs(q.P[0]) > 0.2 && !(q.Name ?? "").StartsWith("brakelight_m"));
                    bool atEnd = Math.Abs(cy - (gy0 + gy1) / 2) > 0.22 * (gy1 - gy0);       // (a side lamp's cover is left out)
                    if (!has && atEnd && Math.Abs(cx) > 0.2)
                    {
                        p.Role = "lens"; p.Name = asLamp + ".@cover." + (p.Name ?? "");
                        if (!quiet) Console.Error.WriteLine("lamp cover as the game's lamp glass: " + p.Name + " " + p.Tris);
                        return false;
                    }
                    if (!quiet) Console.Error.WriteLine("lamp cover: " + p.Name + " " + p.Tris);
                    return true;
                });
                if (covers > 0 && !quiet) Console.Error.WriteLine("lamp covers left out: " + covers);
                RearCovers(model, pieces, (gy0 + gy1) / 2, quiet);
            }
            if (!quiet) Say(36, Two.T("أنقل صور الموتر", "Copying the model's pictures"));
            LampWords.Tint(pieces, model, quiet);
            HeadGlass.Make(pieces, model, Clusters, quiet);
            bool pictures = Pictures(work, model, pieces);
            pieces.RemoveAll(p => p.Role == "decal" && p.Image < 0);       // a logo without its picture is a blank patch
            if (pictures) notes.Add(new Note { Level = Check.Good, Tag = "pictures" });
            else if (model.Kind == "gta5") notes.Add(new Note { Level = Check.Info, Tag = "pictures",
                Text = Two.T("صور الموتر: ما لقيت ملف صوره (.ytd) جنبه، فالتفاصيل والداخلية بتطلع بشكل سيارة اللعبة. حط الملف جنب الموتر وأعد", "Model pictures: no pictures file (.ytd) was found beside it, so details and cabin will look like the game car's. Put the file beside the model and try again") });
            if (!quiet) Say(40, Two.T("أوزع القطع وأخففها", "Placing and lightening the pieces"));
            // A model may hang its third brake lamp (or that lamp's glass) on a tail lamp's bone. Left so, the tail
            // lamp's bone was put between the two, and its light started from the middle of the boot: that lamp looked
            // dead. A piece named as a tail lamp that lies across the car's middle, high over the others of its name,
            // is the middle brake lamp.
            {
                Func<Piece, string> pre = q => { string n = q.Name ?? ""; int d = n.IndexOf('.'); return d < 0 ? n : n.Substring(0, d); };
                Func<Piece, double[]> span = q =>
                {
                    var bx = new[] { 1e9, -1e9, 0.0 };
                    for (int i = 0; i < q.Verts; i++) { bx[0] = Math.Min(bx[0], q.P[i * 3]); bx[1] = Math.Max(bx[1], q.P[i * 3]); bx[2] += q.P[i * 3 + 2] / q.Verts; }
                    return bx;
                };
                var tails = pieces.Where(q => q.Verts > 0 && q.Rigid == null && Regex.IsMatch(pre(q), @"^(taillight|brakelight)_[lr]$")).ToList();
                foreach (var q in tails)
                {
                    double[] me = span(q);
                    var rest = tails.Where(o => o != q && pre(o) == pre(q)).Select(o => span(o)).Where(o => Math.Abs(o[0] + o[1]) > 0.5).ToList();
                    if (rest.Count == 0 || !(me[0] < 0.03 && me[1] > -0.03 && me[1] - me[0] < 0.9 && Math.Abs(me[0] + me[1]) < 0.2)) continue;
                    if (me[2] > rest.Max(o => o[2]) + 0.25) q.Name = "brakelight_m." + (q.Name ?? "");
                }
            }
            var load = new Dictionary<string, int>();
            foreach (var p in pieces)
            {
                p.Part = roles[p.Role];
                // A lamp's glass goes to the glass part that holds this lamp's glass in the game car (its rear lamps'
                // red glass is one part, the smoked glass of the middle brake lamp another): in the other one there is
                // no glass of this lamp to look like, and the piece was folded away, the lamp left without its red.
                if (p.Role == "lens" && Lamps.BoneOf(p) != null)
                {
                    string[] want = Lamps.Wanted(Lamps.BoneOf(p), true);
                    Func<PartInfo, int> has = pi => pi.BoneCount.Where(bc => want.Contains(bc.Key)).Sum(bc => bc.Value);
                    PartInfo cur = stockParts.FirstOrDefault(x => x.Part == p.Part);
                    if (cur != null && has(cur) == 0)
                    {
                        PartInfo other = stockParts.Where(x => x.Hash == cur.Hash && x.Part != cur.Part && x.Part.Split('.')[0] == cur.Part.Split('.')[0] && has(x) > 0).OrderByDescending(has).FirstOrDefault();
                        if (other != null) p.Part = other.Part;
                    }
                }
                if ((p.Role == "interior" || p.Role == "seats") && !(p.Rigid ?? "").StartsWith("bone:")) p.Rigid = null;
                load[p.Part] = (load.ContainsKey(p.Part) ? load[p.Part] : 0) + p.Tris;
            }
            var alias = More(pieces, stock, stockParts, roles, keep, load, budget);
            if (Upholstered) Upholster(pieces, stock, stockParts, roles, keep, load, budget, alias, scale);
            if (pictures) Spread(pieces, stockParts, roles, keep.Concat(alias.Keys).ToList(), load, budget, scale);
            notes.AddRange(Parts(model, pieces, stock, car, load, budget, stockAxles == null,
                stockAxles != null && (facts.Radius > 0 && (Math.Abs(frontHalf - (flip ? m.TrackRear : m.TrackFront) * s / 2) > 1e-6 || Math.Abs(rearHalf - (flip ? m.TrackFront : m.TrackRear) * s / 2) > 1e-6))));
            int done = 0, all = pieces.Sum(p => p.Tris);
            foreach (var p in pieces)
            {
                int b = budget.ContainsKey(p.Part) ? budget[p.Part] : 20000;
                double ratio = Math.Min(1.0, b / (double)Math.Max(1, load[p.Part]));
                int before = p.Tris;
                if (ratio < 0.999) Simplify.Reduce(p, (int)(p.Tris * ratio));
                done += before;
                if (!quiet && before > 4000) Say(40 + (int)(30.0 * done / all), Two.T("أوزع القطع وأخففها", "Placing and lightening the pieces"));
            }
            // A part holds 65,535 points counted once in every group of triangles (about a quarter more than there are), and hard-edged pieces have more points than
            // triangles. Only the part that would not fit is made lighter (found out while writing the file, the whole car
            // was made lighter and all of it done again).
            foreach (var group in pieces.GroupBy(p => p.Part).ToList())
                for (int turn = 0; turn < 5; turn++)
                {
                    int points = group.Sum(p => p.Verts); if (points <= 50000) break;
                    double less = Math.Min(0.96, 49000.0 / points);
                    foreach (var p in group.Where(p => p.Tris > 200)) Simplify.Reduce(p, (int)(p.Tris * less));
                    if (!quiet) Console.Error.WriteLine("part " + group.Key + " made lighter: " + points + " points -> " + group.Sum(p => p.Verts));
                }
            LampWords.Clear(pieces, quiet);
            SaveMesh(Path.Combine(work, "model.mesh"), pieces);
            var partTris = new Dictionary<string, object>();
            foreach (var p in pieces) partTris[p.Part] = (partTris.ContainsKey(p.Part) ? (int)partTris[p.Part] : 0) + p.Tris;
            WriteJson(Path.Combine(work, "parts.json"), partTris);
            var job = new Dictionary<string, object> {
                { "car", carName }, { "name", name }, { "wheelbase", car.Wb }, { "track", car.Track }, { "front_axle_y", car.FrontY }, { "axle_z", car.AxleZ },
                { "box", new[] { car.Lo, car.Hi } }, { "roles", roles }, { "keep", keep }, { "alias", alias }, { "upholstery", Upholstered }, { "budget", budget }, { "flip", flip }, { "scale", scale }, { "detail", Detail }, { "lamps", LampSpec }, { "stretch", stretch }, { "size", Size } };
            if (Rider.Layout != 0) job["layout"] = Rider.Layout.ToString("x8");
            job["led"] = Lamps.LedOf(pieces);
            if (stockAxles != null) job["axles"] = new[] { frontY, rearY, frontHalf, rearHalf };
            // (a car that hangs a plate at an end and a model with none there: the plate starts where the game car's is)
            foreach (Bone pb in Zft.Bones(stock.Res, stock.Drawable))
                if ((pb.Name == "plate_f" || pb.Name == "plate_r") && !plates.ContainsKey(pb.Name))
                {
                    double[] spot = PanelCut.Plate(pieces, model, pb.Name == "plate_f", pb.Name == "plate_f" ? frontY : rearY, true) ?? PanelCut.PlateSpot(pieces, pb.Pos, pb.Name == "plate_f", pb.Name == "plate_f" ? frontY : rearY);
                    if (spot != null) { job[pb.Name + "_own"] = true; if (!quiet) Console.Error.WriteLine(pb.Name + ": put on a flat place of the model's body"); }
                    plates[pb.Name] = (spot ?? pb.Pos).Select(v => Math.Round(v, 3)).ToArray();
                }
                else if (pb.Name == "plate_f" || pb.Name == "plate_r") job[pb.Name + "_own"] = true;
            // (a game car with no place for a rear plate: the car's own skeleton has one all the same, put here)
            if (!plates.ContainsKey("plate_r"))
            {
                double[] spot = PanelCut.Plate(pieces, model, false, rearY, true) ?? PanelCut.PlateSpot(pieces, new[] { 0.0, rearY - 0.9, car.AxleZ + 0.4 }, false, rearY);
                if (spot != null) { plates["plate_r"] = spot.Select(v => Math.Round(v, 3)).ToArray(); if (!quiet) Console.Error.WriteLine("plate_r: put on a flat place of the model's body, the game car has none"); }
            }
            // (a plate behind a bull bar or a spare wheel, or out in the air before the body, is put on a flat place of its end)
            foreach (string end in plates.Keys.ToList())
            {
                bool ahead = end == "plate_f"; double gap = SelfCheck.PlateGap(pieces, plates[end], ahead); if (gap < 0.03 && gap > -0.06) continue;
                double[] spot = PanelCut.PlateSpot(pieces, plates[end], ahead, ahead ? frontY : rearY); double then = spot == null ? 9 : SelfCheck.PlateGap(pieces, spot, ahead);
                if (spot == null || Math.Abs(then) >= Math.Abs(gap)) continue;
                plates[end] = spot.Select(v => Math.Round(v, 3)).ToArray(); if (!quiet) Console.Error.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}: the body stood {1:0.00} over it; moved to {2}", end, gap, string.Join(" ", plates[end].Select(v => v.ToString(CultureInfo.InvariantCulture)))));
            }
            foreach (var kv in plates) job[kv.Key] = kv.Value;
            // where the model's own hinges are, now that it stands on the game car (Hinge.cs)
            {
                var hinges = new Dictionary<string, object>();
                if (model.Bones != null) foreach (var kv in model.Bones) if (Hinge.Hinged.IsMatch(kv.Key)) hinges[kv.Key] = kv.Value.Select(v => Math.Round(v, 4)).ToArray();
                // the game car's steering wheel bone goes to the model's wheel, and the gear lever's with it
                if (WheelAt != null)
                {
                    var sb = Zft.Bones(stock.Res, stock.Drawable);
                    Bone wb = sb.FirstOrDefault(b => b.Name == "steeringwheel");
                    if (wb != null)
                    {
                        hinges["steeringwheel"] = WheelAt.Select(v => Math.Round(v, 4)).ToArray();
                        foreach (Bone ob in sb.Where(b => b.Name == "shifter_head" || b.Name == "mod_shifter_head_attach"))
                            hinges[ob.Name] = new[] { Math.Round(ob.Pos[0] + WheelAt[0] - wb.Pos[0], 4), Math.Round(ob.Pos[1] + WheelAt[1] - wb.Pos[1], 4), Math.Round(ob.Pos[2] + WheelAt[2] - wb.Pos[2], 4) };
                    }
                }
                // (the model's own gear lever: the garage's knob goes on it)
                if (KnobAt != null) foreach (string kn in new[] { "shifter_head", "mod_shifter_head_attach" }) hinges[kn] = KnobAt.Select(v => Math.Round(v, 4)).ToArray();
                foreach (var kv in places) hinges[kv.Key] = kv.Value.Select(v => Math.Round(v, 4)).ToArray();
                if (hinges.Count > 0) job["bones"] = hinges;
            }
            WriteJson(Path.Combine(work, "job.json"), job);
            // (Check.Shape, the warning about a body standing over the game car's collision shape, is not asked any
            // more: the shape is fitted to the body, Collide.cs)
            if (quiet) return;
            // what the window draws: the new body in the colours of its roles, what stays of the game car, the game's
            // wheels where they will be and as large as they are, and the ground under them
            Say(72, Two.T("أفحص الموتر", "Checking the model"));
            bool backwards = WheelAt == null && Backwards(pieces, seatAt == null ? null : seatAt.Pos, (frontY + rearY) / 2);
            List<Note> own = SelfCheck.Run(pieces, model, places, WheelAt, job, frontY, rearY, centres, m.Radius * s > 0.2 && m.Radius * s < 0.7 ? m.Radius * s : 0.4, SeatFit.Met, Turned, backwards, heard);
            own.AddRange(notes.Where(n => n.Level != Check.Good && (n.Tag == "pictures" || n.Tag == "paint" || n.Tag == "detail")));
            foreach (Note n in own) Console.Error.WriteLine("CHECK " + n.Level + " " + n.Tag + (n.Of == null || n.Of.Length == 0 ? "" : " [" + string.Join(" | ", n.Of.Take(4).Select(k => pieces[k].Name).ToArray()) + "]"));
            Say(75, Two.T("أجهز المعاينة", "Preparing the preview"));
            var solids = new List<Solid>();
            var kept = new HashSet<string>(keep);
            // what stays of the game car comes first, as it stands in the game car: the window lowers the engine
            // room itself (Bay.cs), by what the bonnets ask for and by the user's own change
            List<Bone> stockBones = Zft.Bones(stock.Res, stock.Drawable);
            BayPlan bay = Bay.Plan(stock.Parts.Select(gp => gp.Value), stockBones, pieces);
            var bayParts = new List<KeyValuePair<double, byte[]>>();
            int keptParts = 0;
            foreach (var gp in stock.Parts)
            {
                Part sp = gp.Value;
                if (sp.Count == 0 || !kept.Contains(gp.Key.Key)) continue;
                int[] tris = Bay.Machinery(sp, stockBones) ?? sp.Tris;
                double[] normals = Filler.StockNormals(sp) ?? Normals.OfFaces(sp.Points, sp.Tris);
                int[] bb = sp.BonesAny();
                byte[] kinds = bb == null || bay == null ? new byte[sp.Count] : bay.Kinds(sp, bb);
                double top = bay == null ? 0 : BayPlan.Top(sp, kinds);
                if (tris.Length == 0) continue;
                var map = new Dictionary<int, int>(); var P = new List<double>(); var N = new List<double>(); var K = new List<byte>(); var T = new List<int>();
                foreach (int v in tris)
                {
                    int to;
                    if (!map.TryGetValue(v, out to))
                    {
                        map[v] = to = map.Count;
                        for (int a = 0; a < 3; a++) { P.Add(sp.Points[v * 3 + a]); N.Add(normals[v * 3 + a]); }
                        K.Add(kinds[v]);
                    }
                    T.Add(to);
                }
                solids.Add(new Solid { Colour = Color.FromArgb(56, 56, 58), P = P.ToArray(), N = N.ToArray(), T = T.ToArray() });
                keptParts++;
                if (bay != null) bayParts.Add(new KeyValuePair<double, byte[]>(top, K.ToArray()));
            }
            // the whole game car as it is, for the window to show before the new body goes on it
            var whole = new List<Solid>();
            foreach (var gp in stock.Parts)
            {
                Part sp = gp.Value;
                if (sp.Count == 0 || sp.Tris == null || sp.Tris.Length == 0) continue;
                bool glass = roles.ContainsKey("glass") && roles["glass"] == gp.Key.Key;
                whole.Add(new Solid { Colour = glass ? Color.FromArgb(90, 150, 190, 220) : kept.Contains(gp.Key.Key) ? Color.FromArgb(120, 124, 138) : Color.FromArgb(176, 180, 194),
                    P = sp.Points, N = Filler.StockNormals(sp) ?? Normals.OfFaces(sp.Points, sp.Tris), T = sp.Tris });
            }
            string wholePath = Path.Combine(work, "stock.mesh");
            Solid.Save(wholePath, whole);
            string bayPath = Path.Combine(work, "bay.bin");
            if (bay != null) Bay.Save(bayPath, bay, bayParts); else if (File.Exists(bayPath)) File.Delete(bayPath);
            double wheel = car.WheelR > 0.2 ? car.WheelR : m.Radius * s > 0.2 && m.Radius * s < 0.7 ? m.Radius * s : 0.4;
            Note wheelNote = notes.FirstOrDefault(n => n.Tag == "wheels");
            Color rim = wheelNote == null || wheelNote.Level == Check.Good ? Color.FromArgb(168, 170, 178)
                : wheelNote.Level == Check.Bad ? Color.FromArgb(240, 84, 84) : Color.FromArgb(255, 186, 64);
            // (the model's own rim where it has one, as the car will wear it)
            var worn = ownRim == null ? null : RimMaker.Lighter(ownRim);
            foreach (var c in centres) solids.AddRange(worn == null ? Wheel(c, wheel, rim) : RimMaker.OnTyre(worn, ownRim.Share, c, wheel, wheelNote == null || wheelNote.Level == Check.Good ? Color.Empty : rim));
            // a driver where the game puts one: on the game car's seat, whatever the new body is
            Bone seatBone = Zft.Bones(stock.Res, stock.Drawable).FirstOrDefault(b => b.Name == "seat_dside_f");
            if (seatBone != null)
            {
                Note driver = notes.FirstOrDefault(n => n.Tag == "driver");
                Color skin = driver == null || driver.Level == Check.Good ? Color.FromArgb(226, 206, 172)
                    : driver.Level == Check.Bad ? Color.FromArgb(240, 84, 84) : Color.FromArgb(255, 186, 64);
                double[] at = places.ContainsKey("seat_dside_f") ? places["seat_dside_f"] : seatBone.Pos;
                solids.Add(Ball(new[] { at[0], at[1] + 0.02, at[2] + 0.63 }, new[] { 0.1, 0.11, 0.11 }, skin));         // head: its top 74 cm over the seat
                solids.Add(Ball(new[] { at[0], at[1] - 0.04, at[2] + 0.28 }, new[] { 0.19, 0.12, 0.27 }, skin));        // body
            }
            int modelFrom = solids.Count;                           // the new body's solids come last
            // what each piece is, for the window's part naming and for reading a model's make-up
            using (var pw = new StreamWriter(Path.Combine(work, "pieces.txt"), false, new UTF8Encoding(false)))
                foreach (var p in pieces)
                {
                    var pb = new Box3(); for (int i = 0; i + 2 < p.P.Length; i += 3) pb.Add(p.P[i], p.P[i + 1], p.P[i + 2]);
                    pw.WriteLine(string.Join("\t", new[] { p.Name, p.Material ?? "", p.Role, p.Rigid ?? "", p.Tris.ToString() }
                        .Concat(pb.Lo.Concat(pb.Hi).Select(v => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)))));
                }
            foreach (var p in pieces)
                solids.Add(new Solid { Colour = RoleColour.ContainsKey(p.Role) ? RoleColour[p.Role] : Color.FromArgb(77, 230, 77),
                    P = p.P, N = p.N ?? Normals.OfFaces(p.P, p.T), T = p.T,
                    // the window draws it with its own picture, and the painted pieces in the colour picked there
                    UV = p.UV == null || p.OnSheet || p.Image < 0 ? null : p.UV.Select(v => (float)v).ToArray(), Tex = p.Image,
                    Kind = p.Role == "paint" || p.Role == "paintdoor" ? Solid.Paint : p.Role == "glass" ? Solid.Glass
                        : p.Role == "lens" || p.Role == "lightinner" || p.Role == "emissive" ? Solid.Lamp : p.Role == "decal" ? Solid.Holes : (byte)0 });
            // the picture frames the bulk of the car: a thin aerial does not make it small
            double[] lo = new double[3], hi = new double[3];
            for (int a = 0; a < 3; a++)
            {
                var vals = new List<double>();
                foreach (var p in pieces)
                    for (int i = a; i < p.P.Length; i += 3 * Math.Max(1, p.Verts / 2000)) vals.Add(p.P[i]);
                vals.Sort();
                lo[a] = vals[(int)(vals.Count * 0.004)]; hi[a] = vals[(int)(vals.Count * 0.996)];
            }
            double ground = car.AxleZ - wheel;
            lo[2] = Math.Min(lo[2], ground);
            string viewPath = Path.Combine(work, "preview.mesh");
            Solid.Save(viewPath, solids);
            string hitPath = WriteHit(work, stock, pieces, car.FrontY, car.FrontY - car.Wb, stockAxles != null ? frontY : car.FrontY, stockAxles != null ? rearY : car.FrontY - car.Wb);
            Note sizeNote = notes.FirstOrDefault(n => n.Tag == "size");
            Say(100, Two.T("خلصت التجهيز", "Preparation finished"));
            Result(new Dictionary<string, object> { { "view", viewPath }, { "bay", bay != null ? bayPath : "" }, { "collide", hitPath }, { "stock", wholePath }, { "kept", keptParts }, { "lamps", LampGroups.ToArray() }, { "names", pieces.Select(p => p.Name ?? "").ToArray() }, { "tags", pieces.Select(p => TagOf(p)).ToArray() }, { "covers", pieces.Select(p => p.Role == "lens" ? 1 : 0).ToArray() }, { "model_from", modelFrom }, { "frame", new[] { lo, hi } }, { "ground", ground },
                { "box", new[] { car.Lo, car.Hi } }, { "size", sizeNote == null ? Check.Good : sizeNote.Level },
                { "check", Check.Report(notes, carName) }, { "checknew", SelfCheck.Report(own) }, { "faults", Enumerable.Range(0, pieces.Count).Where(k => pieces[k].Fault).ToArray() }, { "roles", roles }, { "keep", keep }, { "parts", partTris } });
        }

        static readonly Dictionary<string, string> RoleName = new Dictionary<string, string> {
            { "paint", Two.T("الهيكل", "The body") }, { "paintdoor", Two.T("الأبواب", "Doors") }, { "trim", Two.T("البلاستيك والإكسسوارات", "The trim and plastics") }, { "interior", Two.T("الداخلية", "The cabin") }, { "seats", Two.T("الكراسي", "The seats") },
            { "doorinner", Two.T("بطانة الأبواب", "The door cards") }, { "glass", Two.T("الزجاج", "The glass") }, { "lens", Two.T("الأنوار", "Lamps") }, { "lightinner", Two.T("الأنوار", "Lamps") }, { "emissive", Two.T("الأنوار", "Lamps") } };
        static readonly Dictionary<string, string> PanelName = new Dictionary<string, string> {
            { "door_dside_f", Two.T("باب السواق", "Driver door") }, { "door_pside_f", Two.T("باب الراكب", "Passenger door") }, { "door_dside_r", Two.T("الباب الخلفي جهة السواق", "rear door, driver side") },
            { "door_pside_r", Two.T("الباب الخلفي جهة الراكب", "rear door, passenger side") }, { "bonnet", Two.T("الكبوت", "Bonnet") }, { "boot", Two.T("الشنطة", "Boot") }, { "door", Two.T("الأبواب", "Doors") } };

        // What the check can tell only with the game car's file open: what the model's pieces are, how much of their
        // detail the car's parts hold, and whether its doors, bonnet and boot have a bone of the car to move on.
        static List<Note> Parts(CarModel model, List<Piece> pieces, Stock stock, Car car, Dictionary<string, int> load, Dictionary<string, int> budget, bool stretched, bool clamped)
        {
            var notes = new List<Note>();
            int paint = pieces.Where(p => p.Role == "paint" || p.Role == "paintdoor").Sum(p => p.Tris), glass = pieces.Where(p => p.Role == "glass").Sum(p => p.Tris);
            if (paint == 0)
                notes.Add(new Note { Level = Check.Bad, Tag = "paint", Cost = 1, Text = Two.T("ما عرفت قطع الصبغ من أسماء الملف: الموتر يطلع كله بلون البلاستيك وما ياخذ لون الكراج", "No painted pieces were known by the file's names: the whole model comes out plastic-coloured and does not take the garage's paint") });
            else if (glass == 0)
                notes.Add(new Note { Level = Check.Warn, Tag = "paint", Cost = 0.3, Text = Two.T("ما عرفت الزجاج من أسماء الملف: القزاز يطلع مو شفاف", "No glass was known by the file's names: the windows will not be see-through") });
            else notes.Add(new Note { Level = Check.Good, Tag = "paint" });
            // detail: the part that loses the most
            string worst = null; double least = 1;
            foreach (var kv in load)
            {
                if (kv.Value < 3000) continue;
                double r = Math.Min(1.0, (budget.ContainsKey(kv.Key) ? budget[kv.Key] : 20000) / (double)kv.Value);
                if (r < least) { least = r; worst = kv.Key; }
            }
            if (least >= 0.12) notes.Add(new Note { Level = Check.Good, Tag = "detail" });
            else
            {
                // a part cut to a small share is a fault only when little is left of it: a cabin of half a million
                // triangles cut to 45 thousand still looks whole
                int left = budget.ContainsKey(worst) ? budget[worst] : 20000;
                string role = pieces.Where(p => p.Part == worst).GroupBy(p => p.Role).OrderByDescending(g => g.Sum(p => p.Tris)).First().Key;
                string what = RoleName.ContainsKey(role) ? RoleName[role] : Two.T("قطع", "A part");
                string level = left >= 30000 ? Check.Info : least < 0.04 ? Check.Bad : Check.Warn;
                notes.Add(new Note { Level = level, Tag = "detail", Cost = level == Check.Info ? 0 : 0.3 - least,
                    Text = what + Two.T(" في الموتر ثقيلة (", " of the model is heavy (") + (load[worst] / 1000) + Two.T(" ألف مثلث): تتخفف إلى ", " thousand triangles): lightened to ") + (left / 1000) + Two.T(" ألف", " thousand")
                        + (level == Check.Info ? Two.T("، وما يبان إلا من قريب", ", visible only up close") : level == Check.Bad ? Two.T("، ويبان عليها", ", and it shows") : Two.T("، وممكن يبان عليها", ", and it may show")) });
            }
            // doors, bonnet and boot: a piece that has no bone of the car to move on stays shut
            var bones = Zft.Bones(stock.Res, stock.Drawable);
            var used = new HashSet<int>();
            foreach (var gp in stock.Parts)
            {
                int[] bb = gp.Value.BonesAny();
                if (bb != null) foreach (int k in bb) used.Add(k);
            }
            Func<string, bool> carried = name =>
            {
                int bone = bones.FindIndex(x => x.Name == name);
                if (bone < 0) return false;
                foreach (int u in used)
                    for (int x = u, hops = 0; x >= 0 && x < bones.Count && hops < 8; x = bones[x].Parent, hops++) if (x == bone) return true;
                return false;
            };
            var shut = new List<string>(); bool front = false;
            foreach (var p in pieces)
            {
                if (string.IsNullOrEmpty(p.Rigid)) continue;
                string name = p.Rigid.StartsWith("bone:") ? p.Rigid.Substring(5) : p.Rigid;
                bool ok = p.Rigid.StartsWith("bone:") ? carried(name) || (Fitting.Window.IsMatch(name) && carried(Fitting.DoorOf(name)))
                    : name == "door" ? bones.Any(x => Regex.IsMatch(x.Name, @"^door_[dp]side_[fr]$") && carried(x.Name)) : carried(name) || carried(name + "_mesh");
                if (ok) continue;
                p.Fault = true;
                if (name == "door" || name.EndsWith("side_f")) front = true;
                string label = PanelName.ContainsKey(name) ? PanelName[name] : name;
                if (!shut.Contains(label)) shut.Add(label);
            }
            // a front door that stays shut is a fault; a rear door, the bonnet or the boot only worth saying
            if (shut.Count > 0)
                notes.Add(new Note { Level = front ? Check.Warn : Check.Info, Tag = "moving", Cost = 0.2 * shut.Count,
                    Text = Two.T("تبقى مسكّرة لأن ما لها مكان في ", "Stay shut, as they have no place in ") + car.Name + Two.T(" (الأحمر في الصورة): ", " (red in the picture): ") + string.Join(Two.T("، ", ", "), shut.ToArray()) });
            else notes.Add(new Note { Level = Check.Good, Tag = "moving" });
            if (clamped)
                notes.Add(new Note { Level = Check.Warn, Tag = "wheels", Cost = 0.3, Text = Two.T("عرض عجلات الموتر برا اللي تتحمله اللعبة: العجلات ما تجي في مكانها بالضبط", "The model's track is beyond what the game allows: the wheels will not sit exactly in place") });
            if (stretched)
                notes.Add(new Note { Level = Check.Warn, Tag = "size", Cost = 0.3, Text = Two.T("عجلات ", "The wheels of ") + car.Name + Two.T(" ما تنتقل: الموتر انمط على مقاسها بدل مقاسه الحقيقي", " cannot be moved: the model was stretched to them instead of keeping its real size") });
            if (!model.FrontKnown)
                notes.Add(new Note { Level = Check.Info, Tag = "front", Text = Two.T("الملف ما يقول وين قدام الموتر: إذا طلع مقلوب في الصورة اضغط «اقلب»", "The file does not say which end is the front: if it is backwards in the picture, press Turn round") });
            return notes;
        }

        // A rounded lump: the driver's head, the driver's body.
        static Solid Ball(double[] c, double[] r, Color colour)
        {
            const int rings = 10, around = 16;
            var P = new List<double>(); var N = new List<double>(); var T = new List<int>();
            for (int i = 0; i <= rings; i++)
                for (int j = 0; j < around; j++)
                {
                    double a = Math.PI * i / rings, b = 2 * Math.PI * j / around;
                    double x = Math.Sin(a) * Math.Cos(b), y = Math.Sin(a) * Math.Sin(b), z = Math.Cos(a);
                    P.Add(c[0] + r[0] * x); P.Add(c[1] + r[1] * y); P.Add(c[2] + r[2] * z);
                    N.Add(x); N.Add(y); N.Add(z);
                }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < around; j++)
                {
                    int a0 = i * around + j, a1 = i * around + (j + 1) % around, b0 = a0 + around, b1 = a1 + around;
                    T.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                }
            return new Solid { Colour = colour, P = P.ToArray(), N = N.ToArray(), T = T.ToArray() };
        }

        // A plain wheel, for the preview.
        static List<Solid> Wheel(double[] c, double radius, Color rim)
        {
            const int n = 32;
            var res = new List<Solid>();
            double half = radius * 0.32;
            foreach (double r in new[] { radius, radius * 0.62, radius * 0.16 })
            {
                var P = new List<double>(); var T = new List<int>();
                for (int i = 0; i < n; i++)
                    foreach (double dx in new[] { -half, half })
                    {
                        P.Add(c[0] + dx); P.Add(c[1] + r * Math.Cos(i * 2 * Math.PI / n)); P.Add(c[2] + r * Math.Sin(i * 2 * Math.PI / n));
                    }
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    T.AddRange(new[] { i * 2, j * 2, i * 2 + 1, j * 2, j * 2 + 1, i * 2 + 1 });
                    if (i > 0 && i < n - 1) { T.AddRange(new[] { 0, i * 2, j * 2 }); T.AddRange(new[] { 1, j * 2 + 1, i * 2 + 1 }); }
                }
                res.Add(new Solid { Colour = r == radius ? Color.FromArgb(29, 29, 31) : r > radius * 0.5 ? rim : Color.FromArgb(38, 38, 40), P = P.ToArray(), T = T.ToArray() });
                half *= 1.03;
            }
            return res;
        }

        // The fitted pieces, kept between the two steps.
        // A model that is not from a game does not say which lamp each of its lamp pieces is. Told here by where the
        // piece is on the car and by its colour, and written as the start of its name, the way a GTA V model's
        // bone is (Lamps.cs): at the front amber is an indicator and the rest the headlight; at the back red is the
        // tail and brake lamp, amber an indicator and the rest the reversing lamp. A piece that holds the lamps of
        // both sides is cut in two along the car's middle. A lamp on the side (a mirror's indicator) is left as it is.
        // The indicator in a mirror (or on a front door's skin): it opens with the door, so the search round the body leaves it
        // out. Told by place and shape, whatever its name: what glows there, or, where the model's names say nothing, the small
        // piece under a small clear cover that does not look back (the mirror's own glass does).
        static void MirrorLamps(List<Piece> pieces, CarModel model, Dictionary<string, int> count, bool quiet)
        {
            double most = 0; foreach (var p in pieces) if (p.Role != "wheel" && p.Role != "drop") for (int i = 0; i < p.P.Length; i += 3) most = Math.Max(most, Math.Abs(p.P[i]));
            double yLo = 1e9, yHi = -1e9; foreach (var p in pieces) if (p.Role == "paint" || p.Role == "paintdoor") for (int i = 1; i < p.P.Length; i += 3) { yLo = Math.Min(yLo, p.P[i]); yHi = Math.Max(yHi, p.P[i]); }
            double yMid = (yLo + yHi) / 2, yLen = yHi - yLo;            // (the pieces may not be on their doors yet: the front half between the axles)
            Func<Piece, Box3> box = p => { var b = new Box3(); for (int i = 0; i < p.Verts; i++) b.Add(p.P[i * 3], p.P[i * 3 + 1], p.P[i * 3 + 2]); return b; };
            Func<Piece, double[]> faces = p =>
            {
                double x = 0, y = 0, z = 0, all = 0;
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    int a = p.T[t] * 3, b = p.T[t + 1] * 3, c = p.T[t + 2] * 3; double ux = p.P[b] - p.P[a], uy = p.P[b + 1] - p.P[a + 1], uz = p.P[b + 2] - p.P[a + 2], vx = p.P[c] - p.P[a], vy = p.P[c + 1] - p.P[a + 1], vz = p.P[c + 2] - p.P[a + 2];
                    double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; x += nx; y += ny; z += nz; all += Math.Sqrt(nx * nx + ny * ny + nz * nz);
                }
                return all > 0 ? new[] { x / all, y / all, z / all } : new double[3];
            };
            var near = pieces.Where(p => p.Verts > 0 && (p.Rigid == null || Regex.IsMatch(p.Rigid, "(door_[dp]side_f|mirror_[lr]|^door)$"))).Select(p => new { P = p, B = box(p) })
                .Where(o => Math.Abs(o.B.Lo[0] + o.B.Hi[0]) / 2 > 0.85 * most && (o.B.Lo[1] + o.B.Hi[1]) / 2 > yMid - 0.05 * yLen && (o.B.Lo[1] + o.B.Hi[1]) / 2 < yMid + 0.27 * yLen && Enumerable.Range(0, 3).All(k => o.B.Hi[k] - o.B.Lo[k] < 0.35)).ToList();
            var lamps = near.Where(o => Lamps.Glows(o.P) && o.P.Role != "lens").ToList();
            foreach (var cover in near.Where(o => o.P.Role == "glass" || o.P.Role == "lens").ToList())
            {
                double[] n = faces(cover.P); if (n[1] < -0.6 || n[2] < -0.7) continue;
                Func<Box3, bool> under = b => Enumerable.Range(0, 3).All(k => b.Lo[k] > cover.B.Lo[k] - 0.02 && b.Hi[k] < cover.B.Hi[k] + 0.02);
                var in_ = lamps.Where(o => under(o.B)).ToList();
                if (in_.Count == 0)
                {
                    in_ = near.Where(o => o.P != cover.P && (o.P.Role == "trim" || o.P.Role == "decal") && under(o.B)).ToList(); if (in_.Count == 0) continue;
                    foreach (var o in in_) o.P.Role = "lightinner"; lamps.AddRange(in_);
                }
                cover.P.Role = "lens"; cover.P.Name = "indicator_" + (cover.B.Lo[0] < 0 ? "l" : "r") + "f.@side.@cover." + cover.P.Name;
            }
            int made = 0;
            foreach (var o in lamps)
            {
                if (Lamps.Kind((o.P.Name ?? "").Split('.')[0]) != null && !(o.P.Name ?? "").StartsWith("indicator")) continue;
                double[] c; if (!(o.P.Name ?? "").StartsWith("indicator") && model.LookOf(o.P, out c) && c[0] > 0.3 && c[0] > 2.2 * c[1] && c[0] > 2.2 * c[2]) continue;
                if (faces(o.P)[2] < -0.7) continue;                          // (a lamp for the ground under the door)
                string bone = "indicator_" + (o.B.Lo[0] < 0 ? "l" : "r") + "f"; if (!(o.P.Name ?? "").Contains(".@side.")) o.P.Name = bone + ".@side." + o.P.Name; made++;
                int k; count.TryGetValue(bone + " (mirror)", out k); count[bone + " (mirror)"] = k + 1;
            }
            if (made > 0 && !quiet) Console.Error.WriteLine("indicators in the mirrors: " + made);
        }

        static void NameLamps(List<Piece> pieces, CarModel model, bool quiet, bool named = false)
        {
            double y0 = double.MaxValue, y1 = double.MinValue;
            foreach (var p in pieces) for (int i = 0; i < p.Verts; i++) { y0 = Math.Min(y0, p.P[i * 3 + 1]); y1 = Math.Max(y1, p.P[i * 3 + 1]); }
            if (!(y1 > y0)) return;
            double mid = (y0 + y1) / 2, len = y1 - y0;
            var made = new List<Piece>(); var count = new Dictionary<string, int>();
            LampGroups.Clear();
            // (a lamp's word ends at a dot everywhere here; an object its maker named the word alone had none, and was no lamp to half of this)
            if (!named) foreach (Piece p in pieces.Where(q => Lamps.Glows(q) && (q.Name ?? "").IndexOf('.') < 0 && LampWords.Word.IsMatch(q.Name ?? ""))) p.Name += ".";
            if (!named) LampWords.OnlyCovers(pieces, Clusters, quiet);
            LampWords.Dishes(pieces, mid, len, Clusters, quiet);
            // An indicator its maker hung on the head or tail lamp's bone tells itself by its picture's name; it is one only
            // when that corner has no indicator of its own (on the wing or door mirror does not count).
            foreach (string side in new[] { "l", "r" }) foreach (string end in new[] { "f", "r" })
            {
                string lamp = (end == "f" ? "headlight_" : "taillight_") + side, own = "indicator_" + side + end;
                if (pieces.Any(p => (p.Name ?? "").StartsWith(own) && !(p.Name ?? "").Contains("@side") && Lamps.Glows(p))) continue;
                foreach (Piece p in pieces.Where(q => (q.Name ?? "").StartsWith(lamp) && Lamps.Glows(q) && Regex.IsMatch(q.Texture ?? "", "indic|blink|turn_?(sig|light|lamp)", RegexOptions.IgnoreCase)).ToList()) p.Name = own + p.Name.Substring(lamp.Length);
            }
            LampWords.Tidy(pieces, model, mid, len, Clusters, quiet);
            // A lamp's coloured glass (red over a tail lamp, amber over an indicator) is what gives the lamp its
            // colour; the model's see-through material has next to none of its own. It becomes the lamp's face, in
            // a lamp's red or amber, and glows as that lamp.
            var glassGone = new HashSet<Piece>();
            if (model.Textures != null && !named)
                foreach (var p in pieces.Where(q => q.Role == "glass" && q.Verts > 0 && q.Rigid == null))
                {
                    double[] c;
                    if (!model.Textures.TryGetValue(p.Texture ?? "", out c)) continue;
                    bool redGlass = c[0] > 0.04 && c[0] > 3 * c[1] && c[0] > 3 * c[2];
                    bool amberGlass = !redGlass && c[0] > 0.3 && c[1] > 0.25 * c[0] && c[1] < 0.8 * c[0] && c[2] < 0.45 * c[1];
                    if (!redGlass && !amberGlass) continue;
                    var bx = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                    for (int i = 0; i < p.Verts; i++) for (int a = 0; a < 3; a++) { bx[a] = Math.Min(bx[a], p.P[i * 3 + a]); bx[3 + a] = Math.Max(bx[3 + a], p.P[i * 3 + a]); }
                    if (bx[4] - bx[1] > 0.9 || bx[5] - bx[2] > 0.9) continue;      // a tinted window, not a lamp's glass
                    // A model that has the lamp's own glowing inside (bulbs, LED rows) under this glass shows that: seen
                    // in the game at night, the flat coloured face over it hid them and glowed as a dim red blur, while
                    // lamps without such a face (third brake lamp, reversing lamps) glowed as the model's own dots.
                    bool under = false;
                    foreach (var q in pieces)
                    {
                        if (q == p || q.Role != "lightinner" || q.Verts < 3 || (q.Texture ?? "").StartsWith("colour ")) continue;
                        double[] m = { 0, 0, 0 };
                        for (int i = 0; i < q.Verts; i++) for (int a = 0; a < 3; a++) m[a] += q.P[i * 3 + a] / q.Verts;
                        if (m[0] > bx[0] - 0.03 && m[0] < bx[3] + 0.03 && m[1] > bx[1] - 0.03 && m[1] < bx[4] + 0.03 && m[2] > bx[2] - 0.03 && m[2] < bx[5] + 0.03) { under = true; break; }
                    }
                    if (under) glassGone.Add(p);
                    // (what glows is this colour: a dark red glowed dim, as a sticker under the glass)
                    string look = redGlass ? "colour 1.000 0.030 0.020" : "colour 1.000 0.500 0.050";
                    model.Textures[look] = redGlass ? new[] { 1.0, 0.03, 0.02, 0 } : new[] { 1.0, 0.50, 0.05, 0 };
                    p.Role = "lightinner"; p.Texture = look;
                }
            // the height of the lamps proper at each end: lamps well under it (in the bumper: fog lamps, reflectors) are
            // not the head or tail lamps, and would drag the place the light starts from down to the bumper
            var zMain = new Dictionary<bool, double>();
            foreach (bool atFront in new[] { true, false })
            {
                var zs = new List<KeyValuePair<double, int>>();
                foreach (var q in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && q.Rigid == null))
                {
                    double qy = 0, qz = 0;
                    for (int i = 0; i < q.Verts; i++) { qy += q.P[i * 3 + 1]; qz += q.P[i * 3 + 2]; }
                    qy /= q.Verts; qz /= q.Verts;
                    if (atFront ? qy > mid + 0.22 * len : qy < mid - 0.22 * len) zs.Add(new KeyValuePair<double, int>(qz, q.Tris));
                }
                if (zs.Count == 0) continue;
                zs.Sort((a, b) => a.Key.CompareTo(b.Key));
                int half = zs.Sum(z => z.Value) / 2, run = 0;
                foreach (var z in zs) { run += z.Value; if (run >= half) { zMain[atFront] = z.Key; break; } }
            }
            // The red glass at the back, as seen from behind and from each side (cells of 3 cm): a lamp's white or
            // clear inside that sits under it is the tail and brake lamp, not the reversing lamp.
            var redBoxes = new List<Box3>();
            foreach (var q in pieces.Where(x => x.Verts > 0 && x.Rigid == null && (Lamps.Glows(x) || x.Role == "lens" || x.Role == "glass")))
            {
                double[] c;
                if (!model.LookOf(q, out c)) continue;
                if (!(c[0] > 0.04 && c[0] > 2.2 * c[1] && c[0] > 2.2 * c[2])) continue;
                var b = new Box3();
                for (int i = 0; i < q.Verts; i++) b.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
                if (b.Hi[1] < mid - 0.22 * len && b.Hi[2] - b.Lo[2] < 0.9) redBoxes.Add(b);
            }
            Func<Piece, bool> underRed = h =>
            {
                var b = new Box3();
                for (int i = 0; i < h.Verts; i++) b.Add(h.P[i * 3], h.P[i * 3 + 1], h.P[i * 3 + 2]);
                double cx = (b.Lo[0] + b.Hi[0]) / 2, cy = (b.Lo[1] + b.Hi[1]) / 2, cz = (b.Lo[2] + b.Hi[2]) / 2;
                foreach (Box3 r in redBoxes)
                {
                    if (cz < r.Lo[2] + 0.01 || cz > r.Hi[2] - 0.01) continue;
                    // behind the glass's rear face, or inside its side face
                    if (cx > r.Lo[0] + 0.01 && cx < r.Hi[0] - 0.01 && r.Lo[1] <= cy + 0.02 && r.Lo[1] >= cy - 0.2) return true;
                    if (cy > r.Lo[1] + 0.01 && cy < r.Hi[1] - 0.01 && Math.Max(Math.Abs(r.Lo[0]), Math.Abs(r.Hi[0])) >= Math.Abs(cx) - 0.02
                        && Math.Max(Math.Abs(r.Lo[0]), Math.Abs(r.Hi[0])) <= Math.Abs(cx) + 0.2 && (r.Lo[0] + r.Hi[0]) * cx > 0) return true;
                }
                return false;
            };
            MirrorLamps(pieces, model, count, quiet);
            // One piece may hold lamps all round the car (side repeaters with rear reflectors, in a piece hung on the
            // body): judged as one, by its middle, it was no lamp at all. Such a piece is taken apart into its
            // separate lamps first, each then told by its own place and colour.
            foreach (var p in pieces.Where(q => Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0 && q.Rigid == null).ToList())
            {
                string nb = p.Name ?? ""; int db = nb.IndexOf('.'); if (db >= 0) nb = nb.Substring(0, db);
                bool known = Lamps.Kind(nb) != null;
                double spanLo = 1e9, spanHi = -1e9;
                for (int i = 0; i < p.Verts; i++) { spanLo = Math.Min(spanLo, p.P[i * 3 + 1]); spanHi = Math.Max(spanHi, p.P[i * 3 + 1]); }
                if (known && Math.Abs((spanLo + spanHi) / 2 - mid) <= 0.27 * len && spanHi - spanLo < 0.9 && nb.StartsWith("indicator") && !nb.StartsWith("brakelight") && !(p.Name ?? "").Contains(".@side."))
                    p.Name = nb + ".@side." + (p.Name ?? "").Substring(Math.Min((p.Name ?? "").Length, nb.Length + 1));
                if (spanHi - spanLo < 0.9) continue;
                var parts2 = Clusters(p, 0.12);
                if (parts2.Count < 2) continue;
                // (a named lamp keeps its name; its part on the car's side is the side repeater)
                if (known)
                    foreach (var c2 in parts2)
                    {
                        double cy2 = 0; for (int i = 0; i < c2.Verts; i++) cy2 += c2.P[i * 3 + 1] / c2.Verts;
                        if (Math.Abs(cy2 - mid) <= 0.27 * len && !(c2.Name ?? "").Contains(".@side.")) c2.Name = nb + ".@side." + (c2.Name ?? "").Substring(Math.Min((c2.Name ?? "").Length, nb.Length + 1));
                    }
                pieces.Remove(p); pieces.AddRange(parts2);
                if (!quiet) Console.Error.WriteLine("lamp piece round the car taken apart: " + p.Name + " into " + parts2.Count);
            }
            foreach (var p in pieces.Where(q => Lamps.Glows(q) && q.Verts > 0 && q.Rigid == null).ToList())
            {
                string n0 = p.Name ?? ""; int dot = n0.IndexOf('.'); if (dot >= 0) n0 = n0.Substring(0, dot);
                // (the file itself says; but a model may hang its third brake lamp on a tail lamp's bone, and the
                // tail lamp's own bone was then put between the two: its light started from the middle of the boot)
                bool stopNamed = n0.StartsWith("taillight") || n0.StartsWith("brakelight_l") || n0.StartsWith("brakelight_r");
                if (Lamps.Kind(n0) != null && !stopNamed) continue;
                double xl = double.MaxValue, xh = double.MinValue;
                for (int i = 0; i < p.Verts; i++) { xl = Math.Min(xl, p.P[i * 3]); xh = Math.Max(xh, p.P[i * 3]); }
                // the third brake lamp: one lamp across the car's middle, high over the tail lamps
                {
                    double my = 0, mz = 0; double[] mc;
                    for (int i = 0; i < p.Verts; i++) { my += p.P[i * 3 + 1]; mz += p.P[i * 3 + 2]; }
                    my /= p.Verts; mz /= p.Verts;
                    if (!model.LookOf(p, out mc)) mc = new[] { 1.0, 1.0, 1.0 };
                    bool mAmber = mc[0] > 0.5 && mc[1] > 0.25 * mc[0] && mc[1] < 0.8 * mc[0] && mc[2] < 0.45 * mc[1] && !(mc[0] > 2.2 * mc[1]);
                    string mkey = (p.Material ?? "") + "@rm";
                    if (xl < 0.03 && xh > -0.03 && xh - xl < 0.9 && Math.Abs(xl + xh) < 0.2 && my < mid - 0.22 * len && !mAmber
                        && zMain.ContainsKey(false) && mz > zMain[false] + 0.25 && !LampAs.ContainsKey(mkey))
                    {
                        LampGroups.Add(new Dictionary<string, object> { { "key", mkey }, { "material", p.Material ?? "" }, { "end", "rm" }, { "auto", "stop" }, { "kind", "stop" }, { "tris", p.Tris } });
                        p.Name = "brakelight_m." + (p.Name ?? "");
                        int km; count.TryGetValue("brakelight_m", out km); count["brakelight_m"] = km + 1;
                        continue;
                    }
                }
                if (Lamps.Kind(n0) != null) continue;
                var halves = new List<Piece>();
                if (xl < -0.25 && xh > 0.25)
                {
                    Piece a = Half(p, true), b = Half(p, false);
                    if (a != null) halves.Add(a);
                    if (b != null) halves.Add(b);
                    pieces.Remove(p);
                    made.AddRange(halves);
                }
                else halves.Add(p);
                foreach (var h in halves)
                {
                    double cx = 0, cy = 0, cz = 0;
                    for (int i = 0; i < h.Verts; i++) { cx += h.P[i * 3]; cy += h.P[i * 3 + 1]; cz += h.P[i * 3 + 2]; }
                    cx /= h.Verts; cy /= h.Verts; cz /= h.Verts;
                    bool front = cy > mid + 0.22 * len, rear = cy < mid - 0.22 * len;
                    bool low = (front || rear) && zMain.ContainsKey(front) && cz < zMain[front] - 0.25;
                    double[] c;
                    if (!model.LookOf(h, out c)) c = new[] { 1.0, 1.0, 1.0 };
                    bool red = c[0] > 0.3 && c[0] > 2.2 * c[1] && c[0] > 2.2 * c[2];
                    bool amber = !red && c[0] > 0.5 && c[1] > 0.25 * c[0] && c[1] < 0.8 * c[0] && c[2] < 0.45 * c[1];
                    bool covered = rear && !low && !red && !amber && underRed(h);
                    string end = (front ? "f" : rear ? "r" : "m") + (low ? "l" : covered ? "c" : ""), key = (h.Material ?? "") + "@" + end;
                    string side = cx < 0 ? "l" : "r";
                    // (an amber lamp on the side between the axles is the side's indicator repeater)
                    bool sideAmber = !front && !rear && amber;
                    string auto = low ? (amber ? "ind" : "none") : front ? (amber ? "ind" : "head") : rear ? (red || covered || !amber && Regex.IsMatch(h.Name ?? "", @"(^|[^a-z])(brake|stop|farmal|framil)([^a-z]|$)", RegexOptions.IgnoreCase) ? "stop" : amber ? "ind" : "rev") : sideAmber ? "ind" : "none", kind;
                    if (!LampAs.TryGetValue(key, out kind) || !new[] { "head", "stop", "rev", "ind", "none" }.Contains(kind)) kind = auto;
                    var grp = LampGroups.FirstOrDefault(x => (string)x["key"] == key);
                    if (grp == null) LampGroups.Add(grp = new Dictionary<string, object> { { "key", key }, { "material", h.Material ?? "" }, { "end", end }, { "auto", auto }, { "kind", kind }, { "tris", 0 } });
                    grp["tris"] = (int)grp["tris"] + h.Tris;
                    if (kind == "none" && low && front && !LampAs.ContainsKey(key))
                    {
                        h.Name = "foglight_" + side + "f." + (h.Name ?? ""); int kf; count.TryGetValue("foglight_" + side + "f", out kf); count["foglight_" + side + "f"] = kf + 1;
                        continue;
                    }
                    if (kind == "none")
                    {
                        // (not a lamp after all: drawn as the rest of the car is, with its own colour)
                        if (auto != "none" && h.Role != "lens") h.Role = "trim";
                        continue;
                    }
                    string bone = kind == "head" ? "headlight_" + side : kind == "stop" ? "taillight_" + side : kind == "rev" ? "reversinglight_" + side
                                : "indicator_" + side + (rear ? "r" : "f");
                    h.Name = bone + (sideAmber ? ".@side." : ".") + (h.Name ?? "");
                    int k; count.TryGetValue(bone, out k); count[bone] = k + 1;
                    // A game car's tail lamp is a bright reflector under red glass: the glass is what makes it red by
                    // day, and the reflector's glow shows red through it. The model's red face is laid twice the same
                    // way: once as the reflector that glows, once a hair over it as the lamp's red glass.
                    if (kind == "stop" && h.Role == "lightinner" && (red || (h.Texture ?? "").StartsWith("colour 1.000 0.030")))
                    {
                        Piece glassOver = Pick(h, cx0 => true);
                        if (glassOver != null)
                        {
                            glassOver.Role = "lens";
                            if (glassOver.N != null) for (int i = 0; i < glassOver.P.Length; i++) glassOver.P[i] += glassOver.N[i] * 0.004;
                            made.Add(glassOver);
                            // (over the model's own bulbs the glass alone: its flat face would hide them)
                            if (glassGone.Contains(p)) { if (!pieces.Remove(h)) made.Remove(h); Console.Error.WriteLine("lamp glass over the model's own lamp: glass only, " + h.Name); }
                        }
                    }
                }
            }
            pieces.AddRange(made);
            // A model with no amber lamps of its own flashes with the outer end of its head and tail lamps, as many
            // cars do: without it the game's indicators would flash where the game car's lamps were, inside this body.
            foreach (bool atFront in new[] { true, false })
            {
                string end = atFront ? "f" : "r", key = "@edge@" + end, kind;
                // (one that can be seen: a sliver in the lamp's corner is not enough)
                Func<Piece, bool> seen = q => { var b = new Box3(); for (int i = 0; i < q.Verts; i++) b.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]); return Math.Max(b.Hi[0] - b.Lo[0], b.Hi[2] - b.Lo[2]) >= 0.035; };
                bool has = pieces.Any(q => Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0 && seen(q) && (q.Name ?? "").StartsWith("indicator_") && !(q.Name ?? "").Contains(".@side.") && (q.Name ?? "").Substring(0, Math.Max(0, (q.Name ?? "").IndexOf('.'))).EndsWith(end));
                string main = atFront ? "headlight_" : "taillight_";
                var mine = pieces.Where(q => Lamps.Glows(q) && q.Rigid == null && (q.Name ?? "").StartsWith(main) && q.Verts > 0).ToList();
                if (has || mine.Count == 0) continue;
                if (!LampAs.TryGetValue(key, out kind) || (kind != "ind" && kind != "none")) kind = "ind";
                LampGroups.Add(new Dictionary<string, object> { { "key", key }, { "material", Two.T("طرف اللمبة", "lamp edge") }, { "end", end }, { "auto", "ind" }, { "kind", kind }, { "tris", 1000000 } });
                if (kind != "ind") continue;
                foreach (string side in new[] { "l", "r" })
                {
                    string from = main; double share = 0.3;
                    var lamp = mine.Where(q => q.Role != "lens" && (q.Name ?? "").StartsWith(main + side + ".")).ToList();
                    double a = double.MaxValue, b = 0;
                    // (at the back the white lamp flashes when it is long enough to be both: its outer half is the
                    // indicator, the inner the reversing lamp, and the red lamp stays whole for the tail and the brake)
                    if (!atFront)
                    {
                        var white = pieces.Where(q => Lamps.Glows(q) && q.Role != "lens" && q.Verts > 0 && (q.Name ?? "").StartsWith("reversinglight_" + side + ".")).ToList();
                        foreach (var q in white) for (int i = 0; i < q.Verts; i++) { a = Math.Min(a, Math.Abs(q.P[i * 3])); b = Math.Max(b, Math.Abs(q.P[i * 3])); }
                        if (white.Count > 0 && b - a >= 0.2) { lamp = white; from = "reversinglight_"; share = 0.5; }
                        a = double.MaxValue; b = 0;
                    }
                    if (lamp.Count == 0) continue;
                    foreach (var q in lamp) for (int i = 0; i < q.Verts; i++) { a = Math.Min(a, Math.Abs(q.P[i * 3])); b = Math.Max(b, Math.Abs(q.P[i * 3])); }
                    if (b - a < 0.12) continue;
                    double edge = b - share * (b - a);
                    // (a lamp drawn in two, one half on the boot lid and one on the wing, is parted where its glasses meet)
                    var covers = atFront ? new List<Piece>() : pieces.Where(q => q.Role == "lens" && q.Verts > 0 && (q.Name ?? "").StartsWith(from + side + ".")).ToList(); double seam = -1;
                    foreach (Piece q in covers) { double near = 1e9; for (int i = 0; i < q.Verts; i++) near = Math.Min(near, Math.Abs(q.P[i * 3])); if (near > a + 0.25 * (b - a) && near < b - 0.15 * (b - a) && (seam < 0 || Math.Abs(near - edge) < Math.Abs(seam - edge))) seam = near; }
                    if (seam > 0)
                    {
                        edge = seam;
                        foreach (Piece q in covers) { double m = 0; for (int i = 0; i < q.Verts; i++) m += Math.Abs(q.P[i * 3]) / q.Verts; if (m > seam) q.Name = "indicator_" + side + end + ".@cover." + (q.Name ?? "").Substring(from.Length + 2).Replace("@cover.", ""); }
                    }
                    string bone = "indicator_" + side + end;
                    foreach (var q in lamp)
                    {
                        Piece outer = Pick(q, cx0 => Math.Abs(cx0) >= edge), inner = Pick(q, cx0 => Math.Abs(cx0) < edge);
                        if (outer == null) continue;
                        outer.Name = bone + (q.Name ?? "").Substring(from.Length + 1);
                        pieces.Remove(q); pieces.Add(outer);
                        if (inner != null) pieces.Add(inner);
                        int k; count.TryGetValue(bone, out k); count[bone] = k + 1;
                    }
                }
            }
            if (!quiet && count.Count > 0) Console.Error.WriteLine("lamps told by place: " + string.Join(", ", count.OrderBy(kv => kv.Key).Select(kv => kv.Key + " " + kv.Value)));
        }

        // The triangles of a piece on one side of the car's middle, as a piece of their own (null when there are none).
        static Piece Half(Piece p, bool left) { return Pick(p, cx => (cx < 0) == left); }

        // The triangles of a piece whose middle (its place across the car) passes the test, as a piece of their own.
        // A piece taken apart into the groups of its triangles that stand more than `gap` from each other.
        static List<Piece> Clusters(Piece p, double gap)
        {
            int nt = p.T.Length / 3;
            var up = new int[nt]; for (int i = 0; i < nt; i++) up[i] = i;
            Func<int, int> root = null;
            root = i => { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; };
            // triangles whose centres fall in the same or neighbouring cells of a grid `gap` wide are one group
            var cell = new Dictionary<long, int>();
            Func<int, int, int, long> key = (x, y, z) => ((long)(x + 100000) << 42) | ((long)(y + 100000) << 21) | (long)(z + 100000);
            var at = new int[nt * 3];
            for (int t = 0; t < nt; t++)
                for (int a = 0; a < 3; a++)
                    at[t * 3 + a] = (int)Math.Floor((p.P[p.T[t * 3] * 3 + a] + p.P[p.T[t * 3 + 1] * 3 + a] + p.P[p.T[t * 3 + 2] * 3 + a]) / 3 / gap);
            for (int t = 0; t < nt; t++)
            {
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                {
                    int o;
                    if (cell.TryGetValue(key(at[t * 3] + dx, at[t * 3 + 1] + dy, at[t * 3 + 2] + dz), out o)) { int a = root(o), b = root(t); if (a != b) up[b] = a; }
                }
                long k = key(at[t * 3], at[t * 3 + 1], at[t * 3 + 2]);
                if (!cell.ContainsKey(k)) cell[k] = t;
            }
            var groups = new Dictionary<int, List<int>>();
            for (int t = 0; t < nt; t++) { int r = root(t); List<int> l; if (!groups.TryGetValue(r, out l)) groups[r] = l = new List<int>(); l.Add(t); }
            var res = new List<Piece>();
            foreach (var g in groups.Values)
            {
                var map = new Dictionary<int, int>(); var P = new List<double>(); var N = p.N != null ? new List<double>() : null;
                var UV = p.UV != null ? new List<double>() : null; var T = new List<int>();
                foreach (int t in g)
                    for (int c = 0; c < 3; c++)
                    {
                        int v = p.T[t * 3 + c], ni;
                        if (!map.TryGetValue(v, out ni))
                        {
                            ni = map.Count; map[v] = ni;
                            P.Add(p.P[v * 3]); P.Add(p.P[v * 3 + 1]); P.Add(p.P[v * 3 + 2]);
                            if (N != null) { N.Add(p.N[v * 3]); N.Add(p.N[v * 3 + 1]); N.Add(p.N[v * 3 + 2]); }
                            if (UV != null) { UV.Add(p.UV[v * 2]); UV.Add(p.UV[v * 2 + 1]); }
                        }
                        T.Add(ni);
                    }
                res.Add(new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, Role = p.Role, Rigid = p.Rigid, Part = p.Part, Image = p.Image,
                                    OnSheet = p.OnSheet, P = P.ToArray(), N = N != null ? N.ToArray() : null, UV = UV != null ? UV.ToArray() : null, T = T.ToArray() });
            }
            return res;
        }

        public static Piece PickX(Piece p, Func<double, bool> take) { return Pick(p, take); }
        static Piece Pick(Piece p, Func<double, bool> take)
        {
            var map = new Dictionary<int, int>(); var T = new List<int>();
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                double cx = (p.P[p.T[t] * 3] + p.P[p.T[t + 1] * 3] + p.P[p.T[t + 2] * 3]) / 3;
                if (!take(cx)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = p.T[t + k], ni;
                    if (!map.TryGetValue(v, out ni)) { ni = map.Count; map[v] = ni; }
                    T.Add(ni);
                }
            }
            if (T.Count == 0) return null;
            var h = new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, Role = p.Role, Rigid = p.Rigid, Image = p.Image, OnSheet = p.OnSheet,
                                P = new double[map.Count * 3], N = p.N == null ? null : new double[map.Count * 3], UV = p.UV == null ? null : new double[map.Count * 2], T = T.ToArray() };
            foreach (var kv in map)
            {
                Array.Copy(p.P, kv.Key * 3, h.P, kv.Value * 3, 3);
                if (p.N != null) Array.Copy(p.N, kv.Key * 3, h.N, kv.Value * 3, 3);
                if (p.UV != null) Array.Copy(p.UV, kv.Key * 2, h.UV, kv.Value * 2, 2);
            }
            return h;
        }

        // ---- The model's own pictures ----------------------------------------------------------------------------
        // The roles drawn with the model's own pictures: all but the paint (it takes the garage's colour), the glass
        // and the lights (they keep the game's own materials).
        static readonly HashSet<string> PicturedRoles = new HashSet<string> { "trim", "interior", "seats", "doorinner", "emissive" };
        // The game car's lamp part is drawn with the model's pictures too (set when the model is fitted): its lamp
        // faces then show the model's lamps and light up by the game's own lamp material.
        static bool LampSheet;
        static class Pictured { public static bool Contains(string role) { return (PicturedRoles.Contains(role) && !(Upholstered && Leather.Contains(role))) || (LampSheet && role == "lightinner"); } }

        static void RearCovers(CarModel model, List<Piece> pieces, double middle, bool quiet)
        {
                // One sheet of glass often covers a whole rear lamp: red, amber and clear together. Taken as the clear glass of the
                // reversing lamp it shone white over the red (seen in the game). Each triangle takes the glass of the lamp behind it.
                foreach (var p in pieces.Where(q => q.Role == "lens" && q.Rigid == null && (q.Name ?? "").StartsWith("reversinglight_") && q.Name.Contains(".@cover.")).ToList())
                {
                    string side = p.Name.Substring(15, 1); double sign = side == "l" ? -1 : 1;
                    var spots = new List<KeyValuePair<string, double[]>>(); bool dim = false;       // (a bright red lamp shows through the clear glass as it is)
                    foreach (var q in pieces.Where(x => (x.Role == "lightinner" || x.Role == "emissive") && x.Verts > 0 && Lamps.BoneOf(x) != null))
                    {
                        string kind = Lamps.Kind(Lamps.BoneOf(q)); double[] lk;
                        if (kind != "stop" && kind != "ind" && kind != "rev") continue;
                        if (model.LookOf(q, out lk) && Math.Max(lk[0], Math.Max(lk[1], lk[2])) >= 0.16)
                            kind = lk[0] > 2.2 * lk[1] && lk[0] > 1.7 * lk[2] ? "stop" : lk[0] > 1.7 * lk[2] && lk[1] > 1.2 * lk[2] ? "ind" : kind == "stop" ? "rev" : kind;
                        if (kind == "stop" && lk != null && lk[0] < 0.4 && q.P[0] * sign > 0.2 && q.P[1] < middle) dim = true;
                        for (int t = 0; t + 2 < q.T.Length; t += 3)
                        {
                            var m = new double[3]; for (int c = 0; c < 3; c++) for (int a = 0; a < 3; a++) m[a] += q.P[q.T[t + c] * 3 + a] / 3;
                            if (m[0] * sign > 0.2 && m[1] < middle) spots.Add(new KeyValuePair<string, double[]>(kind, m));
                        }
                    }
                    if (!dim || spots.Count == 0) continue;
                    var kinds = new string[p.T.Length / 3];
                    for (int t = 0; t < kinds.Length; t++)
                    {
                        var m = new double[3]; for (int c = 0; c < 3; c++) for (int a = 0; a < 3; a++) m[a] += p.P[p.T[t * 3 + c] * 3 + a] / 3;
                        double best = double.MaxValue;
                        foreach (var spot in spots)
                        {
                            double dx = spot.Value[0] - m[0], dy = spot.Value[1] - m[1], dz = spot.Value[2] - m[2], d = dx * dx + dz * dz + 0.1 * dy * dy;
                            if (d < best) { best = d; kinds[t] = spot.Key; }
                        }
                    }
                    if (kinds.All(k => k == "rev")) continue;
                    pieces.Remove(p); string tail = p.Name.Substring(p.Name.IndexOf(".@cover."));
                    foreach (string k in new[] { "stop", "ind", "rev" })
                    {
                        Piece part = SeatFit.Pick(p, at => kinds[at / 3] == k); if (part == null) continue;
                        part.Name = (k == "stop" ? "taillight_" + side : k == "ind" ? "indicator_" + side + "r" : "reversinglight_" + side) + tail; pieces.Add(part);
                        if (!quiet) Console.Error.WriteLine("lamp cover over the lamp behind it: " + part.Name + " " + part.Tris);
                    }
                }
        }

        // Gives every piece of those roles the number of the picture it draws with, and puts the pictures in the work
        // folder (tex\<number>.pic). A piece with no picture to read gets a small one of one colour: its texture's
        // mean colour, or a dark grey. False when the model brings no pictures (the parts keep the game's look).
        static bool Pictures(string work, CarModel model, List<Piece> pieces)
        {
            string dir = Path.Combine(work, "tex");
            if (Directory.Exists(dir)) foreach (string f in Directory.GetFiles(dir, "*.pic")) File.Delete(f);
            if (model.Pictures == null) return false;
            Directory.CreateDirectory(dir);
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var plain = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            var list = new StringBuilder();              // tex\list.txt: what each number is, for looking into a conversion
            // how the model lays each picture over and over: its triangles, those that cover more than a turn and a
            // half of it, and those that cover more turns than the sheet gives a picture (Sheet's four)
            var laid = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in pieces)
            {
                if (p.UV == null || !Pictured.Contains(p.Role) || string.IsNullOrEmpty(p.Texture)) continue;
                int[] n;
                if (!laid.TryGetValue(p.Texture, out n)) laid[p.Texture] = n = new int[3];
                for (int t = 0; t + 2 < p.T.Length; t += 3)
                {
                    double widest = 0;
                    for (int a = 0; a < 2; a++)
                    {
                        double x = p.UV[p.T[t] * 2 + a], y = p.UV[p.T[t + 1] * 2 + a], z = p.UV[p.T[t + 2] * 2 + a];
                        widest = Math.Max(widest, Math.Max(x, Math.Max(y, z)) - Math.Min(x, Math.Min(y, z)));
                    }
                    n[0]++;
                    if (widest > 1.5) n[1]++;
                    if (!(widest <= 4.08)) n[2]++;
                }
            }
            // A lamp glows in its picture's own colour. One whose picture is dark (a stand-in, or none to read) never
            // glowed, and tail lamps with clear glass glowed white: the first take the colour of their kind, the
            // second are drawn red, when the model has no red tail lamp at all.
            Func<Piece, string> lampOf = q =>
            {
                if (q.Role != "lightinner" && q.Role != "emissive") return null;
                string n = q.Name ?? ""; int dot = n.IndexOf('.'); return Lamps.Kind(dot >= 0 ? n.Substring(0, dot) : n);
            };
            var stops = pieces.Where(q => q.Verts > 0 && Pictured.Contains(q.Role) && lampOf(q) == "stop").ToList();
            Func<Piece, bool> isRed = q => { double[] c; return model.LookOf(q, out c) && c[0] > 0.12 && c[0] > 1.7 * c[1] && c[0] > 1.7 * c[2]; };
            foreach (var q in pieces.Where(x => x.Verts > 0 && lampOf(x) != null)) { double[] qc; if (model.LookOf(q, out qc)) list.AppendLine(string.Format("lamp look {0}: {1:0.00} {2:0.00} {3:0.00}, {4} triangles", q.Name, qc[0], qc[1], qc[2], q.Tris)); }
            var redden = new HashSet<Piece>(stops.Any(isRed) ? new List<Piece>() : stops); if (redden.Count > 0) list.AppendLine("clear tail lamps drawn red: " + redden.Count);
            foreach (var p in pieces)
            {
                bool decal = p.Role == "decal";
                if (!decal && !Pictured.Contains(p.Role)) continue;
                string tex = p.Texture ?? "", key = null; Pic pic = null;
                Func<Pic> get;
                string lamp = lampOf(p); double[] lc;
                if (lamp != null && p.Verts > 0)
                {
                    bool known = model.LookOf(p, out lc);
                    double[] own = lamp == "stop" ? new[] { 0.72, 0.04, 0.03 } : lamp == "ind" ? new[] { 0.90, 0.42, 0.05 } : new[] { 0.82, 0.82, 0.80 };
                    if (!known || Math.Max(lc[0], Math.Max(lc[1], lc[2])) < 0.16)
                    {
                        key = string.Format("c:{0:0.00} {1:0.00} {2:0.00}", own[0], own[1], own[2]);
                        if (!index.ContainsKey(key)) pic = Pic.Colour(own[0], own[1], own[2]);
                    }
                    else if (redden.Contains(p))
                    {
                        key = "r:" + tex;
                        if (!index.ContainsKey(key))
                        {
                            pic = p.UV != null && model.Pictures.TryGetValue(tex, out get) ? get() : null; if (pic == null) pic = Pic.Colour(lc[0], lc[1], lc[2]);
                            while (pic.W > 512 || pic.H > 512) pic = pic.Half(); pic.Solid(); pic.Redden();
                        }
                    }
                }
                if (key != null) { }
                else
                if (p.UV != null && tex != "" && (decal || !plain.ContainsKey(tex)) && model.Pictures.TryGetValue(tex, out get))
                {
                    // (a logo's picture keeps its see-through pixels; the others are made solid)
                    key = (decal ? "a:" : "t:") + tex;
                    if (!index.ContainsKey(key))
                    {
                        pic = get();
                        if (pic == null) { key = null; model.Pictures.Remove(tex); }
                        else
                        {
                            while (pic.W > 1024 || pic.H > 1024) pic = pic.Half();
                            if (!decal) pic.Solid();
                            // A picture of one colour needs no room on the sheet: its colour will do. So does a
                            // faint pattern laid over and over (a grain, a weave: every turn of it would take
                            // room from the pictures that show something), and a picture laid over more times
                            // than the sheet can give it.
                            double rough = decal ? 255 : pic.Rough();
                            int[] n;
                            if (!laid.TryGetValue(tex, out n)) n = new[] { 1, 0, 0 };
                            double often = n[1] / (double)Math.Max(1, n[0]), far = n[2] / (double)Math.Max(1, n[0]);
                            list.AppendLine(string.Format(CultureInfo.InvariantCulture, "   {0}: {1} x {2}, strays {3:0.0} from its mean colour, laid over and over by {4:0.00} of its triangles, too often by {5:0.00}", tex, pic.W, pic.H, rough, often, far));
                            if (!decal && (rough < 3.5 || far > 0.2 || (often > 0.3 && rough < 16))) { plain[tex] = pic.Mean(); key = null; pic = null; }
                        }
                    }
                }
                if (key == null && decal) continue;
                if (key == null)
                {
                    double[] c;
                    if (plain.TryGetValue(tex, out c)) { }
                    else if (tex == "" || model.Textures == null || !model.Textures.TryGetValue(tex, out c)) c = p.Role == "trim" ? new[] { 0.09, 0.09, 0.10 } : new[] { 0.13, 0.13, 0.14 };
                    key = string.Format("c:{0:0.00} {1:0.00} {2:0.00}", c[0], c[1], c[2]);
                    if (!index.ContainsKey(key)) pic = Pic.Colour(c[0], c[1], c[2]);
                }
                int at;
                if (!index.TryGetValue(key, out at))
                {
                    at = index.Count; index[key] = at;
                    pic.Save(Path.Combine(dir, at + ".pic"));
                    list.AppendLine(at + " " + key + " " + pic.W + " x " + pic.H);
                }
                p.Image = at;
            }
            File.WriteAllText(Path.Combine(dir, "list.txt"), list.ToString(), new UTF8Encoding(false));
            return index.Count > 0;
        }

        // The body's paint is the garage's colour: it has to be drawn by the game car's paint material. A body with
        // more detail than the paint's part holds is dealt over more parts, which then draw with that material too:
        // the doors' part when the model has no doors of its own, then parts nothing else uses. Returns those parts
        // and the paint part each stands in for.
        static Dictionary<string, string> More(List<Piece> pieces, Stock stock, List<PartInfo> parts, Dictionary<string, string> roles, List<string> keep,
                                               Dictionary<string, int> load, Dictionary<string, int> budget)
        {
            var alias = new Dictionary<string, string>();
            More1("paint", alias, pieces, stock, parts, roles, keep, load, budget);
            if (roles.ContainsKey("paintdoor") && roles["paintdoor"] != roles["paint"]) More1("paintdoor", alias, pieces, stock, parts, roles, keep, load, budget);
            return alias;
        }

        static void More1(string role, Dictionary<string, string> alias, List<Piece> pieces, Stock stock, List<PartInfo> parts, Dictionary<string, string> roles, List<string> keep,
                          Dictionary<string, int> load, Dictionary<string, int> budget)
        {
            string paint = roles[role];
            int cap = budget.ContainsKey(paint) ? budget[paint] : 0, own;
            if (cap <= 0 || !load.TryGetValue(paint, out own) || own <= cap) return;
            var mine = pieces.Where(p => p.Part == paint).OrderByDescending(p => p.Tris).ToList();
            if (mine.Any(p => p.Role != role) || mine.Count < 2) return;
            var bins = new List<string> { paint };
            string doors = roles["paintdoor"];
            if (role == "paint" && doors != paint && !pieces.Any(p => p.Part == doors) && parts.Any(p => p.Part == doors && p.Shader == parts.First(x => x.Part == paint).Shader)) bins.Add(doors);
            var taken = new HashSet<string>(roles.Values);
            foreach (string k in keep) taken.Add(k);
            foreach (string k in alias.Keys) taken.Add(k);
            var need = new[] { 20, 24, 25, 28, 29, 30, 31, 33 };
            var spare = new Queue<string>(parts.Where(p => IsGeneric(p.Hash) && p.Skinned && p.Uv && !taken.Contains(p.Part)
                                                           && stock.Parts.Any(gp => gp.Key.Key == p.Part && need.All(gp.Value.Slots.ContainsKey) && gp.Value.Slots[24].Size == 4))
                                               .OrderByDescending(p => p.Verts).Select(p => p.Part));
            while (own > bins.Count * cap && spare.Count > 0 && bins.Count < 6 && bins.Count < mine.Count)
            {
                string s = spare.Dequeue();
                bins.Add(s); alias[s] = paint;
            }
            if (bins.Count == 1) return;
            var held = new int[bins.Count];
            foreach (var p in mine)
            {
                int best = 0;
                for (int i = 1; i < bins.Count; i++) if (held[i] < held[best]) best = i;
                held[best] += p.Tris;
                p.Part = bins[best];
            }
            for (int i = 0; i < bins.Count; i++) { load[bins[i]] = held[i]; budget[bins[i]] = cap; }
        }

        // The seats, the cabin's leather and the doors' cards (drawn with the game car's upholstery material) are
        // more than its two or three parts hold: they are dealt over parts nothing else uses, which then draw with
        // that material too.
        static void Upholster(List<Piece> pieces, Stock stock, List<PartInfo> parts, Dictionary<string, string> roles, List<string> keep,
                              Dictionary<string, int> load, Dictionary<string, int> budget, Dictionary<string, string> alias, double scale)
        {
            var mine = pieces.Where(p => Leather.Contains(p.Role)).OrderByDescending(p => p.Tris).ToList();
            if (mine.Count == 0) return;
            string first = roles["seats"];
            PartInfo lead = parts.First(p => p.Part == first);
            var others = new HashSet<string>(roles.Where(kv => !Leather.Contains(kv.Key)).Select(kv => kv.Value));
            foreach (string k in keep) others.Add(k);
            foreach (string k in alias.Keys) others.Add(k);
            foreach (string k in alias.Values) others.Add(k);
            var need = new[] { 20, 24, 25, 28, 29, 30, 31, 33 };
            Func<PartInfo, bool> fits = p => IsGeneric(p.Hash) && p.Skinned && p.Uv && !others.Contains(p.Part)
                && stock.Parts.Any(gp => gp.Key.Key == p.Part && need.All(gp.Value.Slots.ContainsKey) && gp.Value.Slots[24].Size == 4);
            // its own parts first, then the free ones
            var bins = parts.Where(p => p.Shader == lead.Shader && fits(p)).OrderByDescending(p => p.Verts).Select(p => p.Part).ToList();
            if (!bins.Contains(first)) return;
            bins.Remove(first); bins.Insert(0, first);
            var spare = new Queue<string>(parts.Where(p => p.Shader != lead.Shader && fits(p)).OrderByDescending(p => p.Verts).Select(p => p.Part));
            int cap = (int)(45000 * scale), all = mine.Sum(p => p.Tris);
            while (all > bins.Count * cap && spare.Count > 0 && bins.Count < 7 && bins.Count < mine.Count) bins.Add(spare.Dequeue());
            var held = new int[bins.Count];
            foreach (var p in mine)
            {
                int best = 0;
                for (int i = 1; i < bins.Count; i++) if (held[i] < held[best]) best = i;
                held[best] += p.Tris;
                p.Part = bins[best];
            }
            foreach (string k in load.Keys.ToList()) load[k] = 0;
            foreach (var p in pieces) load[p.Part] = (load.ContainsKey(p.Part) ? load[p.Part] : 0) + p.Tris;
            for (int i = 0; i < bins.Count; i++)
            {
                budget[bins[i]] = cap;
                if (i > 0) alias[bins[i]] = first;
            }
        }

        // Which panel of the car each piece of the model is: a door, the bonnet, the boot lid. A model that does not
        // say so in its names is read by shape and place: a painted sheet on one side between the axles is a door, a
        // wide flat one over the front is the bonnet, a wide upright one at the very back is the boot lid; and what
        // sits within a panel (its handle, its trim, its glass, its inner card) goes with it. The user's own word
        // (names.txt of the work folder: piece, tab, panel or "body") comes last.
        public static readonly string[] PanelNames = { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r", "bonnet", "boot",
                                                       "steeringwheel", "seat_base_lf", "seat_base_rf", "shifter_head" };
        // The cabin's own parts (the garage swaps them for its own: the game hides what hangs on their bones): the
        // steering wheel and the two front seats.
        public static readonly string[] CabinNames = { "steeringwheel", "seat_base_lf", "seat_base_rf", "shifter_head" };
        // Where the model's steering wheel is (its middle), for the game car's steering wheel bone; null: not found.
        // The same for its gear lever's knob.
        public static double[] WheelAt, KnobAt;
        static void NameParts(string work, List<Piece> pieces, double frontY, double rearY, bool guess, double[] seat = null)
        {
            WheelAt = null; KnobAt = null; Turned = false;
            var box = new Dictionary<Piece, Box3>();
            foreach (var p in pieces) { var b = new Box3(); for (int i = 0; i + 2 < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]); box[p] = b; }
            Action<Piece, string> tag = (p, name) =>
            {
                bool door = name.StartsWith("door_");
                if (Array.IndexOf(CabinNames, name) >= 0) { p.Rigid = "bone:" + name; return; }
                p.Rigid = door && p.Role == "glass" ? "bone:window_" + (name[5] == 'd' ? "l" : "r") + name[name.Length - 1] : "bone:" + name;
                if (p.Role == "paint") p.Role = "paintdoor";
                else if (p.Role == "interior" && door) p.Role = "doorinner";
            };
            var count = new Dictionary<string, int>();
            // (names that tell a door only on a step or a handle tell nothing of the doors: shape and place do then)
            if (guess && pieces.Any(p => p.Rigid != null) && !pieces.Any(p => p.Rigid != null && (p.Role == "paint" || p.Role == "paintdoor")))
                foreach (var p in pieces.Where(q => q.Rigid == "door" || q.Rigid == "boot" || q.Rigid == "bonnet")) { p.Rigid = null; if (p.Role == "doorinner") p.Role = "interior"; }
            Straighten.Doors(pieces, line => Console.Error.WriteLine(line));
            if (guess && !pieces.Any(p => p.Rigid != null))
            {
                PanelCut.Skins(pieces, box, frontY, rearY);
                var paint = pieces.Where(p => p.Role == "paint").ToList();
                double hw = paint.Count > 0 ? paint.Max(p => Math.Max(-box[p].Lo[0], box[p].Hi[0])) : 0;
                var panels = new Dictionary<string, Box3>();
                var sides = new[] { new List<Piece>(), new List<Piece>() };
                Action<Piece, string> panel = (p, name) =>
                {
                    tag(p, name);
                    Box3 u; if (!panels.TryGetValue(name, out u)) panels[name] = u = new Box3();
                    u.Add(box[p].Lo[0], box[p].Lo[1], box[p].Lo[2]); u.Add(box[p].Hi[0], box[p].Hi[1], box[p].Hi[2]);
                };
                foreach (var p in paint)
                {
                    Box3 b = box[p];
                    double dx = b.Hi[0] - b.Lo[0], dy = b.Hi[1] - b.Lo[1], dz = b.Hi[2] - b.Lo[2], cy = (b.Lo[1] + b.Hi[1]) / 2;
                    int side = b.Lo[0] > 0.3 * hw ? 1 : b.Hi[0] < -0.3 * hw ? 0 : -1;
                    if (side >= 0 && dx < 0.32 && dy >= 0.55 && dy <= 1.6 && dz > 0.5 && b.Hi[1] < frontY - 0.2 && b.Lo[1] > rearY - 0.12) sides[side].Add(p);
                    else if (side < 0 && dx > 1.2 * hw && cy > frontY - 0.45 && dy > 0.6 && dz < 0.45) panel(p, "bonnet");
                    else if (side < 0 && dx > 1.2 * hw && b.Hi[1] < rearY - 0.5 && dy < 0.45 && dz > 0.25) panel(p, "boot");
                }
                for (int side = 0; side < 2; side++)
                {
                    var list = sides[side].OrderByDescending(p => box[p].Lo[1] + box[p].Hi[1]).ToList();
                    if (list.Count == 0) continue;
                    double first = (box[list[0]].Lo[1] + box[list[0]].Hi[1]) / 2;
                    foreach (var p in list)
                        panel(p, "door_" + (side == 0 ? "dside_" : "pside_") + (Math.Abs((box[p].Lo[1] + box[p].Hi[1]) / 2 - first) < 0.3 ? "f" : "r"));
                }
                // the room each panel's own bits sit in
                var room = new Dictionary<string, Box3>();
                foreach (var kv in panels)
                {
                    Box3 u = kv.Value, e = new Box3();
                    double[] lo = (double[])u.Lo.Clone(), hi = (double[])u.Hi.Clone();
                    if (kv.Key.StartsWith("door_"))
                    {
                        if (kv.Key[5] == 'd') { hi[0] += 0.22; lo[0] -= 0.12; } else { lo[0] -= 0.22; hi[0] += 0.12; }
                        lo[1] -= 0.02; hi[1] += 0.02; lo[2] -= 0.03; hi[2] += 0.75;
                    }
                    else if (kv.Key == "bonnet") { lo[0] -= 0.02; hi[0] += 0.02; lo[1] -= 0.02; hi[1] += 0.02; lo[2] -= 0.25; hi[2] += 0.06; }
                    else { lo[0] -= 0.02; hi[0] += 0.02; lo[1] -= 0.12; hi[1] += 0.15; lo[2] -= 0.02; hi[2] += 0.12; }
                    e.Add(lo[0], lo[1], lo[2]); e.Add(hi[0], hi[1], hi[2]);
                    room[kv.Key] = e;
                }
                var skins = new Dictionary<string, Dictionary<long, List<double>>>();
                foreach (string lid in new[] { "boot", "bonnet" }) if (panels.ContainsKey(lid)) skins[lid] = LidSkin(paint.Where(q => TagOf(q) == lid), lid);
                PanelCut.Fittings(pieces, box, room.Where(kv => kv.Key.StartsWith("door_")).ToDictionary(kv => kv.Key, kv => kv.Value), panels);
                foreach (var p in pieces)
                {
                    if (p.Rigid != null || p.Role == "seats" || Lamps.BoneOf(p) != null) continue;
                    Box3 b = box[p];
                    foreach (var kv in room)
                    {
                        Box3 e = kv.Value; bool inside = true;
                        for (int a = 0; a < 3 && inside; a++)
                        {
                            double c = (b.Lo[a] + b.Hi[a]) / 2;
                            inside = c >= e.Lo[a] && c <= e.Hi[a] && b.Lo[a] >= e.Lo[a] - 0.04 && b.Hi[a] <= e.Hi[a] + 0.04;
                        }
                        Dictionary<long, List<double>> skin;
                        if (inside && kv.Key.StartsWith("door_") && p.Role != "paint" && !PanelCut.OnDoor(b, panels[kv.Key], true)) inside = false;
                        if (inside && p.Role != "glass" && skins.TryGetValue(kv.Key, out skin) && !OnLid(p, skin, kv.Key)) inside = false;
                        if (inside) { tag(p, kv.Key); break; }
                    }
                }
            }
            // (a cabin part its maker named by the game's own word is that part: only what has no such name is told by shape)
            bool told = pieces.Any(p => p.Rigid != null && Array.IndexOf(CabinNames, p.Rigid.Replace("bone:", "")) >= 0);
            if (seat != null)
            {
                if (!told) foreach (var p in pieces.Where(q => q.Verts >= 3 && q.Role != "wheel" && q.Role != "drop")) { string c = CabinNames.FirstOrDefault(n => Said(p.Name, n)); if (c != null) tag(p, c); }
                var named = new Box3(); foreach (var p in pieces.Where(q => q.Rigid == "bone:steeringwheel")) { named.Add(box[p].Lo[0], box[p].Lo[1], box[p].Lo[2]); named.Add(box[p].Hi[0], box[p].Hi[1], box[p].Hi[2]); }
                if (named.Count > 0 && named.Lo[0] > 0.1)
                {
                    Straighten.Swap(pieces, Enumerable.Range(0, 3).Select(a => (named.Lo[a] + named.Hi[a]) / 2).ToArray(), line => Console.Error.WriteLine(line)); Turned = true;
                    foreach (var p in pieces) { var b = new Box3(); for (int i = 0; i + 2 < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]); box[p] = b; }
                }
            }
            if (seat != null && !told) Cabin(pieces, box, seat, tag);
            // The glass of a tailgate goes with it, whatever its file calls it: GTA V hangs the two leaves' panes on the rear doors' own window
            // bones, and with no such doors here the game drew none of them. (A saloon's rear window is higher than its lid: it stays.)
            var gate = new Box3(); foreach (var p in pieces) if (p.Rigid == "bone:boot" && (p.Role == "paintdoor" || p.Role == "paint") && p.Tris > 0) { gate.Add(box[p].Lo[0], box[p].Lo[1], box[p].Lo[2]); gate.Add(box[p].Hi[0], box[p].Hi[1], box[p].Hi[2]); }
            if (gate.Count > 0)
                foreach (var p in pieces)
                {
                    if (p.Role != "glass" || p.Tris == 0 || p.Rigid != null && !p.Rigid.StartsWith("bone:window_")) continue; Box3 b = box[p]; double[] f = p.Facing(), c = Enumerable.Range(0, 3).Select(a => (b.Lo[a] + b.Hi[a]) / 2).ToArray();
                    if (f[1] > 1.3 * f[0] && f[1] > 0.4 && b.Lo[0] > gate.Lo[0] - 0.05 && b.Hi[0] < gate.Hi[0] + 0.05 && c[1] > gate.Lo[1] - 0.1 && c[1] < gate.Hi[1] + 0.2 && c[2] > gate.Lo[2] && c[2] < gate.Hi[2]) p.Rigid = "bone:boot";
                }
            string file = Path.Combine(work, "names.txt");
            if (File.Exists(file))
            {
                var said = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(file)) { int t = line.LastIndexOf('\t'); if (t > 0) said[line.Substring(0, t)] = line.Substring(t + 1).Trim(); }
                foreach (var p in pieces)
                {
                    string to;
                    if (p.Name == null || !said.TryGetValue(p.Name, out to)) continue;
                    if (Array.IndexOf(PanelNames, to) >= 0) tag(p, to);
                    else if (to == "body")
                    {
                        p.Rigid = null;
                        if (p.Role == "paintdoor") p.Role = "paint"; else if (p.Role == "doorinner") p.Role = "interior";
                    }
                }
            }
            // the steering wheel's middle, from the pieces that ended as the wheel (the user's word included)
            var wheelBox = new Box3();
            foreach (var p in pieces.Where(q => q.Rigid == "bone:steeringwheel")) { wheelBox.Add(box[p].Lo[0], box[p].Lo[1], box[p].Lo[2]); wheelBox.Add(box[p].Hi[0], box[p].Hi[1], box[p].Hi[2]); }
            if (wheelBox.Count > 0) WheelAt = new[] { (wheelBox.Lo[0] + wheelBox.Hi[0]) / 2, (wheelBox.Lo[1] + wheelBox.Hi[1]) / 2, (wheelBox.Lo[2] + wheelBox.Hi[2]) / 2 };
            var knobBox = new Box3();
            foreach (var p in pieces.Where(q => q.Rigid == "bone:shifter_head")) { knobBox.Add(box[p].Lo[0], box[p].Lo[1], box[p].Lo[2]); knobBox.Add(box[p].Hi[0], box[p].Hi[1], box[p].Hi[2]); }
            if (knobBox.Count > 0) KnobAt = new[] { (knobBox.Lo[0] + knobBox.Hi[0]) / 2, (knobBox.Lo[1] + knobBox.Hi[1]) / 2, knobBox.Hi[2] - 0.03 };
            foreach (var p in pieces) { string t = TagOf(p); if (t != "") count[t] = (count.ContainsKey(t) ? count[t] : 0) + 1; }
            if (count.Count > 0) Console.Error.WriteLine("panels: " + string.Join(", ", count.OrderBy(kv => kv.Key).Select(kv => kv.Key + " " + kv.Value)));
        }

        // Is there a steering wheel before the driver once the car is turned about? Then its front was taken for its rear.
        static bool Backwards(List<Piece> pieces, double[] seat, double mid)
        {
            if (seat == null) return false;
            var box = new Dictionary<Piece, Box3>(); var by = new List<Piece>();
            foreach (var p in pieces.Where(q => q.Verts >= 60 && q.Role != "paint" && q.Role != "glass"))
            {
                var q = new Piece { Name = p.Name, Role = p.Role, T = p.T, P = (double[])p.P.Clone() }; var b = new Box3();
                for (int i = 0; i + 2 < q.P.Length; i += 3) { q.P[i] = -q.P[i]; q.P[i + 1] = 2 * mid - q.P[i + 1]; b.Add(q.P[i], q.P[i + 1], q.P[i + 2]); }
                box[q] = b; by.Add(q);
            }
            double r, tilt; double[] c;
            return Rim(by, box, seat, out r, out tilt, out c) != null || Rim(by, box, new[] { -seat[0], seat[1], seat[2] }, out r, out tilt, out c) != null;
        }

        // The model's steering wheel: a ring in front of this seat, or null.
        public static bool Turned;
        static Piece Rim(IEnumerable<Piece> from, Dictionary<Piece, Box3> box, double[] seat, out double rimR, out double rimTilt, out double[] rimC)
        {
            Piece rim = null; rimR = rimTilt = 0; rimC = null; double rimScore = 0;
            foreach (var p in from)
            {
                Box3 b = box[p];
                double dx = b.Hi[0] - b.Lo[0], dy = b.Hi[1] - b.Lo[1], dz = b.Hi[2] - b.Lo[2];
                double cx = (b.Lo[0] + b.Hi[0]) / 2, cy = (b.Lo[1] + b.Hi[1]) / 2, cz = (b.Lo[2] + b.Hi[2]) / 2;
                if (p.Verts < 60 || dx < 0.30 || dx > 0.46 || dz < 0.18 || dz > 0.46 || dy < 0.03 || dy > 0.4) continue;
                if (Math.Abs(cx - seat[0]) > 0.2 || cy < seat[1] - 0.25 || cy > seat[1] + 1.0 || cz < seat[2] - 0.05 || cz > seat[2] + 0.6) continue;
                int step = Math.Max(1, p.Verts / 600);
                for (int deg = 0; deg <= 60; deg += 5)
                {
                    // the wheel's axis: towards the driver and up
                    double ay = -Math.Cos(deg * Math.PI / 180), az = Math.Sin(deg * Math.PI / 180);
                    double vLo = double.MaxValue, vHi = double.MinValue;       // the rim's middle, seen along its axis
                    for (int i = 0; i < p.Verts; i += step) { double v = (p.P[i * 3 + 1] - cy) * az - (p.P[i * 3 + 2] - cz) * ay; vLo = Math.Min(vLo, v); vHi = Math.Max(vHi, v); }
                    double vm = b.Hi[1] - b.Lo[1] > 0.2 ? (vLo + vHi) / 2 : 0;
                    var rr = new List<double>(); var turn = new List<double>(); double hLo = double.MaxValue, hHi = double.MinValue;
                    for (int i = 0; i < p.Verts; i += step)
                    {
                        double x = p.P[i * 3] - cx, y = p.P[i * 3 + 1] - cy, z = p.P[i * 3 + 2] - cz, h = y * ay + z * az;
                        y -= h * ay + vm * az; z -= h * az - vm * ay; turn.Add(Math.Atan2(x, y * az - z * ay));
                        rr.Add(Math.Sqrt(x * x + y * y + z * z)); hLo = Math.Min(hLo, h); hHi = Math.Max(hHi, h);
                    }
                    var far = rr.ToArray(); rr.Sort();
                    double R = rr[(int)(rr.Count * 0.98)];
                    // (a wheel drawn with its column is deeper; it is told by a rim that closes all the way round)
                    bool closed = Enumerable.Range(0, far.Length).Where(i => far[i] > 0.8 * R).Select(i => (int)((turn[i] + Math.PI) / Math.PI * 7.999)).Distinct().Count() >= 13;
                    double outer = rr.Count(v => v > 0.78 * R) / (double)rr.Count;
                    if (R < 0.15 || R > 0.23 || hHi - hLo > (closed ? 0.36 : 0.16)) continue;
                    double score = outer - (hHi - hLo);                 // most of it out at the rim, and flat along the axis
                    if (hHi - hLo > 0.16) score = Math.Min(outer, 0.45) * 0.1;    // (one without its column goes first)
                    if (outer >= (closed ? 0.3 : 0.45) && score > rimScore) { rim = p; rimR = R; rimTilt = deg; rimScore = score; rimC = new[] { cx, cy, cz }; }
                }
            }
            return rim;
        }

        // The cabin's parts, told by shape and place around the driver's seat of the game car (the model stands with
        // its own front seats there). The steering wheel: a ring of 32 to 44 cm in front of the driver, leaning back,
        // and what sits within it (spokes, hub, badge, buttons). A front seat: the upholstery within the seat's room.
        static bool Said(string name, string word) { return (name ?? "").StartsWith(word, StringComparison.OrdinalIgnoreCase) && (name.Length == word.Length || !char.IsLetter(name[word.Length])); }
        static void Cabin(List<Piece> pieces, Dictionary<Piece, Box3> box, double[] seat, Action<Piece, string> tag)
        {
            Func<Piece, bool> free = p => p.Rigid == null && p.Verts >= 3 && p.Role != "paint" && p.Role != "paintdoor" && p.Role != "glass" && p.Role != "wheel"
                && p.Role != "drop" && p.Role != "lens" && p.Role != "emissive" && Lamps.BoneOf(p) == null;
            Func<string, bool> has = n => pieces.Any(p => p.Rigid == "bone:" + n);
            if (!has("steeringwheel")) PanelCut.Wheel(pieces, box, seat);
            double rimR = 0, rimTilt = 0; double[] rimC = null; bool drawn = has("steeringwheel"); Piece rim = drawn ? null : Rim(pieces.Where(free), box, seat, out rimR, out rimTilt, out rimC);
            if (rim == null && !drawn)
            {
                // none on the left: a car driven from the right has it there, and its cabin is turned over
                var across = new[] { -seat[0], seat[1], seat[2] }; PanelCut.Wheel(pieces, box, across); rim = Rim(pieces.Where(free), box, across, out rimR, out rimTilt, out rimC);
                if (rim != null)
                {
                    Straighten.Swap(pieces, rimC, line => Console.Error.WriteLine(line)); Turned = true;
                    foreach (var p in pieces) { var b = new Box3(); for (int i = 0; i + 2 < p.P.Length; i += 3) b.Add(p.P[i], p.P[i + 1], p.P[i + 2]); box[p] = b; }
                    rim = Rim(pieces.Where(free), box, seat, out rimR, out rimTilt, out rimC);
                }
            }
            if (rim != null)
            {
                double ay = -Math.Cos(rimTilt * Math.PI / 180), az = Math.Sin(rimTilt * Math.PI / 180);
                foreach (var p in pieces.Where(free).ToList())
                {
                    if (p != rim)
                    {
                        Box3 b = box[p];
                        if (b.Hi[0] - b.Lo[0] > 2 * rimR + 0.03) continue;
                        int step = Math.Max(1, p.Verts / 300), all = 0, inside = 0;
                        for (int i = 0; i < p.Verts; i += step, all++)
                        {
                            double x = p.P[i * 3] - rimC[0], y = p.P[i * 3 + 1] - rimC[1], z = p.P[i * 3 + 2] - rimC[2], h = y * ay + z * az;
                            y -= h * ay; z -= h * az;
                            if (Math.Sqrt(x * x + y * y + z * z) <= rimR + 0.012 && h > -0.075 && h < 0.11) inside++;
                        }
                        if (inside < 0.92 * all) continue;
                    }
                    tag(p, "steeringwheel");
                }
                Console.Error.WriteLine(string.Format("cabin: steering wheel {0} cm wide, leaning {1} degrees, at {2:0.00} {3:0.00} {4:0.00}", Math.Round(rimR * 200), rimTilt, rimC[0], rimC[1], rimC[2]));
            }
            // the gear lever: the small leather thing that stands highest on the console between the seats, and
            // what stands with it (its boot, its plate)
            Piece knob = null; bool lever = has("shifter_head");
            foreach (var p in pieces.Where(q => !lever && free(q) && (q.Role == "interior" || q.Role == "seats") && q.Verts >= 60))
            {
                Box3 b = box[p];
                double cx = (b.Lo[0] + b.Hi[0]) / 2, cy = (b.Lo[1] + b.Hi[1]) / 2;
                if (Math.Abs(cx) > 0.12 || cy < seat[1] - 0.1 || cy > seat[1] + 0.45 || b.Hi[2] < seat[2] + 0.05 || b.Hi[2] > seat[2] + 0.35) continue;
                if (b.Hi[0] - b.Lo[0] > 0.2 || b.Hi[1] - b.Lo[1] > 0.2 || b.Hi[2] - b.Lo[2] > 0.2 || b.Hi[2] - b.Lo[2] < 0.03) continue;
                if (knob == null || b.Hi[2] > box[knob].Hi[2]) knob = p;
            }
            if (knob != null)
            {
                Box3 kb = box[knob]; int n = 0;
                foreach (var p in pieces.Where(free).ToList())
                {
                    Box3 b = box[p];
                    if (p != knob && (b.Lo[0] < kb.Lo[0] - 0.03 || b.Hi[0] > kb.Hi[0] + 0.03 || b.Lo[1] < kb.Lo[1] - 0.12 || b.Hi[1] > kb.Hi[1] + 0.05
                                      || b.Hi[2] > kb.Hi[2] + 0.01 || b.Lo[2] < kb.Lo[2] - 0.13)) continue;
                    tag(p, "shifter_head"); n++;
                }
                Console.Error.WriteLine(string.Format("cabin: gear lever, {0} pieces, its top at {1:0.00} {2:0.00} {3:0.00}", n, (kb.Lo[0] + kb.Hi[0]) / 2, (kb.Lo[1] + kb.Hi[1]) / 2, kb.Hi[2]));
            }
            // the front seats
            for (int side = 0; side < 2; side++)
            {
                double sx = side == 0 ? seat[0] : -seat[0]; if (has(side == 0 ? "seat_base_lf" : "seat_base_rf")) continue;
                var mine = new List<Piece>(); var all = new Box3();
                foreach (var p in pieces.Where(q => free(q) && q.Role == "seats"))
                {
                    Box3 b = box[p];
                    if (b.Lo[0] < sx - 0.36 || b.Hi[0] > sx + 0.36 || b.Lo[1] < seat[1] - 0.6 || b.Hi[1] > seat[1] + 0.5 || b.Lo[2] < seat[2] - 0.5 || b.Hi[2] > seat[2] + 1.0) continue;
                    mine.Add(p); all.Add(b.Lo[0], b.Lo[1], b.Lo[2]); all.Add(b.Hi[0], b.Hi[1], b.Hi[2]);
                }
                // a seat: a cushion and a back, as wide as a person
                if (mine.Count == 0 || all.Hi[2] - all.Lo[2] < 0.55 || all.Hi[0] - all.Lo[0] < 0.35 || all.Hi[1] - all.Lo[1] < 0.35) continue;
                foreach (var p in mine) tag(p, side == 0 ? "seat_base_lf" : "seat_base_rf");
            }
        }

        // What belongs to a lid follows its skin: the lid's paint by 6 cm squares of its face (boot: seen from behind,
        // bonnet: from above), and a piece is the lid's own when half of its points stand within 10 cm of it. The rear
        // seats and the load room's trim stand near a tailgate too, but further in.
        const double LidSquare = 0.06, LidNear = 0.10;
        static long LidKey(double[] P, int i, string lid, int du, int dv) { return ((long)Math.Floor(P[i * 3] / LidSquare) + du) * 100000 + (long)Math.Floor(P[i * 3 + (lid == "boot" ? 2 : 1)] / LidSquare) + dv; }
        static Dictionary<long, List<double>> LidSkin(IEnumerable<Piece> paint, string lid)
        {
            var res = new Dictionary<long, List<double>>(); int depth = lid == "boot" ? 1 : 2;
            foreach (Piece p in paint) for (int i = 0; i < p.Verts; i++)
            {
                List<double> l; long k = LidKey(p.P, i, lid, 0, 0);
                if (!res.TryGetValue(k, out l)) res[k] = l = new List<double>();
                l.Add(p.P[i * 3 + depth]);
            }
            return res;
        }
        static bool OnLid(Piece p, Dictionary<long, List<double>> skin, string lid)
        {
            var gaps = new List<double>(); int step = Math.Max(1, p.Verts / 200), depth = lid == "boot" ? 1 : 2;
            for (int i = 0; i < p.Verts; i += step)
            {
                double least = double.MaxValue; List<double> l;
                for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) if (skin.TryGetValue(LidKey(p.P, i, lid, u, v), out l)) foreach (double d in l) least = Math.Min(least, Math.Abs(d - p.P[i * 3 + depth]));
                if (least < double.MaxValue) gaps.Add(least);
            }
            if (gaps.Count == 0) return false;
            gaps.Sort(); return gaps[gaps.Count / 2] <= LidNear;
        }

        // The panel a piece moves with, or "".
        public static string TagOf(Piece p)
        {
            string r = p.Rigid ?? "";
            if (r.StartsWith("bone:") && Array.IndexOf(CabinNames, r.Substring(5)) >= 0) return r.Substring(5);
            if (!r.StartsWith("bone:")) return r == "door" || r == "boot" || r == "bonnet" ? r : "";
            r = r.Substring(5);
            if (Fitting.Window.IsMatch(r)) r = Fitting.DoorOf(r);
            return Array.IndexOf(PanelNames, Fitting.PanelName(r)) >= 0 ? Fitting.PanelName(r) : "";
        }

        // Pieces drawn with the model's pictures are not tied to one part of the game car, as the others are by
        // their material. A part with more of them than it can hold hands whole pieces to the parts nothing else
        // uses, so less of their detail is cut away; and where they share a part with pieces of another kind (a game
        // car with no trim part of its own), they leave it.
        static void Spread(List<Piece> pieces, List<PartInfo> parts, Dictionary<string, string> roles, List<string> keep,
                           Dictionary<string, int> load, Dictionary<string, int> budget, double scale)
        {
            var taken = new HashSet<string>(roles.Values);
            foreach (string k in keep) taken.Add(k);
            // Parts with no bones are not used: they do not stand still. In the game car they are what the game turns
            // as a whole (the propeller shaft under the floor, the engine's fan, the half shafts), and the pieces put
            // into them spin round with the car's speed.
            bool useStill = Environment.GetEnvironmentVariable("CZFT_STILL") != null;
            var still = new HashSet<string>(parts.Where(p => IsGeneric(p.Hash) && !p.Skinned && p.Uv && !taken.Contains(p.Part)).Select(p => p.Part));
            var spare = new Queue<string>(parts.Where(p => IsGeneric(p.Hash) && p.Uv && !taken.Contains(p.Part) && (p.Skinned || useStill)).OrderByDescending(p => p.Skinned).ThenByDescending(p => p.Verts).Select(p => p.Part));
            int cap = (int)(45000 * scale);
            // (a lamp's face stays in the lamp part whatever its load: in any other part it is a painted face that
            // never lights, and it hung on whatever bone was near, a door)
            string lampPart = roles.ContainsKey("lightinner") ? roles["lightinner"] : null;
            foreach (string part in pieces.Where(p => p.Image >= 0 && p.Role != "decal").Select(p => p.Part).Distinct().ToList())
            {
                if (part == lampPart && pieces.Where(p => p.Part == part).All(p => p.Role == "lightinner" || p.Role == "emissive")) continue;
                var mine = pieces.Where(p => p.Part == part && p.Image >= 0).OrderByDescending(p => p.Tris).ToList();
                int others = pieces.Where(p => p.Part == part && p.Image < 0).Sum(p => p.Tris), own = mine.Sum(p => p.Tris);
                int room = budget.ContainsKey(part) ? budget[part] : cap;
                bool mixed = others > 0;
                if (!mixed && own <= room) continue;
                // the parts they are dealt over: this one (unless shared), then free ones while the load asks for more
                var bins = new List<string>(); var size = new List<int>();
                if (!mixed) { bins.Add(part); size.Add(room); }
                int need = own - (mixed ? 0 : room);
                while (spare.Count > 0 && (bins.Count == 0 || need > 0) && bins.Count < mine.Count)
                {
                    bins.Add(spare.Dequeue()); size.Add(cap);
                    need -= cap;
                }
                if (bins.Count == 0 || (bins.Count == 1 && bins[0] == part)) continue;
                var held = new int[bins.Count];
                foreach (var p in mine)
                {
                    bool moves = p.Rigid != null || Lamps.BoneOf(p) != null;
                    int best = -1;
                    for (int i = 0; i < bins.Count; i++)
                        if (!(moves && still.Contains(bins[i])) && (best < 0 || held[i] / (double)size[i] < held[best] / (double)size[best])) best = i;
                    if (best < 0) continue;
                    held[best] += p.Tris;
                    p.Part = bins[best];
                }
                load[part] = others + (mixed ? 0 : held[0]);
                for (int i = mixed ? 0 : 1; i < bins.Count; i++) { load[bins[i]] = held[i]; budget[bins[i]] = size[i]; }
            }
        }

        static void SaveMesh(string path, List<Piece> pieces)
        {
            using (var w = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.Write), Encoding.UTF8))
            {
                w.Write(0x33465A43); w.Write(pieces.Count);
                foreach (var p in pieces)
                {
                    w.Write(p.Name ?? ""); w.Write(p.Part ?? ""); w.Write(p.Rigid ?? ""); w.Write(p.Role ?? ""); w.Write(p.Material ?? ""); w.Write(p.Texture ?? "");
                    Blob(w, p.P, p.P.Length * 8);
                    w.Write(p.N != null);
                    if (p.N != null) Blob(w, p.N, p.N.Length * 8);
                    Blob(w, p.T, p.T.Length * 4);
                    w.Write(p.Image);
                    w.Write(p.UV != null);
                    if (p.UV != null) Blob(w, p.UV, p.UV.Length * 8);
                }
            }
        }

        static void Blob(BinaryWriter w, Array a, int bytes)
        {
            var b = new byte[bytes];
            Buffer.BlockCopy(a, 0, b, 0, bytes);
            w.Write(bytes); w.Write(b);
        }

        internal static List<Piece> LoadMesh(string path)
        {
            if (!File.Exists(path)) throw new Failure(Two.T("مجلد العمل ناقص: جهّز الموتر من جديد", "The work folder is incomplete: prepare the model again"));
            var res = new List<Piece>();
            using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read), Encoding.UTF8))
            {
                int kind = r.ReadInt32(); if (kind != 0x32465A43 && kind != 0x33465A43) throw new Failure(Two.T("ملف العمل قديم: جهّز الموتر من جديد", "The work file is an old one: prepare the model again"));
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    var p = new Piece { Name = r.ReadString(), Part = r.ReadString(), Rigid = r.ReadString(), Role = r.ReadString() };
                    if (kind == 0x33465A43) { p.Material = r.ReadString(); p.Texture = r.ReadString(); }          // (what they are made of, by their maker: 2026-12-26)
                    if (p.Rigid == "") p.Rigid = null;
                    byte[] b = r.ReadBytes(r.ReadInt32());
                    p.P = new double[b.Length / 8]; Buffer.BlockCopy(b, 0, p.P, 0, b.Length);
                    if (r.ReadBoolean())
                    {
                        b = r.ReadBytes(r.ReadInt32());
                        p.N = new double[b.Length / 8]; Buffer.BlockCopy(b, 0, p.N, 0, b.Length);
                    }
                    b = r.ReadBytes(r.ReadInt32());
                    p.T = new int[b.Length / 4]; Buffer.BlockCopy(b, 0, p.T, 0, b.Length);
                    p.Image = r.ReadInt32();
                    if (r.ReadBoolean())
                    {
                        b = r.ReadBytes(r.ReadInt32());
                        p.UV = new double[b.Length / 8]; Buffer.BlockCopy(b, 0, p.UV, 0, b.Length);
                    }
                    res.Add(p);
                }
            }
            return res;
        }

        static Piece Copy(Piece p)
        {
            return new Piece { Name = p.Name, Material = p.Material, Texture = p.Texture, Bone = p.Bone, Role = p.Role, Rigid = p.Rigid, Image = p.Image, OnSheet = p.OnSheet,
                               P = (double[])p.P.Clone(), N = p.N == null ? null : (double[])p.N.Clone(), UV = p.UV == null ? null : (double[])p.UV.Clone(), T = (int[])p.T.Clone() };
        }

        // One of the car's other files (name_mid: the car from a few metres, with a second level of detail inside;
        // name: the car from far away) with the new body in it, lighter the further the level, and the wheels' bones
        // moved. A level whose body part also holds the wheels (the far file) keeps the game's own shape. False when
        // nothing of the file changed.
        // The file of the car the user chose the engine from, at one distance; null: none chosen, the base car
        // itself, or the game has no such file.
        static string motorBase;
        static Stock MotorStock(string baseCar, string suffix, StringBuilder log)
        {
            if (baseCar != null) motorBase = baseCar;
            if (string.IsNullOrEmpty(NewCars.Motor) || NewCars.Motor == motorBase) return null;
            try
            {
                Car c = Cars().FirstOrDefault(x => x.Name == NewCars.Motor);
                string file = c == null ? null : Extract(Game(), c, suffix, false);
                if (file == null) return null;
                string wide = Environment.GetEnvironmentVariable("CZFT_WIDE");
                Environment.SetEnvironmentVariable("CZFT_WIDE", "0");
                try { return LoadStock(file); } finally { Environment.SetEnvironmentVariable("CZFT_WIDE", wide); }
            }
            catch (Exception e) { log.AppendLine(" engine: the chosen car's file could not be read (" + e.Message + "): the base car's engine stays"); return null; }
        }

        static bool Further(string name, string path, List<Piece> source, double[] axles, double midY, StringBuilder log, Texturing tex, Cage cage,
                            Dictionary<string, double[]> hinges)
        {
            double[] share = { 1, 0.5, 0.15, 0.05 };         // as full as it can be: the game takes the second level from about 30 m
            for (int tries = 0; ; tries++)
            {
                Stock o = LoadStock(name);
                bool moved = axles != null && Zft.MoveAxles(o.Data, o.Virt, axles[0], axles[1], axles[2], axles[3]);
                var pieces = new List<Piece>(); var keep = new HashSet<string>(); var flat = new List<FlatSpec>();
                for (int lod = 0; lod < 4; lod++)
                {
                    List<PartInfo> parts = Parts(o, lod);
                    if (parts.Count == 0) continue;
                    Dictionary<string, string> roles = null; List<string> kept = null; Dictionary<string, int> budget = null;
                    try { Plan(parts, out roles, out kept, out budget); } catch (Failure) { roles = null; }
                    PartInfo body = roles == null ? null : parts.First(p => p.Part == roles["paint"]);
                    if (body == null || Share(body, @"^wheel_") > 0.03)
                    {
                        foreach (var p in parts) keep.Add(p.Part);
                        continue;
                    }
                    foreach (string k in kept) keep.Add(k);
                    var mine = new List<Piece>(); var load = new Dictionary<string, int>();
                    foreach (var q in source)
                    {
                        if (q.Role == null || !roles.ContainsKey(q.Role)) continue;
                        Piece c = Copy(q);
                        c.Part = roles[c.Role];
                        mine.Add(c);
                        load[c.Part] = (load.ContainsKey(c.Part) ? load[c.Part] : 0) + c.Tris;
                    }
                    foreach (var c in mine)
                    {
                        double ratio = Math.Min(1.0, budget[c.Part] * share[lod] * Math.Pow(0.6, tries) / Math.Max(1, load[c.Part]));
                        if (ratio < 0.999) Simplify.Reduce(c, Math.Max(4, (int)(c.Tris * ratio)));
                        if (c.Tris > 0) pieces.Add(c);
                    }
                    flat.Add(new FlatSpec { Targets = new[] { roles["paint"], roles["paintdoor"] }.Distinct().ToArray(), From = roles["paint"], At = new[] { 0, Math.Round(midY, 3), 5 } });
                }
                if (pieces.Count == 0 && !moved && (hinges == null || hinges.Count == 0)) return false;
                try
                {
                    byte[] rsc = o.Rsc, data = o.Data; double[] blo, bhi; int used;
                    log.AppendLine("file " + name);
                    if (tex != null) tex.Parts = 0;
                    Bay.Motor = MotorStock(null, name.EndsWith("_mid") ? "_mid" : "", log);
                    if (pieces.Count > 0) data = Filler.Build(o.Data, o.Virt, ref rsc, pieces, keep, flat, line => log.AppendLine(line), out blo, out bhi, out used, tex, cage);
                    else data = Filler.NoLamps(o.Data, o.Virt, ref rsc, line => log.AppendLine(line)) ?? data;
                    Hinge.Apply(data, o.Virt, hinges, line => log.AppendLine(line));
                    Collide.Apply(data, o.Virt, Collide.Plan, line => log.AppendLine(line));
                    Zft.WriteLoose(path, data, rsc);
                    return true;
                }
                catch (TooBig)
                {
                    if (tries >= 5) throw new Failure(Two.T("التحويل وقف: شكل السيارة من بعيد أكبر من حد اللعبة حتى بعد التخفيف", "Conversion stopped: the car's far shape is over the game's limit even after lightening"));
                }
            }
        }

        // The game's own levels.rpf back, as it was before the first car went inside it.
        // Writing inside the game's archive is only for a runner whose game was seen taking the loader's switch:
        // CarsVIMod.dll writes mods\CarsVIMod\cars\archives-ok.txt at every start of the game when the game runs its
        // own code and the signature check is where it is known. On a runner that rebuilds the game's code the
        // switch does nothing, the game refuses the changed archive and does not start. Without the file the
        // new loader is put in mods (so one start of the game can tell) and nothing else is touched.
        static void Ready(string runner)
        {
            var all = Runners.ModsDirs(runner, "CarsVIMod.dll", true);
            if (all.Count == 0) throw new Failure(Two.T("ما لقيت لانشر للعبة ولا مجلد mods في: ", "No game runner and no mods folder in: ") + runner);
            string dll = CarsVI.ModFiles.Dll;
            if (!File.Exists(dll)) throw new Failure(Two.T("ما لقيت ملف المود (package\\CarsVIMod.dll) جنب البرنامج", "The mod file (package\\CarsVIMod.dll) was not found beside the app"));
            byte[] own = File.ReadAllBytes(dll);
            bool same = true;
            foreach (string mods in all)
            {
                string t = Path.Combine(mods, "CarsVIMod.dll");
                if (File.Exists(t) && File.ReadAllBytes(t).SequenceEqual(own)) continue;
                same = false;
                CarsVI.ModFiles.Put(mods);
            }
            // the answer of an older loader is not this one's
            if (same && all.Any(m => File.Exists(Path.Combine(m, "CarsVIMod", "cars", "archives-ok.txt")))) return;
            foreach (string mods in all) { Directory.CreateDirectory(Path.Combine(mods, "CarsVIMod", "cars")); try { File.Delete(Path.Combine(mods, "CarsVIMod", "cars", "archives-ok.txt")); } catch { } }
            throw new Failure(Two.T("ما قدرت أتأكد إن لانشرك يقبل ملف اللعبة المعدّل، فما لمست ملف اللعبة.\r\n\r\n", "Could not make sure your runner accepts the changed game file, so the game file was not touched.\r\n\r\n")
                + Two.T("حطيت CarsVIMod.dll الجديد في مجلد المودات. شغّل اللعبة مرة وحدة لين تدخل العالم، سكّرها، وبعدها ارجع وفعّل الخيار.\r\n\r\n", "The new CarsVIMod.dll was put in the mods folder. Start the game once until you are in the world, close it, then come back and turn the option on.\r\n\r\n")
                + Two.T("إذا ما تفعّل بعدها فلانشرك ما يدعم هالطريقة (اللعبة فيه بترفض الملف المعدّل وما تشتغل): استخدم الطريقة العادية mods\\CarsVIMod\\cars.", "If it still does not turn on, your runner does not support this way (its game would refuse the changed file and not start): use the normal way, mods\\CarsVIMod\\cars."));
        }

        static void Restore(string known)
        {
            string game = Game();
            var cars = GameFiles.Cars(game);
            Say(30, Two.T("أرجّع ملف اللعبة الأصلي", "Putting the original game file back"));
            GameFiles.Restore(game, null);
            if (known != null)
                foreach (string mods in Runners.ModsDirs(known, "CarsVIMod.dll", true))
                {
                    string dir = Path.Combine(mods, "CarsVIMod", "cars");
                    try { File.Delete(Path.Combine(dir, GameFiles.Marker)); } catch { }
                    // the pictures of a car that is the game's own again, unless its loose files are there too
                    foreach (string car in cars)
                        try
                        {
                            if (!new[] { ".zft", "_mid.zft", "_hi.zft" }.Any(s => File.Exists(Path.Combine(dir, car + s)))) File.Delete(Path.Combine(dir, car + ".ctex"));
                        }
                        catch { }
                }
            Say(100, Two.T("خلص", "Done"));
            Result(new Dictionary<string, object> { { "restored", true }, { "cars", cars.ToArray() } });
        }

        static void Build(string work, string install, string known = null, bool archive = false, string asNew = null)
        {
            string jobFile = Path.Combine(work, "job.json");
            if (!File.Exists(jobFile)) throw new Failure(Two.T("مجلد العمل ناقص: جهّز الموتر من جديد", "The work folder is incomplete: prepare the model again"));
            var job = ReadJson(jobFile);
            string name = Str(job, "name"), carName = Str(job, "car");
            // (a work folder made before the upholstery was the game's: made anew, once)
            if (!job.ContainsKey("upholstery"))
            {
                GameInterior = Environment.GetEnvironmentVariable("CZFT_MODELINT") == null; Upholstered = false;
                Say(6, Two.T("أجهّز الموتر من جديد على الطريقة الجديدة", "Preparing the model again the new way"));
                if (job.ContainsKey("size")) Size = Num(job["size"]);
                Prep(work, carName, job.ContainsKey("flip") && (bool)job["flip"], job.ContainsKey("stretch") && (bool)job["stretch"], job.ContainsKey("scale") ? Num(job["scale"]) : 1.0, true);
                job = ReadJson(jobFile);
            }
            Rider.Layout = job.ContainsKey("layout") ? Convert.ToUInt32(job["layout"].ToString(), 16) : 0; Lamps.Led = job.ContainsKey("led") ? job["led"].ToString() : "";
            string outFile = Path.Combine(work, name + ".zft");
            Say(10, Two.T("أحوّل إلى ملف اللعبة (يطول شوي)", "Converting to the game's file (takes a while)"));
            var log = new StringBuilder();
            double[] axles = null; double flatY = 0;
            // The model's own pictures, when it brought any: one sheet for the car's three files, in place of a
            // picture of the game's that no other converted car in the game's mods folders has taken.
            var modsDirs = install == null ? new List<string>() : Runners.ModsDirs(install, "CarsVIMod.dll", true);
            var seen = install != null || known == null ? modsDirs : Runners.ModsDirs(known, "CarsVIMod.dll", true);
            // the crash cage every new vertex takes its place in: it is in the car's far file
            Car listed = Cars().FirstOrDefault(c => c.Name == carName);
            // A car of its own: its name is settled first, its pictures go by it.
            string newName = null;
            if (asNew != null)
            {
                if (install == null || archive) throw new Failure(Two.T("السيارة الجديدة تتركّب في مجلد المودات بس: فعّل «ركّبها في اللعبة» وعطّل التركيب داخل ملف اللعبة", "A new car goes in the mods folder only: turn on \"Install in the game\" and turn off installing inside the game file"));
                if (listed == null) throw new Failure(Two.T("ما أعرف مجموعة هالسيارة في ملفات اللعبة: ما تنفع كأساس لسيارة جديدة", "This car's group in the game's files is not known: it cannot be the base of a new car"));
                if (modsDirs.Count == 0) throw new Failure(Two.T("ما لقيت لانشر للعبة ولا مجلد mods في: ", "No game runner and no mods folder in: ") + install);
                Say(5, Two.T("أختار اسم السيارة الجديدة", "Choosing the new car's name"));
                var taken = NewCars.Taken(Game(), Data, modsDirs, Cars().Select(c => c.Name), Over);
                newName = Over != null && Over.Length == carName.Length && !taken(Over) ? Over : NewCars.Fit(asNew, carName, taken);
            }
            string owner = newName ?? carName;
            Texturing tex = null; string sheetFile = Path.Combine(work, owner + ".ctex");
            string farName = listed == null ? null : Extract(Game(), listed, "", false);
            Cage cage = farName == null ? null : Cage.Read(LoadStock(farName).Res);
            if (cage == null) log.AppendLine("no crash cage found for this car: the new vertices keep the places of the game car's nearest ones");
            // The hinges move only when all three files of the car can be written: they must agree on every bone.
            bool three = farName != null && Extract(Game(), listed, "_mid", false) != null;
            Dictionary<string, double[]> ownBones = !job.ContainsKey("bones") ? null
                : ((Dictionary<string, object>)job["bones"]).ToDictionary(kv => kv.Key, kv => Seq(kv.Value).Select(Num).ToArray());
            Dictionary<string, double[]> hinges = null;
            for (int tries = 0; ; tries++)
            {
                var roles = (Dictionary<string, object>)job["roles"];
                string paint = roles["paint"].ToString(), paintdoor = roles["paintdoor"].ToString();
                var box = Seq(job["box"]);
                double midY = (Num(Seq(box[0])[1]) + Num(Seq(box[1])[1])) / 2;
                flatY = midY;
                var flat = new List<FlatSpec> { new FlatSpec { Targets = new[] { paint, paintdoor }.Distinct().ToArray(), From = paint, At = new[] { 0, Math.Round(midY, 3), 5 } } };
                var keep = new HashSet<string>(Seq(job["keep"]).Select(k => k.ToString()));
                axles = job.ContainsKey("axles") ? Seq(job["axles"]).Select(Num).ToArray() : null;
                Stock stock = LoadStock(name);
                List<Piece> pieces = LoadMesh(Path.Combine(work, "model.mesh"));
                if (File.Exists(Path.Combine(work, "tex", "glow.txt"))) foreach (Piece p in pieces) if (p.Role == "lightinner") p.Image = -1;
                tex = null;
                if (pieces.Any(p => p.Image >= 0))
                {
                    Say(12, Two.T("أرتب صور الموتر", "Arranging the model's pictures"));
                    Sheet sheet = Sheet.Make(n => Pic.Load(Path.Combine(work, "tex", n + ".pic")), pieces);
                    if (sheet != null)
                    {
                        tex = new Texturing { Sheet = sheet, Carrier = Carriers.Pick(seen.Select(m => Path.Combine(m, "CarsVIMod", "cars")), owner).Name };
                        log.AppendLine(string.Format("pictures: {0} on the sheet ({1} made smaller, to {2:0} pixels a metre), in place of the game's {3:x16}", sheet.Count, sheet.Shrunk, sheet.Density, tex.Carrier));
                    }
                }
                try
                {
                    byte[] rsc = stock.Rsc; double[] lo, hi; int used;
                    if (axles != null && !Zft.MoveAxles(stock.Data, stock.Virt, axles[0], axles[1], axles[2], axles[3])) throw new Failure(Two.T("عظام عجلات سيارة اللعبة ما انعرفت", "The game car's wheel bones were not understood"));
                    // the game car's collision shape goes to the new body's (Collide.cs)
                    {
                        double gameFront = Num(job["front_axle_y"]), gameRear = gameFront - Num(job["wheelbase"]);
                        Collide.Plan = Collide.Of(pieces, gameFront, gameRear, axles != null ? axles[0] : gameFront, axles != null ? axles[1] : gameRear);
                    }
                    var panels = new Panels();
                    // the engine's bone moves only with the hinges; without them the engine is pressed like the rest
                    Bay.Carry = three;
                    List<Bone> stockBones = Zft.Bones(stock.Res, stock.Drawable);
                    BayPlan bay = Bay.Plan(stock.Parts.Select(gp => gp.Value), stockBones, pieces);
                    Filler.Alias = job.ContainsKey("alias") ? ((Dictionary<string, object>)job["alias"]).ToDictionary(kv => kv.Key, kv => kv.Value.ToString()) : null;
                    Filler.Upholster = GameInterior = Upholstered = job.ContainsKey("upholstery") && job["upholstery"] is bool && (bool)job["upholstery"];
                    byte[] data;
                    Bay.Motor = MotorStock(carName, "_hi", log); Bay.MotorBones = null;
                    try { data = Filler.Build(stock.Data, stock.Virt, ref rsc, pieces, keep, flat, line => log.AppendLine(line), out lo, out hi, out used, tex, cage, panels); }
                    finally { Filler.Alias = null; }
                    if (tex != null && tex.Parts == 0) tex = null;          // the game car has nothing to draw them with
                    hinges = three ? Hinge.Targets(Zft.Bones(stock.Res, stock.Drawable), panels, ownBones, line => log.AppendLine(line)) : null;
                    // the game car's lamp bones go to the model's lamps (Lamps.cs)
                    if (hinges != null) foreach (var kv in Lamps.Targets(stockBones, panels, line => log.AppendLine(line))) hinges[kv.Key] = kv.Value;
                    // the steering wheel's bone (and the gear lever's) at the model's wheel
                    if (hinges != null && ownBones != null)
                        foreach (var kv in ownBones.Where(x => x.Key == "steeringwheel" || x.Key == "shifter_head" || x.Key == "mod_shifter_head_attach"))
                        {
                            hinges[kv.Key] = kv.Value;
                            log.AppendLine(string.Format(" cabin: bone {0} goes to {1:0.000} {2:0.000} {3:0.000}", kv.Key, kv.Value[0], kv.Value[1], kv.Value[2]));
                        }
                    // the garage's plaque sits on the boot lid: as high on the model's lid as on the game car's, in the
                    // middle, on its rear face
                    if (hinges != null)
                    {
                        int bootB = stockBones.FindIndex(x => x.Name == "boot");
                        Bone plq = stockBones.FirstOrDefault(x => x.Name == "mod_plaque_attach");
                        var sbx = new Box3(); var mbx = new Box3();
                        if (bootB >= 0 && plq != null)
                        {
                            for (int bi = 0; bi < stockBones.Count; bi++) { Box3 x; if (Hinge.Under(stockBones, bi, bootB) && panels.Stock.TryGetValue(bi, out x)) sbx.Add(x); }
                            foreach (var q in pieces.Where(x => (x.Rigid ?? "") == "bone:boot" && (x.Role == "paintdoor" || x.Role == "paint")))
                                for (int i = 0; i < q.Verts; i++) mbx.Add(q.P[i * 3], q.P[i * 3 + 1], q.P[i * 3 + 2]);
                        }
                        if (sbx.Count > 0 && mbx.Count > 30 && sbx.Hi[2] - sbx.Lo[2] > 0.1)
                        {
                            double tz = mbx.Lo[2] + (plq.Pos[2] - sbx.Lo[2]) / (sbx.Hi[2] - sbx.Lo[2]) * (mbx.Hi[2] - mbx.Lo[2]), ty = double.MaxValue;
                            tz = Math.Max(mbx.Lo[2] + 0.05, Math.Min(mbx.Hi[2] - 0.05, tz));
                            foreach (var q in pieces.Where(x => (x.Rigid ?? "") == "bone:boot" && (x.Role == "paintdoor" || x.Role == "paint")))
                                for (int i = 0; i < q.Verts; i++)
                                    if (Math.Abs(q.P[i * 3]) < 0.12 && Math.Abs(q.P[i * 3 + 2] - tz) < 0.06) ty = Math.Min(ty, q.P[i * 3 + 1]);
                            if (ty < double.MaxValue)
                            {
                                hinges[plq.Name] = new[] { 0.0, ty - 0.003, tz };
                                log.AppendLine(string.Format(" cabin: the plaque's place goes to {0:0.000} {1:0.000} on the model's boot lid (was {2:0.000} {3:0.000})", ty, tz, plq.Pos[1], plq.Pos[2]));
                            }
                        }
                    }
                    // a front seat of the garage hangs where the game car's seat sat: the place goes to the model's
                    // own seat (its middle, and its underside)
                    if (hinges != null)
                        foreach (string side in new[] { "lf", "rf" })
                        {
                            int sb = stockBones.FindIndex(x => x.Name == "seat_base_" + side), top = stockBones.FindIndex(x => x.Name == "seat_base_" + side + "_mover");
                            Bone hang = stockBones.FirstOrDefault(x => x.Name == "mod_seat_" + (side == "lf" ? "dside" : "pside") + "_f_attach");
                            Box3 mb;
                            if (sb < 0 || hang == null || !panels.Model.TryGetValue(sb, out mb) || mb.Count < 30)
                            {
                                log.AppendLine(string.Format(" cabin: seat {0}: bone {1}, hang {2}, model points {3}", side, sb, hang != null, sb >= 0 && panels.Model.ContainsKey(sb) ? panels.Model[sb].Count : -1));
                                continue;
                            }
                            if (top < 0) top = sb;
                            var st = new Box3();
                            for (int bi = 0; bi < stockBones.Count; bi++) { Box3 x; if (Hinge.Under(stockBones, bi, top) && panels.Stock.TryGetValue(bi, out x)) st.Add(x); }
                            if (st.Count == 0) { log.AppendLine(" cabin: seat " + side + ": the game car has nothing on its seat bones"); continue; }
                            double[] to = { hang.Pos[0] + (mb.Lo[0] + mb.Hi[0]) / 2 - (st.Lo[0] + st.Hi[0]) / 2, hang.Pos[1] + (mb.Lo[1] + mb.Hi[1]) / 2 - (st.Lo[1] + st.Hi[1]) / 2, hang.Pos[2] + mb.Lo[2] - st.Lo[2] };
                            hinges[hang.Name] = to;
                            log.AppendLine(string.Format(" cabin: {0} goes {1:0.000} {2:0.000} {3:0.000} to the model's seat", hang.Name, to[0] - hang.Pos[0], to[1] - hang.Pos[1], to[2] - hang.Pos[2]));
                        }
                    Lamps.Plan = new Lamps.LightPlan { Model = panels.Lamp, Pieces = pieces, Log = line => log.AppendLine(line) };
                    foreach (Bone b in stockBones) if ((Lamps.Kind(b.Name) != null || b.Name.StartsWith("drlight") || b.Name.StartsWith("marker")) && !b.Name.EndsWith("_glass")) Lamps.Plan.Bones[b.Name] = b.Pos;
                    Bone engine = stockBones.FirstOrDefault(x => x.Name == Bay.Engine);
                    if (hinges != null && bay != null && engine != null && Math.Abs(Bay.Drop(bay, Bay.Extra)) > 0.004)
                    {
                        hinges[Bay.Engine] = new[] { engine.Pos[0], engine.Pos[1], engine.Pos[2] + Bay.Drop(bay, Bay.Extra) };
                        log.AppendLine(string.Format(" engine: {0:0.000} m lower ({1:0.000} for the model's bonnet, {2:0.000} asked for)", -Bay.Drop(bay, Bay.Extra), -bay.Auto, Bay.Extra));
                    }
                    // A car of its own has none of the game car's exhaust pipes, but the garage's exhausts still hang
                    // on the game car's exhaust bones: those go back to the model's own rear end, and up when they
                    // would hang under its floor.
                    Bone tip = stockBones.FirstOrDefault(x => x.Name == "exhaust");
                    if (hinges != null && tip != null && lo != null)
                    {
                        // (the pipe's end: as on the game's cars, a hand's width inside the rear end, at the rear bumper's lower edge; ExhaustExtra is the
                        // user's own change, in metres)
                        var rear = new Box3();
                        foreach (var bq in Fitting.BumpersOf(pieces).Where(x => x.Value == "bumper_r").Select(x => x.Key))
                            for (int i = 0; i < bq.Verts; i++) rear.Add(bq.P[i * 3], bq.P[i * 3 + 1], bq.P[i * 3 + 2]);
                        double floor = rear.Count > 0 ? rear.Lo[2] : lo[2] + 0.10, end = rear.Count > 0 ? rear.Lo[1] : lo[1];
                        double dx = ExhaustExtra[0], dy = end + 0.15 - tip.Pos[1] + ExhaustExtra[1], dz = floor + 0.06 - tip.Pos[2] + ExhaustExtra[2];
                        foreach (Bone eb in stockBones.Where(x => Regex.IsMatch(x.Name, @"^(exhaust(_\d+)?|exhaust_pipe_[lr]r|exhaust_tip_[lr]r|exhaust_pipe_dangle_[lr]r|mod_attach_exhaust_[lr]r)$")))
                            if (!hinges.ContainsKey(eb.Name)) hinges[eb.Name] = new[] { eb.Pos[0] + (eb.Pos[0] < 0 ? -dx : dx), eb.Pos[1] + dy, eb.Pos[2] + dz };
                        log.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, " exhaust: the game car's exhaust bones go {0:0.000} m back and {1:0.000} m up, under the model's rear bumper", -dy, dz));
                    }
                    // the number plates: at the model's own plates, plus what the user asked for
                    for (int e = 0; hinges != null && e < 2; e++)
                    {
                        string pn = e == 0 ? "plate_f" : "plate_r";
                        Bone pb = stockBones.FirstOrDefault(x => x.Name == pn);
                        bool asked = PlateExtra[e * 3] != 0 || PlateExtra[e * 3 + 1] != 0 || PlateExtra[e * 3 + 2] != 0;
                        if (pb == null || !job.ContainsKey(pn) || (!job.ContainsKey(pn + "_own") && !asked)) continue;
                        double[] at = job.ContainsKey(pn) ? Seq(job[pn]).Select(Num).ToArray() : pb.Pos;
                        hinges[pn] = new[] { at[0] + PlateExtra[e * 3], at[1] + PlateExtra[e * 3 + 1], at[2] + PlateExtra[e * 3 + 2] };
                        log.AppendLine(string.Format(" plate {0}: {1:0.000} {2:0.000} {3:0.000} -> {4:0.000} {5:0.000} {6:0.000}", pn, pb.Pos[0], pb.Pos[1], pb.Pos[2], hinges[pn][0], hinges[pn][1], hinges[pn][2]));
                        // the lamps that light the plate go with it (left behind they glow as white dots on the bodywork)
                        var by = new[] { hinges[pn][0] - pb.Pos[0], hinges[pn][1] - pb.Pos[1], hinges[pn][2] - pb.Pos[2] };
                        foreach (Bone lb in stockBones.Where(x => x.Name.StartsWith("platelight") && (x.Pos[1] > 0) == (pb.Pos[1] > 0)))
                        {
                            hinges[lb.Name] = new[] { lb.Pos[0] + by[0], lb.Pos[1] + by[1], lb.Pos[2] + by[2] };
                            if (!lb.Name.EndsWith("_glass")) Lamps.Plan.PlateLamps.Add(new[] { lb.Pos[0], lb.Pos[1], lb.Pos[2], by[0], by[1], by[2] });
                        }
                    }
                    if (hinges != null && Bay.MotorBones != null) foreach (var mbk in Bay.MotorBones) { hinges[mbk.Key] = mbk.Value; log.AppendLine(string.Format(" engine: bone {0} goes to {1:0.000} {2:0.000} {3:0.000}", mbk.Key, mbk.Value[0], mbk.Value[1], mbk.Value[2])); }
                    Hinge.Apply(data, stock.Virt, hinges, line => log.AppendLine(line));
                    Collide.Apply(data, stock.Virt, Collide.Plan, line => log.AppendLine(line));
                    Say(90, Two.T("أكتب الملف", "Writing the file"));
                    Zft.WriteLoose(outFile, data, rsc);
                    break;
                }
                catch (TooBig e)
                {
                    if (tries >= 3) throw new Failure(Two.T("التحويل وقف: قطعة أكبر من حد اللعبة حتى بعد التخفيف (", "Conversion stopped: a part is over the game's limit even after lightening (") + e.Message + ")");
                    Console.Error.WriteLine("made again, lighter: " + e.Message);
                    Say(10, Two.T("قطعة طلعت أكبر من حد اللعبة: أخففها أكثر وأعيد", "A part came out over the game's limit: lightening it more and trying again"));
                    double scale = (job.ContainsKey("scale") ? Num(job["scale"]) : 1.0) * 0.7;
                    if (job.ContainsKey("size")) Size = Num(job["size"]);
                    Prep(work, carName, job.ContainsKey("flip") && (bool)job["flip"], job.ContainsKey("stretch") && (bool)job["stretch"], scale, true);
                    job = ReadJson(jobFile);
                }
            }
            // The car's other files: what the game draws when the car is not the player's own or is further away. They
            // get the same body, lighter, and the same wheel bones; without them the car turns back into the game's
            // own a few metres off.
            var files = new List<string> { outFile };
            if (tex != null)
            {
                Say(91, Two.T("أكتب صور الموتر", "Writing the model's pictures"));
                Carriers.Write(sheetFile, Carriers.All().First(c => c.Name == tex.Carrier), GameTex.Build(tex.Sheet.Picture));
                files.Add(sheetFile);
            }
            else if (File.Exists(sheetFile)) File.Delete(sheetFile);
            foreach (string suffix in new[] { "_mid", "" })
            {
                string other = listed == null ? null : Extract(Game(), listed, suffix, false);
                if (other == null) continue;
                Say(suffix == "_mid" ? 92 : 94, Two.T("أجهز شكل السيارة من بعيد", "Making the car's far shape"));
                string path = Path.Combine(work, other + ".zft");
                if (Further(other, path, LoadMesh(Path.Combine(work, "model.mesh")), axles, flatY, log, tex, cage, hinges)) files.Add(path);
            }
            File.WriteAllText(Path.Combine(work, "build.log"), log.ToString(), new UTF8Encoding(false));
            var done = new Dictionary<string, object> { { "file", outFile }, { "size", new FileInfo(outFile).Length }, { "car", carName }, { "files", files.Select(Path.GetFileName).ToArray() } };
            if (newName != null)
            {
                Say(95, Two.T("أركبها كسيارة جديدة", "Installing it as a new car"));
                string dll = CarsVI.ModFiles.Dll;
                if (!File.Exists(dll)) throw new Failure(Two.T("ما لقيت ملف المود (package\\CarsVIMod.dll) جنب البرنامج", "The mod file (package\\CarsVIMod.dll) was not found beside the app"));
                // its three shapes: the converted ones, and the game car's own for one that was not made
                var models = new Dictionary<string, string>();
                foreach (string suffix in NewCars.Suffixes)
                {
                    string made = files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), carName + suffix + ".zft", StringComparison.OrdinalIgnoreCase));
                    if (made == null)
                    {
                        string stockName = Extract(Game(), listed, suffix, false);
                        if (stockName == null) throw new Failure(Two.T("ما لقيت ملف السيارة ", "Could not find the file of the car ") + carName + suffix + Two.T(" في اللعبة: ما تنفع كأساس لسيارة جديدة", " in the game: it cannot be the base of a new car"));
                        Stock st = LoadStock(stockName);
                        made = Path.Combine(work, "stock" + suffix + ".zft");
                        Zft.WriteLoose(made, st.Data, st.Rsc);
                        log.AppendLine("the game car's own file is used for " + carName + suffix);
                    }
                    models[suffix] = made;
                }
                GarageFit.Hang.Clear();
                // the car's own files, made from the model alone; should that fail, those with the game car's as their base serve
                if (Environment.GetEnvironmentVariable("CZFT_OLDWAY") == null)
                    try
                    {
                        Say(97, Two.T("أبني ملفات السيارة من الصفر", "Building the car's files from scratch"));
                        GarageZones.Looks.Clear(); models = Scratch.Make(work, job, (own, bones, mesh, say) => GarageFit.Make(Game(), Data, listed, NewCars.MainRecord(Game(), Data, listed.Name), own, bones, mesh, say), carName, farName, name, newName, models, tex != null ? tex.Sheet : null, tex != null ? tex.Carrier : 0,
                            new HashSet<string>(hinges != null ? hinges.Keys : (IEnumerable<string>)new string[0]), s => log.AppendLine(s));
                    }
                    catch (Exception e)
                    {
                        GarageFit.Hang.Clear(); log.AppendLine("the car's own files could not be made, the game car's serve as their base: " + e);
                        if (Environment.GetEnvironmentVariable("CZFT_NEWONLY") != null) { File.WriteAllText(Path.Combine(work, "build.log"), log.ToString(), new UTF8Encoding(false)); throw; }
                    }
                UntilClosed(install);
                string where;
                try { where = NewCars.Install(Game(), Data, modsDirs, listed, newName, asNew, models, tex != null ? sheetFile : null, s => log.AppendLine(s)); }
                finally { File.WriteAllText(Path.Combine(work, "build.log"), log.ToString(), new UTF8Encoding(false)); }
                foreach (string mods in modsDirs)
                {
                    string dllTarget = Path.Combine(mods, "CarsVIMod.dll");
                    CarsVI.ModFiles.Put(mods);
                }
                foreach (string mods in modsDirs)
                {
                    string info = Path.Combine(mods, "CarsVIMod", "cars", NewCars.Folder, newName, "car.txt");
                    if (File.Exists(info)) File.AppendAllText(info, MadeLines(work, ReadJson(jobFile), carName), new UTF8Encoding(false));
                }
                // the model's own rims, for the garage and on the car (a car is whole without them: what goes wrong is only told)
                try
                {
                    string src = Str(ReadJson(Path.Combine(work, "probe_result.json")), "source"); if (string.IsNullOrEmpty(src) || !File.Exists(src)) src = Long(src);
                    quiet = true; Measures rm; CarModel rmodel = CarModel.Load(src, Say); rm = Roles.Study(rmodel); quiet = false; Say(98, Two.T("أضيف جنوط السيارة للقراج", "Adding the car's rims to the garage"));
                    done["rim"] = Rims.OfCar(Game(), Data, modsDirs, rmodel, rm, newName, asNew, src, Over, s => log.AppendLine(s)) ?? "";
                }
                catch (Exception e) { done["rim"] = ""; log.AppendLine("the car's rims: " + e); }
                finally { quiet = false; try { File.WriteAllText(Path.Combine(work, "build.log"), log.ToString(), new UTF8Encoding(false)); } catch { } }
                // made again on another game car: its name is another, the car it was goes
                if (Over != null && Over != newName) NewCars.Remove(Game(), Data, modsDirs, new[] { Over });
                done["installed"] = where; done["new"] = newName; done["hash"] = "0x" + Hashes.Name64(newName).ToString("X16");
            }
            else if (install != null)
            {
                UntilClosed(install);
                Say(95, archive ? Two.T("أركبها داخل ملفات اللعبة", "Installing it inside the game's files") : Two.T("أركبها في اللعبة", "Installing it in the game"));
                // The runner's mods folder, whatever the runner is called (Runners.cs); each one, if there are two.
                var all = modsDirs;
                if (all.Count == 0) throw new Failure(Two.T("ما لقيت لانشر للعبة ولا مجلد mods في: ", "No game runner and no mods folder in: ") + install);
                string dll = CarsVI.ModFiles.Dll;
                if (!File.Exists(dll)) throw new Failure(Two.T("ما لقيت ملف المود (package\\CarsVIMod.dll) جنب البرنامج", "The mod file (package\\CarsVIMod.dll) was not found beside the app"));
                string target = null;
                var loose = files;
                if (archive)
                {
                    // The second way: the car's files inside the game's own archive (Install.cs). Its pictures
                    // still go through the loader, which also makes the game take the changed archive.
                    if (listed == null) throw new Failure(Two.T("ما أعرف مجموعة هالسيارة في ملفات اللعبة: ركّبها بالطريقة العادية", "This car's group in the game's files is not known: install it the normal way"));
                    Ready(install);
                    var inside = files.Where(f => f.EndsWith(".zft", StringComparison.OrdinalIgnoreCase)).ToList();
                    try { target = GameFiles.Install(Game(), Data, listed.Group, carName, inside, s => log.AppendLine(s), s => Say(96, s)); }
                    finally { File.WriteAllText(Path.Combine(work, "build.log"), log.ToString(), new UTF8Encoding(false)); }
                    loose = files.Where(f => !inside.Contains(f)).ToList();
                }
                foreach (string mods in all)
                {
                    Directory.CreateDirectory(Path.Combine(mods, "CarsVIMod", "cars"));
                    if (target == null) target = Path.Combine(mods, "CarsVIMod", "cars", name + ".zft");
                    // the car's other files from an earlier conversion would keep its wheels moved, and its pictures
                    // would go on being handed to the game; loose files of a car now inside the archive would be
                    // handed to the game in place of the archive's
                    foreach (string suffix in new[] { ".zft", "_mid.zft", "_hi.zft", ".ctex" })
                    {
                        string old = Path.Combine(mods, "CarsVIMod", "cars", carName + suffix);
                        if (File.Exists(old) && !loose.Any(f => Path.GetFileName(f) == Path.GetFileName(old))) File.Delete(old);
                    }
                    foreach (string f in loose) File.Copy(f, Path.Combine(mods, "CarsVIMod", "cars", Path.GetFileName(f)), true);
                    if (!archive) File.WriteAllText(Path.Combine(mods, "CarsVIMod", "cars", carName + ".czft"), MadeLines(work, ReadJson(jobFile), carName), new UTF8Encoding(false));
                    if (archive)
                        File.WriteAllText(Path.Combine(mods, "CarsVIMod", "cars", GameFiles.Marker), "Czft put cars inside the game's own archive (levels.rpf).\r\n"
                            + "While this file is here CarsVIMod.dll makes the game take the changed archive. Czft removes it when it puts the game's own file back.\r\n", new UTF8Encoding(false));
                    string dllTarget = Path.Combine(mods, "CarsVIMod.dll");
                    CarsVI.ModFiles.Put(mods);
                }
                done["installed"] = target;
                if (archive) done["archive"] = true;
            }
            Say(100, Two.T("خلص", "Done"));
            Result(done);
        }
    }
}
