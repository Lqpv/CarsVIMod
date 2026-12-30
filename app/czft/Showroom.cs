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
using System.Drawing.Drawing2D;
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
        readonly Dictionary<string, Image> showSmall = new Dictionary<string, Image>();      // the same pictures, at the size of a tile
        readonly HashSet<string> showAsked = new HashSet<string>();
        int showState;                      // 0 not read yet, 1 reading, 2 read, 3 could not be read
        int showScroll, showAt;             // the first tile of the strip, and the car on the page
        string showNote = "", showGetting;  // the car being downloaded (its id), or null
        int showPct;
        string pendingNames;                // the pieces' names of a showroom car, for the work folder it is about to get
        const int ShowTiles = 5;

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
                    else { showCars.Clear(); showCars.AddRange(list); showState = 2; showScroll = 0; showAt = 0; }
                    Invalidate();
                }));
            });
        }

        // One of the car's pictures (small: at the size of a tile), or null while it is on its way (asked for once).
        Image ShowPic(ShowCar c, int at, bool small)
        {
            if (at < 0 || at >= c.Pictures.Count) return null;
            string key = c.Id + "#" + at; Image img;
            if ((small ? showSmall : showPics).TryGetValue(key, out img)) return img;
            if (!showAsked.Add(key)) return null;
            string address = c.Pictures[at];
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image got = null, tile = null;
                try
                {
                    // (kept under the picture's own name: a picture that was changed in the list has a new name and is fetched anew)
                    string file = Path.Combine(ShowDir, c.Id, ShowSafe(Path.GetFileName(address.Replace('\\', '/'))));
                    if (!File.Exists(file) || new FileInfo(file).Length == 0) ShowFetch(address, file, null);
                    using (var m = new MemoryStream(File.ReadAllBytes(file))) using (var raw = Image.FromStream(m)) got = new Bitmap(raw);
                    tile = new Bitmap(got, 384, Math.Max(1, 384 * got.Height / got.Width));
                }
                catch { }
                BeginInvoke(new Action(() => { showPics[key] = got; showSmall[key] = tile; Invalidate(); }));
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

        // A picture that fills its frame, cut at the sides it runs over.
        void ShowFrame(Graphics g, Image img, RectangleF r, float rad, string none)
        {
            Fill(g, r, rad, A(255, 12, 12, 14));
            if (img == null) { Txt(g, none, F(13, false), A(110, 255, 255, 255), r, 1); return; }
            float k = Math.Max(r.Width / img.Width, r.Height / img.Height), sw = r.Width / k, sh = r.Height / k;
            var st = g.Save(); var real = Real(r);
            using (var path = Round(r, rad)) g.SetClip(path);
            Upright(g, () => g.DrawImage(img, real, new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel));
            g.Restore(st);
        }

        // An arrow in a round button. `on` points to the page's end (left in Arabic), the way the list goes.
        void ShowArrow(Graphics g, string id, RectangleF r, bool on, Action act)
        {
            Fill(g, r, r.Width / 2, Hov(id) ? A(235, 70, 70, 74) : A(170, 12, 12, 14));
            Border(g, r, r.Width / 2, A(60, 255, 255, 255));
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = on ? 3 : -3;
            using (var pen = new Pen(Color.White, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx + d, cy - 6), new PointF(cx - d, cy), new PointF(cx + d, cy + 6) });
            AddHot(id, r, act);
        }

        // The page: the picked car, large, with its notes beside it, and every car in a strip below.
        void DrawShowroom(Graphics g)
        {
            // laid out like the other pages and drawn larger, about the middle of the window, with its hot places
            const float k = 1.2f, cx = W / 2f, cy = 395;
            var st = g.Save(); int from = hots.Count;
            g.TranslateTransform(cx, cy); g.ScaleTransform(k, k); g.TranslateTransform(-cx, -cy);
            DrawShowPage(g);
            g.Restore(st);
            for (int i = from; i < hots.Count; i++) { var r = hots[i].Rect; hots[i].Rect = new RectangleF(cx + (r.X - cx) * k, cy + (r.Y - cy) * k, r.Width * k, r.Height * k); }
        }

        void DrawShowPage(Graphics g)
        {
            var card = M(24, 74, 952, 530);
            Fill(g, card, 16, A(240, 17, 17, 19));
            Border(g, card, 16, A(34, 255, 255, 255));
            Txt(g, Two.T("المعرض", "Gallery"), F(22, true), Color.White, M(44, 84, 200, 36));
            bool said = showNote != "" && showState == 2;
            Txt(g, said ? showNote : Two.T("سيارات من تصميمي، مجرّبة في اللعبة", "Cars of my design, tried in the game"), F(13, said), A(said ? 235 : 160, 255, 255, 255), M(150, 86, 640, 34));
            var re = M(826, 85, 130, 32);
            Fill(g, re, 16, Hov("showre") ? A(235, 55, 55, 57) : A(200, 28, 28, 30));
            Border(g, re, 16, A(60, 255, 255, 255));
            Txt(g, Two.T("حدّث القائمة", "Refresh"), F(13, true), Color.White, re, 1);
            AddHot("showre", re, () => { if (showGetting == null) { showNote = ""; showAsked.Clear(); showPics.Clear(); showSmall.Clear(); ShowLoad(true); Invalidate(); } });

            if (showState == 0) ShowLoad(false);
            if (showState != 2 || showCars.Count == 0)
            {
                string big = showState == 3 ? Two.T("القائمة ما انقرت", "The list could not be read") : showState == 2 ? Two.T("ما فيه سيارات في المعرض للحين", "No cars in the gallery yet") : Two.T("أقرا قائمة المعرض ...", "Reading the gallery list ...");
                Txt(g, big, F(20, true), A(220, 255, 255, 255), M(24, 280, 952, 34), 1);
                if (showState == 3) Txt(g, Two.T("تأكد من النت واضغط «حدّث القائمة»", "Check your internet and press \"Refresh\""), F(14, false), A(160, 255, 255, 255), M(24, 318, 952, 26), 1);
                Txt(g, showNote, F(13, false), A(225, 255, 255, 255), M(44, 572, 912, 26), 1);
                return;
            }
            showAt = Math.Max(0, Math.Min(showAt, showCars.Count - 1));
            DrawShowCar(g, showCars[showAt]);
            DrawShowStrip(g);
        }

        void DrawShowCar(Graphics g, ShowCar c)
        {
            c.Shown = Math.Max(0, Math.Min(c.Shown, c.Pictures.Count - 1));
            var pr = M(44, 126, 592, 333);
            ShowFrame(g, ShowPic(c, c.Shown, false) ?? ShowPic(c, c.Shown, true), pr, 14, c.Pictures.Count == 0 ? Two.T("بدون صورة", "No picture") : "...");
            Border(g, pr, 14, A(40, 255, 255, 255));
            if (c.Pictures.Count > 1)
            {
                AddHot("showpic", pr, () => { c.Shown = (c.Shown + 1) % c.Pictures.Count; });
                // its other pictures, along the foot of the large one
                int n = Math.Min(6, c.Pictures.Count);
                float w = 74, gap = 8, all = n * w + (n - 1) * gap;
                Fill(g, M(44 + (592 - all) / 2 - 8, 399, all + 16, 54), 12, A(150, 8, 8, 10));
                for (int i = 0; i < n; i++)
                {
                    int at = i; string id = "showth" + i;
                    var t = M(44 + (592 - all) / 2 + i * (w + gap), 405, w, 42);
                    ShowFrame(g, ShowPic(c, i, true), t, 7, "");
                    if (i != c.Shown) Fill(g, t, 7, A(Hov(id) ? 20 : 110, 0, 0, 0));
                    Border(g, t, 7, A(i == c.Shown ? 255 : 60, 255, 255, 255), i == c.Shown ? 2 : 1);
                    AddHot(id, t, () => { c.Shown = at; });
                }
            }

            const float x = 654, iw = 302;
            float size = 21;
            while (size > 13 && g.MeasureString(Two.S(c.Title), F(size, true)).Width > iw) size -= 1;
            Txt(g, c.Title, F(size, true), Color.White, M(x, 126, iw, 32), 0, false, true);
            string by = (c.Credit != "" ? Two.T("الموديل: ", "Model: ") + c.Credit : "") + (c.License != "" ? "  ·  " + c.License : "");
            bool link = c.Page.StartsWith("https://");
            float small = 11.5f;
            while (small > 8.5f && g.MeasureString(Two.S(by), F(small, false)).Width > iw - 2) small -= 0.5f;
            Txt(g, by, F(small, false), A(link && Hov("showby") ? 235 : 145, 255, 255, 255), M(x, 158, iw, 20));
            if (link) { string page0 = c.Page; AddHot("showby", M(x, 158, iw, 20), () => { try { System.Diagnostics.Process.Start(page0); } catch { } }); }
            Fill(g, M(x, 186, iw, 1), 0, A(30, 255, 255, 255));

            // the notes, as large as they fit
            float top = 0, line = 13.5f;
            const float room = 196;
            for (; line > 10.5f; line -= 0.5f)
            {
                top = 0;
                foreach (string s in c.Notes) top += g.MeasureString(Two.S(s), F(line, false), new SizeF(iw - 16, 1000)).Height + 6;
                if (top <= room) break;
            }
            top = 194;
            foreach (string s in c.Notes)
            {
                float h = g.MeasureString(Two.S(s), F(line, false), new SizeF(iw - 16, 1000)).Height + 1;
                if (top + h > 194 + room + 8) break;
                Fill(g, M(x + 2, top + line * 0.72f, 5, 5), 2.5f, A(170, 255, 255, 255));
                Txt(g, s, F(line, false), A(212, 255, 255, 255), M(x + 14, top, iw - 14, h + 4), 0, true);
                top += h + 5;
            }

            bool have = ShowHas(c), mine = showGetting == c.Id;
            string foot = (have ? Two.T("نازل عندك", "Downloaded") : ShowSize(c.Size)) + (c.Tested != "" ? "   ·   " + Two.T("مجرّبة على ", "Tested on ") + c.Tested : "");
            Txt(g, foot, F(11.5f, false), A(145, 255, 255, 255), M(x, 392, iw, 20));
            var b = M(x, 415, iw, 44);
            if (mine)
            {
                Fill(g, b, 12, A(220, 34, 34, 37));
                if (showPct > 2) Fill(g, new RectangleF(b.Right - b.Width * showPct / 100f, b.Y, b.Width * showPct / 100f, b.Height), 12, A(130, Violet.R, Violet.G, Violet.B));
                Txt(g, showPct + "%", F(15, true), Color.White, b, 1);
            }
            else
            {
                bool wait = showGetting != null;
                if (wait) Fill(g, b, 12, A(255, 53, 53, 55)); else Grad(g, b, 12, Violet, Pink, 0f);
                if (Hov("showget")) Fill(g, b, 12, A(40, 255, 255, 255));
                Txt(g, have ? Two.T("افتح في المحرر", "Open in editor") : Two.T("نزّل وافتح في المحرر", "Download and open"), F(16, true), wait ? A(150, 255, 255, 255) : Theme.OnAccent, b, 1);
                if (!wait) AddHot("showget", b, () => ShowGet(c));
            }
        }

        void DrawShowStrip(Graphics g)
        {
            int n = showCars.Count; const float w = 176, h = 122, y = 472; const float gap = (912 - ShowTiles * w) / (ShowTiles - 1);
            showScroll = Math.Max(0, Math.Min(showScroll, Math.Max(0, n - ShowTiles)));
            for (int i = 0; i < ShowTiles && showScroll + i < n; i++)
            {
                int at = showScroll + i; ShowCar c = showCars[at]; string id = "showcar" + at; bool on = at == showAt;
                var r = M(44 + i * (w + gap), y, w, h);
                Fill(g, r, 11, on ? A(255, 52, 52, 56) : Hov(id) ? A(220, 40, 40, 43) : A(150, 28, 28, 30));
                var p = M(44 + i * (w + gap) + 5, y + 5, w - 10, 88);
                ShowFrame(g, ShowPic(c, 0, true), p, 8, c.Pictures.Count == 0 ? Two.T("بدون صورة", "No picture") : "...");
                if (!on && !Hov(id)) Fill(g, p, 8, A(70, 0, 0, 0));
                Border(g, r, 11, A(on ? 230 : 30, 255, 255, 255), on ? 1.6f : 1);
                float size = 12.5f;
                while (size > 9.5f && g.MeasureString(Two.S(c.Title), F(size, on)).Width > w - 10) size -= 0.5f;
                Txt(g, c.Title, F(size, on), A(on ? 255 : 200, 255, 255, 255), M(44 + i * (w + gap) + 4, y + 95, w - 8, 24), 1, false, true);
                AddHot(id, r, () => { showAt = at; if (showGetting == null) showNote = ""; });
            }
            if (showScroll > 0) ShowArrow(g, "showback", M(30, y + 32, 32, 32), false, () => { showScroll--; });
            if (showScroll + ShowTiles < n) ShowArrow(g, "shownext", M(938, y + 32, 32, 32), true, () => { showScroll++; });
        }
    }
}
