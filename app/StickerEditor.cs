// ManualVI.exe: the window that makes or changes one window sticker (a picture, or a text in any language, in
// any font Windows has or one of the user's own), with its preview on dark glass. It writes the sticker's file
// into %LOCALAPPDATA%\ManualVI\stickers\front or ...\rear (see package\manual6\Stickers.cs); the mod takes it from
// there. Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ManualVI
{
    class StickerEditor : Form
    {
        static readonly Color Back = Theme.Bg, Field = Theme.Field, Accent = Theme.Accent, Edge = Theme.FieldLine;
        static readonly Color[] Swatches = {
            Color.White, Color.FromArgb(255, 214, 64), Color.FromArgb(255, 140, 40), Color.FromArgb(235, 50, 60),
            Color.FromArgb(60, 200, 110), Color.FromArgb(70, 150, 255), Color.FromArgb(190, 120, 255), Color.Black };
        // Fonts with Arabic letters that Windows usually has: offered first.
        static readonly string[] Suggested = { "Segoe UI", "Tahoma", "Arial", "Sakkal Majalla", "Traditional Arabic", "Simplified Arabic",
            "Arabic Typesetting", "Aldhabi", "Andalus", "Urdu Typesetting", "Microsoft Uighur", "Bahnschrift", "Impact", "Segoe Script" };

        readonly bool ar;
        readonly string folder, existing;
        readonly int index;
        string picked;          // a new picture chosen here
        Image pickedImage;      // ... read once
        Color colour = Color.White;
        readonly RadioButton kindPicture, kindText;
        readonly TextBox nameBox, textBox;
        readonly Label shownNote, fileLabel, pictureHint, fontLabel;
        readonly Button pickButton, saveButton, addFont;
        readonly Panel colourPanel, preview;
        readonly ComboBox fontBox;
        readonly CheckBox boldBox, edgeBox;
        Bitmap shown;

        // Whether a file was written or removed.
        public bool Changed { get; private set; }

        string L(string ar_, string en) { return ar ? ar_ : en; }
        string Slot { get { return folder == "front" ? "f1" : "r" + (index + 1); } }

        public StickerEditor(bool arabic, string folder, int index, string existing, string dropped, int narrow = 0)
        {
            ar = arabic;
            this.folder = folder;
            this.index = index;
            this.existing = existing;

            Text = folder == "front" ? L("ملصق الزجاج الأمامي", "Windscreen sticker") : string.Format(L("ملصق الزجاج الخلفي {0}", "Rear window sticker {0}"), index + 1);
            Font = Theme.UiFont(10f, false);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(600, 516);
            if (ar) { RightToLeft = RightToLeft.Yes; RightToLeftLayout = true; }

            preview = new Panel { Location = new Point(44, 18), Size = new Size(512, 128), BackColor = Back };
            preview.Paint += (s, e) => PaintPreview(e.Graphics);
            Controls.Add(preview);
            Controls.Add(new Label { Text = L("كذا يطلع على الزجاج", "As it shows on the glass"), Location = new Point(44, 148), Size = new Size(512, 20),
                ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleCenter });

            kindPicture = Kind(L("صورة", "Picture"), 20);
            kindText = Kind(L("نص", "Text"), 148);

            Controls.Add(new Label { Text = L("الاسم في قائمة اللعبة", "Name in the game's list"), Location = new Point(20, 228), Size = new Size(300, 22), ForeColor = Theme.Muted });
            nameBox = Box(new Point(20, 252), new Size(300, 28));
            nameBox.MaxLength = 40;
            nameBox.TextChanged += (s, e) => UpdateNote();
            shownNote = new Label { Location = new Point(330, 246), Size = new Size(250, 44), ForeColor = Theme.Accent2, Font = Theme.UiFont(8.5f, false) };
            Controls.Add(shownNote);

            // Picture: a file, fitted into the 4:1 strip.
            pickButton = Flat(L("اختر صورة...", "Choose a picture..."), new Point(20, 300), new Size(170, 34), Field);
            pickButton.Click += (s, e) => Choose();
            fileLabel = new Label { Location = new Point(200, 300), Size = new Size(380, 34), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Theme.Muted };
            Controls.Add(fileLabel);
            pictureHint = new Label { Location = new Point(20, 344), Size = new Size(560, 60), ForeColor = Theme.Muted,
                Text = L("أحسن شي صورة عرضها أربع أضعاف طولها (مثل 1024×256)، وصورة png بخلفية شفافة تطلع على الزجاج بدون مربع.",
                         "Best: a picture four times as wide as tall (like 1024×256); a png with a clear background shows on the glass without a box.") };
            Controls.Add(pictureHint);

            // Text: up to three lines, any language, in one colour and font.
            textBox = Box(new Point(20, 300), new Size(360, 96));
            textBox.Multiline = true;
            textBox.AcceptsReturn = true;
            textBox.ScrollBars = ScrollBars.None;
            textBox.Font = Theme.UiFont(12f, false);
            textBox.TextChanged += (s, e) => Redraw();
            colourPanel = new Panel { Location = new Point(392, 300), Size = new Size(188, 96), BackColor = Back };
            for (int i = 0; i < Swatches.Length; i++)
            {
                var c = Swatches[i];
                var b = new Button { FlatStyle = FlatStyle.Flat, BackColor = c, Size = new Size(32, 32), Location = new Point((i % 5) * 38, (i / 5) * 46), Cursor = Cursors.Hand, TabStop = false };
                b.FlatAppearance.BorderColor = Edge;
                b.Click += (s, e) => { colour = c; MarkColour(); Redraw(); };
                colourPanel.Controls.Add(b);
            }
            // Any other colour.
            var more = new Button { FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Theme.Text, Text = "...", Size = new Size(32, 32), Location = new Point(3 * 38, 46), Cursor = Cursors.Hand, TabStop = false };
            more.FlatAppearance.BorderColor = Edge;
            more.Click += (s, e) =>
            {
                using (var d = new ColorDialog { Color = colour, FullOpen = true })
                    if (d.ShowDialog(this) == DialogResult.OK) { colour = d.Color; MarkColour(); Redraw(); }
            };
            colourPanel.Controls.Add(more);
            Controls.Add(colourPanel);

            // The text's font: the user's own first, then Arabic ones Windows has, then every other.
            fontLabel = new Label { Text = L("الخط", "Font"), Location = new Point(20, 412), Size = new Size(48, 24), ForeColor = Theme.Muted };
            Controls.Add(fontLabel);
            fontBox = new ComboBox { Location = new Point(70, 408), Size = new Size(230, 30), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard,
                BackColor = Field, ForeColor = Theme.Text, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26, MaxDropDownItems = 14, IntegralHeight = false };
            fontBox.DrawItem += DrawFontItem;
            fontBox.HandleCreated += (s, e) => { try { SetWindowTheme(fontBox.Handle, "DarkMode_CFD", null); } catch { } };
            fontBox.SelectedIndexChanged += (s, e) => Redraw();
            Controls.Add(fontBox);
            addFont = Flat(L("أضف خط...", "Add a font..."), new Point(308, 406), new Size(108, 32), Field);
            addFont.Click += (s, e) => AddFont();
            boldBox = new CheckBox { Text = L("عريض", "Bold"), Location = new Point(428, 410), Size = new Size(72, 26), Checked = true, ForeColor = Theme.Text, Cursor = Cursors.Hand };
            boldBox.CheckedChanged += (s, e) => Redraw();
            Controls.Add(boldBox);
            edgeBox = new CheckBox { Text = L("إطار", "Outline"), Location = new Point(504, 410), Size = new Size(80, 26), Checked = true, ForeColor = Theme.Text, Cursor = Cursors.Hand };
            edgeBox.CheckedChanged += (s, e) => Redraw();
            Controls.Add(edgeBox);
            FillFonts("");

            saveButton = Flat(L("احفظ", "Save"), new Point(460, 462), new Size(120, 38), Accent);
            saveButton.Font = Theme.UiFont(10.5f, true);
            saveButton.FlatAppearance.BorderColor = Accent;
            saveButton.Click += (s, e) => Save();
            var cancel = Flat(L("إلغاء", "Cancel"), new Point(330, 462), new Size(120, 38), Field);
            cancel.Click += (s, e) => Close();
            CancelButton = cancel;
            if (existing != null)
            {
                var del = Flat(L("احذف الملصق", "Delete sticker"), new Point(20, 462), new Size(140, 38), Color.FromArgb(110, 32, 38));
                del.Click += (s, e) => Delete();
            }

            // What there is already.
            if (existing != null)
            {
                nameBox.Text = Manual6.Stickers.Name(existing);
                if (Manual6.Stickers.IsText(existing)) { kindText.Checked = true; LoadText(existing); }
                else { kindPicture.Checked = true; fileLabel.Text = Path.GetFileName(existing); }
            }
            else kindPicture.Checked = true;
            if (dropped != null) UsePicture(dropped);
            kindPicture.CheckedChanged += (s, e) => { ShowKind(); Redraw(); };
            ShowKind();
            UpdateNote();
            MarkColour();
            Redraw();
            if (narrow > 0) Narrow(narrow);
        }

        // Laid out as a narrow column (the side of the program's editor), top to bottom.
        void Narrow(int w)
        {
            int cw = w - 20, half = (cw - 6) / 2, y = 6;
            Control nameLabel = null, del = null;
            foreach (Control c in Controls)
            {
                if (c is Label && c.Location == new Point(44, 148)) c.Visible = false;
                else if (c is Label && c.Location == new Point(20, 228)) nameLabel = c;
                else if (c is Button && c.Location == new Point(20, 462)) del = c;
                else if (c is Button && c.Location == new Point(330, 462)) c.Visible = false;
            }
            ClientSize = new Size(w, 470);
            preview.SetBounds(10, y, cw, cw / 4); y += cw / 4 + 8;
            kindPicture.SetBounds(10, y, half, 30); kindText.SetBounds(16 + half, y, half, 30); y += 36;
            if (nameLabel != null) nameLabel.SetBounds(10, y, cw, 18);
            y += 18;
            nameBox.SetBounds(10, y, cw, 26); y += 28;
            shownNote.SetBounds(10, y, cw, 30); y += 32;
            pickButton.SetBounds(10, y, cw, 34); fileLabel.SetBounds(10, y + 36, cw, 22); pictureHint.SetBounds(10, y + 60, cw, 90);
            textBox.SetBounds(10, y, cw, 70);
            colourPanel.SetBounds(10, y + 76, cw, 30);
            for (int i = 0; i < colourPanel.Controls.Count; i++) colourPanel.Controls[i].SetBounds(i * cw / colourPanel.Controls.Count, 0, 26, 26);
            fontLabel.SetBounds(10, y + 114, 40, 24); fontBox.SetBounds(52, y + 110, cw - 42, 30);
            addFont.SetBounds(10, y + 146, 104, 30); boldBox.SetBounds(122, y + 148, 70, 26); edgeBox.SetBounds(196, y + 148, 90, 26);
            y += 186;
            saveButton.SetBounds(10, y, cw, 36); y += 42;
            if (del != null) del.SetBounds(10, y, cw, 30);
        }

        RadioButton Kind(string text, int x)
        {
            var r = new RadioButton { Text = text, Appearance = Appearance.Button, Location = new Point(x, 186), Size = new Size(120, 34), TextAlign = ContentAlignment.MiddleCenter,
                FlatStyle = FlatStyle.Flat, BackColor = Field, Cursor = Cursors.Hand };
            r.FlatAppearance.CheckedBackColor = Accent; r.CheckedChanged += (s, e) => r.ForeColor = r.Checked ? Theme.OnAccent : Theme.Text;
            r.FlatAppearance.BorderColor = Edge;
            Controls.Add(r);
            return r;
        }

        TextBox Box(Point at, Size size)
        {
            var t = new TextBox { Location = at, Size = size, BackColor = Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(t);
            return t;
        }

        Button Flat(string text, Point at, Size size, Color back)
        {
            var b = new Button { Text = text, Location = at, Size = size, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = back == Accent ? Theme.OnAccent : Color.White, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Edge;
            Controls.Add(b);
            return b;
        }

        void ShowKind()
        {
            bool pic = kindPicture.Checked;
            pickButton.Visible = fileLabel.Visible = pictureHint.Visible = pic;
            textBox.Visible = colourPanel.Visible = fontLabel.Visible = fontBox.Visible = addFont.Visible = boldBox.Visible = edgeBox.Visible = !pic;
            if (!pic) textBox.Focus();
        }

        // ---- Fonts --------------------------------------------------------------------------------------------
        // An entry of the font list: a family's name ("" = the default), and whether it is one of the user's own.
        class FontItem
        {
            public string Name; public bool Own; public bool First;
            public override string ToString() { return Name; }
        }

        void FillFonts(string select)
        {
            var items = new List<FontItem> { new FontItem { Name = "" } };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Manual6.Stickers.OwnFamilies()) if (seen.Add(f.Name)) items.Add(new FontItem { Name = f.Name, Own = true });
            var installed = FontFamily.Families.Select(f => f.Name).ToList();
            bool firstOfGroup = true;
            foreach (var n in Suggested) if (installed.Contains(n, StringComparer.OrdinalIgnoreCase) && seen.Add(n)) { items.Add(new FontItem { Name = n, First = firstOfGroup }); firstOfGroup = false; }
            firstOfGroup = true;
            foreach (var n in installed.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)) if (seen.Add(n)) { items.Add(new FontItem { Name = n, First = firstOfGroup }); firstOfGroup = false; }
            fontBox.BeginUpdate();
            fontBox.Items.Clear();
            foreach (var i in items) fontBox.Items.Add(i);
            fontBox.EndUpdate();
            int at = items.FindIndex(i => string.Equals(i.Name, select, StringComparison.OrdinalIgnoreCase));
            fontBox.SelectedIndex = at < 0 ? 0 : at;
        }

        string ChosenFont { get { var i = fontBox.SelectedItem as FontItem; return i == null ? "" : i.Name; } }

        // Each font's name drawn in the font itself (so the list shows how it looks).
        void DrawFontItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var item = (FontItem)fontBox.Items[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(sel ? Theme.AccentDim : Field)) e.Graphics.FillRectangle(b, e.Bounds);
            if (item.First && (e.State & DrawItemState.ComboBoxEdit) == 0)
                using (var p = new Pen(Edge)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Top, e.Bounds.Right, e.Bounds.Top);
            string label = item.Name.Length == 0 ? L("تلقائي", "Default") : item.Name;
            Font f = null;
            if (item.Name.Length > 0)
            {
                var fam = Manual6.Stickers.FindFamily(item.Name);
                if (fam != null)
                    try { f = new Font(fam, 11f, fam.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold); } catch { f = null; }
            }
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (ar ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
            var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height);
            if (item.Own)
            {
                var star = new Rectangle(ar ? r.X : r.Right - 18, r.Y, 18, r.Height);
                TextRenderer.DrawText(e.Graphics, "★", Font, star, Theme.Accent2, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                r.Width -= 20;
                if (ar) r.X += 20;
            }
            // A font that has no letters for its own name (symbols) is named in the window's font.
            TextRenderer.DrawText(e.Graphics, label, f ?? Font, r, Theme.Text, flags);
            if (f != null) f.Dispose();
        }

        void AddFont()
        {
            using (var d = new OpenFileDialog { Filter = L("خطوط", "Fonts") + "|*.ttf;*.otf", Title = L("اختر ملف الخط", "Choose the font file"), Multiselect = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string last = null;
                var bad = new List<string>();
                foreach (var file in d.FileNames)
                {
                    string name = null;
                    try { name = Manual6.Stickers.AddFont(file); } catch { }
                    if (name == null) bad.Add(Path.GetFileName(file)); else last = name;
                }
                if (bad.Count > 0)
                    MessageBox.Show(this, L("هالخطوط ما تنفع (ويندوز يرسم الخطوط اللي حروفها TrueType بس):\n", "These fonts cannot be used (Windows draws TrueType outlines only):\n") + string.Join("\n", bad), Text);
                if (last != null) FillFonts(last);
            }
        }

        // ---- Text, picture, preview ---------------------------------------------------------------------------
        void UpdateNote()
        {
            string shownName = Manual6.Stickers.Shown(nameBox.Text, Slot);
            shownNote.Text = nameBox.Text.Trim().Length > 0 && shownName != nameBox.Text.Trim()
                ? string.Format(L("خط اللعبة ما فيه هالحروف، فبيطلع في القائمة: {0}", "Not in the game's font. It shows: {0}"), shownName)
                : "";
        }

        void MarkColour()
        {
            foreach (Button b in colourPanel.Controls)
            {
                if (b.Text == "...") continue;
                bool on = b.BackColor.ToArgb() == colour.ToArgb();
                b.FlatAppearance.BorderSize = on ? 3 : 1;
                b.FlatAppearance.BorderColor = on ? Accent : Edge;
            }
        }

        void LoadText(string file)
        {
            string text;
            try { text = File.ReadAllText(file, Encoding.UTF8); } catch { return; }
            var look = Manual6.Stickers.TextLook.Parse(text);
            colour = look.Colour;
            boldBox.Checked = look.Bold;
            edgeBox.Checked = look.Edge;
            FillFonts(look.Font);
            textBox.Text = string.Join("\r\n", look.Lines);
        }

        // What was filled in, in a window of the same slot.
        public void Take(StickerEditor o)
        {
            if (o.picked != null) UsePicture(o.picked);
            nameBox.Text = o.nameBox.Text; textBox.Text = o.textBox.Text;
            if (o.fontBox.SelectedItem != null && fontBox.Items.Contains(o.fontBox.SelectedItem)) fontBox.SelectedItem = o.fontBox.SelectedItem;
            boldBox.Checked = o.boldBox.Checked; edgeBox.Checked = o.edgeBox.Checked;
            colour = o.colour; MarkColour();
            kindPicture.Checked = o.kindPicture.Checked; kindText.Checked = o.kindText.Checked;
            ShowKind(); Redraw();
        }

        void Choose()
        {
            using (var d = new OpenFileDialog { Filter = L("صور", "Pictures") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Title = L("اختر صورة الملصق", "Choose the sticker's picture") })
                if (d.ShowDialog(this) == DialogResult.OK) UsePicture(d.FileName);
        }

        void UsePicture(string file)
        {
            Image img;
            try { img = Manual6.Stickers.LoadImage(file); }
            catch { MessageBox.Show(this, L("ما قدرت أفتح هالصورة.", "That picture could not be opened."), Text); return; }
            if (pickedImage != null) pickedImage.Dispose();
            pickedImage = img;
            picked = file;
            kindPicture.Checked = true;
            fileLabel.Text = Path.GetFileName(file);
            if (nameBox.Text.Trim().Length == 0) nameBox.Text = Clean(Path.GetFileNameWithoutExtension(file));
            ShowKind();
            Redraw();
        }

        string TextContent()
        {
            var look = new Manual6.Stickers.TextLook
            {
                Colour = colour, Font = ChosenFont, Bold = boldBox.Checked, Edge = edgeBox.Checked,
                Lines = textBox.Text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(3).ToList()
            };
            return look.Write();
        }

        void Redraw()
        {
            if (fontBox == null || boldBox == null || edgeBox == null) return; // still being built
            if (shown != null) shown.Dispose();
            shown = null;
            if (kindText.Checked) shown = Manual6.Stickers.TextPicture(TextContent());
            else if (pickedImage != null) shown = Manual6.Stickers.ImagePicture(pickedImage);
            else if (existing != null && !Manual6.Stickers.IsText(existing)) shown = Manual6.Stickers.Picture(existing);
            preview.Invalidate();
            if (Drawn != null) Drawn(shown);
        }
        // The sticker as it stands, and a call each time it changes.
        public Action<Bitmap> Drawn;
        public Bitmap Current { get { return shown; } }

        void PaintPreview(Graphics g)
        {
            var r = new Rectangle(0, 0, preview.Width - 1, preview.Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Glass(g, r);
            if (shown == null || (kindText.Checked && textBox.Text.Trim().Length == 0))
            {
                TextRenderer.DrawText(g, kindText.Checked ? L("اكتب النص تحت", "Type the text below") : L("اختر صورة", "Choose a picture"),
                    Font, r, Color.FromArgb(120, 255, 255, 255), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(shown, r);
        }

        // Dark tinted glass with a soft shine, like the car's windows.
        public static void Glass(Graphics g, RectangleF r)
        {
            using (var b = new LinearGradientBrush(r, Color.FromArgb(47, 47, 49), Color.FromArgb(15, 15, 17), 90f)) g.FillRectangle(b, r);
            using (var shine = new LinearGradientBrush(r, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 30f))
                g.FillPolygon(shine, new[] { new PointF(r.X + r.Width * 0.08f, r.Y), new PointF(r.X + r.Width * 0.34f, r.Y),
                    new PointF(r.X + r.Width * 0.2f, r.Bottom), new PointF(r.X, r.Bottom), new PointF(r.X, r.Y + r.Height * 0.4f) });
        }

        // A name that can be a file's name.
        static string Clean(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            string s = new string(name.Where(c => !bad.Contains(c)).ToArray()).Trim().Trim('.');
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^\d+[\s._-]+", "").Trim();
            return s.Length > 40 ? s.Substring(0, 40).Trim() : s;
        }

        void Save()
        {
            bool text = kindText.Checked;
            if (text && textBox.Text.Trim().Length == 0) { MessageBox.Show(this, L("اكتب نص الملصق.", "Type the sticker's text."), Text); return; }
            if (!text && picked == null && (existing == null || Manual6.Stickers.IsText(existing)))
            { MessageBox.Show(this, L("اختر صورة للملصق.", "Choose a picture for the sticker."), Text); return; }
            string name = Clean(nameBox.Text);
            if (name.Length == 0) name = folder == "front" ? "Front" : "Sticker " + (index + 1);
            string dir = Path.Combine(Manual6.Stickers.Root, folder);
            Directory.CreateDirectory(dir);
            string ext = text ? ".txt" : Path.GetExtension(picked ?? existing).ToLowerInvariant();
            string target = Path.Combine(dir, (folder == "rear" ? (index + 1) + " " : "") + name + ext);
            bool same = existing != null && string.Equals(Path.GetFullPath(existing), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
            try
            {
                if (text)
                {
                    if (existing != null && !same) Recycle(existing);
                    File.WriteAllText(target, TextContent(), new UTF8Encoding(false));
                }
                else if (picked != null)
                {
                    bool fromItself = string.Equals(Path.GetFullPath(picked), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
                    if (!fromItself)
                    {
                        string tmp = target + ".new";
                        File.Copy(picked, tmp, true);
                        if (existing != null && File.Exists(existing) && !string.Equals(Path.GetFullPath(existing), Path.GetFullPath(picked), StringComparison.OrdinalIgnoreCase)) Recycle(existing);
                        if (File.Exists(target)) Recycle(target);
                        File.Move(tmp, target);
                    }
                }
                else if (!same) File.Move(existing, target);
                // The windscreen has one sticker: any other file there goes.
                if (folder == "front")
                    foreach (var f in Manual6.Stickers.Files("front", 99))
                        if (!string.Equals(Path.GetFullPath(f), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) Recycle(f);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); return; }
            Changed = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        void Delete()
        {
            try { Recycle(existing); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); return; }
            Changed = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        // To the Recycle Bin, not gone for good.
        public static void Recycle(string file)
        {
            if (File.Exists(file))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { } // dark title bar
            try { int cap = Theme.Bg.R | Theme.Bg.G << 8 | Theme.Bg.B << 16; DwmSetWindowAttribute(Handle, 35, ref cap, 4); } catch { } // caption colour (Windows 11)
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (shown != null) shown.Dispose();
                if (pickedImage != null) pickedImage.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // The window stickers as tools beside the car: the slots as chips on top (the windscreen's one, the rear
    // window's six), and under them the chosen slot's sticker to change.
    class StickerSide : Panel
    {
        bool ar;
        string folder = "front";
        int index;
        StickerEditor ed;
        public Action Changed;
        // The sticker being changed, for showing on the car: whether it is the windscreen's, and its picture.
        public Action<bool, Bitmap> Preview;
        readonly List<KeyValuePair<Rectangle, int>> chips = new List<KeyValuePair<Rectangle, int>>();
        const int Head = 108;

        public StickerSide(bool arabic)
        {
            ar = arabic;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Resize += (s, e) => { if (ed == null || ed.Width != Width) Open(folder, index); };
        }

        string L(string a, string e) { return ar ? a : e; }
        static List<string> Files(string f) { return Manual6.Stickers.Files(f, f == "front" ? Manual6.Stickers.Front : Manual6.Stickers.Rear); }

        // The other language: the sticker being made stays as it is.
        public void Speak(bool arabic)
        {
            if (ar == arabic) return;
            ar = arabic;
            var was = ed; ed = null;
            Open(folder, index);
            if (was == null) return;
            if (ed != null) ed.Take(was);
            Controls.Remove(was); was.Dispose();
        }

        void Open(string f, int i)
        {
            if (Width < 120) return;
            var list = Files(f);
            int most = f == "front" ? 1 : Manual6.Stickers.Rear;
            i = Math.Max(0, Math.Min(i, Math.Min(list.Count, most - 1)));
            folder = f; index = i;
            var old = ed; ed = null;
            if (old != null) { Controls.Remove(old); old.Dispose(); }
            var d = new StickerEditor(ar, f, i, i < list.Count ? list[i] : null, null, Width);
            d.TopLevel = false;
            d.FormBorderStyle = FormBorderStyle.None;
            d.Location = new Point(0, Head);
            d.FormClosed += (s, e) =>
            {
                if (ed != d) return;
                bool changed = d.Changed;
                if (IsHandleCreated) BeginInvoke(new Action(() => { if (changed && Changed != null) Changed(); Open(folder, index); }));
            };
            ed = d;
            Controls.Add(d);
            d.Show();
            bool isFront = f == "front";
            d.Drawn = b => { if (Preview != null) Preview(isFront, b); };
            if (Preview != null) Preview(isFront, d.Current);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            chips.Clear();
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | (ar ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
            TextRenderer.DrawText(g, L("ملصقات الزجاج", "Window stickers"), Theme.UiFont(13f, true), new Rectangle(10, 2, Width - 20, 28), Color.White, flags);
            int cw = Width - 20, n = Manual6.Stickers.Rear, gap = 4, fw = cw * 30 / 100, rw = (cw - fw - gap * n) / n;
            int front = Files("front").Count, rear = Files("rear").Count;
            TextRenderer.DrawText(g, L("الأمامي", "Front"), Theme.UiFont(9f, false), Place(0, 32, fw, 16), Theme.Muted, flags);
            TextRenderer.DrawText(g, L("الخلفي", "Rear"), Theme.UiFont(9f, false), Place(fw + gap, 32, cw - fw - gap, 16), Theme.Muted, flags);
            Chip(g, Place(0, 50, fw, 34), front > 0 ? L("ملصق", "Sticker") : "+", folder == "front", front > 0, -1);
            for (int i = 0; i < n; i++)
            {
                if (i > rear) break;
                Chip(g, Place(fw + gap + i * (rw + gap), 50, rw, 34), i < rear ? (i + 1).ToString() : "+", folder == "rear" && index == i, i < rear, i);
            }
            using (var pen = new Pen(Theme.FieldLine)) g.DrawLine(pen, 10, Head - 8, Width - 10, Head - 8);
        }

        // A place counted from the reading side.
        Rectangle Place(int x, int y, int w, int h) { return new Rectangle(ar ? Width - 10 - x - w : 10 + x, y, w, h); }

        void Chip(Graphics g, Rectangle r, string text, bool on, bool filled, int slot)
        {
            Ui.Fill(g, r, 8, on ? Theme.Accent : Theme.Field);
            if (!on) Ui.Edge(g, r, 8, filled ? Theme.Faint : Theme.FieldLine, 1f);
            TextRenderer.DrawText(g, text, Theme.UiFont(10.5f, on || filled), r, on ? Theme.OnAccent : filled ? Color.White : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            chips.Add(new KeyValuePair<Rectangle, int>(r, slot));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            foreach (var c in chips)
                if (c.Key.Contains(e.Location)) { Open(c.Value < 0 ? "front" : "rear", Math.Max(0, c.Value)); return; }
        }
    }
}
