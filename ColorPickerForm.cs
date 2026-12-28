using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace FightClub_TC
{
    // ══════════════════════════════════════════════════════════════════
    //  ColorPickerForm  —  HSV picker: gradient square + hue bar
    //  Usage:  var f = new ColorPickerForm(initialColor);
    //          if (f.ShowDialog(owner) == DialogResult.OK) use f.SelectedColor;
    // ══════════════════════════════════════════════════════════════════
    class ColorPickerForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, int w, int l);

        // Palette
        static Color CB   => Ui.Bg;
        static Color CB2  => Ui.Shade(6);
        static Color CB3  => Ui.Shade(12);
        static Color CB4  => Ui.Shade(20);
        static Color CB5  => Ui.Shade(32);
        static Color CBRD => Ui.Shade(42);
        static readonly Color CFG  = Color.FromArgb(215, 215, 225);
        static readonly Color CFG2 = Color.FromArgb(100, 100, 118);
        static readonly Color CFG3 = Color.FromArgb(55,  55,  70);
        static Color CRED => Ui.Accent;

        const int PAD    = 16;
        const int SQ     = 220;   // gradient square size
        const int BARH   = 18;    // hue bar height
        const int THUMBR = 8;     // circle thumb radius
        const int HDR    = 40;

        // HSV state
        float _h = 0f, _s = 1f, _v = 1f;   // 0..360, 0..1, 0..1

        // Picker panels
        readonly SvPanel   _svPanel;
        readonly HueBar    _hueBar;
        readonly Panel     _preview;
        readonly Label     _rLbl, _gLbl, _bLbl, _hexLbl;

        public Color SelectedColor { get; private set; }

        public ColorPickerForm(Color initial)
        {
            SelectedColor = initial;
            RgbToHsv(initial.R / 255f, initial.G / 255f, initial.B / 255f,
                      out _h, out _s, out _v);

            FormBorderStyle = FormBorderStyle.None;
            BackColor       = CB2;
            DoubleBuffered  = true;
            ShowInTaskbar   = false;
            StartPosition   = FormStartPosition.Manual;
            int W = PAD + SQ + PAD;
            int H = HDR + PAD + SQ + PAD + BARH + PAD + 36 + PAD + 38 + PAD;
            Size = new Size(W, H);

            // ── Header ──────────────────────────────────────────────
            var hdr = new Panel { Dock = DockStyle.Top, Height = HDR, BackColor = CB2 };
            hdr.Paint += (_, e) => {
                e.Graphics.FillRectangle(new SolidBrush(CRED), 0, 0, hdr.Width, 2);
                e.Graphics.DrawLine(new Pen(CBRD), 0, HDR-1, hdr.Width, HDR-1);
            };
            hdr.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };
            var ttl = new Label { Text = "Color Picker", Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = CFG, BackColor = Color.Transparent, AutoSize = true, Left = 14, Top = 11 };
            ttl.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };
            hdr.Controls.Add(ttl);

            var bX = new SmoothButton { Text = "×", Width = 36, Height = HDR, FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent, ForeColor = CFG2,
                Font = new Font("Segoe UI", 13f), Cursor = Cursors.Hand, Left = W - 36, Top = 0 };
            bX.FlatAppearance.BorderSize = 0;
            bX.MouseEnter += (_, _) => { bX.BackColor = CRED; bX.ForeColor = Color.White; };
            bX.MouseLeave += (_, _) => { bX.BackColor = Color.Transparent; bX.ForeColor = CFG2; };
            bX.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            hdr.Controls.Add(bX);
            hdr.Resize += (_, _) => bX.Left = hdr.Width - 36;
            Controls.Add(hdr);

            // ── Body (absolute layout below header) ─────────────────
            var body = new Panel { Dock = DockStyle.Fill, BackColor = CB2 };
            Controls.Add(body);

            int y = PAD;

            // SV gradient square
            _svPanel = new SvPanel(SQ, THUMBR) { Left = PAD, Top = y, Width = SQ, Height = SQ };
            _svPanel.SV = (_s, _v);
            _svPanel.Hue = _h;
            _svPanel.Changed += (_, _) => { (_s, _v) = _svPanel.SV; UpdatePreview(); };
            body.Controls.Add(_svPanel);
            y += SQ + PAD;

            // Hue bar
            _hueBar = new HueBar(THUMBR) { Left = PAD, Top = y, Width = SQ, Height = BARH };
            _hueBar.Hue = _h;
            _hueBar.Changed += (_, _) => { _h = _hueBar.Hue; _svPanel.Hue = _h; UpdatePreview(); };
            body.Controls.Add(_hueBar);
            y += BARH + PAD;

            // Preview swatch + RGB labels row
            _preview = new Panel { Left = PAD, Top = y, Width = 40, Height = 36, BackColor = initial, Cursor = Cursors.Default };
            _preview.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, 39, 35);
            body.Controls.Add(_preview);

            int lx = PAD + 48;
            _rLbl = MkLbl("R: 000", lx, y + 2);
            _gLbl = MkLbl("G: 000", lx, y + 14);
            _bLbl = MkLbl("B: 000", lx, y + 26);
            _hexLbl = MkLbl("#000000", lx + 58, y + 10, true);
            body.Controls.AddRange(new Control[] { _rLbl, _gLbl, _bLbl, _hexLbl });
            y += 36 + PAD;

            // OK / Cancel buttons
            int bw = (SQ - 6) / 2;
            var bOk = MkBtn("Apply", CRED, Color.White, PAD, y, bw);
            bOk.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            bOk.Click += (_, _) => { SelectedColor = HsvToColor(_h, _s, _v); DialogResult = DialogResult.OK; Close(); };
            var bCx = MkBtn("Cancel", CB4, CFG2, PAD + bw + 6, y, bw);
            bCx.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            body.Controls.AddRange(new Control[] { bOk, bCx });

            // border
            Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, Width-1, Height-1);

            UpdatePreview();
        }

        Label MkLbl(string t, int x, int y, bool bold = false) =>
            new() { Text = t, Left = x, Top = y, AutoSize = true,
                Font = new Font("Consolas", bold ? 9f : 7.5f, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = CFG2, BackColor = Color.Transparent };

        Button MkBtn(string t, Color bg, Color fc, int x, int y, int w) {
            var b = new SmoothButton { Text = t, Left = x, Top = y, Width = w, Height = 30,
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fc,
                Font = new Font("Segoe UI", 9f), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0; return b;
        }

        void UpdatePreview()
        {
            var c = HsvToColor(_h, _s, _v);
            _preview.BackColor = c; _preview.Invalidate();
            _rLbl.Text = $"R: {c.R:000}";
            _gLbl.Text = $"G: {c.G:000}";
            _bLbl.Text = $"B: {c.B:000}";
            _hexLbl.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        // ── HSV helpers ──────────────────────────────────────────────
        public static Color HsvToColor(float h, float s, float v)
        {
            float r, g, b;
            if (s == 0) { r = g = b = v; }
            else {
                h = h % 360f; if (h < 0) h += 360;
                float sector = h / 60f;
                int   i  = (int)sector;
                float f  = sector - i;
                float p  = v * (1 - s);
                float q  = v * (1 - s * f);
                float t2 = v * (1 - s * (1 - f));
                switch (i) {
                    case 0: r=v; g=t2; b=p; break; case 1: r=q;  g=v;  b=p; break;
                    case 2: r=p; g=v;  b=t2;break; case 3: r=p;  g=q;  b=v; break;
                    case 4: r=t2;g=p;  b=v; break; default:r=v;  g=p;  b=q; break;
                }
            }
            return Color.FromArgb(
                (int)Math.Clamp(r*255,0,255),
                (int)Math.Clamp(g*255,0,255),
                (int)Math.Clamp(b*255,0,255));
        }

        public static void RgbToHsv(float r, float g, float b, out float h, out float s, out float v)
        {
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float delta = max - min;
            v = max;
            s = max == 0 ? 0 : delta / max;
            if (delta == 0) { h = 0; return; }
            if      (max == r) h = 60 * ((g - b) / delta % 6);
            else if (max == g) h = 60 * ((b - r) / delta + 2);
            else               h = 60 * ((r - g) / delta + 4);
            if (h < 0) h += 360;
        }
    }

    // ══════════════════════════════════════════════════════════════════
    //  SvPanel  —  Saturation / Value gradient square with circle thumb
    // ══════════════════════════════════════════════════════════════════
    class SvPanel : Panel
    {
        static Color CB4 => Ui.Shade(20);
        float _h = 0f, _s = 1f, _v = 1f;
        readonly int _r;
        Bitmap? _bmp;
        bool _drag;

        public (float s, float v) SV {
            get => (_s, _v);
            set { _s = value.s; _v = value.v; Invalidate(); }
        }

        public float Hue {
            get => _h;
            set { _h = value; RebuildBmp(); Invalidate(); }
        }

        public event EventHandler? Changed;

        public SvPanel(int size, int thumbR) {
            _r = thumbR; Width = size; Height = size;
            DoubleBuffered = true; Cursor = Cursors.Cross;
            MouseDown += (_, e) => { _drag = true; SetFromPoint(e.X, e.Y); };
            MouseMove += (_, e) => { if (_drag) SetFromPoint(e.X, e.Y); };
            MouseUp   += (_, _) => _drag = false;
            Resize    += (_, _) => { RebuildBmp(); Invalidate(); };
            Paint     += (_, e) => Draw(e.Graphics);
        }

        void RebuildBmp()
        {
            if (Width < 4 || Height < 4) return;
            _bmp?.Dispose();
            _bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            var hueColor = ColorPickerForm.HsvToColor(_h, 1f, 1f);
            using var g = Graphics.FromImage(_bmp);
            // White → HueColor  (left→right)
            using var hGrad = new LinearGradientBrush(new Point(0,0), new Point(Width,0), Color.White, hueColor);
            g.FillRectangle(hGrad, 0, 0, Width, Height);
            // Transparent → Black  (top→bottom)
            using var vGrad = new LinearGradientBrush(new Point(0,0), new Point(0,Height), Color.Transparent, Color.Black);
            g.FillRectangle(vGrad, 0, 0, Width, Height);
        }

        void Draw(Graphics g)
        {
            if (_bmp == null) RebuildBmp();
            if (_bmp != null) g.DrawImageUnscaled(_bmp, 0, 0);
            // circle thumb
            int tx = (int)(_s * (Width  - 1));
            int ty = (int)((1 - _v) * (Height - 1));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawEllipse(new Pen(Color.Black, 2f), tx - _r, ty - _r, _r*2, _r*2);
            g.DrawEllipse(new Pen(Color.White, 1.5f), tx - _r + 1, ty - _r + 1, _r*2 - 2, _r*2 - 2);
        }

        void SetFromPoint(int x, int y)
        {
            _s = Math.Clamp((float)x / Math.Max(1, Width  - 1), 0f, 1f);
            _v = 1f - Math.Clamp((float)y / Math.Max(1, Height - 1), 0f, 1f);
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // ══════════════════════════════════════════════════════════════════
    //  HueBar  —  rainbow gradient bar with thumb
    // ══════════════════════════════════════════════════════════════════
    class HueBar : Panel
    {
        float _h = 0f;
        readonly int _r;
        Bitmap? _bmp;
        bool _drag;

        public float Hue {
            get => _h;
            set { _h = Math.Clamp(value, 0f, 359.99f); Invalidate(); }
        }

        public event EventHandler? Changed;

        public HueBar(int thumbR) {
            _r = thumbR; DoubleBuffered = true; Cursor = Cursors.Hand;
            MouseDown += (_, e) => { _drag = true; SetFromX(e.X); };
            MouseMove += (_, e) => { if (_drag) SetFromX(e.X); };
            MouseUp   += (_, _) => _drag = false;
            Resize    += (_, _) => { RebuildBmp(); Invalidate(); };
            Paint     += (_, e) => Draw(e.Graphics);
        }

        void RebuildBmp()
        {
            if (Width < 4 || Height < 4) return;
            _bmp?.Dispose();
            _bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(_bmp);
            // draw 6-stop rainbow
            var stops = new Color[] {
                ColorPickerForm.HsvToColor(0,   1f, 1f),
                ColorPickerForm.HsvToColor(60,  1f, 1f),
                ColorPickerForm.HsvToColor(120, 1f, 1f),
                ColorPickerForm.HsvToColor(180, 1f, 1f),
                ColorPickerForm.HsvToColor(240, 1f, 1f),
                ColorPickerForm.HsvToColor(300, 1f, 1f),
                ColorPickerForm.HsvToColor(360, 1f, 1f),
            };
            float segW = (float)Width / (stops.Length - 1);
            for (int i = 0; i < stops.Length - 1; i++) {
                using var br = new LinearGradientBrush(
                    new PointF(i * segW, 0), new PointF((i+1) * segW, 0),
                    stops[i], stops[i+1]);
                g.FillRectangle(br, i * segW, 0, segW + 1, Height);
            }
        }

        void Draw(Graphics g)
        {
            if (_bmp == null) RebuildBmp();
            if (_bmp != null) g.DrawImageUnscaled(_bmp, 0, 0);
            int tx = (int)(_h / 360f * (Width - 1));
            int cy = Height / 2;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(new SolidBrush(Color.FromArgb(50, 50, 60)), tx - _r, cy - _r, _r*2, _r*2);
            g.DrawEllipse(new Pen(Color.White, 1.5f), tx - _r + 1, cy - _r + 1, _r*2 - 2, _r*2 - 2);
        }

        void SetFromX(int x)
        {
            _h = Math.Clamp((float)x / Math.Max(1, Width - 1) * 360f, 0f, 359.99f);
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
