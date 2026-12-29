// RimsPage.cs: the player's own rims, a page of the workshop: those of the installed cars' models and those added alone from a
// file of their own. Each is in the garage's list of rims, for every car (Rims.cs).
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Czft
{
    partial class App
    {
        const int RimCols = 5, RimRows = 2;
        const float RimW = 174, RimH = 200;
        readonly List<RimInfo> rimList = new List<RimInfo>();
        readonly Dictionary<string, Image> rimPics = new Dictionary<string, Image>();
        readonly Queue<string> rimFiles = new Queue<string>();
        readonly List<string> rimBad = new List<string>();
        int rimScroll, rimLack, rimGood; string rimNote = "";

        List<string> RimMods() { return IsBinDir(bin) ? Runners.ModsDirs(bin, "CarsVIMod.dll", false) : new List<string>(); }

        void LoadRims()
        {
            rimList.Clear(); foreach (var i in rimPics.Values) if (i != null) i.Dispose(); rimPics.Clear(); rimLack = 0;
            try
            {
                var mods = RimMods(); rimList.AddRange(mods.SelectMany(Rims.List).GroupBy(r => r.Name).Select(g => g.First()).OrderBy(r => r.Title ?? r.Name, StringComparer.CurrentCultureIgnoreCase));
                rimLack = Rims.Lacking(mods, DataDir).Count;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        Image RimPicture(RimInfo r)
        {
            Image i; if (rimPics.TryGetValue(r.Name, out i)) return i;
            try { using (var m = new MemoryStream(File.ReadAllBytes(Path.Combine(r.Dir, Rims.Picture)))) using (var b = new Bitmap(m)) i = new Bitmap(b); } catch { i = null; }
            return rimPics[r.Name] = i;
        }

        bool RimsClosed()
        {
            if (busy) return false;
            if (!IsBinDir(bin)) { Ask(Two.T("حدد مجلد اللعبة من تحت أول.", "Set the game folder below first.")); return false; }
            string missing = Missing(); if (missing != null) { Ask(missing); return false; }
            if (Runners.Running(bin)) { Ask(Two.T("اللعبة شغّالة: سكّرها أول.", "The game is running: close it first.")); return false; }
            return true;
        }

        void PickRims()
        {
            if (!RimsClosed()) return;
            using (var f = new OpenFileDialog { Multiselect = true, Filter = Two.S(Two.T("مودل جنط أو سيارة|*.glb;*.gltf;*.obj;*.yft;*.ydr|كل الملفات|*.*", "Rim or car model|*.glb;*.gltf;*.obj;*.yft;*.ydr|All files|*.*")), Title = Two.S(Two.T("اختر ملف الجنط (تقدر تختار أكثر من واحد)", "Pick the rim's file (more than one can be picked)")) })
                if (f.ShowDialog(this) == DialogResult.OK) AddRims(f.FileNames);
        }

        void AddRims(string[] files)
        {
            if (!RimsClosed()) return;
            rimFiles.Clear(); rimBad.Clear(); rimGood = 0; rimNote = ""; foreach (string f in files) rimFiles.Enqueue(f); NextRim();
        }

        void NextRim()
        {
            if (rimFiles.Count == 0)
            {
                LoadRims(); rimNote = rimGood == 0 ? "" : rimGood == 1 ? Two.T("انضاف الجنط، تلقاه في القراج: كفرات ‹ نمط الجنط ‹ جنوطي", "The rim is added. In the garage: Wheels › Rim Style › My Rims") : Two.T("انضافت الجنوط: ", "Rims added: ") + rimGood;
                if (rimBad.Count > 0) Ask(string.Join("\r\n\r\n", rimBad.ToArray())); Invalidate(); return;
            }
            string file = rimFiles.Dequeue();
            Run(new[] { "rim", bin, file, "--title", Path.GetFileNameWithoutExtension(file).Replace('_', ' ').Trim() }, r => { rimGood++; NextRim(); }, e => { rimBad.Add(Path.GetFileName(file) + ":\r\n" + e); NextRim(); });
        }

        // The rims of the cars that were installed before rims came with them.
        void CarsRims()
        {
            if (!RimsClosed()) return; rimNote = "";
            Run(new[] { "carrims", bin }, r =>
            {
                object v; Func<string, int> n = k => r != null && r.TryGetValue(k, out v) && v is System.Collections.IEnumerable ? ((System.Collections.IEnumerable)v).Cast<object>().Count() : 0;
                int none = n("none"); LoadRims(); rimNote = Two.T("انضافت جنوط سياراتك: ", "Your cars' rims are added: ") + n("made") + (none > 0 ? Two.T("  ·  بدون جنط مجسّم أو ملفها ناقص: ", "  ·  no modelled rim, or its file is missing: ") + none : ""); Invalidate();
            });
        }

        void TurnRim(RimInfo r)
        {
            if (!RimsClosed()) return;
            if (!File.Exists(r.Source)) { Ask(Two.T("ملف الجنط الأصلي مو في مكانه:\r\n", "The rim's original file is not in its place:\r\n") + r.Source); return; }
            var args = new List<string> { "rim", bin, r.Source, "--title", r.Title ?? r.Name, "--over", r.Name }; if (!r.Turn) args.Add("--turn");
            Run(args.ToArray(), x => { LoadRims(); rimNote = Two.T("انقلب وجه الجنط", "The rim's face is turned"); Invalidate(); });
        }

        void NameRim(RimInfo r)
        {
            if (busy) return;
            var f = new Form
            {
                Text = Two.S(Two.T("اسم الجنط", "The rim's name")), RightToLeft = Two.Ar ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = Two.Ar, Font = Theme.UiFont(10f, false),
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(14), BackColor = Color.FromArgb(23, 23, 25), ForeColor = Color.White
            };
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
            t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 8), Text = Two.S(Two.T("الاسم اللي يطلع لك في القراج، عربي أو إنجليزي.", "The name shown in the garage, in Arabic or English.")) });
            var box = new TextBox { Width = 420, Text = r.Title ?? r.Name, BackColor = Color.FromArgb(33, 33, 35), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, MaxLength = 28 };
            var ok = Btn(Two.T("تم", "OK")); ok.DialogResult = DialogResult.OK; t.Controls.Add(box); t.Controls.Add(ok); f.Controls.Add(t); f.AcceptButton = ok;
            if (CarsVI.Inside.Show(f, this, 0) != DialogResult.OK) return;
            string name = box.Text.Trim(); if (name == "" || name == r.Title) return;
            try { Rims.Rename(RimMods(), r.Name, name); rimNote = Two.T("تغيّر الاسم، ويطلع في اللعبة من التشغيل الجاي", "The name is changed. The game shows it from its next start"); } catch (Exception e) { Ask(e.Message); }
            LoadRims(); Invalidate();
        }

        void RemoveRim(RimInfo r)
        {
            if (!RimsClosed()) return; bool ofCar = !string.IsNullOrEmpty(r.Car);
            if (Ask(Two.T("ينحذف الجنط من القراج: ", "Removed from the garage: ") + (r.Title ?? r.Name) + (ofCar ? Two.T("\r\nسيارته ترجع على جنط اللعبة.", "\r\nIts car goes back to the game's rim.") : "") + Two.T("\r\nوأي سيارة لابسته ترجع على جنطها الأصلي.\r\n\r\nتكمل؟", "\r\nAny car wearing it goes back to its own rim.\r\n\r\nContinue?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Run(new[] { "unrim", bin, r.Name }, x => { LoadRims(); rimNote = Two.T("انحذف الجنط ", "Removed the rim ") + (r.Title ?? r.Name); Invalidate(); });
        }

        void ScrollRims(int by)
        {
            int rows = (rimList.Count + RimCols - 1) / RimCols; rimScroll = Math.Max(0, Math.Min(Math.Max(0, rows - RimRows), rimScroll + by)); Invalidate();
        }

        void DrawRims(Graphics g)
        {
            var card = M(24, 74, 952, 530); Fill(g, card, 16, A(240, 17, 17, 19)); Border(g, card, 16, A(34, 255, 255, 255));
            Txt(g, Two.T("جنوطي", "My rims"), F(22, true), Color.White, M(48, 86, 400, 32));
            Txt(g, Two.T("جنوط سياراتك وأي جنط تضيفه من ملف. تلقاها في القراج لكل السيارات، في قسم «جنوطي».", "Your cars' rims and any rim you add from a file. In the garage for every car, under \"My Rims\"."), F(13, false), A(175, 255, 255, 255), M(48, 116, 640, 24));
            var add = M(826, 92, 130, 38);
            if (busy) Fill(g, add, 10, A(255, 53, 53, 55)); else Grad(g, add, 10, Violet, Pink, 0f);
            Txt(g, Two.T("أضف جنط", "Add a rim"), F(14, true), busy ? A(180, 255, 255, 255) : Theme.OnAccent, add, 1); if (!busy) AddHot("rimadd", add, PickRims);
            if (rimLack > 0 && !busy) Chip(g, "rimcars", M(690, 92, 128, 38), Two.T("جنوط سياراتي  ", "My cars' rims  ") + rimLack, false, CarsRims);

            if (rimList.Count == 0)
            {
                Txt(g, Two.T("ما فيه جنوط مضافة", "No added rims"), F(20, true), A(220, 255, 255, 255), M(24, 290, 952, 34), 1);
                Txt(g, Two.T("اسحب ملف الجنط هنا، أو اضغط «أضف جنط». ينفع ملف جنط لحاله أو سيارة كاملة.", "Drop a rim's file here, or press \"Add a rim\". One rim alone or a whole car will do."), F(14, false), A(170, 255, 255, 255), M(24, 326, 952, 28), 1);
            }
            int rows = (rimList.Count + RimCols - 1) / RimCols; rimScroll = Math.Max(0, Math.Min(rimScroll, Math.Max(0, rows - RimRows)));
            for (int k = 0; k < RimCols * RimRows && rimScroll * RimCols + k < rimList.Count; k++)
            {
                RimInfo r = rimList[rimScroll * RimCols + k]; bool ofCar = !string.IsNullOrEmpty(r.Car);
                float x = 44 + k % RimCols * (RimW + 10.5f), y = 150 + k / RimCols * (RimH + 8);
                var c = M(x, y, RimW, RimH); Fill(g, c, 12, A(150, 28, 28, 30)); Border(g, c, 12, A(26, 255, 255, 255));
                Image pic = RimPicture(r); if (pic != null) g.DrawImage(pic, M(x + 25, y + 4, 124, 124));
                Txt(g, r.Title ?? r.Name, F(14, true), Color.White, M(x + 8, y + 126, RimW - 16, 22), 1);
                Txt(g, ofCar ? Two.T("جنط سيارتك", "From your car") : Two.T("مضاف لحاله", "Added alone"), F(11.5f, false), A(150, 255, 255, 255), M(x + 8, y + 146, RimW - 16, 18), 1);
                if (busy) continue;
                float w = ofCar ? 76 : 43, last = ofCar ? 76 : 60, bx = x + 8, by = y + 167; string id = r.Name;
                Chip(g, "rimname" + id, M(bx, by, w, 26), Two.T("الاسم", "Name"), false, () => NameRim(r)); bx += w + 6;
                if (!ofCar) { Chip(g, "rimturn" + id, M(bx, by, w, 26), Two.T("اقلبه", "Flip"), false, () => TurnRim(r)); bx += w + 6; }
                var d = M(bx, by, last, 26); Fill(g, d, 9, Hov("rimdel" + id) ? Color.FromArgb(196, 43, 28) : A(40, 244, 96, 96)); Border(g, d, 9, A(140, 244, 96, 96)); Txt(g, Two.T("احذف", "Remove"), F(12, true), Color.White, d, 1); AddHot("rimdel" + id, d, () => RemoveRim(r));
            }
            if (rows > RimRows)
            {
                float track = RimRows * (RimH + 8) - 8, thumb = track * RimRows / rows, top = 150 + (track - thumb) * rimScroll / (rows - RimRows);
                Fill(g, M(966, 150, 3, track), 1.5f, A(25, 255, 255, 255)); Fill(g, M(966, top, 3, thumb), 1.5f, A(120, 255, 255, 255));
            }
            if (busy)
            {
                Txt(g, status, F(13, true), Color.White, M(48, 568, 900, 24)); Fill(g, M(48, 594, 904, 4), 2, A(40, 255, 255, 255)); Grad(g, M(48, 594, Math.Max(4, 904 * Math.Max(0, percent) / 100f), 4), 2, Violet, Pink, 0f);
            }
            else Txt(g, rimNote, F(13, false), A(225, 255, 255, 255), M(44, 572, 912, 26), 1);
        }
    }
}
