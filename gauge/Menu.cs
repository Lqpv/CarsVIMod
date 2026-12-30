// ManualVI in-game menu: drawn here from the state manual6.dll keeps in Larp\logs\manual6-menu.txt
// (open, selected row, the rows, drive layout, manual), with the gauge's settings from gauge.ini.
// The DLL takes the keys and the pad; this window never takes the focus or a click.
// Labels follow the menu's own language (its last row), else ManualVI.exe's
// (%LOCALAPPDATA%\ManualVI\settings.txt). Its accent is the gauge's colour. Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Manual6
{
    // What opens the menu: a key and buttons of the pad, in menu.ini (the mod reads it again when it changes; menu.rs).
    public static class MenuOpener
    {
        public const string DefaultKey = "24", DefaultPad = "rb+right";

        static string FilePath { get { return Path.Combine(Path.GetDirectoryName(GaugeSettings.FilePath), "menu.ini"); } }

        static string Read(string key, string usual)
        {
            try
            {
                if (File.Exists(FilePath))
                    foreach (string raw in File.ReadAllLines(FilePath))
                    {
                        int eq = raw.IndexOf('=');
                        if (eq > 0 && raw.Substring(0, eq).Trim().ToLowerInvariant() == key) return raw.Substring(eq + 1).Trim().ToLowerInvariant();
                    }
            }
            catch { }
            return usual;
        }

        public static string Key { get { return Read("openkey", DefaultKey); } }
        public static string Pad { get { return Read("openpad", DefaultPad); } }

        // One line of menu.ini changed, the others as they are.
        public static bool Save(string key, string value)
        {
            for (int tries = 0; tries < 5; tries++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var lines = File.Exists(FilePath) ? new List<string>(File.ReadAllLines(FilePath)) : new List<string>();
                    int at = lines.FindIndex(l => l.IndexOf('=') > 0 && l.Substring(0, l.IndexOf('=')).Trim().ToLowerInvariant() == key);
                    if (at >= 0) lines[at] = key + "=" + value; else lines.Add(key + "=" + value);
                    string tmp = FilePath + ".new";
                    File.WriteAllLines(tmp, lines.ToArray(), new System.Text.UTF8Encoding(false));
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                    return true;
                }
                catch { System.Threading.Thread.Sleep(40); }
            }
            return false;
        }

        // "ctrl+75" -> "Ctrl + F6"; "" for none.
        public static string KeyName(string spec)
        {
            if (string.IsNullOrEmpty(spec)) spec = DefaultKey;
            if (spec == "off") return "";
            var words = new List<string>();
            foreach (string part in spec.Split('+'))
            {
                int vk;
                if (part == "ctrl") words.Add("Ctrl");
                else if (part == "shift") words.Add("Shift");
                else if (part == "alt") words.Add("Alt");
                else if (int.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out vk)) words.Add(KeyName(vk));
            }
            return string.Join(" + ", words.ToArray());
        }

        static string KeyName(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39 || vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0x09: return "Tab"; case 0x13: return "Pause"; case 0x14: return "Caps Lock"; case 0x20: return "Space";
                case 0x21: return "Page Up"; case 0x22: return "Page Down"; case 0x23: return "End"; case 0x24: return "Home";
                case 0x2C: return "Print Screen"; case 0x2D: return "Insert"; case 0x2E: return "Delete";
                case 0x6A: return "Num *"; case 0x6B: return "Num +"; case 0x6D: return "Num -"; case 0x6E: return "Num ."; case 0x6F: return "Num /";
                case 0x90: return "Num Lock"; case 0x91: return "Scroll Lock";
                case 0xBA: return ";"; case 0xBB: return "="; case 0xBC: return ","; case 0xBD: return "-"; case 0xBE: return "."; case 0xBF: return "/";
                case 0xC0: return "`"; case 0xDB: return "["; case 0xDC: return "\\"; case 0xDD: return "]"; case 0xDE: return "'";
            }
            return ((Keys)vk).ToString();
        }

        // "rb+right" -> "R1 + ►"; "" for none.
        public static string PadName(string spec)
        {
            if (string.IsNullOrEmpty(spec)) spec = DefaultPad;
            if (spec == "off") return "";
            var words = new List<string>();
            foreach (string part in spec.Split('+'))
                switch (part)
                {
                    case "lb": words.Add("L1"); break;
                    case "rb": words.Add("R1"); break;
                    case "left": words.Add("◄"); break;
                    case "right": words.Add("►"); break;
                    case "up": words.Add("▲"); break;
                    case "down": words.Add("▼"); break;
                    default: words.Add(part.ToUpperInvariant()); break;
                }
            return string.Join(" + ", words.ToArray());
        }
    }

    public class MenuOverlay : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; public SZ(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);

        // Logical sizes (pixels at 100%).
        const float W = 480, HEAD = 84, SECTION = 30, ROW = 44, HINT = 52, FOOT = 62, PAD = 14, TILE = 30;

        readonly string file;
        readonly Rectangle screen;
        readonly float dpi;
        Dictionary<string, string> state = new Dictionary<string, string>();
        string lastText = "";
        string lang = "ar";
        string lastPage = "";
        float fade, selY = -1;
        long lastRead, lastTop;

        public bool IsOpen { get { return Get("open") == "1"; } }
        // On the gauge's page: the gauge is shown there even on foot, to see the changes.
        public bool GaugePage { get { return IsOpen && Get("page") == "gauge"; } }
        // On one of that page's performance rows: the panel is shown too.
        public bool PerfPage { get { return GaugePage && Selected().StartsWith("perf"); } }
        // The menu's language, for the performance panel too.
        public string Lang { get { return lang; } }
        // What is shown of the gauge (and of its panel, on the gauge's page): the menu keeps off it. Empty: nothing.
        public Rectangle Avoid;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // layered, click-through, tool window, no activate
                return cp;
            }
        }

        public MenuOverlay(string file, Rectangle screen, float dpi)
        {
            this.file = file;
            this.screen = screen;
            this.dpi = dpi;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(screen.X, screen.Y, 1, 1);
        }

        string Get(string k) { string v; return state.TryGetValue(k, out v) ? v : ""; }

        string[] Rows() { return Get("rows").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); }

        string Selected()
        {
            string[] rows = Rows();
            int sel; int.TryParse(Get("sel"), out sel);
            return sel >= 0 && sel < rows.Length ? rows[sel] : "";
        }

        void Read()
        {
            string text = "";
            try { if (File.Exists(file)) text = File.ReadAllText(file); } catch { return; }
            if (text == lastText) return;
            bool wasOpen = IsOpen;
            lastText = text;
            var s = new Dictionary<string, string>();
            foreach (var line in text.Split('\n'))
            {
                int i = line.IndexOf('=');
                if (i > 0) s[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            state = s;
            // The menu's own language (its last row), else the app's.
            string l = Get("lang");
            if (l == "ar" || l == "en") lang = l;
            else if (IsOpen && !wasOpen) lang = Language();
        }

        static string Language()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManualVI", "settings.txt");
                if (File.Exists(f))
                    foreach (var line in File.ReadAllLines(f))
                        if (line.StartsWith("Lang=")) return line.Substring(5).Trim() == "en" ? "en" : "ar";
            }
            catch { }
            return "ar";
        }

        // Called by the gauge's timer: reads the state (20 times a second), fades, draws. Whether it is open.
        public bool Tick(long now, float dt, GaugeSettings set)
        {
            if (string.IsNullOrEmpty(file)) return false;
            if (now - lastRead >= 50) { lastRead = now; Read(); }
            bool open = IsOpen;
            fade += ((open ? 1f : 0f) - fade) * (1 - (float)Math.Exp(-dt * 16));
            if (!open && fade < 0.01f) { if (Visible && Width > 1) Present(null, 0); return false; }
            if (now - lastTop >= 250)
            {
                lastTop = now;
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
            }
            using (var bmp = Draw(set, dt)) Present(bmp, fade);
            return open;
        }

        // ---- Text ---------------------------------------------------------------------------------------------
        bool Ar { get { return lang == "ar"; } }
        string L(string ar, string en) { return Ar ? ar : en; }

        // On the cars' page the rows are car0, car1 ...: places in the list the mod sent ("cars=", '|' between them).
        static int CarRow(string row)
        {
            int i;
            return row.StartsWith("car") && row != "cars" && int.TryParse(row.Substring(3), out i) ? i : -1;
        }

        string Label(string row)
        {
            int car = CarRow(row);
            if (car >= 0) { string[] t = Get("cars").Split('|'); return car < t.Length ? t[car] : ""; }
            switch (row)
            {
                case "cars": return L("سياراتي المركّبة", "My installed cars");
                case "drive": return L("نوع الدفع", "Drive layout");
                case "manual": return L("القير العادي", "Manual gearbox");
                case "quickshift": return L("التبديل السريع", "Quick shift");
                case "slideaid": return L("مساعد التفحيط للخلف", "Reverse slide assist");
                case "garagepage": return L("خيارات الكراج", "Garage options");
                case "garage": return L("قائمة تعديل الكراج", "Garage tuning menu");
                case "kits": return L("كل تعديلات الكراج", "All garage options");
                case "free": return L("تعديلات الكراج مجانية", "Free garage");
                case "anycar": return L("أي سيارة تدخل الكراج", "Any vehicle in garages");
                case "height": return L("ارتفاع السيارة", "Ride height");
                case "wheelpos": return L("مكان الكفرات", "Wheel position");
                case "tyresize": return L("حجم التاير", "Tire size");
                case "balance": return L("الوزنية", "Balance");
                case "balsetup": return L("الوزنية المستخدمة", "Balance in use");
                case "balnew": return L("احفظها باسم", "Save with a name");
                case "balsaves": return L("تعديل المحفوظة", "Edit the saved one");
                case "balupdate": return L("احفظ التعديل عليها", "Save the changes to it");
                case "balrename": return L("غيّر اسمها", "Rename it");
                case "baldelete": return L("احذفها", "Delete it");
                case "balkit": return L("وزنية الدرفت من اللعبة", "Game's Drift Setup");
                case "balname": return Get("nameagain") == "1" ? L("غيّر الاسم", "Rename") : L("احفظ باسم", "Save with a name");
                case "balweight": return L("الوزن", "Weight");
                case "balsusp": return L("المساعدات والنوابض", "Springs and dampers");
                case "baltyre": return L("الكفرات", "Tyres");
                case "baldiff": return L("الدفرنش", "Differentials");
                case "balcg": return L("ارتفاع الوزن", "Weight height");
                case "balfore": return L("الوزن قدام / ورا", "Weight front / rear");
                case "balside": return L("الوزن يمين / يسار", "Weight right / left");
                case "ballean": return L("مسكة الميلان", "Lean grip");
                case "balgripf": return L("مسكة القدامية", "Front grip");
                case "balgripr": return L("مسكة الخلفية", "Rear grip");
                case "balspringf": return L("نوابض قدام", "Front springs");
                case "balspringr": return L("نوابض ورا", "Rear springs");
                case "balbumpf": return L("مساعدات قدام: النزول", "Front dampers: bump");
                case "balbumpr": return L("مساعدات ورا: النزول", "Rear dampers: bump");
                case "balrebf": return L("مساعدات قدام: الرجعة", "Front dampers: rebound");
                case "balrebr": return L("مساعدات ورا: الرجعة", "Rear dampers: rebound");
                case "balrollf": return L("عمود التوازن قدام", "Front anti-roll bar");
                case "balrollr": return L("عمود التوازن ورا", "Rear anti-roll bar");
                case "baldifff": return L("قفل الدفرنش القدامي", "Front diff lock");
                case "baldiffr": return L("قفل الدفرنش الخلفي", "Rear diff lock");
                case "baldiffc": return L("قفل الوسط (الدبل)", "Centre diff lock");
                case "balhelp": return L("مساعدة اللعبة بالقلب", "Game's roll help");
                case "balcatch": return L("مسكة الدركسون وأنت رافع", "Steering catch");
                case "gauge": return L("العداد ولوحة الأداء", "Gauge and performance");
                case "menu": return L("إعدادات المنيو", "Menu settings");
                case "menulang": return L("اللغة", "Language");
                case "show": return L("إظهار العداد", "Show the gauge");
                case "style": return L("الشكل", "Style");
                case "theme": return L("اللون", "Colour");
                case "size": return L("الحجم", "Size");
                case "opacity": return L("الوضوح", "Opacity");
                case "units": return L("وحدة السرعة", "Speed unit");
                case "perfshow": return L("الأوقات والسرعة و G", "Times, speed and G");
                case "perfpower": return L("الحصان والعزم", "Power and torque");
                case "perfreset": return L("تصفير الأرقام", "Reset the figures");
                case "place":
                case "menuplace": return L("المكان", "Position");
                case "gaugex":
                case "menux": return L("يمين / يسار", "Right / left");
                case "gaugey":
                case "menuy": return L("فوق / تحت", "Up / down");
                case "menusize": return L("حجم المنيو", "Menu size");
                case "garagear": return L("الكراج بالعربي", "Garage in Arabic");
            }
            return row;
        }

        string Section(string row)
        {
            if (CarRow(row) >= 0) return L("اختر موتر: يطلع قدامك وأنت راكبه", "PICK A CAR: IT COMES WITH YOU IN IT") + "   " + Get("carsat") + " / " + Get("carscount");
            if (row == "slideaid" || row == "balhelp" || row == "balcatch") return L("أنظمة اللعبة", "GAME SYSTEMS");
            if (row.StartsWith("bal") && row != "balance") return L("الميلان ", "LEAN ") + Get("balnow") + "°   " + L("قوة اللفة ", "CORNERING ") + Tenths(Get("balg")) + " G   " + L("أطول رفعة ", "LONGEST LIFT ") + Tenths(Get("balbest")) + L(" ث", " s");
            switch (row)
            {
                case "cars": return L("السيارات", "CARS");
                case "drive": case "manual": case "quickshift": case "balance": return L("القيادة", "DRIVING");
                case "garagepage": case "garage": case "kits": case "free": case "anycar": case "height": case "wheelpos": case "tyresize": return L("الكراج", "GARAGE");
                case "gauge": case "menu": case "menulang": return L("الإعدادات", "SETTINGS");
                case "show": case "style": case "theme": case "size": case "opacity": case "units": return L("العداد", "GAUGE");
                case "perfshow": case "perfpower": case "perfreset": return L("لوحة الأداء", "PERFORMANCE PANEL");
                case "place": case "gaugex": case "gaugey": return L("مكان العداد", "GAUGE POSITION");
                case "garagear": return L("الكراج", "GARAGE");
                case "menusize": return L("المنيو", "MENU");
                case "menuplace": case "menux": case "menuy": return L("مكان المنيو", "MENU POSITION");
            }
            return "";
        }

        // Where the car asked for stands: loading, or why it did not come and what to do about it.
        string CarSaid(string word, string title, string about)
        {
            switch (word)
            {
                case "loading": return L("جاري تحميل " + title + "… انتظر شوي.", "Loading " + title + "… wait a little.");
                case "made": return L("طلعت " + title + ".", title + " is here.");
                case "world": return L("ادخل عالم اللعبة أول، وبعدها اختر السيارة.", "Enter the game's world first, then pick the car.");
                case "noturn": return L("اللعبة ما ردت: انتظر لين تخلص شاشة التحميل أو اطلع من قائمة اللعبة، وجرّب مرة ثانية.", "The game did not answer: wait for its loading screen, or leave its own menu, and try again.");
                case "slow": return L("السيارة ما تحمّلت في وقتها. جرّب مرة ثانية.", "The car did not load in time. Try again.");
                case "notmade": return L("اللعبة ما طلّعت السيارة هنا. رح لمكان واسع وجرّب مرة ثانية.", "The game did not make the car here. Go to an open place and try again.");
                case "missing": return L("ملفات السيارة " + about + " ناقصة. سكّر اللعبة وافتح صفحة سياراتي في البرنامج واضغط صلّحها.", "Files of the car " + about + " are missing. Close the game, open My cars in the program and press Mend.");
                case "tables": return L("ملفات السيارات المستقلة قديمة أو ناقصة. سكّر اللعبة وافتح صفحة سياراتي في البرنامج واضغط صلّحها.", "The new cars' files are old or incomplete. Close the game, open My cars in the program and press Mend.");
                case "path": return L("مسار مجلد اللانشر طويل أو فيه حروف غير إنجليزية. انقله لمسار قصير مثل C:\\Games.", "The runner's folder path is too long or not in English letters. Move it to a short one like C:\\Games.");
                case "othermod": return L("فيه مود سيارات ثاني ماخذ مكان السيارات المستقلة. وقّفه وشغّل اللعبة مرة ثانية.", "Another car mod has taken the new cars' place in the game. Turn it off and start the game again.");
                case "nohook": return L("ما قدر المود يشتغل مع هاللعبة: يمكن نسخة ثانية أو فيه مود ثاني متعارض معه.", "The mod could not hook this game: another build, or another mod in its way.");
            }
            return word;
        }

        // One line about the selected row, under the rows.
        string Hint(string row)
        {
            if (CarRow(row) >= 0 && Get("carsaid") != "") return CarSaid(Get("carsaid"), Get("cartitle"), Get("carabout"));
            if (row.StartsWith("bal") && row != "balance" && Get("balcar") != "1") return L("اركب سيارة وحرّكها شوي وتشتغل. ما تشتغل على الدبابات.", "Get in a car and drive a little. Not for motorbikes.");
            if (CarRow(row) >= 0) return L("Enter أو A يطلّع الموتر. Backspace أو B يرجع.", "Enter or A brings the car. Backspace or B goes back.");
            switch (row)
            {
                case "cars": return Get("carscount") == "0" ? L("ما فيه سيارات مركّبة: ركّب موتر من البرنامج أول.", "No cars installed: add one with the app first.") : L("السيارات اللي ركّبتها من البرنامج: اختر وحدة وتطلع قدامك.", "The cars you added with the app: pick one and it comes before you.");
                case "drive": return L("دفع السيارة: الأصلي أو رباعي أو خلفي أو أمامي.", "Which wheels drive the car: stock, all, rear or front.");
                case "manual": return L("أنت تبدّل القير بنفسك: ○ يرفع، □ ينزل، L1 كلتش.", "You change gear yourself: B up, X down, LB clutch.");
                case "quickshift": return L("القير يدخل على طول مع الضغطة وبأي سرعة.", "The gear goes in at once on the press, at any speed.");
                case "slideaid": return L("شغّال: البنزين يبقى بنزين والكفرات تدور وأنت راجع عكس القير. طافي: طريقة اللعبة (بريك تلقائي).", "On: the gas stays the gas and the tyres keep spinning while you travel against the gear. Off: the game's own way (it brakes).");
                case "garage":
                    switch (Get("garage"))
                    {
                        case "1": return L("تفتح قائمة Vice Auto Customs وين ما كنت واقف.", "Opens the menu of Vice Auto Customs wherever you stand.");
                        case "2": return L("الكراج يتجهّز، انتظر شوي. اضغط للإلغاء.", "Getting the garage ready, wait a little. Press to cancel.");
                        case "3": return L("القائمة مفتوحة. اضغط للإلغاء.", "The menu is open. Press to cancel.");
                        case "4": return L("القائمة تتقفل…", "The menu is closing…");
                        case "5": return L("الكراج ما يقبل هالسيارة. اضغط وجرّب مرة ثانية.", "The garage does not take this vehicle. Press to try again.");
                        case "6": return L("ما تجهّز الكراج. اضغط وجرّب مرة ثانية.", "The garage could not be got ready. Press to try again.");
                    }
                    return L("اللعبة ما جهزت للحين. اركب سيارة وجرّب.", "The game is not ready yet. Get in a car and try.");
                case "kits": return L("مفتوحة: كل ستايلات التعديل والدرفت في أي كراج. مقفلة: مثل اللعبة الأصلية. يمشي من فتحة الكراج الجاية.", "Unlocked: every tuning style and the drift setup in any garage. Locked: as the game has it. From the next time a garage opens.");
                case "free": return L("شغّال: كل تعديل في الكراج ينكتب عليه «مجاني» وما ينخصم من فلوسك شي. طافي: أسعار اللعبة.", "On: every garage item reads FREE and nothing is taken from your money. Off: the game's prices.");
                case "anycar": return L("شغّال: الكراج يقبل أي سيارة، حتى سيارات الشرطة والجيش. طافي: مثل اللعبة الأصلية.", "On: garages take any vehicle, police and army ones too. Off: as in the game.");
                case "height": return L("شغّال: خانة Suspensions في قسم الكفرات بالكراج والارتفاع اللي ثبّته. طافي: تختفي الخانة والسيارة ترجع لارتفاعها الأصلي.", "On: the garage's Suspensions row and the heights you set. Off: the row is gone and cars are back at their own height.");
                case "wheelpos": return L("شغّال: خانات Wheel Position و Camber و Wheel Spacing في قسم الكفرات بالكراج واللي ثبّته فيها. طافي: تختفي الخانات والكفرات ترجع لمكانها وميلانها الأصلي.", "On: the garage's Wheel Position, Camber and Wheel Spacing rows and what you set in them. Off: the rows are gone and wheels are back in their own place and tilt.");
                case "tyresize": return L("شغّال: خانة Tire Size في قسم الكفرات بالكراج، تكبّر التاير وتصغّره والجنط على مقاسه. طافي: تختفي الخانة والتاير يرجع لحجمه الأصلي.", "On: the Tire Size row in the garage's Wheels tab, which makes the tires bigger or smaller round the same rims. Off: the row is gone and the tires are back at their own size.");
                case "balance": return L("توزن السيارة على سواقتك عشان ترفع على كفرين جانبيين.", "Set the car's balance to your driving, for two side wheels.");
                case "balsetup": return L("كل سيارة لها وزنياتها، ونوع الدفع محفوظ معها. ◄ ► يبدّل بينها، والأصلي مثل اللعبة.", "Each car has its own, with its drive layout. ◄ ► goes through them; stock is the game's.");
                case "balnew": return L("يحفظ كل الوزنية ونوع الدفع لهالسيارة بالاسم اللي تكتبه.", "Keeps the whole balance and the drive layout for this car, with the name you type.");
                case "balkit": return Get("balkitcan") == "0" ? L("للسيارات بس، ما تركب على هالمركبة.", "For cars only: it does not go on this vehicle.")
                    : L("نفس Drift Setup اللي في الكراج، بس كفراتك تبقى مثل ما هي. إذا طفّيتها يرجع اللي كان على السيارة، وتنحفظ مع الوزنية.", "The garage's Drift Setup, but your tyres stay as they are. Off puts back what the car had. Saved with the balance.");
                case "balsaves": return L("تحفظ التعديل على الوزنية المستخدمة، تغيّر اسمها، أو تحذفها.", "Save changes to the balance in use, rename it, or delete it.");
                case "balupdate":
                    if (Get("balchosen") == "") return L("اختر وزنية محفوظة أول من خانة الوزنية المستخدمة.", "Pick a saved balance first, in Balance in use.");
                    return Get("balsetup") == "2" ? L("التعديل ياخذ مكان القديم في نفس الوزنية.", "Your changes take the place of what it had.") : L("ما فيه تعديل جديد عليها.", "Nothing changed since it was saved.");
                case "balrename": return Get("balchosen") == "" ? L("اختر وزنية محفوظة أول من خانة الوزنية المستخدمة.", "Pick a saved balance first, in Balance in use.") : L("الاسم بس يتغيّر والوزنية مثل ما هي.", "Only its name changes.");
                case "baldelete":
                    if (Get("balchosen") == "") return L("اختر وزنية محفوظة أول من خانة الوزنية المستخدمة.", "Pick a saved balance first, in Balance in use.");
                    return L("تنحذف والسيارة ترجع لوزنيتها الأصلية. ما ترجع بعد الحذف.", "It is gone for good, and the car is back at its own balance.");
                case "balweight": return L("ارتفاع الوزن ومكانه: أهم شي للرفعة على الجنب.", "How high the weight sits and where: what matters most for lifting.");
                case "balsusp": return L("النوابض والمساعدات وعمود التوازن، القدام لحاله والورا لحاله.", "Springs, dampers and anti-roll bars, front and rear apart.");
                case "baltyre": return L("مسكة الكفرات في اللفة وهي مايلة.", "How the tyres hold in a corner and while leaning.");
                case "baldiff": return L("قفل القدامي والخلفي والوسط.", "Locks for the front, the rear and the centre.");
                case "balcg": return L("كل ما زاد رفعت السيارة أسهل، وانقلبت أسهل.", "Higher lifts more easily, and rolls over more easily.");
                case "balfore": return L("قدام: المقدمة أثقل والمؤخرة تطلع أسهل. ورا: العكس.", "Forward: a heavier nose and a looser tail. Back: the other way.");
                case "balside": return L("السيارة ترفع أسهل إذا لفيت لجهة الوزن الخفيفة. 0 = في النص.", "She lifts more easily on her lighter side. 0 = in the middle.");
                case "ballean": return L("كم تمسك الكفرات والسيارة مايلة. 0 = اللعبة الأصلية، تزحلق إذا مالت.", "How well the tyres hold while leaning. 0 = the game's own: they slide.");
                case "balgripf": return L("أكثر = المقدمة تلف أحد وترفع بدل ما تزحلق.", "More: the nose turns in harder, and lifts instead of sliding.");
                case "balgripr": return L("أكثر = المؤخرة تثبت وترفع. أقل = تفحّط.", "More: the tail holds and lifts. Less: it slides out.");
                case "balspringf": return L("أقسى = المقدمة تميل أقل. ارتفاع السيارة ما يتغير.", "Stiffer: the nose leans less. The ride height stays.");
                case "balspringr": return L("أقسى = المؤخرة تميل أقل. ارتفاع السيارة ما يتغير.", "Stiffer: the tail leans less. The ride height stays.");
                case "balbumpf": return L("قساوة المساعد وهو ينضغط. أقسى = المقدمة تنزل أبطأ.", "Stiffness while being pressed. Stiffer: the nose goes down slower.");
                case "balbumpr": return L("قساوة المساعد وهو ينضغط. أقسى = المؤخرة تنزل أبطأ.", "Stiffness while being pressed. Stiffer: the tail goes down slower.");
                case "balrebf": return L("قساوة المساعد وهو يفتح. أقسى = المقدمة ترجع أبطأ وما ترتد.", "Stiffness while opening. Stiffer: the nose comes back slower, no bounce.");
                case "balrebr": return L("قساوة المساعد وهو يفتح. أقسى = المؤخرة ترجع أبطأ وما ترتد.", "Stiffness while opening. Stiffer: the tail comes back slower, no bounce.");
                case "balrollf": return L("أكثر = المقدمة ما تميل والكفر الداخلي يرفع أسرع.", "More: the nose stays flat and its inner wheel lifts sooner.");
                case "balrollr": return L("أكثر = المؤخرة ما تميل والكفر الداخلي يرفع أسرع.", "More: the tail stays flat and its inner wheel lifts sooner.");
                case "baldifff": return L("الكفرين القدام يدورون سوا. الدركسون يثقل. للدفع الرباعي أو الأمامي.", "The front wheels turn together; heavier steering. For AWD or FWD.");
                case "baldiffr": return L("الكفرين الخلف يدورون سوا: العزم ما يضيع على الكفر اللي بالهواء.", "The rear wheels turn together: no power lost to the one in the air.");
                case "baldiffc": return L("القدام والورا يدورون سوا. للدفع الرباعي بس.", "Front and rear turn together. For AWD only.");
                case "balcatch": return L("كم يرجّعك الدركسون إذا لفيت لجهة الميلان. 0 = اللعبة الأصلية، ضعيفة. 100 = واقعية.", "How well steering to the low side stands the car up. 0 = the game's own, weak. 100 = as a real car.");
                case "balhelp": return L("شغّال: طبيعي، اللعبة تلف السيارة مع الدركسون إذا طارت أو انقلبت. طافي: ما تتدخل أبد.", "On: as in the game, which turns a car over with the steering when it flies or lies over. Off: it never steps in.");
                case "garagepage": return L("كل التعديلات، والمجاني، وأي سيارة، وارتفاع السيارة ومكان الكفرات.", "All options, free garage, any vehicle, ride height and wheel position.");
                case "gauge": return L("شكل العداد ولونه ومكانه، ولوحة الأداء.", "The gauge's style, colour and place, and the performance panel.");
                case "menu": return L("حجم هالمنيو ومكانه على الشاشة.", "This menu's size and place on the screen.");
                case "menulang": return L("لغة المنيو ولوحة الأداء.", "The language of the menu and the performance panel.");
                case "show": return L("يطلع العداد وأنت تسوق.", "The gauge shows while you drive.");
                case "style": return L("خمسة أشكال للعداد.", "Five gauge styles.");
                case "theme": return L("لون العداد، والمنيو يتبعه.", "The gauge's colour; the menu follows it.");
                case "perfshow": return L("0-100، أعلى سرعة، و G جنب العداد.", "0-100, top speed and G beside the gauge.");
                case "perfpower": return L("حصان المكينة وعزمها الحين وأعلى قيمة.", "The engine's horsepower and torque, now and at their peaks.");
                case "perfreset": return L("يصفّر الأوقات وأعلى الأرقام.", "Clears the times and the peaks.");
                case "size": return L("حجم العداد على الشاشة.", "The gauge's size on the screen.");
                case "opacity": return L("وضوح العداد: أقل = شفاف أكثر.", "How solid the gauge is: less is more see-through.");
                case "units": return L("كم/س أو ميل/س.", "km/h or mph.");
                case "place": return L("زاوية العداد على الشاشة.", "The gauge's corner of the screen.");
                case "menusize": return L("حجم هالمنيو.", "This menu's size.");
                case "garagear": return L("خيارات ManualVI في الكراج بالعربي. يحتاج مود التعريب، ويمشي من فتحة الكراج الجاية.", "ManualVI's garage rows in Arabic. Needs an Arabic translation mod; from the next time a garage opens.");
                case "menuplace": return L("جهة المنيو على الشاشة.", "The menu's side of the screen.");
                case "gaugex": case "gaugey": case "menux": case "menuy": return L("تحريك خفيف. Enter يرجّعه للصفر.", "A small move. Enter puts it back to 0.");
            }
            return "";
        }

        static string Tenths(string v)
        {
            int n; return int.TryParse(v, out n) ? n / 10 + "." + n % 10 : "0.0";
        }

        static bool IsToggle(string row)
        {
            return row == "manual" || row == "quickshift" || row == "slideaid" || row == "kits" || row == "free" || row == "anycar" || row == "height" || row == "wheelpos" || row == "tyresize" || row == "show" || row == "perfshow" || row == "perfpower" || row == "garagear" || row == "baldifff" || row == "baldiffr" || row == "baldiffc" || row == "balhelp" || row == "balkit";
        }

        static bool IsPage(string row) { return row == "gauge" || row == "menu" || row == "cars" || row == "garagepage" || row == "balance" || row == "balsaves" || row == "balweight" || row == "balsusp" || row == "baltyre" || row == "baldiff"; }

        bool IsOn(string row, GaugeSettings set)
        {
            switch (row)
            {
                case "show": return set.Show;
                case "perfshow": return set.Perf;
                case "perfpower": return set.Power;
            }
            return Get(row == "slideaid" ? "slide" : row) == "1";
        }

        string Value(string row, GaugeSettings set)
        {
            if (CarRow(row) >= 0) return L("طلّعه", "Bring it");
            if (IsToggle(row))
            {
                bool on = IsOn(row, set);
                if (row.StartsWith("baldiff")) return on ? L("مقفول", "Locked") : L("مفتوح", "Open");
                if (row == "balkit" && Get("balkitcan") == "0") return L("ما تقبلها", "Not for this car");
                if (row == "balkit" && Get("balkitbusy") == "1") return on ? L("تتركّب…", "Going on…") : L("تنشال…", "Coming off…");
                if (row == "kits") return on ? L("مفتوحة", "Unlocked") : L("مقفلة", "Locked");
                return on ? L("شغّال", "On") : L("طافي", "Off");
            }
            switch (row)
            {
                case "drive":
                    switch (Get("drive"))
                    {
                        case "1": return L("رباعي AWD", "AWD");
                        case "2": return L("خلفي RWD", "RWD");
                        case "3": return L("أمامي FWD", "FWD");
                    }
                    string car = Get("car");
                    return car != "" && car != "-" ? L("الأصلي", "Stock") + " · " + car : L("الأصلي", "Stock");
                case "style":
                    switch (set.Style)
                    {
                        case "round": return L("دائري", "Round");
                        case "digital": return L("رقمي", "Digital");
                        case "sport": return L("رياضي", "Sport");
                        case "minimal": return L("بسيط", "Minimal");
                    }
                    return L("عدادين", "Dual");
                case "theme":
                    switch (set.Theme)
                    {
                        case "blue": return L("أزرق", "Blue");
                        case "red": return L("أحمر", "Red");
                        case "green": return L("أخضر", "Green");
                        case "white": return L("أبيض", "White");
                        case "gold": return L("ذهبي", "Gold");
                    }
                    return L("بنفسجي", "Purple");
                case "size": return (int)Math.Round(set.Size * 100) + "%";
                case "opacity": return (int)Math.Round(set.Opacity * 100) + "%";
                case "place":
                    switch (Get("place"))
                    {
                        case "bl": return L("تحت يسار", "Bottom left");
                        case "tr": return L("فوق يمين", "Top right");
                        case "tl": return L("فوق يسار", "Top left");
                        case "bc": return L("تحت بالنص", "Bottom centre");
                        case "tc": return L("فوق بالنص", "Top centre");
                        case "custom": return L("من البرنامج", "From the app");
                    }
                    return L("تحت يمين", "Bottom right");
                case "units": return set.Units == "mph" ? L("ميل/س", "mph") : L("كم/س", "km/h");
                case "perfreset": return L("اضغط", "Press");
                case "balsetup":
                    if (Get("balsetup") == "2") return Get("balchosen") == "" ? L("ما انحفظت", "Not saved") : Get("balchosen") + L(" (معدّلة)", " (changed)");
                    return Get("balsetup") == "1" ? Get("balchosen") : L("أصلي", "Stock");
                case "balnew": return L("اكتب الاسم", "Type a name");
                case "balupdate": case "balrename": return Get("balchosen") == "" ? "-" : Get("balchosen");
                case "baldelete": return Get("balchosen") == "" ? "-" : Get("balsure") == "1" ? L("اضغط مرة ثانية للحذف", "Press again to delete") : Get("balchosen");
                case "balcg": return (Get("balcg").StartsWith("-") || Get("balcg") == "0" ? "" : "+") + Get("balcg") + L(" سم", " cm");
                case "balfore": return Shift(row, L("قدام", "front"), L("ورا", "rear"));
                case "balside": return Shift(row, L("يمين", "right"), L("يسار", "left"));
                case "balcatch": case "ballean": case "balgripf": case "balgripr": case "balspringf": case "balspringr": case "balbumpf": case "balbumpr":
                case "balrebf": case "balrebr": case "balrollf": case "balrollr": return Get(row) + "%";
                case "garage":
                    switch (Get("garage"))
                    {
                        case "1": return L("اضغط للفتح", "Press to open");
                        case "2": return L("تجهيز…", "Getting ready…");
                        case "3": return L("مفتوحة", "Open");
                        case "4": return L("تتقفل…", "Closing…");
                        case "5": return L("ما يقبل السيارة", "Vehicle not taken");
                        case "6": return L("ما تجهّز", "Not ready");
                    }
                    return L("مقفلة", "Locked");
                case "menulang": return lang == "en" ? "English" : "العربية";
                case "menuplace":
                    switch (Get("menuplace"))
                    {
                        case "center": return L("بالنص", "Centre");
                        case "right": return L("يمين", "Right");
                    }
                    return L("يسار", "Left");
                case "menusize": return MenuSize() + "%";
                case "gaugex": return StepText(set.Dx, false);
                case "gaugey": return StepText(set.Dy, true);
                case "menux": return StepText(Steps("menudx"), false);
                case "menuy": return StepText(Steps("menudy"), true);
            }
            return "";
        }

        // Centimetres to one side or the other of the middle.
        string Shift(string row, string more, string less)
        {
            int v; int.TryParse(Get(row), out v);
            return v == 0 ? "0" : Math.Abs(v) + L(" سم ", " cm ") + (v > 0 ? more : less);
        }

        // A move in steps: an arrow its way and how many, or 0.
        static string StepText(int v, bool vertical)
        {
            if (v == 0) return "0";
            return (vertical ? (v > 0 ? "↑ " : "↓ ") : (v > 0 ? "→ " : "← ")) + Math.Abs(v);
        }

        int Steps(string key)
        {
            int v; return int.TryParse(Get(key), out v) ? Math.Max(-80, Math.Min(80, v)) : 0;
        }

        int MenuSize()
        {
            int v; return int.TryParse(Get("menusize"), out v) ? Math.Max(70, Math.Min(150, v)) : 100;
        }

        // ---- Drawing -------------------------------------------------------------------------------------------
        static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }
        static Font Fnt(float px, bool bold) { return new Font("Segoe UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

        // A colour brought towards white (t 0 to 1): the accent on the dark panel.
        static Color Light(Color c, float t)
        {
            return Color.FromArgb((int)(c.R + (255 - c.R) * t), (int)(c.G + (255 - c.G) * t), (int)(c.B + (255 - c.B) * t));
        }

        // A light colour: what is drawn on it is dark.
        static bool Bright(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 165; }
        static readonly Color Ink = Color.FromArgb(22, 20, 28);

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Say(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, bool wrap)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = h, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
                if (Ar)
                {
                    // Right to left turns Near and Far round: `h` stays the side on the screen.
                    sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    if (h != StringAlignment.Center) sf.Alignment = h == StringAlignment.Near ? StringAlignment.Far : StringAlignment.Near;
                }
                g.DrawString(s, f, b, r, sf);
            }
        }

        void Say(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h) { Say(g, s, f, c, r, h, false); }

        float Wide(Graphics g, string s, Font f)
        {
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                if (Ar) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                return g.MeasureString(s, f, 2000, sf).Width;
            }
        }

        // A row's icon, drawn in a box of 20 by 20 at `r` (lines of the colour `c`).
        void DrawIcon(Graphics g, string row, RectangleF r, Color c, bool on)
        {
            var saved = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 20f, r.Height / 20f);
            using (var pen = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
            {
                switch (row)
                {
                    case "drive":
                        foreach (var w in new[] { new RectangleF(2.5f, 2, 3.4f, 5.4f), new RectangleF(14.1f, 2, 3.4f, 5.4f), new RectangleF(2.5f, 12.6f, 3.4f, 5.4f), new RectangleF(14.1f, 12.6f, 3.4f, 5.4f) })
                            using (var p = Round(w, 1.2f)) g.FillPath(b, p);
                        g.DrawLine(pen, 6.5f, 4.7f, 13.5f, 4.7f);
                        g.DrawLine(pen, 6.5f, 15.3f, 13.5f, 15.3f);
                        g.DrawLine(pen, 10, 4.7f, 10, 15.3f);
                        break;
                    case "manual":
                        g.DrawLine(pen, 4, 5, 4, 15.5f);
                        g.DrawLine(pen, 10, 5, 10, 15.5f);
                        g.DrawLine(pen, 16, 5, 16, 10);
                        g.DrawLine(pen, 4, 10, 16, 10);
                        g.FillEllipse(b, 1.8f, 2.2f, 4.4f, 4.4f);
                        g.FillEllipse(b, 7.8f, 2.2f, 4.4f, 4.4f);
                        g.FillEllipse(b, 13.8f, 2.2f, 4.4f, 4.4f);
                        break;
                    case "quickshift":
                        g.FillPolygon(b, new[] { new PointF(11.6f, 1.6f), new PointF(4, 11.2f), new PointF(9, 11.2f), new PointF(8, 18.4f), new PointF(16, 8.4f), new PointF(11, 8.4f) });
                        break;
                    case "slideaid":
                        g.DrawLine(pen, 5.5f, 17.5f, 5.5f, 8.5f);
                        g.DrawArc(pen, 5.5f, 4, 9, 9, 180, 180);
                        g.DrawLine(pen, 14.5f, 8.5f, 14.5f, 15.5f);
                        g.DrawLines(pen, new[] { new PointF(11.3f, 12.8f), new PointF(14.5f, 16.2f), new PointF(17.7f, 12.8f) });
                        break;
                    case "garagepage":
                    case "garage":
                        using (var thick = new Pen(c, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawLine(thick, 4.2f, 15.8f, 11.2f, 8.8f);
                        g.DrawArc(pen, 9.6f, 2.4f, 8, 8, 350, 250);
                        break;
                    case "kits":
                        using (var p = Round(new RectangleF(4.2f, 9, 11.6f, 8.6f), 2.2f)) g.DrawPath(pen, p);
                        g.FillEllipse(b, 8.8f, 12, 2.4f, 2.4f);
                        if (on)
                        {
                            // Open: the shackle swung up, its far leg free.
                            g.DrawArc(pen, 6.4f, 1.6f, 7.2f, 7.2f, 180, 180);
                            g.DrawLine(pen, 6.4f, 5.2f, 6.4f, 9);
                        }
                        else
                        {
                            g.DrawArc(pen, 6.4f, 3, 7.2f, 7.2f, 180, 180);
                            g.DrawLine(pen, 6.4f, 6.6f, 6.4f, 9);
                            g.DrawLine(pen, 13.6f, 6.6f, 13.6f, 9);
                        }
                        break;
                    case "free":
                        // A price tag with nothing on it.
                        using (var p = new GraphicsPath())
                        {
                            p.AddPolygon(new[] { new PointF(3, 10), new PointF(9.5f, 3.5f), new PointF(16.5f, 3.5f), new PointF(16.5f, 10.5f), new PointF(10, 17) });
                            g.DrawPath(pen, p);
                        }
                        g.FillEllipse(b, 12.4f, 5.6f, 2.4f, 2.4f);
                        if (!on) g.DrawLine(pen, 6.6f, 9.4f, 10.6f, 13.4f);
                        break;
                    case "anycar":
                        // A car's side under a beacon.
                        g.DrawLine(pen, 2.5f, 14, 17.5f, 14);
                        g.DrawLine(pen, 5, 14, 6.8f, 9.4f); g.DrawLine(pen, 6.8f, 9.4f, 13.2f, 9.4f); g.DrawLine(pen, 13.2f, 9.4f, 15, 14);
                        g.FillEllipse(b, 4.6f, 14, 3.2f, 3.2f); g.FillEllipse(b, 12.2f, 14, 3.2f, 3.2f);
                        g.FillRectangle(b, 8.6f, 6.6f, 2.8f, 2.8f);
                        if (on) { g.DrawLine(pen, 10, 2.6f, 10, 4.4f); g.DrawLine(pen, 6.4f, 4, 7.6f, 5.2f); g.DrawLine(pen, 13.6f, 4, 12.4f, 5.2f); }
                        break;
                    case "balkit":
                        // A car's marks across a road, sliding.
                        g.DrawBezier(pen, 2.4f, 17.6f, 3, 9, 8, 5.4f, 14.6f, 2.6f);
                        g.DrawBezier(pen, 8, 17.6f, 8.6f, 12, 12, 9, 17.8f, 7);
                        break;
                    case "balnew": case "balupdate":
                        // A disk.
                        using (var p = Round(new RectangleF(3, 3, 14, 14), 2.4f)) g.DrawPath(pen, p);
                        g.DrawRectangle(pen, 6.6f, 3, 6.4f, 4.4f);
                        g.FillRectangle(b, 6, 11, 8, 6);
                        break;
                    case "balsaves":
                        // Lines of a list.
                        for (int i = 0; i < 3; i++) { g.FillEllipse(b, 2.4f, 3.4f + 5.4f * i, 2.8f, 2.8f); g.DrawLine(pen, 8, 4.8f + 5.4f * i, 17.6f, 4.8f + 5.4f * i); }
                        break;
                    case "balrename":
                        // A pencil over a line.
                        g.DrawLine(pen, 3, 17.4f, 17, 17.4f);
                        g.DrawLines(pen, new[] { new PointF(4, 14), new PointF(5, 10.4f), new PointF(13, 2.4f), new PointF(15.8f, 5.2f), new PointF(7.8f, 13.2f), new PointF(4, 14) });
                        break;
                    case "baldelete":
                        // A bin.
                        g.DrawLine(pen, 3, 5, 17, 5);
                        g.DrawLine(pen, 7.6f, 2.6f, 12.4f, 2.6f);
                        g.DrawLines(pen, new[] { new PointF(4.8f, 5), new PointF(5.8f, 17.4f), new PointF(14.2f, 17.4f), new PointF(15.2f, 5) });
                        g.DrawLine(pen, 8.4f, 8.4f, 8.4f, 14); g.DrawLine(pen, 11.6f, 8.4f, 11.6f, 14);
                        break;
                    case "balance":
                    case "balsetup":
                        // A car seen from behind, up on one side's wheels.
                        g.DrawLine(pen, 2, 18, 18, 18);
                        g.TranslateTransform(5.2f, 17);
                        g.RotateTransform(-32);
                        using (var p = Round(new RectangleF(0, -8, 12, 5.4f), 1.6f)) g.DrawPath(pen, p);
                        g.FillRectangle(b, 0.4f, -2.8f, 2.6f, 3.4f);
                        g.FillRectangle(b, 9, -2.8f, 2.6f, 3.4f);
                        break;
                    case "balcg": case "balweight": case "balfore": case "balside":
                        // The mark of a weight's middle, an arrow up and down beside it.
                        g.DrawEllipse(pen, 2.4f, 5, 10, 10);
                        g.FillPie(b, 2.4f, 5, 10, 10, 180, 90);
                        g.FillPie(b, 2.4f, 5, 10, 10, 0, 90);
                        g.DrawLine(pen, 16, 4, 16, 16);
                        g.DrawLines(pen, new[] { new PointF(14, 6), new PointF(16, 4), new PointF(18, 6) });
                        g.DrawLines(pen, new[] { new PointF(14, 14), new PointF(16, 16), new PointF(18, 14) });
                        break;
                    case "balcatch": case "ballean": case "baltyre": case "balgripf": case "balgripr":
                        // A tyre leaning on the road.
                        g.DrawLine(pen, 2, 18, 18, 18);
                        g.TranslateTransform(8, 17);
                        g.RotateTransform(28);
                        using (var p = Round(new RectangleF(-2.8f, -13, 5.6f, 13), 2)) g.DrawPath(pen, p);
                        break;
                    case "balsusp": case "balbumpf": case "balbumpr": case "balrebf": case "balrebr":
                        // A damper.
                        g.DrawLine(pen, 10, 1.8f, 10, 8);
                        g.DrawLine(pen, 6.6f, 1.8f, 13.4f, 1.8f);
                        g.DrawRectangle(pen, 6.8f, 8, 6.4f, 7.4f);
                        g.DrawLine(pen, 10, 15.4f, 10, 18.2f);
                        break;
                    case "balspringf": case "balspringr":
                        // A spring.
                        g.DrawLines(pen, new[] { new PointF(5, 2), new PointF(15, 2), new PointF(5, 6), new PointF(15, 8.6f), new PointF(5, 11.4f), new PointF(15, 14), new PointF(5, 18), new PointF(15, 18) });
                        break;
                    case "baldiff": case "baldifff": case "baldiffr": case "baldiffc":
                        // An axle with its differential in the middle, filled when locked.
                        g.FillRectangle(b, 1.6f, 4, 3, 12);
                        g.FillRectangle(b, 15.4f, 4, 3, 12);
                        g.DrawLine(pen, 4.6f, 10, 6.4f, 10);
                        g.DrawLine(pen, 13.6f, 10, 15.4f, 10);
                        g.DrawEllipse(pen, 6.4f, 6.4f, 7.2f, 7.2f);
                        if (on) g.FillEllipse(b, 7.8f, 7.8f, 4.4f, 4.4f);
                        break;
                    case "balhelp":
                        // An arrow round the car's end.
                        g.DrawArc(pen, 2.4f, 2.4f, 15.2f, 15.2f, 200, 250);
                        g.DrawLines(pen, new[] { new PointF(1.4f, 4.2f), new PointF(2.9f, 8.0f), new PointF(6.8f, 6.8f) });
                        g.FillRectangle(b, 6.6f, 8, 6.8f, 4);
                        break;
                    case "balrollf": case "balrollr":
                        // A bar between two wheels.
                        g.FillRectangle(b, 2, 4, 3, 12);
                        g.FillRectangle(b, 15, 4, 3, 12);
                        g.DrawLines(pen, new[] { new PointF(5, 13), new PointF(7.5f, 7.5f), new PointF(12.5f, 7.5f), new PointF(15, 13) });
                        break;
                    case "height":
                        // A car's side over the road, an arrow up and down beside it.
                        g.DrawLine(pen, 2, 17.5f, 18, 17.5f);
                        using (var p = Round(new RectangleF(2.6f, 8.6f, 9.4f, 4.6f), 1.6f)) g.DrawPath(pen, p);
                        g.FillEllipse(b, 3.6f, 12.4f, 3.2f, 3.2f);
                        g.FillEllipse(b, 7.8f, 12.4f, 3.2f, 3.2f);
                        g.DrawLine(pen, 15.4f, 3, 15.4f, 14);
                        g.DrawLines(pen, new[] { new PointF(13.2f, 5.4f), new PointF(15.4f, 3), new PointF(17.6f, 5.4f) });
                        g.DrawLines(pen, new[] { new PointF(13.2f, 11.6f), new PointF(15.4f, 14), new PointF(17.6f, 11.6f) });
                        break;
                    case "wheelpos":
                        // A wheel, an arrow forward and back over it.
                        g.DrawEllipse(pen, 5.2f, 9.2f, 9.6f, 9.6f);
                        g.FillEllipse(b, 8.6f, 12.6f, 2.8f, 2.8f);
                        g.DrawLine(pen, 3, 4.6f, 17, 4.6f);
                        g.DrawLines(pen, new[] { new PointF(5.4f, 2.4f), new PointF(3, 4.6f), new PointF(5.4f, 6.8f) });
                        g.DrawLines(pen, new[] { new PointF(14.6f, 2.4f), new PointF(17, 4.6f), new PointF(14.6f, 6.8f) });
                        break;
                    case "tyresize":
                        // A tyre round its rim, and an arrow each way out of it.
                        g.DrawEllipse(pen, 4.4f, 4.4f, 11.2f, 11.2f);
                        g.DrawEllipse(pen, 7.6f, 7.6f, 4.8f, 4.8f);
                        g.DrawLines(pen, new[] { new PointF(14.6f, 2.4f), new PointF(17.6f, 2.4f), new PointF(17.6f, 5.4f) });
                        g.DrawLines(pen, new[] { new PointF(5.4f, 17.6f), new PointF(2.4f, 17.6f), new PointF(2.4f, 14.6f) });
                        break;
                    case "gauge":
                        g.DrawArc(pen, 2.6f, 4.2f, 14.8f, 14.8f, 160, 220);
                        g.DrawLine(pen, 10, 11.6f, 13.8f, 7.2f);
                        g.FillEllipse(b, 8.5f, 10.1f, 3, 3);
                        break;
                    case "menu":
                        g.DrawLine(pen, 3, 5, 17, 5);
                        g.DrawLine(pen, 3, 10, 17, 10);
                        g.DrawLine(pen, 3, 15, 17, 15);
                        g.FillEllipse(b, 5, 2.8f, 4.4f, 4.4f);
                        g.FillEllipse(b, 11, 7.8f, 4.4f, 4.4f);
                        g.FillEllipse(b, 6.6f, 12.8f, 4.4f, 4.4f);
                        break;
                    case "menulang":
                        g.DrawEllipse(pen, 2.8f, 2.8f, 14.4f, 14.4f);
                        g.DrawEllipse(pen, 6.6f, 2.8f, 6.8f, 14.4f);
                        g.DrawLine(pen, 2.8f, 10, 17.2f, 10);
                        break;
                    case "show":
                        g.DrawBezier(pen, 2, 10, 6, 3.6f, 14, 3.6f, 18, 10);
                        g.DrawBezier(pen, 2, 10, 6, 16.4f, 14, 16.4f, 18, 10);
                        g.FillEllipse(b, 7.5f, 7.5f, 5, 5);
                        break;
                    case "style":
                        using (var p = Round(new RectangleF(3, 3, 6, 6), 1.4f)) g.DrawPath(pen, p);
                        using (var p = Round(new RectangleF(11, 3, 6, 6), 1.4f)) g.DrawPath(pen, p);
                        using (var p = Round(new RectangleF(3, 11, 6, 6), 1.4f)) g.DrawPath(pen, p);
                        using (var p = Round(new RectangleF(11, 11, 6, 6), 1.4f)) g.FillPath(b, p);
                        break;
                    case "theme":
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(10, 2.2f, 7.4f, 6.4f, 4.8f, 9.4f, 4.8f, 12.4f);
                            p.AddArc(4.8f, 7.2f, 10.4f, 10.4f, 180, -180);
                            p.AddBezier(15.2f, 12.4f, 15.2f, 9.4f, 12.6f, 6.4f, 10, 2.2f);
                            p.CloseFigure();
                            using (var soft = new SolidBrush(A(c.A / 3, c))) g.FillPath(soft, p);
                            g.DrawPath(pen, p);
                        }
                        break;
                    case "garagear":
                        // The letter ain, for Arabic.
                        using (var f = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString("\u0639", f, b, new RectangleF(0, -1, 20, 20), sf);
                        break;
                    case "size":
                    case "menusize":
                        g.DrawLine(pen, 4.5f, 15.5f, 15.5f, 4.5f);
                        g.DrawLines(pen, new[] { new PointF(10.5f, 4), new PointF(16, 4), new PointF(16, 9.5f) });
                        g.DrawLines(pen, new[] { new PointF(4, 10.5f), new PointF(4, 16), new PointF(9.5f, 16) });
                        break;
                    case "opacity":
                        g.DrawEllipse(pen, 3, 3, 14, 14);
                        g.FillPie(b, 3, 3, 14, 14, -90, 180);
                        break;
                    case "units":
                        g.DrawLine(pen, 3, 6.6f, 17, 6.6f);
                        g.DrawLines(pen, new[] { new PointF(13.8f, 3.4f), new PointF(17, 6.6f), new PointF(13.8f, 9.8f) });
                        g.DrawLine(pen, 3, 13.4f, 17, 13.4f);
                        g.DrawLines(pen, new[] { new PointF(6.2f, 10.2f), new PointF(3, 13.4f), new PointF(6.2f, 16.6f) });
                        break;
                    case "perfshow":
                        g.DrawEllipse(pen, 3.6f, 5, 12.8f, 12.8f);
                        g.DrawLine(pen, 10, 2, 10, 5);
                        g.DrawLine(pen, 7.8f, 2, 12.2f, 2);
                        g.DrawLine(pen, 10, 11.4f, 13, 8.4f);
                        break;
                    case "perfpower":
                        g.DrawLines(pen, new[] { new PointF(3, 3), new PointF(3, 17), new PointF(17, 17) });
                        g.DrawBezier(pen, 5.4f, 14.6f, 9, 14, 10.5f, 6, 16.6f, 5);
                        break;
                    case "perfreset":
                        g.DrawArc(pen, 3.4f, 3.4f, 13.2f, 13.2f, 30, 300);
                        g.DrawLines(pen, new[] { new PointF(11.6f, 7.2f), new PointF(15.9f, 6.9f), new PointF(16.4f, 2.6f) });
                        break;
                    case "place":
                    case "menuplace":
                        g.DrawLine(pen, 10, 2.6f, 10, 17.4f);
                        g.DrawLine(pen, 2.6f, 10, 17.4f, 10);
                        g.DrawLines(pen, new[] { new PointF(7.8f, 4.8f), new PointF(10, 2.6f), new PointF(12.2f, 4.8f) });
                        g.DrawLines(pen, new[] { new PointF(7.8f, 15.2f), new PointF(10, 17.4f), new PointF(12.2f, 15.2f) });
                        g.DrawLines(pen, new[] { new PointF(4.8f, 7.8f), new PointF(2.6f, 10), new PointF(4.8f, 12.2f) });
                        g.DrawLines(pen, new[] { new PointF(15.2f, 7.8f), new PointF(17.4f, 10), new PointF(15.2f, 12.2f) });
                        break;
                    case "gaugex":
                    case "menux":
                        g.DrawLine(pen, 2.6f, 10, 17.4f, 10);
                        g.DrawLines(pen, new[] { new PointF(6, 6.6f), new PointF(2.6f, 10), new PointF(6, 13.4f) });
                        g.DrawLines(pen, new[] { new PointF(14, 6.6f), new PointF(17.4f, 10), new PointF(14, 13.4f) });
                        break;
                    case "gaugey":
                    case "menuy":
                        g.DrawLine(pen, 10, 2.6f, 10, 17.4f);
                        g.DrawLines(pen, new[] { new PointF(6.6f, 6), new PointF(10, 2.6f), new PointF(13.4f, 6) });
                        g.DrawLines(pen, new[] { new PointF(6.6f, 14), new PointF(10, 17.4f), new PointF(13.4f, 14) });
                        break;
                    case "cars":
                    default:
                        if (row != "cars" && CarRow(row) < 0) { g.FillEllipse(b, 7.5f, 7.5f, 5, 5); break; }
                        // a car from the side: body, cabin and two wheels
                        g.DrawLines(pen, new[] { new PointF(2, 12.6f), new PointF(2.6f, 9.4f), new PointF(6, 8.8f), new PointF(8.2f, 5.6f), new PointF(13.2f, 5.6f), new PointF(15.4f, 8.8f), new PointF(18, 9.6f), new PointF(18, 12.6f) });
                        g.DrawLine(pen, 2, 12.6f, 3.6f, 12.6f); g.DrawLine(pen, 8, 12.6f, 12, 12.6f); g.DrawLine(pen, 16.4f, 12.6f, 18, 12.6f);
                        g.DrawEllipse(pen, 3.8f, 10.6f, 4, 4); g.DrawEllipse(pen, 12.2f, 10.6f, 4, 4);
                        break;
                }
            }
            g.Restore(saved);
        }

        // A switch, on or off, in `r`; its knob is at the far side when on (the left in Arabic).
        void Switch(Graphics g, RectangleF r, bool on, Color accent, Color accent2)
        {
            using (var p = Round(r, r.Height / 2))
            {
                if (on) using (var b = new LinearGradientBrush(r, accent, accent2, 0f)) g.FillPath(b, p);
                else using (var b = new SolidBrush(Color.FromArgb(46, 255, 255, 255))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(on ? 90 : 50, 255, 255, 255), 1)) g.DrawPath(pen, p);
            }
            float d = r.Height - 6;
            bool far = on != Ar;
            float x = far ? r.Right - d - 3 : r.X + 3;
            // (The track runs from the accent at the left to its second colour at the right.)
            Color knob = !on ? Color.FromArgb(170, 255, 255, 255) : Bright(far ? accent2 : accent) ? Ink : Color.White;
            using (var b = new SolidBrush(knob)) g.FillEllipse(b, x, r.Y + 3, d, d);
        }

        // A line of keys and what they do, centred in the panel at `y`: each a small cap and a word.
        void KeyLine(Graphics g, float y, string[] keys, string[] words)
        {
            using (var kf = Fnt(11, true))
            using (var wf = Fnt(11.5f, false))
            {
                const float GAP = 12, IN = 5, CAP = 20;
                var kw = new float[keys.Length];
                var ww = new float[keys.Length];
                float total = 0;
                for (int i = 0; i < keys.Length; i++)
                {
                    kw[i] = Math.Max(CAP, Wide(g, keys[i], kf) + 12);
                    ww[i] = Wide(g, words[i], wf) + 2;
                    total += kw[i] + IN + ww[i] + (i > 0 ? GAP : 0);
                }
                float x = Ar ? (W + total) / 2 : (W - total) / 2;
                for (int i = 0; i < keys.Length; i++)
                {
                    float cx = Ar ? x - kw[i] : x;
                    var cap = new RectangleF(cx, y, kw[i], CAP);
                    using (var p = Round(cap, 5))
                    {
                        using (var b = new SolidBrush(Color.FromArgb(34, 255, 255, 255))) g.FillPath(b, p);
                        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1)) g.DrawPath(pen, p);
                    }
                    // (A key's name reads left to right in either language.)
                    using (var kb = new SolidBrush(A(235, Color.White)))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        g.DrawString(keys[i], kf, kb, new RectangleF(cap.X - 4, cap.Y - 0.5f, cap.Width + 8, cap.Height), sf);
                    }
                    float wx = Ar ? cx - IN - ww[i] : cx + kw[i] + IN;
                    Say(g, words[i], wf, A(160, Color.White), new RectangleF(wx - 4, y, ww[i] + 8, CAP), StringAlignment.Center);
                    float step = kw[i] + IN + ww[i] + GAP;
                    x += Ar ? -step : step;
                }
            }
        }

        // ---- A name typed -------------------------------------------------------------------------------------
        const float NAME = 296;

        string NameHint()
        {
            switch (Get("namesaid"))
            {
                case "empty": return L("اكتب اسم أول.", "Type a name first.");
                case "taken": return L("هالاسم موجود عندك لهالسيارة. اكتب غيره.", "This car already has one with that name. Type another.");
                case "full": return L("وصلت 30 وزنية لهالسيارة. احذف وحدة وجرّب.", "This car has 30 already. Delete one and try again.");
                case "nocar": return L("السيارة تغيّرت. ارجع واركب السيارة وجرّب مرة ثانية.", "The car changed. Go back, get in the car and try again.");
            }
            return Get("nameagain") == "1" ? L("عدّل الاسم واحفظ.", "Change the name and save.") : L("الاسم الجاهز يختفي أول ما تكتب. تنحفظ لهالسيارة بس، ومعها نوع الدفع.", "The name offered goes as you type. Saved for this car only, with its drive layout.");
        }

        // The name in its box, and the letters under it: "letters=" has the rows ('|' between), left to right.
        void DrawName(Graphics g, float y, Color accent, Color accent2, Color soft)
        {
            string name = Get("name") + (Get("namespace") == "1" ? " " : "");
            bool fresh = Get("namefresh") == "1", rtl = false;
            foreach (char c in name) if (c >= '\u0590' && c <= '\u08ff') { rtl = true; break; }
            var box = new RectangleF(PAD, y + 4, W - 2 * PAD, 46);
            using (var p = Round(box, 12))
            {
                using (var b = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillPath(b, p);
                using (var pen = new Pen(A(190, accent), 1.5f)) g.DrawPath(pen, p);
            }
            using (var f = Fnt(19, true))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                if (rtl) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                float w = name == "" ? 0 : g.MeasureString(name, f, 2000, sf).Width, mid = box.X + box.Width / 2;
                // A name offered stands marked, as text about to be written over.
                if (fresh && w > 0) using (var b = new SolidBrush(A(90, accent))) g.FillRectangle(b, mid - w / 2 - 4, box.Y + 9, w + 8, box.Height - 18);
                using (var b = new SolidBrush(Color.White)) g.DrawString(name, f, b, box, sf);
                if (!fresh && Environment.TickCount / 500 % 2 == 0)
                    using (var b = new SolidBrush(soft)) g.FillRectangle(b, rtl ? mid - w / 2 - 4 : mid + w / 2 + 2, box.Y + 11, 2, box.Height - 22);
            }
            int cx, cy;
            int.TryParse(Get("letterx"), out cx);
            int.TryParse(Get("lettery"), out cy);
            string[] rows = Get("letters").Split('|');
            float unit = (W - 2 * PAD) / 11f, top = y + 60;
            for (int r = 0; r < rows.Length; r++)
            {
                string[] keys = rows[r].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool last = r == rows.Length - 1;
                float wide = last ? 11f * unit / keys.Length : unit, left = last ? PAD : PAD + (11 - keys.Length) * unit / 2;
                for (int i = 0; i < keys.Length; i++)
                {
                    bool on = r == cy && i == cx;
                    var key = new RectangleF(left + i * wide + 2, top + r * 39 + 2, wide - 4, 35);
                    string word = keys[i];
                    if (last) word = word == "other" ? (Get("latin") == "1" ? "عربي" : "ABC") : word == "space" ? L("مسافة", "Space") : word == "erase" ? L("مسح", "Erase") : L("حفظ", "Save");
                    using (var p = Round(key, 8))
                    {
                        if (on) using (var b = new LinearGradientBrush(key, accent, accent2, 45f)) g.FillPath(b, p);
                        else using (var b = new SolidBrush(Color.FromArgb(last ? 40 : 22, 255, 255, 255))) g.FillPath(b, p);
                    }
                    using (var f = Fnt(last ? 13.5f : 16, on || last)) Say(g, word, f, on ? (Bright(accent) ? Ink : Color.White) : A(220, Color.White), key, StringAlignment.Center);
                }
            }
        }

        Bitmap Draw(GaugeSettings set, float dt)
        {
            rowRects.Clear();
            string[] rows = Rows();
            int sel; int.TryParse(Get("sel"), out sel);
            string page = Get("page");
            // Height: rows, a header for each section, the hint and the keys.
            float h = HEAD + HINT + FOOT + PAD;
            string lastSec = null;
            foreach (var r in rows) { string s = Section(r); if (s != lastSec) { h += SECTION; lastSec = s; } h += ROW; }
            bool naming = page == "balname";
            if (naming) h += NAME;
            // Its size and place: the menu's settings page (left by default, in the middle of the height); never
            // taller than the screen.
            float k = dpi * MenuSize() / 100f;
            k = Math.Min(k, (screen.Height - 16f) / (h + 24));
            int pw = (int)Math.Ceiling((W + 24) * k), ph = (int)Math.Ceiling((h + 24) * k);
            int margin = (int)(36 * dpi), x;
            switch (Get("menuplace"))
            {
                case "center": x = screen.X + (screen.Width - pw) / 2; break;
                case "right": x = screen.Right - pw - margin; break;
                default: x = screen.X + margin; break;
            }
            // Its small moves (steps of half a percent of the screen), kept on the screen.
            x += (int)(Steps("menudx") * GaugeSettings.Nudge * screen.Width);
            x = Math.Max(screen.X, Math.Min(screen.Right - pw, x));
            int y = screen.Y + Math.Max(0, (screen.Height - ph) / 2) - (int)(Steps("menudy") * GaugeSettings.Nudge * screen.Height);
            y = Math.Max(screen.Y, Math.Min(Math.Max(screen.Y, screen.Bottom - ph), y));
            // Not over the gauge: above or below it when there is room, else beside it.
            if (!Avoid.IsEmpty && new Rectangle(x, y, pw, ph).IntersectsWith(Avoid))
            {
                int gap = (int)(12 * dpi);
                bool low = Avoid.Y + Avoid.Height / 2 > screen.Y + screen.Height / 2, far = Avoid.X + Avoid.Width / 2 > screen.X + screen.Width / 2;
                int clear = low ? Avoid.Y - gap - ph : Avoid.Bottom + gap, beside = far ? Avoid.X - gap - pw : Avoid.Right + gap;
                if (clear >= screen.Y && clear + ph <= screen.Bottom) y = clear;
                else if (beside >= screen.X && beside + pw <= screen.Right) x = beside;
            }
            if (Left != x || Top != y || Width != pw || Height != ph) Bounds = new Rectangle(x, y, pw, ph);

            // The accent: the gauge's colour.
            var theme = Theme.Get(set.Theme);
            Color accent = theme.Rim1, accent2 = theme.Rim2, soft = Light(theme.Accent, 0.35f);

            var bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(k, k);
                g.TranslateTransform(12, 12);
                var panel = new RectangleF(0, 0, W, h);
                // Shadow, body, a glow of the accent at the top, border.
                for (int i = 7; i >= 1; i--)
                    using (var p = Round(new RectangleF(panel.X - i, panel.Y - i + 4, panel.Width + 2 * i, panel.Height + 2 * i), 20 + i))
                    using (var b = new SolidBrush(Color.FromArgb(9, 0, 0, 0))) g.FillPath(b, p);
                using (var p = Round(panel, 20))
                {
                    using (var b = new LinearGradientBrush(panel, Color.FromArgb(246, 24, 22, 32), Color.FromArgb(246, 11, 10, 16), 90f)) g.FillPath(b, p);
                    var clip = g.Clip;
                    g.SetClip(p, CombineMode.Intersect);
                    var glow = new RectangleF(-60, -150, W + 120, 250);
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddEllipse(glow);
                        using (var b = new PathGradientBrush(gp))
                        {
                            b.CenterColor = A(70, accent);
                            b.SurroundColors = new[] { A(0, accent) };
                            g.FillPath(b, gp);
                        }
                    }
                    g.Clip = clip;
                    using (var pen = new Pen(Color.FromArgb(54, 255, 255, 255), 1)) g.DrawPath(pen, p);
                }

                // Header: the logo, the name and where we are; the gearbox at the far side.
                var logo = Ar ? new RectangleF(W - PAD - 6 - 44, 20, 44, 44) : new RectangleF(PAD + 6, 20, 44, 44);
                using (var p = Round(logo, 13))
                {
                    using (var b = new LinearGradientBrush(logo, accent, accent2, 45f)) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), 1)) g.DrawPath(pen, p);
                }
                var mid = Color.FromArgb((accent.R + accent2.R) / 2, (accent.G + accent2.G) / 2, (accent.B + accent2.B) / 2);
                DrawIcon(g, "manual", new RectangleF(logo.X + 10, logo.Y + 10, 24, 24), Bright(mid) ? Ink : Color.White, true);
                float nameX = Ar ? PAD + 100 : logo.Right + 12, nameW = W - 2 * PAD - 6 - 44 - 12 - 100;
                var name = new RectangleF(nameX, 19, nameW, 28);
                using (var f = Fnt(21, true)) Say(g, "CarsVIMod", f, Color.White, name, Ar ? StringAlignment.Far : StringAlignment.Near);
                string crumb = page == "cars" ? L("المنيو  ‹  سياراتي المركّبة", "Menu  ›  My installed cars") : page == "garage" ? L("المنيو  ‹  خيارات الكراج", "Menu  ›  Garage options") : page == "gauge" ? L("المنيو  ‹  العداد ولوحة الأداء", "Menu  ›  Gauge and performance") : page == "menu" ? L("المنيو  ‹  إعدادات المنيو", "Menu  ›  Menu settings") : page == "balance" ? L("المنيو  ‹  الوزنية", "Menu  ›  Balance")
                    : page.StartsWith("bal") ? L("الوزنية  ‹  ", "Balance  ›  ") + Label(page) : L("المنيو الرئيسي", "Main menu");
                crumb += "  ·  By Lqpv";
                using (var f = Fnt(12, false)) Say(g, crumb, f, A(150, Color.White), new RectangleF(nameX, 45, nameW, 18), Ar ? StringAlignment.Far : StringAlignment.Near);
                // The gearbox now, as a small tag.
                bool manual = Get("manual") == "1";
                string tag = manual ? L("عادي", "MANUAL") : L("أوتوماتيك", "AUTO");
                using (var f = Fnt(11.5f, true))
                {
                    float tw = Wide(g, tag, f) + 30;
                    var tr = Ar ? new RectangleF(PAD + 6, 30, tw, 24) : new RectangleF(W - PAD - 6 - tw, 30, tw, 24);
                    using (var p = Round(tr, 12))
                    {
                        using (var b = new SolidBrush(manual ? A(60, accent) : Color.FromArgb(26, 255, 255, 255))) g.FillPath(b, p);
                        using (var pen = new Pen(manual ? A(170, accent) : Color.FromArgb(60, 255, 255, 255), 1)) g.DrawPath(pen, p);
                    }
                    float dot = Ar ? tr.Right - 16 : tr.X + 9;
                    using (var b = new SolidBrush(manual ? soft : Color.FromArgb(150, 255, 255, 255))) g.FillEllipse(b, dot, tr.Y + 8.5f, 7, 7);
                    var tt = Ar ? new RectangleF(tr.X + 2, tr.Y - 0.5f, tr.Width - 18, tr.Height) : new RectangleF(tr.X + 16, tr.Y - 0.5f, tr.Width - 18, tr.Height);
                    Say(g, tag, f, manual ? Color.White : A(190, Color.White), tt, StringAlignment.Center);
                }

                // Rows.
                if (page != lastPage) { lastPage = page; selY = -1; }
                float yy = HEAD;
                lastSec = null;
                for (int i = 0; i < rows.Length; i++)
                {
                    string r = rows[i], s = Section(r);
                    if (s != lastSec)
                    {
                        lastSec = s;
                        // The section's name, and a line to the far edge.
                        using (var f = Fnt(11, true))
                        {
                            float sw = Wide(g, s, f) + 4;
                            var sr = new RectangleF(PAD + 8, yy + 8, W - 2 * PAD - 16, 18);
                            Say(g, s, f, soft, sr, Ar ? StringAlignment.Far : StringAlignment.Near);
                            float x1 = Ar ? PAD + 8 : PAD + 8 + sw + 8, x2 = Ar ? W - PAD - 8 - sw - 8 : W - PAD - 8;
                            using (var b = new LinearGradientBrush(new RectangleF(x1 - 1, yy + 16, x2 - x1 + 2, 2), A(Ar ? 0 : 90, soft), A(Ar ? 90 : 0, soft), 0f))
                                g.FillRectangle(b, x1, yy + 17, x2 - x1, 1);
                        }
                        yy += SECTION;
                    }
                    var row = new RectangleF(PAD, yy + 2, W - 2 * PAD, ROW - 4);
                    rowRects.Add(new RectangleF((row.X + 12) * k, (row.Y + 12) * k, row.Width * k, row.Height * k));
                    bool on = i == sel;
                    if (on)
                    {
                        // The highlight slides to the selected row.
                        selY = selY < 0 ? row.Y : selY + (row.Y - selY) * (1 - (float)Math.Exp(-dt * 22));
                        var hr = new RectangleF(row.X, selY, row.Width, row.Height);
                        using (var p = Round(hr, 12))
                        {
                            // (Fainter for a light colour, for the white text on it.)
                            int strong = Bright(accent) ? 105 : 150;
                            using (var b = new LinearGradientBrush(hr, A(Ar ? 40 : strong, accent), A(Ar ? strong : 40, accent2), 0f)) g.FillPath(b, p);
                            using (var pen = new Pen(A(150, Light(accent, 0.4f)), 1)) g.DrawPath(pen, p);
                        }
                        // A bright bar at its near edge.
                        var bar = Ar ? new RectangleF(hr.Right - 4, hr.Y + 10, 3, hr.Height - 20) : new RectangleF(hr.X + 1, hr.Y + 10, 3, hr.Height - 20);
                        using (var p = Round(bar, 1.5f))
                        using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
                    }
                    bool toggle = IsToggle(r), isOn = toggle && IsOn(r, set);
                    // The icon in its tile.
                    var tile = Ar ? new RectangleF(row.Right - 10 - TILE, row.Y + (row.Height - TILE) / 2, TILE, TILE) : new RectangleF(row.X + 10, row.Y + (row.Height - TILE) / 2, TILE, TILE);
                    using (var p = Round(tile, 9))
                    using (var b = new SolidBrush(on ? Color.FromArgb(52, 255, 255, 255) : A(34, accent))) g.FillPath(b, p);
                    DrawIcon(g, r, new RectangleF(tile.X + 6, tile.Y + 6, TILE - 12, TILE - 12), on ? Color.White : soft, r != "kits" || isOn);
                    // The label, then the value at the far side.
                    float inner = row.Width - 10 - TILE - 10 - 12, labW = inner * 0.5f, valW = inner - labW;
                    var lab = Ar ? new RectangleF(tile.X - 10 - labW, row.Y, labW, row.Height) : new RectangleF(tile.Right + 10, row.Y, labW, row.Height);
                    var val = Ar ? new RectangleF(row.X + 12, row.Y, valW, row.Height) : new RectangleF(row.Right - 12 - valW, row.Y, valW, row.Height);
                    using (var f = Fnt(15, on)) Say(g, Label(r), f, on ? Color.White : A(215, Color.White), lab, Ar ? StringAlignment.Far : StringAlignment.Near);
                    string v = Value(r, set);
                    if (toggle)
                    {
                        // A switch, and its state in words beside it.
                        var sw = Ar ? new RectangleF(val.X, row.Y + row.Height / 2 - 11, 40, 22) : new RectangleF(val.Right - 40, row.Y + row.Height / 2 - 11, 40, 22);
                        Switch(g, sw, isOn, accent, accent2);
                        var wr = Ar ? new RectangleF(sw.Right + 8, val.Y, val.Width - 48, val.Height) : new RectangleF(val.X, val.Y, val.Width - 48, val.Height);
                        using (var f = Fnt(12.5f, on)) Say(g, v, f, isOn ? (on ? Color.White : A(220, Color.White)) : A(130, Color.White), wr, Ar ? StringAlignment.Near : StringAlignment.Far);
                    }
                    else if (IsPage(r))
                    {
                        // A row that opens a page: an arrow that way.
                        float cx = Ar ? val.X + 6 : val.Right - 6, cy = row.Y + row.Height / 2, d = Ar ? 5 : -5;
                        using (var pen = new Pen(on ? Color.White : A(150, Color.White), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(pen, new[] { new PointF(cx + d, cy - 5.5f), new PointF(cx, cy), new PointF(cx + d, cy + 5.5f) });
                    }
                    else
                    {
                        if (r == "theme")
                        {
                            // A swatch of the colour beside its name.
                            float sx = Ar ? val.X : val.Right - 16, sy = row.Y + row.Height / 2 - 8;
                            using (var b = new LinearGradientBrush(new RectangleF(sx, sy, 16, 16), theme.Rim1, theme.Rim2, 45f)) g.FillEllipse(b, sx, sy, 16, 16);
                            using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1)) g.DrawEllipse(pen, sx, sy, 16, 16);
                            val = Ar ? new RectangleF(val.X + 24, val.Y, val.Width - 24, val.Height) : new RectangleF(val.X, val.Y, val.Width - 24, val.Height);
                        }
                        bool pressed = r == "perfreset" || r == "garage" || r == "balnew" || r == "balupdate" || r == "balrename" || r == "baldelete" || CarRow(r) >= 0;
                        string shown = on && !pressed ? "‹  " + v + "  ›" : v;
                        // A long value is written smaller rather than cut.
                        float size = 14.5f;
                        for (; size > 10; size -= 0.5f)
                            using (var f = Fnt(size, true))
                                if (Wide(g, shown, f) <= val.Width - 4) break;
                        using (var f = Fnt(size, true)) Say(g, shown, f, on ? Color.White : A(175, Color.White), val, Ar ? StringAlignment.Near : StringAlignment.Far);
                    }
                    yy += ROW;
                }

                if (naming) { DrawName(g, yy, accent, accent2, soft); yy += NAME; }

                // What the selected row does.
                string hint = naming ? NameHint() : sel >= 0 && sel < rows.Length ? Hint(rows[sel]) : "";
                var hintBox = new RectangleF(PAD, yy + 8, W - 2 * PAD, HINT - 10);
                using (var p = Round(hintBox, 10))
                using (var b = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) g.FillPath(b, p);
                if (hint != "")
                {
                    float size = 12.5f;
                    var inside = new RectangleF(hintBox.X + 12, hintBox.Y + 1, hintBox.Width - 24, hintBox.Height - 2);
                    // Two lines at most: smaller when it needs more.
                    for (; size > 10; size -= 0.5f)
                        using (var f = Fnt(size, false))
                            if (Wide(g, hint, f) <= inside.Width * 1.9f) break;
                    using (var f = Fnt(size, false)) Say(g, hint, f, A(205, Color.White), inside, StringAlignment.Center, true);
                }
                yy += HINT;

                // Footer: the keys, then the pad's.
                string openKey = MenuOpener.KeyName(Get("openkey")), openPad = MenuOpener.PadName(Get("openpad"));
                if (naming)
                {
                    KeyLine(g, yy + 8, new[] { "A - Z", "Enter", "Esc" }, new[] { L("اكتب من الكيبورد", "type"), L("حفظ", "save"), L("إلغاء", "cancel") });
                    KeyLine(g, yy + 34, new[] { "▲ ▼ ◄ ►", Ar ? "✕" : "A  ✕", Ar ? "○" : "B  ○" }, new[] { L("اختر الحرف", "pick a letter"), L("اكتبه", "write it"), L("إلغاء", "cancel") });
                    return bmp;
                }
                if (openKey == "") KeyLine(g, yy + 8, new[] { "▲ ▼", "◄ ►", "Enter", "Esc" },
                    new[] { L("اختيار", "pick"), L("تغيير", "change"), L("دخول", "open"), L("رجوع", "back") });
                else KeyLine(g, yy + 8, new[] { openKey, "▲ ▼", "◄ ►", "Enter", "Esc" },
                    new[] { L("إغلاق", "close"), L("اختيار", "pick"), L("تغيير", "change"), L("دخول", "open"), L("رجوع", "back") });
                if (openPad == "") KeyLine(g, yy + 34, new[] { Ar ? "✕" : "A  ✕", Ar ? "○" : "B  ○" },
                    new[] { L("دخول وتغيير", "open / change"), L("رجوع", "back") });
                else KeyLine(g, yy + 34, new[] { openPad, Ar ? "✕" : "A  ✕", Ar ? "○" : "B  ○" },
                    new[] { L("فتح وإغلاق", "open / close"), L("دخول وتغيير", "open / change"), L("رجوع", "back") });
            }
            return bmp;
        }

        // Where each row was drawn last (pixels of the picture), for a preview that answers the mouse.
        readonly List<RectangleF> rowRects = new List<RectangleF>();

        // A picture of the menu from a state given as text, and each row's place on it: the program's preview.
        public static Bitmap Preview(string stateText, GaugeSettings set, int width, int height, List<RectangleF> rows)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "carsvimod-menu-preview.txt");
            File.WriteAllText(tmp, stateText);
            using (var m = new MenuOverlay(tmp, new Rectangle(0, 0, width, height), 1))
            {
                m.Read();
                var bmp = m.Draw(set, 1);
                if (rows != null) { rows.Clear(); rows.AddRange(m.rowRects); }
                return bmp;
            }
        }

        // A picture of the menu (for checking the drawing): the state in `stateFile`, the gauge's colour `theme`.
        public static void Shot(string stateFile, string theme, int width, int height, string path)
        {
            using (var m = new MenuOverlay(stateFile, new Rectangle(0, 0, width, height), 1))
            {
                m.Read();
                var set = new GaugeSettings { Theme = theme };
                using (var bmp = m.Draw(set, 1)) bmp.Save(path, ImageFormat.Png);
            }
        }

        void Present(Bitmap bmp, float alpha)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero), memDc = CreateCompatibleDC(screenDc), hbmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                Bitmap b = bmp ?? new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
                hbmp = b.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hbmp);
                var size = new SZ(b.Width, b.Height); var src = new PT(0, 0); var pos = new PT(Left, Top);
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = (byte)(255 * Math.Max(0, Math.Min(1, alpha))), Format = 1 };
                UpdateLayeredWindow(Handle, screenDc, ref pos, ref size, memDc, ref src, 0, ref blend, 2);
                if (bmp == null) b.Dispose();
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
