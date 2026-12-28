using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FightClub_TC
{
    public class MainForm : Form
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, int w, int l);
        void Drag() { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); }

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
        static readonly Color CGRN = Color.FromArgb(48,  160, 80);

        const int HDR  = 48;
        const int SIDE = 210;   // left sidebar
        const int TIMEH= 44;    // time bar

        // Slide
        Panel   _clip  = null!;
        Panel[] _pg    = null!;

        // ── 120fps slide animation ────────────────────────────────────
        int    _curPage    = 0;
        int    _slideFrom  = 0;
        int    _slideTo    = 0;
        double _slidePos   = 0.0;   // current interpolated position (0..N)
        double _slideVel   = 0.0;   // spring velocity
        bool   _sliding    = false;
        readonly System.Windows.Forms.Timer _slideTmr = new() { Interval = 8 }; // ~120fps

        // IO
        Toast  _toast   = null!;
        Label  _fileLbl = null!;
        bool   _xmlLoaded;
        Panel  _hdr     = null!;   // main header panel

        // Coloring state
        int    _selTime = -1;
        int    _selCat  = 0;
        string _selWx   = "EXTRASUNNY";
        Panel  _cardArea = null!;
        Button[] _tBtns  = Array.Empty<Button>();
        Button[] _catBtns = Array.Empty<Button>();


        // Overlay buttons (Back + Save) live on _clip, shown only on pg2/pg3
        Button _oBBack = null!, _oBSave = null!;

        // ─────────────────────────────────────────────────────────────
        public MainForm(Point? _a = null, Size? _b = null)
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = CB; DoubleBuffered = true; ShowInTaskbar = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            MinimumSize = new Size(900, 580);

            var scr = Screen.PrimaryScreen!.WorkingArea;
            Size = new Size(1140, 720);
            Location = new Point(scr.Left + (scr.Width - Width) / 2,
                                 scr.Top  + (scr.Height - Height) / 2);
            Opacity = 0;
            _toast = new Toast(this);
            Build();

            var ft = new System.Windows.Forms.Timer { Interval = 8 }; // ~120fps fade in
            int ff = 0;
            ft.Tick += (_, _) => { Opacity = Math.Min(1.0, ++ff / 24.0); if (ff >= 24) { ft.Stop(); ft.Dispose(); Opacity = 1; } };
            Load += (_, _) => { ft.Start(); TryAutoDetect(); };
            Shown += (_, _) => {
                int w = _clip.Width, h = _clip.Height;
                foreach (var p in _pg) { p.SetBounds(0, 0, w, h); p.PerformLayout(); }
                for (int i = 1; i < _pg.Length; i++) _pg[i].Visible = false;
                _pg[0].Visible = true;
            };
            _slideTmr.Tick += OnSlide;
        }

        // ─────────────────────────────────────────────────────────────
        void Build()
        {
            // Header
            _hdr = new Panel { Dock = DockStyle.Top, Height = HDR, BackColor = CB2 };
            var hdr = _hdr;
            hdr.Paint += (_, e) => {
                e.Graphics.FillRectangle(new SolidBrush(CRED), 0, 0, hdr.Width, 3);
                e.Graphics.DrawLine(new Pen(CBRD), 0, HDR - 1, hdr.Width, HDR - 1);
            };
            hdr.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Drag(); };

            var mini = Logo("logo.png", 14, 6, 36, 39);
            mini.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Drag(); };
            hdr.Controls.Add(mini);

            var ttl = new Label { Text = "Fight Club",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = CFG,
                BackColor = Color.Transparent, AutoSize = true, Left = 58, Top = 14 };
            ttl.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Drag(); };
            hdr.Controls.Add(ttl);

            var bX = WBtn("×", CRED); bX.Click += (_, _) => Close();
            var bN = WBtn("−", CB4);  bN.Click += (_, _) => WindowState = FormWindowState.Minimized;
            var bS = WBtn("⚙", CB4); bS.Click += (_, _) => OpenSettings();
            hdr.Controls.Add(bX); hdr.Controls.Add(bN); hdr.Controls.Add(bS);
            hdr.Resize += (_, _) => { bX.Left = hdr.Width - 52; bN.Left = hdr.Width - 104; bS.Left = hdr.Width - 156; };
            Controls.Add(hdr);

            // Clip
            _clip = new Panel { Dock = DockStyle.Fill, BackColor = CB };
            EnableDoubleBuffer(_clip);
            Controls.Add(_clip);
            _clip.BringToFront();
            _pg = new Panel[5];
            for (int i = 0; i < 5; i++) {
                _pg[i] = i == 1 ? new MenuPanel { BackColor = CB, Top = 0 } : new Panel { BackColor = CB, Top = 0 };
                EnableDoubleBuffer(_pg[i]);
                _clip.Controls.Add(_pg[i]);
            }
            _clip.Resize += (_, _) => {
                int w = _clip.Width, h = _clip.Height;
                foreach (var p in _pg) if (p.Visible) p.SetBounds(0, 0, w, h);
                _animCanvas?.SetBounds(0, 0, w, h);
            };

            BuildPg0(); BuildPg1(); BuildPg2(); BuildPg4(); BuildPg6();

            // Back + Save inside the header panel
            _oBSave = Btn("Save", CRED, Color.White, 0, 10, 70, 28);
            _oBSave.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _oBSave.Click += (_, _) => DoSave();

            _oBBack = Btn("← Back", CB3, CFG2, 0, 10, 84, 28);
            _oBBack.FlatAppearance.BorderColor = CBRD;
            _oBBack.FlatAppearance.BorderSize  = 1;
            _oBBack.Click += (_, _) => GoPage(1);

            _oBSave.Visible = false;
            _oBBack.Visible = false;

            _hdr.Controls.Add(_oBSave);
            _hdr.Controls.Add(_oBBack);

            void PosOverlay() {
                _oBSave.Left = _hdr.Width - 156 - 86;
                _oBBack.Left = _hdr.Width - 156 - 182;
            }
            _hdr.Resize += (_, _) => PosOverlay();
            PosOverlay();

            Reposition(0); _slidePos = 0;
            // Show only first page at startup
            for (int i = 0; i < _pg.Length; i++) { _pg[i].SetBounds(0,0,_clip.Width,_clip.Height); _pg[i].Visible = (i==0); }
            GoPage(0, false);
        }

        readonly System.Collections.Generic.List<(SmoothButton b, Rectangle def)> _menu = new();
        SettingsForm? _settings;

        PictureBox? _bigLogo;

        void OpenSettings()
        {
            if (_settings != null && !_settings.IsDisposed) { _settings.Activate(); return; }
            _settings = new SettingsForm(this,
                on => {
                    foreach (var m in _menu) m.b.EditMode = on;
                    if (on) GoPage(1);
                },
                ApplyLayout,
                () => {
                    if (_bigLogo != null) _bigLogo.Visible = Ui.S.ShowLogo;
                    foreach (var m in _menu) m.b.Invalidate();
                },
                () => BeginInvoke(new Action(() => { _settings?.Close(); OpenSettings(); })));
            _settings.Show(this);
        }

        // Ready-made positions for the menu buttons (same order as they were created)
        void ApplyLayout(int n)
        {
            Rectangle[]? set = n switch {
                1 => new[] { new Rectangle(330, 130, 480, 120), new Rectangle(330, 270, 480, 120), new Rectangle(330, 410, 480, 120) },
                2 => new[] { new Rectangle(180, 200, 250, 170), new Rectangle(445, 200, 250, 170), new Rectangle(710, 200, 250, 170) },
                3 => new[] { new Rectangle(180, 140, 500, 280), new Rectangle(700, 140, 260, 130), new Rectangle(700, 290, 260, 130) },
                _ => null
            };
            Ui.S.Buttons.Clear();
            string[] keys = { "ai", "sky", "props" };
            for (int i = 0; i < _menu.Count; i++) {
                var r = set == null ? _menu[i].def : set[i];
                _menu[i].b.Bounds = r;
                if (set != null) Ui.S.Buttons[keys[i]] = new[] { r.X, r.Y, r.Width, r.Height };
            }
            Ui.Save();
            GoPage(1);
        }

        // Enable WinForms double buffering on any Panel via reflection
        // Enable double buffering via reflection (works on Panel)
        static void EnableDoubleBuffer(Panel p)
        {
            typeof(Panel).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(p, true);
        }

        // ── Bitmap-based slide animation — zero flicker ───────────────
        // Instead of moving actual panels (which causes WinForms repaint storms),
        // we render both pages to bitmaps and draw them side-by-side on a canvas.
        Panel?   _animCanvas;   // overlay panel that draws the transition
        Bitmap?  _bmFrom;
        Bitmap?  _bmTo;

        void Reposition(double pos)
        {
            // Only called for instant jumps (no animation)
            int w = _clip.Width;
            for (int i = 0; i < _pg.Length; i++)
                _pg[i].Left = i == (int)Math.Round(pos) ? 0 : -w * 2;
        }

        void GoPage(int to, bool anim = true)
        {
            bool showSave = (to == 2 || to == 3);
            bool showBack = (to == 2 || to == 3 || to == 4 || to == 5 || to == 6);
            if (_oBBack != null) {
                _oBBack.Visible = showBack;
                _oBSave.Visible = showSave;
                if (showBack || showSave) {
                    _oBSave.Left = _hdr.Width - 156 - 86;
                    _oBBack.Left = _hdr.Width - 156 - 182;
                }
            }

            int from = _curPage;
            _curPage = to;

            if (!anim || from == to || _clip.Width < 1 || _clip.Height < 1) {
                // Instant: hide all, show target
                for (int i = 0; i < _pg.Length; i++)
                    _pg[i].Visible = (i == to);
                _pg[to].Left = 0;
                return;
            }

            // Direction: +1 = slide left (forward), -1 = slide right (back)
            int dir = to > from ? 1 : -1;

            // Render both pages to bitmaps
            int w = _clip.Width, h = _clip.Height;
            _bmFrom?.Dispose(); _bmTo?.Dispose();
            _bmFrom = RenderPage(_pg[from], w, h);
            // Make dest page ready (positioned off-screen, briefly visible for rendering)
            _pg[to].SetBounds(0, 0, w, h);
            _pg[to].Visible = true;
            _bmTo = RenderPage(_pg[to], w, h);
            // Hide both real pages — canvas will draw
            for (int i = 0; i < _pg.Length; i++) _pg[i].Visible = false;

            // Create/reset canvas overlay
            if (_animCanvas == null) {
                _animCanvas = new Panel { BackColor = Color.Transparent };
                EnableDoubleBuffer(_animCanvas);
                _animCanvas.Paint += OnCanvasPaint;
                _clip.Controls.Add(_animCanvas);
            }
            _animCanvas.SetBounds(0, 0, w, h);
            _animCanvas.BringToFront();
            _animCanvas.Visible = true;
            _animCanvas.Tag = (dir, 0.0, (double)w); // dir, progress, width

            _slideFrom = from;
            _slideTo   = to;
            _slidePos  = 0.0;
            _slideVel  = 0.0;
            _sliding   = true;
            _slideTmr.Start();
        }

        static Bitmap RenderPage(Panel pg, int w, int h)
        {
            var bm = new Bitmap(w, h);
            try { pg.DrawToBitmap(bm, new Rectangle(0, 0, w, h)); }
            catch { using var g = Graphics.FromImage(bm); g.Clear(Color.FromArgb(10,10,12)); }
            return bm;
        }

        void OnCanvasPaint(object? s, PaintEventArgs e)
        {
            if (_animCanvas?.Tag is not (int dir, double prog, double w)) return;
            if (_bmFrom == null || _bmTo == null) return;

            var g = e.Graphics;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode   = System.Drawing.Drawing2D.PixelOffsetMode.None;

            int iw = (int)w;
            int h2 = _animCanvas.Height;

            // offset: how far "to" has slid in from the side
            int offset = (int)(prog * iw);

            if (dir > 0) {
                // Forward: from slides left, to slides in from right
                g.DrawImage(_bmFrom, -offset, 0, iw, h2);
                g.DrawImage(_bmTo,   iw - offset, 0, iw, h2);
            } else {
                // Back: from slides right, to slides in from left
                g.DrawImage(_bmFrom, offset, 0, iw, h2);
                g.DrawImage(_bmTo,   offset - iw, 0, iw, h2);
            }
        }

        void OnSlide(object? s, EventArgs e)
        {
            if (!_sliding) { _slideTmr.Stop(); return; }

            // Ease-out cubic — fast start, smooth stop, no bounce
            _slidePos += (1.0 - _slidePos) * 0.18;

            if (_animCanvas != null) {
                int dir = _slideTo > _slideFrom ? 1 : -1;
                _animCanvas.Tag = (dir, _slidePos, (double)(_clip.Width));
                _animCanvas.Invalidate();
            }

            // Done when close enough to 1.0
            if (1.0 - _slidePos < 0.0008) {
                _slidePos = 1.0;
                _sliding  = false;
                _slideTmr.Stop();

                // Hide canvas, show real destination page
                if (_animCanvas != null) _animCanvas.Visible = false;
                _bmFrom?.Dispose(); _bmFrom = null;
                _bmTo?.Dispose();   _bmTo   = null;
                for (int i = 0; i < _pg.Length; i++) _pg[i].Visible = (i == _slideTo);
                _pg[_slideTo].SetBounds(0, 0, _clip.Width, _clip.Height);
            }
        }

        Button WBtn(string t, Color hov) {
            var b = new SmoothButton { Text = t, Width = 40, Height = 34, FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent, ForeColor = CFG2, Font = new Font("Segoe UI", 13f), Cursor = Cursors.Hand, Top = 8 };
            b.FlatAppearance.BorderSize = 0;
            b.MouseEnter += (_, _) => { b.BackColor = hov; b.ForeColor = Color.White; };
            b.MouseLeave += (_, _) => { b.BackColor = Color.Transparent; b.ForeColor = CFG2; };
            return b;
        }

        static Button Btn(string t, Color bg, Color fc, int x, int y, int w, int h, float fs = 9f) {
            var b = new SmoothButton { Text = t, Left = x, Top = y, Width = w, Height = h,
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fc,
                Font = new Font("Segoe UI", fs), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0; return b;
        }

        static PictureBox Logo(string name, int x, int y, int w, int h)
        {
            using var s = typeof(MainForm).Assembly.GetManifestResourceStream("FightClub_TC." + name)!;
            return new PictureBox { Image = new Bitmap(s), SizeMode = PictureBoxSizeMode.Zoom,
                Left = x, Top = y, Width = w, Height = h, BackColor = Color.Transparent };
        }

        static Label Lbl(string t, Font f, Color c, int x, int y, int w = 0) =>
            new() { Text = t, Font = f, ForeColor = c, BackColor = Color.Transparent,
                    AutoSize = w == 0, Left = x, Top = y, Width = w == 0 ? 10 : w };

        // ─────────────────────────────────────────────────────────────
        // PAGE 0 — XML Picker
        // ─────────────────────────────────────────────────────────────
        void BuildPg0()
        {
            var pg = _pg[0];
            var card = new Panel { Width = 540, Height = 475, BackColor = CB };
            void Pos() { card.Left = (pg.Width - card.Width) / 2; card.Top = (pg.Height - card.Height) / 2; }
            pg.Resize += (_, _) => Pos(); pg.Controls.Add(card);

            _bigLogo = Logo("logo.png", 180, 0, 180, 170);
            _bigLogo.Visible = Ui.S.ShowLogo;
            card.Controls.Add(_bigLogo);

            int y = 180;
            card.Controls.Add(Lbl("Select your timecycle XML file", new Font("Segoe UI", 15f, FontStyle.Bold), CFG, 0, y)); y += 42;
            card.Controls.Add(Lbl("FiveM.app → citizen → common → data → timecycle", new Font("Segoe UI", 9f), CFG2, 0, y)); y += 32;

            var box = new Panel { Left = 0, Top = y, Width = 540, Height = 36, BackColor = CB3 };
            box.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, box.Width-1, box.Height-1);
            _fileLbl = new Label { Text = "No file selected...", Font = new Font("Consolas", 8.5f), ForeColor = CFG3,
                BackColor = Color.Transparent, AutoSize = false, Left = 10, Top = 9, Width = 520, Height = 18, TextAlign = ContentAlignment.MiddleLeft };
            box.Controls.Add(_fileLbl); card.Controls.Add(box); y += 48;

            var brow = Btn("Browse for XML file...", CB4, CFG2, 0, y, 240, 34);
            brow.FlatAppearance.BorderColor = CBRD; brow.FlatAppearance.BorderSize = 1;
            brow.Click += (_, _) => BrowseXml(); card.Controls.Add(brow); y += 50;
            card.Controls.Add(new Panel { Left = 0, Top = y, Width = 540, Height = 1, BackColor = CBRD }); y += 14;

            var cont = Btn("Continue  →", CRED, Color.White, 0, y, 540, 46, 11f);
            cont.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            cont.MouseEnter += (_, _) => cont.BackColor = Ui.AccentHover;
            cont.MouseLeave += (_, _) => cont.BackColor = CRED;
            cont.Click += (_, _) => { if (!_xmlLoaded) { _toast.Show("Select an XML file first!", CRED); return; } GoPage(1); };
            card.Controls.Add(cont);
        }

        // ─────────────────────────────────────────────────────────────
        // PAGE 1 — Menu
        // ─────────────────────────────────────────────────────────────
        void BuildPg1()
        {
            var pg = _pg[1];

            pg.Controls.Add(Lbl("What do you want to do?",
                new Font("Segoe UI", 15f, FontStyle.Bold), CFG, 180, 60));
            pg.Controls.Add(Lbl("Choose a category",
                new Font("Segoe UI", 9f), CFG2, 180, 96));

            SmoothButton MakeCard(string key, string title, string sub, Rectangle def, Color? accent = null) {
                var b = new SmoothButton {
                    Card = true, Sub = sub, Text = title, Stripe = accent,
                    FlatStyle = FlatStyle.Flat, BackColor = CB3, ForeColor = CFG,
                    Font = new Font("Segoe UI", 11f, FontStyle.Bold), Cursor = Cursors.Hand,
                    Bounds = Ui.S.Buttons.TryGetValue(key, out var v) && v.Length == 4
                        ? new Rectangle(v[0], v[1], v[2], v[3]) : def
                };
                b.FlatAppearance.BorderColor = CBRD;
                b.FlatAppearance.BorderSize  = 1;
                b.Moved += () => { Ui.S.Buttons[key] = new[] { b.Left, b.Top, b.Width, b.Height }; Ui.Save(); };
                _menu.Add((b, def));
                pg.Controls.Add(b);
                return b;
            }

            var aiCard = MakeCard("ai", "🖼  Sky Match",
                "Upload a sky picture and copy its sky and cloud colors",
                new Rectangle(180, 136, 780, 120));
            aiCard.Click += (_, _) => OpenAiSky();

            var bC = MakeCard("sky", "Sky Colors",
                "Manual sky, fog & cloud color editing per time slot",
                new Rectangle(180, 272, 382, 130));
            bC.Click += (_, _) => { _selTime = -1; BuildCards(); GoPage(2); };

            var bProp = MakeCard("props", "🌿  Prop Manager",
                "Remove/restore trees, grass & water in FiveM citizen folder",
                new Rectangle(578, 272, 382, 130));
            bProp.Click += (_, _) => {
                if (_propMainPanel != null && _propMainPanel.Visible && !string.IsNullOrEmpty(_propCitizenPath)) {
                    PropManagerRefreshStatus();
                }
                GoPage(4);
            };

            var back = Btn("← Back", CB3, CFG2, 0, 10, 80, 28);
            back.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            pg.Resize += (_, _) => back.Left = pg.Width - 96;
            back.Left = 1100 - 96;
            back.Click += (_, _) => GoPage(0);
            pg.Controls.Add(back);
        }

        // ─────────────────────────────────────────────────────────────
        // PAGE 2 — Sky Coloring  (card grid)
        void BuildPg2()
        {
            var pg = _pg[2];
            var preview = new LivePreview(() => (_selWx, _selTime));
            pg.Controls.Add(preview);

            // All panels manually positioned — NO dock
            var tBar2 = new Panel { BackColor = CB2 };
            tBar2.Paint += (_, e) => {
                e.Graphics.FillRectangle(new SolidBrush(CRED), 0, 0, tBar2.Width, 2);
                e.Graphics.DrawLine(new Pen(CBRD), 0, TIMEH - 1, tBar2.Width, TIMEH - 1);
            };
            _tBtns = MakeTimeBtns(tBar2, (slot) => { _selTime = slot; BuildCards(); });

            _wxBox = new ComboBox { Left = 800, Top = 10, Width = 170, DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CB3, ForeColor = CFG, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9f) };
            tBar2.Controls.Add(new Label { Text = "Cycle", Left = 744, Top = 14, AutoSize = true, ForeColor = CFG2, BackColor = Color.Transparent });
            tBar2.Controls.Add(_wxBox);
            pg.VisibleChanged += (_, _) => { if (pg.Visible && _xmlLoaded && _wxBox.Items.Count == 0) PickCycle(); };
            _wxBox.SelectionChangeCommitted += (_, _) => { _selWx = (string)_wxBox.SelectedItem!; BuildCards(); };

            var side = new Panel { BackColor = CB2 };
            side.Paint += (_, e) => e.Graphics.DrawLine(new Pen(CBRD), SIDE-1, 0, SIDE-1, side.Height);

            side.Controls.Add(new Panel { Left=0, Top=0, Width=SIDE, Height=36, BackColor=CB2 });
            ((Panel)side.Controls[0]).Controls.Add(
                Lbl("COLOR PARAMETERS", new Font("Segoe UI", 7f, FontStyle.Bold), CFG3, 12, 12));

            _catBtns = new Button[K.CAT_NAMES.Length];
            for (int ci = 0; ci < K.CAT_NAMES.Length; ci++) {
                int cap = ci;
                var cb = new SmoothButton {
                    Text = K.CATS[ci].icon + "  " + K.CAT_NAMES[ci],
                    Left = 0, Top = 36 + ci * 38, Width = SIDE - 1, Height = 38,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = ci == 0 ? CB3 : Color.Transparent,
                    ForeColor = ci == 0 ? CFG  : CFG2,
                    Font = new Font("Segoe UI", 9f), Cursor = Cursors.Hand,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(14, 0, 0, 0)
                };
                cb.FlatAppearance.BorderSize = 0;
                cb.FlatAppearance.MouseOverBackColor = CB3;
                cb.Click += (_, _) => {
                    _selCat = cap;
                    foreach (var b in _catBtns) { b.BackColor = Color.Transparent; b.ForeColor = CFG2; }
                    _catBtns[cap].BackColor = CB3; _catBtns[cap].ForeColor = CFG;
                    BuildCards();
                };
                _catBtns[ci] = cb;
                side.Controls.Add(cb);
            }

            // Sky Match button in sidebar
            var aiSideBtn = new SmoothButton {
                Text = "🖼  Sky Match",
                Left = 8, Top = 36 + K.CAT_NAMES.Length * 38 + 16, Width = SIDE - 17, Height = 36,
                FlatStyle = FlatStyle.Flat, BackColor = CB3,
                ForeColor = Color.FromArgb(0, 184, 212),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter
            };
            aiSideBtn.FlatAppearance.BorderColor = Color.FromArgb(0, 184, 212);
            aiSideBtn.FlatAppearance.BorderSize  = 1;
            aiSideBtn.FlatAppearance.MouseOverBackColor = CB4;
            aiSideBtn.Click += (_, _) => OpenAiSky();
            side.Controls.Add(aiSideBtn);

            _cardArea = new Panel { BackColor = CB, AutoScroll = true };
            _cardArea.Resize += (_, _) => LayoutCards();

            var disc2 = new Panel { BackColor = CB2, Height = 30 };
            disc2.Paint += (_, e) => e.Graphics.DrawLine(new Pen(CBRD), 0, 0, disc2.Width, 0);
            var lnk2 = new Label {
                Text = "Fight Club",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Underline),
                ForeColor = CFG2, BackColor = Color.Transparent,
                AutoSize = true, Cursor = Cursors.Hand, Top = 7
            };
            lnk2.MouseEnter += (_, _) => lnk2.ForeColor = CFG;
            lnk2.MouseLeave += (_, _) => lnk2.ForeColor = CFG2;
            
            disc2.Controls.Add(lnk2);

            pg.Controls.Add(tBar2);
            pg.Controls.Add(side);
            pg.Controls.Add(_cardArea);
            pg.Controls.Add(disc2);

            pg.Resize += (_, _) => {
                int w = Math.Max(100, pg.Width);
                int h = Math.Max(100, pg.Height);
                tBar2.SetBounds(0, 0, w, TIMEH);
                side.SetBounds(0, TIMEH, SIDE, h - TIMEH);
                _cardArea.SetBounds(SIDE, TIMEH, Math.Max(10, w - SIDE - preview.Width), Math.Max(10, h - TIMEH - 30));
                preview.SetBounds(w - preview.Width, TIMEH, preview.Width, Math.Max(10, h - TIMEH - 30));
                disc2.SetBounds(SIDE, h - 30, w - SIDE, 30);
                lnk2.Left = Math.Max(0, (disc2.Width - lnk2.Width) / 2);
            };
        }

        Button[] MakeTimeBtns(Panel bar, Action<int> onClick)
        {
            var allT = new[] { "All Day" }.Concat(K.TIMES).ToArray();
            var btns = new Button[allT.Length];
            int bx = 8;
            for (int i = 0; i < allT.Length; i++) {
                int slot = i == 0 ? -1 : i - 1;
                bool isAll = i == 0;
                var tb = new SmoothButton {
                    Text = allT[i], Left = bx, Top = 9,
                    Width = isAll ? 58 : 48, Height = 26,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = isAll ? CRED : CB4,
                    ForeColor = isAll ? Color.White : CFG2,
                    Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand
                };
                tb.FlatAppearance.BorderSize = 0;
                tb.FlatAppearance.MouseOverBackColor = CB5;
                int cs = slot, ci2 = i;
                var localBtns = btns;
                tb.Click += (_, _) => {
                    foreach (var b in localBtns) { b.BackColor = CB4; b.ForeColor = CFG2; }
                    localBtns[ci2].BackColor = CRED; localBtns[ci2].ForeColor = Color.White;
                    onClick(cs);
                };
                btns[i] = tb;
                bar.Controls.Add(tb);
                bx += isAll ? 62 : 52;
            }
            return btns;
        }

        void BuildCards()
        {
            _cardArea.SuspendLayout();
            foreach (Control c in _cardArea.Controls.Cast<Control>().ToArray()) c.Dispose();
            _cardArea.Controls.Clear();

            foreach (var (dn, tag) in K.CATS[_selCat].pars) {
                var card = new ColorCard(dn, tag, _selWx, _selTime, this);
                _cardArea.Controls.Add(card);
            }
            LayoutCards();
            _cardArea.ResumeLayout();
        }

        void LayoutCards()
        {
            const int GAP = 10, PAD = 12;
            int aW = _cardArea.ClientSize.Width;
            if (aW < 100) return;
            int cols  = Math.Max(1, (aW - PAD) / (ColorCard.CW + GAP));
            int cardW = (aW - PAD - GAP * (cols - 1)) / cols;
            int col = 0, row = 0;
            foreach (Control c in _cardArea.Controls) {
                c.Width = cardW;
                c.Left  = PAD + col * (cardW + GAP);
                c.Top   = PAD + row * (ColorCard.CH + GAP);
                col++;
                if (col >= cols) { col = 0; row++; }
            }
        }


        // ─────────────────────────────────────────────────────────────
        static readonly HashSet<string> _excludedXml = new(StringComparer.OrdinalIgnoreCase) {
            "timecycle_mods_1.xml","timecycle_mods_2.xml","timecycle_mods_3.xml","timecycle_mods_4.xml"
        };

        static bool IsValidTimecycleXml(string path) =>
            !_excludedXml.Contains(Path.GetFileName(path));

        void TryAutoDetect()
        {
            try {
                var roots = FiveM.FindAll();
                if (roots.Count > 0) {
                    AppState.Base = roots[0];
                    // Try fightclub_custom.xml first, then any unique-named xml in timecycle folder
                    string tcDir = Path.Combine(roots[0], "citizen", "common", "data", "timecycle");
                    string fightclub  = Path.Combine(tcDir, "fightclub_custom.xml");
                    string? found = null;
                    if (File.Exists(fightclub)) {
                        found = fightclub;
                    } else if (Directory.Exists(tcDir)) {
                        found = Directory.GetFiles(tcDir, "*.xml")
                            .Where(IsValidTimecycleXml)
                            .FirstOrDefault();
                    }
                    if (found != null) {
                        AppState.XmlP = found;
                        XmlEngine.Load(File.ReadAllText(found));
                        _xmlLoaded = true; PickCycle();
                        _fileLbl.Text = found;
                        _fileLbl.ForeColor = CFG;
                    }
                }
            } catch { }
        }

        ComboBox? _wxBox;

        // choose a cycle that the opened file really contains
        void PickCycle()
        {
            var names = Regex.Matches(File.ReadAllText(AppState.XmlP), "<cycle\\s+name=\"(\\w+)\"")
                .Select(m => m.Groups[1].Value).Distinct().ToArray();
            if (names.Length == 0) {
                _xmlLoaded = false;
                MessageBox.Show(this, Path.GetFileName(AppState.XmlP) + " has no timecycle entries to edit.\n" +
                    "Open a timecycle XML file.", "Invalid timecycle");
                return;
            }
            if (!names.Contains(_selWx)) _selWx = names[0];
            if (_aiWxCombo != null) {
                _aiWxCombo.Items.Clear();
                _aiWxCombo.Items.AddRange(names);
                _aiWxCombo.SelectedItem = _selWx;
            }
            if (_wxBox == null) return;
            _wxBox.Items.Clear();
            _wxBox.Items.AddRange(names);
            _wxBox.SelectedItem = _selWx;
            BuildCards();
        }

        void BrowseXml()
        {
            string init = "";
            if (!string.IsNullOrEmpty(AppState.Base)) { var tc = Path.Combine(AppState.Base,"citizen","common","data","timecycle"); init = Directory.Exists(tc) ? tc : AppState.Base; }
            if (string.IsNullOrEmpty(init)) { var loc = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? ""; var d = Path.Combine(loc,"FiveM","FiveM.app","citizen","common","data","timecycle"); if (Directory.Exists(d)) init = d; }
            using var dlg = new OpenFileDialog { Title = "Select timecycle XML", Filter = "XML Files|*.xml|All Files|*.*", InitialDirectory = init };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (!IsValidTimecycleXml(dlg.FileName)) {
                MessageBox.Show("Please select a custom-named XML file.\nFiles like timecycle_mods_1.xml cannot be used.", "Invalid File", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            AppState.XmlP = dlg.FileName; _fileLbl.Text = dlg.FileName; _fileLbl.ForeColor = CFG;
            var parts = dlg.FileName.Split(Path.DirectorySeparatorChar);
            int idx = Array.IndexOf(parts, "FiveM.app");
            if (idx > 0) AppState.Base = string.Join(Path.DirectorySeparatorChar.ToString(), parts[..(idx+1)]);
            try { XmlEngine.Load(File.ReadAllText(dlg.FileName)); _xmlLoaded = true; PickCycle(); }
            catch (Exception ex) { MessageBox.Show("Failed:\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); _xmlLoaded = false; }
        }

        void DoSave()
        {
            if (!_xmlLoaded || !File.Exists(AppState.XmlP)) { _toast.Show("No XML loaded!", CRED); return; }
            if (!Regex.IsMatch(File.ReadAllText(AppState.XmlP), $"<cycle\\s+name=\"{_selWx}\"")) {
                MessageBox.Show(this, $"{Path.GetFileName(AppState.XmlP)} has no '{_selWx}' cycle.\nPick a cycle this file contains.", "Nothing saved");
                return;
            }
            try {
                // 1. Save to the loaded XML file
                string xml = XmlEngine.Save(File.ReadAllText(AppState.XmlP), _selWx, _selTime);
                File.WriteAllText(AppState.XmlP, xml);


                string info = $"Saved  ✓  Cycle: {_selWx}";
                if (_selTime >= 0 && _selTime < K.TIMES.Length) info += $"  Time: {K.TIMES[_selTime]}";
                else info += "  Time: All Day";
                _toast.Show(info + "  —  Restart FiveM", CGRN);
                Deploy.ToCitizen(this, AppState.XmlP);
            }
            catch (UnauthorizedAccessException) { if (MessageBox.Show("Access denied. Restart as admin?", "Permission", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes) Installer.RelaunchAsAdmin(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void OpenAiSky()
        {
            if (!_xmlLoaded) { _toast.Show("Load an XML file first!", CRED); return; }
            GoPage(3);
        }

        // ─────────────────────────────────────────────────────────────
        // PAGE 4 — Sky Color Matcher (inline)
        // ─────────────────────────────────────────────────────────────
        readonly Dictionary<string, Color> _aiPalette = new();
        Bitmap?  _aiImg;
        Panel    _aiDropZone    = null!;
        Panel    _aiPreview     = null!;
        Label    _aiStatus      = null!;
        Panel    _aiSwatchPanel = null!;
        ComboBox _aiWxCombo     = null!;
        CheckBox _aiAllChk      = null!;
        Button   _aiApplyBtn    = null!;

        static readonly (string dispName, string tag, string palKey)[] _aiMap = {
            ("Zenith Color",       "sky_zenith_col",            "zenith"),
            ("Zenith Transition",  "sky_zenith_transition_col", "zenith_trans"),
            ("Azimuth East",       "sky_azimuth_east_col",      "azimuth_east"),
            ("Azimuth Transition", "sky_azimuth_transition_col","azimuth_trans"),
            ("Azimuth West",       "sky_azimuth_west_col",      "azimuth_west"),
            ("Sky Plane",          "sky_plane",                 "sky_plane"),
            ("Cloud Mid",          "sky_cloud_mid_col",         "cloud_mid"),
            ("Cloud Base",         "sky_cloud_base_col",        "cloud_base"),
            ("Cloud Shadow",       "sky_cloud_shadow_col",      "cloud_shadow"),
            ("Small Cloud",        "sky_small_cloud_col",       "small_cloud"),
            ("Sun Color",          "sky_sun_col",               "sun"),
            ("Sun Disc",           "sky_sun_disc_col",          "sun_disc"),
            ("Fog Near",           "fog_near_col",              "fog_near"),
            ("Fog",                "fog_col",                   "fog"),
            ("Fog East",           "fog_east_col",              "fog_east"),
            ("Fog Haze",           "fog_haze_col",              "fog_haze"),
        };

        void BuildPg4()
        {
            var pg = _pg[3];

            // ── Left side: image + controls (440px) ────────────────────
            var left = new Panel { Left = 0, Top = 0, Width = 440, BackColor = CB };
            left.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            // Drop zone
            _aiDropZone = new Panel { Left = 16, Top = 16, Width = 408, Height = 220, BackColor = CB2, AllowDrop = true };
            _aiDropZone.Paint += (_, e) => {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new Pen(CBRD, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                Th.DrawRoundRect(e.Graphics, pen, new Rectangle(2, 2, _aiDropZone.Width - 5, _aiDropZone.Height - 5), 10);
            };
            _aiDropZone.AllowDrop = true;
            _aiDropZone.DragEnter += (_, e) => { if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            _aiDropZone.DragDrop += (_, e) => { if (e.Data == null) return; var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) AiLoadImage(f[0]); };
            var dropLbl = new Label {
                Text = "🖼  Drop an image here\nor click Browse",
                Font = new Font("Segoe UI", 11f), ForeColor = CFG3,
                BackColor = Color.Transparent, AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill
            };
            _aiDropZone.Controls.Add(dropLbl);
            left.Controls.Add(_aiDropZone);

            // Preview
            _aiPreview = new Panel { Left = 16, Top = 16, Width = 408, Height = 220, BackColor = CB2, Visible = false };
            _aiPreview.Paint += AiPaintPreview;
            left.Controls.Add(_aiPreview);

            pg.AllowDrop = true;
            pg.DragEnter += (_, e) => { if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            pg.DragDrop  += (_, e) => { if (e.Data == null) return; var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) AiLoadImage(f[0]); };

            // Buttons
            var browse = Btn("📁  Browse Image...", CB4, CFG, 16, 244, 200, 34);
            browse.Click += (_, _) => {
                using var dlg = new OpenFileDialog { Title = "Select an image", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
                if (dlg.ShowDialog(this) == DialogResult.OK) AiLoadImage(dlg.FileName);
            };
            left.Controls.Add(browse);

            var clear = Btn("✕  Remove image", CB4, CFG2, 224, 244, 200, 34);
            clear.Click += (_, _) => { _aiImg?.Dispose(); _aiImg = null; _aiPreview.Visible = false; _aiDropZone.Visible = true; };
            left.Controls.Add(clear);

            _aiGenBtn = Btn("🧠  Copy sky colors from image", CRED, Color.White, 16, 290, 408, 38);
            _aiGenBtn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _aiGenBtn.Click += (_, _) => AiGenerate();
            left.Controls.Add(_aiGenBtn);

            _aiStatus = new Label { Text = "Drop a picture of a sky.", Left = 16, Top = 336, Width = 408, Height = 40,
                Font = new Font("Segoe UI", 8.5f), ForeColor = CFG2, BackColor = Color.Transparent };
            left.Controls.Add(_aiStatus);

            left.Controls.Add(new Label { Text = "Apply colors to which cycle:", Left = 16, Top = 392,
                AutoSize = true, Font = new Font("Segoe UI", 8f), ForeColor = CFG2, BackColor = Color.Transparent });
            _aiWxCombo = new ComboBox { Left = 16, Top = 410, Width = 280, DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9f), ForeColor = CFG, BackColor = CB3 };
            foreach (var wx in K.ALL_WX) _aiWxCombo.Items.Add(wx);
            _aiWxCombo.SelectedItem = _selWx;
            left.Controls.Add(_aiWxCombo);

            _aiAllChk = new CheckBox { Text = "Apply to all cycles types", Left = 16, Top = 442, Width = 280, Height = 22,
                Font = new Font("Segoe UI", 8.5f), ForeColor = CFG2, BackColor = Color.Transparent };
            left.Controls.Add(_aiAllChk);

            _aiApplyBtn = Btn("✓  Apply & Save", CRED, Color.White, 16, 476, 408, 40);
            _aiApplyBtn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _aiApplyBtn.Visible = false;
            _aiApplyBtn.Click += (_, _) => AiApply();
            left.Controls.Add(_aiApplyBtn);

            left.Resize += (_, _) => left.Height = pg.Height;
            pg.Controls.Add(left);

            // ── Right side: color swatches ──────────────────────────
            var right = new Panel { Left = 440, Top = 0, BackColor = CB };
            right.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            right.Controls.Add(new Panel { Left = 0, Top = 0, Width = 1, BackColor = CBRD, Dock = DockStyle.Left });

            // Column header
            var chHdr = new Panel { Left = 0, Top = 0, Width = 500, Height = 28, BackColor = CB2 };
            chHdr.Paint += (_, e) => e.Graphics.DrawLine(new Pen(CBRD), 0, 27, chHdr.Width, 27);
            chHdr.Controls.Add(new Label { Text = "Color", Left = 8, Top = 6, Width = 30, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = CFG3, BackColor = Color.Transparent });
            chHdr.Controls.Add(new Label { Text = "Parameter", Left = 44, Top = 6, Width = 160, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = CFG3, BackColor = Color.Transparent });
            chHdr.Controls.Add(new Label { Text = "HEX", Left = 208, Top = 6, Width = 70, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = CFG3, BackColor = Color.Transparent });
            chHdr.Controls.Add(new Label { Text = "R  G  B  (0-1)", Left = 284, Top = 6, Width = 160, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = CFG3, BackColor = Color.Transparent });
            right.Controls.Add(chHdr);

            var scroll = new Panel { Left = 0, Top = 28, BackColor = CB, AutoScroll = true };
            scroll.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _aiSwatchPanel = new Panel { Left = 0, Top = 0, BackColor = CB, AutoSize = true };
            scroll.Controls.Add(_aiSwatchPanel);
            scroll.Resize += (_, _) => { _aiSwatchPanel.Width = scroll.Width; };
            right.Controls.Add(scroll);

            right.Resize += (_, _) => {
                right.Left  = 440;
                right.Width = pg.Width - 440;
                right.Height = pg.Height;
                scroll.Width  = right.Width;
                scroll.Height = right.Height - 28;
                chHdr.Width   = right.Width;
            };
            pg.Controls.Add(right);
            pg.Resize += (_, _) => {
                left.Height  = pg.Height;
                right.Left   = 440;
                right.Width  = pg.Width - 440;
                right.Height = pg.Height;
            };

            AiBuildPlaceholders();
        }

        void AiLoadImage(string path)
        {
            try {
                _aiImg?.Dispose();
                _aiImg = new Bitmap(path);
                _aiDropZone.Visible = false;
                _aiPreview.Visible  = true;
                _aiPreview.Invalidate();
                _aiStatus.Text = $"✓  Loaded: {Path.GetFileName(path)}  ({_aiImg.Width}×{_aiImg.Height})";
                _aiStatus.ForeColor = CGRN;
            }
            catch (Exception ex) {
                _aiStatus.Text = "⚠ " + ex.Message;
                _aiStatus.ForeColor = CRED;
            }
        }

        void AiPaintPreview(object? sender, PaintEventArgs e)
        {
            if (_aiImg == null) return;
            var g = e.Graphics;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.Clear(CB2);
            float sx = (float)_aiPreview.Width  / _aiImg.Width;
            float sy = (float)_aiPreview.Height / _aiImg.Height;
            float sc = Math.Min(sx, sy);
            int dw = (int)(_aiImg.Width * sc), dh = (int)(_aiImg.Height * sc);
            int dx = (_aiPreview.Width - dw) / 2, dy = (_aiPreview.Height - dh) / 2;
            g.DrawImage(_aiImg, dx, dy, dw, dh);
            // Zone lines
            using var pen = new Pen(Color.FromArgb(140, CRED), 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            float[] zy = { 0.15f, 0.35f, 0.55f };
            string[] zlbl = { "ZENITH", "TRANSITION", "AZIMUTH" };
            using var fnt = new Font("Segoe UI", 6.5f);
            using var br  = new SolidBrush(Color.FromArgb(180, CRED));
            for (int i = 0; i < zy.Length; i++) {
                float yy = dy + dh * zy[i];
                g.DrawLine(pen, dx, yy, dx + dw, yy);
                g.DrawString(zlbl[i], fnt, br, dx + 4, yy + 2);
            }
        }

        Button _aiGenBtn = null!;

        // Takes the sky colors straight from the picture
        void AiGenerate()
        {
            if (_aiImg == null) { _aiStatus.Text = "Drop a picture first."; return; }
            var found = SkyMeasure.Measure(_aiImg);
            if (found == null) {
                _aiPalette.Clear();
                AiBuildPlaceholders();
                _aiApplyBtn.Visible = false;
                _aiStatus.Text = "⚠ No sky found. Use a picture where the sky is visible at the top.";
                _aiStatus.ForeColor = CRED;
                return;
            }
            _aiPalette.Clear();
            foreach (var kv in found) _aiPalette[kv.Key] = kv.Value;
            AiBuildSwatches();
            _aiApplyBtn.Visible = true;
            _aiStatus.Text = "✓  Sky colors copied from your picture. Review and apply.";
            _aiStatus.ForeColor = CGRN;
        }

        void AiBuildPlaceholders()
        {
            _aiSwatchPanel.Controls.Clear();
            int y = 0;
            foreach (var (dn, _, _) in _aiMap) {
                _aiSwatchPanel.Controls.Add(AiSwatchRow(dn, CB4, y, false));
                y += 34;
            }
        }

        void AiBuildSwatches()
        {
            _aiSwatchPanel.Controls.Clear();
            int y = 0;
            foreach (var (dn, _, pk) in _aiMap) {
                var col = _aiPalette.TryGetValue(pk, out var c) ? c : CB4;
                _aiSwatchPanel.Controls.Add(AiSwatchRow(dn, col, y, true));
                y += 34;
            }
        }

        Panel AiSwatchRow(string label, Color color, int y, bool hasColor)
        {
            var row = new Panel { Left = 0, Top = y, Width = 600, Height = 30, BackColor = y/34%2==0 ? CB : CB2 };

            var sw = new Panel { Left = 8, Top = 5, Width = 20, Height = 20, BackColor = color };
            sw.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, 19, 19);
            row.Controls.Add(sw);

            row.Controls.Add(new Label { Text = label, Left = 34, Top = 7, Width = 170, Height = 16,
                Font = new Font("Segoe UI", 8.5f), ForeColor = CFG, BackColor = Color.Transparent });

            if (hasColor) {
                row.Controls.Add(new Label {
                    Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}", Left = 208, Top = 7, Width = 70, Height = 16,
                    Font = new Font("Consolas", 8f), ForeColor = CFG2, BackColor = Color.Transparent });
                row.Controls.Add(new Label {
                    Text = $"{color.R/255f:F3}  {color.G/255f:F3}  {color.B/255f:F3}",
                    Left = 284, Top = 7, Width = 200, Height = 16,
                    Font = new Font("Consolas", 8f), ForeColor = CFG3, BackColor = Color.Transparent });
            }
            return row;
        }

        void AiApply()
        {
            if (_aiPalette.Count == 0) {
                _toast.Show("Analyze the image first!", CRED);
                return;
            }
            if (!_xmlLoaded || !File.Exists(AppState.XmlP)) {
                _toast.Show("No XML loaded!", CRED);
                return;
            }

            bool allWx   = _aiAllChk.Checked;
            string selWx = _aiWxCombo.SelectedItem as string ?? _selWx;
            var cycles  = allWx ? K.ALL_WX : new[] { selWx };
            var ci        = System.Globalization.CultureInfo.InvariantCulture;

            try {
                string xml = File.ReadAllText(AppState.XmlP);

                var absent = cycles.Where(w => !Regex.IsMatch(xml, $"<cycle\\s+name=\"{w}\"")).ToArray();
                if (absent.Length == cycles.Length) {
                    MessageBox.Show(this, $"{Path.GetFileName(AppState.XmlP)} has no '{selWx}' cycle, so nothing was changed.\nPick a cycle this file contains.", "Nothing saved");
                    return;
                }

                // For each cycle cycle — directly patch the XML tags
                foreach (var wx in cycles) {
                    // Find and replace this cycle block
                    xml = Regex.Replace(
                        xml,
                        $@"(<cycle\s+name=""{wx}""[^>]*>)([\s\S]*?)(</cycle>)",
                        m => {
                            string block = m.Groups[2].Value;

                            // Patch each color tag from the matched palette
                            foreach (var (_, tag, pk) in _aiMap) {
                                if (!_aiPalette.TryGetValue(pk, out var c)) continue;

                                string rv = (c.R / 255f).ToString("F6", ci);
                                string gv = (c.G / 255f).ToString("F6", ci);
                                string bv = (c.B / 255f).ToString("F6", ci);
                                // Build 13-value string (all slots same value)
                                string vals13 = string.Join(" ", Enumerable.Repeat("{0}", K.TIMES.Length));

                                // Patch _r _g _b tags
                                foreach (var (sfx, v) in new[]{("_r", rv), ("_g", gv), ("_b", bv)}) {
                                    string tagName = tag + sfx;
                                    string newVals  = string.Join(" ", Enumerable.Repeat(v, K.TIMES.Length));
                                    block = Regex.Replace(
                                        block,
                                        $@"<{tagName}>[^<]+</{tagName}>",
                                        $"<{tagName}> {newVals} </{tagName}>");
                                }
                            }
                            return m.Groups[1].Value + block + m.Groups[3].Value;
                        });
                }

                File.WriteAllText(AppState.XmlP, xml);
                Deploy.ToCitizen(this, AppState.XmlP);

                // Also update AppState so the UI cards refresh correctly
                foreach (var wx in cycles) {
                    foreach (var (_, tag, pk) in _aiMap) {
                        if (!_aiPalette.TryGetValue(pk, out var c)) continue;
                        string rs = (c.R/255f).ToString("F4", ci);
                        string gs = (c.G/255f).ToString("F4", ci);
                        string bs = (c.B/255f).ToString("F4", ci);
                        for (int t = 0; t < K.TIMES.Length; t++) {
                            AppState.SV(wx, tag+"_r", t, rs);
                            AppState.SV(wx, tag+"_g", t, gs);
                            AppState.SV(wx, tag+"_b", t, bs);
                        }
                    }
                }

                string msg = allWx ? "ALL cycles" : selWx;
                _toast.Show($"✓  Colors saved → {msg}  |  Restart FiveM.", CGRN);
                GoPage(1);
                BuildCards();
            }
            catch (Exception ex) {
                _toast.Show("Error: " + ex.Message, CRED);
            }
        }

        // ── Prop Manager ─────────────────────────────────────────────
        Label?   _propStatusTree, _propStatusGrass, _propStatusWater;
        Button?  _propBtnTree,    _propBtnGrass,    _propBtnWater;
        string   _propCitizenPath = "";
        Panel?   _propMainPanel;
        Label?   _propPathLbl;

        static string ShaderDb(string p) =>
            System.IO.Path.Combine(p, "common", "shaders", "db");

        // Trees REMOVED = our shader files are present in shaders/db
        // (we installed them via Tool — if they exist, trees are hidden)
        static bool TreesRemoved(string p) =>
            System.IO.File.Exists(System.IO.Path.Combine(ShaderDb(p), "trees.sps")) &&
            System.IO.File.Exists(System.IO.Path.Combine(ShaderDb(p), "trees_lod.sps"));

        // Grass REMOVED = our grasslodsettings.xml (density=0) is present
        static bool GrassRemoved(string p) =>
            System.IO.File.Exists(System.IO.Path.Combine(p, "common", "data", "grasslodsettings.xml"));

        // Water REMOVED = our water shader files are present
        static bool WaterRemoved(string p) =>
            System.IO.File.Exists(System.IO.Path.Combine(ShaderDb(p), "water_mesh.sps")) &&
            System.IO.File.Exists(System.IO.Path.Combine(ShaderDb(p), "water_foam.sps"));

        void PropManagerRefreshStatus()
        {
            if (string.IsNullOrEmpty(_propCitizenPath)) return;
            string p = _propCitizenPath;

            void Upd(Label? lbl, Button? btn, bool removed) {
                if (lbl != null) {
                    lbl.Text      = removed ? "● REMOVED" : "● ACTIVE";
                    lbl.ForeColor = removed ? Color.FromArgb(220,80,80) : Color.FromArgb(80,200,100);
                }
                if (btn != null) {
                    btn.Text      = removed ? "✓  Restore" : "✕  Remove";
                    btn.BackColor = removed ? Color.FromArgb(35,110,50) : Color.FromArgb(150,38,38);
                }
            }
            Upd(_propStatusTree,  _propBtnTree,  TreesRemoved(p));
            Upd(_propStatusGrass, _propBtnGrass, GrassRemoved(p));
            Upd(_propStatusWater, _propBtnWater, WaterRemoved(p));
        }

        void BuildPg6()
        {
            var pg = _pg[4];

            // ── STEP 1: Pick citizen folder (like Pg0) ────────────────────
            var step1 = new Panel { BackColor = CB };
            var card1 = new Panel { Width = 560, Height = 300, BackColor = CB };
            void Pos1() {
                card1.Left = (step1.Width  - card1.Width)  / 2;
                card1.Top  = (step1.Height - card1.Height) / 2;
            }
            step1.Resize += (_, _) => Pos1();
            step1.Controls.Add(card1);

            int y1 = 0;
            card1.Controls.Add(Lbl("Select your FiveM citizen folder",
                new Font("Segoe UI", 15f, FontStyle.Bold), CFG, 0, y1)); y1 += 44;
            card1.Controls.Add(Lbl("Usually: %LocalAppData%\\FiveM\\FiveM.app\\citizen",
                new Font("Segoe UI", 9f), CFG2, 0, y1)); y1 += 34;

            var folderBox = new Panel { Left = 0, Top = y1, Width = 560, Height = 36, BackColor = CB3 };
            folderBox.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, folderBox.Width-1, folderBox.Height-1);
            var folderLbl = new Label {
                Text = "No folder selected...", Font = new Font("Consolas", 8.5f), ForeColor = CFG3,
                BackColor = Color.Transparent, AutoSize = false,
                Left = 10, Top = 9, Width = 540, Height = 18, TextAlign = ContentAlignment.MiddleLeft
            };
            folderBox.Controls.Add(folderLbl);
            card1.Controls.Add(folderBox); y1 += 48;

            var browseBtn1 = Btn("Browse for citizen folder...", CB4, CFG2, 0, y1, 260, 34);
            browseBtn1.FlatAppearance.BorderColor = CBRD; browseBtn1.FlatAppearance.BorderSize = 1;
            browseBtn1.Click += (_, _) => {
                using var dlg = new FolderBrowserDialog { SelectedPath = _propCitizenPath };
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    _propCitizenPath = dlg.SelectedPath;
                    folderLbl.Text      = dlg.SelectedPath;
                    folderLbl.ForeColor = CFG;
                }
            };
            card1.Controls.Add(browseBtn1); y1 += 50;
            card1.Controls.Add(new Panel { Left=0, Top=y1, Width=560, Height=1, BackColor=CBRD }); y1 += 14;

            var openBtn = Btn("Open Prop Manager  →", Color.FromArgb(30,110,50), Color.White, 0, y1, 560, 46, 11f);
            openBtn.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            openBtn.Click += (_, _) => {
                if (string.IsNullOrEmpty(_propCitizenPath) || !System.IO.Directory.Exists(_propCitizenPath)) {
                    _toast.Show("Select a valid citizen folder first!", CRED); return;
                }
                step1.Visible = false;
                if (_propMainPanel != null) {
                    _propMainPanel.Visible = true;
                    if (_propPathLbl != null) _propPathLbl.Text = "Citizen: " + _propCitizenPath;
                    PropManagerRefreshStatus();
                    pg.PerformLayout();
                }
            };
            card1.Controls.Add(openBtn);
            pg.Controls.Add(step1);

            // ── STEP 2: Prop Manager ──────────────────────────────────────
            _propMainPanel = new Panel { BackColor = CB, Visible = false };

            var tBar = new Panel { BackColor = CB2 };
            tBar.Paint += (_, e) => {
                e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(30,110,50)), 0, 0, tBar.Width, 2);
                e.Graphics.DrawLine(new Pen(CBRD), 0, TIMEH-1, tBar.Width, TIMEH-1);
            };
            MakeTimeBtns(tBar, (slot) => { _selTime = slot; });
            _propMainPanel.Controls.Add(tBar);

            var content = new Panel { BackColor = CB, AutoScroll = true };
            _propMainPanel.Controls.Add(content);

            content.Controls.Add(new Label { Text = "PROP MANAGER", Left = 30, Top = 20, AutoSize = true,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(80,200,100), BackColor = Color.Transparent });

            _propPathLbl = new Label { Left = 30, Top = 48, AutoSize = true,
                Font = new Font("Segoe UI", 7.5f), ForeColor = CFG2, BackColor = Color.Transparent };
            content.Controls.Add(_propPathLbl);

            var chgBtn = new SmoothButton { Left=30, Top=64, Width=120, Height=22,
                FlatStyle=FlatStyle.Flat, BackColor=CB4, ForeColor=CFG2,
                Font=new Font("Segoe UI",7.5f), Text="⟲  Change folder", Cursor=Cursors.Hand };
            chgBtn.FlatAppearance.BorderColor=CBRD; chgBtn.FlatAppearance.BorderSize=1;
            chgBtn.Click += (_, _) => { step1.Visible=true; if (_propMainPanel!=null) _propMainPanel.Visible=false; };
            content.Controls.Add(chgBtn);

            var sep = new Panel { Left=30, Top=96, Height=1, BackColor=CBRD };
            content.Controls.Add(sep);

            content.Controls.Add(new Label { Text="PROPS", Left=30, Top=106, AutoSize=true,
                Font=new Font("Segoe UI",7.5f,FontStyle.Bold), ForeColor=CFG3, BackColor=Color.Transparent });

            // ── Rows ─────────────────────────────────────────────────────
            int ry = 126;
            var rows = new List<Panel>();

            // ── ROW: Trees & Bushes ──────────────────────────────────────
            {
                int rowTop = ry;
                var row1 = new Panel { Left=30, Top=rowTop, Height=64, BackColor=CB2 };
                row1.Paint += (_, e) => {
                    bool rem = TreesRemoved(_propCitizenPath);
                    e.Graphics.DrawRectangle(new Pen(CBRD),0,0,row1.Width-1,row1.Height-1);
                    e.Graphics.FillRectangle(new SolidBrush(rem?Color.FromArgb(140,35,35):Color.FromArgb(25,95,45)),0,0,5,row1.Height);
                };
                row1.Controls.Add(new Label{Text="🌲",Left=16,Top=10,AutoSize=true,Font=new Font("Segoe UI",16f),ForeColor=CFG,BackColor=Color.Transparent});
                row1.Controls.Add(new Label{Text="Trees & Bushes",Left=58,Top=8,AutoSize=true,Font=new Font("Segoe UI",10f,FontStyle.Bold),ForeColor=CFG,BackColor=Color.Transparent});
                row1.Controls.Add(new Label{Text="All trees and bushes in the map",Left=58,Top=30,AutoSize=true,Font=new Font("Segoe UI",8f),ForeColor=CFG2,BackColor=Color.Transparent});
                _propStatusTree = new Label{Left=58,Top=48,AutoSize=true,Font=new Font("Segoe UI",8f,FontStyle.Bold),BackColor=Color.Transparent};
                row1.Controls.Add(_propStatusTree);
                _propBtnTree = new SmoothButton{Top=15,Width=110,Height=32,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",9f,FontStyle.Bold),ForeColor=Color.White,Cursor=Cursors.Hand};
                _propBtnTree.FlatAppearance.BorderSize=0;
                _propBtnTree.Click += (_, _) => {
                    try {
                        bool wasRemoved = TreesRemoved(_propCitizenPath);
                        if (wasRemoved) RemoveTreeShaders(_propCitizenPath);
                        else InstallTreeShaders(_propCitizenPath);
                        PropManagerRefreshStatus();
                        row1.Invalidate();
                        MessageBox.Show(wasRemoved ? "Trees restored!" : "Trees removed!", "Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    } catch(Exception ex){ MessageBox.Show("Error: "+ex.Message+" | Path: "+_propCitizenPath, "Error"); }
                };
                row1.Controls.Add(_propBtnTree);
                content.Controls.Add(row1);
                rows.Add(row1); ry+=72;
            }

            // ── ROW: Grass & Vegetation ───────────────────────────────────
            {
                var row2 = new Panel { Left=30, Top=ry, Height=64, BackColor=CB2 };
                row2.Paint += (_, e) => {
                    bool rem = GrassRemoved(_propCitizenPath);
                    e.Graphics.DrawRectangle(new Pen(CBRD),0,0,row2.Width-1,row2.Height-1);
                    e.Graphics.FillRectangle(new SolidBrush(rem?Color.FromArgb(140,35,35):Color.FromArgb(25,95,45)),0,0,5,row2.Height);
                };
                row2.Controls.Add(new Label{Text="🌿",Left=16,Top=10,AutoSize=true,Font=new Font("Segoe UI",16f),ForeColor=CFG,BackColor=Color.Transparent});
                row2.Controls.Add(new Label{Text="Grass & Vegetation",Left=58,Top=8,AutoSize=true,Font=new Font("Segoe UI",10f,FontStyle.Bold),ForeColor=CFG,BackColor=Color.Transparent});
                row2.Controls.Add(new Label{Text="Ground grass and foliage",Left=58,Top=30,AutoSize=true,Font=new Font("Segoe UI",8f),ForeColor=CFG2,BackColor=Color.Transparent});
                _propStatusGrass = new Label{Left=58,Top=48,AutoSize=true,Font=new Font("Segoe UI",8f,FontStyle.Bold),BackColor=Color.Transparent};
                row2.Controls.Add(_propStatusGrass);
                _propBtnGrass = new SmoothButton{Top=15,Width=110,Height=32,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",9f,FontStyle.Bold),ForeColor=Color.White,Cursor=Cursors.Hand};
                _propBtnGrass.FlatAppearance.BorderSize=0;
                _propBtnGrass.Click += (_, _) => {
                    try {
                        bool wasRemoved = GrassRemoved(_propCitizenPath);
                        if (wasRemoved) RemoveGrass(_propCitizenPath);
                        else InstallGrass(_propCitizenPath);
                        PropManagerRefreshStatus();
                        row2.Invalidate();
                        MessageBox.Show(wasRemoved ? "Grass restored!" : "Grass removed!", "Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    } catch(Exception ex){ MessageBox.Show("Error: "+ex.Message+" | Path: "+_propCitizenPath, "Error"); }
                };
                row2.Controls.Add(_propBtnGrass);
                content.Controls.Add(row2);
                rows.Add(row2); ry+=72;
            }

            // ── ROW: Water ────────────────────────────────────────────────
            {
                var row3 = new Panel { Left=30, Top=ry, Height=64, BackColor=CB2 };
                row3.Paint += (_, e) => {
                    bool rem = WaterRemoved(_propCitizenPath);
                    e.Graphics.DrawRectangle(new Pen(CBRD),0,0,row3.Width-1,row3.Height-1);
                    e.Graphics.FillRectangle(new SolidBrush(rem?Color.FromArgb(140,35,35):Color.FromArgb(25,95,45)),0,0,5,row3.Height);
                };
                row3.Controls.Add(new Label{Text="💧",Left=16,Top=10,AutoSize=true,Font=new Font("Segoe UI",16f),ForeColor=CFG,BackColor=Color.Transparent});
                row3.Controls.Add(new Label{Text="Water",Left=58,Top=8,AutoSize=true,Font=new Font("Segoe UI",10f,FontStyle.Bold),ForeColor=CFG,BackColor=Color.Transparent});
                row3.Controls.Add(new Label{Text="Ocean, rivers and all water planes",Left=58,Top=30,AutoSize=true,Font=new Font("Segoe UI",8f),ForeColor=CFG2,BackColor=Color.Transparent});
                _propStatusWater = new Label{Left=58,Top=48,AutoSize=true,Font=new Font("Segoe UI",8f,FontStyle.Bold),BackColor=Color.Transparent};
                row3.Controls.Add(_propStatusWater);
                _propBtnWater = new SmoothButton{Top=15,Width=110,Height=32,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",9f,FontStyle.Bold),ForeColor=Color.White,Cursor=Cursors.Hand};
                _propBtnWater.FlatAppearance.BorderSize=0;
                _propBtnWater.Click += (_, _) => {
                    try {
                        bool wasRemoved = WaterRemoved(_propCitizenPath);
                        if (wasRemoved) RemoveWaterShaders(_propCitizenPath);
                        else InstallWaterShaders(_propCitizenPath);
                        PropManagerRefreshStatus();
                        row3.Invalidate();
                        MessageBox.Show(wasRemoved ? "Water restored!" : "Water removed!", "Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    } catch(Exception ex){ MessageBox.Show("Error: "+ex.Message+" | Path: "+_propCitizenPath, "Error"); }
                };
                row3.Controls.Add(_propBtnWater);
                content.Controls.Add(row3);
                rows.Add(row3); ry+=72;
            }

            PropManagerRefreshStatus();

            // Note
            content.Controls.Add(new Label {
                Text="ℹ  Restart FiveM after saving for changes to take effect.",
                Left=30, Top=ry+78, AutoSize=true,
                Font=new Font("Segoe UI",8f), ForeColor=CFG3, BackColor=Color.Transparent });

            // Discord bar
            var disc = new Panel { BackColor=CB2, Height=30 };
            disc.Paint += (_, e) => e.Graphics.DrawLine(new Pen(CBRD), 0, 0, disc.Width, 0);
            var lnk = new Label { Text="Fight Club",
                Font=new Font("Segoe UI",8.5f,FontStyle.Underline),
                ForeColor=CFG2, BackColor=Color.Transparent, AutoSize=true, Cursor=Cursors.Hand, Top=7 };
            
            disc.Controls.Add(lnk);
            _propMainPanel.Controls.Add(disc);
            pg.Controls.Add(_propMainPanel);

            pg.Resize += (_, _) => {
                int w = Math.Max(100, pg.Width), h = Math.Max(100, pg.Height);
                step1.SetBounds(0, 0, w, h); Pos1();
                if (_propMainPanel == null) return;
                _propMainPanel.SetBounds(0, 0, w, h);
                tBar.SetBounds(0, 0, w, TIMEH);
                content.SetBounds(0, TIMEH, w, Math.Max(10, h-TIMEH-30));
                disc.SetBounds(0, h-30, w, 30);
                lnk.Left = Math.Max(0, (w-lnk.Width)/2);
                int rw = Math.Max(300, w-60);
                sep.Width = rw;
                if (_propPathLbl != null) _propPathLbl.Text = "Citizen: " + _propCitizenPath;
                foreach (var r in rows) {
                    r.Width = rw;
                    var rb = r.Controls.OfType<Button>().FirstOrDefault();
                    if (rb != null) rb.Left = rw - rb.Width - 12;
                }
            };

            // Show correct state when entering page
            PropManagerRefreshStatus();
        }

        static readonly string[] TreeShaderFiles = {
            "gta_trees.sps","trees.sps","trees_camera_aligned.sps","trees_camera_facing.sps",
            "trees_lod.sps","trees_lod2.sps","trees_lod2d.sps","trees_lod_tnt.sps",
            "trees_normal.sps","trees_normal_diffspec.sps","trees_normal_diffspec_tnt.sps",
            "trees_normal_spec.sps","trees_normal_spec_camera_aligned.sps",
            "trees_normal_spec_camera_aligned_tnt.sps","trees_normal_spec_camera_facing.sps",
            "trees_normal_spec_camera_facing_tnt.sps","trees_normal_spec_tnt.sps",
            "trees_normal_spec_wind.sps","trees_shadow_proxy.sps","trees_tnt.sps"
        };

        static readonly string[] WaterShaderFiles = {
            "water_decal.sps","water_foam.sps","water_fountain.sps","water_mesh.sps",
            "water_poolenv.sps","water_river.sps","water_riverfoam.sps","water_riverlod.sps",
            "water_riverocean.sps","water_rivershallow.sps","water_shallow.sps",
            "water_terrainfoam.sps","vehicle_nowater.sps","vehicle_vehglass.sps","vehicle_vehglass_inner.sps"
        };

        static void InstallTreeShaders(string citizenPath)
        {
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            if (!System.IO.Directory.Exists(dbDir)) throw new System.IO.DirectoryNotFoundException(dbDir);
            ExtractShadersFromZip(citizenPath, TreeShaderFiles);
        }

        static void RemoveTreeShaders(string citizenPath)
        {
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            foreach (var f in TreeShaderFiles) {
                var fp = System.IO.Path.Combine(dbDir, f);
                if (System.IO.File.Exists(fp)) System.IO.File.Delete(fp);
            }
            CleanupShadersDir(citizenPath);
        }

        static void InstallWaterShaders(string citizenPath)
        {
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            if (!System.IO.Directory.Exists(dbDir)) throw new System.IO.DirectoryNotFoundException(dbDir);
            ExtractShadersFromZip(citizenPath, WaterShaderFiles);
        }

        static void RemoveWaterShaders(string citizenPath)
        {
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            foreach (var f in WaterShaderFiles) {
                var fp = System.IO.Path.Combine(dbDir, f);
                if (System.IO.File.Exists(fp)) System.IO.File.Delete(fp);
            }
            CleanupShadersDir(citizenPath);
        }

        static void InstallGrass(string citizenPath)
        {
            WriteFile(citizenPath, "common/data/grasslodsettings.xml",
                System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Embed.Files["prop/grass_off.xml"])));
            WriteFile(citizenPath, "common/data/grassshadowlodsettings.xml",
                System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Embed.Files["prop/grassshadow_off.xml"])));
        }

        static void RemoveGrass(string citizenPath)
        {
            // Delete the file — FiveM uses default (grass/bushes visible)
            foreach (var rel in new[]{"common/data/grasslodsettings.xml","common/data/grassshadowlodsettings.xml"}) {
                var fp = System.IO.Path.Combine(citizenPath, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(fp)) System.IO.File.Delete(fp);
            }
        }

        static void ExtractShadersFromZip(string citizenPath, string[] fileNames)
        {
            byte[] zipBytes = Convert.FromBase64String(Embed.Files["prop/shaders.zip"]);
            using var ms  = new System.IO.MemoryStream(zipBytes);
            using var arc = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read);
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            if (!System.IO.Directory.Exists(dbDir)) throw new System.IO.DirectoryNotFoundException(dbDir);
            foreach (var entry in arc.Entries) {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                if (!fileNames.Contains(entry.Name)) continue;
                string dest = System.IO.Path.Combine(dbDir, entry.Name);
                entry.ExtractToFile(dest, overwrite: true);
            }
        }

        static void CleanupShadersDir(string citizenPath)
        {
            // If shaders/db is empty, remove shaders dir too
            string dbDir = System.IO.Path.Combine(citizenPath, "common", "shaders", "db");
            if (System.IO.Directory.Exists(dbDir) &&
                !System.IO.Directory.EnumerateFiles(dbDir).Any())
            {
                System.IO.Directory.Delete(dbDir);
                string shadDir = System.IO.Path.Combine(citizenPath, "common", "shaders");
                if (!System.IO.Directory.EnumerateFileSystemEntries(shadDir).Any())
                    System.IO.Directory.Delete(shadDir);
            }
        }

        static void WriteFile(string basePath, string relPath, string content)
        {
            string full = System.IO.Path.Combine(basePath, relPath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (!System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(full))) throw new System.IO.DirectoryNotFoundException(System.IO.Path.GetDirectoryName(full));
            System.IO.File.WriteAllText(full, content, System.Text.Encoding.UTF8);
        }

    }

    // ═══════════════════════════════════════════════════════════════
    // ColorCard  —  matches the Quipos GP Tool card style
    // ═══════════════════════════════════════════════════════════════
    class ColorCard : Panel
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static Color CB   => Ui.Bg;
        static Color CB2  => Ui.Shade(6);
        static Color CB3  => Ui.Shade(12);
        static Color CB4  => Ui.Shade(20);
        static Color CBRD => Ui.Shade(42);
        static readonly Color CFG  = Color.FromArgb(215, 215, 225);
        static readonly Color CFG2 = Color.FromArgb(100, 100, 118);
        static readonly Color CFG3 = Color.FromArgb(60,  60,  75);
        static Color CRED => Ui.Accent;

        public const int CW = 220, CH = 178;

        readonly string  _tag, _wx;
        readonly int     _slot;
        readonly Panel   _swatch;
        readonly TextBox _hexBox;
        readonly ChanSlider _sr, _sg, _sb;

        public ColorCard(string dname, string tag, string wx, int slot, Form owner)
        {
            _tag = tag; _wx = wx; _slot = slot;
            Width = CW; Height = CH;
            BackColor = CB3; DoubleBuffered = true;
            Paint += (_, e) => {
                var g = e.Graphics;
                // border
                g.DrawRectangle(new Pen(CBRD), 0, 0, Width-1, Height-1);
                // header separator
                g.DrawLine(new Pen(CBRD), 0, 50, Width, 50);
                // footer separator
                g.DrawLine(new Pen(CBRD), 0, Height-32, Width, Height-32);
            };

            int s = slot < 0 ? 0 : slot;

            // ── Header: name + tag ─────────────────────────────────
            Controls.Add(new Label { Text = dname,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = CFG,
                BackColor = Color.Transparent, AutoSize = false, Left = 10, Top = 8,
                Width = CW - 20, Height = 18, TextAlign = ContentAlignment.MiddleLeft });
            Controls.Add(new Label { Text = "(" + tag + "_r / _g / _b)",
                Font = new Font("Segoe UI", 6.5f), ForeColor = CFG3,
                BackColor = Color.Transparent, AutoSize = false, Left = 10, Top = 28,
                Width = CW - 20, Height = 14, TextAlign = ContentAlignment.MiddleLeft });

            // ── Color swatch (44×44) ────────────────────────────────
            _swatch = new Panel { Left = 10, Top = 58, Width = 44, Height = 44,
                BackColor = CB4, Cursor = Cursors.Hand };
            _swatch.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(CBRD), 0, 0, 43, 43);
            _swatch.Click += (_, _) => PickColor(owner);
            Controls.Add(_swatch);

            // ── R G B sliders ───────────────────────────────────────
            float rv = GetF(wx, tag+"_r", s), gv = GetF(wx, tag+"_g", s), bv = GetF(wx, tag+"_b", s);
            int sx = 62, sw = Width - sx - 10;

            _sr = new ChanSlider(rv, Color.FromArgb(200, 60, 60))  { Left = sx, Top = 58,  Width = sw, Height = 18 };
            _sg = new ChanSlider(gv, Color.FromArgb(60,  180, 80)) { Left = sx, Top = 80,  Width = sw, Height = 18 };
            _sb = new ChanSlider(bv, Color.FromArgb(60,  120, 220)){ Left = sx, Top = 102, Width = sw, Height = 18 };

            Controls.Add(new Label { Text = "R", Left = sx - 14, Top = 60, AutoSize = true, ForeColor = CFG3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7f) });
            Controls.Add(new Label { Text = "G", Left = sx - 14, Top = 82, AutoSize = true, ForeColor = CFG3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7f) });
            Controls.Add(new Label { Text = "B", Left = sx - 14, Top = 104, AutoSize = true, ForeColor = CFG3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7f) });
            Controls.AddRange(new Control[] { _sr, _sg, _sb });

            // ── HEX display ─────────────────────────────────────────
            _hexBox = new TextBox { Left = 10, Top = 128, Width = 90, Height = 18,
                Font = new Font("Consolas", 7.5f), ForeColor = CFG2, BackColor = CB4,
                BorderStyle = BorderStyle.FixedSingle, ReadOnly = true };
            Controls.Add(_hexBox);
            Controls.Add(new Label { Text = "HEX", Left = 10, Top = 114, AutoSize = true,
                ForeColor = CFG3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 6.5f) });

            // ── Footer: time label + Apply All ──────────────────────
            string timeTxt = slot < 0 ? "Editing all time periods" : "Editing time period " + slot;
            Controls.Add(new Label { Text = timeTxt, Left = 10, Top = Height - 25,
                AutoSize = false, Width = CW - 90, Height = 18,
                Font = new Font("Segoe UI", 7f), ForeColor = CFG3, BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft });

            var applyAll = new SmoothButton { Text = "Apply All", Left = CW - 80, Top = Height - 28,
                Width = 70, Height = 22, FlatStyle = FlatStyle.Flat, BackColor = CRED,
                ForeColor = Color.White, Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            applyAll.FlatAppearance.BorderSize = 0;
            applyAll.Click += (_, _) => ApplyAll();
            Controls.Add(applyAll);

            // wire events
            _sr.Changed += (_, _) => Sync();
            _sg.Changed += (_, _) => Sync();
            _sb.Changed += (_, _) => Sync();
            UpdateSwatch();
        }

        static float GetF(string wx, string key, int slot) {
            var v = AppState.GV(wx, key, slot);
            return float.TryParse(v, NumberStyles.Float, CI, out float f) ? f : 0f;
        }

        void Sync()
        {
            float r = _sr.Value, g = _sg.Value, b = _sb.Value;
            Save(r, g, b);
            UpdateSwatch();
        }

        void Save(float r, float g, float b)
        {
            string rs = r.ToString("F4", CI), gs = g.ToString("F4", CI), bs = b.ToString("F4", CI);
            if (_slot < 0) {
                for (int t = 0; t < K.TIMES.Length; t++) { AppState.SV(_wx, _tag+"_r", t, rs); AppState.SV(_wx, _tag+"_g", t, gs); AppState.SV(_wx, _tag+"_b", t, bs); }
            } else { AppState.SV(_wx, _tag+"_r", _slot, rs); AppState.SV(_wx, _tag+"_g", _slot, gs); AppState.SV(_wx, _tag+"_b", _slot, bs); }
        }

        void ApplyAll()
        {
            float r = _sr.Value, g = _sg.Value, b = _sb.Value;
            string rs = r.ToString("F4", CI), gs = g.ToString("F4", CI), bs = b.ToString("F4", CI);
            foreach (var wx in K.ALL_WX)
                for (int t = 0; t < K.TIMES.Length; t++) { AppState.SV(wx, _tag+"_r", t, rs); AppState.SV(wx, _tag+"_g", t, gs); AppState.SV(wx, _tag+"_b", t, bs); }
            UpdateSwatch();
        }

        void UpdateSwatch()
        {
            try {
                int r = (int)Math.Clamp(_sr.Value * 255, 0, 255);
                int g = (int)Math.Clamp(_sg.Value * 255, 0, 255);
                int b = (int)Math.Clamp(_sb.Value * 255, 0, 255);
                _swatch.BackColor = Color.FromArgb(r, g, b);
                _swatch.Invalidate();
                _hexBox.Text = $"#{r:X2}{g:X2}{b:X2}";
            } catch { }
        }

        void PickColor(Form owner)
        {
            var dlg = new ColorPickerForm(_swatch.BackColor);
            // position near the swatch on screen
            var pt = _swatch.PointToScreen(new Point(_swatch.Width + 6, 0));
            var scr = Screen.FromPoint(pt).WorkingArea;
            dlg.Left = Math.Clamp(pt.X, scr.Left, scr.Right  - dlg.Width);
            dlg.Top  = Math.Clamp(pt.Y, scr.Top,  scr.Bottom - dlg.Height);
            if (dlg.ShowDialog(owner) != DialogResult.OK) return;
            var c = dlg.SelectedColor;
            _sr.Value = c.R / 255f;
            _sg.Value = c.G / 255f;
            _sb.Value = c.B / 255f;
            Sync();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_sr == null || _sg == null || _sb == null) return;
            int sx = 62, sw = Math.Max(10, Width - sx - 10);
            _sr.Width = sw; _sg.Width = sw; _sb.Width = sw;
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // ChanSlider  —  thin coloured slider (0..1)
    // ═══════════════════════════════════════════════════════════════


    class ChanSlider : Panel
    {
        float _val;
        readonly Color _fill;
        public event EventHandler? Changed;

        public float Value {
            get => _val;
            set { _val = Math.Clamp(value, 0f, 1f); Invalidate(); }
        }

        static Color CB4  => Ui.Shade(20);

        // ── Prop Manager ────────────────────────────────────────────────

        static readonly Color CFG  = Color.FromArgb(215, 215, 225);

        public ChanSlider(float init, Color fill)
        {
            _val = Math.Clamp(init, 0f, 1f); _fill = fill;
            DoubleBuffered = true; Cursor = Cursors.Hand;
            MouseDown += (_, e) => Set(e.X);
            MouseMove += (_, e) => { if (e.Button == MouseButtons.Left) Set(e.X); };
            Paint += (_, e) => Draw(e.Graphics);
        }

        void Set(int x) { const int P = 6; _val = Math.Clamp((float)(x - P) / (Width - P * 2), 0f, 1f); Invalidate(); Changed?.Invoke(this, EventArgs.Empty); }

        void Draw(Graphics g)
        {
            if (Width < 14 || Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const int P = 6;
            int cy = Height / 2, tw = Width - P * 2;
            int fw = (int)(_val * tw);
            // track
            g.FillRectangle(new SolidBrush(CB4), P, cy - 2, tw, 4);
            if (fw > 0) g.FillRectangle(new SolidBrush(_fill), P, cy - 2, fw, 4);
            // thumb
            int tx = P + fw;
            g.FillEllipse(new SolidBrush(Color.FromArgb(60, 60, 75)), tx - 6, cy - 6, 12, 12);
            g.FillEllipse(new SolidBrush(CFG), tx - 4, cy - 4, 8, 8);
        }
    }
}
