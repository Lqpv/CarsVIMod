// Czft.exe: puts a car model (glb, gltf, obj, or a Grand Theft Auto V car: yft, dlc.rpf) into the game in the place of
// one of its cars. Drop the model on the window: Czft measures it, ranks the game's cars by how close they are in
// size, shows it fitted on the one picked, and converts it to that car's _hi.zft (and puts it in the game's
// mods\CarsVIMod\cars). The work is done by Engine.cs, in a second copy of this program (Czft.exe --engine ...): no
// Blender, no Python, nothing else to install.
//
// Updates itself from the GitHub releases (https://github.com/Lqpv/Czft/releases): downloads the release zip,
// checks it against the SHA-256 GitHub gives for it, and puts its files over these ones (data\ is kept).
//
// One borderless window, painted by hand. Built with the C# compiler that comes with Windows (.NET Framework 4.x):
// see build.cmd. Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;


namespace Czft
{
    class Release
    {
        public string Tag, ZipUrl, ZipName, ZipSha256;
        public System.Version Version;
    }

    class Hot
    {
        public string Id;
        public RectangleF Rect;
        public Action Do;
    }

    // The entry is in a class of its own, with no fields, so the two switches are set before anything touches a path:
    // without them .NET Framework refuses any path over 260 characters, and a car mod unpacked into a folder with its
    // full download name easily gets there ("the file does not exist" on a file that does).
    static class Program
    {
        internal static void Old(string[] args)
        {
            try { LongPaths(); } catch { }
            App.Start(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void LongPaths()
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        }
    }

    partial class App : Form
    {
        public const string AppVersion = "1.7.0";
        const string Repo = "Lqpv/CarsVIMod";
        const string Name_ = "CarsVIMod";
        const float W = 1280, H = 760;
        // The older pages are laid out 1000 wide: they are drawn in the middle of the window.
        static float mw = W, ox, oy;

        static readonly string AppDir = Path.GetDirectoryName(Application.ExecutablePath);
        static string DataDir = Path.Combine(AppDir, "data");
        internal static string DataPath { get { return DataDir; } }
        static string SettingsFile { get { return Path.Combine(DataDir, "settings.json"); } }

        // settings
        string game = "", bin = "";
        bool install = true;
        bool archive;                       // the second way of installing: inside the game's own levels.rpf (Install.cs)
        bool whole;                         // the picture shows the whole game car as it is, in place of the new body
        int[] hitBy = new int[4];           // the user's own changes to the collision shape, cm: front, rear, width, height
        int grip = -1, gripFrom;            // the collision shape's handle the mouse holds (front, rear, width, height), and its value at the grab
        // the number plates (front, rear): where each starts (the model's own plate, else the game car's), the user's
        // shift in cm, the one the mouse holds, and where they were last drawn
        double[][] plateBase = new double[2][]; int[] plateBy = new int[6]; int plateGrip = -1; int[] plateFrom; PointF[] plateDots = new PointF[2];
        PointF[] plateWays = new PointF[3];
        PointF gripAt, gripWay;             // where the mouse took it, and a metre of its way in the picture
        int[] hitShown = new int[4];        // the values the collision picture on screen was made with
        bool hitWaits;                      // a newer value waits for the engine to be free
        Point downAt;                       // where the button went down in the picture: a press without moving is a click
        PointF[] gripDots = new PointF[4];  // the handles in the window, as last drawn
        int hitMode;                        // the collision shape in the picture: 0 not, 1 over the body, 2 alone
        int engineDrop;                     // the user's own change to the engine's height, cm down (Bay.cs); per model
        // A new car: the game cars whose engine with gearbox and whose sound it takes (null: the car it is built
        // on), and whether nothing of the game car's own pieces stays in it.
        string motorCar, soundCar, newCarName;
        bool asNew;                         // as a car of its own beside the game's, replacing none (NewCar.cs)

        // what is on screen
        string model, work, status = "", hover;
        string measures = "";
        readonly List<Dictionary<string, object>> cars = new List<Dictionary<string, object>>();
        int selected = -1, scroll;
        int page;                           // 0 the conversion, 1 the installed cars, 2 about the ManualVI mod
        class Inst { public bool Old; public string Key, Car, Info; public Dictionary<string, string> Made; }      // Key: "L:<car>" files in mods\CarsVIMod\cars, "A:<car>" inside the game's file
        readonly List<Inst> installed = new List<Inst>();
        bool instLoaded;
        int instScroll;
        string instNote = "";               // what the page of installed cars last did
        string find = "";                   // what was typed to search the car list
        bool flip;
        string editOver, editTitle;            // the new car being made again (its folder, its name), or null
        bool keepFrame;                        // the next picture keeps this one's camera: only the model's size changed
        readonly Dictionary<string, string> lampAs = new Dictionary<string, string>();                          // the user's own word on a lamp group (Engine --lamps)
        List<Dictionary<string, object>> lampGroups = new List<Dictionary<string, object>>();                 // the model's lamp groups, as the engine told them
        List<string> pieceNames = new List<string>(), pieceTags = new List<string>();                             // the model's pieces as the preview numbers them, and the panel of each
        readonly Dictionary<string, string> tagSaid = new Dictionary<string, string>();                         // the user's own word on a piece (names.txt of the work folder)
        string tagPick = "door_dside_f"; bool tagDirty;
        readonly HashSet<string> lit = new HashSet<string>();                                                   // lamps switched on in the preview
        int detail = 100;

        string TagFile { get { return work == null ? null : Path.Combine(work, "names.txt"); } }
        void SaveTags()
        {
            try
            {
                if (TagFile == null) return;
                if (tagSaid.Count == 0) { if (File.Exists(TagFile)) File.Delete(TagFile); }
                else File.WriteAllLines(TagFile, tagSaid.Select(kv => kv.Key + "\t" + kv.Value).ToArray());
                tagDirty = false;
            }
            catch { }
        }
        void LoadTags()
        {
            tagSaid.Clear(); tagDirty = false;
            try
            {
                if (TagFile == null || !File.Exists(TagFile)) return;
                foreach (string line in File.ReadAllLines(TagFile)) { int t = line.LastIndexOf('\t'); if (t > 0) tagSaid[line.Substring(0, t)] = line.Substring(t + 1).Trim(); }
            }
            catch { }
        }                      // how much of the game car's room the model fills (Engine --detail)
        int sizePct = 100, sizeRan = 100;      // the model's size against its file's, and the size the picture shows
        // the preview: a scene the window draws itself and the mouse turns, and what the check said of this car
        Scene scene;
        Bitmap view;
        bool viewDirty, viewFine = true, dragging;
        Point dragAt;
        RectangleF viewRect;
        readonly List<PointF[]> boxLines = new List<PointF[]>();
        string grade = "", verdict = "", sizeLevel = "good";
        List<Dictionary<string, object>> notes = new List<Dictionary<string, object>>();       // what the check says: level, text, the pieces, the fixes (SelfCheck.cs)
        Dictionary<string, object> checkOld, checkNew; int[] faults = new int[0];              // for a car put in a game car's place, and for a car of its own
        int notePick = -1; bool turnedOnce;

        // The check that goes with how the car is to be installed.
        void UseCheck()
        {
            var check = install && asNew ? checkNew : checkOld; notePick = -1; notes.Clear(); if (check == null) return;
            grade = (string)check["grade"]; verdict = (string)check["title"];
            foreach (Dictionary<string, object> n in (ArrayList)check["notes"]) notes.Add(n);
            MarkNote();
        }

        static int[] Pieces(Dictionary<string, object> note) { return note.ContainsKey("of") ? ((ArrayList)note["of"]).Cast<object>().Select(Convert.ToInt32).ToArray() : new int[0]; }

        void MarkNote()
        {
            if (scene == null) return;
            int[] of = notePick >= 0 && notePick < notes.Count ? Pieces(notes[notePick]) : !(install && asNew) ? faults : new int[0];
            scene.Marks = sec == SecCheck && of.Length > 0 ? new HashSet<int>(of) : null; viewDirty = true; viewFine = true;
        }

        // One press on a note's fix.
        void FixNote(string fix)
        {
            if (busy || notePick < 0 || notePick >= notes.Count) return;
            if (fix == "lamps") { SetSec(SecLamps); return; } if (fix == "tags") { SetSec(SecTags); return; } if (fix == "plate") { SetSec(SecPlate); return; }
            if (fix == "flip") { flip = !flip; Prep(); return; }
            if (fix == "size")
            {
                System.Text.RegularExpressions.Match fit = System.Text.RegularExpressions.Regex.Match(Convert.ToString(notes[notePick]["text"]), @"(\d+)%"); SetSec(SecSize);
                if (fit.Success) { carAgain = true; SizeBy(int.Parse(fit.Groups[1].Value) - sizePct); }
                return;
            }
            foreach (int k in Pieces(notes[notePick])) if (k >= 0 && k < pieceNames.Count) tagSaid[pieceNames[k]] = fix;
            SaveTags(); Prep();
        }
        string lastFile;

        Release latest;
        bool busy;
        int percent = -1;
        float scale = 1, spin;
        readonly List<Hot> hots = new List<Hot>();
        readonly Timer anim = new Timer { Interval = 30 };
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        internal static void Start(string[] args)
        {
            if (args.Length > 0 && args[0] == "--engine")
            {
                Environment.ExitCode = Engine.Run(args.Skip(1).ToArray());
                return;
            }
            try { SetProcessDPIAware(); } catch { }
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var app = new App(args.Contains("--updated"));
            string file = args.FirstOrDefault(a => !a.StartsWith("--") && File.Exists(Engine.Long(a)));
            if (file != null) app.Shown += delegate { app.Open(file); };
            Application.Run(app);
        }

        // Inside CarsVIMod's window (its car workshop): a child of that window, sized by it; the window's own
        // buttons act on it.
        bool embedded;
        static bool embedNext;
        internal static App Embed()
        {
            embedNext = true;
            App a;
            try { a = new App(false); } finally { embedNext = false; }
            return a;
        }
        internal void Fit(Rectangle r)
        {
            scale = r.Width / W;
            Bounds = r;
            Invalidate();
        }
        internal bool Busy { get { return busy; } }
        Form Host { get { return embedded ? (TopLevelControl as Form ?? this) : this; } }

        App(bool updated)
        {
            embedded = embedNext;
            if (embedded) TopLevel = false;
            CleanOldEngine();
            PickDataDir();
            ReadSettings();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            Text = Name_ + " " + AppVersion + " - By Lqpv";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            // a small screen: the whole window, smaller
            var area = Screen.PrimaryScreen.WorkingArea;
            scale = Math.Min(scale, Math.Min(area.Width * 0.98f / W, area.Height * 0.97f / H));
            if (!embedded) ClientSize = new Size((int)(W * scale), (int)(H * scale));
            anim.Tick += delegate { spin = (spin + 0.012f) % 1f; Invalidate(); };

            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e) { if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0 || busy) return;
                if (page == 4) BeginInvoke(new Action(() => AddRims(files))); else Open(files[0]);
            };

            status = updated ? string.Format(Two.T("تحدّث البرنامج إلى v{0}", "The app was updated to v{0}"), AppVersion) : Missing() ?? Two.T("اسحب ملف الموتر على النافذة، أو اضغط على المربع وتختاره", "Drag a model file onto the window, or click the box to pick one");

        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (embedNext || embedded) return cp;
                cp.Style |= 0x20000 | 0x80000; // minimize box, system menu: the taskbar button can minimize and restore
                cp.ClassStyle |= 0x20000;      // drop shadow
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { } // rounded corners (Windows 11)
        }

        // ---- Drawing helpers (logical 1000x640 units, mirrored: the window reads right to left) -----------------
        static Color A(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }
        // the sunset's two ends (Theme.cs): every gradient of the window runs between them
        static readonly Color Violet = Theme.Accent2, Pink = Theme.Pink;
        static readonly Color Amber = Color.FromArgb(255, 180, 70);

        Font F(float px, bool bold)
        {
            string key = px + (bold ? "b" : "");
            Font f;
            if (!fonts.TryGetValue(key, out f)) fonts[key] = f = Theme.Make(px, bold ? 1 : 0);
            return f;
        }

        static RectangleF M(float x, float y, float w, float h) { return new RectangleF(ox + mw - x - w, oy + y, w, h); }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void Grad(Graphics g, RectangleF r, float rad, Color a, Color b, float angle)
        {
            using (var p = Round(r, rad)) using (var br = new LinearGradientBrush(r, a, b, angle)) g.FillPath(br, p);
        }

        static void Border(Graphics g, RectangleF r, float rad, Color c, float width = 1f, bool dashed = false)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, width))
            {
                if (dashed) pen.DashPattern = new[] { 5f, 4f };
                g.DrawPath(pen, p);
            }
        }

        // align: 0 start (right), 1 centre, 2 end (left). ltr: text that runs left to right (names, paths).
        static void Txt(Graphics g, string text, Font f, Color c, RectangleF r, int align = 0, bool wrap = false, bool ltr = false)
        {
            text = Two.S(text);
            var state = mirrored ? g.Save() : null;
            if (mirrored) { g.TranslateTransform(r.X + r.Right, 0); g.ScaleTransform(-1, 1); }        // the words stay readable, in the same box
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                if (Two.Ar && !ltr) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                int a = align;
                if (Two.Ar && ltr && a != 1) a = 2 - a;
                sf.Alignment = a == 0 ? StringAlignment.Near : a == 1 ? StringAlignment.Center : StringAlignment.Far;
                sf.LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center;
                if (!wrap) { sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip; r = new RectangleF(r.X, r.Y - 8, r.Width, r.Height + 16); }
                sf.Trimming = ltr ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter;
                g.DrawString(text, f, b, r, sf);
            }
            if (state != null) g.Restore(state);
        }

        void AddHot(string id, RectangleF r, Action a) { hots.Add(new Hot { Id = id, Rect = Real(r), Do = a }); }

        // The pages are laid out for Arabic, from the right. In English the whole page is drawn turned over, from the
        // left; Txt turns the words back, and Upright the pictures.
        static bool mirrored;
        static RectangleF Real(RectangleF r) { return mirrored ? new RectangleF(W - r.Right, r.Y, r.Width, r.Height) : r; }
        static void Upright(Graphics g, Action draw)
        {
            if (!mirrored) { draw(); return; }
            var state = g.Save();
            g.TranslateTransform(W, 0); g.ScaleTransform(-1, 1);
            mirrored = false;
            try { draw(); } finally { mirrored = true; g.Restore(state); }
        }
        bool Hov(string id) { return hover == id; }

        // The logo: a car's side on the gradient tile (also drawn for the icon by build.cmd's helper).
        public static void DrawLogo(Graphics g, RectangleF r)
        {
            using (var p = Round(r, r.Width * 0.26f))
            using (var b = new LinearGradientBrush(r, Violet, Pink, 45f))
                g.FillPath(b, p);
            float u = r.Width / 34f, x = r.X, y = r.Y;
            using (var body = new GraphicsPath())
            {
                body.AddLines(new[] {
                    new PointF(x + 5 * u, y + 22 * u), new PointF(x + 5 * u, y + 18.5f * u), new PointF(x + 8 * u, y + 16.5f * u),
                    new PointF(x + 12 * u, y + 15.5f * u), new PointF(x + 15.5f * u, y + 11.5f * u), new PointF(x + 22 * u, y + 11.5f * u),
                    new PointF(x + 25.5f * u, y + 15.5f * u), new PointF(x + 28.5f * u, y + 16.5f * u), new PointF(x + 29 * u, y + 22 * u) });
                body.CloseFigure();
                using (var wb = new SolidBrush(Color.White)) g.FillPath(wb, body);
            }
            using (var glass = new SolidBrush(Color.FromArgb(150, 110, 220))) g.FillPolygon(glass, new[] {
                new PointF(x + 14 * u, y + 15.5f * u), new PointF(x + 16.3f * u, y + 13 * u), new PointF(x + 21.3f * u, y + 13 * u), new PointF(x + 23.6f * u, y + 15.5f * u) });
            using (var tyre = new SolidBrush(Color.FromArgb(25, 25, 27)))
            using (var rim = new SolidBrush(Color.FromArgb(255, 214, 80)))
            {
                foreach (float cx in new[] { 10.5f, 23.5f })
                {
                    g.FillEllipse(tyre, x + (cx - 3.6f) * u, y + (22 - 3.6f) * u, 7.2f * u, 7.2f * u);
                    g.FillEllipse(rim, x + (cx - 1.6f) * u, y + (22 - 1.6f) * u, 3.2f * u, 3.2f * u);
                }
            }
        }

        // ---- Painting -----------------------------------------------------------------------------------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(scale, scale);
            hots.Clear();
            mirrored = !Two.Ar;
            if (mirrored) { g.TranslateTransform(W, 0); g.ScaleTransform(-1, 1); }
            DrawBackground(g);
            if (page == 0) DrawEditor(g);
            else
            {
                mw = 1000; ox = (W - 1000) / 2; oy = 56;
                if (page == 1) DrawInstalled(g); else if (page == 3) DrawShowroom(g); else if (page == 4) DrawRims(g); else DrawManual(g);
                mw = W; ox = 0; oy = 0;
            }
            DrawTopBar(g);
            DrawFooter(g);
        }

        void DrawBackground(Graphics g)
        {
            var body = new RectangleF(0, 0, W, H);
            using (var b = new LinearGradientBrush(body, Color.Black, Color.Black, 35f))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(11, 11, 13), Color.FromArgb(19, 19, 21), Color.FromArgb(30, 30, 33), Color.FromArgb(46, 46, 50) },
                    Positions = new[] { 0f, 0.45f, 0.75f, 1f }
                };
                g.FillRectangle(b, body);
            }
            using (var b = new LinearGradientBrush(body, A(225, 13, 13, 15), A(120, 13, 13, 15), 180f)) g.FillRectangle(b, body);
        }

        void DrawTopBar(Graphics g)
        {
            using (var b = new SolidBrush(A(170, 11, 11, 13))) g.FillRectangle(b, 0, 0, W, 60);
            Txt(g, Two.T("ورشة السيارات", "Car workshop"), F(20, true), Color.White, M(22, 10, 180, 40), 0);

            // the two pages
            if (!instLoaded) LoadInstalled();
            Tab(g, "tab0", M(212, 14, 94, 32), Two.T("المحرر", "Editor"), page == 0, () => { page = 0; });
            Tab(g, "tab1", M(310, 14, 142, 32), installed.Count > 0 ? Two.T("سياراتي المركّبة  ", "Installed cars  ") + installed.Count : Two.T("سياراتي المركّبة", "Installed cars"), page == 1,
                () => { if (!busy) { page = 1; instScroll = 0; instNote = ""; LoadInstalled(); } });
            // the workshop's other tools: they are pages of the program around this one
            Tab(g, "tab3", M(456, 14, 80, 32), Two.T("المعرض", "Gallery"), page == 3, () => { if (!busy) { page = 3; ShowLoad(false); } });
            Tab(g, "liv", M(540, 14, 92, 32), Two.T("التلبيسات", "Liveries"), false, () => { if (!busy && Go != null) Go("liveries"); });
            Tab(g, "stk", M(636, 14, 88, 32), Two.T("الملصقات", "Stickers"), false, () => { if (!busy && Go != null) Go("stickers"); });

            Color dot; string pill; Action act;
            Pill(out dot, out pill, out act);
            var pr = M(948, 15, 152, 30);
            Fill(g, pr, 15, Hov("pill") ? A(190, 27, 27, 29) : A(150, 0, 0, 0));
            Border(g, pr, 15, A(act != null ? 80 : 30, 255, 255, 255));
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, pr.Right - 22, pr.Y + 11, 8, 8);
            Txt(g, pill, F(13, true), Color.White, new RectangleF(pr.X + 8, pr.Y, pr.Width - 36, pr.Height), 0);
            if (act != null) AddHot("pill", pr, act);

            var mr = M(1154, 13, 34, 34);
            if (Hov("min")) Fill(g, mr, 8, A(30, 255, 255, 255));
            using (var pen = new Pen(A(220, 255, 255, 255), 1.4f)) g.DrawLine(pen, mr.X + 11, mr.Y + 17, mr.X + 23, mr.Y + 17);
            AddHot("min", mr, () => { Host.WindowState = FormWindowState.Minimized; });

            var cr = M(1196, 13, 34, 34);
            if (Hov("close")) Fill(g, cr, 8, Color.FromArgb(196, 43, 28));
            using (var pen = new Pen(A(230, 255, 255, 255), 1.4f))
            {
                g.DrawLine(pen, cr.X + 12, cr.Y + 12, cr.X + 22, cr.Y + 22);
                g.DrawLine(pen, cr.X + 22, cr.Y + 12, cr.X + 12, cr.Y + 22);
            }
            AddHot("close", cr, () => Host.Close());
        }

        // Set by the program around the workshop: opens another of its pages.
        public Action<string> Go;
        // Told when the runner's folder was picked from in here.
        public Action<string> BinPicked;

        // ---- What the program's settings page shows and changes ----
        internal string GamePath { get { return game; } }
        internal bool GameOk { get { return IsGameDir(game); } }
        internal bool InArchive { get { return archive; } }
        internal bool GameChanged { get { return GameFiles.Changed(game); } }
        internal List<string> GameCars { get { return GameFiles.Cars(game); } }

        // One runner for the whole program: the folder the window has. (A folder that leads to the same mods stays.)
        internal void UseRunner(string dir)
        {
            if (busy || !IsBinDir(dir)) return;
            if (IsBinDir(bin) && Runners.ModsDirs(bin, "CarsVIMod.dll", true).SequenceEqual(Runners.ModsDirs(dir, "CarsVIMod.dll", true), StringComparer.OrdinalIgnoreCase)) return;
            bin = dir; instLoaded = false;
            SaveSettings();
            Invalidate();
        }

        internal void PickGame()
        {
            if (busy) return;
            using (var d = new FolderBrowserDialog { Description = Two.S(Two.T("اختار مجلد ملفات اللعبة: اللي فيه levels.rpf و game_scarlett_master.exe", "Pick the game's files folder: the one with levels.rpf and game_scarlett_master.exe")) })
            {
                if (IsGameDir(game)) d.SelectedPath = game;
                if (d.ShowDialog(Host) != DialogResult.OK) return;
                if (!IsGameDir(d.SelectedPath)) { Ask(Two.T("ما لقيت ملفات اللعبة في هالمجلد. لازم يكون فيه levels.rpf و game_scarlett_master.exe.", "The game's files were not found in this folder. It must hold levels.rpf and game_scarlett_master.exe.")); return; }
                game = d.SelectedPath; instLoaded = false;
                SaveSettings();
                Say(model == null ? Two.T("اسحب ملف الموتر على النافذة، أو اضغط على المربع وتختاره", "Drag a model file onto the window, or click the box to pick one") : Two.T("انحفظت الإعدادات", "Settings saved"));
                Invalidate();
            }
        }

        internal void FlipArchive() { ToggleArchive(); }

        internal void AskRestore()
        {
            if (busy) return;
            var cars = GameFiles.Cars(game);
            if (Ask(Two.T("يرجع ملف اللعبة levels.rpf مثل ما كان قبل أول تركيب داخله، والسيارات اللي داخله ترجع سيارات اللعبة الأصلية", "This puts the game's levels.rpf back as it was before the first install inside it, and the cars inside it become the game's own again")
                + (cars.Count > 0 ? " (" + string.Join(Two.T("، ", ", "), cars.ToArray()) + ")" : "") + Two.T(".\r\n\r\nاللعبة لازم تكون مسكّرة. تكمل؟", ".\r\n\r\nThe game must be closed. Continue?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) RestoreGame();
        }
        // Opens the editor (0) or the installed cars (1).
        // (the page it shows: 0 the editor, 1 the installed cars, 3 the showroom, 4 the rims)
        public int TabNow { get { return page; } }
        public void OpenTab(int n) { if (busy) return; page = n; if (n == 1) { instScroll = 0; instNote = ""; LoadInstalled(); } if (n == 3) ShowLoad(false); if (n == 4) { rimScroll = 0; rimNote = ""; LoadRims(); } Invalidate(); }

        void Tab(Graphics g, string id, RectangleF r, string text, bool on, Action act)
        {
            if (on) Fill(g, r, 10, A(60, 255, 255, 255));
            else if (Hov(id)) Fill(g, r, 10, A(26, 255, 255, 255));
            Txt(g, text, F(14, on), on ? Color.White : A(190, 255, 255, 255), r, 1);
            if (on) Grad(g, new RectangleF(r.X + 14, r.Bottom + 4, r.Width - 28, 3), 1.5f, Violet, Pink, 0f);
            AddHot(id, r, act);
        }

        void DrawFooter(Graphics g)
        {
            using (var b = new SolidBrush(A(215, 9, 9, 11))) g.FillRectangle(b, 0, H - 28, W, 28);
            var lr = M(20, H - 28, 640, 28);
            var fc = Hov("bin") ? Color.White : A(150, 255, 255, 255);
            Txt(g, Two.T("مجلد اللعبة:", "Game folder:"), F(12, true), fc, M(20, H - 28, 84, 28), 0);
            if (bin == "") Txt(g, Two.T("ما انحدد، اضغط هنا", "Not set, click here"), F(12, false), Amber, M(104, H - 28, 556, 28), 0);
            else Txt(g, bin, F(12, false), fc, M(104, H - 28, 556, 28), 0, false, true);
            AddHot("bin", lr, BrowseBin);
            var gr = M(W - 300, H - 28, 280, 28);
            Txt(g, "CarsVIMod v" + ManualVI.App.AppVersion + "  ·  By Lqpv  ·  GitHub", F(12, false), Hov("github") ? Color.White : A(150, 255, 255, 255), gr, 2, false, true);
            AddHot("github", gr, () => { try { Process.Start("https://github.com/" + Repo); } catch { } });
        }

        const int Rows = 9;
        const float RowH = 27, ListTop = 196;
        static readonly Color Green = Color.FromArgb(90, 220, 120), Red = Color.FromArgb(244, 96, 96), Soft = Color.FromArgb(150, 170, 215);

        static Color LevelColour(string level) { return level == "good" ? Green : level == "warn" ? Amber : level == "bad" ? Red : Soft; }

        static void Dot(Graphics g, RectangleF r, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
        }

        // The cars the list shows: all of them, or those whose name has what was typed.
        List<int> Listed()
        {
            var l = new List<int>();
            for (int i = 0; i < cars.Count; i++)
                if (find == "" || ((string)cars[i]["name"]).IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0) l.Add(i);
            return l;
        }

        // The second way is explained once, when it is turned on: it is the one that writes in the game's own file.
        void ToggleArchive()
        {
            if (busy) return;
            if (archive) { archive = false; SaveSettings(); Invalidate(); return; }
            install = true;
            archive = Ask(Two.T("هالطريقة تكتب الموتر داخل ملف اللعبة levels.rpf نفسه، مكان ملفات السيارة الأصلية (نفس طريقة باكات السيارات اللي تبدّل ملفات اللعبة)، بدل ملفات mods\\CarsVIMod\\cars.\r\n\r\n", "This way writes the model inside the game's own levels.rpf, in place of the original car's files (as car packs that replace the game's files do), instead of files in mods\\CarsVIMod\\cars.\r\n\r\n")
                + Two.T("• قبل أي تغيير ينحفظ اللي بيتغيّر من ملف اللعبة في مجلد ", "• Before any change, the part of the game file that will change is saved in the folder ") + GameFiles.BackupDir + Two.T(" جنبه، وترجّع الملف الأصلي بأي وقت من الإعدادات أو من صفحة «سياراتي المركّبة».\r\n", " beside it. You can put the original file back at any time from Settings or the \"Installed cars\" page.\r\n")
                + Two.T("• ملف اللعبة يكبر من 150 إلى 700 ميقا لكل فئة سيارات تركّب فيها (مرة وحدة للفئة).\r\n", "• The game file grows by 150 to 700 MB for each class of cars you install in (once per class).\r\n")
                + Two.T("• اللعبة لازم تكون مسكّرة وقت التركيب.\r\n", "• The game must be closed while installing.\r\n")
                + Two.T("• تنبيه: فيه احتمال يخرب ملف اللعبة وما تشتغل اللعبة (لانشر ما يدعم الطريقة، انقطاع وقت الكتابة، تحديث للعبة). خل عندك نسخة من ملفات اللعبة ترجع لها.\r\n", "• Warning: this can break the game file so the game does not start (a runner that does not support it, a power cut while writing, a game update). Keep a copy of the game's files to go back to.\r\n")
                + Two.T("• البرنامج ما يكتب إلا بعد ما يتأكد إن لانشرك يقبل الملف المعدّل (يبي تشغيل اللعبة مرة وحدة بـ CarsVIMod.dll الجديد).\r\n", "• The app writes only after it is sure your runner accepts the changed file (the game must be started once with the new CarsVIMod.dll).\r\n")
                + Two.T("• CarsVIMod.dll يبقى في mods: هو اللي يخلّي اللعبة تقبل الملف المعدّل، وصور الموتر تجي منه.\r\n", "• CarsVIMod.dll stays in mods: it makes the game accept the changed file, and the model's pictures come from it.\r\n")
                + Two.T("• شكل الموتر وتضرره نفس الطريقة العادية بالضبط: اللي يتغيّر مكان الملفات بس.\r\n\r\n", "• The model's look and damage are exactly as in the normal way: only the place of the files changes.\r\n\r\n")
                + Two.T("تفعّلها؟", "Turn it on?"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            if (archive)
            {
                // on only once the runner's game was seen taking the loader's switch (Engine.Ready); the engine
                // says what to do when it was not
                archive = false;
                if (!IsBinDir(bin)) BrowseBin();
                if (IsBinDir(bin)) Run(new[] { "runner", bin }, r => { archive = true; SaveSettings(); Invalidate(); });
            }
            SaveSettings();
            Invalidate();
        }

        // One small button over the picture.
        void Chip(Graphics g, string id, RectangleF r, string text, bool on, Action act)
        {
            if (on) Grad(g, r, r.Height / 2, A(235, 98, 98, 104), A(235, 66, 66, 72), 0f);
            else Fill(g, r, r.Height / 2, Hov(id) ? A(235, 55, 55, 57) : A(200, 28, 28, 30));
            Border(g, r, r.Height / 2, A(on ? 0 : 50, 255, 255, 255));
            Txt(g, text, F(12, on), Color.White, r, 1);
            AddHot(id, r, act);
        }

        // The model smaller or bigger: the number changes at once, the picture follows when the engine is free.
        void SizeBy(int by)
        {
            if (work == null || selected < 0) return;
            sizePct = Math.Max(60, Math.Min(140, sizePct + by));
            Say(Two.T("الحجم ", "Size ") + sizePct + Two.T("% من حجم الملف", "% of the file's size"));
            Invalidate();
            if (!busy && sizePct != sizeRan) ResizeModel();
        }

        // The model at its new size: the game cars are judged against it again (the one chosen stays chosen), then
        // the picture is made again.
        bool carAgain;      // after the check's own resize the best game car is chosen anew
        void ResizeModel()
        {
            if (work == null || model == null || selected < 0 || busy) return;
            string chosen = (string)cars[selected]["name"];
            Run(new[] { "probe", model, "--size", sizePct.ToString() }, r =>
            {
                keepFrame = true;
                measures = Measures(r);
                cars.Clear();
                foreach (var o in (ArrayList)r["cars"]) cars.Add((Dictionary<string, object>)o);
                selected = carAgain ? 0 : Math.Max(0, cars.FindIndex(c => (string)c["name"] == chosen)); carAgain = false;
                if (cars.Count == 0) selected = -1;
                Prep();
            });
        }

        // The game car's engine a centimetre lower (or higher) than the bonnets alone ask for.
        void EngineBy(int cm)
        {
            if (scene == null || scene.Bay == null || busy) return;
            int to = Math.Max((int)Math.Round(Bay.Least * 100), Math.Min((int)Math.Round(Bay.Most * 100), engineDrop + cm));
            if (to == engineDrop) return;
            engineDrop = to;
            scene.SetBay(engineDrop / 100.0);
            viewDirty = true; viewFine = true; lastFile = null;
            Say(engineDrop == 0 ? Two.T("المكينة على مكانها المحسوب", "The engine is at its computed place") : Two.T("المكينة ", "The engine is ") + Math.Abs(engineDrop) + Two.T(" سم ", " cm ") + (engineDrop > 0 ? Two.T("أنزل", "lower") : Two.T("أرفع", "higher")) + Two.T(" من المحسوب: اضغط حوّل وبتركب كذا", " than computed: press Convert to install it so"));
            Invalidate();
        }

        // The hand settings: the collision shape's four measures.
        static readonly string[] GripNames = { Two.T("قدام", "Front"), Two.T("ورا", "Rear"), Two.T("العرض", "Width"), Two.T("الارتفاع", "Height") };

        // The handles of the collision shape over the picture: one at the middle of its front, its rear, its side and
        // its top. They stand where the shape's own box is, and go with the mouse at once while the engine works.
        void DrawGrips(Graphics g, RectangleF r)
        {
            for (int i = 0; i < 4; i++) gripDots[i] = PointF.Empty;
            double[] lo, hi;
            if (sec != SecHit || scene == null || scene.Last == null || hitMode == 0 || !scene.HitBox(out lo, out hi)) return;
            double mx = (lo[0] + hi[0]) / 2, my = (lo[1] + hi[1]) / 2, mz = (lo[2] + hi[2]) / 2;
            double[][] at = { new[] { mx, hi[1], mz }, new[] { mx, lo[1], mz }, new[] { hi[0], my, mz }, new[] { mx, my, hi[2] } };
            double[][] way = { new[] { 0.0, 1, 0 }, new[] { 0.0, -1, 0 }, new[] { 1.0, 0, 0 }, new[] { 0.0, 0, 1 } };
            var state = g.Save();
            using (var clip = Round(r, 10)) g.SetClip(clip);
            for (int i = 0; i < 4; i++)
            {
                double ahead = (hitBy[i] - hitShown[i]) / 100.0;              // not in the picture yet
                PointF a, b;
                var from = new[] { at[i][0] + way[i][0] * ahead, at[i][1] + way[i][1] * ahead, at[i][2] + way[i][2] * ahead };
                if (!scene.Last.Project(from, out a) || !scene.Last.Project(new[] { from[0] + way[i][0], from[1] + way[i][1], from[2] + way[i][2] }, out b)) continue;
                var dot = new PointF(r.X + a.X / scale, r.Y + a.Y / scale);
                gripDots[i] = dot;
                if (grip < 0) gripWays[i] = new PointF((b.X - a.X) / scale, (b.Y - a.Y) / scale);
                bool held = grip == i, over = hover == "grip" + i;
                float rad = held || over ? 9 : 7;
                using (var halo = new SolidBrush(Color.FromArgb(held ? 120 : 70, 60, 220, 120))) g.FillEllipse(halo, dot.X - rad - 4, dot.Y - rad - 4, (rad + 4) * 2, (rad + 4) * 2);
                using (var fill = new SolidBrush(Color.FromArgb(255, 60, 220, 120))) g.FillEllipse(fill, dot.X - rad, dot.Y - rad, rad * 2, rad * 2);
                using (var pen = new Pen(Color.White, 1.6f)) g.DrawEllipse(pen, dot.X - rad, dot.Y - rad, rad * 2, rad * 2);
                string label = GripNames[i] + (hitBy[i] == 0 ? "" : " " + (hitBy[i] > 0 ? "+" : "−") + Math.Abs(hitBy[i]));
                var box = new RectangleF(dot.X - 50, dot.Y - rad - 24, 100, 18);
                Txt(g, label, F(10.5f, true), Color.Black, new RectangleF(box.X + 1, box.Y + 1, box.Width, box.Height), 1);
                Txt(g, label, F(10.5f, true), Color.White, box, 1);
            }
            g.Restore(state);
        }
        PointF[] gripWays = new PointF[4];      // a metre of each handle's way, in the window


        int GripAt(Point p)
        {
            if (sec != SecHit || scene == null) return -1;
            float x = p.X / scale, y = p.Y / scale;
            for (int i = 0; i < 4; i++)
                if (gripDots[i] != PointF.Empty && Math.Abs(gripDots[i].X - x) <= 13 && Math.Abs(gripDots[i].Y - y) <= 13) return i;
            return -1;
        }

        // The collision shape with the user's own values: its picture is made again, and once more if the values
        // moved on while the engine was at it.
        void HitRun()
        {
            if (scene == null || work == null) return;
            lastFile = null;
            if (busy) { hitWaits = true; return; }
            hitWaits = false;
            Scene now = scene; int[] sent = (int[])hitBy.Clone();
            Run(new[] { "hit", work, "--collide", string.Join(",", sent) }, r =>
            {
                string file = r.ContainsKey("collide") ? (string)r["collide"] : "";
                if (file == "" || scene != now) return;
                try { now.Hit = Solid.Load(file); } catch { return; }
                hitShown = sent;
                if (hitMode == 0) hitMode = 1;
                now.HitMode = hitMode; viewDirty = true; viewFine = grip < 0;
                if (hitWaits || !sent.SequenceEqual(hitBy)) { hitWaits = false; BeginInvoke(new Action(HitRun)); }
                else Say(Two.T("التصادم تعدّل: اضغط حوّل وبيركب كذا", "Collision changed: press Convert to install it so"));
            });
        }

        void Look(double yaw, double pitch)
        {
            if (scene == null) return;
            scene.Yaw = yaw; scene.Pitch = pitch; viewDirty = true; viewFine = true;
        }

        bool Looks(double yaw, double pitch) { return scene != null && Math.Abs(scene.Yaw - yaw) < 0.5 && Math.Abs(scene.Pitch - pitch) < 0.5; }


        static void DrawImage(Graphics g, Image img, RectangleF r)
        {
            Fill(g, r, 10, A(255, 51, 51, 51));
            if (img == null) return;
            float s = Math.Min(r.Width / img.Width, r.Height / img.Height);
            float w = img.Width * s, h = img.Height * s;
            var state = g.Save();
            using (var p = Round(r, 10)) g.SetClip(p);
            g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            g.Restore(state);
        }

        // The preview card before a model is in: the name, what it does, and the three steps.
        void DrawHero(Graphics g, RectangleF card)
        {
            var tr = Real(new RectangleF(card.X + 24, card.Y + 34, card.Width - 48, 96));
            Upright(g, () =>
            {
            using (var path = new GraphicsPath())
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var b = new LinearGradientBrush(tr, Theme.Accent2, Theme.Pink, 0f))
            {
                path.AddString(Name_, Theme.Title, (int)FontStyle.Bold, 84, tr, sf);
                using (var shadow = (GraphicsPath)path.Clone())
                {
                    shadow.Transform(new Matrix(1, 0, 0, 1, 0, 3));
                    using (var sb = new SolidBrush(A(90, 0, 0, 0))) g.FillPath(sb, shadow);
                }
                g.FillPath(b, path);
            }
            });
            Txt(g, Two.T("حوّل أي موتر إلى سيارة في اللعبة، بدون برامج ثانية", "Turn any car model into a car in the game, with no other programs"), F(18, false), A(235, 255, 255, 255), new RectangleF(card.X, card.Y + 132, card.Width, 30), 1);
            Txt(g, "By Lqpv", F(13, false), A(150, 255, 255, 255), new RectangleF(card.X, card.Y + 162, card.Width, 22), 1, false, true);

            string[][] steps = {
                new[] { Two.T("اسحب ملف الموتر", "Drag in a model file"), Two.T("glb أو obj أو سيارة قراند 5 (yft / dlc.rpf)", "glb, obj or a GTA V car (yft / dlc.rpf)") },
                new[] { Two.T("اختر سيارة من اللعبة", "Pick a car from the game"), Two.T("الموتر يركب مكانها. الأخضر في القائمة أنسب لمقاسه", "The model is fitted in its place. Green in the list suits its size best") },
                new[] { Two.T("اضغط حوّل وركّب", "Press Convert & install"), Two.T("يحط الموتر في اللعبة مكان السيارة اللي اخترتها", "Puts the model in the game in place of the car you picked") } };
            for (int i = 0; i < 3; i++)
            {
                float y = card.Y + 214 + i * 76;
                var r = new RectangleF(card.X + 60, y, card.Width - 120, 64);
                Fill(g, r, 12, A(150, 28, 28, 30));
                Border(g, r, 12, A(26, 255, 255, 255));
                var n = new RectangleF(r.Right - 52, y + 14, 36, 36);
                Grad(g, n, 18, Violet, Pink, 45f);
                Txt(g, (i + 1).ToString(), F(17, true), Color.White, n, 1, false, true);
                Txt(g, steps[i][0], F(16, true), Color.White, new RectangleF(r.X + 16, y + 8, r.Width - 84, 26));
                Txt(g, steps[i][1], F(13, false), A(170, 255, 255, 255), new RectangleF(r.X + 16, y + 32, r.Width - 84, 24));
            }
            Txt(g, status, F(14, false), A(235, 255, 255, 255), new RectangleF(card.X + 20, card.Bottom - 40, card.Width - 40, 28), 1);
        }

        // The pill in the top bar: where things stand, and an action when there is one (the update).
        void Pill(out Color dot, out string text, out Action act)
        {
            act = null;
            if (busy) { dot = Color.FromArgb(120, 200, 255); text = Two.T("يشتغل", "Working"); }
            else if (latest != null && latest.Version > ParseVersion(AppVersion) && latest.ZipUrl != null)
            {
                dot = Color.FromArgb(255, 190, 70); text = Two.T("حدّث إلى ", "Update to ") + latest.Tag; act = UpdateApp;
            }
            else if (Missing() != null) { dot = Color.FromArgb(240, 90, 90); text = Two.T("ناقص إعداد", "Setup missing"); act = () => { if (Go != null) Go("settings"); }; }
            else { dot = Color.FromArgb(90, 220, 120); text = Two.T("جاهز", "Ready"); }
        }

        // ---- Mouse --------------------------------------------------------------------------------------------
        Hot HotAt(Point p)
        {
            var q = new PointF(p.X / scale, p.Y / scale);
            for (int i = hots.Count - 1; i >= 0; i--) if (hots[i].Rect.Contains(q)) return hots[i];
            return null;
        }

        void Say(string text)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Say), text); return; }
            status = text;
            Invalidate();
        }

        void SetBusy(bool on)
        {
            if (InvokeRequired) { BeginInvoke(new Action<bool>(SetBusy), on); return; }
            busy = on;
            if (on) percent = -1;
            anim.Enabled = on;
            UseWaitCursor = on;
            Invalidate();
        }

        DialogResult Ask(string text, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        {
            return MessageBox.Show(this, Two.S(text), Name_, buttons, icon, MessageBoxDefaultButton.Button1, Two.Ar ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0);
        }

        // ---- Settings -----------------------------------------------------------------------------------------
        // data\ beside the program; when that folder cannot be written, %LOCALAPPDATA%\Czft.
        static void PickDataDir()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                string probe = Path.Combine(DataDir, ".write");
                File.WriteAllText(probe, "");
                File.Delete(probe);
            }
            catch
            {
                DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Czft");
                Directory.CreateDirectory(DataDir);
            }
        }

        static string Get(Dictionary<string, object> s, string k)
        {
            object v;
            return s != null && s.TryGetValue(k, out v) && v is string ? (string)v : "";
        }

        void ReadSettings()
        {
            Dictionary<string, object> s = null;
            try { if (File.Exists(SettingsFile)) s = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile, Encoding.UTF8)); }
            catch { }
            game = Get(s, "game"); bin = Get(s, "bin");
            object inst;
            if (s != null && s.TryGetValue("install", out inst) && inst is bool) install = (bool)inst;
            if (s != null && s.TryGetValue("archive", out inst) && inst is bool) archive = (bool)inst;
            if (s != null && s.TryGetValue("new", out inst) && inst is bool) asNew = (bool)inst && install;
            bool changed = false;
            if (!IsGameDir(game)) { game = FindGameDir(); changed |= game != ""; }
            if (!IsBinDir(bin)) { bin = FindBinDir(); changed |= bin != ""; }
            if (changed) SaveSettings();
        }

        void SaveSettings()
        {
            var s = new Dictionary<string, object>();
            s["game"] = game; s["bin"] = bin; s["install"] = install; s["archive"] = archive; s["new"] = asNew;
            try { File.WriteAllText(SettingsFile, json.Serialize(s), new UTF8Encoding(false)); } catch { }
        }

        // What is missing before a model can go in, or null.
        string Missing()
        {
            if (!IsGameDir(game)) return Two.T("حدد مجلد ملفات اللعبة (فيه levels.rpf) من صفحة الإعدادات", "Set the game's files folder (with levels.rpf) on the Settings page");
            return null;
        }

        static bool IsGameDir(string d)
        {
            return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "levels.rpf")) && File.Exists(Path.Combine(d, "game_scarlett_master.exe"));
        }

        // The runner's folder (Runners.cs): one with a runner's program in it or in its "bin", whatever the
        // runner is called; one picked by hand also counts with any program, as long as it has a mods folder.
        static bool IsBinDir(string d) { return Runners.ModsDirs(d, "CarsVIMod.dll", true).Count > 0; }

        // Folders near the program, then near the larp folder ManualVI knows (its settings.txt), two levels down.
        static IEnumerable<string> NearDirs()
        {
            var starts = new List<string>();
            var up = new DirectoryInfo(AppDir);
            for (int i = 0; i < 3 && up != null; i++, up = up.Parent) starts.Add(up.FullName);
            try
            {
                var mv = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"ManualVI\settings.txt");
                if (File.Exists(mv))
                    foreach (var line in File.ReadAllLines(mv, Encoding.UTF8))
                        if (line.StartsWith("LarpDir=") && Directory.Exists(line.Substring(8)))
                        {
                            starts.Insert(0, line.Substring(8));
                            var p = Directory.GetParent(line.Substring(8));
                            if (p != null) starts.Insert(1, p.FullName);
                            if (p != null && p.Parent != null) starts.Insert(2, p.Parent.FullName);
                        }
            }
            catch { }
            foreach (var s in starts)
            {
                yield return s;
                string[] subs;
                try { subs = Directory.GetDirectories(s); } catch { continue; }
                foreach (var a in subs)
                {
                    yield return a;
                    string[] subs2;
                    try { subs2 = Directory.GetDirectories(a); } catch { continue; }
                    foreach (var b in subs2) yield return b;
                }
            }
        }

        static string FindGameDir() { return NearDirs().FirstOrDefault(IsGameDir) ?? ""; }
        static string FindBinDir() { return NearDirs().Select(Runners.Here).FirstOrDefault(d => d != null) ?? ""; }

        void BrowseBin()
        {
            if (busy) return;
            using (var d = new FolderBrowserDialog { Description = Two.S(Two.T("اختار مجلد اللانشر اللي تشغّل منه اللعبة (أي لانشر: المجلد اللي فيه برنامجه أو فيه مجلد mods)", "Pick the folder of the runner you start the game with (any runner: the folder with its program or a mods folder)")) })
            {
                if (IsBinDir(bin)) d.SelectedPath = bin;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string dir = d.SelectedPath;
                if (!IsBinDir(dir)) { Ask(Two.T("ما لقيت لانشر للعبة ولا مجلد mods في هالمجلد", "No game runner and no mods folder in this folder")); return; }
                bin = dir;
                SaveSettings();
                if (BinPicked != null) BinPicked(dir);
            }
        }

        // The name a new car gets in the game: asked once for each. The engine fits it to the game's letters and length.
        string AskName(string first, bool fixedName = false)
        {
            var f = new Form
            {
                Text = Two.S(Two.T("اسم السيارة الجديدة", "The new car's name")), RightToLeft = Two.Ar ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = Two.Ar, Font = Theme.UiFont(10f, false),
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(14), BackColor = Color.FromArgb(23, 23, 25), ForeColor = Color.White
            };
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
            t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 8),
                Text = Two.S(Two.T("اكتب اسم للسيارة بحروف إنجليزية وأرقام. بهالاسم تطلّعها من منيو داخل اللعبة.", "Type a name for the car in English letters and digits. You spawn it by this name from an in-game menu.")) });
            var box = new TextBox { Width = 420, Text = first, BackColor = Color.FromArgb(33, 33, 35), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, RightToLeft = RightToLeft.No, MaxLength = 24, Enabled = !fixedName };
            t.Controls.Add(box);
            t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = Color.FromArgb(170, 170, 185), Margin = new Padding(3, 8, 3, 8),
                Text = Two.S(Two.T("البرنامج يضبط الاسم على طول اسم سيارة اللعبة اللي اخترتها (يقصّه أو يكمّله)، ويعطيك الاسم النهائي بعد التحويل.\r\nسيارة اللعبة نفسها ما تتغير، والسيارة الجديدة تاخذ منها القيادة والصوت.", "The app fits the name to the length of the game car's name (cuts or pads it) and gives you the final name after converting.\r\nThe game car itself does not change; the new car takes its handling and sound.")) });
            var ok = Btn(Two.T("تم", "OK")); ok.DialogResult = DialogResult.OK;
            t.Controls.Add(ok);
            f.Controls.Add(t);
            f.AcceptButton = ok;
            if (CarsVI.Inside.Show(f, this, 0) != DialogResult.OK) return null;
            string name = new string(box.Text.Trim().Where(c => c < 128).ToArray());
            return name.Any(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) ? name : "car";
        }

        // The new car's name as it stands: the user's, else the model file's.
        string NewName()
        {
            string n = new string((newCarName ?? Path.GetFileNameWithoutExtension(model ?? "car")).Trim().Where(c => c < 128).ToArray());
            if (n.Length > 24) n = n.Substring(0, 24);
            return n.Any(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) ? n : "car";
        }

        void PickName()
        {
            if (busy || editOver != null) return;
            string n = AskName(NewName());
            if (n != null) { newCarName = n; Invalidate(); }
        }

        // Which game car a new car takes its engine with gearbox (motor) or its sound from: asked inside the window.
        void PickCar(bool motor)
        {
            if (busy) return;
            var f = new Form
            {
                Text = Two.S(motor ? Two.T("سيارة المكينة", "Engine car") : Two.T("سيارة الصوت", "Sound car")), RightToLeft = Two.Ar ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = Two.Ar, Font = Theme.UiFont(10f, false),
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(14), BackColor = Color.FromArgb(23, 23, 25), ForeColor = Color.White
            };
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
            t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 8),
                Text = Two.S(motor ? Two.T("اختر سيارة اللعبة اللي تاخذ سيارتك مكينتها وقيرها وعزمها.", "Pick the game car your car takes its engine, gearbox and torque from.") : Two.T("اختر سيارة اللعبة اللي تاخذ سيارتك صوت محركها.", "Pick the game car your car takes its engine sound from.")) });
            string same = Two.S(Two.T("نفس السيارة المختارة في القائمة", "Same car as picked in the list"));
            var names = new List<string> { same };
            names.AddRange(cars.Where(c => c.ContainsKey("name")).Select(c => c["name"].ToString()).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
            var box = new ListBox { Width = 420, Height = 320, BackColor = Color.FromArgb(33, 33, 35), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, RightToLeft = RightToLeft.No };
            box.Items.AddRange(names.ToArray());
            box.SelectedIndex = Math.Max(0, names.IndexOf((motor ? motorCar : soundCar) ?? same));
            t.Controls.Add(box);
            var ok = Btn(Two.T("اختر", "Pick")); ok.DialogResult = DialogResult.OK;
            t.Controls.Add(ok);
            f.Controls.Add(t);
            f.AcceptButton = ok;
            box.DoubleClick += (s, e) => { f.DialogResult = DialogResult.OK; };
            if (CarsVI.Inside.Show(f, this, 0) != DialogResult.OK) return;
            string got = box.SelectedIndex > 0 ? box.SelectedItem.ToString() : null;
            if (motor) motorCar = got; else soundCar = got;
            Invalidate();
        }

        // ---- The installed cars ---------------------------------------------------------------------------------
        // A car in the runner's mods\CarsVIMod\cars is its files there (<car>.zft, _mid, _hi, and its pictures .ctex);
        // a car inside the game's own file is in the list Install.cs keeps. The first kind is taken out one by one
        // by deleting its files; the second kind only all together, by putting the game's own file back.
        static readonly string[] CarFiles = { "_hi.zft", "_mid.zft", ".zft", ".ctex", ".czft" };

        static Dictionary<string, string> MadeNew(NewCarInfo c)
        {
            var d = new Dictionary<string, string>(c.Made);
            d["car"] = c.Donor; d["title"] = c.Title ?? "";
            return d;
        }

        // how a car was made (the lines Czft keeps beside it)
        static Dictionary<string, string> MadeOf(string file)
        {
            var d = new Dictionary<string, string>();
            try
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return d;
        }

        List<string> CarloaderDirs()
        {
            var dirs = new List<string>();
            if (!IsBinDir(bin)) return dirs;
            foreach (string mods in Runners.ModsDirs(bin, "CarsVIMod.dll", true))
            {
                string d = Path.Combine(mods, "CarsVIMod", "cars");
                if (Directory.Exists(d)) dirs.Add(d);
            }
            return dirs;
        }

        // car -> its files in the mods folders
        SortedDictionary<string, List<string>> LooseCars()
        {
            var cars = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in CarloaderDirs())
                foreach (string file in Directory.GetFiles(dir))
                {
                    string n = Path.GetFileName(file).ToLowerInvariant();
                    string end = CarFiles.FirstOrDefault(e => n.EndsWith(e));
                    if (end == null || n.Length == end.Length) continue;
                    string car = n.Substring(0, n.Length - end.Length);
                    if (!cars.ContainsKey(car)) cars[car] = new List<string>();
                    cars[car].Add(file);
                }
            return cars;
        }

        string instTrouble = "";            // what keeps the new cars from coming in the game, and whether the program can mend it
        bool instMend;

        void LookForTrouble()
        {
            instTrouble = ""; instMend = false;
            if (!IsBinDir(bin)) return;
            var broken = new List<string>(); var stiff = new List<string>(); bool tables = false;
            foreach (string mods in Runners.ModsDirs(bin, "CarsVIMod.dll", false))
            {
                foreach (string s in NewCars.Stiff(mods)) if (!stiff.Contains(s)) stiff.Add(s);
                var t = NewCars.Check(mods);
                if (t == null) continue;
                foreach (string b in t.Broken) if (!broken.Contains(b)) broken.Add(b);
                tables |= t.Tables;
            }
            instMend = broken.Count > 0 || tables;
            if (broken.Count > 0) instTrouble = Two.T("ملفات ناقصة: ", "Files missing: ") + string.Join(Two.T("، ", ", "), broken.ToArray()) + Two.T(" (تنشال وتركّبها مرة ثانية)", " (they are removed, then install them again)");
            else if (tables) instTrouble = Two.T("جداول السيارات المستقلة قديمة، وعشان كذا ما تطلع في اللعبة", "The tables of the new cars are old, so they do not show in the game");
            else if (stiff.Count > 0) instTrouble = Two.T("ركّبها من جديد عشان تنضبط كفراتها: ", "Install again to fix the wheels of: ") + string.Join(Two.T("، ", ", "), stiff.ToArray());
            else instTrouble = CarsVI.Report.LastReason(Runners.ModsDirs(bin, "CarsVIMod.dll", false));
        }

        void MendCars()
        {
            if (busy) return;
            if (Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة: سكّرها أول وبعدين صلّح السيارات.", "The game is running: close it first, then repair the cars.")); return; }
            Run(new[] { "mend", bin }, r =>
            {
                object gone; var names = r != null && r.TryGetValue("removed", out gone) && gone is System.Collections.IEnumerable ? ((System.Collections.IEnumerable)gone).Cast<object>().Select(x => x.ToString()).ToArray() : new string[0];
                LoadInstalled();
                instNote = names.Length == 0 ? Two.T("تصلّحت السيارات المستقلة", "The new cars are repaired") : Two.T("تصلّحت. ركّب هذي مرة ثانية: ", "Repaired. Install these again: ") + string.Join(Two.T("، ", ", "), names);
                Invalidate();
            });
        }

        // The foot of the page: what is wrong with a button that mends it, or what the page last did.
        void DrawInstFoot(Graphics g)
        {
            if (redo != null) { DrawRedo(g); return; }
            if (instTrouble == "" || (!instMend && instNote != "")) { Txt(g, instNote, F(13, false), A(225, 255, 255, 255), M(44, 572, 912, 26), 1); return; }
            Dot(g, M(48, 580, 10, 10), Amber);
            Txt(g, instTrouble, F(13, true), Amber, M(66, 572, instMend ? 760 : 880, 26));
            if (!instMend) return;
            var r = M(840, 569, 116, 32);
            Grad(g, r, 9, Violet, Pink, 0f);
            Txt(g, Two.T("صلّحها", "Repair"), F(14, true), Theme.OnAccent, r, 1);
            AddHot("mend", r, MendCars);
        }

        void LoadInstalled()
        {
            instLoaded = true;
            installed.Clear();
            try { LookForTrouble(); } catch { }
            try
            {
                var inside = GameFiles.Cars(game);
                foreach (var c in LooseCars())
                {
                    int n = c.Value.Count(x => x.EndsWith(".zft", StringComparison.OrdinalIgnoreCase));
                    string made = c.Value.FirstOrDefault(x => x.EndsWith(".czft", StringComparison.OrdinalIgnoreCase));
                    if (n == 0 && c.Value.All(x => x.EndsWith(".czft", StringComparison.OrdinalIgnoreCase))) continue;
                    if (n == 0 && inside.Contains(c.Key)) continue;          // the pictures of a car inside the game's file
                    long size = c.Value.Sum(x => new FileInfo(x).Length);
                    installed.Add(new Inst { Key = "L:" + c.Key, Car = c.Key, Info = (n > 0 ? Two.T("مركّب في اللعبة", "Installed in the game") : Two.T("صور بس، بدون ملفات الموتر", "Pictures only, without the model's files")) + "  ·  " + Math.Max(1, (size + (1 << 19)) >> 20) + Two.T(" ميقا", " MB"), Made = n > 0 && made != null ? MadeOf(made) : null });
                }
                foreach (string c in inside) installed.Add(new Inst { Key = "A:" + c, Car = c, Info = Two.T("داخل ملف اللعبة نفسه", "Inside the game's own file") });
                if (IsBinDir(bin))
                    foreach (string mods in Runners.ModsDirs(bin, "CarsVIMod.dll", false))
                        foreach (var c in NewCars.List(mods))
                            if (!installed.Any(x => x.Key == "N:" + c.Name))
                                installed.Add(new Inst { Key = "N:" + c.Name, Car = string.IsNullOrEmpty(c.Title) ? c.Name : c.Title, Made = c.Made.ContainsKey("source") ? MadeNew(c) : null, Info = Two.T("سيارة جديدة  ·  ", "New car  ·  ") + Math.Max(1, (c.Size + (1 << 19)) >> 20) + Two.T(" ميقا  ·  ", " MB  ·  ") + c.Donor });
            }
            catch { }
            foreach (var i in installed)
            {
                string v; int n;
                i.Old = i.Key[0] != 'A' && !(i.Made != null && i.Made.TryGetValue("build", out v) && int.TryParse(v, out n) && n >= Engine.MakeNow);
            }
        }

        // Takes cars out: the files of those in mods\CarsVIMod\cars; those inside the game's file only all together.
        void RemoveCars(List<string> picked)
        {
            if (busy || picked.Count == 0) return;
            if (IsBinDir(bin) && Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة: سكّرها أول وبعدين احذف.", "The game is running: close it first, then remove.")); return; }
            var loose = picked.Where(k => k.StartsWith("L:")).Select(k => k.Substring(2)).ToList();
            var added = picked.Where(k => k.StartsWith("N:")).Select(k => k.Substring(2)).ToList();
            bool inside = picked.Any(k => k.StartsWith("A:"));
            var all = GameFiles.Cars(game);
            string text = "";
            if (loose.Count > 0) text += Two.T("ينحذف من اللعبة: ", "Removed from the game: ") + string.Join(Two.T("، ", ", "), loose.ToArray()) + Two.T("\r\nوترجع سيارة اللعبة الأصلية مكانه.\r\n\r\n", "\r\nThe game's original car comes back in its place.\r\n\r\n");
            if (added.Count > 0) text += Two.T("تنحذف السيارات الجديدة: ", "New cars removed: ") + string.Join(Two.T("، ", ", "), added.ToArray()) + "\r\n\r\n";
            if (inside) text += Two.T("السيارات اللي داخل ملف اللعبة ما تنحذف وحدة وحدة: يرجع ملف اللعبة الأصلي، وترجع كلها سيارات اللعبة (", "Cars inside the game file cannot be removed one by one: the original game file is put back, and all of them become the game's cars again (") + string.Join(Two.T("، ", ", "), all.ToArray()) + ").\r\n\r\n";
            if (Ask(text + Two.T("تكمل؟", "Continue?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var failed = new List<string>();
            var cars = LooseCars();
            foreach (string car in loose)
                if (cars.ContainsKey(car))
                    foreach (string file in cars[car])
                    {
                        // its pictures stay while the car is also inside the game's file: they are that one's too
                        if (!inside && all.Contains(car) && file.EndsWith(".ctex", StringComparison.OrdinalIgnoreCase)) continue;
                        try { File.Delete(file); } catch { failed.Add(Path.GetFileName(file)); }
                    }
            if (failed.Count > 0) Ask(Two.T("ما قدرت أحذف: ", "Could not delete: ") + string.Join(Two.T("، ", ", "), failed.ToArray()) + Two.T("\r\n\r\nتأكد إن اللعبة مسكّرة وجرب مرة ثانية.", "\r\n\r\nMake sure the game is closed and try again."));
            else if (loose.Count > 0) instNote = loose.Count == 1 ? Two.T("انحذف ", "Removed ") + loose[0] + Two.T(" ورجعت سيارة اللعبة", "; the game's car is back") : Two.T("انحذفت ", "Removed ") + loose.Count + Two.T(" ورجعت سيارات اللعبة", " cars; the game's cars are back");
            LoadInstalled();
            Invalidate();
            if (added.Count > 0)
            {
                // the game's tables are written again without them: the engine's job, like every long one
                var args = new List<string> { "unnew", bin };
                args.AddRange(added);
                Run(args.ToArray(), r =>
                {
                    instNote = added.Count == 1 ? Two.T("انحذفت السيارة الجديدة ", "Removed the new car ") + added[0] : Two.T("انحذفت ", "Removed ") + added.Count + Two.T(" سيارات جديدة", " new cars");
                    LoadInstalled();
                    Invalidate();
                    if (inside) RestoreGame();
                });
            }
            else if (inside) RestoreGame();
        }

        // ---- The page about ManualVI: the other mod of the same author, what it does and where to get it ----------
        const string ManualUrl = "https://github.com/Lqpv/ManualVI/releases/latest";
        static readonly string[][] ManualDoes = {
            new[] { Two.T("قير عادي بست سرعات", "Six-speed manual gearbox"), Two.T("ست سرعات مع كلتش من يد التحكم، وتبديل سريع بدون كلتش.", "Six gears with a clutch on the controller, and quick shifts without it.") },
            new[] { Two.T("عداد على الشاشة", "On-screen gauge"), Two.T("القير والسرعة والـ rpm والحصان والعزم، بأشكال وألوان تختارها.", "Gear, speed, rpm, horsepower and torque, in looks and colours you pick.") },
            new[] { Two.T("تحكم بالجر ولانش كنترول", "Traction and launch control"), Two.T("يخفف زحلقة العجلات، وانطلاقة ثابتة من الوقوف.", "Less wheelspin, and a steady launch from standstill.") },
            new[] { Two.T("نوع الدفع", "Drive type"), Two.T("رباعي أو خلفي أو أمامي للسيارة اللي أنت فيها.", "All, rear or front wheel drive for the car you are in.") },
            new[] { Two.T("الكراج بأي مكان", "Garage anywhere"), Two.T("قائمة تعديل السيارة تفتح وين ما كنت، بكل الخيارات.", "The car tuning menu opens wherever you are, with every option.") },
            new[] { Two.T("ترفيع وتنزيل وكامبر", "Lift, drop and camber"), Two.T("ارتفاع السيارة، ميلان الكفرات، تباعدها ومكانها.", "Ride height, wheel tilt, spacing and position.") },
            new[] { Two.T("ملصقات القزاز", "Window stickers"), Two.T("ملصقاتك وكتاباتك على القزاز الأمامي والخلفي.", "Your own pictures and text on the front and rear glass.") },
            new[] { Two.T("تلبيسات من تصميمك", "Your own liveries"), Two.T("ترسم التلبيسة على معاينة 3D للسيارة وتطلع في اللعبة.", "Draw a livery on a 3D view of the car and see it in the game.") },
            new[] { Two.T("عربي وإنجليزي", "Arabic and English"), Two.T("المنيو داخل اللعبة والبرنامج باللغتين، ويشتغل مع أي لانشر.", "In-game menu and app in both languages, and it works with any runner.") } };

        void DrawManual(Graphics g)
        {
            var card = M(24, 74, 952, 530);
            Fill(g, card, 16, A(240, 17, 17, 19));
            Border(g, card, 16, A(34, 255, 255, 255));
            Txt(g, "ManualVI", F(30, true), Color.White, M(48, 88, 300, 44), 0, false, true);
            Txt(g, Two.T("مود ثاني من نفس صاحب Czft: قير عادي وتعديلات سيارات داخل اللعبة. مجاني.", "Another mod by the author of Czft: manual gearbox and car tuning in the game. Free."), F(14, false), A(185, 255, 255, 255), M(48, 132, 620, 26));
            var get = M(776, 96, 180, 46);
            using (var p = Round(get, 12)) using (var b = Theme.Sun(get, 0f, Hov("getmanual"))) g.FillPath(b, p);
            Txt(g, Two.T("نزّل مانويل", "Get ManualVI"), F(17, true), Theme.OnAccent, get, 1);
            AddHot("getmanual", get, () => { try { Process.Start(ManualUrl); } catch { } });
            for (int i = 0; i < ManualDoes.Length; i++)
            {
                float x = 48 + (i % 3) * 304, y = 180 + (i / 3) * 122;
                var r = M(x, y, 292, 110);
                Fill(g, r, 14, A(150, 28, 28, 30));
                Border(g, r, 14, A(26, 255, 255, 255));
                Grad(g, M(x + 12, y + 16, 4, 78), 2, Violet, Pink, 90f);
                Txt(g, ManualDoes[i][0], F(16, true), Color.White, M(x + 28, y + 12, 252, 28));
                Txt(g, ManualDoes[i][1], F(13, false), A(185, 255, 255, 255), M(x + 28, y + 46, 252, 56), 0, true);
            }
            Txt(g, Two.T("الزر يفتح صفحة التحميل الرسمية: github.com/Lqpv/ManualVI", "The button opens the official download page: github.com/Lqpv/ManualVI"), F(12, false), A(140, 255, 255, 255), M(48, 566, 904, 24), 1);
        }

        const int InstRows = 8;
        const float InstH = 50, InstTop = 168;

        void DrawInstalled(Graphics g)
        {
            var card = M(24, 74, 952, 530);
            Fill(g, card, 16, A(240, 17, 17, 19));
            Border(g, card, 16, A(34, 255, 255, 255));
            Txt(g, Two.T("سياراتي المركّبة", "Installed cars"), F(22, true), Color.White, M(48, 90, 500, 34));
            Txt(g, Two.T("كل موتر ركّبته من البرنامج في اللعبة. حذف الموتر يرجّع سيارة اللعبة مكانه، والسيارة الجديدة تنحذف لحالها.", "The cars you installed. Removing one brings the game's car back; a new car just goes."), F(13, false), A(170, 255, 255, 255), M(48, 126, 640, 24));
            if (installed.Count == 0)
            {
                Txt(g, Two.T("ما فيه سيارات مركّبة", "No installed cars"), F(20, true), A(220, 255, 255, 255), M(24, 280, 952, 34), 1);
                Txt(g, IsBinDir(bin) ? Two.T("ركّب أول موتر من صفحة «تحويل موتر»", "Install your first car on the \"Install\" page") : Two.T("حدد مجلد اللعبة من تحت أول", "Set the game folder below first"), F(14, false), A(160, 255, 255, 255), M(24, 318, 952, 26), 1);
                var go = M(430, 360, 140, 40);
                Grad(g, go, 10, Violet, Pink, 0f);
                Txt(g, Two.T("تحويل موتر", "Install a car"), F(15, true), Theme.OnAccent, go, 1);
                AddHot("go", go, () => { page = 0; });
                DrawInstFoot(g);
                return;
            }
            var allR = M(826, 96, 130, 36);
            Fill(g, allR, 10, Hov("delall") ? Color.FromArgb(196, 43, 28) : A(50, 244, 96, 96));
            Border(g, allR, 10, A(150, 244, 96, 96));
            Txt(g, Two.T("احذف الكل", "Remove all"), F(14, true), Color.White, allR, 1);
            AddHot("delall", allR, () => RemoveCars(installed.Select(i => i.Key).ToList()));

            int olds = installed.Count(i => i.Old);
            if (olds > 0 && redo == null)
            {
                var again = M(576, 96, 240, 36);
                Grad(g, again, 10, Violet, Pink, 0f);
                Txt(g, Two.T("أعد تركيب القديمة  ", "Reinstall the old ones  ") + olds, F(14, true), Theme.OnAccent, again, 1);
                AddHot("redo", again, RedoOld);
            }

            instScroll = Math.Max(0, Math.Min(instScroll, Math.Max(0, installed.Count - InstRows)));
            for (int i = 0; i < InstRows && instScroll + i < installed.Count; i++)
            {
                Inst c = installed[instScroll + i];
                float y = InstTop + i * InstH;
                var r = M(44, y, 912, InstH - 8);
                Fill(g, r, 12, A(150, 28, 28, 30));
                Border(g, r, 12, A(26, 255, 255, 255));
                Dot(g, M(62, y + (InstH - 8 - 10) / 2, 10, 10), c.Key[0] == 'A' ? Amber : c.Key[0] == 'N' ? Pink : Green);
                Txt(g, c.Car, F(17, true), Color.White, M(84, y, 260, InstH - 8), 0, false, true);
                Txt(g, (c.Old ? Two.T("تحديث قديم  ·  ", "Old update  ·  ") : "") + c.Info, F(13, false), c.Old ? Amber : A(175, 255, 255, 255), M(360, y, 420, InstH - 8));
                var d = M(850, y + 7, 96, InstH - 22);
                string id = "del" + (instScroll + i);
                Fill(g, d, 9, Hov(id) ? Color.FromArgb(196, 43, 28) : A(40, 244, 96, 96));
                Border(g, d, 9, A(140, 244, 96, 96));
                Txt(g, Two.T("احذف", "Remove"), F(13, true), Color.White, d, 1);
                string key = c.Key;
                AddHot(id, d, () => RemoveCars(new List<string> { key }));
                if (c.Made != null && c.Made.ContainsKey("source"))
                {
                    var ed = M(746, y + 7, 96, InstH - 22);
                    string eid = "edit" + (instScroll + i);
                    Fill(g, ed, 9, Hov(eid) ? A(235, 55, 55, 57) : A(200, 28, 28, 30));
                    Border(g, ed, 9, A(90, 255, 255, 255));
                    Txt(g, Two.T("عدّل", "Edit"), F(13, true), Color.White, ed, 1);
                    Inst pick = c;
                    AddHot(eid, ed, () => EditCar(pick));
                }
            }
            if (installed.Count > InstRows)
            {
                float track = InstRows * InstH - 8, thumb = track * InstRows / installed.Count, top = InstTop + (track - thumb) * instScroll / (installed.Count - InstRows);
                Fill(g, M(962, InstTop, 3, track), 1.5f, A(25, 255, 255, 255));
                Fill(g, M(962, top, 3, thumb), 1.5f, A(120, 255, 255, 255));
            }
            DrawInstFoot(g);
        }

        // The game's own levels.rpf back (Install.cs), by the engine like every long job.
        void RestoreGame()
        {
            if (busy) return;
            if (IsBinDir(bin) && Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة: سكّرها أول وبعدين رجّع الملف.", "The game is running: close it first, then put the file back.")); return; }
            var args = new List<string> { "restore" };
            if (IsBinDir(bin)) { args.Add("--mods"); args.Add(bin); }
            Run(args.ToArray(), r =>
            {
                Say(Two.T("رجع ملف اللعبة الأصلي", "The original game file is back"));
                LoadInstalled();
                Ask(Two.T("رجع ملف اللعبة levels.rpf مثل ما كان، وانحذف مجلد ", "The game's levels.rpf is back as it was, and this folder was deleted: ") + GameFiles.BackupDir + Two.T(".\r\n\r\nالسيارات اللي كانت داخله رجعت سيارات اللعبة الأصلية. إذا تبيها، حوّلها من جديد بأي طريقة.", ".\r\n\r\nThe cars inside it are the game's own again. If you want them, convert them again either way."));
            });
        }

        static Button Btn(string text)
        {
            var b = new Button { Text = Two.S(text), AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(42, 42, 44), ForeColor = Color.White, Padding = new Padding(8, 2, 8, 2) };
            b.FlatAppearance.BorderColor = Color.FromArgb(82, 82, 84);
            return b;
        }

        // ---- The steps ----------------------------------------------------------------------------------------
        void PickModel()
        {
            using (var f = new OpenFileDialog { Filter = Two.S(Two.T("مودل سيارة|*.glb;*.gltf;*.obj;*.yft;*.ydr;*.rpf|كل الملفات|*.*", "Car model|*.glb;*.gltf;*.obj;*.yft;*.ydr;*.rpf|All files|*.*")), Title = Two.S(Two.T("اختار ملف الموتر", "Pick the model file")) })
                if (f.ShowDialog(this) == DialogResult.OK) { PickPictures(f.FileName); Open(f.FileName); }
        }

        // A GTA V model's pictures are in a .ytd file. The one beside the model with its name is taken by itself;
        // here the user can give another one, from any folder and with any name.
        void PickPictures(string model)
        {
            string ext = Path.GetExtension(model).ToLowerInvariant();
            if (ext != ".yft" && ext != ".ydr") return;
            string now = Gta5.Picked(model);
            if (now != null && !File.Exists(now)) now = null;
            if (now == null) now = Gta5.Beside(model);
            using (var f = new OpenFileDialog { Filter = Two.S(Two.T("ملف صور الموتر (ytd)|*.ytd|كل الملفات|*.*", "The model's pictures (ytd)|*.ytd|All files|*.*")),
                Title = Two.S(now != null ? Two.T("ملف الصور (ytd): لقيت ", "Pictures file (ytd): found ") + Path.GetFileName(now) + Two.T("، اختار غيره أو اضغط إلغاء عشان يبقى", ", pick another or press Cancel to keep it") : Two.T("اختار ملف صور الموتر (ytd)، أو إلغاء لو ما عندك", "Pick the model's pictures file (ytd), or Cancel if you have none")) })
            {
                if (now != null) { f.InitialDirectory = Path.GetDirectoryName(now); f.FileName = Path.GetFileName(now); }
                else f.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(model));
                try { if (f.ShowDialog(this) == DialogResult.OK) Gta5.Pick(model, f.FileName); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // An installed car opened again as it was made: its model, its game car and the user's own settings. The
        // next «حوّل» puts it in the same car's place.
        void EditCar(Inst c)
        {
            if (busy || c.Made == null) return;
            string file;
            if (!c.Made.TryGetValue("source", out file) || !File.Exists(file)) { Ask(Two.T("ملف الموتر الأصلي مو في مكانه:\r\n", "The original model file is not in its place:\r\n") + file + Two.T("\r\n\r\nرجّعه لمكانه، أو افتحه من صفحة «تحويل موتر» وركّبه من جديد.", "\r\n\r\nPut it back, or open the model on the \"Install\" page and install it again.")); return; }
            page = 0;
            Open(file, c);
        }

        void Open(string file) { Open(file, null); }

        void ClearModel()
        {
            work = null; measures = ""; cars.Clear(); selected = -1; scroll = 0; flip = false; lampAs.Clear(); lampGroups.Clear(); detail = 100; sizePct = sizeRan = 100; editOver = editTitle = null; lastFile = null; find = ""; engineDrop = 0; plateBy = new int[6]; hitBy = new int[4];
            scene = null; verdict = ""; grade = ""; notes.Clear(); checkOld = checkNew = null; notePick = -1; turnedOnce = false; viewDirty = true;
            plateStick = new[] { true, true };
        }

        // ---- Back: the open model is let go, and another can be picked ----
        string handSig = "";                // the hand's settings as they were when the model was opened or last converted
        Process running;                    // the engine's process, and whether it may be stopped (it only looks, it installs nothing)
        bool runningLooks;
        Action halted;                      // what follows once it has been stopped

        string HandSig()
        {
            return sizePct + "|" + engineDrop + "|" + detail + "|" + string.Join(",", plateBy) + "|" + string.Join(",", hitBy) + "|" + string.Join(";", lampAs.Select(kv => kv.Key + "=" + kv.Value));
        }

        bool CanGoBack { get { return model != null && (!busy || (running != null && runningLooks && halted == null)); } }

        void GoBack()
        {
            if (!CanGoBack) return;
            if (HandSig() != handSig && Ask(Two.T("تعديلاتك على هالموتر ما تركّبت وبتروح. ترجع؟", "Your changes to this model are not installed and will be lost. Go back?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!CanGoBack) return;         // (the engine went on while the question stood)
            if (busy)
            {
                halted = LetGo;
                try { running.Kill(); } catch { }
                Say(Two.T("أوقف...", "Stopping..."));
                return;
            }
            LetGo();
        }

        void LetGo()
        {
            model = null; newCarName = null; pendingNames = null; motorCar = soundCar = null; handSig = "";
            ClearModel();
            sec = SecModel; moreOpen = false;
            Say(Two.T("اسحب ملف الموتر على النافذة، أو اضغط على المربع وتختاره", "Drag a model file onto the window, or click the box to pick one"));
        }

        // The button is in the top bar of the program around this one (CarsVIMod.cs).
        internal bool CanBack { get { return page == 0 && CanGoBack; } }
        internal void Back() { GoBack(); }

        // ---- The cars made the old way, all made again ----
        // Each one from its own model and with its own settings, one after the other: the three steps the editor takes
        // (probe, prep, build). A car that fails stays as it was, and the next one goes on.
        List<Inst> redo;                    // while at it
        int redoAt; float redoFrom, redoTo;
        bool redoStop;
        readonly List<string> redoBad = new List<string>();
        int redoGood;

        void RedoOld()
        {
            if (busy || redo != null) return;
            string missing = Missing();
            if (missing != null) { Ask(missing); return; }
            if (Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة: سكّرها أول وبعدين أعد التركيب.", "The game is running: close it first, then install the cars again.")); return; }
            var old = installed.Where(i => i.Old).ToList();
            string file = null;
            var can = old.Where(i => i.Made != null && i.Made.TryGetValue("source", out file) && File.Exists(file)).ToList();
            string gone = string.Join(Two.T("، ", ", "), old.Where(i => !can.Contains(i)).Select(i => i.Car).ToArray());
            if (gone != "") gone = Two.T("\r\n\r\nهذي ملفها الأصلي مو في مكانه، ركّبها بنفسك من المحرر: ", "\r\n\r\nThe original model files of these are not in their place, install them yourself in the editor: ") + gone;
            if (can.Count == 0) { Ask(Two.T("ما أقدر أعيد تركيبها.", "They cannot be installed again.") + gone); return; }
            if (Ask(Two.T("يعاد تركيب هذي بالتحديث الجديد، بنفس إعداداتها واسمها: ", "Installed again with the new update, with the same settings and names: ") + string.Join(Two.T("، ", ", "), can.Select(i => i.Car).ToArray()) + gone
                + Two.T("\r\n\r\nخل اللعبة مسكّرة لين تخلص. تكمل؟", "\r\n\r\nKeep the game closed until it is done. Continue?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            redo = can; redoAt = 0; redoGood = 0; redoStop = false; redoBad.Clear(); instNote = "";
            RedoNext();
        }

        void RedoNext()
        {
            if (redoStop || redoAt >= redo.Count)
            {
                int left = redo.Count - redoAt;
                redo = null;
                LoadInstalled();
                instNote = Two.T("انعاد تركيب ", "Installed again: ") + redoGood + (left > 0 ? Two.T("، وباقي ", ", left: ") + left : "") + (redoBad.Count > 0 ? Two.T("، وما ضبطت ", ", failed: ") + redoBad.Count : "");
                Say(instNote);
                Ask(instNote + (redoBad.Count > 0 ? Two.T("\r\n\r\nهذي ما ضبطت وبقت مثل ما كانت:\r\n", "\r\n\r\nThese failed and stay as they were:\r\n") + string.Join("\r\n", redoBad.ToArray()) : ""));
                return;
            }
            Inst c = redo[redoAt];
            var m = c.Made;
            Func<string, string> get = k => { string v; return m.TryGetValue(k, out v) ? v : ""; };
            Action<List<string>, string> give = (to, k) => { if (get(k) != "") { to.Add("--" + k); to.Add(get(k)); } };
            Action<string> bad = e => { redoBad.Add(c.Car + ": " + Two.S(e).Split('\n')[0].Trim()); redoAt++; RedoNext(); };

            var probe = new List<string> { "probe", get("source") };
            if (get("size") != "100") give(probe, "size");
            redoFrom = 0; redoTo = 0.1f;
            Run(probe.ToArray(), r =>
            {
                string at = (string)r["work"];
                // the model open in the editor may be this very one: its work folder is being written anew
                if (work != null && string.Equals(work, at, StringComparison.OrdinalIgnoreCase)) LetGo();
                var prep = new List<string> { "prep", at, get("car") };
                if (m.ContainsKey("flip")) prep.Add("--flip");
                if (get("size") != "100") give(prep, "size");
                give(prep, "detail"); give(prep, "lamps"); give(prep, "collide");
                redoFrom = 0.1f; redoTo = 0.35f;
                Run(prep.ToArray(), r2 =>
                {
                    var build = new List<string> { "build", at };
                    give(build, "collide"); give(build, "plate");
                    build.Add("--install"); build.Add(bin);
                    if (c.Key.StartsWith("N:"))
                    {
                        string folder = c.Key.Substring(2);
                        build.Add("--new"); build.Add(get("title") != "" ? get("title") : folder);
                        give(build, "motor"); give(build, "sound");
                        build.Add("--over"); build.Add(folder);
                    }
                    else give(build, "engine-drop");
                    redoFrom = 0.35f; redoTo = 1;
                    Run(build.ToArray(), r3 => { redoGood++; redoAt++; LoadInstalled(); RedoNext(); }, bad);
                }, bad);
            }, bad);
        }

        void DrawRedo(Graphics g)
        {
            float part = redoFrom + (redoTo - redoFrom) * Math.Max(0, percent) / 100f, all = (redoAt + part) / redo.Count;
            string at = redoAt < redo.Count ? redo[redoAt].Car : "";
            Txt(g, Two.T("أعيد تركيب ", "Installing again ") + (redoAt + 1) + Two.T(" من ", " of ") + redo.Count + ": " + at + "  ·  " + status, F(13, true), Color.White, M(48, 568, 740, 24));
            Fill(g, M(48, 594, 740, 4), 2, A(40, 255, 255, 255));
            Grad(g, M(48, 594, Math.Max(4, 740 * all), 4), 2, Violet, Pink, 0f);
            Chip(g, "redostop", M(806, 569, 150, 30), redoStop ? Two.T("يوقف بعد هذي", "Stops after this") : Two.T("وقّف بعد هذي", "Stop after this"), redoStop, () => { redoStop = !redoStop; Invalidate(); });
        }

        void Open(string file, Inst edit)
        {
            if (busy) return;
            string missing = Missing();
            if (missing != null) { Say(missing); Ask(missing); return; }
            model = file; newCarName = null;
            bool shown = edit != null && edit.Key.StartsWith("S:");       // a car of the showroom (Showroom.cs): its settings, as a new car
            if (!shown) pendingNames = null;
            ClearModel();
            sec = SecCar;
            var probe = new List<string> { "probe", file };
            string wanted = null;
            if (edit != null)
            {
                Dictionary<string, string> m = edit.Made; string v; int n;
                if (m.TryGetValue("size", out v) && int.TryParse(v, out n)) sizePct = sizeRan = Math.Max(60, Math.Min(140, n));
                if (m.TryGetValue("detail", out v) && int.TryParse(v, out n)) detail = n <= 40 ? 35 : n <= 75 ? 60 : 100;
                if (m.TryGetValue("lamps", out v))
                    foreach (string one in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = one.LastIndexOf('=');
                        if (eq > 0) lampAs[one.Substring(0, eq)] = one.Substring(eq + 1);
                    }
                flip = m.ContainsKey("flip");
                if (m.TryGetValue("collide", out v))
                {
                    string[] p = v.Split(',');
                    for (int i = 0; i < 4 && i < p.Length; i++) int.TryParse(p[i], out hitBy[i]);
                }
                if (m.TryGetValue("engine-drop", out v) && int.TryParse(v, out n)) engineDrop = n;
                if (m.TryGetValue("plate", out v))
                {
                    string[] p = v.Split(',');
                    for (int i = 0; i < 6 && i < p.Length; i++) int.TryParse(p[i], out plateBy[i]);
                }
                m.TryGetValue("car", out wanted);
                install = true;
                if (edit.Key.StartsWith("N:") || shown)
                {
                    string had;
                    motorCar = m.TryGetValue("motor", out had) && had != "" ? had : null;
                    soundCar = m.TryGetValue("sound", out had) && had != "" ? had : null;
                }
                if (edit.Key.StartsWith("N:")) { asNew = true; editOver = edit.Key.Substring(2); editTitle = m.ContainsKey("title") && m["title"] != "" ? m["title"] : editOver; }
                else if (shown) { asNew = true; newCarName = m.ContainsKey("title") ? m["title"] : null; }
                else asNew = false;
                if (sizePct != 100) { probe.Add("--size"); probe.Add(sizePct.ToString()); }
            }
            handSig = HandSig();
            string editing = edit != null ? edit.Car : null;
            Run(probe.ToArray(), r =>
            {
                work = (string)r["work"];
                if (shown && pendingNames != null) { try { File.WriteAllText(Path.Combine(work, "names.txt"), pendingNames, new UTF8Encoding(false)); } catch { } pendingNames = null; }
                measures = Measures(r);
                foreach (var o in (ArrayList)r["cars"]) cars.Add((Dictionary<string, object>)o);
                selected = cars.Count > 0 ? 0 : -1;
                if (wanted != null) { int at = cars.FindIndex(c => (string)c["name"] == wanted); if (at >= 0) { selected = at; scroll = Math.Max(0, at - 2); } }
                Prep();
                if (shown) Say(editing + Two.T(" من المعرض: إعداداتها محطوطة، غيّر اللي تبي أو اضغط «حوّل» على طول وتتركّب", " from the gallery: its settings are filled in. Change what you like or just press Convert & install"));
                else if (editing != null) Say(Two.T("تعدّل على ", "Editing ") + editing + Two.T(": غيّر اللي تبي واضغط «حوّل» وتتركّب مكانها", ": change what you like and press Convert & install to put it in the same place"));
            });
        }

        static string Measures(Dictionary<string, object> r)
        {
            return string.Format(Two.T("قاعدة العجلات {0} م", "Wheelbase {0} m"), r["wheelbase"]) + "  ·  " + string.Format(Two.T("العرض {0} م", "Track {0} m"), r["track"])
                + "  ·  " + string.Format(Two.T("{0} أبواب", "{0} doors"), r["doors"]);
        }

        static double[] Nums(object o) { return ((IEnumerable)o).Cast<object>().Select(v => Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); }

        void Prep()
        {
            if (work == null || selected < 0 || busy) return;
            var args = new List<string> { "prep", work, (string)cars[selected]["name"] };
            if (flip) args.Add("--flip");
            int size = sizePct;
            if (size != 100) { args.Add("--size"); args.Add(size.ToString()); }
            if (detail != 100) { args.Add("--detail"); args.Add(detail.ToString()); }
            if (lampAs.Count > 0) { args.Add("--lamps"); args.Add(string.Join(";", lampAs.Select(kv => kv.Key + "=" + kv.Value))); }
            if (hitBy.Any(v => v != 0)) { args.Add("--collide"); args.Add(string.Join(",", hitBy)); }
            lastFile = null;
            int car = selected;
            Run(args.ToArray(), r =>
            {
                sizeRan = size;
                if (sizePct != sizeRan) BeginInvoke(new Action(() => { if (!busy && sizePct != sizeRan) ResizeModel(); }));
                var frame = (ArrayList)r["frame"]; var box = (ArrayList)r["box"];
                var next = new Scene { Lo = Nums(frame[0]), Hi = Nums(frame[1]), BoxLo = Nums(box[0]), BoxHi = Nums(box[1]), Ground = Convert.ToDouble(r["ground"]) };
                if (scene != null) { next.Yaw = scene.Yaw; next.Pitch = scene.Pitch; }
                // The model made smaller or bigger: the camera stays where it was, so the game car keeps its size in
                // the picture and the model is seen to change. It moves back only for a model that outgrows the picture.
                if (keepFrame && scene != null && scene.Fit != null && Enumerable.Range(0, 3).All(a => next.Lo[a] > scene.Lo[a] - 0.1 && next.Hi[a] < scene.Hi[a] + 0.1))
                { next.Lo = scene.Lo; next.Hi = scene.Hi; next.Fit = scene.Fit; }
                keepFrame = false;
                try { next.Solids = Solid.Load((string)r["view"]); } catch (Exception e) { Say(Two.T("ما انفتحت المعاينة: ", "The preview did not open: ") + e.Message); return; }
                // the game car's engine room, lowered as the car will have it
                try
                {
                    string bayFile = r.ContainsKey("bay") ? (string)r["bay"] : "";
                    if (bayFile != "")
                    {
                        var parts = new List<KeyValuePair<double, byte[]>>();
                        next.Bay = Bay.Load(bayFile, parts); next.BayParts = parts;
                        next.BayFrom = next.Solids.Take(parts.Count).Select(x => (double[])x.P.Clone()).ToList();
                        next.SetBay(engineDrop / 100.0);
                    }
                }
                catch { next.Bay = null; }
                try { string hitFile = r.ContainsKey("collide") ? (string)r["collide"] : ""; if (hitFile != "") next.Hit = Solid.Load(hitFile); } catch { }
                next.HitMode = next.Hit.Count > 0 ? hitMode : 0;
                if (r.ContainsKey("kept")) next.Kept = Convert.ToInt32(r["kept"]);
                pieceNames = new List<string>(); pieceTags = new List<string>();
                if (r.ContainsKey("names")) foreach (object k in (ArrayList)r["names"]) pieceNames.Add(k.ToString());
                if (r.ContainsKey("tags")) foreach (object k in (ArrayList)r["tags"]) pieceTags.Add(k.ToString());
                while (pieceTags.Count < pieceNames.Count) pieceTags.Add("");
                next.Tags = pieceTags.ToArray();
                next.LampKind = pieceNames.Select(n => n.StartsWith("headlight") ? "head" : n.StartsWith("taillight") || n.StartsWith("brakelight") ? "stop"
                    : n.StartsWith("reversinglight") ? "rev" : n.StartsWith("indicator") ? "ind" : null).ToArray();
                if (r.ContainsKey("covers")) next.Cover = ((ArrayList)r["covers"]).Cast<object>().Select(o => Convert.ToInt32(o) != 0).ToArray();
                LoadTags();
                lampGroups = new List<Dictionary<string, object>>();
                if (r.ContainsKey("lamps")) foreach (object k in (ArrayList)r["lamps"]) lampGroups.Add((Dictionary<string, object>)k);
                if (r.ContainsKey("model_from")) next.ModelFrom = Convert.ToInt32(r["model_from"]);
                try { string stockFile = r.ContainsKey("stock") ? (string)r["stock"] : ""; if (stockFile != "") next.Stock = Solid.Load(stockFile); } catch { }
                next.Whole = whole;
                hitShown = (int[])hitBy.Clone();
                plateBase = new double[2][];
                try
                {
                    var job = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(work, "job.json"), Encoding.UTF8));
                    for (int e = 0; e < 2; e++)
                    {
                        object at;
                        if (!job.TryGetValue(e == 0 ? "plate_f" : "plate_r", out at)) continue;
                        var l = (ArrayList)at;
                        plateBase[e] = new[] { Convert.ToDouble(l[0]), Convert.ToDouble(l[1]), Convert.ToDouble(l[2]) };
                    }
                }
                catch { }
                Scene was = scene;
                scene = next; viewDirty = true; viewFine = true;
                SceneReady(was);
                sizeLevel = (string)r["size"];
                checkOld = (Dictionary<string, object>)r["check"]; checkNew = r.ContainsKey("checknew") ? (Dictionary<string, object>)r["checknew"] : checkOld;
                faults = r.ContainsKey("faults") ? ((ArrayList)r["faults"]).Cast<object>().Select(Convert.ToInt32).ToArray() : new int[0];
                UseCheck();
                // (a car found facing backwards is turned about by itself, once)
                bool back = !turnedOnce && ((ArrayList)checkNew["notes"]).Cast<Dictionary<string, object>>().Any(n => (string)n["tag"] == "front" && (string)n["level"] == "bad");
                if (back) { turnedOnce = true; BeginInvoke(new Action(() => { if (!busy) { flip = !flip; Prep(); } })); }
                var tags = new List<string>();
                foreach (var n in notes)
                {
                    if ((string)n["level"] == "bad" || (string)n["level"] == "warn") tags.Add((string)n["name"]);
                }
                // the list's mark was by measures alone; this one opened the car's file
                if (car < cars.Count && !(install && asNew)) { cars[car]["level"] = grade; cars[car]["why"] = string.Join(Two.T("، ", ", "), tags.Distinct().ToArray()); }
                Say(back ? Two.T("الموتر كان معكوس: أقلبه", "The model was backwards: turning it round") : grade == "good" ? Two.T("جاهزة: اضغط حوّل", "Ready: press Convert") : grade == "warn" ? Two.T("شوف قسم «الفحص»: كل ملاحظة وحلها بضغطة", "See \"Check\": every note has a one-press fix") : "");
            });
        }

        void Build()
        {
            if (work == null || busy) return;
            if (grade == "bad" && Ask(Two.T("الفحص لقى مشكلة كبيرة: ", "The check found a serious problem: ") + verdict + Two.T(".\r\n\r\nتكمل التحويل؟", ".\r\n\r\nConvert anyway?"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var args = new List<string> { "build", work };
            if (hitBy.Any(v => v != 0)) { args.Add("--collide"); args.Add(string.Join(",", hitBy)); }
            if (engineDrop != 0 && !(install && asNew)) { args.Add("--engine-drop"); args.Add(engineDrop.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
            if (plateBy.Any(v => v != 0)) { args.Add("--plate"); args.Add(string.Join(",", plateBy)); }
            if (install)
            {
                if (!IsBinDir(bin)) { BrowseBin(); if (!IsBinDir(bin)) return; }
                args.Add("--install"); args.Add(bin);
                if (asNew)
                {
                    if (Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة، وإضافة سيارة جديدة تبيها مسكّرة: سكّرها وجرب مرة ثانية.", "The game is running, and adding a new car needs it closed: close it and try again.")); return; }
                    string name = editOver != null ? editTitle : NewName();
                    if (name == null) return;
                    args.Add("--new"); args.Add(name);
                    if (!string.IsNullOrEmpty(motorCar)) { args.Add("--motor"); args.Add(motorCar); }
                    if (!string.IsNullOrEmpty(soundCar)) { args.Add("--sound"); args.Add(soundCar); }
                    if (editOver != null) { args.Add("--over"); args.Add(editOver); }
                }
                else if (archive)
                {
                    if (Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة، والتركيب داخل ملفاتها يبيها مسكّرة: سكّرها وجرب مرة ثانية.", "The game is running, and installing inside its files needs it closed: close it and try again.")); return; }
                    args.Add("--archive");
                }
            }
            else if (IsBinDir(bin)) { args.Add("--mods"); args.Add(bin); }
            Run(args.ToArray(), r =>
            {
                lastFile = (string)r["file"]; handSig = HandSig();
                string car = (string)r["car"];
                instLoaded = false;
                if (r.ContainsKey("new"))
                {
                    string made = (string)r["new"];
                    if (editOver != null) editOver = made;
                    Say(Two.T("خلص، وانضافت سيارة جديدة باسم ", "Done. A new car was added, named ") + made + Two.T(". شغّل اللعبة وطلّعها من منيو باسمها.", ". Start the game and spawn it by name from a menu."));
                    Ask(Two.T("خلص التحويل وانضافت للعبة سيارة جديدة، وسيارة اللعبة ", "Converted, and a new car was added to the game. The game's car ") + car + Two.T(" باقية مثل ما هي.\r\n\r\nاسمها في اللعبة: ", " stays as it is.\r\n\r\nIts name in the game: ") + made
                        + Two.T("\r\nرقمها (لو المنيو يطلب رقم): ", "\r\nIts number (if the menu asks for one): ") + r["hash"] + Two.T("\r\n\r\nشغّل اللعبة وطلّعها من منيو بكتابة الاسم.\r\nتحذفها من صفحة «سياراتي المركّبة».\r\n\r\n", "\r\n\r\nStart the game and spawn it by name from a menu.\r\nRemove it on the \"My cars\" page.\r\n\r\n") + r["installed"]);
                }
                else if (r.ContainsKey("archive"))
                {
                    Say(Two.T("خلص، وانكتب داخل ملف اللعبة مكان ", "Done. Written inside the game file in place of ") + car + Two.T(". شغّل اللعبة وطلّعها من منيو.", ". Start the game and spawn it from a menu."));
                    Ask(Two.T("خلص التحويل وانكتب الموتر داخل ملف اللعبة مكان ", "Converted. The model was written inside the game file in place of ") + car + Two.T(".\r\n\r\nشغّل اللعبة وطلّع ", ".\r\n\r\nStart the game and spawn ") + car + Two.T(" من منيو.\r\n\r\n", " from a menu.\r\n\r\n")
                        + r["installed"] + Two.T("\r\n\r\nترجيع ملف اللعبة الأصلي: من الإعدادات.", "\r\n\r\nTo put the original game file back: Settings."));
                }
                else if (r.ContainsKey("installed"))
                {
                    Say(Two.T("خلص، وانحط في اللعبة مكان ", "Done. Installed in the game in place of ") + car + Two.T(". شغّل اللعبة وطلّعها من منيو.", ". Start the game and spawn it from a menu."));
                    Ask(Two.T("خلص التحويل وانحطت في اللعبة مكان ", "Converted and installed in the game in place of ") + car + Two.T(".\r\n\r\nشغّل اللعبة وطلّع ", ".\r\n\r\nStart the game and spawn ") + car + Two.T(" من منيو.\r\n\r\n", " from a menu.\r\n\r\n") + r["installed"]);
                }
                else
                {
                    // the car's files: its three shapes, and its pictures when the model brought any
                    var made = new List<string>();
                    if (r.ContainsKey("files")) foreach (object f in (ArrayList)r["files"]) made.Add(f.ToString());
                    if (made.Count == 0) made.Add(Path.GetFileName(lastFile));
                    Say(Two.T("خلص: حط ملفات الموتر كلها في mods\\CarsVIMod\\cars، و CarsVIMod.dll في mods", "Done: put all the model's files in mods\\CarsVIMod\\cars, and CarsVIMod.dll in mods"));
                    Ask(Two.T("خلص التحويل. الملفات في:\r\n", "Converted. The files are in:\r\n") + Path.GetDirectoryName(lastFile) + "\r\n\r\n" + string.Join("\r\n", made.ToArray())
                        + Two.T("\r\n\r\nحطها كلها في mods\\CarsVIMod\\cars، وحط CarsVIMod.dll اللي جنب البرنامج في mods (بدّل القديم لو موجود).", "\r\n\r\nPut them all in mods\\CarsVIMod\\cars, and the CarsVIMod.dll beside the app in mods (over the old one if there is one)."));
                }
            });
        }

        static Image LoadImage(string path)
        {
            try { return Image.FromStream(new MemoryStream(File.ReadAllBytes(path))); } catch { return null; }
        }

        // ---- The engine ---------------------------------------------------------------------------------------
        // Runs the engine (this program again, with --engine): @P <percent> <text> lines move the bar, @R <json> is the
        // result, @E <text> an error.
        // `fail` takes an error in place of the message box.
        void Run(string[] args, Action<Dictionary<string, object>> done, Action<string> fail = null)
        {
            SetBusy(true);
            var psi = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = DataDir,
            };
            var sb = new StringBuilder("--engine");
            foreach (var a in args) sb.Append(" \"").Append(a.Replace("\"", "").TrimEnd('\\')).Append('"');
            psi.Arguments = sb.ToString();
            psi.EnvironmentVariables["CZFT_DATA"] = DataDir; psi.EnvironmentVariables["CZFT_LANG"] = Two.Ar ? "ar" : "en";
            Dictionary<string, object> result = null;
            string error = null;
            var tail = new List<string>();
            var log = new StringBuilder();
            Process p;
            try { p = new Process { StartInfo = psi, EnableRaisingEvents = true }; p.Start(); }
            catch (Exception e)
            {
                SetBusy(false);
                if (fail != null) { fail(e.Message); return; }
                Ask(Two.T("ما قدرت أشغّل المحرك: ", "The engine could not be started: ") + e.Message);
                return;
            }
            running = p; runningLooks = args[0] == "probe" || args[0] == "prep" || args[0] == "hit";
            DataReceivedEventHandler onLine = (s, e) =>
            {
                if (e.Data == null) return;
                string line = e.Data;
                lock (log) log.AppendLine(Two.S(line));
                BeginInvoke(new Action(() =>
                {
                    if (line.StartsWith("@P "))
                    {
                        int sp = line.IndexOf(' ', 3), pct;
                        if (sp > 0 && int.TryParse(line.Substring(3, sp - 3), out pct)) percent = Math.Max(0, Math.Min(100, pct));
                        Say(sp > 0 ? line.Substring(sp + 1) : line);
                    }
                    else if (line.StartsWith("@R "))
                    {
                        try { result = json.Deserialize<Dictionary<string, object>>(line.Substring(3)); } catch (Exception ex) { error = ex.Message; }
                    }
                    else if (line.StartsWith("@E ")) error = line.Substring(3);
                    else { tail.Add(Two.S(line)); if (tail.Count > 12) tail.RemoveAt(0); }
                }));
            };
            p.OutputDataReceived += onLine;
            p.ErrorDataReceived += onLine;
            p.Exited += delegate
            {
                p.WaitForExit(); // the last lines
                BeginInvoke(new Action(() => BeginInvoke(new Action(() =>
                {
                    try { lock (log) File.WriteAllText(Path.Combine(DataDir, "last-run.log"), log.ToString(), Encoding.UTF8); } catch { }
                    SetBusy(false);
                    running = null;
                    if (halted != null) { Action then = halted; halted = null; then(); return; }
                    if (error == null && result == null) error = Two.T("وقف بدون نتيجة:\r\n", "Stopped with no result:\r\n") + string.Join("\r\n", tail.ToArray());
                    if (error != null && fail != null) { fail(error); Invalidate(); return; }
                    if (error != null)
                    {
                        Say(Two.T("صار خطأ: ", "Error: ") + Two.S(error).Split('\n')[0]);
                        Ask(error + Two.T("\r\n\r\nالتفاصيل في: ", "\r\n\r\nDetails in: ") + Path.Combine(DataDir, "last-run.log"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    done(result);
                    Invalidate();
                }))));
            };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }

        // ---- GitHub -------------------------------------------------------------------------------------------
        static System.Version ParseVersion(string text)
        {
            System.Version v;
            if (text != null && System.Version.TryParse(text.TrimStart('v', 'V'), out v)) return v;
            return new System.Version(0, 0, 0);
        }

        static WebClient Client()
        {
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "Czft-App/" + AppVersion;
            c.Encoding = Encoding.UTF8;
            return c;
        }

        static string Sha(object digest)
        {
            string d = digest as string;
            if (d != null && d.StartsWith("sha256:") && d.Length == 71) return d.Substring(7).ToLowerInvariant();
            return "";
        }

        static bool IsZip(string name) { return name.StartsWith("Czft-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase); }

        // The API first; when it refuses (its limit is 60 asks an hour from one address) the release page,
        // which is not limited and lists the same files and SHA-256s.
        static Release GetLatest()
        {
            try { return GetLatestApi(); }
            catch (WebException apiError)
            {
                try { return GetLatestPage(); }
                catch (Exception) { throw apiError; }
            }
        }

        static Release GetLatestApi()
        {
            string text;
            using (var c = Client())
            {
                c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                text = c.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");
            }
            var r = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(text);
            var rel = new Release { Tag = (string)r["tag_name"] };
            rel.Version = ParseVersion(rel.Tag);
            foreach (var o in (object[])r["assets"])
            {
                var a = (Dictionary<string, object>)o;
                string name = (string)a["name"];
                object digest;
                a.TryGetValue("digest", out digest);
                if (IsZip(name)) { rel.ZipName = name; rel.ZipUrl = (string)a["browser_download_url"]; rel.ZipSha256 = Sha(digest); }
            }
            return rel;
        }

        static Release GetLatestPage()
        {
            var q = (HttpWebRequest)WebRequest.Create("https://github.com/" + Repo + "/releases/latest");
            q.UserAgent = "Czft-App/" + AppVersion;
            q.AllowAutoRedirect = false;
            string where;
            using (var r = (HttpWebResponse)q.GetResponse()) where = r.Headers["Location"] ?? "";
            int at = where.IndexOf("/releases/tag/", StringComparison.Ordinal);
            if (at < 0) throw new WebException("no latest release");
            string tag = Uri.UnescapeDataString(where.Substring(at + 14));
            string html;
            using (var c = Client()) html = c.DownloadString("https://github.com/" + Repo + "/releases/expanded_assets/" + Uri.EscapeDataString(tag));
            var rel = new Release { Tag = tag, Version = ParseVersion(tag) };
            var links = System.Text.RegularExpressions.Regex.Matches(html, "href=\"(/" + System.Text.RegularExpressions.Regex.Escape(Repo) + "/releases/download/[^\"]+)\"");
            for (int i = 0; i < links.Count; i++)
            {
                string href = links[i].Groups[1].Value;
                string name = Uri.UnescapeDataString(href.Substring(href.LastIndexOf('/') + 1));
                int from = links[i].Index, to = i + 1 < links.Count ? links[i + 1].Index : html.Length;
                var d = System.Text.RegularExpressions.Regex.Match(html.Substring(from, to - from), "sha256:[0-9a-f]{64}");
                if (IsZip(name)) { rel.ZipName = name; rel.ZipUrl = "https://github.com" + href; rel.ZipSha256 = Sha(d.Success ? d.Value : null); }
            }
            return rel;
        }

        static string FileSha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")));
        }

        // At start, quietly: the pill turns orange when a newer release is out.
        void CheckForUpdates(bool loud)
        {
            // (the program's one updater is on its main page)
            if (loud) Say(Two.T("التحديث من الصفحة الرئيسية للبرنامج", "Updates are on the app's main page"));
            if (loud || !loud) return;
#pragma warning disable 162
            Task.Factory.StartNew(() =>
            {
                Release rel = null;
                try { rel = GetLatest(); } catch { }
                BeginInvoke(new Action(() =>
                {
                    if (rel == null || rel.ZipUrl == null) return;
                    latest = rel;
                    if (rel.Version > ParseVersion(AppVersion) && !busy && model == null)
                        Say(Two.T("في نسخة جديدة ", "A new version is out: ") + rel.Tag + Two.T(": اضغط «حدّث» فوق", ". Press \"Update\" above"));
                    Invalidate();
                }));
            });
        }

        // ---- The app itself -----------------------------------------------------------------------------------
        static string ExePath { get { return Application.ExecutablePath; } }

        static void CleanOldExe()
        {
            string old = ExePath + ".old";
            for (int i = 0; i < 10 && File.Exists(old); i++)
            {
                try { File.Delete(old); } catch { System.Threading.Thread.Sleep(300); }
            }
        }

        // The engine was Python files in engine\ up to 1.0.0; an update leaves them behind, and nothing uses them now.
        static void CleanOldEngine()
        {
            try
            {
                string dir = Path.Combine(AppDir, "engine");
                if (!Directory.Exists(dir) || !File.Exists(CarsVI.ModFiles.Dll)) return;
                foreach (var n in new[] { "carconv.py", "bl_car.py", "import_obj.py", "export_obj.py", "partinfo.py", "rpf9.py", "zft.py" })
                    if (File.Exists(Path.Combine(dir, n))) File.Delete(Path.Combine(dir, n));
                string cache = Path.Combine(dir, "__pycache__");
                if (Directory.Exists(cache)) Directory.Delete(cache, true);
            }
            catch { }
        }

        // Downloads the release zip (checked against its SHA-256), puts its files over these ones (data\ is not in it)
        // and starts the new Czft.exe: the running exe is renamed out of the way first, which Windows allows.
        void UpdateApp()
        {
            if (busy || latest == null || latest.ZipUrl == null) return;
            var rel = latest;
            if (Ask(Two.T("تحدّث Czft من v", "Update Czft from v") + AppVersion + Two.T(" إلى ", " to ") + rel.Tag + Two.T("؟\r\n\r\nإعداداتك وملفاتك في data تبقى مثل ما هي.", "?\r\n\r\nYour settings and files in data stay as they are."), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            SetBusy(true);
            Say(Two.T("أنزّل ", "Downloading ") + rel.Tag + "...");
            Task.Factory.StartNew(() =>
            {
                string root = Path.Combine(DataDir, "update");
                string zip = Path.Combine(root, rel.ZipName);
                string old = ExePath + ".old";
                bool moved = false;
                try
                {
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                    Directory.CreateDirectory(root);
                    using (var c = Client()) c.DownloadFile(rel.ZipUrl, zip);
                    if (rel.ZipSha256 != "" && FileSha256(zip) != rel.ZipSha256) throw new Exception(Two.T("الملف اللي نزل ما يطابق بصمته في GitHub (SHA-256)", "The downloaded file does not match its checksum on GitHub (SHA-256)"));
                    string files = Path.Combine(root, "files");
                    ZipFile.ExtractToDirectory(zip, files);
                    string exe = Directory.GetFiles(files, "Czft.exe", SearchOption.AllDirectories).OrderBy(f => f.Length).FirstOrDefault();
                    if (exe == null || !File.Exists(Path.Combine(Path.GetDirectoryName(exe), "CarsVIMod.dll"))) throw new Exception(Two.T("ملف التحديث ناقص", "The update file is incomplete"));
                    string from = Path.GetDirectoryName(exe);
                    Say(Two.T("أركّب ", "Installing ") + rel.Tag + "...");
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(ExePath, old);
                    moved = true;
                    foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                    {
                        string rest = f.Substring(from.Length).TrimStart('\\');
                        if (rest.StartsWith("data\\", StringComparison.OrdinalIgnoreCase)) continue;
                        string to = Path.Combine(AppDir, rest);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(f, to, true);
                    }
                    try { Directory.Delete(root, true); } catch { }
                    Process.Start(new ProcessStartInfo(ExePath, "--updated") { UseShellExecute = false });
                    BeginInvoke(new Action(Close));
                }
                catch (Exception e)
                {
                    try { if (moved && !File.Exists(ExePath) && File.Exists(old)) File.Move(old, ExePath); } catch { }
                    Say(Two.T("ما تم التحديث: ", "The update failed: ") + e.Message);
                    SetBusy(false);
                }
            });
        }
    }
}
