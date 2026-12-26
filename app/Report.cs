// Report.cs: one small text file that says how things stand on this computer, for whoever has a problem to send to
// whoever can solve it: the versions, the mods, the installed cars and what is wrong with them, and the ends of the logs. It is
// made only when asked for, holds no name of the user or the computer, and is sent by nobody but the user.
// Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ManualVI;

namespace CarsVI
{
    static class Report
    {
        const int Most = 40000; // characters of one log

        // A text file another program may have open, its beginning and its end when it is long.
        static string Text(string file)
        {
            try
            {
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (f.Length <= Most) using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd();
                    var head = new byte[Most / 4]; var tail = new byte[Most * 3 / 4];
                    int n = f.Read(head, 0, head.Length);
                    f.Seek(-tail.Length, SeekOrigin.End);
                    int m = f.Read(tail, 0, tail.Length);
                    return Encoding.UTF8.GetString(head, 0, n) + "\r\n   ... (" + f.Length + " bytes) ...\r\n" + Encoding.UTF8.GetString(tail, 0, m);
                }
            }
            catch (Exception e) { return "(" + e.GetType().Name + ")"; }
        }

        // The user's and the computer's names out of a text.
        internal static string Clean(string text)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var names = new List<KeyValuePair<string, string>>();
            if (home.Length > 3)
            {
                names.Add(new KeyValuePair<string, string>(home, "%USERPROFILE%"));
                names.Add(new KeyValuePair<string, string>(home.Replace('\\', '/'), "%USERPROFILE%"));
                names.Add(new KeyValuePair<string, string>(Path.GetFileName(home), "<user>"));
            }
            names.Add(new KeyValuePair<string, string>(Environment.UserName, "<user>"));
            names.Add(new KeyValuePair<string, string>(Environment.MachineName, "<pc>"));
            foreach (var n in names)
                if (n.Key.Length >= 2)
                    text = Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(n.Key) + @"(?![\p{L}\p{N}])", n.Value.Replace("$", "$$"), RegexOptions.IgnoreCase);
            return Regex.Replace(text, @"[\w.+-]+@[\w-]+\.[\w.]+", "<mail>");
        }

        static readonly Dictionary<string, string> Reasons = new Dictionary<string, string> {
            { "othermod", Czft.Two.T("مود سيارات ثاني ماخذ مكان السيارات المستقلة في اللعبة: وقّفه وشغّل اللعبة مرة ثانية", "Another car mod has taken the place of the new cars in the game: turn it off and start the game again") },
            { "path", Czft.Two.T("مسار مجلد اللانشر طويل أو فيه حروف غير إنجليزية: انقله لمسار قصير", "The runner folder's path is long or has non-English letters: move it to a short path") },
            { "nohook", Czft.Two.T("المود ما قدر يشتغل مع هاللعبة: نسخة ثانية أو مود متعارض", "The mod could not work with this game: another version or a clashing mod") } };

        // Why a new car did not come in the game's last run, from the mod's log ("" when nothing is known; what the program can mend
        // itself is looked for in the files, not here).
        public static string LastReason(IEnumerable<string> modsDirs)
        {
            string log = modsDirs.Select(m => Path.Combine(Path.GetDirectoryName(m), "logs", "carsvimod-cars.log")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (log == null) return "";
            string word = "";
            foreach (string line in Text(log).Split('\n'))
            {
                var m = Regex.Match(line, @"car list: (?:it cannot come: (\w+)|the game knows no model .*: (\w+)\s*$)");
                if (m.Success) word = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                else if (line.Contains("was asked to make it")) word = "";
            }
            string say;
            return Reasons.TryGetValue(word, out say) ? say : "";
        }

        static string Size(string f) { try { return new FileInfo(f).Length.ToString(); } catch { return "?"; } }

        public static string Make(string dataDir, string appVersion, string modVersion, string runner, List<string> modsDirs)
        {
            var s = new StringBuilder();
            Action<string> head = t => s.Append("\r\n===== ").Append(t).Append(" =====\r\n");
            s.AppendLine("CarsVIMod report  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            s.AppendLine("app " + appVersion + "   mod " + (string.IsNullOrEmpty(modVersion) ? "-" : modVersion) + "   windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " x64" : ""));
            s.AppendLine("runner folder: " + (string.IsNullOrEmpty(runner) ? "-" : runner));
            foreach (string exe in Runners.Programs(runner)) s.AppendLine("runner: " + Path.GetFileName(exe) + "  " + Size(exe) + "  " + File.GetLastWriteTime(exe).ToString("yyyy-MM-dd"));
            string why = "";
            try { why = LastReason(modsDirs); } catch { }
            s.AppendLine("last reason: " + (why == "" ? "-" : Czft.Two.S(why)));
            foreach (string mods in modsDirs)
            {
                head("mods: " + mods);
                try
                {
                    foreach (string f in Directory.GetFileSystemEntries(mods)) s.AppendLine((Directory.Exists(f) ? "[" + Path.GetFileName(f) + "]" : Path.GetFileName(f) + "  " + Size(f)));
                    var t = Czft.NewCars.Check(mods);
                    s.AppendLine("new cars: " + (t == null ? "ok" : "broken=" + string.Join(",", t.Broken.ToArray()) + " tables=" + (t.Tables ? "old" : "ok")));
                    string cars = Path.Combine(mods, "CarsVIMod", "cars");
                    if (Directory.Exists(cars))
                        foreach (string f in Directory.GetFiles(cars, "*", SearchOption.AllDirectories).Take(400))
                            s.AppendLine("  " + f.Substring(cars.Length + 1) + "  " + Size(f) + "  " + File.GetLastWriteTime(f).ToString("MM-dd HH:mm:ss"));
                    // another mod's own record of all the game's cars
                    string stream = Path.Combine(mods, "stream");
                    if (Directory.Exists(stream))
                        foreach (string f in Directory.GetFiles(stream, "lights_and_vehicleinfo*", SearchOption.AllDirectories)) s.AppendLine("OTHER CAR RECORD: " + f.Substring(mods.Length + 1) + "  " + Size(f) + "  " + File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm"));
                    string workshop = Path.Combine(stream, "vehicles");
                    if (Directory.Exists(workshop))
                        foreach (string d in Directory.GetDirectories(workshop).Take(60)) s.AppendLine("  other mod's car: " + Path.GetFileName(d));
                }
                catch (Exception e) { s.AppendLine("(" + e.Message + ")"); }
                string logs = Path.Combine(Path.GetDirectoryName(mods), "logs");
                foreach (string f in new[] { "carsvimod-cars.log", "carsvimod-crash.txt", "carsvimod-crash.prev.txt", "manual6-menu.txt", "manual6.log" })
                    if (File.Exists(Path.Combine(logs, f)))
                    {
                        head(f + "  " + File.GetLastWriteTime(Path.Combine(logs, f)).ToString("yyyy-MM-dd HH:mm"));
                        s.AppendLine(Text(Path.Combine(logs, f)));
                    }
                // what other mods wrote about a crash, and the streaming mods' own logs
                try
                {
                    var theirs = Directory.GetFiles(mods, "*crash*.txt").Concat(new[] { Path.Combine(mods, "ViceHook.log"), Path.Combine(Path.GetDirectoryName(mods), "vise.log"), Path.Combine(logs, "vise.log") });
                    foreach (string f in theirs.Where(File.Exists).Take(8))
                    {
                        head("another mod's " + Path.GetFileName(f) + "  " + File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm"));
                        s.AppendLine(Text(f));
                    }
                }
                catch (Exception e) { s.AppendLine("(" + e.Message + ")"); }
            }
            foreach (string f in new[] { "menu.ini", "gauge.ini", "install.log" })
                if (File.Exists(Path.Combine(dataDir, f))) { head(f); s.AppendLine(Text(Path.Combine(dataDir, f))); }
            try
            {
                // the last car made in the workshop
                string work = Path.Combine(Czft.App.DataPath, "work");
                string last = Directory.Exists(work) ? Directory.GetFiles(work, "build.log", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
                if (last != null) { head("build.log  " + File.GetLastWriteTime(last).ToString("yyyy-MM-dd HH:mm")); s.AppendLine(Text(last)); }
            }
            catch { }
            string dir = Path.Combine(dataDir, "reports");
            Directory.CreateDirectory(dir);
            foreach (string f in Directory.GetFiles(dir, "CarsVIMod-report-*.txt")) try { File.Delete(f); } catch { }
            string file = Path.Combine(dir, "CarsVIMod-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt");
            File.WriteAllText(file, Clean(s.ToString()), new UTF8Encoding(true));
            return file;
        }

        // The file on the clipboard, to be pasted in a chat, and its folder opened with it picked.
        public static void Hand(string file)
        {
            try { System.Windows.Forms.Clipboard.SetFileDropList(new StringCollection { file }); } catch { }
            Process.Start("explorer.exe", "/select,\"" + file + "\"");
        }
    }
}
