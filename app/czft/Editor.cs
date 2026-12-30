// Editor.cs: the window's main page, laid out as an editor: the sections on one side, the car in the middle (turned,
// moved and brought nearer with the mouse), and what the chosen section sets on the other side.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Czft
{
    partial class App
    {
        // The sections, in the order the work goes.
        const int SecModel = 0, SecCar = 1, SecSize = 2, SecPlate = 3, SecHit = 4, SecTags = 5, SecLamps = 6, SecCheck = 7;
        static readonly string[] SecNames = { Two.T("الموتر", "Model"), Two.T("سيارة اللعبة", "Game car"), Two.T("المقاس والاتجاه", "Size and direction"), Two.T("لوحة الأرقام", "Number plate"), Two.T("التصادم", "Collision"), Two.T("أجزاء الموتر", "Model parts"), Two.T("الأنوار", "Lamps"), Two.T("الفحص", "Check") };
        int sec;
        bool moreOpen;                           // the optional sections (size, plate, collision, parts, lamps, check) are listed

        // The three columns (x from the right edge, as M() takes it).
        const float NavX = 12, NavW = 196, ViewX = 216, ViewW = 716, PropX = 940, PropW = 328, BodyY = 60, BodyH = 666;
        const float PX = PropX + 14, PW = PropW - 28;

        // The preview's paint, picked under the picture.
        static readonly Color[] Paints = { Color.FromArgb(206, 210, 218), Color.FromArgb(244, 244, 240), Color.FromArgb(29, 29, 31), Color.FromArgb(176, 38, 44),
            Color.FromArgb(34, 78, 160), Color.FromArgb(226, 120, 34), Color.FromArgb(52, 110, 74) };
        int paint;
        bool plain;                              // the preview without the model's pictures
        bool panning;                            // the right button moves the picture
        int plateSel = 1;                        // the plate the section works on: 0 front, 1 rear
        int plateAxis = -1;                      // the arrow of the plate the mouse holds: 0 across, 1 along, 2 up
        bool[] plateStick = { true, true };      // the plate keeps to the body's surface as it is moved
        PointF[] plateTips = new PointF[3];      // the arrows' ends in the window, as last drawn
        PointF[][] plateWaysOf = { new PointF[3], new PointF[3] };      // a metre of each of the car's axes at each plate, in the window

        void SetSec(int to)
        {
            if (to != SecModel && model == null) return;
            if (to > SecCar && scene == null) return;
            sec = to;
            if (sec > SecCar && sec != SecCheck) moreOpen = true;
            if (scene != null)
            {
                if (sec == SecHit && hitMode == 0 && scene.Hit.Count > 0) { hitMode = 1; scene.HitMode = 1; }
                scene.Show = sec == SecTags ? tagPick : null; scene.Lit = sec == SecLamps ? lit : null;
                if (sec == SecPlate) LookAtPlate();
                MarkNote();
                viewDirty = true; viewFine = true;
            }
            Invalidate();
        }

        void LookAtPlate()
        {
            if (scene == null) return;
            if (plateBase[plateSel] == null && plateBase[1 - plateSel] != null) plateSel = 1 - plateSel;
            scene.Yaw = plateSel == 0 ? 68 : -68; scene.Pitch = 10; scene.PanX = scene.PanY = 0;
            viewDirty = true; viewFine = true;
        }

        // A new picture of the car is in: its pictures, its paint, its plates; the camera stays the user's.
        void SceneReady(Scene was)
        {
            if (was != null) { scene.Zoom = was.Zoom; scene.PanX = was.PanX; scene.PanY = was.PanY; }
            scene.Paint = Paints[paint]; scene.Plain = plain;
            scene.Show = sec == SecTags ? tagPick : null; scene.Lit = sec == SecLamps ? lit : null;
            try
            {
                string dir = Path.Combine(work, "tex");
                if (Directory.Exists(dir))
                    foreach (string f in Directory.GetFiles(dir, "*.pic"))
                    {
                        int n;
                        if (!int.TryParse(Path.GetFileNameWithoutExtension(f), out n)) continue;
                        Skin k = Skin.Load(f);
                        if (k != null) scene.Skins[n] = k;
                    }
            }
            catch { }
            PutPlates();
        }

        double[] PlateNow(int e)
        {
            if (plateBase[e] == null) return null;
            return new[] { plateBase[e][0] + plateBy[e * 3] / 100.0, plateBase[e][1] + plateBy[e * 3 + 1] / 100.0, plateBase[e][2] + plateBy[e * 3 + 2] / 100.0 };
        }

        void PutPlates()
        {
            if (scene == null) return;
            scene.Plates[0] = PlateNow(0); scene.Plates[1] = PlateNow(1);
            viewDirty = true;
        }

        // The plate set on the body's surface at its place across and up: the first of the body met from outside.
        void StickPlate(int e)
        {
            if (scene == null || plateBase[e] == null || !plateStick[e]) return;
            double[] at = PlateNow(e);
            double from = e == 0 ? scene.Hi[1] + 3 : scene.Lo[1] - 3, way = e == 0 ? -1 : 1;
            double best = -1;
            // the plate's middle and four points around it: the nearest of them holds the plate off the body
            double[][] pts = { new[] { 0.0, 0 }, new[] { -0.11, 0 }, new[] { 0.11, 0 }, new[] { 0, -0.05 }, new[] { 0, 0.05 } };
            foreach (var p in pts)
            {
                double d = scene.BodyAt(new[] { at[0] + p[0], from, at[2] + p[1] }, new[] { 0, way, 0 });
                if (d > 0 && (best < 0 || d < best)) best = d;
            }
            if (best < 0) return;
            double y = from + way * best;
            plateBy[e * 3 + 1] = Math.Max(-150, Math.Min(150, (int)Math.Round((y - plateBase[e][1]) * 100)));
        }

        void PlateBy(int e, int axis, int cm)
        {
            if (scene == null || plateBase[e] == null || busy) return;
            if (axis == 1) plateStick[e] = false;
            plateBy[e * 3 + axis] = Math.Max(-150, Math.Min(150, plateBy[e * 3 + axis] + cm));
            if (axis != 1) StickPlate(e);
            lastFile = null; PutPlates(); viewFine = true;
            Say(Two.T("اللوحة تغيّر مكانها: اضغط «حوّل» وبتركب كذا", "The plate has moved: press Convert to install it so"));
            Invalidate();
        }

        // ---- The page ----------------------------------------------------------------------------------------------
        void DrawEditor(Graphics g)
        {
            DrawNav(g);
            DrawView(g);
            DrawProps(g);
        }

        void Card(Graphics g, RectangleF r)
        {
            Fill(g, r, 14, A(236, 17, 17, 19));
            Border(g, r, 14, A(30, 255, 255, 255));
        }

        string SecState(int i, out Color c)
        {
            c = A(150, 255, 255, 255);
            switch (i)
            {
                case SecModel: return model == null ? Two.T("اختر ملف", "pick a file") : Path.GetFileName(model);
                case SecCar: return selected >= 0 && selected < cars.Count ? (string)cars[selected]["name"] : "-";
                case SecSize: return scene == null ? "-" : sizePct + "%" + (flip ? Two.T(" · مقلوب", " · turned") : "") + (engineDrop != 0 ? Two.T(" · المكينة", " · engine") : "");
                case SecPlate: if (plateBy.Any(v => v != 0)) c = Amber; return scene == null ? "-" : plateBy.Any(v => v != 0) ? Two.T("معدّلة", "changed") : Two.T("مكانها الأصلي", "original place");
                case SecHit: if (hitBy.Any(v => v != 0)) c = Amber; return scene == null ? "-" : hitBy.Any(v => v != 0) ? Two.T("معدّل", "changed") : Two.T("محسوب", "auto");
                case SecTags: if (tagSaid.Count > 0) c = Amber; return scene == null ? "-" : tagSaid.Count > 0 ? Two.T("معدّلة", "changed") : pieceTags.Any(t => t != "") ? Two.T("تلقائي", "automatic") : Two.T("ما انعرفت", "not found");
                case SecLamps: if (lampAs.Count > 0) c = Amber; return scene == null ? "-" : lampGroups.Count == 0 ? Two.T("من الملف", "from the file") : lampAs.Count > 0 ? Two.T("معدّلة", "changed") : Two.T("تلقائي", "automatic");
                default: if (grade != "") c = LevelColour(grade); return grade == "good" ? Two.T("تمام", "all good") : grade == "warn" ? Two.T("فيه ملاحظات", "has notes") : grade == "bad" ? Two.T("فيه مشكلة", "has a problem") : "-";
            }
        }

        void DrawNav(Graphics g)
        {
            Card(g, M(NavX, BodyY, NavW, BodyH));
            bool ready = !busy && work != null && scene != null;

            // the two numbered steps: the model, the game's car
            for (int i = 0; i <= SecCar; i++)
            {
                var r = M(NavX + 8, BodyY + 10 + i * 50, NavW - 16, 44);
                string id = "sec" + i;
                bool on = sec == i, can = i == SecModel || model != null;
                if (on) Grad(g, r, 10, A(235, 98, 98, 104), A(235, 66, 66, 72), 0f);
                else if (can && Hov(id)) Fill(g, r, 10, A(28, 255, 255, 255));
                Color sc; string st = SecState(i, out sc);
                var n = new RectangleF(r.Right - 30, r.Y + 11, 22, 22);
                Fill(g, n, 11, on ? A(70, 0, 0, 0) : A(40, 255, 255, 255));
                Txt(g, (i + 1).ToString(), F(11.5f, true), can ? Color.White : A(110, 255, 255, 255), n, 1, false, true);
                Txt(g, SecNames[i], F(14, on), can ? Color.White : A(110, 255, 255, 255), new RectangleF(r.X + 8, r.Y + 3, r.Width - 44, 22));
                Txt(g, st, F(10.5f, false), on ? A(230, 255, 255, 255) : sc, new RectangleF(r.X + 8, r.Y + 22, r.Width - 44, 18), 0, false, true);
                int to = i;
                if (can) AddHot(id, r, () => SetSec(to));
            }

            // the third step: how it goes into the game, and the button that does it
            {
                var r = M(NavX + 8, 170, NavW - 16, 30);
                var n = new RectangleF(r.Right - 30, r.Y + 4, 22, 22);
                Fill(g, n, 11, A(40, 255, 255, 255));
                Txt(g, "3", F(11.5f, true), ready || busy ? Color.White : A(110, 255, 255, 255), n, 1, false, true);
                Txt(g, Two.T("ركّب", "Install"), F(14, false), ready || busy ? Color.White : A(110, 255, 255, 255), new RectangleF(r.X + 8, r.Y, r.Width - 44, 30));
            }
            NavSwitch(g, "install", 202, Two.T("ركّبها في اللعبة", "Install in the game"), install, () => { if (!busy) { install = !install; if (!install) asNew = false; UseCheck(); SaveSettings(); } });
            NavSwitch(g, "asnew", 232, Two.T("سيارة جديدة", "New car"), asNew, () => { if (!busy) { asNew = !asNew; if (asNew) install = true; UseCheck(); SaveSettings(); } });
            Txt(g, !install ? Two.T("تنحفظ ملفاتها بس", "Only saves its files") : asNew ? Two.T("ما تبدّل سيارة اللعبة", "Does not replace a game car") : archive ? Two.T("بدل سيارة اللعبة · داخل ملف اللعبة", "Replaces a car · in the game file") : Two.T("بدل سيارة اللعبة", "Replaces the game car"), F(10.5f, false), A(140, 255, 255, 255), M(NavX + 10, 262, NavW - 20, 18), 1);

            // a new car: the game cars its engine and its sound come from, chosen here before the build
            if (asNew)
            {
                string[] ids = { "newname", "motor", "sound" };
                string[] texts = { Two.T("الاسم: ", "Name: ") + (editOver != null ? editTitle : NewName()), Two.T("المكينة والعزم: ", "Engine: ") + (motorCar ?? Two.T("نفس السيارة", "same car")), Two.T("صوت المحرك: ", "Sound: ") + (soundCar ?? Two.T("نفس السيارة", "same car")) };
                Action[] acts = { PickName, () => PickCar(true), () => PickCar(false) };
                for (int i = 0; i < 3; i++)
                {
                    var rr = M(NavX + 8, 284 + i * 28, NavW - 16, 26);
                    Fill(g, rr, 8, A(Hov(ids[i]) ? 46 : 26, 255, 255, 255));
                    Txt(g, texts[i], F(11.5f, false), Color.White, M(NavX + 14, 284 + i * 28, NavW - 28, 26));
                    AddHot(ids[i], rr, acts[i]);
                }
            }
            float BtnY = asNew ? 374 : 286, BarY = BtnY + 54;
            var br = M(NavX + 8, BtnY, NavW - 16, 48);
            if (busy) Fill(g, br, 10, A(255, 60, 60, 62));
            else if (!ready) Fill(g, br, 10, A(60, 255, 255, 255));
            else using (var p = Round(br, 10)) using (var b = Theme.Sun(br, 0f, Hov("main"))) g.FillPath(b, p);
            string label = busy ? (percent >= 0 ? percent + "%" : Two.T("يشتغل...", "Working...")) : install ? Two.T("حوّل وركّب", "Convert & install") : Two.T("حوّل", "Convert");
            Txt(g, label, F(18, true), busy || !ready ? A(200, 255, 255, 255) : Theme.OnAccent, br, 1);
            if (ready) AddHot("main", br, Build);
            var track = M(NavX + 8, BarY, NavW - 16, 4);
            float tw = NavW - 16;
            if (busy)
            {
                Fill(g, track, 2, A(40, 255, 255, 255));
                if (percent >= 0) Grad(g, M(NavX + 8, BarY, Math.Max(4, tw * percent / 100f), 4), 2, Violet, Pink, 0f);
                else
                {
                    float seg = 60, pos = spin * (tw + seg) - seg, a = Math.Max(0, pos), bnd = Math.Min(tw, pos + seg);
                    if (bnd > a) Fill(g, M(NavX + 8 + a, BarY, bnd - a, 4), 2, Color.FromArgb(120, 200, 255));
                }
            }
            else if (lastFile != null)
            {
                var or = M(NavX + 8, BarY, NavW - 16, 22);
                Txt(g, Two.T("افتح مكان الملف", "Open file location"), F(11.5f, true), Hov("open") ? Color.White : Amber, or, 1);
                AddHot("open", or, () => { try { Process.Start("explorer.exe", "/select,\"" + lastFile + "\""); } catch { } });
            }

            // the check of the model, always in sight: it is read before the car is installed
            {
                var r = M(NavX + 8, BarY + 24, NavW - 16, 38); bool on = sec == SecCheck, can = scene != null; string id = "sec" + SecCheck; Color sc; string st = SecState(SecCheck, out sc);
                if (on) Grad(g, r, 10, A(235, 98, 98, 104), A(235, 66, 66, 72), 0f); else Fill(g, r, 10, A(can && Hov(id) ? 46 : 26, 255, 255, 255));
                Txt(g, SecNames[SecCheck], F(13, on), can ? Color.White : A(110, 255, 255, 255), new RectangleF(r.X + 34, r.Y + 1, r.Width - 44, 20));
                Txt(g, st, F(10.5f, false), can ? sc : A(110, 255, 255, 255), new RectangleF(r.X + 34, r.Y + 19, r.Width - 44, 17));
                if (can && grade != "") { Dot(g, new RectangleF(r.X + 14, r.Y + 14, 10, 10), LevelColour(grade)); AddHot(id, r, () => SetSec(SecCheck)); }
            }
            DrawMore(g, BarY + 68);
        }

        // The optional sections under one heading: shut, the heading tells what in them wants a look.
        void DrawMore(Graphics g, float y)
        {
            Fill(g, M(NavX + 14, y, NavW - 28, 1), 0, A(26, 255, 255, 255));
            y += 8;
            bool can = scene != null, inside = sec > SecCar && sec != SecCheck;
            var h = M(NavX + 8, y, NavW - 16, 44);
            if (!moreOpen && inside) Grad(g, h, 10, A(235, 98, 98, 104), A(235, 66, 66, 72), 0f);
            else if (can && Hov("more")) Fill(g, h, 10, A(28, 255, 255, 255));

            // what the sections say: how many were changed by hand
            int changed = 0;
            for (int i = SecPlate; i < SecCheck; i++) { Color c; SecState(i, out c); if (c == Amber) changed++; }
            if (can && (sizePct != 100 || flip || engineDrop != 0)) changed++;
            string sub = !can ? Two.T("بعد ما تختار السيارة", "after you pick the car") : changed > 0 ? Two.T("معدّل: ", "changed: ") + changed : Two.T("اختياري", "optional");
            Color subC = !can ? A(110, 255, 255, 255) : changed > 0 ? Amber : A(150, 255, 255, 255);

            // the mark: shut it points on, open it points down
            float ax = h.X + 16, ay = h.Y + 22;
            PointF[] mark = moreOpen ? new[] { new PointF(ax - 5, ay - 3), new PointF(ax + 5, ay - 3), new PointF(ax, ay + 4) }
                : new[] { new PointF(ax + 3, ay - 5), new PointF(ax + 3, ay + 5), new PointF(ax - 4, ay) };
            using (var b = new SolidBrush(can ? A(210, 255, 255, 255) : A(90, 255, 255, 255))) g.FillPolygon(b, mark);
            if (!moreOpen && changed > 0) Dot(g, new RectangleF(h.X + 30, h.Y + 18, 8, 8), subC);

            Txt(g, Two.T("تعديلات إضافية", "More adjustments"), F(13.5f, false), can ? Color.White : A(110, 255, 255, 255), new RectangleF(h.X + 44, h.Y + 3, h.Width - 52, 22));
            Txt(g, moreOpen ? Two.T("اختياري", "optional") : sub, F(10.5f, false), moreOpen ? A(150, 255, 255, 255) : !moreOpen && inside ? A(235, 255, 255, 255) : subC, new RectangleF(h.X + 44, h.Y + 22, h.Width - 52, 18));
            if (can) AddHot("more", h, () => { moreOpen = !moreOpen; Invalidate(); });
            if (!moreOpen || !can) return;

            y += 48;
            for (int i = SecSize; i < SecCheck; i++)
            {
                var r = M(NavX + 8, y, NavW - 16, 33);
                string id = "sec" + i;
                bool on = sec == i;
                if (on) Grad(g, r, 9, A(235, 98, 98, 104), A(235, 66, 66, 72), 0f);
                else if (Hov(id)) Fill(g, r, 9, A(28, 255, 255, 255));
                Color sc; string st = SecState(i, out sc);
                Txt(g, SecNames[i], F(12.5f, on), Color.White, new RectangleF(r.X + 8, r.Y + 1, r.Width - 22, 19));
                Txt(g, st, F(10, false), on ? A(230, 255, 255, 255) : sc, new RectangleF(r.X + 8, r.Y + 17, r.Width - 22, 15));
                int to = i;
                AddHot(id, r, () => SetSec(to));
                y += 34;
            }
        }

        void NavSwitch(Graphics g, string id, float y, string text, bool on, Action toggle)
        {
            var r = M(NavX + 8, y, NavW - 16, 28);
            var t = M(NavX + 12, y + 4, 38, 20);
            if (on) Grad(g, t, 10, Violet, Pink, 0f); else Fill(g, t, 10, A(60, 255, 255, 255));
            float kx = on ? t.X + 2 : t.Right - 18;
            using (var b = new SolidBrush(on ? Theme.OnAccent : Color.White)) g.FillEllipse(b, kx, t.Y + 2, 16, 16);
            Txt(g, text, F(13, false), Hov(id) ? Color.White : A(225, 255, 255, 255), M(NavX + 58, y, NavW - 70, 28));
            AddHot(id, r, toggle);
        }

        // ---- The picture -------------------------------------------------------------------------------------------
        void DrawView(Graphics g)
        {
            var card = M(ViewX, BodyY, ViewW, BodyH);
            Card(g, card);
            if (model == null) { viewRect = RectangleF.Empty; DrawHero(g, card); return; }
            var r = M(ViewX + 8, BodyY + 8, ViewW - 16, 552);
            viewRect = r;
            Fill(g, r, 10, Scene.Back);
            if (scene == null)
            {
                Txt(g, busy ? Two.T("أجهز المعاينة...", "Preparing the preview...") : Two.T("اختر سيارة من القائمة", "Pick a car from the list"), F(15, false), A(170, 255, 255, 255), r, 1);
                Txt(g, status, F(13, false), A(225, 255, 255, 255), M(ViewX + 8, 660, ViewW - 16, 24), 1);
                return;
            }
            r = viewRect = Real(r);
            Upright(g, () =>
            {
            int pw = Math.Max(16, (int)(r.Width * scale)), ph = Math.Max(16, (int)(r.Height * scale));
            if (view == null || viewDirty || view.Width != pw || view.Height != ph)
            {
                boxLines.Clear();
                Bitmap old = view;
                try { view = scene.Render(pw, ph, viewFine, sec == SecCar && sizeLevel != "good" ? boxLines : null); } catch { view = null; }
                if (old != null) old.Dispose();
                viewDirty = false;
            }
            var state = g.Save();
            using (var p = Round(r, 10)) g.SetClip(p);
            if (view != null) g.DrawImage(view, r);
            if (boxLines.Count > 0)
                using (var pen = new Pen(Color.FromArgb(230, LevelColour(sizeLevel)), 1.3f) { DashPattern = new[] { 5f, 4f } })
                    foreach (var l in boxLines)
                        g.DrawLine(pen, r.X + l[0].X / scale, r.Y + l[0].Y / scale, r.X + l[1].X / scale, r.Y + l[1].Y / scale);
            g.Restore(state);
            DrawGrips(g, r);
            DrawPlateTool(g, r);

            // over the picture: the model's name, and the paint
            Txt(g, Path.GetFileNameWithoutExtension(model), F(15, true), A(235, 255, 255, 255), new RectangleF(r.X + 14, r.Y + 10, r.Width - 28, 24), 0, false, true);
            if (boxLines.Count > 0 && selected >= 0)
                Txt(g, Two.T("الخط المنقط: حدود ", "Dotted line: bounds of ") + cars[selected]["name"], F(11, false), Color.FromArgb(230, LevelColour(sizeLevel)), new RectangleF(r.X + 14, r.Y + 34, 320, 20), 0);
            for (int i = 0; i < Paints.Length; i++)
            {
                var d = new RectangleF(Two.Ar ? r.X + 14 + i * 26 : r.Right - 34 - i * 26, r.Y + 12, 20, 20);
                int k = i;
                using (var b = new SolidBrush(Paints[i])) g.FillEllipse(b, d);
                using (var pen = new Pen(paint == i ? Color.White : A(90, 255, 255, 255), paint == i ? 2.2f : 1f)) g.DrawEllipse(pen, d);
                AddHot("paint" + i, d, () => { paint = k; scene.Paint = Paints[k]; viewDirty = true; viewFine = true; });
            }
            });

            // under it: where to look from, and what to show
            float y = BodyY + 568;
            string[] names = { Two.T("زاوية", "Angle"), Two.T("جنب", "Side"), Two.T("قدام", "Front"), Two.T("ورا", "Rear"), Two.T("فوق", "Top") };
            double[][] looks = { new[] { 45.0, 20 }, new[] { 0.0, 4 }, new[] { 90.0, 6 }, new[] { -90.0, 6 }, new[] { 0.0, 84 } };
            for (int i = 0; i < names.Length; i++)
            {
                double yaw = looks[i][0], pitch = looks[i][1];
                Chip(g, "look" + i, M(ViewX + 8 + i * 58, y, 54, 26), names[i], Looks(yaw, pitch), () => { Look(yaw, pitch); scene.PanX = scene.PanY = 0; });
            }
            Chip(g, "frame", M(ViewX + 302, y, 60, 26), Two.T("وسّط", "Centre"), false, ResetView);
            if (scene.Stock.Count > 0) Chip(g, "nomodel", M(ViewX + 376, y, 140, 26), whole ? Two.T("سيارة اللعبة", "Game car") : Two.T("الموتر", "Model"), whole, () =>
            {
                whole = !whole; scene.Whole = whole; viewDirty = true; viewFine = true;
                Say(whole ? Two.T("سيارة اللعبة نفسها، عشان تقارن مقاسها بالموتر", "The game's own car, to compare its size with the model") : "");
            });
            if (scene.Hit.Count > 0)
            {
                string[] hitNames = { Two.T("التصادم: مخفي", "Collision: hidden"), Two.T("التصادم: مع الموتر", "Collision: with car"), Two.T("التصادم: لحاله", "Collision: alone") };
                Chip(g, "hit", M(ViewX + 522, y, 124, 26), hitNames[hitMode], hitMode != 0, () =>
                {
                    hitMode = (hitMode + 1) % 3; scene.HitMode = hitMode; viewDirty = true; viewFine = true;
                    Say(hitMode == 0 ? "" : Two.T("الأخضر: اللي يوقف السيارات والجدران والشجر. الأزرق: الأبواب والكبوت والصدام", "Green: what stops cars, walls and trees. Blue: doors, bonnet and bumper"));
                });
            }
            Chip(g, "plain", M(ViewX + 652, y, 56, 26), Two.T("ألوان", "Plain"), plain, () => { plain = !plain; scene.Plain = plain; viewDirty = true; viewFine = true; });
            Txt(g, status, F(13, false), A(225, 255, 255, 255), M(ViewX + 8, y + 34, ViewW - 16, 24), 1);
            Txt(g, sec == SecPlate ? Two.T("اسحب اللوحة أو أسهمها · الأسهم في الكيبورد تحركها سنتي سنتي", "Drag the plate or its arrows · the keyboard arrows move it a centimetre at a time")
                : sec == SecHit ? Two.T("اسحب النقط الخضراء تكبّر التصادم أو تصغّره", "Drag the green dots to make the collision bigger or smaller")
                : sec == SecTags ? Two.T("الأخضر هو الجزء المختار · اضغط قطعة تنضاف له، واضغطها مرة ثانية ترجع للهيكل", "Green is the picked part · click a piece to add it, click it again to give it back to the body")
                : Two.T("الزر اليسار يلف · الزر اليمين يحرّك · العجلة تقرّب · ضغطتين توسّط", "Left button turns · right button moves · wheel zooms · double-click centres"), F(11, false), A(130, 255, 255, 255), M(ViewX + 8, y + 60, ViewW - 16, 20), 1);
        }

        void ResetView()
        {
            if (scene == null) return;
            scene.Zoom = 1; scene.PanX = scene.PanY = 0; viewDirty = true; viewFine = true;
            Invalidate();
        }

        // The chosen plate's arrows over the picture: across (red), along (green), up (blue).
        static readonly Color[] AxisColour = { Color.FromArgb(240, 84, 84), Color.FromArgb(90, 220, 120), Color.FromArgb(96, 150, 255) };
        void DrawPlateTool(Graphics g, RectangleF r)
        {
            plateDots[0] = plateDots[1] = PointF.Empty;
            for (int i = 0; i < 3; i++) plateTips[i] = PointF.Empty;
            if (sec != SecPlate || scene == null || scene.Last == null) return;
            var state = g.Save();
            using (var clip = Round(r, 10)) g.SetClip(clip);
            for (int e = 0; e < 2; e++)
            {
                double[] at = PlateNow(e);
                PointF a;
                if (at == null || !scene.Last.Project(at, out a)) continue;
                var dot = new PointF(r.X + a.X / scale, r.Y + a.Y / scale);
                plateDots[e] = dot;
                bool sel = e == plateSel, over = hover == "plate" + e;
                if (!sel) { plateDots[e] = PointF.Empty; continue; }        // the other plate is picked in the panel
                using (var halo = new SolidBrush(A(plateGrip == e || over ? 150 : 90, 255, 200, 60))) g.FillEllipse(halo, dot.X - 8, dot.Y - 8, 16, 16);
                using (var pen = new Pen(Color.White, 1.6f)) g.DrawEllipse(pen, dot.X - 8, dot.Y - 8, 16, 16);
                for (int ax = 0; ax < 3; ax++)
                {
                    PointF b;
                    var to = new[] { at[0] + (ax == 0 ? 1 : 0), at[1] + (ax == 1 ? 1 : 0), at[2] + (ax == 2 ? 1 : 0) };
                    PointF way = scene.Last.Project(to, out b) ? new PointF((b.X - a.X) / scale, (b.Y - a.Y) / scale) : PointF.Empty;
                    if (plateGrip < 0 && plateAxis < 0) plateWaysOf[e][ax] = way;
                    float len = (float)Math.Sqrt(way.X * way.X + way.Y * way.Y);
                    if (len < 12) continue;                               // the arrow points at the eye: nothing to hold
                    // 26 cm of arrow, towards the side of it that is easier to see
                    float k = 0.26f;
                    var tip = new PointF(dot.X + way.X * k, dot.Y + way.Y * k);
                    plateTips[ax] = tip;
                    bool hot = plateAxis == ax || hover == "pax" + ax;
                    using (var pen = new Pen(AxisColour[ax], hot ? 4f : 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, dot.X + way.X * 0.04f, dot.Y + way.Y * 0.04f, tip.X, tip.Y);
                    float ux = way.X / len, uy = way.Y / len, hs = hot ? 9 : 7;
                    using (var b2 = new SolidBrush(AxisColour[ax]))
                        g.FillPolygon(b2, new[] { new PointF(tip.X + ux * hs * 1.5f, tip.Y + uy * hs * 1.5f), new PointF(tip.X - uy * hs, tip.Y + ux * hs), new PointF(tip.X + uy * hs, tip.Y - ux * hs) });
                }
            }
            g.Restore(state);
        }

        int PlateAxisAt(Point p)
        {
            if (sec != SecPlate || scene == null) return -1;
            float x = p.X / scale, y = p.Y / scale;
            for (int ax = 0; ax < 3; ax++)
                if (plateTips[ax] != PointF.Empty && Math.Abs(plateTips[ax].X - x) <= 13 && Math.Abs(plateTips[ax].Y - y) <= 13) return ax;
            return -1;
        }

        int PlateAt(Point p)
        {
            if (sec != SecPlate || scene == null) return -1;
            float x = p.X / scale, y = p.Y / scale;
            for (int k = 0; k < 2; k++)
            {
                int e = k == 0 ? plateSel : 1 - plateSel;
                if (plateDots[e] != PointF.Empty && Math.Abs(plateDots[e].X - x) <= 16 && Math.Abs(plateDots[e].Y - y) <= 13) return e;
            }
            return -1;
        }

        // The plate goes with the mouse: across and up over the body's surface while it keeps to the body, else along
        // the two of the car's axes that lie flattest in the picture.
        void PlateDrag(float mx, float my)
        {
            PointF[] w = plateWays;
            int e = plateGrip, p = 0, q = 2;
            float det = w[p].X * w[q].Y - w[p].Y * w[q].X;
            bool stick = plateStick[e] && Math.Abs(det) >= 400;
            if (!stick)
            {
                int skip = 0;
                for (int ax = 1; ax < 3; ax++) if (w[ax].X * w[ax].X + w[ax].Y * w[ax].Y < w[skip].X * w[skip].X + w[skip].Y * w[skip].Y) skip = ax;
                p = skip == 0 ? 1 : 0; q = skip == 2 ? 1 : 2;
                det = w[p].X * w[q].Y - w[p].Y * w[q].X;
                if (Math.Abs(det) < 1) return;
            }
            double da = (mx * w[q].Y - my * w[q].X) / det, db = (w[p].X * my - w[p].Y * mx) / det;
            var to = (int[])plateFrom.Clone();
            to[e * 3 + p] = Math.Max(-150, Math.Min(150, plateFrom[e * 3 + p] + (int)Math.Round(da * 100)));
            to[e * 3 + q] = Math.Max(-150, Math.Min(150, plateFrom[e * 3 + q] + (int)Math.Round(db * 100)));
            if (stick) to[e * 3 + 1] = plateBy[e * 3 + 1];
            if (to.SequenceEqual(plateBy)) return;
            plateBy = to;
            if (stick) StickPlate(e);
            lastFile = null; PutPlates(); viewFine = false;
            Invalidate();
        }

        void PlateAxisDrag(float mx, float my)
        {
            PointF way = plateWays[plateAxis];
            float len = way.X * way.X + way.Y * way.Y;
            if (len < 1) return;
            int e = plateSel, at = e * 3 + plateAxis;
            int to = Math.Max(-150, Math.Min(150, plateFrom[at] + (int)Math.Round((mx * way.X + my * way.Y) / len * 100)));
            if (to == plateBy[at]) return;
            plateBy[at] = to;
            if (plateAxis == 1) plateStick[e] = false; else StickPlate(e);
            lastFile = null; PutPlates(); viewFine = false;
            Invalidate();
        }

        // ---- What the chosen section sets ----------------------------------------------------------------------------
        float py;                               // where the next row of the panel goes

        void Head(Graphics g, string title, string sub)
        {
            Txt(g, title, F(17, true), Color.White, M(PX, py, PW, 28));
            py += 30;
            if (sub != null) { Txt(g, sub, F(11.5f, false), A(150, 255, 255, 255), M(PX, py, PW, 36), 0, true); py += 42; }
            else py += 6;
        }

        void Note(Graphics g, string text, float h = 36)
        {
            Txt(g, text, F(11.5f, false), A(150, 255, 255, 255), M(PX, py, PW, h), 0, true);
            py += h + 6;
        }

        // A value with its steps: −big, −1, the value, +1, +big.
        void Stepper(Graphics g, string id, string label, string value, bool changed, int big, Action<int> by)
        {
            Txt(g, label, F(13, false), A(230, 255, 255, 255), M(PX, py, 104, 28));
            Chip(g, id + "a", M(PX + 108, py + 2, 34, 24), "−" + big, false, () => by(-big));
            Chip(g, id + "b", M(PX + 146, py + 2, 26, 24), "−", false, () => by(-1));
            Txt(g, value, F(12.5f, changed), changed ? Amber : A(210, 255, 255, 255), M(PX + 174, py, 58, 28), 1);
            Chip(g, id + "c", M(PX + 234, py + 2, 26, 24), "+", false, () => by(1));
            Chip(g, id + "d", M(PX + 264, py + 2, 34, 24), "+" + big, false, () => by(big));
            py += 34;
        }

        void PropSwitch(Graphics g, string id, string text, bool on, Action toggle)
        {
            var r = M(PX, py, PW, 28);
            var t = M(PX, py + 4, 38, 20);
            if (on) Grad(g, t, 10, Violet, Pink, 0f); else Fill(g, t, 10, A(60, 255, 255, 255));
            float kx = on ? t.X + 2 : t.Right - 18;
            using (var b = new SolidBrush(on ? Theme.OnAccent : Color.White)) g.FillEllipse(b, kx, t.Y + 2, 16, 16);
            Txt(g, text, F(13, false), Hov(id) ? Color.White : A(225, 255, 255, 255), M(PX + 48, py, PW - 48, 28));
            AddHot(id, r, toggle);
            py += 34;
        }

        void DrawProps(Graphics g)
        {
            Card(g, M(PropX, BodyY, PropW, BodyH));
            py = BodyY + 14;
            switch (sec)
            {
                case SecModel: PropModel(g); break;
                case SecCar: PropCar(g); break;
                case SecSize: PropSize(g); break;
                case SecPlate: PropPlate(g); break;
                case SecHit: PropHit(g); break;
                case SecTags: PropTags(g); break;
                case SecLamps: PropLamps(g); break;
                default: PropCheck(g); break;
            }
        }

        void PropModel(Graphics g)
        {
            Head(g, Two.T("الموتر", "Model"), Two.T("الملف اللي بيتحوّل إلى سيارة في اللعبة", "The file that becomes a car in the game"));
            var r = M(PX, py, PW, 74);
            bool hot = Hov("model");
            Fill(g, r, 12, hot ? A(235, 33, 33, 35) : A(215, 23, 23, 25));
            Border(g, r, 12, model == null ? A(hot ? 150 : 90, 255, 255, 255) : A(hot ? 60 : 28, 255, 255, 255), 1.2f, model == null);
            if (model == null)
            {
                Txt(g, Two.T("اسحب الملف هنا، أو اضغط وتختاره", "Drag the file here, or click to pick"), F(14, true), Color.White, new RectangleF(r.X + 8, r.Y + 12, r.Width - 16, 26), 1);
                Txt(g, "glb  ·  gltf  ·  obj  ·  yft  ·  dlc.rpf", F(12, false), A(160, 255, 255, 255), new RectangleF(r.X + 8, r.Y + 40, r.Width - 16, 22), 1, false, true);
            }
            else
            {
                Txt(g, Path.GetFileName(model), F(14, true), Color.White, new RectangleF(r.X + 12, r.Y + 12, r.Width - 24, 26), 0, false, true);
                Txt(g, hot ? Two.T("اضغط أو اسحب ملف ثاني عشان تغيّره", "Click, or drag in another file") : Two.T("اضغط عشان تغيّر الملف", "Click to change the file"), F(12, false), A(170, 255, 255, 255), new RectangleF(r.X + 12, r.Y + 40, r.Width - 24, 22));
            }
            AddHot("model", r, () => { if (!busy) PickModel(); });
            py += 86;
            if (model == null) return;
            if (measures != "")
                foreach (string part in measures.Split(new[] { "  ·  " }, StringSplitOptions.RemoveEmptyEntries))
                {
                    Dot(g, M(PX + 2, py + 8, 7, 7), Amber);
                    Txt(g, part, F(13, false), A(225, 255, 255, 255), M(PX + 18, py, PW - 18, 24));
                    py += 26;
                }
            if (editOver != null) { py += 6; Note(g, Two.T("تعدّل على سيارة مركّبة: ", "Editing an installed car: ") + editTitle + Two.T(". غيّر اللي تبي واضغط «حوّل وركّب» وتتركّب مكانها.", ". Change what you like and press Convert & install to put it in the same place.")); }
            py += 8;
            Chip(g, "tocar", M(PX, py, PW, 30), Two.T("التالي: اختر سيارة اللعبة", "Next: pick the game car"), false, () => SetSec(SecCar));
        }

        const int CarRows = 21;
        void PropCar(Graphics g)
        {
            Head(g, Two.T("سيارة اللعبة", "Game car"), null);
            Txt(g, find == "" ? Two.T("الأخضر أنسب للمقاس  ·  اكتب للبحث", "Green suits the size best  ·  type to search") : Two.T("بحث: ", "Search: ") + find + Two.T("   (Esc يمسح)", "   (Esc clears)"), F(11.5f, false), find == "" ? A(150, 255, 255, 255) : Amber, M(PX, py - 6, PW, 20));
            py += 20;
            if (cars.Count == 0) { Txt(g, busy ? Two.T("أقيس الموتر...", "Measuring the model...") : "-", F(13, false), A(150, 255, 255, 255), M(PX, py + 40, PW, 30), 1); return; }
            List<int> shown = Listed();
            if (shown.Count == 0) { Txt(g, Two.T("ما في سيارة بهالاسم", "No car by that name"), F(13, false), A(150, 255, 255, 255), M(PX, py + 40, PW, 30), 1); return; }
            scroll = Math.Max(0, Math.Min(scroll, shown.Count - CarRows));
            float top = py;
            for (int i = 0; i < CarRows && scroll + i < shown.Count; i++)
            {
                int k = shown[scroll + i];
                var c = cars[k];
                var r = M(PX - 6, top + i * RowH, PW + 6, RowH - 2);
                string id = "car" + k;
                if (k == selected) Grad(g, r, 8, A(225, 98, 98, 104), A(225, 66, 66, 72), 0f);
                else if (Hov(id)) Fill(g, r, 8, A(30, 255, 255, 255));
                string level = c.ContainsKey("level") ? (string)c["level"] : "good", why = c.ContainsKey("why") ? (string)c["why"] : "";
                var dot = M(PX + 2, r.Y + (r.Height - 9) / 2, 9, 9);
                if (k == selected) Dot(g, new RectangleF(dot.X - 2, dot.Y - 2, 13, 13), A(210, 19, 19, 21));
                Dot(g, dot, LevelColour(level));
                Txt(g, (string)c["name"], F(13.5f, k == selected), Color.White, M(PX + 18, r.Y, 124, r.Height), 0, false, true);
                string info = level == "good" ? Two.T("تناسب", "fits") : level == "warn" ? why : Two.T("ما تناسب: ", "does not fit: ") + why;
                Txt(g, info, F(11.5f, false), k == selected ? Color.White : level == "good" ? A(200, 90, 220, 120) : level == "warn" ? A(215, 255, 190, 70) : A(215, 244, 96, 96), M(PX + 144, r.Y, PW - 150, r.Height), 2);
                int pick = k;
                AddHot(id, r, () => { if (!busy && pick != selected) { selected = pick; engineDrop = 0; plateBy = new int[6]; plateStick = new[] { true, true }; hitBy = new int[4]; Prep(); } });
            }
            if (shown.Count > CarRows)
            {
                float track = CarRows * RowH, thumb = track * CarRows / shown.Count, tt = top + (track - thumb) * scroll / (shown.Count - CarRows);
                Fill(g, M(PX + PW + 4, top, 3, track), 1.5f, A(25, 255, 255, 255));
                Fill(g, M(PX + PW + 4, tt, 3, thumb), 1.5f, A(120, 255, 255, 255));
            }
        }

        void PropSize(Graphics g)
        {
            Head(g, Two.T("المقاس والاتجاه", "Size and direction"), Two.T("بعض الموديلات مرسومة أكبر أو أصغر من السيارة الحقيقية. سيارة اللعبة تبقى على مقاسها والموتر هو اللي يتغيّر.", "Some models are drawn too big or too small. Only the model changes, never the game car."));
            Stepper(g, "size", Two.T("حجم الموتر", "Model size"), sizePct + "%", sizePct != 100, 10, by => SizeBy(Math.Abs(by) == 1 ? by * 2 : by));
            if (sizePct != 100) { Chip(g, "sizereset", M(PX, py, 110, 24), Two.T("رجّع الحجم", "Reset the size"), false, () => SizeBy(100 - sizePct)); py += 32; }
            py += 8;
            Txt(g, Two.T("جودة الموتر", "Model quality"), F(13, false), A(230, 255, 255, 255), M(PX, py, 104, 28));
            {
                int[] levels = { 100, 60, 35 }; string[] names = { Two.T("كاملة", "Full"), Two.T("متوسطة", "Medium"), Two.T("خفيفة", "Light") };
                for (int i = 0; i < 3; i++)
                {
                    int lv = levels[i];
                    Chip(g, "detail" + lv, M(PX + 108 + i * 66, py + 2, 62, 24), names[i], detail == lv, () => { if (!busy && detail != lv) { detail = lv; if (work != null && selected >= 0) Prep(); } });
                }
                py += 32;
            }
            Note(g, Two.T("الكاملة تحفظ تفاصيل الموتر قد ما تشيل سيارة اللعبة. خففها إذا اللعبة ثقلت أو الموتر ثقيل جداً.", "Full keeps all the detail the game car can hold. Go lighter if the game slows down."), 40);
            py += 4;
            PropSwitch(g, "flip", Two.T("اقلب الأمام والخلف", "Swap front and rear"), flip, () => { if (!busy) { flip = !flip; if (work != null && selected >= 0) Prep(); } });
            Note(g, Two.T("إذا طلع الموتر ووجهه لورا في المعاينة.", "If the model faces backwards in the preview."), 20);
            if (scene != null && scene.Bay != null && !(install && asNew))
            {
                py += 8;
                Stepper(g, "eng", Two.T("ارتفاع المكينة", "Engine height"), engineDrop == 0 ? Two.T("محسوب", "auto") : (engineDrop > 0 ? "−" : "+") + Math.Abs(engineDrop) + Two.T(" سم", " cm"), engineDrop != 0, 5, by => EngineBy(-by));
                Note(g, Two.T("مكينة سيارة اللعبة تنزل لحالها تحت كبوت الموتر. نزّلها أكثر إذا بان منها شي فوق الكبوت.", "The game car's engine is lowered by itself under the model's bonnet. Lower it more if it shows above."), 40);
            }
        }

        void PropPlate(Graphics g)
        {
            Head(g, Two.T("لوحة الأرقام", "Number plate"), Two.T("اللعبة تعلّق لوحتها هنا. حطها مكان لوحة الموتر.", "The game hangs its plate here. Put it where the model's plate is."));
            Chip(g, "plsel1", M(PX, py, PW / 2 - 4, 30), Two.T("اللوحة الخلفية", "Rear plate"), plateSel == 1, () => { plateSel = 1; LookAtPlate(); });
            Chip(g, "plsel0", M(PX + PW / 2 + 4, py, PW / 2 - 4, 30), Two.T("اللوحة الأمامية", "Front plate"), plateSel == 0, () => { plateSel = 0; LookAtPlate(); });
            py += 44;
            int e = plateSel;
            if (plateBase[e] == null) { Note(g, Two.T("سيارة اللعبة هذي ما لها لوحة هنا.", "This game car has no plate here.")); return; }
            string[] labels = { Two.T("يمين / يسار", "Left / right"), Two.T("قدام / ورا", "Front / rear"), Two.T("فوق / تحت", "Up / down") };
            for (int ax = 0; ax < 3; ax++)
            {
                int a = ax, v = plateBy[e * 3 + ax];
                var d = M(PX + 96, py + 10, 8, 8);
                Dot(g, d, AxisColour[ax]);
                Stepper(g, "pl" + ax, labels[ax], v == 0 ? "0" : (v > 0 ? "+" : "−") + Math.Abs(v) + Two.T(" سم", " cm"), v != 0, 5, by => PlateBy(e, a, by));
            }
            py += 6;
            PropSwitch(g, "plstick", Two.T("تلصق على جسم الموتر", "Stick to the body"), plateStick[e], () =>
            {
                plateStick[e] = !plateStick[e];
                if (plateStick[e]) { StickPlate(e); lastFile = null; PutPlates(); viewFine = true; }
            });
            Note(g, Two.T("وهي مفعّلة: حرّكها يمين ويسار وفوق وتحت، وهي تجلس على سطح الموتر لحالها. طفّها إذا تبي تقدّمها أو تأخّرها بنفسك.", "When on: move it left, right, up and down, and it stays on the model's surface. Turn it off to move it forward or back yourself."), 54);
            if (Enumerable.Range(0, 3).Any(ax => plateBy[e * 3 + ax] != 0))
                Chip(g, "platereset", M(PX, py, 130, 26), Two.T("رجّع مكانها الأصلي", "Reset its place"), false, () =>
                {
                    for (int ax = 0; ax < 3; ax++) plateBy[e * 3 + ax] = 0;
                    plateStick[e] = true; lastFile = null; PutPlates(); viewFine = true;
                });
        }

        // Which pieces of the model are its doors, bonnet and boot lid: told by the engine from their shape and
        // place, and put right here by clicking pieces in the picture.
        static readonly string[] TagKeys = { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r", "bonnet", "boot", "steeringwheel", "seat_base_lf", "seat_base_rf", "shifter_head" };
        static readonly string[] TagNames = { Two.T("باب السواق", "Driver door"), Two.T("باب الراكب", "Passenger door"), Two.T("خلفي يسار", "Rear left"), Two.T("خلفي يمين", "Rear right"), Two.T("الكبوت", "Bonnet"), Two.T("الشنطة", "Boot"), Two.T("الدركسون", "Steering"), Two.T("كرسي السواق", "Driver seat"), Two.T("كرسي الراكب", "Front passenger"), Two.T("القير", "Shifter") };
        void PropTags(Graphics g)
        {
            Head(g, Two.T("أجزاء الموتر", "Model parts"), Two.T("عشان الباب يفتح والكبوت والشنطة يتحركون صح، لازم كل قطعة تتبع جزءها. البرنامج يعرفها من شكلها ومكانها، وتصححها أنت بالضغط.", "For doors, bonnet and boot to move, every piece needs its part. Found by itself; click to correct."));
            if (scene == null) return;
            for (int i = 0; i < TagKeys.Length; i++)
            {
                string key = TagKeys[i];
                int n = pieceTags.Count(t => t == key);
                Chip(g, "tag" + i, M(PX + (i % 2) * (PW / 2), py + (i / 2) * 34, PW / 2 - 4, 28), TagNames[i] + " · " + n, tagPick == key, () => { tagPick = key; scene.Show = key; viewDirty = true; viewFine = true; });
            }
            py += ((TagKeys.Length + 1) / 2) * 34 + 10;
            Note(g, Two.T("الدركسون والكرسيين الأماميين والقير: إذا انعرفوا، تبديلهم من القراج يشيل حق الموديل ويحط حق اللعبة مكانه، والدركسون يلف مع اللفة.", "Steering wheel, front seats and shifter: when found, changing them in the garage swaps the model's for the game's, and the wheel turns as you steer."), 54);
            Note(g, Two.T("اختر الجزء فوق فيتلون أخضر في المعاينة. اضغط أي قطعة تنضاف له، واضغط قطعة خضراء ترجع للهيكل. الزجاج ما ينضغط؛ يتبع بابه تلقائي.", "Pick a part above and it turns green. Click a piece to add it, or a green one to give it back to the body. Glass is not clicked; it follows its door."), 62);
            if (tagDirty) { Chip(g, "tagapply", M(PX, py, 130, 28), Two.T("طبّق التعديل", "Apply"), true, () => { if (!busy) { SaveTags(); Prep(); } }); }
            if (tagSaid.Count > 0) Chip(g, "tagreset", M(PX + 138, py, 130, 28), Two.T("رجّع التلقائي", "Back to automatic"), false, () => { if (!busy) { tagSaid.Clear(); SaveTags(); Prep(); } });
            py += 36;
        }

        // What lamp each group of the model's lamp pieces is: told by the engine from its place and colour, or
        // set here by the user.
        void PropLamps(Graphics g)
        {
            Head(g, Two.T("الأنوار", "Lamps"), Two.T("البرنامج يعرف كل لمبة من مكانها ولونها. إذا لمبة تنور غلط أو ما تنور، اختر نوعها هنا.", "The app tells each lamp by its place and colour. If one lights wrongly or not at all, pick its kind here."));
            if (scene == null) return;
            {
                // the lamps switched on in the picture, as the game will light them
                string[] lk = { "head", "stop", "rev", "ind" }, ln = { Two.T("أمامي", "Head"), Two.T("بريك", "Brake"), Two.T("ريوس", "Reverse"), Two.T("إشارة", "Signal") };
                Txt(g, Two.T("شغّل في المعاينة", "Light up in the preview"), F(11.5f, false), A(170, 255, 255, 255), M(PX, py, PW, 20)); py += 22;
                float lw = PW / 5f;
                for (int i = 0; i < 4; i++)
                {
                    string k = lk[i];
                    Chip(g, "lit" + i, M(PX + i * lw, py, lw - 3, 26), ln[i], lit.Contains(k), () => { if (!lit.Remove(k)) lit.Add(k); scene.Lit = lit; viewDirty = true; viewFine = true; });
                }
                Chip(g, "litall", M(PX + 4 * lw, py, lw - 3, 26), lit.Count == 4 ? Two.T("طفّ", "Off") : Two.T("الكل", "All"), lit.Count == 4, () =>
                {
                    if (lit.Count == 4) lit.Clear(); else foreach (string k in lk) lit.Add(k);
                    scene.Lit = lit; viewDirty = true; viewFine = true;
                });
                py += 38;
            }
            if (lampGroups.Count == 0) { Note(g, Two.T("هذا الموتر يقول بنفسه وش كل لمبة (ملف من GTA V)، أو ما فيه قطع أنوار معروفة.", "This model tells what each lamp is by itself (a GTA V file), or has no known lamp pieces."), 40); return; }
            string[] kinds = { "", "head", "stop", "rev", "ind", "none" }, names = { Two.T("تلقائي", "automatic"), Two.T("أمامي", "Head"), Two.T("بريك", "Brake"), Two.T("ريوس", "Reverse"), Two.T("إشارة", "Signal"), Two.T("بدون", "None") };
            var autoName = new Dictionary<string, string> { { "head", Two.T("أمامي", "Head") }, { "stop", Two.T("بريك", "Brake") }, { "rev", Two.T("ريوس", "Reverse") }, { "ind", Two.T("إشارة", "Signal") }, { "none", Two.T("بدون", "None") } };
            int shown = 0;
            foreach (var grp in lampGroups.OrderByDescending(x => Convert.ToInt32(x["tris"])))
            {
                if (py > BodyY + BodyH - 70) { Note(g, Two.T("وباقي ", "Another ") + (lampGroups.Count - shown) + Two.T(" مجموعات أصغر تبقى تلقائي.", " smaller groups stay automatic.")); break; }
                shown++;
                string key = (string)grp["key"], end = (string)grp["end"], auto = (string)grp["auto"];
                string where = end == "f" ? Two.T("قدام", "Front") : end == "r" ? Two.T("ورا", "Rear") : end == "fl" ? Two.T("قدام تحت (الصدام)", "front, low (bumper)") : end == "rl" ? Two.T("ورا تحت (الصدام)", "rear, low (bumper)") : end == "rc" ? Two.T("ورا تحت الزجاج الأحمر", "rear, behind red glass") : end == "rm" ? Two.T("ورا فوق بالنص (البريك الثالث)", "rear, top centre (third brake)") : Two.T("على الجنب", "on the side");
                Txt(g, (string)grp["material"] + " · " + where, F(12.5f, false), A(230, 255, 255, 255), M(PX, py, PW - 70, 22));
                Txt(g, autoName.ContainsKey(auto) ? Two.T("تلقائي: ", "automatic: ") + autoName[auto] : "", F(10.5f, false), A(130, 255, 255, 255), M(PX + PW - 110, py + 2, 110, 20));
                py += 22;
                string now; if (!lampAs.TryGetValue(key, out now)) now = "";
                float w = PW / 6f;
                for (int i = 0; i < 6; i++)
                {
                    string k = kinds[i];
                    Chip(g, "lamp" + shown + "_" + i, M(PX + i * w, py, w - 3, 22), names[i], now == k, () =>
                    {
                        if (busy) return;
                        if (k == "") lampAs.Remove(key); else lampAs[key] = k;
                        if (work != null && selected >= 0) Prep();
                    });
                }
                py += 30;
            }
        }

        void PropHit(Graphics g)
        {
            Head(g, Two.T("التصادم", "Collision"), Two.T("الشكل اللي تصدم فيه السيارة الجدران والسيارات. الأخضر جسم السيارة، والأزرق الأبواب والكبوت والصدام.", "The shape the car hits walls and cars with. Green is the body, blue the doors, bonnet and bumper."));
            string[] modes = { Two.T("مخفي", "Hidden"), Two.T("مع الموتر", "With car"), Two.T("لحاله", "Alone") };
            for (int i = 0; i < 3; i++)
            {
                int m = i;
                Chip(g, "hitm" + i, M(PX + i * (PW / 3), py, PW / 3 - 4, 28), modes[i], hitMode == i, () => { hitMode = m; scene.HitMode = m; viewDirty = true; viewFine = true; });
            }
            py += 42;
            double[] hlo, hhi;
            if (!scene.HitBox(out hlo, out hhi)) { Note(g, Two.T("سيارة اللعبة هذي تصادم جسمها ما ينفصل عن باقي قطعها، فما يتعدّل مقاسه من هنا.", "This game car's body collision cannot be told from its other parts, so its size cannot be changed here.")); return; }
            for (int i = 0; i < 4; i++)
            {
                int k = i, v = hitBy[i];
                Stepper(g, "hb" + i, GripNames[i], v == 0 ? Two.T("محسوب", "auto") : (v > 0 ? "+" : "−") + Math.Abs(v) + Two.T(" سم", " cm"), v != 0, 5, by =>
                {
                    hitBy[k] = Math.Max(-60, Math.Min(60, hitBy[k] + by));
                    HitRun();
                });
            }
            py += 6;
            if (hitBy.Any(v => v != 0)) { Chip(g, "hitreset", M(PX, py, 130, 26), Two.T("رجّع المحسوب", "Back to computed"), false, () => { hitBy = new int[4]; HitRun(); }); py += 34; }
            Note(g, Two.T("أو اسحب النقط الخضراء في الصورة. إذا السيارة تدخل في الجدار قبل ما تصدم كبّر، وإذا تصدم قبل ما توصله صغّر.", "Or drag the green dots in the picture. If the car goes into a wall before it hits, make it bigger; if it hits too early, smaller."), 54);
        }

        static readonly Dictionary<string, string> FixNames = new Dictionary<string, string> { { "lamp", Two.T("هذي لمبة", "It is a lamp") }, { "glass", Two.T("هذا زجاج", "It is glass") }, { "out", Two.T("شيلها", "Remove") }, { "hard", Two.T("قطعة عادية", "Plain part") }, { "body", Two.T("مع الهيكل", "To the body") },
            { "flip", Two.T("اقلب الموتر", "Turn round") }, { "lamps", Two.T("افتح الأنوار", "Open Lamps") }, { "tags", Two.T("افتح أجزاء الموتر", "Open Parts") }, { "plate", Two.T("حرّك اللوحة", "Move the plate") }, { "size", Two.T("عدّل الحجم", "Fix the size") } };

        // A note is pressed: its pieces are marked, and the picture turns to where they are seen.
        void PickNote(int i)
        {
            notePick = notePick == i ? -1 : i; MarkNote();
            if (scene != null && notePick >= 0)
            {
                double[] look = notes[i].ContainsKey("look") ? Nums(notes[i]["look"]) : new double[0]; int[] of = Pieces(notes[i]);
                if (look.Length != 2 && of.Length > 0 && scene.Marks != null)
                {
                    // (from the side the pieces are on)
                    double x = 0, y = 0, z = 0; int n = 0; foreach (int k in of) { int at = scene.ModelFrom + k; if (at < 0 || at >= scene.Solids.Count) continue; double[] P = scene.Solids[at].P; for (int v = 0; v + 2 < P.Length; v += 3) { x += P[v]; y += P[v + 1]; z += P[v + 2]; n++; } }
                    if (n > 0) look = new[] { Math.Atan2(y / n - (scene.Lo[1] + scene.Hi[1]) / 2, Math.Abs(x / n) < 0.15 ? 0.6 : 3 * x / n) * 180 / Math.PI, z / n > scene.Hi[2] - 0.3 ? 35 : 12 };
                }
                if (look.Length == 2) { scene.Yaw = look[0]; scene.Pitch = look[1]; scene.PanX = scene.PanY = 0; }
            }
            viewDirty = true; viewFine = true; Invalidate();
        }

        void PropCheck(Graphics g)
        {
            Head(g, Two.T("الفحص", "Check"), null);
            if (verdict == "") { Note(g, Two.T("يطلع هنا بعد ما تختار سيارة اللعبة.", "Shows here once you pick the game car.")); return; }
            Color vc = LevelColour(grade);
            Dot(g, M(PX + 2, py + 8, 12, 12), vc);
            Txt(g, verdict, F(15, true), vc, M(PX + 22, py, PW - 22, 28));
            py += 38;
            if (notes.Any(n => Pieces(n).Length > 0)) Note(g, Two.T("اضغط الملاحظة: قطعتها تتلون أحمر في الصورة ويطلع لك حلها.", "Click a note: its piece turns red and its fix appears."), 22);
            for (int i = 0; i < notes.Count; i++)
            {
                if (py > BodyY + BodyH - 60) break;
                var n = notes[i]; int at = i; string text = Two.S((string)n["text"]), level = (string)n["level"]; bool on = notePick == i;
                var fixes = n.ContainsKey("fixes") ? ((System.Collections.ArrayList)n["fixes"]).Cast<string>().ToList() : new List<string>(); bool live = fixes.Count > 0 || Pieces(n).Length > 0;
                if (!Two.Ar && text.Length > 0) text = char.ToUpperInvariant(text[0]) + text.Substring(1);
                float h = Two.Ar ? (text.Length > 44 ? (text.Length > 88 ? 58 : 40) : 22) : Math.Max(22, g.MeasureString(text, F(12, false), (int)(PW - 20)).Height + 4); string id = "note" + i;
                if (live) { if (on || Hov(id)) Fill(g, M(PX - 4, py - 3, PW + 8, h + 6), 8, A(on ? 40 : 22, 255, 255, 255)); AddHot(id, M(PX - 4, py - 3, PW + 8, h + 6), () => PickNote(at)); }
                Dot(g, M(PX + 4, py + 7, 7, 7), LevelColour(level));
                Txt(g, text, F(12, false), A(level == "good" ? 170 : 235, 255, 255, 255), M(PX + 20, py, PW - 20, h), 0, true);
                py += h + 6;
                if (!on || fixes.Count == 0) continue;
                float w = (PW - 20) / fixes.Count;
                for (int k = 0; k < fixes.Count; k++) { string fix = fixes[k], name; if (!FixNames.TryGetValue(fix, out name)) name = fix; Chip(g, "fix" + i + "_" + k, M(PX + 20 + k * w, py, w - 4, 26), name, false, () => FixNote(fix)); }
                py += 34;
            }
            if (tagSaid.Count > 0 && py < BodyY + BodyH - 36) Chip(g, "fixreset", M(PX, py + 4, 170, 26), Two.T("رجّع كل اللي عدّلته", "Undo all my changes"), false, () => { if (!busy) { tagSaid.Clear(); SaveTags(); Prep(); } });
        }

        // ---- Mouse and keys ------------------------------------------------------------------------------------------
        bool InView(Point p) { return page == 0 && scene != null && viewRect.Contains(new PointF(p.X / scale, p.Y / scale)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (plateAxis >= 0 && scene != null) { PlateAxisDrag(e.X / scale - gripAt.X, e.Y / scale - gripAt.Y); return; }
            if (plateGrip >= 0 && scene != null) { PlateDrag(e.X / scale - gripAt.X, e.Y / scale - gripAt.Y); return; }
            if (grip >= 0 && scene != null)
            {
                float mx = e.X / scale - gripAt.X, my = e.Y / scale - gripAt.Y, len = gripWay.X * gripWay.X + gripWay.Y * gripWay.Y;
                int to = len < 1 ? gripFrom : Math.Max(-60, Math.Min(60, gripFrom + (int)Math.Round((mx * gripWay.X + my * gripWay.Y) / len * 100)));
                if (to != hitBy[grip]) { hitBy[grip] = to; HitRun(); Invalidate(); }
                return;
            }
            if (panning && scene != null && scene.Last != null)
            {
                // a metre of the picture's own right, in the window's points, where the camera looks
                double[] mid = { (scene.Lo[0] + scene.Hi[0]) / 2, (scene.Lo[1] + scene.Hi[1]) / 2, (scene.Lo[2] + scene.Hi[2]) / 2 }, R = scene.Last.Right;
                PointF a, b;
                if (scene.Last.Project(mid, out a) && scene.Last.Project(new[] { mid[0] + R[0], mid[1] + R[1], mid[2] + R[2] }, out b))
                {
                    double per = Math.Max(4, Math.Abs(b.X - a.X));
                    scene.PanX -= (e.X - dragAt.X) / per; scene.PanY += (e.Y - dragAt.Y) / per;
                    scene.PanX = Math.Max(-4, Math.Min(4, scene.PanX)); scene.PanY = Math.Max(-3, Math.Min(3, scene.PanY));
                }
                dragAt = e.Location; viewDirty = true; viewFine = false;
                Invalidate();
                return;
            }
            if (dragging && scene != null)
            {
                scene.Yaw -= (e.X - dragAt.X) * 0.45 / scale;
                scene.Pitch = Math.Max(-4, Math.Min(86, scene.Pitch + (e.Y - dragAt.Y) * 0.35 / scale));
                dragAt = e.Location;
                viewDirty = true; viewFine = false;
                Invalidate();
                return;
            }
            var h = HotAt(e.Location);
            string id = h != null ? h.Id : null;
            if (h == null && page == 0)
            {
                int ax = PlateAxisAt(e.Location), pl = ax < 0 ? PlateAt(e.Location) : -1, gp = ax < 0 && pl < 0 ? GripAt(e.Location) : -1;
                id = ax >= 0 ? "pax" + ax : pl >= 0 ? "plate" + pl : gp >= 0 ? "grip" + gp : null;
            }
            Cursor = id == null ? Cursors.Default : Cursors.Hand;
            if (id != hover) { hover = id; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null) { hover = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if ((e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle) && InView(e.Location))
            {
                panning = true; dragAt = e.Location; Capture = true; return;
            }
            if (e.Button != MouseButtons.Left) return;
            var h = HotAt(e.Location);
            if (h != null) { h.Do(); Invalidate(); return; }
            if (InView(e.Location))
            {
                gripAt = new PointF(e.X / scale, e.Y / scale);
                int ax = PlateAxisAt(e.Location);
                if (ax >= 0)
                {
                    plateAxis = ax; plateFrom = (int[])plateBy.Clone(); plateWays = (PointF[])plateWaysOf[plateSel].Clone(); Capture = true; return;
                }
                int pl = PlateAt(e.Location);
                if (pl >= 0)
                {
                    if (pl != plateSel) { plateSel = pl; Invalidate(); }
                    plateGrip = pl; plateFrom = (int[])plateBy.Clone(); plateWays = (PointF[])plateWaysOf[pl].Clone(); Capture = true;
                    return;
                }
                int gp = GripAt(e.Location);
                if (gp >= 0) { grip = gp; gripFrom = hitBy[gp]; gripWay = gripWays[gp]; Capture = true; return; }
                dragging = true; dragAt = e.Location; downAt = e.Location; Capture = true; return;
            }
            if (e.Y < 56 * scale) { ReleaseCapture(); SendMessage(Host.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } // drag by the top bar
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (panning) { panning = false; Capture = false; viewDirty = true; viewFine = true; Invalidate(); return; }
            if (plateAxis >= 0 || plateGrip >= 0)
            {
                bool moved = plateFrom != null && !plateFrom.SequenceEqual(plateBy);
                plateAxis = -1; plateGrip = -1; Capture = false; viewDirty = true; viewFine = true;
                if (moved) Say(Two.T("اللوحة تغيّر مكانها: اضغط «حوّل» وبتركب كذا", "The plate has moved: press Convert to install it so"));
                Invalidate(); return;
            }
            if (grip >= 0) { grip = -1; Capture = false; viewDirty = true; viewFine = true; Invalidate(); return; }
            if (!dragging) return;
            dragging = false; Capture = false;
            if (sec == SecTags && scene != null && !busy && Math.Abs(e.X - downAt.X) < 4 && Math.Abs(e.Y - downAt.Y) < 4)
            {
                // a click on a piece of the model: it joins the chosen panel, or goes back to the body
                int k = scene.Pick(e.X - viewRect.X * scale, e.Y - viewRect.Y * scale) - scene.ModelFrom;
                if (k >= 0 && k < pieceNames.Count)
                {
                    string name = pieceNames[k], to = pieceTags[k] == tagPick ? "" : tagPick;
                    tagSaid[name] = to == "" ? "body" : to;
                    for (int i = 0; i < pieceNames.Count; i++) if (pieceNames[i] == name) pieceTags[i] = to;
                    scene.Tags = pieceTags.ToArray(); tagDirty = true;
                }
            }
            viewDirty = true; viewFine = true;         // the sharp picture, once the turning stops
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && InView(e.Location) && HotAt(e.Location) == null && PlateAt(e.Location) < 0 && GripAt(e.Location) < 0) ResetView();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (page == 1)
            {
                instScroll = Math.Max(0, Math.Min(Math.Max(0, installed.Count - InstRows), instScroll - Math.Sign(e.Delta)));
                Invalidate();
                return;
            }
            if (page == 3)
            {
                showScroll = Math.Max(0, Math.Min(Math.Max(0, showCars.Count - ShowTiles), showScroll - Math.Sign(e.Delta)));
                Invalidate();
                return;
            }
            if (page == 4) { ScrollRims(-Math.Sign(e.Delta)); return; }
            if (page != 0) return;
            if (InView(PointToClient(MousePosition)))
            {
                scene.Zoom = Math.Max(0.5, Math.Min(10, scene.Zoom * Math.Pow(1.16, Math.Sign(e.Delta))));
                viewDirty = true; viewFine = true;
                Invalidate();
                return;
            }
            if (sec != SecCar) return;
            int count = Listed().Count;
            if (count <= CarRows) return;
            scroll = Math.Max(0, Math.Min(count - CarRows, scroll - Math.Sign(e.Delta) * 2));
            Invalidate();
        }

        // Typing searches the car list (by the key, whatever the keyboard's language); Backspace and Esc take it back.
        // On the plate's section the arrows move the plate a centimetre (five with Shift).
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (page != 0 || e.Control || e.Alt) return;
            if (sec == SecPlate && scene != null && plateBase[plateSel] != null)
            {
                int step = e.Shift ? 5 : 1, ax = -1, dir = 0;
                PointF[] w = plateWaysOf[plateSel];
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { ax = 0; dir = (e.KeyCode == Keys.Right ? 1 : -1) * (w[0].X < 0 ? -1 : 1); }
                else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { ax = 2; dir = e.KeyCode == Keys.Up ? 1 : -1; }
                else if (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown) { ax = 1; dir = e.KeyCode == Keys.PageUp ? 1 : -1; }
                if (ax >= 0) { PlateBy(plateSel, ax, dir * step); e.Handled = true; }
                return;
            }
            if (sec != SecCar || cars.Count == 0) return;
            if (e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z) find += (char)('a' + (e.KeyCode - Keys.A));
            else if (e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9) find += (char)('0' + (e.KeyCode - Keys.D0));
            else if (e.KeyCode >= Keys.NumPad0 && e.KeyCode <= Keys.NumPad9) find += (char)('0' + (e.KeyCode - Keys.NumPad0));
            else if (e.KeyCode == Keys.Back && find.Length > 0) find = find.Substring(0, find.Length - 1);
            else if (e.KeyCode == Keys.Escape && find != "") find = "";
            else return;
            if (find.Length > 20) find = find.Substring(0, 20);
            scroll = 0;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }
    }
}
