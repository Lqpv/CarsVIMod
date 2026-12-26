// The designers' page: guides for people who draw cars in 3D programs. They are PDF files of the showroom's repository
// (guide/index.json lists them), so the program stays light: one is downloaded only when it is asked for, checked against
// the list's SHA-256, and opened from where the user put it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ManualVI
{
    partial class App
    {
        class GuideFile { public string Title = "", Text = "", File = "", Sha = ""; public long Size; public int Pages; }
        class Guide { public GuideFile Ar, En; }

        readonly List<Guide> guides = new List<Guide>();
        int guideState;                     // 0 not read yet, 1 reading, 2 read, 3 could not be read
        string guideGetting, guideNote = "";
        bool guideBad;
        int guidePct;

        static string GuideStr(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; }

        static GuideFile GuideOf(Dictionary<string, object> d, string lang)
        {
            object v; var o = d.TryGetValue(lang, out v) ? v as Dictionary<string, object> : null; if (o == null) return null;
            var f = new GuideFile { Title = GuideStr(o, "title"), Text = GuideStr(o, "text"), File = GuideStr(o, "file"), Sha = GuideStr(o, "sha256").ToLowerInvariant() };
            long.TryParse(GuideStr(o, "size"), out f.Size); int.TryParse(GuideStr(o, "pages"), out f.Pages);
            // (nothing but a PDF beside the list, with its check sum, is offered)
            return f.Sha.Length == 64 && System.Text.RegularExpressions.Regex.IsMatch(f.File, @"^[A-Za-z0-9_-]{1,80}\.pdf$") ? f : null;
        }

        void GuidesLoad()
        {
            if (guideState != 0) return;
            guideState = 1;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var list = new List<Guide>(); bool ok = false; string tmp = Path.Combine(Path.GetTempPath(), "carsvimod-guides-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    Czft.App.ShowFetch("guide/index.json", tmp, null);
                    var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(tmp, Encoding.UTF8));
                    foreach (object o in (IEnumerable)root["guides"])
                    {
                        var d = o as Dictionary<string, object>; if (d == null) continue;
                        var one = new Guide { Ar = GuideOf(d, "ar"), En = GuideOf(d, "en") };
                        if ((one.Ar ?? one.En) != null && list.Count < 4) list.Add(one);
                    }
                    ok = true;
                }
                catch { }
                try { File.Delete(tmp); } catch { }
                GuideDone(() => { guides.Clear(); guides.AddRange(list); guideState = ok ? 2 : 3; });
            });
        }

        void GuideDone(Action act)
        {
            // (an answer can come before the window is up, and after it is gone)
            for (int i = 0; i < 100 && !IsHandleCreated && !IsDisposed; i++) Thread.Sleep(50);
            try { BeginInvoke(new Action(() => { act(); Invalidate(); })); } catch { }
        }

        void GuideGet(GuideFile f)
        {
            if (guideGetting != null) return;
            string to;
            using (var d = new SaveFileDialog { FileName = "CarsVIMod-" + f.File, Filter = "PDF|*.pdf", DefaultExt = "pdf", OverwritePrompt = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                to = d.FileName;
            }
            guideGetting = f.File; guidePct = 0; guideNote = ""; guideBad = false; Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null, tmp = Path.Combine(Path.GetTempPath(), "carsvimod-" + Guid.NewGuid().ToString("N") + ".pdf");
                try
                {
                    Czft.App.ShowFetch("guide/" + f.File, tmp, p => GuideDone(() => guidePct = p));
                    if (Czft.App.Sha256Of(tmp) != f.Sha) throw new InvalidDataException(LV("الملف وصل ناقص، جرّب مرة ثانية", "the file came incomplete, try again"));
                    File.Copy(tmp, to, true);
                }
                catch (Exception e) { err = e.Message; }
                try { File.Delete(tmp); } catch { }
                GuideDone(() =>
                {
                    guideGetting = null; guideBad = err != null;
                    guideNote = err != null ? LV("ما تحمّل: ", "Not downloaded: ") + err : LV("انحفظ في ", "Saved to ") + to;
                    if (err == null) try { System.Diagnostics.Process.Start(to); } catch { }
                });
            });
        }

        void GuideButton(Graphics g, string id, RectangleF r, string text, GuideFile f, bool lit)
        {
            if (f == null) return;
            Chip(g, id, r, guideGetting == f.File ? guidePct + "%" : text, lit, () => GuideGet(f));
        }

        void DrawGuides(Graphics g)
        {
            GuidesLoad();
            Txt(g, T("Tab9"), HF(28), Color.White, M(48, 78, 500, 40));
            Txt(g, LV("لمصممين السيارات في Blender وغيره: كيف ترسم سيارتك وتسمّي قطعها عشان تركب في اللعبة صح. حمّل اللي تحتاجه، ملفات PDF.",
                      "For people who draw cars in Blender and other 3D programs: how to draw a car and name its parts so it fits the game. Download what you need, as PDF."),
                F(13.5f, false), Theme.Muted, M(48, 122, 864, 44), 0, true);
            if (guideState < 2) { Txt(g, LV("أجيب القائمة...", "Fetching the list..."), F(14, false), Theme.Muted, M(48, 260, 864, 40), 1); return; }
            if (guideState == 3 || guides.Count == 0)
            {
                Txt(g, LV("ما قدرت أجيب الأدلة. تأكد من الإنترنت وجرّب مرة ثانية.", "The guides could not be fetched. Check your connection and try again."), F(14, false), Theme.Muted, M(48, 240, 864, 40), 1);
                Chip(g, "gdagain", M(405, 290, 150, 38), LV("جرّب مرة ثانية", "Try again"), true, () => { guideState = 0; Invalidate(); });
                return;
            }
            for (int i = 0; i < guides.Count; i++)
            {
                Guide d = guides[i]; GuideFile f = Rtl ? d.Ar ?? d.En : d.En ?? d.Ar; float y = 178 + i * 88;
                Sheet(g, M(48, y, 864, 80), 12);
                Txt(g, f.Title, F(16, true), Color.White, M(66, y + 9, 560, 26));
                Txt(g, f.Text, F(12.5f, false), Theme.Muted, M(66, y + 35, 570, 20));
                Txt(g, string.Format(LV("{0} · {1:0.0} ميجا", "{0} · {1:0.0} MB"), f.Pages == 1 ? LV("صفحة وحدة", "1 page") : f.Pages + (f.Pages < 11 ? LV(" صفحات", " pages") : LV(" صفحة", " pages")), f.Size / 1048576.0), F(11.5f, false), Theme.Muted, M(66, y + 55, 560, 18));
                GuideButton(g, "gdar" + i, M(652, y + 21, 118, 38), "PDF عربي", d.Ar, Rtl);
                GuideButton(g, "gden" + i, M(780, y + 21, 118, 38), "PDF English", d.En, !Rtl);
            }
            if (guideNote != "") Txt(g, guideNote, F(12.5f, false), guideBad ? Color.FromArgb(255, 180, 70) : Theme.Muted, M(48, 178 + guides.Count * 88 + 6, 864, 24), 0, false);
        }
    }
}
