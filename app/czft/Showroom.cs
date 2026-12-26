// The showroom: cars that were tried in the game, each with its pictures and notes, kept in a list on GitHub
// (https://github.com/Lqpv/CarsVIMod-Showroom, index.json). The user picks one: only that car's model is downloaded
// (checked against the SHA-256 the list gives), and it opens in the editor with the settings it was tried with, ready
// to be put in the game. Nothing of the game's own files is ever in the list: a car is its model and its settings,
// and the program builds it on the user's own game.
//
// For trying the page without the network: the folder named by CARSVI_SHOWROOM is read in place of the list's
// address (index.json in it, and every address in the list that is not a web address is a file of that folder).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Czft
{
    partial class App
    {
        const string ShowBase = "https://raw.githubusercontent.com/Lqpv/CarsVIMod-Showroom/main/";
        const string ShowPage = "https://github.com/Lqpv/CarsVIMod-Showroom";

        // One file of a car's model. A model is one file (glb, a dlc.rpf) or several that go together under their own
        // names (a GTA V car: car.yft, car_hi.yft, car.ytd, car+hi.ytd); the first is the one the editor opens.
        class ShowPart { public string File, Model, Sha; public long Size; }

        class ShowCar
        {
            public List<ShowPart> Files = new List<ShowPart>();
            public string Open = "";        // a model that comes as a zip: the file inside it that the editor opens
            public string Id, Title, Credit, License, Page, Model, File, Sha, Tested, Names;
            public long Size;
            public List<string> Notes = new List<string>(), Pictures = new List<string>();
            public Dictionary<string, string> Made = new Dictionary<string, string>();
            public int Shown;               // which of its pictures is on the page
        }

        readonly List<ShowCar> showCars = new List<ShowCar>();
        readonly Dictionary<string, Image> showPics = new Dictionary<string, Image>();
        readonly HashSet<string> showAsked = new HashSet<string>();
        int showState;                      // 0 not read yet, 1 reading, 2 read, 3 could not be read
        int showScroll;
        string showNote = "", showGetting;  // the car being downloaded (its id), or null
        int showPct;
        string pendingNames;                // the pieces' names of a showroom car, for the work folder it is about to get
        const int ShowRows = 2;
        const float ShowH = 200, ShowTop = 160;

        static string ShowDir { get { return Path.Combine(DataDir, "showroom"); } }
        static string ShowRoot { get { string e = Environment.GetEnvironmentVariable("CARSVI_SHOWROOM"); return string.IsNullOrEmpty(e) ? ShowBase : e; } }

        // An address of the list: a web address as it is (https only), anything else a file beside the list.
        static string ShowUrl(string a)
        {
            if (a.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return a;
            if (a.Contains("://") || a.Contains("..") || Path.IsPathRooted(a)) throw new InvalidDataException(Two.T("عنوان غير مقبول في قائمة المعرض", "An address in the gallery list is not allowed"));
            string root = ShowRoot;
            return root.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? root + a : Path.Combine(root, a.Replace('/', Path.DirectorySeparatorChar));
        }

        // A name from the list as a file name of ours: nothing but letters, digits, dot, dash, underscore.
        static string ShowSafe(string s, bool plus = false)
        {
            string n = new string((s ?? "").Where(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_' || (plus && c == '+')).ToArray()).TrimStart('.');
            if (n.Length == 0 || n.Length > 120) throw new InvalidDataException(Two.T("اسم غير مقبول في قائمة المعرض", "A name in the gallery list is not allowed"));
            return n;
        }

        internal static void ShowFetch(string address, string to, Action<int> progress)
        {
            string from = ShowUrl(address);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            string part = to + ".part";
            if (!from.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { File.Copy(from, part, true); }
            else
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;        // TLS 1.2
                var req = (HttpWebRequest)WebRequest.Create(from);
                req.UserAgent = "CarsVIMod";
                req.Timeout = 30000; req.ReadWriteTimeout = 60000;
                using (var res = (HttpWebResponse)req.GetResponse())
                using (var s = res.GetResponseStream())
                using (var o = new FileStream(part, FileMode.Create, FileAccess.Write))
                {
                    long all = res.ContentLength, got = 0; int n, last = -1; var buf = new byte[1 << 16];
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        o.Write(buf, 0, n); got += n;
                        int pct = all > 0 ? (int)(got * 100 / all) : 0;
                        if (progress != null && pct != last) { last = pct; progress(pct); }
                    }
                }
            }
            if (File.Exists(to)) File.Delete(to);
            File.Move(part, to);
        }

        internal static string Sha256Of(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        static string ShowStr(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; }

        void ShowLoad(bool again)
        {
            if (showState == 1 || (showState == 2 && !again)) return;
            showState = 1; showNote = "";
            ThreadPool.QueueUserWorkItem(delegate
            {
                var list = new List<ShowCar>(); string err = null;
                try
                {
                    string file = Path.Combine(ShowDir, "index.json");
                    ShowFetch("index.json", file, null);
                    var root = new JavaScriptSerializer { MaxJsonLength = 4 << 20 }.Deserialize<Dictionary<string, object>>(File.ReadAllText(file, Encoding.UTF8));
                    foreach (object o in (IEnumerable)root["cars"])
                    {
                        var c = (Dictionary<string, object>)o;
                        var car = new ShowCar
                        {
                            Id = ShowSafe(ShowStr(c, "id")), Title = ShowStr(c, "title"), Credit = ShowStr(c, "credit"), License = ShowStr(c, "license"), Page = ShowStr(c, "page"),
                            Model = ShowStr(c, "model"), File = ShowStr(c, "file"), Sha = ShowStr(c, "sha256").ToLowerInvariant(), Tested = ShowStr(c, "tested"), Names = ShowStr(c, "names")
                        };
                        long.TryParse(ShowStr(c, "size"), out car.Size);
                        car.Open = ShowStr(c, "open");
                        object v;
                        if (c.TryGetValue("notes", out v) && v is IEnumerable && !(v is string)) foreach (object n in (IEnumerable)v) car.Notes.Add(Convert.ToString(n));
                        if (c.TryGetValue("notes_en", out v) && v is IEnumerable && !(v is string)) { int k = 0; foreach (object n in (IEnumerable)v) { if (k < car.Notes.Count) car.Notes[k] = Two.T(car.Notes[k], Convert.ToString(n)); k++; } }
                        if (c.TryGetValue("pictures", out v) && v is IEnumerable && !(v is string)) foreach (object n in (IEnumerable)v) car.Pictures.Add(Convert.ToString(n));
                        if (c.TryGetValue("made", out v) && v is Dictionary<string, object>) foreach (var kv in (Dictionary<string, object>)v) car.Made[kv.Key] = Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                        // a model of several files lists them in "files"; a model of one file is the car's own "file"
                        if (c.TryGetValue("files", out v) && v is IEnumerable && !(v is string))
                            foreach (object fo in (IEnumerable)v)
                            {
                                var fd = fo as Dictionary<string, object>;
                                if (fd == null) continue;
                                var part = new ShowPart { File = ShowSafe(ShowStr(fd, "file"), true), Model = ShowStr(fd, "model"), Sha = ShowStr(fd, "sha256").ToLowerInvariant() };
                                long.TryParse(ShowStr(fd, "size"), out part.Size);
                                car.Files.Add(part);
                            }
                        if (car.Files.Count == 0) car.Files.Add(new ShowPart { File = ShowSafe(car.File), Model = car.Model, Sha = car.Sha, Size = car.Size });
                        else if (car.Files.Count > 16 || car.Files.Select(f => f.File.ToLowerInvariant()).Distinct().Count() != car.Files.Count) continue;
                        // (a car with a file that is not checked is not offered)
                        if (car.Files.Any(f => f.Sha.Length != 64 || f.Model == "")) continue;
                        car.File = car.Files[0].File; car.Size = car.Files.Sum(f => f.Size);
                        list.Add(car);
                    }
                }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    if (err != null) { showState = 3; showNote = Two.T("ما قدرت أقرا قائمة المعرض: ", "The gallery list could not be read: ") + err; }
                    else { showCars.Clear(); showCars.AddRange(list); showState = 2; showScroll = 0; }
                    Invalidate();
                }));
            });
        }

        // The car's picture, or null while it is on its way (asked for once).
        Image ShowPic(ShowCar c)
        {
            if (c.Pictures.Count == 0) return null;
            int at = Math.Max(0, Math.Min(c.Pictures.Count - 1, c.Shown));
            string key = c.Id + "#" + at; Image img;
            if (showPics.TryGetValue(key, out img)) return img;
            if (!showAsked.Add(key)) return null;
            string address = c.Pictures[at];
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image got = null;
                try
                {
                    // (kept under the picture's own name: a picture that was changed in the list has a new name and is fetched anew)
                    string file = Path.Combine(ShowDir, c.Id, ShowSafe(Path.GetFileName(address.Replace('\\', '/'))));
                    if (!File.Exists(file) || new FileInfo(file).Length == 0) ShowFetch(address, file, null);
                    using (var m = new MemoryStream(File.ReadAllBytes(file))) using (var raw = Image.FromStream(m)) got = new Bitmap(raw);
                }
                catch { }
                BeginInvoke(new Action(() => { showPics[key] = got; Invalidate(); }));
            });
            return null;
        }

        static string ShowSize(long bytes) { return bytes <= 0 ? "" : bytes >= 1 << 20 ? (bytes / 1048576.0).ToString("0") + Two.T(" ميجا", " MB") : (bytes / 1024.0).ToString("0") + Two.T(" كيلو", " KB"); }

        string ShowFile(ShowCar c, ShowPart f) { return Path.Combine(ShowDir, c.Id, f.File); }
        string ShowFile(ShowCar c) { return ShowFile(c, c.Files[0]); }
        bool ShowHas(ShowCar c) { return c.Files.All(f => File.Exists(ShowFile(c, f))); }

        // Downloads the car's model (once; every file of it), checks it, and opens it in the editor with the settings
        // it was tried with.
        void ShowGet(ShowCar c)
        {
            if (busy || showGetting != null) return;
            if (ShowHas(c)) { ShowOpen(c); return; }
            showGetting = c.Id; showPct = 0; showNote = Two.T("أنزّل ", "Downloading ") + c.Title + " ...";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try
                {
                    long all = Math.Max(1, c.Files.Sum(f => f.Size)), before = 0;
                    foreach (ShowPart f in c.Files)
                    {
                        string file = ShowFile(c, f); long done = before, size = f.Size;
                        if (!File.Exists(file))
                        {
                            ShowFetch(f.Model, file + ".new", pct =>
                            {
                                int total = (int)((done + size * pct / 100) * 100 / all);
                                if (total != showPct) { showPct = total; BeginInvoke(new Action(Invalidate)); }
                            });
                            if (Sha256Of(file + ".new") != f.Sha) { File.Delete(file + ".new"); throw new InvalidDataException(Two.T("الملف ", "The file ") + f.File + Two.T(" اللي نزل مو مطابق للي في القائمة، انحذف", " that came down does not match the list, and was deleted")); }
                            File.Move(file + ".new", file);
                        }
                        before += f.Size;
                    }
                }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    showGetting = null;
                    if (err != null) { showNote = Two.T("ما نزل ", "Not downloaded: ") + c.Title + ": " + err; Invalidate(); return; }
                    showNote = "";
                    ShowOpen(c);
                }));
            });
        }

        static readonly string[] ShowModels = { ".glb", ".gltf", ".obj", ".yft", ".ydr", ".rpf" };

        // A model that came as a zip: its files into a folder of the car's own (once per zip), and the one to open.
        // Only plain names inside that folder are written, and no more than a model can be.
        string ShowUnzip(ShowCar c, string zip)
        {
            string dir = Path.Combine(ShowDir, c.Id, "model"), mark = Path.Combine(dir, ".from");
            string sha = c.Files[0].Sha;
            if (!File.Exists(mark) || File.ReadAllText(mark) != sha)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
                using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
                {
                    if (z.Entries.Count > 2000 || z.Entries.Sum(e => e.Length) > 3L << 30) throw new InvalidDataException(Two.T("الملف المضغوط أكبر من موديل", "The zip is bigger than a model"));
                    foreach (var e in z.Entries)
                    {
                        if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) continue;
                        string rel = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                        if (rel.Contains("..") || rel.Contains(":") || Path.IsPathRooted(rel) || rel.IndexOfAny(Path.GetInvalidPathChars()) >= 0) throw new InvalidDataException(Two.T("اسم غير مقبول داخل الملف المضغوط", "A name inside the zip is not allowed"));
                        string to = Path.GetFullPath(Path.Combine(dir, rel));
                        if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Two.T("اسم غير مقبول داخل الملف المضغوط", "A name inside the zip is not allowed"));
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        using (var i = e.Open()) using (var o = new FileStream(to, FileMode.Create, FileAccess.Write)) i.CopyTo(o);
                    }
                }
                File.WriteAllText(mark, sha);
            }
            // the file the list names, or else the first model in it (a GTA V car by its plain file, not the _hi one)
            if (c.Open != "" && !c.Open.Contains("..") && !c.Open.Contains(":") && !Path.IsPathRooted(c.Open))
            {
                string named = Path.Combine(dir, c.Open.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(named)) return named;
            }
            string found = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => ShowModels.Contains(Path.GetExtension(f).ToLowerInvariant()) && !Path.GetFileNameWithoutExtension(f).EndsWith("_hi", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Length).FirstOrDefault();
            if (found == null) throw new InvalidDataException(Two.T("ما فيه موديل داخل الملف المضغوط", "There is no model inside the zip"));
            return found;
        }

        void ShowOpen(ShowCar c)
        {
            if (busy) return;
            // (a file that is not the one the list names is not opened: downloaded again)
            bool again = false;
            foreach (ShowPart f in c.Files) { string at = ShowFile(c, f); if (!File.Exists(at) || Sha256Of(at) != f.Sha) { if (File.Exists(at)) File.Delete(at); again = true; } }
            if (again) { ShowGet(c); return; }
            string file = ShowFile(c);
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try { Cursor = Cursors.WaitCursor; file = ShowUnzip(c, file); }
                catch (Exception e) { showNote = Two.T("ما انفك ملف ", "Could not unpack ") + c.Title + ": " + e.Message; Invalidate(); return; }
                finally { Cursor = Cursors.Default; }
            }
            // a GTA V model whose pictures file came under another name: told to the reader, as when the user picks it
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if ((ext == ".yft" || ext == ".ydr") && Gta5.Beside(file) == null)
            {
                ShowPart tex = c.Files.FirstOrDefault(f => f.File.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && !f.File.Contains("+"));
                try { if (tex != null) Gta5.Pick(file, ShowFile(c, tex)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            var made = new Dictionary<string, string>(c.Made);
            made["source"] = file;
            if (!made.ContainsKey("title") || made["title"] == "") made["title"] = c.Id;
            pendingNames = c.Names == "" ? null : c.Names;
            page = 0;
            Open(file, new Inst { Key = "S:" + c.Id, Car = c.Title, Info = "", Made = made });
        }

        void DrawShowroom(Graphics g)
        {
            var card = M(24, 74, 952, 530);
            Fill(g, card, 16, A(240, 17, 17, 19));
            Border(g, card, 16, A(34, 255, 255, 255));
            Txt(g, Two.T("المعرض", "Gallery"), F(22, true), Color.White, M(48, 90, 500, 34));
            Txt(g, Two.T("سيارات مجرّبة في اللعبة بصورها وملاحظاتها. اختر اللي تبيها: ينزل موديلها هي بس، وينفتح في المحرر بإعداداته جاهز للتركيب.", "Cars tried in the game, with pictures and notes. Pick one: only its model is downloaded, and it opens ready to install."), F(13, false), A(170, 255, 255, 255), M(48, 124, 760, 24));
            var re = M(826, 96, 130, 36);
            Fill(g, re, 10, Hov("showre") ? A(235, 55, 55, 57) : A(200, 28, 28, 30));
            Border(g, re, 10, A(90, 255, 255, 255));
            Txt(g, Two.T("حدّث القائمة", "Refresh"), F(14, true), Color.White, re, 1);
            AddHot("showre", re, () => { if (showGetting == null) { showAsked.Clear(); showPics.Clear(); ShowLoad(true); Invalidate(); } });

            if (showState == 0) ShowLoad(false);
            if (showState != 2 || showCars.Count == 0)
            {
                string big = showState == 3 ? Two.T("القائمة ما انقرت", "The list could not be read") : showState == 2 ? Two.T("ما فيه سيارات في المعرض للحين", "No cars in the gallery yet") : Two.T("أقرا قائمة المعرض ...", "Reading the gallery list ...");
                Txt(g, big, F(20, true), A(220, 255, 255, 255), M(24, 280, 952, 34), 1);
                if (showState == 3) Txt(g, Two.T("تأكد من النت واضغط «حدّث القائمة»", "Check your internet and press \"Refresh\""), F(14, false), A(160, 255, 255, 255), M(24, 318, 952, 26), 1);
                Txt(g, showNote, F(13, false), A(225, 255, 255, 255), M(44, 572, 912, 26), 1);
                return;
            }
            showScroll = Math.Max(0, Math.Min(showScroll, Math.Max(0, showCars.Count - ShowRows)));
            for (int i = 0; i < ShowRows && showScroll + i < showCars.Count; i++)
            {
                ShowCar c = showCars[showScroll + i];
                float y = ShowTop + i * ShowH;
                var r = M(44, y, 912, ShowH - 10);
                Fill(g, r, 12, A(150, 28, 28, 30));
                Border(g, r, 12, A(26, 255, 255, 255));

                var pr = M(56, y + 12, 296, 166);
                Fill(g, pr, 10, A(255, 12, 12, 14));
                Image img = ShowPic(c);
                if (img != null)
                {
                    // the picture fills its frame, cut at the sides it runs over
                    float k = Math.Max(pr.Width / img.Width, pr.Height / img.Height), sw = pr.Width / k, sh = pr.Height / k;
                    var st = g.Save(); var real = Real(pr);
                    using (var path = Round(pr, 10)) g.SetClip(path);
                    Upright(g, () => g.DrawImage(img, real, new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel));
                    g.Restore(st);
                }
                else Txt(g, c.Pictures.Count == 0 ? Two.T("بدون صورة", "No picture") : "...", F(13, false), A(120, 255, 255, 255), pr, 1);
                Border(g, pr, 10, A(40, 255, 255, 255));
                if (c.Pictures.Count > 1)
                {
                    Txt(g, (c.Shown + 1) + " / " + c.Pictures.Count, F(11, true), Color.White, new RectangleF(pr.X + 8, pr.Bottom - 24, 60, 18), 0, false, true);
                    ShowCar pick = c;
                    AddHot("showpic" + (showScroll + i), pr, () => { pick.Shown = (pick.Shown + 1) % pick.Pictures.Count; });
                }

                Txt(g, c.Title, F(18, true), Color.White, M(366, y + 10, 420, 30), 0, false, true);
                string notes = string.Join("\r\n", c.Notes.Select(n => "• " + n));
                Txt(g, notes, F(12, false), A(205, 255, 255, 255), M(366, y + 40, 420, 108), 0, true);
                string by = (c.Credit != "" ? Two.T("الموديل: ", "Model: ") + c.Credit : "") + (c.License != "" ? "  ·  " + c.License : "");
                Txt(g, by, F(11, false), A(140, 255, 255, 255), M(366, y + 150, 420, 20));
                if (c.Page.StartsWith("https://"))
                {
                    string page0 = c.Page;
                    AddHot("showby" + (showScroll + i), M(366, y + 150, 420, 20), () => { try { System.Diagnostics.Process.Start(page0); } catch { } });
                }

                bool have = ShowHas(c), mine = showGetting == c.Id;
                var b = M(800, y + 58, 144, 44);
                string id = "showget" + (showScroll + i);
                if (mine)
                {
                    Fill(g, b, 10, A(200, 28, 28, 30));
                    Fill(g, new RectangleF(b.Right - b.Width * showPct / 100f, b.Y, b.Width * showPct / 100f, b.Height), 10, A(120, Violet.R, Violet.G, Violet.B));
                    Txt(g, showPct + "%", F(15, true), Color.White, b, 1);
                }
                else
                {
                    Grad(g, b, 10, Violet, Pink, 0f);
                    if (Hov(id)) Fill(g, b, 10, A(30, 255, 255, 255));
                    Txt(g, have ? Two.T("افتح في المحرر", "Open in editor") : Two.T("نزّل وافتح", "Download"), F(15, true), Color.White, b, 1);
                    ShowCar pick = c;
                    AddHot(id, b, () => ShowGet(pick));
                }
                Txt(g, have ? Two.T("نازل عندك", "Downloaded") : ShowSize(c.Size), F(11.5f, false), A(150, 255, 255, 255), M(800, y + 106, 144, 20), 1);
                if (c.Tested != "") Txt(g, Two.T("مجرّبة على ", "Tested on ") + c.Tested, F(11, false), A(130, 255, 255, 255), M(800, y + 126, 144, 20), 1);
            }
            if (showCars.Count > ShowRows)
            {
                float track = ShowRows * ShowH - 10, thumb = track * ShowRows / showCars.Count, top = ShowTop + (track - thumb) * showScroll / (showCars.Count - ShowRows);
                Fill(g, M(962, ShowTop, 3, track), 1.5f, A(25, 255, 255, 255));
                Fill(g, M(962, top, 3, thumb), 1.5f, A(120, 255, 255, 255));
            }
            Txt(g, showNote, F(13, false), A(225, 255, 255, 255), M(44, 572, 912, 26), 1);
        }
    }
}
