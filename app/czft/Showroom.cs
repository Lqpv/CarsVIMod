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

        class ShowCar
        {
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
            if (a.Contains("://") || a.Contains("..") || Path.IsPathRooted(a)) throw new InvalidDataException("عنوان غير مقبول في قائمة المعرض");
            string root = ShowRoot;
            return root.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? root + a : Path.Combine(root, a.Replace('/', Path.DirectorySeparatorChar));
        }

        // A name from the list as a file name of ours: nothing but letters, digits, dot, dash, underscore.
        static string ShowSafe(string s)
        {
            string n = new string((s ?? "").Where(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_').ToArray()).TrimStart('.');
            if (n.Length == 0 || n.Length > 120) throw new InvalidDataException("اسم غير مقبول في قائمة المعرض");
            return n;
        }

        static void ShowFetch(string address, string to, Action<int> progress)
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

        static string Sha256Of(string path)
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
                            Model = ShowStr(c, "model"), File = ShowSafe(ShowStr(c, "file")), Sha = ShowStr(c, "sha256").ToLowerInvariant(), Tested = ShowStr(c, "tested"), Names = ShowStr(c, "names")
                        };
                        long.TryParse(ShowStr(c, "size"), out car.Size);
                        object v;
                        if (c.TryGetValue("notes", out v) && v is IEnumerable && !(v is string)) foreach (object n in (IEnumerable)v) car.Notes.Add(Convert.ToString(n));
                        if (c.TryGetValue("pictures", out v) && v is IEnumerable && !(v is string)) foreach (object n in (IEnumerable)v) car.Pictures.Add(Convert.ToString(n));
                        if (c.TryGetValue("made", out v) && v is Dictionary<string, object>) foreach (var kv in (Dictionary<string, object>)v) car.Made[kv.Key] = Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                        if (car.Sha.Length != 64 || car.Model == "") continue;        // (a car with no checked file is not offered)
                        list.Add(car);
                    }
                }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    if (err != null) { showState = 3; showNote = "ما قدرت أقرا قائمة المعرض: " + err; }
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

        static string ShowSize(long bytes) { return bytes <= 0 ? "" : bytes >= 1 << 20 ? (bytes / 1048576.0).ToString("0") + " ميجا" : (bytes / 1024.0).ToString("0") + " كيلو"; }

        string ShowFile(ShowCar c) { return Path.Combine(ShowDir, c.Id, c.File); }

        // Downloads the car's model (once), checks it, and opens it in the editor with the settings it was tried with.
        void ShowGet(ShowCar c)
        {
            if (busy || showGetting != null) return;
            string file = ShowFile(c);
            if (File.Exists(file)) { ShowOpen(c, file); return; }
            showGetting = c.Id; showPct = 0; showNote = "أنزّل " + c.Title + " ...";
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try
                {
                    ShowFetch(c.Model, file + ".new", pct => { if (pct != showPct) { showPct = pct; BeginInvoke(new Action(Invalidate)); } });
                    if (Sha256Of(file + ".new") != c.Sha) { File.Delete(file + ".new"); throw new InvalidDataException("الملف اللي نزل مو مطابق للي في القائمة، انحذف"); }
                    if (File.Exists(file)) File.Delete(file);
                    File.Move(file + ".new", file);
                }
                catch (Exception e) { err = e.Message; }
                BeginInvoke(new Action(() =>
                {
                    showGetting = null;
                    if (err != null) { showNote = "ما نزل " + c.Title + ": " + err; Invalidate(); return; }
                    showNote = "";
                    ShowOpen(c, file);
                }));
            });
        }

        void ShowOpen(ShowCar c, string file)
        {
            if (busy) return;
            // (a file that is not the one the list names is not opened: downloaded again)
            if (Sha256Of(file) != c.Sha) { File.Delete(file); ShowGet(c); return; }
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
            Txt(g, "المعرض", F(22, true), Color.White, M(48, 90, 500, 34));
            Txt(g, "سيارات مجرّبة في اللعبة بصورها وملاحظاتها. اختر اللي تبيها: ينزل موديلها هي بس، وينفتح في المحرر بإعداداته جاهز للتركيب.", F(13, false), A(170, 255, 255, 255), M(48, 124, 760, 24));
            var re = M(826, 96, 130, 36);
            Fill(g, re, 10, Hov("showre") ? A(235, 55, 55, 57) : A(200, 28, 28, 30));
            Border(g, re, 10, A(90, 255, 255, 255));
            Txt(g, "حدّث القائمة", F(14, true), Color.White, re, 1);
            AddHot("showre", re, () => { if (showGetting == null) { showAsked.Clear(); showPics.Clear(); ShowLoad(true); Invalidate(); } });

            if (showState == 0) ShowLoad(false);
            if (showState != 2 || showCars.Count == 0)
            {
                string big = showState == 3 ? "القائمة ما انقرت" : showState == 2 ? "ما فيه سيارات في المعرض للحين" : "أقرا قائمة المعرض ...";
                Txt(g, big, F(20, true), A(220, 255, 255, 255), M(24, 280, 952, 34), 1);
                if (showState == 3) Txt(g, "تأكد من النت واضغط «حدّث القائمة»", F(14, false), A(160, 255, 255, 255), M(24, 318, 952, 26), 1);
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
                    var st = g.Save();
                    using (var path = Round(pr, 10)) g.SetClip(path);
                    g.DrawImage(img, pr, new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel);
                    g.Restore(st);
                }
                else Txt(g, c.Pictures.Count == 0 ? "بدون صورة" : "...", F(13, false), A(120, 255, 255, 255), pr, 1);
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
                string by = (c.Credit != "" ? "الموديل: " + c.Credit : "") + (c.License != "" ? "  ·  " + c.License : "");
                Txt(g, by, F(11, false), A(140, 255, 255, 255), M(366, y + 150, 420, 20));
                if (c.Page.StartsWith("https://"))
                {
                    string page0 = c.Page;
                    AddHot("showby" + (showScroll + i), M(366, y + 150, 420, 20), () => { try { System.Diagnostics.Process.Start(page0); } catch { } });
                }

                bool have = File.Exists(ShowFile(c)), mine = showGetting == c.Id;
                var b = M(800, y + 58, 144, 44);
                string id = "showget" + (showScroll + i);
                if (mine)
                {
                    Fill(g, b, 10, A(200, 28, 28, 30));
                    Fill(g, new RectangleF(b.X, b.Y, b.Width * showPct / 100f, b.Height), 10, A(120, Violet.R, Violet.G, Violet.B));
                    Txt(g, showPct + "%", F(15, true), Color.White, b, 1);
                }
                else
                {
                    Grad(g, b, 10, Violet, Pink, 0f);
                    if (Hov(id)) Fill(g, b, 10, A(30, 255, 255, 255));
                    Txt(g, have ? "افتح في المحرر" : "نزّل وافتح", F(15, true), Color.White, b, 1);
                    ShowCar pick = c;
                    AddHot(id, b, () => ShowGet(pick));
                }
                Txt(g, have ? "نازل عندك" : ShowSize(c.Size), F(11.5f, false), A(150, 255, 255, 255), M(800, y + 106, 144, 20), 1);
                if (c.Tested != "") Txt(g, "مجرّبة على " + c.Tested, F(11, false), A(130, 255, 255, 255), M(800, y + 126, 144, 20), 1);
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
