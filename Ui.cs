using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace FightClub_TC
{
    // Saved appearance settings + the palette derived from them
    public class UiSettings
    {
        public int Accent { get; set; } = Color.FromArgb(37, 99, 235).ToArgb();
        public int Background { get; set; } = Color.FromArgb(10, 10, 12).ToArgb();
        public int CardColor { get; set; }              // 0 = follow background
        public int TextColor { get; set; }              // 0 = default
        public float Radius { get; set; } = 14;
        public float HoverStrength { get; set; } = 1;
        public float AnimSpeed { get; set; } = 1;
        public float TextSize { get; set; } = 11;
        public bool ShowDescriptions { get; set; } = true;
        public bool ShowBorders { get; set; } = true;
        public bool ShowLogo { get; set; } = true;
        public bool Snap { get; set; } = true;
        public Dictionary<string, int[]> Buttons { get; set; } = new();
    }

    static class Ui
    {
        static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FightClub_TC", "ui.json");

        public static UiSettings S = Load();

        public static Color Accent => Color.FromArgb(S.Accent);
        public static Color AccentHover => Th.Lerp(Accent, Color.Black, 0.18);
        public static Color Bg => Color.FromArgb(S.Background);
        public static Color Shade(int n) => Color.FromArgb(
            Math.Min(255, Bg.R + n), Math.Min(255, Bg.G + n), Math.Min(255, Bg.B + n));

        static Color[] Palette() => new[] { Bg, Shade(6), Shade(12), Shade(20), Shade(32), Shade(42), Accent, AccentHover };

        static UiSettings Load()
        {
            try { return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath)) ?? new(); }
            catch { return new(); }
        }

        public static void Save()
        {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(S));
            } catch { }
        }

        // Change colors and repaint everything that already exists
        public static void SetColors(Control root, Color accent, Color bg)
        {
            // keep the background dark so the light text stays readable
            while (bg.GetBrightness() > 0.2f) bg = Th.Lerp(bg, Color.Black, 0.25);
            var old = Palette();
            S.Accent = accent.ToArgb(); S.Background = bg.ToArgb();
            var now = Palette();
            var map = new Dictionary<int, Color>();
            for (int i = 0; i < old.Length; i++) map.TryAdd(old[i].ToArgb(), now[i]);
            Retint(root, map);
            Save();
        }

        static void Retint(Control c, Dictionary<int, Color> map)
        {
            if (map.TryGetValue(c.BackColor.ToArgb(), out var b)) c.BackColor = b;
            if (map.TryGetValue(c.ForeColor.ToArgb(), out var f)) c.ForeColor = f;
            if (c is Button btn && map.TryGetValue(btn.FlatAppearance.BorderColor.ToArgb(), out var br))
                btn.FlatAppearance.BorderColor = br;
            foreach (Control child in c.Controls) Retint(child, map);
            c.Invalidate();
        }
    }

    // Button with animated hover / press, optional subtitle and drag-to-edit mode
    class SmoothButton : Button
    {
        readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
        float _hover, _press;
        bool _over, _down, _sizing, _edit;
        Point _grab;
        Color _shown = Color.Empty;

        public string Sub = "";
        public bool Card;
        public Color? Stripe;
        public event Action? Moved;

        public bool EditMode
        {
            get => _edit;
            set { _edit = value; Cursor = value ? Cursors.SizeAll : Cursors.Hand; Invalidate(); }
        }

        public SmoothButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            _anim.Tick += (_, _) => Step();
        }

        Color Under()
        {
            for (Control? p = Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return Ui.Bg;
        }

        Color Target => BackColor.A == 0 ? Under() : BackColor;

        void Step()
        {
            float h = _over ? 1f : 0f, p = _down ? 1f : 0f;
            _hover += (h - _hover) * Math.Min(0.9f, 0.18f * Ui.S.AnimSpeed);
            _press += (p - _press) * 0.35f;
            Color target = Target;
            if (_shown.IsEmpty) _shown = target;
            _shown = Th.Lerp(_shown, target, 0.22);
            bool done = Math.Abs(h - _hover) < 0.01f && Math.Abs(p - _press) < 0.01f &&
                        Math.Abs(_shown.R - target.R) + Math.Abs(_shown.G - target.G) +
                        Math.Abs(_shown.B - target.B) < 14;
            if (done) { _hover = h; _press = p; _shown = target; _anim.Stop(); }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _over = true; base.OnMouseEnter(e); _anim.Start(); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; _down = false; base.OnMouseLeave(e); _anim.Start(); }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); _anim.Start(); }
        protected override void OnClick(EventArgs e) { if (!_edit) base.OnClick(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _down = true; _grab = e.Location;
            _sizing = _edit && e.X > Width - 24 && e.Y > Height - 24;
            _anim.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_edit) return;
            Cursor = _sizing || (e.X > Width - 24 && e.Y > Height - 24) ? Cursors.SizeNWSE : Cursors.SizeAll;
            if (!_down || Parent == null) return;
            int step = Ui.S.Snap ? 10 : 1;
            int Round(int v) => (int)Math.Round(v / (double)step) * step;
            var next = Bounds;
            if (_sizing) {
                next.Width  = Math.Clamp(Round(e.X), 160, Math.Max(160, Parent.Width - Left));
                next.Height = Math.Clamp(Round(e.Y), 70, Math.Max(70, Parent.Height - Top));
            } else {
                next.X = Math.Clamp(Round(Left + e.X - _grab.X), 0, Math.Max(0, Parent.Width - Width));
                next.Y = Math.Clamp(Round(Top + e.Y - _grab.Y), 0, Math.Max(0, Parent.Height - Height));
            }
            if (next == Bounds) return;
            Bounds = next;
            Parent.Update();
            Update();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false; _anim.Start();
            if (_edit) Moved?.Invoke();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // see-through buttons always follow the current surface color
            if (_shown.IsEmpty || (BackColor.A == 0 && !_anim.Enabled)) _shown = Target;
            var g = e.Graphics;
            Color under = Under();
            g.Clear(under);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // the button grows and lifts on hover, sinks on click
            float k = Ui.S.HoverStrength;
            float room = Card ? 6 : 2;
            float grow = Card ? Math.Min(1f, k) : 1f;
            float inset = room * (1 - _hover * grow) + _press * 2;
            float lift = Card ? -2 * k * _hover + 2 * _press : 0;
            var r = Rectangle.Round(new RectangleF(inset, inset + lift, Width - 1 - inset * 2, Height - 1 - inset * 2));
            if (r.Width < 4 || r.Height < 4) return;
            int rad = Card ? (int)Ui.S.Radius : Math.Min(8, (int)Ui.S.Radius);

            Color face = Card && Ui.S.CardColor != 0 ? Color.FromArgb(Ui.S.CardColor) : _shown;
            Color fill = Th.Lerp(face, Color.White, 0.09 * _hover * k);
            using (var br = new SolidBrush(fill)) Th.FillRoundRect(g, br, r, rad);

            float bw = FlatAppearance.BorderSize;
            if ((Card && Ui.S.ShowBorders) || (!Card && bw > 0)) {
                var edge = FlatAppearance.BorderColor.IsEmpty ? fill : FlatAppearance.BorderColor;
                using var pen = new Pen(Th.Lerp(edge, Stripe ?? Ui.Accent, _hover), 1 + _hover);
                Th.DrawRoundRect(g, pen, r, rad);
            }
            if (Stripe.HasValue && rad < r.Width / 2) {
                using var sb = new SolidBrush(Stripe.Value);
                g.FillRectangle(sb, r.X + rad, r.Y, r.Width - rad * 2, 3);
            }

            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            if (Width < 60) flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;   // icon buttons
            Color own = Card && Ui.S.TextColor != 0 ? Color.FromArgb(Ui.S.TextColor) : ForeColor;
            Color fg = Th.Lerp(own, Color.White, 0.5 * _hover);
            if (Card) {
                using var big = new Font("Segoe UI", Ui.S.TextSize, FontStyle.Bold);
                using var small = new Font("Segoe UI", Math.Max(7f, Ui.S.TextSize - 3));
                int th = big.Height + 4, sh = Ui.S.ShowDescriptions ? small.Height * 2 + 2 : 0;
                int top = r.Y + Math.Max(4, (r.Height - th - sh) / 2);
                TextRenderer.DrawText(g, Text, big, new Rectangle(r.X + 8, top, r.Width - 16, th), fg,
                    flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (Ui.S.ShowDescriptions)
                    TextRenderer.DrawText(g, Sub, small, new Rectangle(r.X + 10, top + th + 2, r.Width - 20, sh),
                        Th.Lerp(fg, face, 0.4),
                        flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
            } else {
                bool left = TextAlign == ContentAlignment.MiddleLeft;
                var area = new Rectangle(r.X + (left ? Padding.Left : 0), r.Y, r.Width - (left ? Padding.Left : 0), r.Height);
                TextRenderer.DrawText(g, Text, Font, area, Enabled ? fg : Color.Gray, flags | TextFormatFlags.VerticalCenter |
                    (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            }

            if (_edit) {
                using var dash = new Pen(Color.White) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(dash, r);
                for (int i = 6; i <= 16; i += 5) g.DrawLine(Pens.White, r.Right - i, r.Bottom - 3, r.Right - 3, r.Bottom - i);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }

    // Page that composites its child windows, so dragging does not flicker
    class MenuPanel : Panel
    {
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }   // WS_EX_COMPOSITED
        }
    }

    // The gear window: colors and button layout
    class SettingsForm : Form
    {
        public SettingsForm(Form main, Action<bool> setEdit, Action<int> layout, Action refresh, Action reopen)
        {
            Text = "Settings";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(main.Right - 700, main.Top + 60);
            ClientSize = new Size(680, 470);
            BackColor = Ui.Shade(12); ForeColor = Color.FromArgb(215, 215, 225);

            const int L = 18, R = 356;

            void Title(string t, int x, int y) => Controls.Add(new Label {
                Text = t, Left = x, Top = y, AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });

            void Changed() { Ui.Save(); refresh(); }

            void Colors(Color accent, Color bg)
            {
                Ui.SetColors(main, accent, bg);
                BackColor = Ui.Shade(12);
                refresh();
                Invalidate(true);
            }

            SmoothButton Make(string text, int x, int y, int w, Color back)
            {
                var b = new SmoothButton { Text = text, Left = x, Top = y, Width = w, Height = 36, BackColor = back,
                    FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = Color.Gray;
                Controls.Add(b);
                return b;
            }

            // a row of color squares; "A" = automatic, "…" = pick any color
            void Swatches(string title, int y, Color[] colors, bool auto, Action<Color?> pick)
            {
                Title(title, L, y);
                int x = L - 2;
                if (auto) { Make("A", x, y + 22, 36, Ui.Shade(32)).Click += (_, _) => pick(null); x += 40; }
                foreach (var color in colors) {
                    var c = color;
                    Make("", x, y + 22, 36, c).Click += (_, _) => pick(c);
                    x += 40;
                }
                Make("…", x, y + 22, 36, Ui.Shade(32)).Click += (_, _) => {
                    using var dlg = new ColorDialog { FullOpen = true };
                    if (dlg.ShowDialog(this) == DialogResult.OK) pick(dlg.Color);
                };
            }

            Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

            Swatches("Highlight color", 12,
                new[] { C(37,99,235), C(219,39,150), C(124,58,237), C(5,150,105), C(234,88,12), C(196,38,38) },
                false, c => Colors(c!.Value, Ui.Bg));
            Swatches("Background color", 80,
                new[] { C(10,10,12), C(10,16,32), C(26,12,28), C(10,24,20), C(32,32,36) },
                false, c => Colors(Ui.Accent, c!.Value));
            Swatches("Menu button color", 148,
                new[] { C(30,30,38), C(24,44,84), C(72,24,60), C(20,60,48), C(62,36,96) },
                true, c => { Ui.S.CardColor = c?.ToArgb() ?? 0; Changed(); });
            Swatches("Menu button text color", 216,
                new[] { C(215,215,225), C(125,211,252), C(249,168,212), C(134,239,172), C(253,224,71) },
                true, c => { Ui.S.TextColor = c?.ToArgb() ?? 0; Changed(); });

            void Slider(string title, int y, float min, float max, float value, Action<float> set)
            {
                Title(title, R, y);
                var t = new TrackSlider(min, max, value) { Left = R - 6, Top = y + 22, Width = 312 };
                t.Changed += (_, _) => { set(t.FloatValue); refresh(); };
                t.MouseUp += (_, _) => Ui.Save();
                Controls.Add(t);
            }

            Slider("Corner roundness", 12, 0, 30, Ui.S.Radius, v => Ui.S.Radius = v);
            Slider("Hover animation strength", 68, 0, 2, Ui.S.HoverStrength, v => Ui.S.HoverStrength = v);
            Slider("Animation speed", 124, 0.3f, 3, Ui.S.AnimSpeed, v => Ui.S.AnimSpeed = v);
            Slider("Menu text size", 180, 9, 16, Ui.S.TextSize, v => Ui.S.TextSize = v);

            void Check(string text, int x, int y, bool value, Action<bool> set)
            {
                var box = new CheckBox { Text = text, Left = x, Top = y, Width = 160, Height = 26, Checked = value };
                box.CheckedChanged += (_, _) => { set(box.Checked); Changed(); };
                Controls.Add(box);
            }

            Check("Descriptions", R, 242, Ui.S.ShowDescriptions, v => Ui.S.ShowDescriptions = v);
            Check("Button borders", R + 164, 242, Ui.S.ShowBorders, v => Ui.S.ShowBorders = v);
            Check("Logo on start page", R, 270, Ui.S.ShowLogo, v => Ui.S.ShowLogo = v);
            Check("Snap to grid", R + 164, 270, Ui.S.Snap, v => Ui.S.Snap = v);

            Title("Layout", L, 304);
            string[] names = { "Default", "Stacked", "In a row", "Big AI" };
            for (int i = 0; i < names.Length; i++) {
                int n = i;
                Make(names[i], L - 2 + i * 162, 328, 150, Ui.Shade(32)).Click += (_, _) => layout(n);
            }

            var edit = new CheckBox { Text = "Edit mode: drag a button to move it, drag its bottom-right corner to resize",
                Left = L, Top = 376, Width = 640, Height = 26 };
            edit.CheckedChanged += (_, _) => setEdit(edit.Checked);
            Controls.Add(edit);

            Make("Reset everything to default", L - 2, 416, 636, Ui.Shade(32)).Click += (_, _) => {
                Ui.S = new UiSettings { Accent = Ui.S.Accent, Background = Ui.S.Background };
                layout(0);
                Colors(C(37,99,235), C(10,10,12));
                reopen();
            };

            FormClosed += (_, _) => { setEdit(false); Ui.Save(); };
        }
    }
}
