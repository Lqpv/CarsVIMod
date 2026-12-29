// CarsVIMod.exe: what the two halves of the program share. The mod's files (the one beside the program, or the
// one of the last release it unpacked) and how they get into a runner's mods folder, the CVM mark, the icons of
// the sections, and the program's entry. Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CarsVI
{
    static class ModFiles
    {
        public const string DllName = "CarsVIMod.dll", Folder = "CarsVIMod";
        static readonly string AppDir = Path.GetDirectoryName(Application.ExecutablePath);

        // The folder that holds "package" with the mod's file: the program's own, or the one above it (the program
        // run from the project's "app" folder).
        static string Home
        {
            get
            {
                foreach (string d in new[] { AppDir, Path.GetDirectoryName(AppDir) })
                    if (d != null && File.Exists(Path.Combine(d, "package", DllName))) return d;
                return null;
            }
        }

        // The folder with CarsVIMod.dll and the display's files: "package" beside the program, else that of the
        // newest release the program unpacked. null: none on this computer yet.
        public static string Package
        {
            get
            {
                if (Home != null) return Path.Combine(Home, "package");
                try
                {
                    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManualVI", "releases");
                    if (Directory.Exists(root))
                        return Directory.GetFiles(root, DllName, SearchOption.AllDirectories)
                            .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "package")
                            .OrderByDescending(f => File.GetLastWriteTimeUtc(f)).Select(Path.GetDirectoryName).FirstOrDefault();
                }
                catch { }
                return null;
            }
        }

        // The package that came with the program itself (a folder handed over, not a download), and its version.
        public static string Local
        {
            get
            {
                return Home != null && File.Exists(Path.Combine(Home, "package", "version.txt")) ? Home : null;
            }
        }

        public static string VersionOf(string package)
        {
            try { return File.ReadAllLines(Path.Combine(package, "version.txt"))[0].Trim(); } catch { return "?"; }
        }

        public static string Dll { get { return Path.Combine(Package ?? Path.Combine(AppDir, "package"), DllName); } }

        // The version written beside the mod in a mods folder ("?": none).
        static string InstalledIn(string own)
        {
            try { foreach (string l in File.ReadAllLines(Path.Combine(own, "installed.txt"))) if (l.StartsWith("Version:")) return l.Substring(8).Trim(); } catch { }
            return "?";
        }

        static bool Older(string a, string b)
        {
            System.Version x, y;
            return System.Version.TryParse(a, out x) && System.Version.TryParse(b, out y) && x < y;
        }

        // The whole mod into a mods folder (when it is not the same one already), and what the two older mods
        // left there out of the way: their cars move to the new place, their files go.
        public static void Put(string mods) { Put(mods, Package, false); }

        // The display's files up to version 1.7.0, a script and its sources: CarsVIMod-Gauge.exe took their place.
        static readonly string[] OldDisplay = { "Gear-Overlay.ps1", "Gauges.cs", "Overlay.cs", "Menu.cs", "Perf.cs", "Update.cs", "Height.cs", "Stickers.cs" };

        // The display closes itself a moment after the game: its file may still be held then.
        static void Copy(string from, string to)
        {
            for (int i = 0; ; i++)
                try { File.Copy(from, to, true); return; }
                catch (IOException) { if (i >= 9) throw; System.Threading.Thread.Sleep(300); }
        }

        // The mod of `package` into the mods folders of a runner's folder, whatever version is there: what the
        // install button does. Its steps are given to `log`.
        public static void Install(string package, string dir, Action<string> log)
        {
            foreach (string exe in ManualVI.Runners.Programs(dir)) Original(exe, dir, log);
            var all = ManualVI.Runners.ModsDirs(dir, DllName, true);
            if (all.Count == 0) throw new Exception(Czft.Two.T("ما لقيت لانشر للعبة ولا مجلد mods في: ", "No runner of the game and no mods folder in: ") + dir);
            foreach (string mods in all) { Put(mods, package, true); log("Installed in " + mods + " (" + VersionOf(package) + ")"); }
        }

        // A runner with the old Manual 6 built in would hook the game twice: its original goes back from the folder's
        // backups, and the old one is kept there.
        static void Original(string exe, string dir, Action<string> log)
        {
            const string mark = "manual gearbox hooked";
            if (!ManualVI.Runners.Has(exe, mark)) return;
            string name = Path.GetFileName(exe), backups = Path.Combine(dir, "backups"), version = "";
            try { version = System.Text.RegularExpressions.Regex.Match(File.ReadLines(Path.Combine(dir, "BUILD.txt")).First(), @"v\d+\.\d+\.\d+").Value; } catch { }
            string good = !Directory.Exists(backups) ? null : Directory.GetFiles(backups, name, SearchOption.AllDirectories)
                .Where(f => !ManualVI.Runners.Has(f, mark) && (version == "" || ManualVI.Runners.Has(f, version)))
                .OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
            if (good == null) throw new Exception(Czft.Two.T("برنامج اللانشر فيه نسخة قديمة من المود داخله، وما لقيت الأصلي في مجلد backups. حط الأصلي مكانه: ", "The runner has an old version of the mod built in and its original is not in the backups folder. Put the original back: ") + name);
            string keep = Path.Combine(backups, "manual6-builtin-exe");
            Directory.CreateDirectory(keep);
            File.Copy(exe, Path.Combine(keep, name), true);
            File.Copy(good, exe, true);
            log("Original " + name + " back from " + good);
        }

        static void Put(string mods, string package, bool always)
        {
            if (package == null) throw new Exception(Czft.Two.T("ما لقيت ملفات المود (package) جنب البرنامج: ركّب المود من الصفحة الرئيسية أول", "The mod's files (package) were not found beside the app: install the mod from the main page first"));
            string dll = Path.Combine(package, DllName), target = Path.Combine(mods, DllName), own = Path.Combine(mods, Folder);
            Directory.CreateDirectory(own);
            string oldCars = Path.Combine(mods, "carloader"), cars = Path.Combine(own, "cars");
            if (Directory.Exists(oldCars) && !Directory.Exists(cars)) Directory.Move(oldCars, cars);
            Directory.CreateDirectory(cars);
            bool same = !always && File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(dll));
            // (An older copy of the program never puts its older mod over a newer one.)
            if (!always && !same && File.Exists(target) && Older(VersionOf(package), InstalledIn(own))) return;
            if (!same) File.Copy(dll, target, true);
            string from = Path.Combine(package, Folder);
            if (Directory.Exists(from))
                foreach (string f in Directory.GetFiles(from))
                {
                    string to = Path.Combine(own, Path.GetFileName(f));
                    if (!same || !File.Exists(to)) Copy(f, to);
                }
            foreach (string old in OldDisplay)
                try { if (!File.Exists(Path.Combine(from, old))) File.Delete(Path.Combine(own, old)); } catch { }
            string note = Path.Combine(own, "installed.txt");
            if (!same || !File.Exists(note))
                File.WriteAllLines(note, new[] { "CarsVIMod installed " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), "Version: " + VersionOf(package) });
            foreach (string old in new[] { "manual6.dll", "carloader.dll" })
                try { if (File.Exists(Path.Combine(mods, old))) File.Delete(Path.Combine(mods, old)); } catch { }
            try { if (Directory.Exists(Path.Combine(mods, "manual6"))) Directory.Delete(Path.Combine(mods, "manual6"), true); } catch { }
        }
    }

    // The mod's mark: CVM on the accent, the same in the program, its icon and the in-game menu.
    static class Logo
    {
        // A rounded tile (white to grey) with the gear lever's pattern: three knobs on an H.
        public static void Draw(Graphics g, RectangleF r)
        {
            using (var p = Round(r, r.Height * 0.3f))
            {
                using (var b = ManualVI.Theme.Sun(r, 45f)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(1f, r.Height / 44f))) g.DrawPath(pen, p);
            }
            var saved = g.Save();
            float k = r.Height * 0.56f / 20f;
            g.TranslateTransform(r.X + (r.Width - 20 * k) / 2, r.Y + (r.Height - 20 * k) / 2 + 0.6f * k);
            g.ScaleTransform(k, k);
            var ink = ManualVI.Theme.OnAccent;
            using (var pen = new Pen(ink, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var b = new SolidBrush(ink))
            {
                g.DrawLine(pen, 4, 5, 4, 15.5f);
                g.DrawLine(pen, 10, 5, 10, 15.5f);
                g.DrawLine(pen, 16, 5, 16, 10);
                g.DrawLine(pen, 4, 10, 16, 10);
                g.FillEllipse(b, 1.6f, 2f, 4.8f, 4.8f);
                g.FillEllipse(b, 7.6f, 2f, 4.8f, 4.8f);
                g.FillEllipse(b, 13.6f, 2f, 4.8f, 4.8f);
            }
            g.Restore(saved);
        }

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
    }

    // The sections' icons, drawn as lines on a 24 by 24 grid.
    static class Icons
    {
        public static void Draw(Graphics g, string name, RectangleF r, Color c)
        {
            var saved = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            using (var pen = new Pen(c, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
            {
                switch (name)
                {
                    case "home":
                        g.DrawLines(pen, new[] { new PointF(3, 11.5f), new PointF(12, 3.5f), new PointF(21, 11.5f) });
                        g.DrawLines(pen, new[] { new PointF(5.5f, 10), new PointF(5.5f, 20), new PointF(18.5f, 20), new PointF(18.5f, 10) });
                        g.DrawLines(pen, new[] { new PointF(10, 20), new PointF(10, 14.5f), new PointF(14, 14.5f), new PointF(14, 20) });
                        break;
                    case "features":
                    {
                        var pts = new PointF[10];
                        for (int i = 0; i < 10; i++)
                        {
                            double a = -Math.PI / 2 + i * Math.PI / 5, rad = i % 2 == 0 ? 9.2 : 4.1;
                            pts[i] = new PointF((float)(12 + rad * Math.Cos(a)), (float)(12.6 + rad * Math.Sin(a)));
                        }
                        g.DrawPolygon(pen, pts);
                        break;
                    }
                    case "controls":
                        using (var p = new GraphicsPath())
                        {
                            p.AddArc(2.5f, 7, 10, 10, 90, 180); p.AddArc(11.5f, 7, 10, 10, 270, 180); p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        g.DrawLine(pen, 6, 12, 10, 12); g.DrawLine(pen, 8, 10, 8, 14);
                        g.FillEllipse(b, 14.2f, 9.6f, 2.2f, 2.2f); g.FillEllipse(b, 16.6f, 12.2f, 2.2f, 2.2f);
                        break;
                    case "gauge":
                        g.DrawArc(pen, 3, 4.5f, 18, 18, 150, 240);
                        g.DrawLine(pen, 12, 13.5f, 16.4f, 8.8f);
                        g.FillEllipse(b, 10.3f, 11.8f, 3.4f, 3.4f);
                        break;
                    case "kofi": // a cup with a heart
                        using (var p = new GraphicsPath())
                        {
                            p.AddLines(new[] { new PointF(2.5f, 5.5f), new PointF(17.5f, 5.5f), new PointF(17.5f, 14.5f) });
                            p.AddArc(9.5f, 11, 8, 8, 0, 90); p.AddArc(2.5f, 11, 8, 8, 90, 90); p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        g.DrawArc(pen, 14.5f, 7, 7, 7, -90, 180);
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(10, 15.6f, 4.6f, 11.8f, 6.8f, 7.8f, 10, 10);
                            p.AddBezier(10, 10, 13.2f, 7.8f, 15.4f, 11.8f, 10, 15.6f);
                            g.FillPath(b, p);
                        }
                        break;
                    case "stickers":
                        g.DrawPolygon(pen, new[] { new PointF(3.5f, 3.5f), new PointF(12.5f, 3.5f), new PointF(21, 12), new PointF(12, 21), new PointF(3.5f, 12.5f) });
                        g.FillEllipse(b, 6.6f, 6.6f, 3, 3);
                        break;
                    case "liveries":
                        g.DrawRectangle(pen, 4, 3.5f, 13, 6);
                        g.DrawLines(pen, new[] { new PointF(17, 6.5f), new PointF(20.5f, 6.5f), new PointF(20.5f, 11.5f), new PointF(12, 11.5f), new PointF(12, 14.5f) });
                        g.DrawRectangle(pen, 10.4f, 14.5f, 3.2f, 6.5f);
                        break;
                    case "car":
                        g.DrawLines(pen, new[] { new PointF(4.5f, 13), new PointF(7, 7.5f), new PointF(17, 7.5f), new PointF(19.5f, 13) });
                        g.DrawLines(pen, new[] { new PointF(3, 18), new PointF(3, 13), new PointF(21, 13), new PointF(21, 18), new PointF(3, 18) });
                        g.FillEllipse(b, 5.6f, 14.4f, 2.4f, 2.4f); g.FillEllipse(b, 16, 14.4f, 2.4f, 2.4f);
                        g.DrawLine(pen, 6, 18, 6, 20.5f); g.DrawLine(pen, 18, 18, 18, 20.5f);
                        break;
                    case "wheel":
                        g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17); g.DrawEllipse(pen, 10, 10, 4, 4);
                        for (int i = 0; i < 5; i++) { double a = i * Math.PI * 2 / 5 - Math.PI / 2; g.DrawLine(pen, 12 + (float)Math.Cos(a) * 2.4f, 12 + (float)Math.Sin(a) * 2.4f, 12 + (float)Math.Cos(a) * 8, 12 + (float)Math.Sin(a) * 8); }
                        break;
                    case "list":
                        for (int i = 0; i < 3; i++) { g.FillEllipse(b, 3.4f, 5.4f + i * 6, 2.4f, 2.4f); g.DrawLine(pen, 9, 6.6f + i * 6, 20.5f, 6.6f + i * 6); }
                        break;
                    case "settings":
                        g.DrawEllipse(pen, 6.5f, 6.5f, 11, 11);
                        g.DrawEllipse(pen, 10, 10, 4, 4);
                        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(pen, 12 + (float)Math.Cos(a) * 6.6f, 12 + (float)Math.Sin(a) * 6.6f, 12 + (float)Math.Cos(a) * 9.4f, 12 + (float)Math.Sin(a) * 9.4f); }
                        break;
                    case "guide":
                        g.DrawLines(pen, new[] { new PointF(12, 6.6f), new PointF(8.6f, 4.8f), new PointF(3, 4.8f), new PointF(3, 18), new PointF(8.6f, 18), new PointF(12, 19.8f), new PointF(15.4f, 18), new PointF(21, 18), new PointF(21, 4.8f), new PointF(15.4f, 4.8f), new PointF(12, 6.6f), new PointF(12, 19.8f) });
                        break;
                    case "picture":
                        g.DrawRectangle(pen, 3, 5, 18, 14);
                        g.FillEllipse(b, 6.4f, 7.8f, 3.2f, 3.2f);
                        g.DrawLines(pen, new[] { new PointF(3, 17), new PointF(9, 11.5f), new PointF(13, 15.5f), new PointF(16, 12.5f), new PointF(21, 17) });
                        break;
                    case "text":
                        g.DrawLines(pen, new[] { new PointF(5, 8), new PointF(5, 5.5f), new PointF(19, 5.5f), new PointF(19, 8) });
                        g.DrawLine(pen, 12, 5.5f, 12, 19); g.DrawLine(pen, 9, 19, 15, 19);
                        break;
                    case "shape":
                        g.DrawEllipse(pen, 3, 9.5f, 11, 11);
                        g.DrawRectangle(pen, 11.5f, 3.5f, 9, 9);
                        break;
                    case "undo":
                    case "redo":
                    {
                        float k = name == "undo" ? 1 : -1, c0 = 12;
                        g.DrawLines(pen, new[] { new PointF(c0 - k * 4.5f, 5), new PointF(c0 - k * 8.5f, 9.5f), new PointF(c0 - k * 4.5f, 14) });
                        g.DrawBezier(pen, c0 - k * 8.5f, 9.5f, c0 + k * 2, 9.5f, c0 + k * 9, 10.5f, c0 + k * 8, 19);
                        break;
                    }
                    case "save":
                        g.DrawLines(pen, new[] { new PointF(4, 4), new PointF(16.5f, 4), new PointF(20, 7.5f), new PointF(20, 20), new PointF(4, 20), new PointF(4, 4) });
                        g.DrawLines(pen, new[] { new PointF(8, 4), new PointF(8, 8.5f), new PointF(15, 8.5f), new PointF(15, 4) });
                        g.DrawRectangle(pen, 7.5f, 13, 9, 7);
                        break;
                    case "trash":
                        g.DrawLine(pen, 4, 7, 20, 7);
                        g.DrawLines(pen, new[] { new PointF(9, 7), new PointF(9, 4), new PointF(15, 4), new PointF(15, 7) });
                        g.DrawLines(pen, new[] { new PointF(6, 7), new PointF(7, 20.5f), new PointF(17, 20.5f), new PointF(18, 7) });
                        g.DrawLine(pen, 10.3f, 10.5f, 10.3f, 17); g.DrawLine(pen, 13.7f, 10.5f, 13.7f, 17);
                        break;
                    case "copy":
                        g.DrawRectangle(pen, 8.5f, 8.5f, 12, 12);
                        g.DrawLines(pen, new[] { new PointF(5.5f, 15.5f), new PointF(3.5f, 15.5f), new PointF(3.5f, 3.5f), new PointF(15.5f, 3.5f), new PointF(15.5f, 5.5f) });
                        break;
                    case "mirror":
                        g.DrawLine(pen, 12, 3, 12, 6); g.DrawLine(pen, 12, 10.5f, 12, 13.5f); g.DrawLine(pen, 12, 18, 12, 21);
                        g.FillPolygon(b, new[] { new PointF(8.5f, 7), new PointF(2.5f, 12), new PointF(8.5f, 17) });
                        g.DrawPolygon(pen, new[] { new PointF(15.5f, 7), new PointF(21.5f, 12), new PointF(15.5f, 17) });
                        break;
                    case "up":
                    case "down":
                    {
                        float t = name == "up" ? 5 : 19, e = name == "up" ? 11 : 13;
                        g.DrawLine(pen, 12, 24 - t, 12, t);
                        g.DrawLines(pen, new[] { new PointF(6, e), new PointF(12, t), new PointF(18, e) });
                        break;
                    }
                    case "palette":
                        g.DrawEllipse(pen, 3, 3, 18, 18);
                        g.FillEllipse(b, 7, 7.5f, 3, 3); g.FillEllipse(b, 13.5f, 6.5f, 3, 3); g.FillEllipse(b, 15.5f, 12.5f, 3, 3); g.FillEllipse(b, 8, 14, 3.4f, 3.4f);
                        break;
                    case "game":
                        g.DrawLines(pen, new[] { new PointF(7, 7.5f), new PointF(17, 7.5f), new PointF(21, 12), new PointF(20, 17.5f), new PointF(16.5f, 15), new PointF(7.5f, 15), new PointF(4, 17.5f), new PointF(3, 12), new PointF(7, 7.5f) });
                        g.DrawLine(pen, 6.8f, 11.2f, 10.2f, 11.2f); g.DrawLine(pen, 8.5f, 9.5f, 8.5f, 12.9f);
                        g.FillEllipse(b, 14.6f, 10, 2.4f, 2.4f);
                        break;
                    case "reset":
                        g.DrawArc(pen, 4, 4, 16, 16, -40, 290);
                        g.DrawLines(pen, new[] { new PointF(14.5f, 2.5f), new PointF(18.6f, 5.6f), new PointF(14.6f, 8.8f) });
                        break;
                    case "updates":
                        g.DrawArc(pen, 3.5f, 3.5f, 17, 17, -50, 300);
                        g.DrawLines(pen, new[] { new PointF(14.2f, 2.2f), new PointF(18.4f, 5.2f), new PointF(14.6f, 8.4f) });
                        g.DrawLines(pen, new[] { new PointF(12, 7.5f), new PointF(12, 12.5f), new PointF(15.4f, 14.6f) });
                        break;
                    default: // the car workshop: a car, and a plus for a new one
                        g.DrawLines(pen, new[] { new PointF(2, 17), new PointF(2.6f, 13.2f), new PointF(6.6f, 12.4f), new PointF(9.2f, 8.6f), new PointF(15, 8.6f), new PointF(17.8f, 12.4f), new PointF(21.5f, 13.4f), new PointF(21.5f, 17) });
                        g.DrawLine(pen, 2, 17, 4, 17); g.DrawLine(pen, 9, 17, 14.5f, 17); g.DrawLine(pen, 19.6f, 17, 21.5f, 17);
                        g.DrawEllipse(pen, 4.2f, 14.6f, 4.6f, 4.6f); g.DrawEllipse(pen, 14.8f, 14.6f, 4.6f, 4.6f);
                        g.DrawLine(pen, 18.5f, 2.5f, 18.5f, 7.5f); g.DrawLine(pen, 16, 5, 21, 5);
                        break;
                }
            }
            g.Restore(saved);
        }
    }

    // The program's own editors and pickers open inside its window as a page of it, not as windows of their own:
    // beside the rail, under a bar like every page's (its name, and "back"). The small pickers (colour, font,
    // shape) drop under their button and a click beside them closes them. Shown this way they still wait for
    // their answer, as ShowDialog does.
    static class Inside
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool WaitMessage();

        // The rail's width in pixels and its side: set by the window, the pages open beside it.
        public static int Rail;
        public static Size All;
        // The room of the one editor's middle, when a form is made to sit there.
        public static Size Body;
        static int Head(int h) { return h / 12; }
        // The room a page's form gets (empty when the window is not up yet).
        public static Size Room { get { return All.Width <= 0 ? Size.Empty : new Size(All.Width - Rail, All.Height - Head(All.Height)); } }
        public static bool RailRight;
        static readonly List<Form> open = new List<Form>();
        public static bool Active { get { return open.Count > 0; } }
        // Closes the page on top (the rail's tiles do this).
        public static void Back() { if (open.Count > 0) try { open[open.Count - 1].Close(); } catch { } }

        // Every control's own letters, larger by the same measure as its place.
        static void Grow(Control c, float by)
        {
            foreach (Control k in c.Controls) Grow(k, by);
            // what a control draws by its own numbers grows too
            var up = c as ManualVI.UiPanel;
            if (up != null)
                for (int i = 0; i < up.Fields.Count; i++)
                { var f = up.Fields[i]; up.Fields[i] = new RectangleF(f.X * by, f.Y * by, f.Width * by, f.Height * by); }
            var lb = c as ListBox;
            if (lb != null && lb.DrawMode != DrawMode.Normal) try { lb.ItemHeight = (int)(lb.ItemHeight * by); } catch { }
            try { c.Font = new Font(c.Font.FontFamily, c.Font.Size * by, c.Font.Style, c.Font.Unit); } catch { }
        }

        // A press outside the small picker on top closes it (and is not passed on).
        class Outside : IMessageFilter
        {
            public Form Form;
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x201 && m.Msg != 0x204 && m.Msg != 0x207 && m.Msg != 0xA1 && m.Msg != 0xA4) return false;
                if (Form == null || Form.IsDisposed || open.Count == 0 || open[open.Count - 1] != Form) return false;
                if (Form.RectangleToScreen(Form.ClientRectangle).Contains(Cursor.Position)) return false;
                // (a click sent to a place, as a test does, carries its own point)
                if (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0x207)
                {
                    var c = Control.FromHandle(m.HWnd);
                    long lp = m.LParam.ToInt64();
                    if (c != null && Form.RectangleToScreen(Form.ClientRectangle).Contains(c.PointToScreen(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF))))) return false;
                }
                if (Form.DialogResult == DialogResult.None) Form.DialogResult = DialogResult.Cancel;
                return true;
            }
        }

        // mode: 0 a page with the form in its middle, 1 a page the form fills, 2 a small picker at the place it asked for
        public static DialogResult Show(Form d, Control from, int mode)
        {
            Form host = from == null ? null : (from.TopLevelControl as Form ?? from.FindForm());
            if (host == null || host == d || host.IsDisposed) return d.ShowDialog(from);
            var all = host.ClientSize;
            bool rtl = RailRight;
            var area = mode == 2 ? new Rectangle(Point.Empty, all) : new Rectangle(rtl ? 0 : Rail, 0, all.Width - Rail, all.Height);
            var veil = new Panel { Bounds = area, BackColor = ManualVI.Theme.Bg };
            Bitmap shot = null;
            // (a small picker sits straight on the window: no picture of the window behind it, which took half a
            // second with the 3D view; a press outside it closes it)
            Outside filter = null;
            Point asked = d.Location;
            Size client = d.ClientSize;
            string title = d.Text;
            d.TopLevel = false;
            d.MinimumSize = Size.Empty;
            d.FormBorderStyle = FormBorderStyle.None;
            d.StartPosition = FormStartPosition.Manual;
            int head = mode == 2 ? 0 : Head(all.Height);
            bool done = false;
            d.FormClosed += delegate { done = true; };
            if (mode == 1) d.Bounds = new Rectangle(0, head, area.Width, area.Height - head);
            else if (mode == 2)
            {
                var at = host.PointToClient(asked);
                d.Location = new Point(Math.Max(0, Math.Min(all.Width - d.Width, at.X)), Math.Max(0, Math.Min(all.Height - d.Height, at.Y)));
            }
            else
            {
                // grown to the page's room, its controls and their letters with it
                float grow = Math.Min(1.4f, Math.Min((area.Width - 90) / (float)client.Width, (area.Height - head - 70) / (float)client.Height));
                if (grow > 1.04f)
                {
                    try
                    {
                        Grow(d, grow);
                        d.Scale(new SizeF(grow, grow));
                        client = new Size((int)(client.Width * grow), (int)(client.Height * grow));
                    }
                    catch { }
                }
                d.ClientSize = new Size(Math.Min(client.Width, area.Width - 24), Math.Min(client.Height, area.Height - head - 24));
                d.Location = new Point((area.Width - d.Width) / 2, head + (area.Height - head - d.Height) / 2);
                // the form sits on a card of its own colour, one line around it
                var card = new Panel { Bounds = Rectangle.Inflate(d.Bounds, 14, 14), BackColor = d.BackColor };
                card.Paint += (s, e) => { using (var pen = new Pen(ManualVI.Theme.FieldLine)) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1); };
                veil.Controls.Add(card);
            }
            if (head > 0)
            {
                // the bar: the page's name on the reading side, the way back on the other
                var bar = new Panel { Bounds = new Rectangle(0, 0, area.Width, head), BackColor = ManualVI.Theme.Bar };
                bar.Paint += (s, e) => { using (var pen = new Pen(ManualVI.Theme.FieldLine)) e.Graphics.DrawLine(pen, 0, head - 1, bar.Width, head - 1); };
                int pad = head / 3;
                var name = new Label { Text = title, ForeColor = Color.White, BackColor = ManualVI.Theme.Bar, Font = ManualVI.Theme.Make(head * 0.32f, 2), AutoSize = false,
                    RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No, TextAlign = ContentAlignment.MiddleLeft };
                int bw = (int)(head * 2.1f), bh = (int)(head * 0.56f);
                var back = new Label { Text = rtl ? "رجوع  ›" : "‹  Back", ForeColor = ManualVI.Theme.OnAccent, BackColor = Color.FromArgb(236, 236, 239), Font = ManualVI.Theme.Make(head * 0.24f, 1),
                    TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand, Size = new Size(bw, bh) };
                using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    gp.AddArc(0, 0, bh, bh, 90, 180); gp.AddArc(bw - bh, 0, bh, bh, 270, 180); gp.CloseFigure();
                    back.Region = new Region(gp);
                }
                back.Location = new Point(rtl ? pad : area.Width - pad - bw, (head - bh) / 2);
                name.Bounds = rtl ? new Rectangle(back.Right + pad, 0, area.Width - back.Right - pad * 2, head - 1) : new Rectangle(pad, 0, back.Left - pad * 2, head - 1);
                back.MouseEnter += delegate { back.BackColor = Color.White; };
                back.MouseLeave += delegate { back.BackColor = Color.FromArgb(236, 236, 239); };
                back.Click += delegate { try { d.Close(); } catch { done = true; } };
                bar.Controls.Add(name);
                bar.Controls.Add(back);
                veil.Controls.Add(bar);
            }
            if (mode == 2) { filter = new Outside { Form = d }; Application.AddMessageFilter(filter); host.Controls.Add(d); }
            else veil.Controls.Add(d);
            d.Show();
            d.BringToFront();
            // the page slides in from the side
            int slide = mode == 2 ? 0 : area.Width / 9;
            if (slide > 0) veil.Left = area.X + (rtl ? -slide : slide);
            if (mode != 2) { host.Controls.Add(veil); veil.BringToFront(); }
            for (int k = 4; k >= 0 && slide > 0; k--)
            {
                veil.Left = area.X + (rtl ? -1 : 1) * slide * k * k / 25;
                host.Update();
                System.Threading.Thread.Sleep(12);
            }
            veil.Left = area.X;
            open.Add(d);
            try { d.Select(); } catch { }
            while (!done && !d.IsDisposed && d.Visible && d.DialogResult == DialogResult.None && !host.IsDisposed && host.Visible)
            {
                Application.DoEvents();
                if (done || d.IsDisposed || !d.Visible || d.DialogResult != DialogResult.None || host.IsDisposed) break;
                WaitMessage();
            }
            open.Remove(d);
            var answer = d.DialogResult == DialogResult.None ? DialogResult.Cancel : d.DialogResult;
            try { if (!d.IsDisposed) d.Hide(); } catch { }
            if (filter != null) Application.RemoveMessageFilter(filter);
            var was = d.Bounds;
            try { if (!host.IsDisposed) { if (mode == 2) host.Controls.Remove(d); else host.Controls.Remove(veil); } } catch { }
            try { veil.Controls.Remove(d); veil.Dispose(); if (shot != null) shot.Dispose(); } catch { }
            try { if (!host.IsDisposed) { if (mode == 2) host.Invalidate(was, true); else host.Invalidate(true); host.Focus(); } } catch { }
            return answer;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { LongPaths(); } catch { }
            // the car workshop's work runs in a second copy of the program, without a window
            if (args.Length > 0 && args[0] == "--engine") { Czft.App.Start(args); return; }
            ManualVI.App.Start(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void LongPaths()
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        }
    }
}
