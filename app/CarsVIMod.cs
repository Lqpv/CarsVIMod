// ManualVI.exe: the mod's features and controls, and the mod itself from the GitHub releases
// (https://github.com/Lqpv/ManualVI/releases): downloads the latest release zip, checks it against the SHA-256
// GitHub gives for it, and installs it into the mods folder of the game's runner (larp or any of its forks) with the mod's files copied by ModFiles (Shell.cs). Updates itself
// the same way (the release's ManualVI.exe).
//
// One borderless window, painted by hand (Home, Features, Controls). Built with the C# compiler that comes with
// Windows (.NET Framework 4.x): see build.cmd. Copyright (c) 2026 Lqpv, see LICENSE.

using System;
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

[assembly: AssemblyTitle("CarsVIMod")]
[assembly: AssemblyProduct("CarsVIMod")]
[assembly: AssemblyCompany("Lqpv")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Lqpv")]
[assembly: AssemblyDescription("CarsVIMod: manual gearbox, garage and your own cars in the game (any runner of the larp family). By Lqpv")]
[assembly: AssemblyVersion(ManualVI.App.AppVersion + ".0")]
[assembly: AssemblyFileVersion(ManualVI.App.AppVersion + ".0")]

namespace ManualVI
{
    class Release
    {
        public string Tag;
        public System.Version Version;
        public string ZipUrl, ZipName, ZipSha256;
        public string ExeUrl, ExeSha256;
        // The files that came with the program itself (no download): the folder with package\ and scripts\.
        public string Local;
    }

    static class Strings
    {
        // The updates page: the newest version's changes (the page shows this one; older ones are on GitHub).
        public const string UpdatesVersion = "1.8.0", UpdatesDate = "2026-12-30";
        public static readonly Dictionary<string, string[][]> Updates = new Dictionary<string, string[][]>
        {
            { "ar", new[] {
                new[] { "الوزنية", "قسم جديد في المنيو: الوزن والكفرات والدفرنش والمساعدات والنوابض، توزن سيارتك على سواقتك." },
                new[] { "احفظها باسم", "كل سيارة لها وزنياتها بأسماء من عندك، ونوع الدفع ينحفظ معها." },
                new[] { "وزنية الدرفت من المنيو", "تشغّلها وتطفّيها وأنت في سيارتك، وكفراتك تبقى مثل ما هي." },
                new[] { "أنظمة اللعبة", "مساعد التفحيط للخلف ومساعدة القلب ومسكة الدركسون، تحت بعض في صفحة الوزنية." },
                new[] { "انشال من المنيو", "لانش كنترول والتحكم بالجر (TC)." } } },
            { "en", new[] {
                new[] { "Balance", "New in the menu: weight, tyres, differentials, springs and dampers, set to the way you drive." },
                new[] { "Save with a name", "Each car has its own balances, named by you, with the drive layout in them." },
                new[] { "Drift Setup from the menu", "On and off while you sit in the car, and your tyres stay as they are." },
                new[] { "Game systems", "Reverse slide assist, the game's roll help and the steering catch, together on the Balance page." },
                new[] { "Gone from the menu", "Launch control and traction control (TC)." } } },
        };

        public static readonly Dictionary<string, string[][]> Features = new Dictionary<string, string[][]>
        {
            { "ar", new[] {
                new[] { "قير عادي بست سرعات", "ست سرعات مع كلتش، تشغله وتطفيه من اليد." },
                new[] { "عداد القير", "القير والسرعة الحقيقية والـ rpm والبنزين ونوع الدفع وأنت سايق." },
                new[] { "تخصيص العداد", "5 أشكال و6 ألوان، وتغيّر حجمه ووضوحه ومكانه ووحدة السرعة." },
                new[] { "منيو داخل اللعبة", "تختار زر فتحه من اليد أو الكيبورد: كل إعدادات المود، عربي أو إنجليزي." },
                new[] { "تبديل نوع الدفع", "رباعي أو خلفي أو أمامي للسيارة اللي أنت فيها." },
                new[] { "الوزنية", "توزن كل سيارة على سواقتك وتحفظها باسم: وزن، كفرات، دفرنش، مساعدات." },
                new[] { "لوحة الأداء", "وقت 0-100 وأعلى سرعة وقوة G جنب العداد." },
                new[] { "الحصان والعزم", "حصان المكينة وعزمها الحين وأعلى قيمة جنب العداد." },
                new[] { "قائمة الكراج بأي مكان", "تفتح قائمة تعديل السيارة وأنت في أي مكان، بدون ما تروح الكراج." },
                new[] { "كل خيارات الكراجات", "أي كراج يعرض لسيارتك خيارات كل الأنواع، مو بس نوعه." },
                new[] { "وزنية الدرفت لكل السيارات", "Drift Setup تطلع في Wheel Kit لكل سيارة فيها هالخانة، مو بس 13 سيارة." },
                new[] { "كراج مجاني ولأي سيارة", "خيار يخلي كل التعديلات مجانية، والكراج يقبل حتى سيارات الشرطة والجيش." },
                new[] { "تفحيط بدون قطع", "ما تفرمل لحالها وأنت راجع لورا، والعزم ما ينقطع بعد اللفة." },
                new[] { "إكس بوكس وبلايستيشن", "يد إكس بوكس و DualSense و DualShock 4، سلك أو بلوتوث." },
            } },
            { "en", new[] {
                new[] { "Manual 6-speed", "Six gears with a clutch, switched on and off from the pad." },
                new[] { "Gear gauge", "Gear, real speed, rpm, throttle and drive layout while you drive." },
                new[] { "Gauge styles", "5 styles and 6 colours; size, opacity, place and speed unit." },
                new[] { "In-game menu", "You pick the buttons or key that open it: every setting, in Arabic or English." },
                new[] { "Drive layout", "All-wheel, rear-wheel or front-wheel drive for the car you drive." },
                new[] { "Balance", "Set each car up for your driving and save it by name: weight, tyres, diffs, dampers." },
                new[] { "Performance panel", "0-100 time, top speed and G force by the gauge." },
                new[] { "Power and torque", "The engine's horsepower and torque now, and their peaks, by the gauge." },
                new[] { "Garage menu anywhere", "Opens the game's tuning menu wherever you are, no drive to the garage." },
                new[] { "Every garage's options", "Any garage lists the options of every style for your car." },
                new[] { "Drift Setup on all cars", "In Wheel Kit for every car that has that slot, not just 13 cars." },
                new[] { "Free garage, any vehicle", "A switch makes every item free, and garages take police and army vehicles too." },
                new[] { "Slides without cuts", "No brake by itself rolling backwards, and no torque cut after a spin." },
                new[] { "Xbox and PlayStation", "Xbox pads, DualSense and DualShock 4, USB or Bluetooth." },
            } },
        };

        // What Czft does, for its page (the other app of the same author).
        public static readonly Dictionary<string, string[][]> Czft = new Dictionary<string, string[][]>
        {
            { "ar", new[] {
                new[] { "أي موتر يصير سيارة في اللعبة", "اسحب ملف الموتر (glb أو obj أو سيارة قراند 5) ويركب مكان سيارة من اللعبة." },
                new[] { "بدون برامج ثانية", "ما يحتاج بلندر ولا أي برنامج: اسحب، اختر، حوّل." },
                new[] { "فحص قبل التحويل", "يقول لك أي سيارة من اللعبة أنسب لمقاس موترك قبل لا تحوّل." },
                new[] { "معاينة 3D", "تشوف الموتر مركّب وتدوّره بالماوس قبل التحويل." },
                new[] { "صور سيارات قراند 5", "الداخلية والعدادات والشعارات تطلع بصورها الأصلية." },
                new[] { "صدمات وأبواب صح", "البدي ينعفس مثل سيارات اللعبة، والأبواب تفتح من مكانها." },
                new[] { "تركيب بضغطة", "«حوّل وركّب» يحط الموتر في اللعبة، بدون ما يلمس ملفاتها." },
                new[] { "سياراتي المركّبة", "صفحة تشوف فيها كل موتر ركّبته وتحذفه بضغطة." },
                new[] { "يشتغل مع أي لانشر", "يتعرف على لانشرك من نفسه ويحدّث نفسه." },
            } },
            { "en", new[] {
                new[] { "Any model becomes a game car", "Drop a model (glb, obj or a GTA V car) and it takes the place of one of the game's cars." },
                new[] { "No other programs", "No Blender, nothing else: drop, pick, convert." },
                new[] { "A check before converting", "Tells you which game car fits your model's size best." },
                new[] { "3D preview", "See the car fitted and turn it with the mouse before you convert." },
                new[] { "GTA V cars' pictures", "Interior, gauges and badges come out with their own pictures." },
                new[] { "Crashes and doors done right", "The body dents like the game's cars, and doors open about their own edge." },
                new[] { "One-press install", "\"Convert and install\" puts the car in the game without touching its files." },
                new[] { "My installed cars", "A page listing every car you installed, removed with one press." },
                new[] { "Works with any runner", "Finds your runner by itself and updates itself." },
            } },
        };

        public static readonly Dictionary<string, Dictionary<string, string>> All = new Dictionary<string, Dictionary<string, string>>
        {
            { "ar", new Dictionary<string, string> {
                { "Tab0", "الرئيسية" }, { "Tab1", "المميزات" }, { "NavFeat", "المميزات" }, { "Tab7", "التحديثات" }, { "Tab8", "الإعدادات" }, { "Tab9", "دليل المصمم" }, { "Tab2", "الأزرار" }, { "Tab3", "العداد" }, { "Tab6", "الورشة" }, { "CzftSub", "برنامج ثاني من نفس صاحب المود: يحوّل أي موتر إلى سيارة في اللعبة. مجاني." }, { "CzftGet", "نزّل Czft" }, { "CzftNote", "الزر يفتح صفحة التحميل الرسمية: github.com/Lqpv/Czft" },
                { "Tab4", "ملصقاتي" }, { "Tab5", "تلبيساتي" },
                { "StkFront", "الزجاج الأمامي" }, { "StkRear", "الزجاج الخلفي (لين 6)" }, { "StkAdd", "أضف ملصق" },
                { "StkHow", "اضغط على خانة وحط صورة أو اكتب نص (عربي أو إنجليزي)، أو اسحب صورة من ملفاتك وحطها على الخانة." },
                { "StkWhere", "في اللعبة: الكراج ← Cosmetics ← Decals ← Front Window Custom أو Rear Window Custom" },
                { "StkWhen", "يبان في اللعبة بعد ما تشغلها من جديد." }, { "StkFolder", "افتح المجلد" },
                { "StkSaved", "انحفظ. يبان في اللعبة بعد ما تشغلها من جديد." }, { "StkRemoved", "انحذف الملصق (راح لسلة المحذوفات)." },
                { "StkInList", "بالقائمة: {0}" }, { "StkText", "نص" }, { "StkPicture", "صورة" }, { "StkBad", "ما قدرت أقرا الملف" },
                { "GStyle", "الشكل" }, { "GTheme", "الألوان" }, { "GSize", "الحجم" }, { "GOpacity", "الوضوح" },
                { "GPlace", "المكان على الشاشة" }, { "GPlaceHint", "اسحب العداد في الشاشة الصغيرة لأي مكان." }, { "GReset", "المكان الافتراضي" },
                { "GNote", "ينحفظ على طول، وإذا اللعبة شغالة يتغير العداد فيها خلال ثانية." },
                { "S_dual", "عدادين" }, { "S_round", "دائري" }, { "S_digital", "رقمي" }, { "S_sport", "رياضي" }, { "S_minimal", "بسيط" },
                { "Lang", "English" },
                { "Tagline", "قير عادي، كراج مفتوح، وسياراتك الخاصة داخل اللعبة: كل شي في مود واحد لكل اللانشرات" },
                { "Quick", "وصول سريع" },
                { "FolderCap", "المجلد" }, { "FolderTitle", "تغيير المجلد" },
                { "LogCap", "عندك مشكلة؟" }, { "LogTitle", "سوّ تقرير" }, { "LogSub", "ملف ترسله للمساعدة" },
                { "CheckCap", "التحديث" }, { "CheckTitle", "تحقق الحين" }, { "CheckSub", "آخر نسخة: {0}" },
                { "BtnPick", "اختر المجلد" }, { "BtnCheck", "تحقق من التحديث" }, { "BtnApp", "حدّث البرنامج" },
                { "BtnInstall", "ثبّت المود" }, { "BtnUpdate", "حدّث المود" }, { "BtnReinstall", "أعد التثبيت" }, { "BtnBusy", "جاري..." },
                { "Remove", "احذف المود ›" },
                { "LblApp", "البرنامج" }, { "LblLatest", "آخر نسخة" },
                { "ModLine", "المود {0}" }, { "UpToDate", "محدّث" }, { "UpdateAvail", "فيه تحديث" },
                { "PillReady", "جاهز" }, { "PillUpdate", "فيه تحديث" }, { "PillNotInstalled", "المود مو مثبّت" },
                { "PillNoLarp", "ما لقيت المجلد" }, { "PillOffline", "ما فيه اتصال" }, { "PillBusy", "جاري العمل" },
                { "Keyboard", "كيبورد" },
                { "Ctrl0", "تشغيل وإطفاء القير العادي" }, { "Ctrl1", "قير لفوق / قير لتحت" }, { "Ctrl2", "الكلتش" }, { "Ctrl3", "المنيو (نوع الدفع والعداد)" },
                { "CtrlNote", "عداد القير يطلع تحت يمين الشاشة وأنت سايق، واللعبة لازم تكون Borderless أو Windowed." },
                { "ConfirmRemove", "تبي تحذف المود؟" },
                { "NotInstalled", "مو مثبّت" },
                { "Checking", "جاري التحقق من GitHub..." },
                { "CheckFailed", "ما قدرت أوصل لـ GitHub: {0}" },
                { "Downloading", "جاري تنزيل {0}..." },
                { "Installing", "جاري التثبيت..." },
                { "BadHash", "الملف اللي نزل ما يطابق اللي في GitHub. ما تم شي." },
                { "BadZip", "الملف اللي نزل ما فيه المود. ما تم شي." },
                { "NoFolder", "اختر مجلد اللانشر اللي تشغّل منه اللعبة (أي لانشر: المجلد اللي فيه برنامجه أو فيه bin ومجلد mods)." },
                { "GameRunning", "اللعبة شغالة. سكّرها كامل وبعدين جرّب." },
                { "Installed", "تم تثبيت المود {0}. شغّل اللعبة واستمتع." },
                { "Removed", "تم حذف المود." },
                { "Failed", "ما تم: {0}" },
                { "NoLog", "ما فيه سجل للحين، يطلع بعد ما تشغّل اللعبة مع المود." },
                { "Stickers", "ملصقاتي" },
                { "NotFound", "ما لقيت مجلد اللانشر. اختره من «تغيير المجلد»." },
                { "FolderSet", "تم اختيار المجلد." },
                { "AppUpdated", "تم تحديث البرنامج إلى {0}." },
                { "NoRelease", "ما لقيت إصدار فيه المود في GitHub." },
                { "Ready", "جاهز." },
                { "ReadyApp", "فيه نسخة جديدة من البرنامج {0}. اضغط «حدّث البرنامج»." },
                { "ReadyInstall", "المود مو مثبّت. سكّر اللعبة واضغط «ثبّت المود»." },
                { "ReadyUpdate", "فيه نسخة جديدة من المود {0}. سكّر اللعبة واضغط «حدّث المود»." },
                { "ReadyLatest", "عندك آخر نسخة من المود. شغّل اللعبة واستمتع." },
            } },
            { "en", new Dictionary<string, string> {
                { "Tab6", "Workshop" }, { "CzftSub", "Another app by the mod's author: turns any car model into a car in the game. Free." }, { "CzftGet", "Get Czft" }, { "CzftNote", "The button opens the official download page: github.com/Lqpv/Czft" },
                { "Tab0", "Home" }, { "Tab1", "Features" }, { "NavFeat", "Features" }, { "Tab7", "Updates" }, { "Tab8", "Settings" }, { "Tab9", "Designers" }, { "Tab2", "Controls" }, { "Tab3", "Gauge" }, { "Tab4", "Stickers" }, { "Tab5", "Liveries" },
                { "StkFront", "Windscreen" }, { "StkRear", "Rear window (up to 6)" }, { "StkAdd", "Add a sticker" },
                { "StkHow", "Click a slot to put a picture or type a text (any language), or drag a picture from your files onto a slot." },
                { "StkWhere", "In the game: garage > Cosmetics > Decals > Front Window Custom or Rear Window Custom" },
                { "StkWhen", "Shows in the game after you start it again." }, { "StkFolder", "Open the folder" },
                { "StkSaved", "Saved. It shows in the game after you start it again." }, { "StkRemoved", "Sticker removed (to the Recycle Bin)." },
                { "StkInList", "In the list: {0}" }, { "StkText", "Text" }, { "StkPicture", "Picture" }, { "StkBad", "Could not read the file" },
                { "GStyle", "Style" }, { "GTheme", "Colours" }, { "GSize", "Size" }, { "GOpacity", "Opacity" },
                { "GPlace", "Position on screen" }, { "GPlaceHint", "Drag the gauge on the small screen to any place." }, { "GReset", "Default place" },
                { "GNote", "Saved at once; with the game running, its gauge changes within a second." },
                { "S_dual", "Dual" }, { "S_round", "Round" }, { "S_digital", "Digital" }, { "S_sport", "Sport" }, { "S_minimal", "Minimal" },
                { "Lang", "عربي" },
                { "Tagline", "Manual gearbox, an open garage and your own cars in the game: one mod, any runner" },
                { "Quick", "Quick access" },
                { "FolderCap", "Folder" }, { "FolderTitle", "Change" },
                { "LogCap", "A problem?" }, { "LogTitle", "Report" }, { "LogSub", "a file to send" },
                { "CheckCap", "Updates" }, { "CheckTitle", "Check now" }, { "CheckSub", "Latest: {0}" },
                { "BtnPick", "Pick the folder" }, { "BtnCheck", "Check for updates" }, { "BtnApp", "Update the app" },
                { "BtnInstall", "Install the mod" }, { "BtnUpdate", "Update the mod" }, { "BtnReinstall", "Reinstall" }, { "BtnBusy", "Working..." },
                { "Remove", "Uninstall ›" },
                { "LblApp", "App" }, { "LblLatest", "Latest" },
                { "ModLine", "Mod {0}" }, { "UpToDate", "Latest" }, { "UpdateAvail", "Update" },
                { "PillReady", "Ready" }, { "PillUpdate", "Update available" }, { "PillNotInstalled", "Not installed" },
                { "PillNoLarp", "No folder" }, { "PillOffline", "Offline" }, { "PillBusy", "Working" },
                { "Keyboard", "Keyboard" },
                { "Ctrl0", "Manual on / off" }, { "Ctrl1", "Gear up / gear down" }, { "Ctrl2", "Clutch" }, { "Ctrl3", "Menu (drive layout, gauge)" },
                { "CtrlNote", "The gear display shows at the bottom right while driving; the game must be borderless or windowed." },
                { "ConfirmRemove", "Remove the mod?" },
                { "NotInstalled", "not installed" },
                { "Checking", "Checking GitHub..." },
                { "CheckFailed", "Could not reach GitHub: {0}" },
                { "Downloading", "Downloading {0}..." },
                { "Installing", "Installing..." },
                { "BadHash", "The download does not match the one on GitHub. Nothing was changed." },
                { "BadZip", "The download does not contain the mod. Nothing was changed." },
                { "NoFolder", "Pick the folder of the runner you start the game with (any runner: the folder with its program, or with bin and a mods folder)." },
                { "GameRunning", "The game is running. Close it completely, then try again." },
                { "Installed", "Mod {0} installed. Start the game and enjoy." },
                { "Removed", "Mod removed." },
                { "Failed", "Failed: {0}" },
                { "NoLog", "No log yet; it appears once the game has run with the mod." },
                { "Stickers", "My stickers" },
                { "NotFound", "No runner folder found. Pick it with \"Change\"." },
                { "FolderSet", "Folder set." },
                { "AppUpdated", "App updated to {0}." },
                { "NoRelease", "No release with the mod found on GitHub." },
                { "Ready", "Ready." },
                { "ReadyApp", "A new version of the app is out ({0}). Press \"Update the app\"." },
                { "ReadyInstall", "The mod is not installed. Close the game and press \"Install the mod\"." },
                { "ReadyUpdate", "A new version of the mod is out ({0}). Close the game and press \"Update the mod\"." },
                { "ReadyLatest", "You have the latest mod. Start the game and enjoy." },
            } },
        };
    }

    class Hot
    {
        public string Id;
        public RectangleF Rect;
        public Action Do;
        public Action<PointF> Drag;
    }

    partial class App : Form
    {
        public const string AppVersion = "1.8.0";
        const string Repo = "Lqpv/CarsVIMod";
        // The window: the pages' own frame (960 wide, as they are laid out) and beside it the column of sections.
        const float PW = 960, SideW = 96, W = SideW + 1011, H = 600, Col = 51;
        // The frame the M() places are in: the whole window, or the pages' frame.
        float mw = W, ox;
        float PageX { get { return (Rtl ? 0 : SideW) + (W - SideW - PW) / 2; } }
        float SideX { get { return Rtl ? W - SideW : 0; } }
        // The car workshop (the second half of the program), shown inside the window on its section.
        Czft.App shop;

        static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManualVI");
        static readonly string SettingsFile = Path.Combine(DataDir, "settings.txt");

        string larpDir = "", lang = "ar", page = "home", hover, status = "";
        Release latest;
        bool busy, offline;
        float scale = 1, spin;
        readonly List<Hot> hots = new List<Hot>();
        readonly Timer anim = new Timer { Interval = 30 };
        readonly Timer preview = new Timer { Interval = 33 };
        readonly Stopwatch previewClock = Stopwatch.StartNew();
        Manual6.GaugeSettings gauge = Manual6.GaugeSettings.Load();
        DateTime gaugeTime = DateTime.MinValue;
        long gaugeChecked;
        Hot dragging;
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        [STAThread]
        internal static void Start(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var app = new App(args.Contains("--updated"));
            // (--page <name>: opens on that section)
            int at = Array.IndexOf(args, "--page");
            if (at >= 0 && at + 1 < args.Length && args[at + 1] == "showroom") { app.page = "czft"; app.shopTab = 3; app.shopShow = true; }
            else if (at >= 0 && at + 1 < args.Length && args[at + 1] == "rims") { app.page = "czft"; app.shopTab = 4; app.shopRims = true; }        // the workshop's showroom
            else if (at >= 0 && at + 1 < args.Length && (Pages.Contains(args[at + 1]) || InShop(args[at + 1]))) app.page = args[at + 1];
            Application.Run(app);
        }

        string T(string key) { return Strings.All[lang][key]; }
        bool Rtl { get { return lang == "ar"; } }

        App(bool updated)
        {
            CleanOldExe();
            ReadSettings();
            if (!IsLarpDir(larpDir)) larpDir = FindLarpDir();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            Text = "CarsVIMod " + AppVersion + " - By Lqpv";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            using (var g = CreateGraphics()) scale = g.DpiX / 96f * (760f / H);
            // a small screen: the whole window, smaller
            var area = Screen.PrimaryScreen.WorkingArea;
            scale = Math.Min(scale, Math.Min(area.Width * 0.98f / W, area.Height * 0.97f / H));
            ClientSize = new Size((int)(W * scale), (int)(H * scale));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
            anim.Tick += delegate { spin = (spin + 0.012f) % 1f; Invalidate(); };
            preview.Tick += delegate
            {
                // The in-game menu writes gauge.ini too: taken again when it changed (not mid-drag).
                if (dragging == null && previewClock.ElapsedMilliseconds - gaugeChecked >= 1000)
                {
                    gaugeChecked = previewClock.ElapsedMilliseconds;
                    try
                    {
                        var t = File.Exists(Manual6.GaugeSettings.FilePath) ? File.GetLastWriteTimeUtc(Manual6.GaugeSettings.FilePath) : DateTime.MinValue;
                        if (t != gaugeTime) { gaugeTime = t; gauge = Manual6.GaugeSettings.Load(); if (page == "gauge") Invalidate(); }
                    }
                    catch { }
                }
                if (page == "gauge") Invalidate();
            };
            preview.Start();

            // Pictures dropped on a sticker slot.
            AllowDrop = true;
            DragEnter += (s, e) => { e.Effect = page == "stickers" && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                var at = PointToClient(new Point(e.X, e.Y));
                var h = HotAt(at);
                if (h == null || !h.Id.StartsWith("stk:")) return;
                var parts = h.Id.Split(':');
                string folder = parts[1];
                int index = int.Parse(parts[2]);
                var list = Manual6.Stickers.Files(folder, folder == "front" ? 1 : Manual6.Stickers.Rear);
                string existing = index < list.Count ? list[index] : null;
                string file = files[0];
                BeginInvoke(new Action(() => EditSticker(folder, index, existing, file)));
            };

            status = updated ? string.Format(T("AppUpdated"), AppVersion) : larpDir == "" ? T("NotFound") : T("Checking");
            Shown += delegate { CheckForUpdates(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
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

        // ---- Drawing helpers (logical 960x600 units; mirrored for Arabic) -------------------------------------
        static Color A(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }

        // Body text (the language's font), titles (the heading face), and text of any language (names typed by the user).
        Font F(float px, bool bold) { return Face(px, bold ? 1 : 0); }
        Font HF(float px) { return Face(px, 2); }
        Font FA(float px, bool bold) { return Face(px, bold ? 1 : 0); }

        // The app's typeface at a size. weight: 0 regular, 1 semibold, 2 bold.
        Font Face(float px, int weight)
        {
            string key = px + "|" + weight;
            Font f;
            if (!fonts.TryGetValue(key, out f)) fonts[key] = f = Theme.Make(px, weight);
            return f;
        }

        // A card: a lifted surface with a hairline round it, lighter under the mouse.
        static void Sheet(Graphics g, RectangleF r, float rad, bool hot = false)
        {
            using (var p = Round(r, rad))
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), hot ? A(250, 42, 42, 44) : A(232, 29, 29, 31), hot ? A(250, 33, 33, 35) : A(232, 21, 21, 23), 90f))
                g.FillPath(b, p);
            Border(g, r, rad, A(hot ? 74 : 26, 255, 255, 255));
        }

        // A shape filled with the sunset.
        static void SunFill(Graphics g, RectangleF r, float rad, bool hot = false, float angle = 0f)
        {
            using (var p = Round(r, rad)) using (var b = Theme.Sun(r, angle, hot)) g.FillPath(b, p);
        }

        RectangleF M(float x, float y, float w, float h) { return new RectangleF(ox + (Rtl ? mw - x - w : x), y, w, h); }
        // A place in the column of sections.
        RectangleF N(float x, float y, float w, float h) { return new RectangleF(SideX + (Rtl ? SideW - x - w : x), y, w, h); }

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

        static void Border(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, 1f)) g.DrawPath(pen, p);
        }

        // align: 0 start (left, or right in Arabic), 1 centre, 2 end. ltr: text that is always left to right (paths).
        void Txt(Graphics g, string text, Font f, Color c, RectangleF r, int align = 0, bool wrap = false, bool ltr = false)
        {
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                text = Czft.Two.S(text);
                if (Rtl && !ltr) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                int a = align;
                if (Rtl && ltr && a != 1) a = 2 - a;
                sf.Alignment = a == 0 ? StringAlignment.Near : a == 1 ? StringAlignment.Center : StringAlignment.Far;
                sf.LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center;
                if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                // (The typeface stands tall in its line: a line a hair taller than its box is still drawn whole.)
                if (!wrap) { float tall = f.GetHeight(g); if (tall > r.Height) { r.Y -= (tall - r.Height) / 2; r.Height = tall; } }
                g.DrawString(text, f, b, r, sf);
            }
        }

        void AddHot(string id, RectangleF r, Action a) { hots.Add(new Hot { Id = id, Rect = r, Do = a }); }
        void AddDrag(string id, RectangleF r, Action<PointF> d) { hots.Add(new Hot { Id = id, Rect = r, Drag = d }); }
        bool Hov(string id) { return hover == id; }

        // ---- Painting -----------------------------------------------------------------------------------------
        protected override void OnPaint(PaintEventArgs e)
        {
            Czft.Two.Ar = Rtl;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(scale, scale);
            hots.Clear();
            DrawBackground(g);
            mw = PW; ox = PageX;
            var frame = new RectangleF(ox + 10, 70, PW - 20, 498);
            Fill(g, frame, 16, A(page == "home" ? 40 : 96, Theme.Panel.R, Theme.Panel.G, Theme.Panel.B));
            Border(g, frame, 16, A(26, 255, 255, 255));
            if (page == "home") DrawHome(g);
            else if (page == "features") DrawFeatures(g);
            else if (page == "updates") DrawUpdates(g);
            else if (page == "settings") DrawSettings(g);
            else if (page == "guide") DrawGuides(g);
            else if (page == "stickers") DrawStickers(g);
            else if (page == "liveries") DrawLiveries(g);
            else if (page != "czft") DrawGauge(g);
            mw = W - SideW; ox = Rtl ? 0 : SideW;
            CarsVI.Inside.Rail = (int)(SideW * scale); CarsVI.Inside.RailRight = Rtl; CarsVI.Inside.All = ClientSize;
            DrawTopBar(g);
            DrawFooter(g);
            mw = W; ox = 0;
            DrawNav(g);
            SyncShop();
        }

        // The car workshop takes the window beside the rail while its section is the one shown.
        // ---- The one editor: a column of tools, and in the middle the car being worked on ------------------------
        LiveryEditor led;
        LiveryCar ledCar;
        StickerSide stk;
        Panel clip;
        bool ledStk, shopCars, shopShow, shopRims, syncing;
        string shopPage = "liveries";

        // A place in the tools' column (beside the rail, under the top bar).
        RectangleF C(float x, float y, float w, float h) { return new RectangleF(Rtl ? W - SideW - x - w : SideW + x, y, w, h); }

        Rectangle BodyRect()
        {
            return new Rectangle((int)((Rtl ? 0 : SideW) * scale), (int)(60 * scale), ClientSize.Width - (int)(SideW * scale), (int)(512 * scale));
        }

        // The installer's room: down to where its own foot line would start (the program has one already).
        static Rectangle ShopRect(Rectangle body) { return new Rectangle(body.X, body.Y, body.Width, Math.Min(body.Height, (int)(670 * body.Width / 1280f))); }

        // The editor's workspaces, in the top bar after the car: the car's livery, its window stickers, installing a
        // car, the installed ones.
        void DrawTools(Graphics g, float x)
        {
            string[] ids = { "liveries", "stickers", "czft", "cars", "rims", "showroom" }, icons = { "liveries", "stickers", "czft", "list", "wheel", "features" };
            string[] names = { LV("تلبيسة", "Livery"), LV("ملصقات", "Stickers"), LV("تركيب", "Install"), LV("سياراتي", "My cars"), LV("جنوطي", "Rims"), LV("المعرض", "Gallery") };
            // (the workshop moves between its own pages too: a showroom car opens in the editor)
            if (shop != null && page == "czft" && shopTab < 0) { shopShow = shop.TabNow == 3; shopRims = shop.TabNow == 4; if (shop.TabNow == 0) shopCars = false; }
            int step = ToolStep;
            var all = M(x, 11, 6 * step + 8, 38);
            Fill(g, all, 12, Theme.Field);
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i], hot = "tool" + i;
                var r = M(x + 4 + i * step, 15, step - 2, 30);
                bool on = id == "showroom" ? page == "czft" && shopShow : id == "rims" ? page == "czft" && shopRims : id == "cars" ? page == "czft" && shopCars && !shopShow && !shopRims : id == "czft" ? page == "czft" && !shopCars && !shopShow && !shopRims : page == id;
                if (on) Fill(g, r, 9, Color.FromArgb(236, 236, 239));
                else if (Hov(hot)) Fill(g, r, 9, A(26, 255, 255, 255));
                var c = on ? Theme.OnAccent : Hov(hot) ? Color.White : A(190, 255, 255, 255);
                CarsVI.Icons.Draw(g, icons[i], new RectangleF(Rtl ? r.Right - 26 : r.X + 8, r.Y + 6, 18, 18), c);
                Txt(g, names[i], F(12.5f, on), c, new RectangleF(r.X + (Rtl ? 4 : 28), r.Y, r.Width - 32, r.Height), 1);
                AddHot(hot, r, () =>
                {
                    if (shop != null && shop.Busy) return;
                    shopShow = id == "showroom"; shopRims = id == "rims";
                    if (id == "showroom") { shopCars = false; shopTab = 3; page = "czft"; }
                    else if (id == "rims") { shopCars = false; shopTab = 4; page = "czft"; }
                    else if (id == "cars") { shopCars = true; shopTab = 1; page = "czft"; }
                    else if (id == "czft") { shopCars = false; shopTab = 0; page = "czft"; }
                    else page = id;
                    shopPage = page;
                });
            }
        }

        void CloseLed()
        {
            var old = led; led = null; ledCar = null;
            if (old == null) return;
            try { old.ShowTools(null); Controls.Remove(old); old.Dispose(); } catch { }
            if (stk != null) { try { stk.Dispose(); } catch { } stk = null; }
            Invalidate();
        }

        // (the English names are longer)
        int ToolStep { get { return Rtl ? 82 : 86; } }
        const float ToolsAt = 250;

        // What sits in the middle follows the tool chosen: the car with its livery or sticker tools, or the installer.
        bool shopFailed;

        // The car workshop, made when first needed: its page, or the settings (they are its own), out of sight until its page is shown.
        bool MakeShop()
        {
            try
            {
                shop = Czft.App.Embed();
                clip = new Panel { BackColor = Theme.Bg, Visible = false };
                clip.Controls.Add(shop);
                Controls.Add(clip);
                var made = shop.Handle;     // (its work reports back through it)
                if (IsLarpDir(larpDir)) shop.UseRunner(larpDir);
                shop.Go = p => { page = p; Invalidate(); };
                shop.BinPicked = d => { if (IsLarpDir(d)) { larpDir = d; SaveSettings(); } };
                shop.Invalidated += delegate { if (page == "settings" || (page == "czft" && shop.CanBack) != backShown) Invalidate(); };
                shopFailed = false;
                return true;
            }
            catch (Exception e) { shop = null; clip = null; shopFailed = true; Say(e.Message); return false; }
        }

        void SyncShop()
        {
            var body = BodyRect();
            bool wantShop = page == "czft", wantLed = led != null && (page == "liveries" || page == "stickers");
            bool okShop = wantShop ? clip != null && clip.Visible && clip.Bounds == ShopRect(body) && shopTab < 0 : clip == null || !clip.Visible;
            bool okLed = wantLed ? led.Visible && led.Bounds == body && ledStk == (page == "stickers") : led == null || !led.Visible;
            bool wantMake = page == "settings" && shop == null && !shopFailed;
            if ((okShop && okLed && !wantMake) || syncing) return;
            syncing = true;
            BeginInvoke(new Action(() =>
            {
                syncing = false;
                body = BodyRect();
                wantShop = page == "czft"; wantLed = led != null && (page == "liveries" || page == "stickers");
                if (page == "settings" && shop == null && !shopFailed) MakeShop();
                if (wantShop)
                {
                    if (shop == null && !MakeShop()) { page = "home"; Invalidate(); return; }
                    clip.Bounds = ShopRect(body);
                    // (its own top bar stays above the edge: the editor's bar stands in for it)
                    float sc = Math.Min(body.Width / 1280f, body.Height / 676f);
                    int sw = (int)(1280 * sc);
                    shop.Fit(new Rectangle((body.Width - sw) / 2, -(int)(60 * sc), sw, (int)(760 * sc)));
                    if (!shop.Visible) shop.Show();
                    if (!clip.Visible) clip.Show();
                    if (shopTab >= 0) { shop.OpenTab(shopTab); shopTab = -1; }
                    clip.BringToFront();
                }
                else if (clip != null) clip.Hide();
                if (wantLed)
                {
                    led.Bounds = body;
                    ledStk = page == "stickers";
                    if (ledStk)
                    {
                        if (stk == null) { stk = new StickerSide(Rtl); stk.Changed = () => AfterStickers(T("StkSaved")); stk.Preview = (fr, bm) => { if (led != null) led.GlassSticker(fr, bm); }; }
                        led.ShowTools(stk);
                    }
                    else led.ShowTools(null);
                    if (!led.Visible) led.Show();
                    led.BringToFront();
                }
                else if (led != null) led.Hide();
                Invalidate();
            }));
        }

        void DrawBackground(Graphics g)
        {
            var body = new RectangleF(0, 0, W, H);
            using (var b = new LinearGradientBrush(body, Color.FromArgb(26, 26, 28), Theme.Bg, 90f)) g.FillRectangle(b, body);
            // A sunset in the top corner (pink, amber beside it), and a cool violet low on the other side.
            Glow(g, Rtl ? 100 : W - 100, -70, 540, A(72, 146, 146, 154));
            Glow(g, Rtl ? 360 : W - 360, -170, 430, A(48, 255, 255, 255));
            Glow(g, Rtl ? W - 30 : 30, H + 70, 540, A(50, 214, 214, 219));

            // The gear knob (home page only).
            if (page == "home") DrawShifter(g);

            // Dark side behind the text, and the bottom.
            var side = new RectangleF(0, 0, W, H);
            using (var b = new LinearGradientBrush(side, A(190, Theme.Bg.R, Theme.Bg.G, Theme.Bg.B), A(0, Theme.Bg.R, Theme.Bg.G, Theme.Bg.B), Rtl ? 180f : 0f))
            {
                b.Blend = new Blend { Factors = new[] { 0f, 0.35f, 1f, 1f }, Positions = new[] { 0f, 0.4f, 0.72f, 1f } };
                g.FillRectangle(b, side);
            }
            var bottom = new RectangleF(0, 330, W, 270);
            using (var b = new LinearGradientBrush(bottom, A(0, Theme.Bar.R, Theme.Bar.G, Theme.Bar.B), A(150, Theme.Bar.R, Theme.Bar.G, Theme.Bar.B), 90f)) g.FillRectangle(b, bottom);
        }

        static void Glow(Graphics g, float cx, float cy, float rad, Color c)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rad, cy - rad, rad * 2, rad * 2);
                using (var pb = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } })
                    g.FillPath(pb, path);
            }
        }

        static Image shifter;

        // The gear knob top (app/shifter.png, built into the exe), with a soft glow behind it.
        void DrawShifter(Graphics g)
        {
            if (shifter == null)
            {
                try { using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("shifter.png")) shifter = Image.FromStream(st); }
                catch { return; }
            }
            float size = 236, cx = PageX + (Rtl ? 190 : 770), cy = 188;
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(cx - 175, cy - 175, 350, 350);
                using (var pb = new PathGradientBrush(glow) { CenterColor = A(90, 255, 255, 255), SurroundColors = new[] { A(0, 255, 255, 255) } })
                    g.FillPath(pb, glow);
            }
            using (var shadow = new SolidBrush(A(70, 0, 0, 0))) g.FillEllipse(shadow, cx - size / 2 + 4, cy - size / 2 + 10, size, size);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            const float sat = 0.12f, lr = 0.3086f * (1 - sat), lg = 0.6094f * (1 - sat), lb = 0.0820f * (1 - sat);
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[] {
                    new[] { lr + sat, lr, lr, 0f, 0f }, new[] { lg, lg + sat, lg, 0f, 0f }, new[] { lb, lb, lb + sat, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0.03f, 0.01f, -0.01f, 0f, 1f } }));
                g.DrawImage(shifter, new Rectangle((int)(cx - size / 2), (int)(cy - size / 2), (int)size, (int)size), 0, 0, shifter.Width, shifter.Height, GraphicsUnit.Pixel, ia);
            }
        }

        void DrawTopBar(Graphics g)
        {
            float x0 = ox, bw = mw;
            using (var b = new SolidBrush(A(214, Theme.Bar.R, Theme.Bar.G, Theme.Bar.B))) g.FillRectangle(b, x0, 0, bw, 60);
            using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, x0, 60, x0 + bw, 60);

            // the section's name, and under it what the program has to say
            int at = Math.Max(0, Array.IndexOf(Pages, page));
            Txt(g, InShop(page) ? LV("المحرر", "Editor") : T("Tab" + TabOf(page)), Face(20, 2), Color.White, InShop(page) ? M(22, 10, 84, 40) : M(22, 7, 300, 30));
            {
                Color d0; string p0;
                Pill(out d0, out p0);
                if (!InShop(page)) Txt(g, status != "" ? status : NavState(at), F(11.5f, false), A(165, 255, 255, 255), M(22, 34, 470, 20), 0, false, false);
            }

            // the editor: the car being worked on, and in the installer its settings and its guide
            if (InShop(page))
            {
                DrawTools(g, ToolsAt);
                var cp = M(100, 13, 144, 34);
                Fill(g, cp, 17, Hov("carpill") ? Theme.PanelHot : Theme.Field);
                Border(g, cp, 17, Theme.FieldLine);
                CarsVI.Icons.Draw(g, "car", new RectangleF(Rtl ? cp.Right - 34 : cp.X + 12, cp.Y + 6, 22, 22), Color.White);
                Txt(g, led != null ? ledCar.Shown : LV("اختر سيارة", "Pick a car"), F(13.5f, true), Color.White, new RectangleF(cp.X + (Rtl ? 30 : 40), cp.Y, cp.Width - 70, cp.Height), 0, false, led != null);
                Txt(g, "▾", F(12, false), Theme.Muted, new RectangleF(Rtl ? cp.X + 8 : cp.Right - 26, cp.Y, 18, cp.Height), 1);
                AddHot("carpill", cp, () => NewLivery());
            }
            else
            {
                string label; Action act;
                MainAction(out label, out act);
                var br = M(bw - 298 - 12 - 176, 13, 176, 34);
                if (busy) Fill(g, br, 10, A(255, 53, 53, 55)); else SunFill(g, br, 10, Hov("navmain"));
                Txt(g, busy ? T("PillBusy") : label, F(14.5f, true), busy ? A(200, 255, 255, 255) : Theme.OnAccent, br, 1);
                if (!busy) AddHot("navmain", br, act);
            }

            Color dot; string pill;
            Pill(out dot, out pill);
            var pr = M(bw - 298, InShop(page) ? -100 : 15, 136, 30);
            Sheet(g, pr, 15);
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, Rtl ? pr.Right - 22 : pr.X + 14, pr.Y + 11, 8, 8);
            Txt(g, pill, F(13, true), Color.White, new RectangleF(pr.X + (Rtl ? 8 : 28), pr.Y, pr.Width - 36, pr.Height), 0);

            backShown = page == "czft" && shop != null && shopTab < 0 && shop.CanBack;
            if (backShown) DrawBack(g, bw - 154);

            var lr = M(bw - 154, 15, 64, 30);
            Sheet(g, lr, 15, Hov("lang"));
            Txt(g, T("Lang"), F(13, false), Color.White, lr, 1);
            AddHot("lang", lr, () => SetLang(Rtl ? "en" : "ar"));

            var mr = M(bw - 82, 13, 34, 34);
            if (Hov("min")) Fill(g, mr, 8, A(30, 255, 255, 255));
            using (var pen = new Pen(A(220, 255, 255, 255), 1.4f)) g.DrawLine(pen, mr.X + 11, mr.Y + 17, mr.X + 23, mr.Y + 17);
            AddHot("min", mr, () => { WindowState = FormWindowState.Minimized; });

            var cr = M(bw - 44, 13, 34, 34);
            if (Hov("close")) Fill(g, cr, 8, Color.FromArgb(196, 43, 28));
            using (var pen = new Pen(A(230, 255, 255, 255), 1.4f))
            {
                g.DrawLine(pen, cr.X + 12, cr.Y + 12, cr.X + 22, cr.Y + 22);
                g.DrawLine(pen, cr.X + 22, cr.Y + 12, cr.X + 12, cr.Y + 22);
            }
            AddHot("close", cr, Close);
        }

        // The way back from an open car to the installer's first page: in the bar's room between the tools and the language.
        bool backShown;
        void DrawBack(Graphics g, float end)
        {
            float from = ToolsAt + 6 * ToolStep + 8, w = Rtl ? 92 : 78;
            var r = M(from + (end - from - w) / 2, 13, w, 34);
            bool hot = Hov("back");
            Fill(g, r, 17, hot ? Theme.PanelHot : Theme.Field);
            Border(g, r, 17, hot ? A(120, 255, 255, 255) : Theme.FieldLine);
            // a light disc with an arrow that points the way the language goes back
            var d = new RectangleF(Rtl ? r.Right - 30 : r.X + 4, r.Y + 4, 26, 26);
            using (var b = new SolidBrush(hot ? Color.White : Color.FromArgb(236, 236, 239))) g.FillEllipse(b, d);
            float cx = d.X + 13, cy = d.Y + 13, s = Rtl ? 1 : -1;
            using (var pen = new Pen(Theme.OnAccent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(pen, cx - 5 * s, cy, cx + 5 * s, cy);
                g.DrawLines(pen, new[] { new PointF(cx + 1 * s, cy - 4.5f), new PointF(cx + 5.5f * s, cy), new PointF(cx + 1 * s, cy + 4.5f) });
            }
            Txt(g, LV("رجوع", "Back"), F(13, true), Color.White, new RectangleF(Rtl ? r.X + 6 : r.X + 30, r.Y, r.Width - 38, r.Height), 1);
            AddHot("back", r, () => { if (shop != null) shop.Back(); });
        }

        // The column of sections, as in an editor: the pages by number with a word on each one's state, and under
        // them what to do next.
        static readonly string[] Pages = { "home", "features", "gauge", "czft", "updates", "settings", "guide" };
        // The workshop holds the car converter, the liveries and the window stickers.
        int shopTab = -1;
        static bool InShop(string pg) { return pg == "czft" || pg == "liveries" || pg == "stickers"; }
        // The number of a section's name in the strings ("Tab<n>").
        static int TabOf(string pg) { switch (pg) { case "home": return 0; case "features": return 1; case "gauge": return 3; case "stickers": return 4; case "liveries": return 5; case "czft": return 6; case "settings": return 8; case "guide": return 9; default: return 7; } }
        string navStickers = "", navLiveries = "";
        long navAt = -100000;

        string NavState(int i)
        {
            if (previewClock.ElapsedMilliseconds - navAt > 2000)
            {
                navAt = previewClock.ElapsedMilliseconds;
                try { ScanCzft(); int n = Liveries.Mine().Count; navLiveries = n == 0 ? LV("ما في تلبيسات", "none yet") : string.Format(LV("{0} تلبيسة", "{0} saved"), n); } catch { navLiveries = ""; }
                try
                {
                    int n = Manual6.Stickers.Files("front", Manual6.Stickers.Front).Count + Manual6.Stickers.Files("rear", Manual6.Stickers.Rear).Count;
                    navStickers = n == 0 ? LV("ما في ملصقات", "none yet") : string.Format(LV("{0} ملصق", "{0} saved"), n);
                }
                catch { navStickers = ""; }
            }
            switch (Pages[i])
            {
                case "home": { string inst = InstalledVersion(); return inst == null ? LV("اختر مجلد اللانشر", "pick the runner folder") : inst == "" ? LV("المود غير مثبّت", "mod not installed") : "v" + inst; }
                case "features": return LV("وش يسوي المود", "what the mod does");
                case "updates": return LV("وش الجديد في كل إصدار", "what is new in each version");
                case "settings": return LV("المجلدات وطريقة التركيب", "folders and how cars are installed");
                case "guide": return LV("شرح لمصممين السيارات", "for people who draw cars");
                case "gauge": return LV("مكانه وحجمه وشكله", "place, size and look");
                case "stickers": return navStickers;
                case "liveries": return navLiveries;
                default: return LV("ركّب أي موتر في اللعبة", "any car model in the game");
            }
        }

        const string KofiPage = "https://ko-fi.com/F1U82CAC7N";

        void DrawNav(Graphics g)
        {
            // the rail: the mark on top, a tile for each section, the author's name at the foot
            var rail = N(0, 0, SideW, H);
            using (var b = new LinearGradientBrush(rail, Color.FromArgb(20, 20, 22), Color.FromArgb(9, 9, 10), 90f)) g.FillRectangle(b, rail);
            using (var pen = new Pen(Theme.Line, 1f)) { float lx = Rtl ? rail.X : rail.Right; g.DrawLine(pen, lx, 0, lx, H); }
            CarsVI.Logo.Draw(g, N((SideW - 46) / 2, 8, 46, 46));
            for (int i = 0; i < Pages.Length; i++)
            {
                string id = "tab" + i, pg = Pages[i];
                float y = 68 + i * 68;
                var r = N(8, y, SideW - 16, 62);
                bool on = page == pg || (pg == "czft" && InShop(page));
                if (on)
                {
                    Fill(g, r, 14, A(40, 255, 255, 255));
                    Border(g, r, 14, A(110, 255, 255, 255));
                    var bar = N(0, y + 16, 3.5f, 30);
                    using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, bar);
                }
                else if (Hov(id)) Fill(g, r, 14, A(22, 255, 255, 255));
                CarsVI.Icons.Draw(g, pg, N((SideW - 26) / 2, y + 8, 26, 26), on || Hov(id) ? Color.White : A(175, 255, 255, 255));
                Txt(g, pg == "features" ? T("NavFeat") : T("Tab" + TabOf(pg)), F(11f, on), on ? Color.White : A(175, 255, 255, 255), N(2, y + 37, SideW - 4, 20), 1);
                AddHot(id, r, () => { if (CarsVI.Inside.Active) { CarsVI.Inside.Back(); return; } if (shop != null && shop.Busy && pg != "czft") return; page = pg == "czft" ? shopPage : pg; });
            }
            // the author's Ko-fi page: a small quiet button in the rail's corner, on every page
            var kr = N((SideW - 66) / 2, 546, 66, 24);
            bool kh = Hov("kofi");
            Fill(g, kr, 12, A(kh ? 34 : 12, 255, 255, 255));
            Border(g, kr, 12, A(kh ? 110 : 40, 255, 255, 255));
            CarsVI.Icons.Draw(g, "kofi", new RectangleF(kr.X + 9, kr.Y + 4, 16, 16), kh ? Color.White : A(175, 255, 255, 255));
            Txt(g, "Ko-fi", F(11f, true), kh ? Color.White : A(175, 255, 255, 255), new RectangleF(kr.X + 25, kr.Y, kr.Width - 31, kr.Height), 1, false, true);
            AddHot("kofi", kr, () => { try { Process.Start(KofiPage); } catch { } });
            Txt(g, "By Lqpv", F(10.5f, true), A(150, 255, 255, 255), N(0, 572, SideW, 28), 1, false, true);
        }

        void DrawFooter(Graphics g)
        {
            using (var b = new SolidBrush(A(214, Theme.Bar.R, Theme.Bar.G, Theme.Bar.B))) g.FillRectangle(b, ox, 572, mw, 28);
            using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, ox, 572, ox + mw, 572);
            
            Txt(g, (larpDir == "" ? "mods" : RunnerName(larpDir)) + ": " + (larpDir == "" ? "-" : larpDir), F(12, false), A(150, 255, 255, 255), M(20, 572, 600, 28), 0, false, true);
            var gr = M(mw - 320, 572, 300, 28);
            Txt(g, "CarsVIMod v" + AppVersion + "  ·  By Lqpv  ·  GitHub", F(12, false), Hov("github") ? Color.White : A(150, 255, 255, 255), gr, 2, false, true);
            AddHot("github", gr, () => { Process.Start("https://github.com/" + Repo + "/releases"); });
        }

        static void OpenStickers()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManualVI", "stickers");
            Directory.CreateDirectory(Path.Combine(root, "front"));
            Directory.CreateDirectory(Path.Combine(root, "rear"));
            string help = Path.Combine(root, "README.txt");
            if (!File.Exists(help))
                File.WriteAllText(help,
                    "ملصقات الزجاج الخاصة فيك (كراج اللعبة: Decals > Front Window Custom / Rear Window Custom)\r\n" +
                    "- front: ملصق واحد للزجاج الأمامي. rear: لين ستة ملصقات للزجاج الخلفي (بترتيب الأسماء).\r\n" +
                    "- صور: png jpg bmp gif (تنحط في 256x64، يعني عرضها أربع مرات طولها).\r\n" +
                    "- نص: ملف txt، كل سطر فيه سطر على الملصق (عربي أو إنجليزي). أول سطر مثل #FFD700 يغيّر اللون.\r\n" +
                    "- اسم الملف هو اسم الملصق في القائمة. التغيير يبان لما تركّب الملصق من جديد أو بعد ما ترجع تشغّل اللعبة.\r\n\r\n" +
                    "Your own window stickers (garage: Decals > Front Window Custom / Rear Window Custom)\r\n" +
                    "- front: one sticker for the windscreen. rear: up to six for the rear window (in name order).\r\n" +
                    "- Pictures: png jpg bmp gif (fitted into 256x64, four times as wide as tall).\r\n" +
                    "- Text: a .txt file, each line a line on the sticker (any language). A first line like #FFD700 sets the colour.\r\n" +
                    "- The file's name is the sticker's name in the list. A change shows when the sticker is fitted again, or after a restart.\r\n",
                    new System.Text.UTF8Encoding(true));
            Process.Start("explorer.exe", "\"" + root + "\"");
        }

        // ---- The stickers page: the garage's "Front/Rear Window Custom" stickers (one front, six rear) --------
        string stkMsg = "";
        readonly Dictionary<string, Bitmap> stkCache = new Dictionary<string, Bitmap>();

        void DrawStickers(Graphics g)
        {
            Txt(g, T("Tab4"), HF(32), Color.White, M(48, 76, 400, 46));
            var front = Manual6.Stickers.Files("front", Manual6.Stickers.Front);
            var rear = Manual6.Stickers.Files("rear", Manual6.Stickers.Rear);

            Txt(g, T("StkFront"), F(13, true), Theme.Accent2, M(48, 126, 280, 20));
            StickerCard(g, "front", 0, front.Count > 0 ? front[0] : null, 48, 148, false, false);

            // How it works, and the folder.
            var info = M(340, 148, 572, 118);
            Sheet(g, info, 14);
            Txt(g, T("StkHow"), F(13.5f, false), Color.White, M(356, 156, 540, 40), 0, true);
            Txt(g, T("StkWhere"), F(12.5f, false), A(185, 255, 255, 255), M(356, 198, 540, 34), 0, true);
            Txt(g, stkMsg.Length > 0 ? stkMsg : T("StkWhen"), F(12.5f, stkMsg.Length > 0), stkMsg.Length > 0 ? Theme.Good : Theme.Muted, M(356, 234, 380, 24));
            var fb = M(756, 230, 140, 28);
            if (Hov("stkdir")) SunFill(g, fb, 14); else { Fill(g, fb, 14, Theme.PanelHot); Border(g, fb, 14, Theme.FieldLine); }
            Txt(g, T("StkFolder"), F(12.5f, Hov("stkdir")), Hov("stkdir") ? Theme.OnAccent : Color.White, fb, 1);
            AddHot("stkdir", fb, OpenStickers);

            Txt(g, T("StkRear"), F(13, true), Theme.Accent2, M(48, 278, 400, 20));
            for (int i = 0; i < Manual6.Stickers.Rear; i++)
            {
                // Only the first free slot takes a new sticker (the slots follow the files' order).
                string file = i < rear.Count ? rear[i] : null;
                StickerCard(g, "rear", i, file, 48 + (i % 3) * 292, 300 + (i / 3) * 130, file != null && i > 0, file != null && i < rear.Count - 1);
            }
        }

        // One slot: its sticker on dark glass, its name, and (on hover) move and delete; empty: "+ Add a sticker".
        void StickerCard(Graphics g, string folder, int i, string file, float x, float y, bool canEarlier, bool canLater)
        {
            string id = "stk:" + folder + ":" + i;
            int count = Manual6.Stickers.Files(folder, folder == "front" ? 1 : Manual6.Stickers.Rear).Count;
            bool open = file != null || i == count;   // filled, or the next free slot
            var r = M(x, y, 280, 118);
            bool hot = Hov(id) || (hover != null && hover.StartsWith(id + ":"));
            Sheet(g, r, 14, hot && open);
            var glass = M(x + 12, y + 10, 256, 64);
            if (file == null)
            {
                using (var pen = new Pen(A(open ? (hot ? 150 : 90) : 35, 255, 255, 255), 1.4f) { DashStyle = DashStyle.Dash })
                using (var p = Round(glass, 8)) g.DrawPath(pen, p);
                if (open)
                {
                    Txt(g, "+  " + T("StkAdd"), F(14, true), hot ? Color.White : A(190, 255, 255, 255), glass, 1);
                    AddHot(id, r, () => EditSticker(folder, i, null, null));
                }
                Txt(g, (folder == "front" ? "F" : "R" + (i + 1)), F(12, false), A(open ? 110 : 60, 255, 255, 255), M(x + 12, y + 82, 60, 26), 0, false, true);
                return;
            }
            using (var p = Round(glass, 8))
            {
                var keep = g.Clip;
                g.SetClip(p, CombineMode.Intersect);
                StickerEditor.Glass(g, glass);
                var bmp = StickerPreview(file);
                if (bmp != null)
                {
                    var im = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, glass);
                    g.InterpolationMode = im;
                }
                else Txt(g, T("StkBad"), F(12, false), A(160, 255, 120, 120), glass, 1);
                g.Clip = keep;
            }
            AddHot(id, r, () => EditSticker(folder, i, file, null));

            string name = Manual6.Stickers.Name(file);
            string shown = Manual6.Stickers.Shown(name, folder == "front" ? "f1" : "r" + (i + 1));
            Txt(g, name, FA(14, true), Color.White, M(x + 12, y + 80, hot ? 150 : 256, 20));
            Txt(g, (Manual6.Stickers.IsText(file) ? T("StkText") : T("StkPicture")) + (shown != name ? "  ·  " + string.Format(T("StkInList"), shown) : ""),
                F(11.5f, false), A(150, 255, 255, 255), M(x + 12, y + 99, hot ? 150 : 256, 16));
            if (!hot) return;
            // Move earlier / later (rear), and delete.
            float bx = x + 268 - 26;
            var del = M(bx, y + 84, 26, 26);
            Fill(g, del, 8, Hov(id + ":del") ? Color.FromArgb(196, 43, 28) : A(40, 255, 255, 255));
            using (var pen = new Pen(Color.White, 1.5f))
            {
                g.DrawLine(pen, del.X + 9, del.Y + 9, del.Right - 9, del.Bottom - 9);
                g.DrawLine(pen, del.Right - 9, del.Y + 9, del.X + 9, del.Bottom - 9);
            }
            AddHot(id + ":del", del, () => { StickerEditor.Recycle(file); AfterStickers(T("StkRemoved")); });
            if (folder != "rear") return;
            var later = M(bx - 32, y + 84, 26, 26);
            var earlier = M(bx - 64, y + 84, 26, 26);
            if (canEarlier) Arrow(g, id + ":up", earlier, Rtl, () => MoveSticker(i, -1));
            if (canLater) Arrow(g, id + ":down", later, !Rtl, () => MoveSticker(i, +1));
        }

        // A small button with an arrow (pointing right, or left).
        void Arrow(Graphics g, string id, RectangleF r, bool right, Action a)
        {
            Fill(g, r, 8, Hov(id) ? A(80, 255, 255, 255) : A(40, 255, 255, 255));
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = right ? 1 : -1;
            using (var pen = new Pen(Color.White, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - 3 * d, cy - 6), new PointF(cx + 3 * d, cy), new PointF(cx - 3 * d, cy + 6) });
            AddHot(id, r, a);
        }

        Bitmap StickerPreview(string file)
        {
            string key;
            try { var fi = new FileInfo(file); key = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; }
            catch { return null; }
            Bitmap bmp;
            if (!stkCache.TryGetValue(key, out bmp))
            {
                bmp = Manual6.Stickers.Picture(file);
                stkCache[key] = bmp;
            }
            return bmp;
        }

        void EditSticker(string folder, int index, string file, string dropped)
        {
            using (var d = new StickerEditor(Rtl, folder, index, file, dropped)) /*inside*/
            {
                CarsVI.Inside.Show(d, this, 0);
                if (d.Changed) AfterStickers(T("StkSaved"));
            }
        }

        // Rear slot i swaps places with its neighbour.
        void MoveSticker(int i, int step)
        {
            var rear = Manual6.Stickers.Files("rear", Manual6.Stickers.Rear);
            int j = i + step;
            if (i < 0 || j < 0 || i >= rear.Count || j >= rear.Count) return;
            try
            {
                string a = rear[i], b = rear[j], tmp = a + ".move";
                File.Move(a, tmp);
                File.Move(b, Numbered(b, i));
                File.Move(tmp, Numbered(a, j));
            }
            catch (Exception ex) { stkMsg = ex.Message; }
            AfterStickers(T("StkSaved"));
        }

        // The file's path with the number of slot i in front of its name.
        static string Numbered(string file, int i)
        {
            return Path.Combine(Path.GetDirectoryName(file), (i + 1) + " " + Manual6.Stickers.Name(file) + Path.GetExtension(file));
        }

        // After a change: the rear files numbered 1.. in their order, the mod's pictures made again.
        void AfterStickers(string msg)
        {
            try
            {
                var rear = Manual6.Stickers.Files("rear", 9);
                for (int i = 0; i < rear.Count; i++)
                {
                    string want = Numbered(rear[i], i);
                    if (!string.Equals(Path.GetFileName(rear[i]), Path.GetFileName(want), StringComparison.Ordinal) && !File.Exists(want)) File.Move(rear[i], want);
                }
                Manual6.Stickers.Refresh();
            }
            catch (Exception ex) { msg = ex.Message; }
            foreach (var b in stkCache.Values) if (b != null) b.Dispose();
            stkCache.Clear();
            stkMsg = msg;
            Invalidate();
        }

        // ---- The user's liveries ----------------------------------------------------------------------------
        string livMsg = "";
        int livPage;
        readonly Dictionary<string, Bitmap> livThumbs = new Dictionary<string, Bitmap>();

        string LV(string ar, string en) { return Rtl ? ar : en; }

        // The car wearing a livery (written by the editor when it is saved), for its card.
        Bitmap LiveryCarPicture(LiveryCar car)
        {
            string file = Liveries.CarPictureOf(car);
            if (!File.Exists(file)) return null;
            string key = car.Name + ":car:" + File.GetLastWriteTimeUtc(file).Ticks;
            Bitmap b;
            if (livThumbs.TryGetValue(key, out b)) return b;
            // (A copy: the file is not kept open.)
            try { using (var img = Image.FromFile(file)) b = new Bitmap(img); } catch { b = null; }
            livThumbs[key] = b;
            return b;
        }

        bool livPicturesAsked;

        // Liveries saved before the cards showed the car get their pictures now, behind the page.
        void MakeLiveryPictures(List<LiveryCar> mine)
        {
            if (livPicturesAsked) return;
            livPicturesAsked = true;
            var todo = mine.FindAll(c => !File.Exists(Liveries.CarPictureOf(c)));
            if (todo.Count == 0) return;
            string game = Liveries.GameDir(larpDir);
            var t = new System.Threading.Thread(() =>
            {
                try { if (LiveryEditor.WriteMissingPictures(todo, game) && IsHandleCreated) BeginInvoke((MethodInvoker)Invalidate); }
                catch { }
            });
            t.IsBackground = true;
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.Start();
        }

        // A livery's small picture (read once for each saved version of its file).
        Bitmap LiveryThumb(LiveryCar car)
        {
            string file = Liveries.PngOf(car), key = car.Name + ":" + File.GetLastWriteTimeUtc(file).Ticks;
            Bitmap b;
            if (livThumbs.TryGetValue(key, out b)) return b;
            try { using (var img = Image.FromFile(file)) b = new Bitmap(img, 200, 200); } catch { b = null; }
            livThumbs[key] = b;
            return b;
        }

        void DrawLiveries(Graphics g)
        {
            Txt(g, T("Tab5"), HF(32), Color.White, M(48, 76, 400, 46));
            var info = M(48, 128, 864, 104);
            Sheet(g, info, 14);
            string[] steps = {
                LV("اضغط «تلبيسة جديدة» واختر سيارتك. السيارات اللي ركّبتها من Czft تطلع أول القائمة.", "Press \"New livery\" and pick your car. Cars you installed with Czft are first in the list."),
                LV("صمّم على مجسم السيارة 3D: لفّها بالماوس، والصق صورك ونصوصك عليها مثل الملصقات، واحفظ.", "Design on the 3D car: turn it with the mouse, stick your pictures and texts on it, and save."),
                LV("في القراج: تجهيزات احترافية ← إبداعاتي ← «My Livery» (تلبيستي). أي تغيير يبان بعد تشغيل اللعبة من جديد.", "In the garage: Pro Builds > My Creations > \"My Livery\". A change shows after the game is started again.") };
            for (int i = 0; i < 3; i++)
            {
                var dot = M(64, 140 + i * 30, 22, 22);
                Fill(g, dot, 11, Theme.Accent);
                Txt(g, (i + 1).ToString(), F(12.5f, true), Theme.OnAccent, dot, 1, false, true);
                Txt(g, steps[i], F(13.5f, false), i == 2 ? A(200, 255, 255, 255) : Color.White, M(96, 138 + i * 30, 800, 26));
            }

            var nb = M(48, 244, 200, 38);
            SunFill(g, nb, 19, Hov("livnew"));
            Txt(g, LV("＋ تلبيسة جديدة", "+ New livery"), F(14.5f, true), Theme.OnAccent, nb, 1);
            AddHot("livnew", nb, NewLivery);

            ScanCzft();
            var mine = Liveries.Mine();
            int pages = Math.Max(1, (mine.Count + 7) / 8);
            livPage = Math.Max(0, Math.Min(pages - 1, livPage));
            Txt(g, livMsg.Length > 0 ? livMsg : mine.Count == 0 ? LV("ما عندك تلبيسات للحين. ابدأ بأول وحدة.", "No liveries yet. Start with your first.")
                : string.Format(LV("تلبيساتك: {0}", "Your liveries: {0}"), mine.Count), F(13, livMsg.Length > 0), livMsg.Length > 0 ? Theme.Good : Theme.Muted, M(262, 244, 520, 38));
            if (pages > 1)
            {
                var prev = M(800, 248, 30, 30); var next = M(882, 248, 30, 30);
                Sheet(g, prev, 15, Hov("livprev"));
                Sheet(g, next, 15, Hov("livnext"));
                Txt(g, Rtl ? "›" : "‹", F(16, true), Color.White, prev, 1, false, true);
                Txt(g, Rtl ? "‹" : "›", F(16, true), Color.White, next, 1, false, true);
                Txt(g, (livPage + 1) + " / " + pages, F(12.5f, false), Theme.Muted, M(830, 248, 52, 30), 1, false, true);
                AddHot("livprev", prev, () => { livPage--; });
                AddHot("livnext", next, () => { livPage++; });
            }
            MakeLiveryPictures(mine);
            for (int i = 0; i < 8 && livPage * 8 + i < mine.Count; i++)
            {
                var car = mine[livPage * 8 + i];
                float x = 48 + (i % 4) * 218, y = 294 + (i / 4) * 134;
                string id = "liv:" + car.Name;
                bool hot = Hov(id) || (hover != null && hover.StartsWith(id + ":"));
                var r = M(x, y, 208, 124);
                Sheet(g, r, 14, hot);
                // The car wearing it; for a livery with no such picture (no game files), its flat sheet.
                var stage = M(x + 6, y + 6, 196, 82);
                using (var path = Round(stage, 8))
                using (var b = new LinearGradientBrush(stage, Color.FromArgb(46, 46, 48), Color.FromArgb(15, 15, 17), 90f)) g.FillPath(b, path);
                var worn = LiveryCarPicture(car);
                if (worn != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float pw = stage.Height * worn.Width / worn.Height;
                    g.DrawImage(worn, stage.X + (stage.Width - pw) / 2, stage.Y, pw, stage.Height);
                }
                else
                {
                    var thumb = LiveryThumb(car);
                    if (thumb != null) g.DrawImage(thumb, stage.X + (stage.Width - 74) / 2, stage.Y + 4, 74, 74);
                }
                Txt(g, car.Shown, FA(12.5f, true), Color.White, M(x + 12, y + 91, 84, 28), 0, false, true);
                if (car.Donor != null)
                {
                    var tag = M(x + 12, y + 12, 44, 20);
                    Fill(g, tag, 10, A(210, 19, 19, 21));
                    Txt(g, "Czft", F(11f, true), Theme.Accent2, tag, 1, false, true);
                }
                if (!Liveries.Shows(car))
                {
                    var off = M(x + 62, y + 12, 134, 20);
                    Fill(g, off, 10, A(210, 19, 19, 21));
                    Txt(g, LV("مو اللي في اللعبة", "not the one in game"), F(10.5f, false), Color.FromArgb(255, 190, 70), off, 1);
                }
                var edit = M(x + 98, y + 93, 52, 24); var del = M(x + 153, y + 93, 49, 24);
                if (Hov(id + ":edit")) SunFill(g, edit, 12); else Fill(g, edit, 12, Theme.Field);
                Txt(g, LV("عدّلها", "Edit"), F(12f, Hov(id + ":edit")), Hov(id + ":edit") ? Theme.OnAccent : Color.White, edit, 1);
                Fill(g, del, 12, Hov(id + ":del") ? Theme.Bad : Theme.Field);
                Txt(g, LV("احذفها", "Delete"), F(12f, false), Color.White, del, 1);
                AddHot(id, r, () => OpenLivery(car));
                AddHot(id + ":edit", edit, () => OpenLivery(car));
                AddHot(id + ":del", del, () => { Liveries.Remove(car); livMsg = LV("انحذفت التلبيسة (صورتها في سلة المحذوفات).", "Livery removed (its picture is in the Recycle Bin)."); });
            }
        }

        long czftAt = -100000;
        void ScanCzft()
        {
            if (previewClock.ElapsedMilliseconds - czftAt < 2000) return;
            czftAt = previewClock.ElapsedMilliseconds;
            try { Liveries.Scan(Runners.ModsDirs(larpDir, "CarsVIMod.dll", true)); } catch { }
        }

        void NewLivery()
        {
            czftAt = -100000; ScanCzft();
            LiveryCar car;
            using (var d = new LiveryPicker(Rtl))
            {
                // the list drops down from the car's field in the top bar
                var cp = M(100, 13, 144, 34);
                d.StartPosition = FormStartPosition.Manual;
                d.Location = PointToScreen(new Point((int)(Rtl ? cp.Right * scale - d.ClientSize.Width : cp.X * scale), (int)(cp.Bottom * scale) + 6));
                if (CarsVI.Inside.Show(d, this, 2) != DialogResult.OK || d.Car == null) return;
                car = d.Car;
            }
            OpenLivery(car);
        }

        // The whole program in the other language, with what is open left as it is.
        void SetLang(string to)
        {
            string from = lang; lang = to;
            Czft.Two.Ar = Rtl;
            status = InTongue(status, Strings.All[from], Strings.All[to]); livMsg = "";
            if (shop != null) shop.Invalidate();
            var old = led; led = null;
            if (old != null)
            {
                string was = page, wasShop = shopPage; var car = ledCar; bool shownNow = old.Visible;
                old.ShowTools(null);
                if (stk != null) stk.Speak(Rtl);
                OpenLivery(car);
                if (led != null) { led.Take(old); page = was; shopPage = wasShop; }
                else { led = old; ledCar = car; }
                if (led != old) { Controls.Remove(old); old.Dispose(); }
                ledStk = !ledStk;      // (its tools are put beside it again)
            }
            else if (stk != null) stk.Speak(Rtl);
            SaveSettings();
            Invalidate();
        }

        // A line that was said in one language, in the other one ("{0}" stands for a name or a number).
        static string InTongue(string line, Dictionary<string, string> from, Dictionary<string, string> to)
        {
            if (string.IsNullOrEmpty(line)) return line;
            string b;
            foreach (var kv in from) if (kv.Value == line && to.TryGetValue(kv.Key, out b)) return b;
            foreach (var kv in from)
            {
                if (!kv.Value.Contains("{0}") || kv.Value.Trim() == "{0}" || !to.TryGetValue(kv.Key, out b)) continue;
                string like = "^" + System.Text.RegularExpressions.Regex.Escape(kv.Value);
                for (int i = 0; i < 4; i++) { string hole = "\\{" + i + "}"; int at = like.IndexOf(hole); if (at >= 0) like = like.Substring(0, at) + "(?<n" + i + ">.*?)" + like.Substring(at + hole.Length); }
                var m = System.Text.RegularExpressions.Regex.Match(line, like + "$");
                if (m.Success) return string.Format(b, m.Groups["n0"].Value, m.Groups["n1"].Value, m.Groups["n2"].Value, m.Groups["n3"].Value);
            }
            return line;
        }

        // The car goes into the editor's middle, with the livery tools beside it.
        void OpenLivery(LiveryCar car)
        {
            CloseLed();
            CarsVI.Inside.Body = BodyRect().Size;
            LiveryEditor d;
            try { d = new LiveryEditor(Rtl, car, Liveries.GameDir(larpDir)); d.Embed(); }
            catch (Exception e) { Say(e.Message); return; }
            finally { CarsVI.Inside.Body = Size.Empty; }
            d.Saved = () => { livMsg = string.Format(LV("انحفظت تلبيسة {0}. شغّل اللعبة من جديد عشان تبان.", "{0} livery saved. Start the game again to see it."), car.Shown); Invalidate(); };
            d.FormClosed += (s, e) => { if (led == d && IsHandleCreated) BeginInvoke(new Action(CloseLed)); };
            d.Visible = false;
            Controls.Add(d);
            led = d; ledCar = car;
            if (page != "stickers") page = shopPage = "liveries";
            Invalidate();
        }

        void DrawHome(Graphics g)
        {
            var tr = M(46, 88, 560, 96);
            using (var path = new GraphicsPath())
            using (var sf = new StringFormat { Alignment = Rtl ? StringAlignment.Far : StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                var fam = Theme.Title;
                path.AddString("CarsVIMod", fam, (int)(fam.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular), 74, tr, sf);
                using (var shadow = (GraphicsPath)path.Clone())
                {
                    shadow.Transform(new Matrix(1, 0, 0, 1, 0, 3));
                    using (var sb = new SolidBrush(A(90, 0, 0, 0))) g.FillPath(sb, shadow);
                }
                // White running into the sunset, across the word itself.
                var box = path.GetBounds();
                if (box.Width < 1) box = tr;
                using (var b = new LinearGradientBrush(box, Color.White, Theme.Pink, 0f))
                {
                    b.InterpolationColors = new ColorBlend { Colors = new[] { Color.White, Color.FromArgb(236, 236, 239), Theme.Accent2, Theme.Pink }, Positions = new[] { 0f, 0.42f, 0.74f, 1f } };
                    g.FillPath(b, path);
                }
            }
            Txt(g, T("Tagline"), F(15, false), A(235, 255, 255, 255), M(50, 180, 596, 26));

            var pr = M(50, 216, 220, 30);
            Fill(g, pr, 15, A(160, 0, 0, 0));
            Border(g, pr, 15, A(30, 255, 255, 255));
            var yr = M(54, 220, 72, 22);
            SunFill(g, yr, 11);
            Txt(g, "CVM", F(12, true), Theme.OnAccent, yr, 1, false, true);
            string inst = InstalledVersion();
            Txt(g, inst == null ? "-" : inst == "" ? T("NotInstalled") : "v" + inst, F(14, false), Color.White, M(134, 216, 130, 30));

            Txt(g, status, F(15, false), A(215, 255, 255, 255), M(50, 260, 560, 50), 0, true);

            Txt(g, T("Quick"), F(13, false), A(170, 255, 255, 255), M(48, 398, 300, 22));
            Card(g, "card0", 48, 0, T("FolderCap"), T("FolderTitle"), larpDir == "" ? "-" : larpDir, true, Browse);
            Card(g, "card1", 253, 1, T("LogCap"), T("LogTitle"), T("LogSub"), false, MakeReport);
            Card(g, "card2", 458, 2, T("CheckCap"), T("CheckTitle"), string.Format(T("CheckSub"), latest == null ? "-" : latest.Tag), false, CheckForUpdates);

            DrawPlayPanel(g);
        }

        void Card(Graphics g, string id, float x, int glyph, string cap, string title, string sub, bool subLtr, Action act)
        {
            var r = M(x, 424, 194, 112);
            Sheet(g, r, 14, Hov(id));
            var tile = M(x + 10, 434, 62, 92);
            Color[][] hues = {
                new[] { Theme.Accent2, Theme.Pink },
                new[] { Color.FromArgb(150, 150, 158), Color.FromArgb(96, 96, 102) },
                new[] { Color.FromArgb(170, 170, 176), Color.FromArgb(110, 110, 116) } };
            using (var p = Round(tile, 10))
            using (var b = new LinearGradientBrush(tile, hues[glyph][0], hues[glyph][1], 60f))
                g.FillPath(b, p);
            float cx = tile.X + tile.Width / 2, cy = tile.Y + tile.Height / 2;
            using (var pen = new Pen(Color.White, 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (glyph == 0)
                {
                    g.DrawLines(pen, new[] { new PointF(cx - 15, cy + 11), new PointF(cx - 15, cy - 11), new PointF(cx - 5, cy - 11), new PointF(cx - 1, cy - 7),
                        new PointF(cx + 15, cy - 7), new PointF(cx + 15, cy + 11), new PointF(cx - 15, cy + 11) });
                }
                else if (glyph == 1)
                {
                    g.DrawRectangle(pen, cx - 11, cy - 14, 22, 28);
                    for (int i = 0; i < 3; i++) g.DrawLine(pen, cx - 6, cy - 6 + i * 6, cx + 6, cy - 6 + i * 6);
                }
                else
                {
                    g.DrawArc(pen, cx - 13, cy - 13, 26, 26, -60, 300);
                    g.DrawLines(pen, new[] { new PointF(cx + 5, cy - 16), new PointF(cx + 9, cy - 10), new PointF(cx + 2, cy - 8) });
                }
            }
            float tx = x + 82;
            Txt(g, cap, F(12, true), Theme.Accent2, M(tx, 436, 104, 18));
            Txt(g, title, F(16, true), Color.White, M(tx, 456, 104, 26));
            Txt(g, sub, F(12, false), A(160, 255, 255, 255), M(tx, 500, 104, 20), 0, false, subLtr);
            AddHot(id, r, () => { if (!busy) act(); });
        }

        void DrawPlayPanel(Graphics g)
        {
            var panel = M(664, 316, 272, 220);
            Sheet(g, panel, 18);

            string label; Action act;
            MainAction(out label, out act);
            var br = M(680, 332, 240, 58);
            if (busy) Fill(g, br, 14, A(255, 59, 59, 61));
            else
            {
                // (A warm light under the button.)
                                SunFill(g, br, 14, Hov("main"));
            }
            Txt(g, busy ? T("BtnBusy") : label, HF(21), busy ? A(200, 255, 255, 255) : Theme.OnAccent, br, 1);
            if (!busy) AddHot("main", br, act);

            if (busy)
            {
                var track = M(680, 398, 240, 4);
                Fill(g, track, 2, A(40, 255, 255, 255));
                float seg = 70, pos = spin * (240 + seg) - seg;
                float a = Math.Max(0, pos), bnd = Math.Min(240, pos + seg);
                if (bnd > a) Fill(g, M(680 + a, 398, bnd - a, 4), 2, Theme.Accent);
            }

            string inst = InstalledVersion();
            bool update = inst != null && inst != "" && latest != null && ParseVersion(inst) < latest.Version;
            Color c = inst == null || inst == "" ? A(170, 255, 255, 255) : update ? Color.FromArgb(255, 190, 70) : Color.FromArgb(90, 220, 120);
            string line = inst == null ? T("PillNoLarp") : inst == "" ? T("NotInstalled")
                : string.Format(T("ModLine"), "v" + inst) + (latest == null ? "" : "  ·  " + (update ? T("UpdateAvail") : T("UpToDate")));
            var dr = M(682, 417, 8, 8);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, dr);
            Txt(g, line, F(13, false), c, M(698, 410, 150, 22));
            if (inst != null && inst != "" && !busy)
            {
                var rr = M(846, 410, 74, 22);
                Txt(g, T("Remove"), F(12, false), Hov("remove") ? Color.White : A(150, 255, 255, 255), rr, 2);
                AddHot("remove", rr, UninstallMod);
            }

            var rule = M(680, 442, 240, 1);
            using (var pen = new Pen(A(34, 255, 255, 255), 1f)) g.DrawLine(pen, rule.X, 442, rule.Right, 442);
            Txt(g, T("LblApp"), F(12, false), A(150, 255, 255, 255), M(680, 454, 120, 18));
            Txt(g, AppVersion, F(18, true), Color.White, M(680, 474, 120, 30), 0, false, true);
            Txt(g, T("LblLatest"), F(12, false), A(150, 255, 255, 255), M(800, 454, 120, 18));
            Txt(g, latest == null ? "-" : latest.Tag, F(18, true), Color.White, M(800, 474, 120, 30), 0, false, true);
        }

        // A grid of cards, each a name and a line or two about it.
        void Cards(Graphics g, string[][] list, int cols, float top, float h, float gap)
        {
            float w = (864 - (cols - 1) * 12) / cols;
            for (int i = 0; i < list.Length; i++)
            {
                float x = 48 + (i % cols) * (w + 12), y = top + (i / cols) * (h + gap);
                var r = M(x, y, w, h);
                Sheet(g, r, 12);
                var bar = M(x + 10, y + 11, 3.5f, h - 22);
                using (var p = Round(bar, 2)) using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
                Txt(g, list[i][0], F(14.5f, true), Color.White, M(x + 24, y + 5, w - 34, 22));
                Txt(g, list[i][1], F(11.5f, false), A(185, 255, 255, 255), M(x + 24, y + 26, w - 34, h - 28), 0, true);
            }
        }

        // What the mod does, and under it the buttons, on one page.
        // The mod's menu as it shows in the game, answering the mouse: a row under the pointer is the chosen one, a
        // click does what the row does in the game (on a copy of the settings: nothing in the game changes).
        static readonly string[] MenuRows = { "cars", "drive", "manual", "quickshift", "balance", "garage", "garagepage", "gauge", "menu", "menulang" };
        static readonly string[] MenuGarage = { "kits", "free", "anycar", "height", "wheelpos", "tyresize", "garagear" };
        static readonly string[] MenuGauge = { "show", "style", "theme", "size", "opacity", "units", "perfshow", "perfpower", "perfreset", "place", "gaugex", "gaugey" };
        static readonly string[] MenuOwn = { "menusize", "menuplace", "menux", "menuy" };
        static readonly string[] MenuBalance = { "balsetup", "balnew", "balsaves", "balkit", "balweight", "baltyre", "baldiff", "balsusp", "slideaid", "balhelp", "balcatch" };
        static readonly string[] MenuBalSaves = { "balupdate", "balrename", "baldelete" };
        static readonly string[] MenuBalWeight = { "balcg", "balfore", "balside" };
        static readonly string[] MenuBalSusp = { "balspringf", "balspringr", "balbumpf", "balbumpr", "balrebf", "balrebr", "balrollf", "balrollr" };
        static readonly string[] MenuBalTyre = { "balgripf", "balgripr", "ballean" };
        static readonly string[] MenuBalDiff = { "baldifff", "baldiffr", "baldiffc" };
        // The balance's figures: as the game has them, the least, the most, a step (balance.rs). What a balance keeps: these, the drive layout,
        // the drift setup and the backward slide's helpers.
        static readonly Dictionary<string, int[]> BalFigures = new Dictionary<string, int[]>
        {
            { "balcg", new[] { 0, -40, 100, 5 } }, { "balfore", new[] { 0, -60, 60, 5 } }, { "balside", new[] { 0, -40, 40, 5 } }, { "ballean", new[] { 0, 0, 100, 10 } },
            { "balgripf", new[] { 100, 50, 200, 5 } }, { "balgripr", new[] { 100, 50, 200, 5 } }, { "balspringf", new[] { 100, 40, 250, 10 } }, { "balspringr", new[] { 100, 40, 250, 10 } },
            { "balbumpf", new[] { 100, 20, 400, 10 } }, { "balbumpr", new[] { 100, 20, 400, 10 } }, { "balrebf", new[] { 100, 20, 400, 10 } }, { "balrebr", new[] { 100, 20, 400, 10 } },
            { "balrollf", new[] { 100, 0, 400, 10 } }, { "balrollr", new[] { 100, 0, 400, 10 } }, { "baldifff", new[] { 0, 0, 1, 1 } }, { "baldiffr", new[] { 0, 0, 1, 1 } },
            { "baldiffc", new[] { 0, 0, 1, 1 } }, { "balhelp", new[] { 1, 0, 1, 1 } }, { "balcatch", new[] { 0, 0, 100, 10 } },
        };
        static readonly string[] BalOthers = { "drive", "balkit", "slide" };
        // The preview's own balances: the one saved here (none at first) and the changes not saved.
        Dictionary<string, string> balSaved, balDraft;
        static readonly string[] MenuCars = { "car0", "car1", "car2" };
        int menuSel;
        bool menuOwnTheme;
        string menuPage = "main", menuLang;
        Dictionary<string, string> menuState;
        readonly Manual6.GaugeSettings menuSet = new Manual6.GaugeSettings();
        readonly List<RectangleF> menuRects = new List<RectangleF>();
        Bitmap menuShot; string menuKey = "";

        string[] MenuNow() { return menuPage == "cars" ? MenuCars : menuPage == "garage" ? MenuGarage : menuPage == "gauge" ? MenuGauge : menuPage == "menu" ? MenuOwn
            : menuPage == "balance" ? MenuBalance : menuPage == "balsaves" ? MenuBalSaves : menuPage == "balweight" ? MenuBalWeight : menuPage == "balsusp" ? MenuBalSusp
            : menuPage == "baltyre" ? MenuBalTyre : menuPage == "baldiff" ? MenuBalDiff : MenuRows; }

        static Dictionary<string, string> BalStock()
        {
            var d = new Dictionary<string, string> { { "drive", "0" }, { "balkit", "0" }, { "slide", "1" } };
            foreach (var f in BalFigures) d[f.Key] = f.Value[0].ToString();
            return d;
        }

        Dictionary<string, string> BalNow()
        {
            var d = new Dictionary<string, string>();
            foreach (string k in BalFigures.Keys.Concat(BalOthers)) d[k] = menuState[k];
            return d;
        }

        static bool SameBal(Dictionary<string, string> a, Dictionary<string, string> b) { return a != null && b != null && a.All(k => b[k.Key] == k.Value); }

        // Which balance is in use, for the drawing: 0 the car's own, 1 the saved one, 2 changes not saved.
        void BalMark()
        {
            var now = BalNow();
            bool stock = SameBal(now, BalStock()), saved = SameBal(now, balSaved);
            menuState["balsetup"] = stock ? "0" : saved ? "1" : "2";
            menuState["balchosen"] = balSaved == null || stock && !saved ? "" : LV("وزنيتي", "My balance");
        }

        void BalPut(Dictionary<string, string> b)
        {
            foreach (var kv in b) menuState[kv.Key] = kv.Value;
            BalMark();
        }

        // After a change, as in the game: what is not saved is kept apart.
        void BalChanged()
        {
            BalMark();
            balDraft = menuState["balsetup"] == "2" ? BalNow() : null;
        }

        // A click on one of the balance's rows. Whether it was one.
        bool BalClick(string row)
        {
            int[] f;
            if (row == "balance" || row == "balsaves" || row == "balweight" || row == "balsusp" || row == "baltyre" || row == "baldiff") { menuPage = row; menuSel = 0; return true; }
            if (row != "baldelete") menuState["balsure"] = "0";
            if (BalFigures.TryGetValue(row, out f))
            {
                int next = int.Parse(menuState[row]) + f[3];
                menuState[row] = (next > f[2] ? f[1] : next).ToString();
                BalChanged();
                return true;
            }
            switch (row)
            {
                case "balkit": menuState["balkit"] = menuState["balkit"] == "1" ? "0" : "1"; BalChanged(); return true;
                case "balnew": case "balupdate":
                    if (row == "balupdate" && (balSaved == null || menuState["balsetup"] != "2")) return true;
                    balSaved = BalNow(); balDraft = null; BalMark();
                    return true;
                case "balrename": return true;
                case "baldelete":
                    if (menuState["balchosen"] == "") return true;
                    if (menuState["balsure"] != "1") { menuState["balsure"] = "1"; return true; }
                    menuState["balsure"] = "0"; balSaved = balDraft = null; BalPut(BalStock());
                    return true;
                case "balsetup":
                {
                    var all = new[] { BalStock(), balSaved, balDraft }.Where(b => b != null).ToList();
                    BalPut(all[(Math.Max(0, all.FindIndex(b => SameBal(b, BalNow()))) + 1) % all.Count]);
                    return true;
                }
            }
            return false;
        }

        // The page a page was opened from.
        string MenuBack() { return menuPage.StartsWith("bal") && menuPage != "balance" ? "balance" : "main"; }

        Bitmap MenuPicture()
        {
            if (menuState == null)
            {
                menuState = new Dictionary<string, string>();
                foreach (string kv in "drive=0,car=AWD,manual=1,quickshift=1,slide=1,kits=1,free=1,anycar=1,height=1,wheelpos=1,tyresize=1,place=br,menuplace=right,menusize=100,menudx=0,menudy=0,garage=1,garagear=1,carscount=3,carsready=1".Split(','))
                    menuState[kv.Split('=')[0]] = kv.Split('=')[1];
                foreach (string kv in "balkitcan=1,balkitbusy=0,balcar=1,balnow=0,balbest=0,balg=0,balsure=0".Split(','))
                    menuState[kv.Split('=')[0]] = kv.Split('=')[1];
                BalPut(BalStock());
            }
            if (menuLang == null) menuLang = lang;
            // the colour chosen on the gauge's page, until one is tried here
            if (!menuOwnTheme && gauge != null) menuSet.Theme = gauge.Theme;
            var sb = new System.Text.StringBuilder("open=1\npage=" + menuPage + "\nsel=" + menuSel + "\nrows=" + string.Join(",", MenuNow()) + "\nlang=" + menuLang + "\n");
            if (menuPage == "cars") sb.Append("cars=2024land|Nis|Standr\ncarsat=0\n");
            foreach (var kv in menuState) sb.Append(kv.Key + "=" + kv.Value + "\n");
            sb.Append("openkey=" + Manual6.MenuOpener.Key + "\nopenpad=" + Manual6.MenuOpener.Pad + "\n");
            string state = sb.ToString(), key = state + menuSet.Style + menuSet.Theme + menuSet.Show + menuSet.Perf + menuSet.Power + menuSet.Units;
            if (key == menuKey && menuShot != null) return menuShot;
            try
            {
                var b = Manual6.MenuOverlay.Preview(state, menuSet, 1920, 1300, menuRects);
                if (menuShot != null) menuShot.Dispose();
                menuShot = b; menuKey = key;
            }
            catch { }
            return menuShot;
        }

        static string Next(string[] all, string now) { return all[(Math.Max(0, Array.IndexOf(all, now)) + 1) % all.Length]; }

        // What a click on a row does, as in the game.
        void MenuClick(int i)
        {
            string[] rows = MenuNow();
            if (i < 0 || i >= rows.Length) return;
            string row = rows[i];
            menuSel = i;
            Func<string, string> get = k => menuState.ContainsKey(k) ? menuState[k] : "";
            if (menuPage == "cars") { menuPage = "main"; menuSel = 0; return; }
            if (BalClick(row)) return;
            switch (row)
            {
                case "cars": menuPage = "cars"; menuSel = 0; break;
                case "garagepage": menuPage = "garage"; menuSel = 0; break;
                case "gauge": menuPage = "gauge"; menuSel = 0; break;
                case "menu": menuPage = "menu"; menuSel = 0; break;
                case "drive": menuState["drive"] = Next(new[] { "0", "1", "2", "3" }, get("drive")); BalChanged(); break;
                case "menulang": menuLang = menuLang == "ar" ? "en" : "ar"; break;
                case "style": menuSet.Style = Next(Manual6.GaugeSettings.Styles, menuSet.Style); break;
                case "theme": menuOwnTheme = true; menuSet.Theme = Next(Manual6.GaugeSettings.Themes, menuSet.Theme); break;
                case "units": menuSet.Units = Next(Manual6.GaugeSettings.UnitNames, menuSet.Units); break;
                case "show": menuSet.Show = !menuSet.Show; break;
                case "perfshow": menuSet.Perf = !menuSet.Perf; break;
                case "perfpower": menuSet.Power = !menuSet.Power; break;
                case "menuplace": menuState["menuplace"] = Next(new[] { "left", "center", "right" }, get("menuplace")); break;
                case "manual": case "quickshift": case "slideaid": case "kits": case "free": case "anycar": case "height": case "wheelpos": case "tyresize": case "garagear":
                {
                    string k = row == "slideaid" ? "slide" : row;
                    menuState[k] = get(k) == "1" ? "0" : "1";
                    if (row == "slideaid") BalChanged();
                    break;
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (page != "features" || e.Delta == 0) return;
            menuSel = (menuSel + (e.Delta > 0 ? -1 : 1) + MenuNow().Length) % MenuNow().Length;
            Invalidate();
        }

        // How the menu opens in the game: a key (pressed here to choose it) and two buttons of the pad.
        static readonly string[] PadWays = { "rb+right", "rb+left", "rb+up", "rb+down", "lb+right", "lb+left", "lb+up", "lb+down", "lb+rb", "l3+r3", "off" };
        bool takeKey;
        string openNote = "";

        void SetOpener(string key, string value)
        {
            bool isKey = key == "openkey";
            takeKey = false;
            if (value == "off" && (isKey ? Manual6.MenuOpener.Pad : Manual6.MenuOpener.Key) == "off")
            {
                openNote = LV("لازم تبقى طريقة وحدة على الأقل: اليد أو الكيبورد.", "One way must stay: the pad or the keyboard.");
                return;
            }
            openNote = Manual6.MenuOpener.Save(key, value) ? LV("انحفظ، وإذا اللعبة شغالة يتغير فيها خلال ثانية.", "Saved; with the game running it changes there within a second.")
                : LV("ما قدرت أحفظ الإعداد.", "The setting could not be saved.");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys data)
        {
            if (!takeKey || page != "features") return base.ProcessCmdKey(ref msg, data);
            Keys k = data & Keys.KeyCode;
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return true; // the rest of it is to come
            if (k == Keys.Escape) { takeKey = false; openNote = ""; }
            else if (k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || k == Keys.Enter || k == Keys.Back)
                openNote = LV("هالزر يتحرك فيه المنيو نفسه، اختر غيره.", "The menu itself is worked with that key: pick another.");
            else
                SetOpener("openkey", ((data & Keys.Control) != 0 ? "ctrl+" : "") + ((data & Keys.Shift) != 0 ? "shift+" : "") + ((data & Keys.Alt) != 0 ? "alt+" : "") + ((int)k).ToString("x"));
            Invalidate();
            return true;
        }

        static string Arrows(string t) { return t.Replace('►', '→').Replace('◄', '←').Replace('▲', '↑').Replace('▼', '↓'); }

        void DrawOpener(Graphics g)
        {
            string key = Manual6.MenuOpener.Key, pad = Manual6.MenuOpener.Pad;
            Txt(g, LV("طريقة فتح المنيو في اللعبة", "How the menu opens in the game"), F(17, true), Color.White, M(48, 196, 400, 28));
            Txt(g, LV("الكيبورد", "Keyboard"), F(13, true), Theme.Accent2, M(48, 230, 400, 22));
            Chip(g, "openkey", M(48, 256, 250, 38), takeKey ? LV("اضغط الزر اللي تبيه...", "Press the key you want...") : key == "off" ? LV("اضغط هنا واختر زر", "Click to pick a key") : Manual6.MenuOpener.KeyName(key),
                takeKey || key != "off", () => { takeKey = !takeKey; openNote = takeKey ? LV("أي زر، أو معه Ctrl أو Shift أو Alt. زر Esc يلغي.", "Any key, or one with Ctrl, Shift or Alt. Esc cancels.") : ""; });
            Chip(g, "openkeyoff", M(306, 256, 142, 38), LV("بدون كيبورد", "No key"), key == "off", () => SetOpener("openkey", "off"));

            Txt(g, LV("يد التحكم (مع بعض)", "Controller (together)"), F(13, true), Theme.Accent2, M(48, 308, 400, 22));
            for (int i = 0; i < PadWays.Length; i++)
            {
                string way = PadWays[i];
                bool last = way == "off";
                var r = M(48 + (i % 4) * 102, 334 + (i / 4) * 46, last ? 196 : 94, 38);
                Chip(g, "openpad" + i, r, last ? LV("بدون يد", "No buttons") : Arrows(Manual6.MenuOpener.PadName(way)), pad == way, () => SetOpener("openpad", way), !last);
            }
            string note = openNote != "" ? openNote : pad == "rb+left" ? LV("انتبه: هالاختيار يفتح منيوات مودات ثانية بعد، فيطلعون مع بعض.", "Note: these buttons open other mods' menus too, so both come up.")
                : LV("إذا طلع لك منيو مود ثاني مع منيونا، اختر أزرار غيرها. زر R1 في إكس بوكس اسمه RB، و L1 اسمه LB.", "If another mod's menu comes up with ours, pick other buttons. On an Xbox pad R1 is RB and L1 is LB.");
            Txt(g, note, F(12.5f, false), Theme.Muted, M(48, 476, 400, 60), 0, true);
        }

        void DrawFeatures(Graphics g)
        {
            Txt(g, T("Tab1"), HF(28), Color.White, M(48, 78, 400, 40));
            Txt(g, LV("هذا منيو المود مثل ما يطلع لك في اللعبة. مرّر الماوس على الصفوف تقرأ شرحها، واضغط الصف تجربه. هذي معاينة ما تغيّر شي في لعبتك.",
                      "This is the mod's menu as it shows in the game. Point at a row to read its note, click it to try it. A preview: nothing changes in your game."),
                F(13f, false), Theme.Muted, M(48, 120, 400, 60), 0, true);
            DrawOpener(g);
            if (menuPage != "main")
            {
                var br = M(298, 80, 150, 34);
                Fill(g, br, 12, Hov("menuback") ? Theme.PanelHot : Theme.Field);
                Border(g, br, 12, Theme.FieldLine);
                Txt(g, MenuBack() == "main" ? LV("رجوع للمنيو الرئيسي", "Back to the main menu") : LV("رجوع للوزنية", "Back to Balance"), F(12.5f, true), Color.White, br, 1);
                AddHot("menuback", br, () => { string from = menuPage; menuPage = MenuBack(); menuSel = Math.Max(0, Array.IndexOf(MenuNow(), from == "garage" ? "garagepage" : from)); });
            }

            var pic = MenuPicture();
            var room = M(470, 76, 442, 488);
            if (pic == null) { Txt(g, LV("ما قدرت أرسم المنيو.", "The menu could not be drawn."), F(13, false), Theme.Muted, room, 1); return; }
            float k = Math.Min(room.Width / pic.Width, room.Height / pic.Height);
            var at = new RectangleF(room.X + (room.Width - pic.Width * k) / 2, room.Y + (room.Height - pic.Height * k) / 2, pic.Width * k, pic.Height * k);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(pic, at);
            // the rows answer the mouse
            int over = -1;
            for (int i = 0; i < menuRects.Count; i++)
            {
                var rr = menuRects[i];
                var hr = new RectangleF(at.X + rr.X * k, at.Y + rr.Y * k, rr.Width * k, rr.Height * k);
                string id = "mrow" + i; int n = i;
                AddHot(id, hr, () => MenuClick(n));
                if (Hov(id)) over = i;
            }
            if (over >= 0 && over != menuSel) { menuSel = over; Invalidate(); }
        }

        // What changed in each version, the newest first.
        void DrawUpdates(Graphics g)
        {
            Txt(g, T("Tab7"), HF(28), Color.White, M(48, 78, 400, 40));
            var log = Strings.Updates[lang];
            var tag = M(48, 126, 150, 30);
            SunFill(g, tag, 15);
            Txt(g, "v" + Strings.UpdatesVersion, F(14, true), Theme.OnAccent, tag, 1, false, true);
            Txt(g, Strings.UpdatesDate + (latest != null && latest.Version > ParseVersion(AppVersion) ? "   ·   " + string.Format(T("ReadyUpdate"), latest.Tag) : ""), F(13, false), Theme.Muted, M(210, 126, 600, 30));
            Cards(g, log, 2, 168, 70, 8);
        }

        // ---- The settings: the folders, and how cars come and are installed (the workshop keeps them) ----------
        void SetRow(Graphics g, int i, string title, string text, bool path, Color c, string button, bool lit, Action act)
        {
            float y = 130 + i * 76;
            Sheet(g, M(48, y, 864, 68), 12);
            Txt(g, title, F(15, true), Color.White, M(66, y + 9, 660, 24));
            Txt(g, text, F(12.5f, false), c, M(66, y + 35, 670, 22), 0, false, path);
            Chip(g, "set" + i, M(764, y + 15, 130, 38), button, lit, () => { if (shop != null && !shop.Busy && !busy) { act(); Invalidate(); } });
        }

        void DrawSettings(Graphics g)
        {
            Txt(g, T("Tab8"), HF(28), Color.White, M(48, 78, 400, 40));
            if (shop == null) return;
            var amber = Color.FromArgb(255, 180, 70);
            bool run = IsLarpDir(larpDir), game = shop.GameOk;
            SetRow(g, 0, LV("مجلد اللانشر", "The runner's folder"), run ? larpDir : LV("ما انحدد: اختر المجلد اللي تشغّل منه اللعبة", "Not set: pick the folder you start the game from"), run, run ? Theme.Muted : amber,
                run ? LV("تغيير", "Change") : LV("اختر", "Choose"), !run, Browse);
            SetRow(g, 1, LV("مجلد ملفات اللعبة", "The game's files"), game ? shop.GamePath : LV("ما انحدد: اختر المجلد اللي فيه levels.rpf", "Not set: pick the folder that holds levels.rpf"), game, game ? Theme.Muted : amber,
                game ? LV("تغيير", "Change") : LV("اختر", "Choose"), !game, shop.PickGame);
            SetRow(g, 2, LV("متقدم: التركيب داخل ملف اللعبة levels.rpf", "Advanced: install inside the game's own levels.rpf"), LV("فيه احتمال يخرب ملف اللعبة. الطريقة العادية ما تلمس ملفات اللعبة وتكفي أغلب الناس.", "It may damage the game's file. The usual way leaves the game's files alone and is enough for most."), false, Theme.Muted,
                shop.InArchive ? LV("شغّال", "On") : LV("طافي", "Off"), shop.InArchive, shop.FlipArchive);
            if (shop.GameChanged)
            {
                var cars = shop.GameCars;
                SetRow(g, 3, LV("ملف اللعبة معدّل من البرنامج", "The game's file was changed by this program"), cars.Count > 0 ? LV("السيارات اللي داخله: ", "Cars inside it: ") + string.Join(LV("، ", ", "), cars.ToArray()) : LV("ترجع الأصلي بضغطة.", "One press puts the original back."), false, amber,
                    LV("رجّع الأصلي", "Restore"), false, shop.AskRestore);
            }
            Txt(g, LV("ملفات شغل السيارات في: ", "The cars' working files are in: ") + Czft.App.DataPath, F(12, false), Theme.Muted, M(48, 524, 864, 24));
        }

        // ---- The gauge page: style, colours, size, opacity and place of the in-game gauge (gauge.ini) -----------
        static float Clamp(float v, float lo, float hi) { return Math.Max(lo, Math.Min(hi, v)); }

        // The gauge drawn into `box` (logical units), scaled `k` logical per gauge unit, at an opacity.
        void GaugeAt(Graphics g, Manual6.GaugeState st, float x, float y, float k, float opacity)
        {
            var ls = Manual6.GaugeRenderer.LogicalSize(gauge.Style);
            int w = Math.Max(1, (int)Math.Ceiling(ls.Width * k * scale)), h = Math.Max(1, (int)Math.Ceiling(ls.Height * k * scale));
            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var bg = Graphics.FromImage(bmp))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    bg.ScaleTransform(k * scale, k * scale);
                    Manual6.GaugeRenderer.Draw(bg, gauge, st);
                }
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = opacity });
                    g.DrawImage(bmp, new[] { new PointF(x, y), new PointF(x + w / scale, y), new PointF(x, y + h / scale) }, new RectangleF(0, 0, w, h), GraphicsUnit.Pixel, ia);
                }
            }
        }

        void Chip(Graphics g, string id, RectangleF r, string text, bool on, Action a, bool ltr = false)
        {
            if (on) SunFill(g, r, 12); else Sheet(g, r, 12, Hov(id));
            Txt(g, text, F(14, on), on ? Theme.OnAccent : Color.White, r, 1, false, ltr);
            AddHot(id, r, a);
        }

        // A slider from lo to hi (left to right in either language).
        void Slider(Graphics g, string id, float x, float y, float w, float lo, float hi, float value, Action<float> set)
        {
            var track = M(x, y, w, 6);
            Fill(g, track, 3, A(40, 255, 255, 255));
            float share = Clamp((value - lo) / (hi - lo), 0, 1);
            using (var p = Round(new RectangleF(track.X, track.Y, track.Width * share, 6), 3))
            using (var b = Theme.Sun(track))
                if (share > 0.01f) g.FillPath(b, p);
            float kx = track.X + track.Width * share;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - 9, y - 6, 18, 18);
            using (var pen = new Pen(Theme.Accent, 2.4f)) g.DrawEllipse(pen, kx - 6, y - 3, 12, 12);
            var hit = new RectangleF(track.X - 10, y - 12, track.Width + 20, 30);
            AddDrag(id, hit, q => { set(lo + (hi - lo) * Clamp((q.X - track.X) / track.Width, 0, 1)); });
        }

        void DrawGauge(Graphics g)
        {
            Txt(g, T("Tab3"), HF(32), Color.White, M(48, 84, 460, 46));
            var demo = Manual6.GaugeState.Demo(previewClock.Elapsed.TotalSeconds);
            var ls = Manual6.GaugeRenderer.LogicalSize(gauge.Style);

            // Preview.
            var pv = M(48, 140, 470, 276);
            Fill(g, pv, 16, A(150, 7, 7, 9));
            Border(g, pv, 16, A(30, 255, 255, 255));
            float fit = Math.Min((pv.Width - 30) / ls.Width, (pv.Height - 24) / ls.Height);
            fit = Math.Min(fit, 1.15f);
            GaugeAt(g, demo, pv.X + (pv.Width - ls.Width * fit) / 2, pv.Y + (pv.Height - ls.Height * fit) / 2, fit, gauge.Opacity);

            // Position: a small screen with the gauge on it.
            Txt(g, T("GPlace"), F(14, true), Color.White, M(48, 426, 300, 22));
            var scr = Screen.PrimaryScreen.Bounds;
            float sw = 200, sh = sw * scr.Height / scr.Width;
            var mini = M(48, 452, sw, sh);
            using (var p = Round(mini, 6))
            using (var b = new LinearGradientBrush(mini, Color.FromArgb(64, 64, 66), Color.FromArgb(24, 24, 26), 60f))
                g.FillPath(b, p);
            Border(g, mini, 6, A(90, 255, 255, 255));
            float px = scale * gauge.Size, gw = ls.Width * px, gh = ls.Height * px; // the gauge on the real screen, pixels
            var at = gauge.Place(new Rectangle(0, 0, scr.Width, scr.Height), (int)gw, (int)gh);
            float mk = mini.Width / scr.Width;
            var gr = new RectangleF(mini.X + at.X * mk, mini.Y + at.Y * mk, gw * mk, gh * mk);
            g.SetClip(mini);
            GaugeAt(g, demo, gr.X, gr.Y, px * mk / scale, gauge.Opacity);
            g.ResetClip();
            using (var pen = new Pen(dragging != null && dragging.Id == "place" ? Color.White : A(150, 255, 214, 80), 1.2f) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(pen, gr.X, gr.Y, gr.Width, gr.Height);
            AddDrag("place", mini, q =>
            {
                float hw = gr.Width / 2 / mini.Width, hh = gr.Height / 2 / mini.Height;
                gauge.Anchor = "custom";
                gauge.Dx = 0; gauge.Dy = 0;
                gauge.X = Clamp((q.X - mini.X) / mini.Width, hw, 1 - hw);
                gauge.Y = Clamp((q.Y - mini.Y) / mini.Height, hh, 1 - hh);
            });
            Txt(g, T("GPlaceHint"), F(13, false), A(190, 255, 255, 255), M(264, 452, 254, 44), 0, true);
            var rb = M(264, 506, 150, 34);
            Chip(g, "greset", rb, T("GReset"), false, () => { gauge.X = -1; gauge.Y = -1; gauge.Anchor = "br"; gauge.Dx = 0; gauge.Dy = 0; gauge.Save(); });

            // Style.
            Txt(g, T("GStyle"), F(14, true), Color.White, M(544, 140, 368, 22));
            var styles = Manual6.GaugeSettings.Styles;
            for (int i = 0; i < styles.Length; i++)
            {
                string st = styles[i];
                var r = M(544 + (i % 3) * 124, 166 + (i / 3) * 46, 116, 38);
                Chip(g, "style" + i, r, T("S_" + st), gauge.Style == st, () => { gauge.Style = st; gauge.Save(); });
            }

            // Colours.
            Txt(g, T("GTheme"), F(14, true), Color.White, M(544, 266, 368, 22));
            var themes = Manual6.GaugeSettings.Themes;
            for (int i = 0; i < themes.Length; i++)
            {
                string th = themes[i];
                var t = Manual6.Theme.Get(th);
                var r = M(544 + i * 56, 292, 40, 40);
                if (gauge.Theme == th) using (var pen = new Pen(Color.White, 2.5f)) g.DrawEllipse(pen, r.X - 4, r.Y - 4, r.Width + 8, r.Height + 8);
                else if (Hov("theme" + i)) using (var pen = new Pen(A(120, 255, 255, 255), 1.5f)) g.DrawEllipse(pen, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
                using (var b = new LinearGradientBrush(r, t.Rim1, t.Rim2, 45f)) g.FillEllipse(b, r);
                using (var b = new SolidBrush(t.Face2)) g.FillEllipse(b, r.X + 9, r.Y + 9, r.Width - 18, r.Height - 18);
                using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, r.X + 16, r.Y + 16, r.Width - 32, r.Height - 32);
                AddHot("theme" + i, r, () => { gauge.Theme = th; gauge.Save(); });
            }

            // Size and opacity.
            Txt(g, T("GSize"), F(14, true), Color.White, M(544, 352, 200, 22));
            Txt(g, (int)Math.Round(gauge.Size * 100) + "%", F(14, false), A(200, 255, 255, 255), M(812, 352, 100, 22), 2, false, true);
            Slider(g, "size", 544, 384, 368, 0.5f, 1.6f, gauge.Size, v => { gauge.Size = (float)Math.Round(v * 20) / 20; });
            Txt(g, T("GOpacity"), F(14, true), Color.White, M(544, 412, 200, 22));
            Txt(g, (int)Math.Round(gauge.Opacity * 100) + "%", F(14, false), A(200, 255, 255, 255), M(812, 412, 100, 22), 2, false, true);
            Slider(g, "opacity", 544, 444, 368, 0.3f, 1f, gauge.Opacity, v => { gauge.Opacity = (float)Math.Round(v * 20) / 20; });

            Txt(g, T("GNote"), F(13, false), A(170, 255, 255, 255), M(544, 480, 368, 60), 0, true);
        }

        // The pill at the top right, and the big button: what to do next.
        void Pill(out Color dot, out string text)
        {
            string inst = InstalledVersion();
            if (busy) { dot = Color.FromArgb(120, 200, 255); text = T("PillBusy"); }
            else if (inst == null) { dot = Color.FromArgb(240, 90, 90); text = T("PillNoLarp"); }
            else if (offline) { dot = A(200, 160, 160, 170); text = T("PillOffline"); }
            else if (AppUpdate() || (inst != "" && latest != null && ParseVersion(inst) < latest.Version)) { dot = Color.FromArgb(255, 190, 70); text = T("PillUpdate"); }
            else if (inst == "") { dot = A(200, 200, 200, 210); text = T("PillNotInstalled"); }
            else { dot = Color.FromArgb(90, 220, 120); text = T("PillReady"); }
        }

        bool AppUpdate() { return latest != null && latest.ExeUrl != null && latest.Version > ParseVersion(AppVersion); }

        void MainAction(out string label, out Action act)
        {
            string inst = InstalledVersion();
            if (inst == null) { label = T("BtnPick"); act = Browse; }
            else if (latest == null) { label = T("BtnCheck"); act = CheckForUpdates; }
            else if (AppUpdate()) { label = T("BtnApp"); act = UpdateApp; }
            else if (inst == "") { label = T("BtnInstall"); act = InstallMod; }
            else if (ParseVersion(inst) < latest.Version) { label = T("BtnUpdate"); act = InstallMod; }
            else { label = T("BtnReinstall"); act = InstallMod; }
        }

        // ---- Mouse --------------------------------------------------------------------------------------------
        Hot HotAt(Point p)
        {
            var q = new PointF(p.X / scale, p.Y / scale);
            for (int i = hots.Count - 1; i >= 0; i--) if (hots[i].Rect.Contains(q)) return hots[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging != null)
            {
                dragging.Drag(new PointF(e.X / scale, e.Y / scale));
                Invalidate();
                return;
            }
            var h = HotAt(e.Location);
            string id = h == null ? null : h.Id;
            Cursor = h == null ? Cursors.Default : Cursors.Hand;
            if (id != hover) { hover = id; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging == null) return;
            dragging = null;
            gauge.Save();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null) { hover = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HotAt(e.Location);
            if (h != null && h.Drag != null)
            {
                dragging = h;
                h.Drag(new PointF(e.X / scale, e.Y / scale));
                Invalidate();
                return;
            }
            if (h != null) { h.Do(); Invalidate(); return; }
            if (e.Y < 60 * scale) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } // drag by the top bar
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
            anim.Enabled = on;
            UseWaitCursor = on;
            Invalidate();
        }

        // ---- Settings, folders, versions ------------------------------------------------------------------
        void ReadSettings()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (var line in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i < 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (k == "LarpDir") larpDir = v;
                    if (k == "Lang" && (v == "ar" || v == "en")) lang = v;
                }
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllLines(SettingsFile, new[] { "LarpDir=" + larpDir, "Lang=" + lang }, Encoding.UTF8);
            }
            catch { }
        }

        // The mods folders of the runners in a folder, whatever the runner is called (Runners.cs). A folder kept
        // in the settings or picked by hand counts with any program, as long as it has a mods folder.
        static List<string> ModsDirs(string dir)
        {
            return Runners.ModsDirs(dir, "CarsVIMod.dll", true);
        }

        static bool IsLarpDir(string dir)
        {
            return ModsDirs(dir).Count > 0;
        }

        static string RunnerName(string dir)
        {
            string names = Runners.Names(dir);
            return names == "" ? "mods" : names;
        }

        static string FindLarpDir()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Runners.Find(new[] { Path.GetDirectoryName(Application.ExecutablePath), Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"),
                Path.Combine(home, "Documents"), @"C:\Games", @"D:\Games" });
        }

        // null: no Larp folder; "": not installed; "?": installed, version unknown.
        string InstalledVersion()
        {
            var all = ModsDirs(larpDir);
            if (all.Count == 0) return null;
            // With two runners in the folder, the mod counts as installed when both have it: the older version.
            string lowest = null;
            foreach (var mods in all)
            {
                if (!File.Exists(Path.Combine(mods, "CarsVIMod.dll"))) return "";
                string v = "?";
                string f = Path.Combine(mods, "CarsVIMod", "installed.txt");
                try
                {
                    if (File.Exists(f))
                        foreach (var line in File.ReadAllLines(f))
                            if (line.StartsWith("Version:")) { v = line.Substring(8).Trim(); break; }
                }
                catch { }
                if (lowest == null || ParseVersion(v) < ParseVersion(lowest)) lowest = v;
            }
            return lowest;
        }

        static System.Version ParseVersion(string text)
        {
            System.Version v;
            if (text != null && System.Version.TryParse(text.TrimStart('v', 'V'), out v)) return v;
            return new System.Version(0, 0, 0);
        }

        bool GameRunning()
        {
            return Runners.Running(larpDir);
        }

        void Browse()
        {
            using (var d = new FolderBrowserDialog { Description = T("NoFolder") })
            {
                if (IsLarpDir(larpDir)) d.SelectedPath = larpDir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string dir = d.SelectedPath;
                if (!IsLarpDir(dir) && IsLarpDir(Path.GetDirectoryName(dir))) dir = Path.GetDirectoryName(dir);
                if (IsLarpDir(dir)) { larpDir = dir; SaveSettings(); if (shop != null) shop.UseRunner(dir); Say(T("FolderSet")); } else Say(T("NoFolder"));
            }
        }

        // The logs and how things stand, in one small file for whoever helps (Report.cs). Nothing is sent from here.
        void MakeReport()
        {
            if (busy) return;
            string mod = InstalledVersion(), dir = larpDir;
            SetBusy(true);
            Task.Factory.StartNew(() =>
            {
                try
                {
                    string file = CarsVI.Report.Make(DataDir, AppVersion, mod, dir, ModsDirs(dir));
                    BeginInvoke(new Action(() => CarsVI.Report.Hand(file)));
                    Say(LV("التقرير جاهز ومنسوخ: الصقه في المحادثة (Ctrl + V) وأرسله مع شرح المشكلة. ما فيه اسمك ولا شي من ملفاتك.",
                           "The report is ready and copied: paste it in a chat (Ctrl + V) with a word on the problem. It holds neither your name nor your files."));
                }
                catch (Exception e) { Say(string.Format(T("Failed"), e.Message)); }
                SetBusy(false);
            });
        }

        // A sentence on the home page for where things stand.
        void SayState()
        {
            string inst = InstalledVersion();
            if (inst == null) Say(T("NotFound"));
            else if (latest == null) Say(T("Ready"));
            else if (AppUpdate()) Say(string.Format(T("ReadyApp"), latest.Tag));
            else if (inst == "") Say(T("ReadyInstall"));
            else if (ParseVersion(inst) < latest.Version) Say(string.Format(T("ReadyUpdate"), latest.Tag));
            else Say(T("ReadyLatest"));
        }

        // ---- GitHub ----------------------------------------------------------------------------------------
        static WebClient Client()
        {
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "ManualVI-App/" + AppVersion;
            c.Encoding = Encoding.UTF8;
            return c;
        }

        static string Sha(object digest)
        {
            string d = digest as string;
            if (d != null && d.StartsWith("sha256:") && d.Length == 71) return d.Substring(7).ToLowerInvariant();
            return "";
        }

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

        static Release GetLatestPage()
        {
            var q = (HttpWebRequest)WebRequest.Create("https://github.com/" + Repo + "/releases/latest");
            q.UserAgent = "ManualVI-App/" + AppVersion;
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
                string sha = Sha(d.Success ? d.Value : null), url = "https://github.com" + href;
                if (name.StartsWith("CarsVIMod-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    rel.ZipName = name; rel.ZipUrl = url; rel.ZipSha256 = sha;
                }
                else if (name.Equals("CarsVIMod.exe", StringComparison.OrdinalIgnoreCase))
                {
                    rel.ExeUrl = url; rel.ExeSha256 = sha;
                }
            }
            return rel;
        }

        static Release GetLatestApi()
        {
            string json;
            using (var c = Client())
            {
                c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = c.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");
            }
            var r = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            var rel = new Release { Tag = (string)r["tag_name"] };
            rel.Version = ParseVersion(rel.Tag);
            foreach (var o in (object[])r["assets"])
            {
                var a = (Dictionary<string, object>)o;
                string name = (string)a["name"];
                object digest;
                a.TryGetValue("digest", out digest);
                if (name.StartsWith("CarsVIMod-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    rel.ZipName = name; rel.ZipUrl = (string)a["browser_download_url"]; rel.ZipSha256 = Sha(digest);
                }
                else if (name.Equals("CarsVIMod.exe", StringComparison.OrdinalIgnoreCase))
                {
                    rel.ExeUrl = (string)a["browser_download_url"]; rel.ExeSha256 = Sha(digest);
                }
            }
            return rel;
        }

        static string FileSha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")));
        }

        void Download(string url, string to, string sha256)
        {
            Say(string.Format(T("Downloading"), Path.GetFileName(to)));
            using (var c = Client()) c.DownloadFile(url, to);
            if (sha256 != "" && FileSha256(to) != sha256)
            {
                File.Delete(to);
                throw new Exception(T("BadHash"));
            }
        }

        void CheckForUpdates()
        {
            if (busy) return;
            SetBusy(true);
            if (larpDir != "") Say(T("Checking"));
            Task.Factory.StartNew(() =>
            {
                Release rel = null;
                string error = null;
                try { rel = GetLatest(); } catch (Exception e) { error = e.Message; }
                string local = CarsVI.ModFiles.Local;
                if (local != null && (rel == null || rel.ZipUrl == null || rel.Version <= ParseVersion(CarsVI.ModFiles.VersionOf(Path.Combine(local, "package")))))
                {
                    string v = CarsVI.ModFiles.VersionOf(Path.Combine(local, "package"));
                    rel = new Release { Tag = "v" + v, Version = ParseVersion(v), Local = local, ZipUrl = "local" };
                    error = null;
                }
                BeginInvoke(new Action(() =>
                {
                    SetBusy(false);
                    offline = error != null;
                    if (error != null) { Say(string.Format(T("CheckFailed"), error)); return; }
                    latest = rel;
                    if (latest.ZipUrl == null) { latest = null; Say(T("NoRelease")); return; }
                    SayState();
                }));
            });
        }

        // ---- The mod ----------------------------------------------------------------------------------------
        bool ReadyToInstall()
        {
            if (!IsLarpDir(larpDir)) { Say(T("NoFolder")); return false; }
            if (GameRunning()) { Say(T("GameRunning")); return false; }
            return true;
        }

        void InstallMod()
        {
            if (busy || !ReadyToInstall()) return;
            if (latest == null || latest.ZipUrl == null) { CheckForUpdates(); return; }
            var rel = latest;
            string dir = larpDir;
            SetBusy(true);
            Task.Factory.StartNew(() =>
            {
                try
                {
                    string files = Unpack(rel);
                    Say(T("Installing"));
                    var log = new StringBuilder();
                    try { CarsVI.ModFiles.Install(Path.Combine(files, "package"), dir, l => log.AppendLine(l)); }
                    catch (Exception e) { log.AppendLine("! " + e); throw; }
                    finally { try { File.WriteAllText(Path.Combine(DataDir, "install.log"), log.ToString(), Encoding.UTF8); } catch { } }
                    Say(!Runners.BySwitch(dir) ? string.Format(T("Installed"), rel.Tag)
                        : string.Format(LV("تم تثبيت المود {0}. باقي خطوة: افتح صفحة اللعبة في اللانشر، وشغّل CarsVIMod من تبويب Mods.",
                                           "Mod {0} installed. One step left: open the game's page in your launcher and turn CarsVIMod on in its Mods tab."), rel.Tag));
                }
                catch (Exception e) { Say(string.Format(T("Failed"), e.Message)); }
                SetBusy(false);
            });
        }

        void UninstallMod()
        {
            if (busy || !ReadyToInstall()) return;
            var opts = Rtl ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0;
            if (MessageBox.Show(this, T("ConfirmRemove"), "CarsVIMod", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, opts) != DialogResult.Yes) return;
            string dir = larpDir;
            SetBusy(true);
            Task.Factory.StartNew(() =>
            {
                try
                {
                    foreach (var mods in ModsDirs(dir))
                    {
                        // (the installed cars stay: only the mod's own files go)
                        if (File.Exists(Path.Combine(mods, "CarsVIMod.dll"))) File.Delete(Path.Combine(mods, "CarsVIMod.dll"));
                        string own = Path.Combine(mods, "CarsVIMod");
                        if (Directory.Exists(own)) foreach (var f in Directory.GetFiles(own)) File.Delete(f);
                    }
                    Say(T("Removed"));
                }
                catch (Exception e) { Say(string.Format(T("Failed"), e.Message)); }
                SetBusy(false);
            });
        }

        // The release zip, checked and unpacked under %LOCALAPPDATA%\ManualVI\releases\<tag>; the folder with package\.
        string Unpack(Release rel)
        {
            if (rel.Local != null) return rel.Local;
            string root = Path.Combine(DataDir, "releases", rel.Tag);
            string zip = Path.Combine(DataDir, rel.ZipName);
            Directory.CreateDirectory(DataDir);
            Download(rel.ZipUrl, zip, rel.ZipSha256);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            ZipFile.ExtractToDirectory(zip, root);
            File.Delete(zip);
            string dll = Directory.GetFiles(root, "CarsVIMod.dll", SearchOption.AllDirectories)
                .FirstOrDefault(f => Path.GetFileName(Path.GetDirectoryName(f)) == "package");
            if (dll == null)
                throw new Exception(T("BadZip"));
            return Path.GetDirectoryName(Path.GetDirectoryName(dll));
        }

        // ---- The app itself ----------------------------------------------------------------------------------
        static string ExePath { get { return Application.ExecutablePath; } }

        static void CleanOldExe()
        {
            string old = ExePath + ".old";
            for (int i = 0; i < 10 && File.Exists(old); i++)
            {
                try { File.Delete(old); } catch { System.Threading.Thread.Sleep(300); }
            }
        }

        // Downloads the release's ManualVI.exe next to this one, swaps it in (a running exe can be renamed) and starts it.
        void UpdateApp()
        {
            if (busy) return;
            var rel = latest;
            SetBusy(true);
            Task.Factory.StartNew(() =>
            {
                string fresh = ExePath + ".new";
                try
                {
                    Download(rel.ExeUrl, fresh, rel.ExeSha256);
                    string old = ExePath + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(ExePath, old);
                    File.Move(fresh, ExePath);
                    Process.Start(new ProcessStartInfo(ExePath, "--updated") { UseShellExecute = false });
                    BeginInvoke(new Action(Close));
                }
                catch (Exception e)
                {
                    try { if (!File.Exists(ExePath) && File.Exists(ExePath + ".old")) File.Move(ExePath + ".old", ExePath); } catch { }
                    try { if (File.Exists(fresh)) File.Delete(fresh); } catch { }
                    Say(string.Format(T("Failed"), e.Message));
                    SetBusy(false);
                }
            });
        }
    }
}
