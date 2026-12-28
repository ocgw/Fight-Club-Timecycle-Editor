using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FightClub_TC
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Toast notification (bottom-center of parent)
    // ══════════════════════════════════════════════════════════════════════════
    class Toast
    {
        readonly Form _parent;
        Form? _wnd;
        readonly Timer _hide = new Timer { Interval = 2800 };

        public Toast(Form parent)
        {
            _parent = parent;
            _hide.Tick += (_, _) => Kill();
        }

        public void Show(string msg, Color col)
        {
            Kill();
            using var f = new Font("Segoe UI", 9f);
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            int tw = (int)g.MeasureString(msg, f).Width + 36;

            _wnd = new Form {
                FormBorderStyle = FormBorderStyle.None,
                BackColor = Th.BG3, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Size = new Size(tw, 34), Opacity = 0.96, TopMost = true
            };
            var lbl = new Label {
                Text = msg, ForeColor = col, BackColor = Color.Transparent,
                AutoSize = false, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 9f)
            };
            _wnd.Controls.Add(lbl);
            _wnd.Paint += (_, e) => e.Graphics.DrawRectangle(new Pen(Th.BG5), 0, 0, _wnd.Width-1, _wnd.Height-1);
            _wnd.Location = new Point(
                _parent.Left + (_parent.Width - tw) / 2,
                _parent.Bottom - 48);
            _wnd.Show(_parent);
            _hide.Stop(); _hide.Start();
        }

        void Kill() { _hide.Stop(); _wnd?.Close(); _wnd?.Dispose(); _wnd = null; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  TrackSlider — custom horizontal slider for cycle values
    // ══════════════════════════════════════════════════════════════════════════
    class TrackSlider : Panel
    {
        readonly float _min, _max;
        int _steps;     // internal int steps (0..MaxSteps)
        int MaxSteps => (int)((_max - _min) * 100);

        public float FloatValue
        {
            get => _min + _steps / 100f;
            set { _steps = Math.Clamp((int)((value - _min) * 100), 0, MaxSteps); Invalidate(); }
        }

        public event EventHandler? Changed;

        public TrackSlider(float min, float max, float initial)
        {
            _min = min; _max = max;
            _steps = Math.Clamp((int)((initial - min) * 100), 0, MaxSteps);
            Height = 22; DoubleBuffered = true; Cursor = Cursors.Hand;

            MouseDown += (_, e) => { SetFromX(e.X); };
            MouseMove += (_, e) => { if (e.Button == MouseButtons.Left) SetFromX(e.X); };
            Paint += (_, e) => Draw(e.Graphics);
        }

        void SetFromX(int x)
        {
            const int P = 8;
            float t = Math.Clamp((float)(x - P) / (Width - P * 2), 0, 1);
            _steps = (int)(t * MaxSteps);
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const int P = 8;
            int cy = Height / 2;
            int tW = Width - P * 2;
            int fW = MaxSteps > 0 ? (int)((float)_steps / MaxSteps * tW) : 0;

            // Track bg
            using var bgBr = new SolidBrush(Th.BG4);
            g.FillRectangle(bgBr, P, cy - 2, tW, 4);
            // Filled
            if (fW > 1) {
                using var tBr = new SolidBrush(Th.TEAL);
                g.FillRectangle(tBr, P, cy - 2, fW, 4);
            }
            // Thumb
            int tx = P + fW;
            using var fgBr = new SolidBrush(Th.FG);
            using var borderBr = new SolidBrush(Th.BG5);
            g.FillEllipse(borderBr, tx - 7, cy - 7, 14, 14);
            g.FillEllipse(fgBr,     tx - 5, cy - 5, 10, 10);
        }
    }
}
