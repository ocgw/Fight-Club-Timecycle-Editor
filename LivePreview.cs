using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FightClub_TC
{
    class LivePreview : Panel
    {
        const int W = 640, H = 400, NW = 512, HZ = 300;   // HZ = horizon row
        readonly Func<(string wx, int slot)> _state;
        readonly Bitmap _bmp = new(W, H, PixelFormat.Format32bppArgb);
        readonly int[] _data = new int[W * H];
        readonly float[] _noise = new float[NW * NW], _far = new float[W], _near = new float[W];
        readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        readonly PictureBox _view = new() { Left = 10, Top = 36, Width = 540, Height = 338, SizeMode = PictureBoxSizeMode.Zoom };
        bool _big; Rectangle _normal;
        readonly System.Collections.Generic.List<Control> _below = new();
        int[]? _shot; bool[,]? _mask;
        string _cacheKey = ""; string _cycle = "";

        public LivePreview(Func<(string, int)> state)
        {
            _state = state; Width = 560; BackColor = Ui.Shade(6);
            Controls.Add(new Label { Text = "LIVE PREVIEW", Left = 10, Top = 10, AutoSize = true,
                ForeColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
            _view.Image = _bmp; Controls.Add(_view);
            Button("Use my screenshot", 10, () => {
                using var d = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
                if (d.ShowDialog() != DialogResult.OK) return;
                Load(d.FileName);
                try {   // keep it for the next start
                    Directory.CreateDirectory(Path.GetDirectoryName(Remembered)!);
                    File.Copy(d.FileName, Remembered, true);
                } catch { }
            });
            Button("Sample scene", 188, () => { _shot = null; _mask = null; try { File.Delete(Remembered); } catch { } });
            Button("Expand / shrink", 366, Toggle);
            var note = new Label { Text = "Load a GTA V screenshot once (sky visible); it is remembered.",
                Left = 10, Top = 420, AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8f) };
            Controls.Add(note); _below.Add(note);

            // cloud texture: five octaves, tileable, computed once
            for (int y = 0; y < NW; y++)
                for (int x = 0; x < NW; x++) {
                    float sum = 0, amp = 0.5f;
                    for (int o = 0; o < 5; o++, amp *= 0.5f) {
                        int cells = 6 << o;
                        sum += amp * Value(x * cells / (float)NW, y * cells / (float)NW, cells);
                    }
                    _noise[y * NW + x] = sum / 0.97f;
                }
            for (int x = 0; x < W; x++) {
                _far[x] = HZ - 6 - 46 * Value(x / 90f, 2, 64) - 10 * Value(x / 17f, 5, 64);
                _near[x] = HZ - 2 - 16 * Value(x / 50f, 9, 64) - 5 * Value(x / 6f, 11, 128);
            }

            if (File.Exists(Remembered)) Load(Remembered);
            _timer.Tick += (_, _) => { if (Visible && FindForm()?.WindowState != FormWindowState.Minimized) Render(); };
            _timer.Start();
        }

        void Button(string text, int x, Action click)
        {
            var b = new SmoothButton { Text = text, Left = x, Top = 382, Width = 172, Height = 34, FlatStyle = FlatStyle.Flat,
                BackColor = Ui.Shade(20), ForeColor = Color.White, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (_, _) => click();
            Controls.Add(b); _below.Add(b);
        }

        // full page width and back
        void Toggle()
        {
            if (Parent == null) return;
            _big = !_big;
            if (_big) { _normal = Bounds; Bounds = new Rectangle(0, _normal.Top, Parent.Width, _normal.Height); BringToFront(); }
            else Bounds = _normal;
            int h = _big ? Math.Min(Height - 110, (Width - 20) * H / W) : 338;
            int w = _big ? h * W / H : 540;
            _view.SetBounds((Width - w) / 2, 36, w, h);
            foreach (var c in _below) c.Top = c is Label ? h + 82 : h + 44;
        }

        void Load(string path)
        {
            try {
                using var img = new Bitmap(path);
                using var small = new Bitmap(img, W, H);
                var px = new Color[W, H]; var flat = new int[W * H];
                for (int x = 0; x < W; x++)
                    for (int y = 0; y < H; y++) { px[x, y] = small.GetPixel(x, y); flat[y * W + x] = px[x, y].ToArgb(); }
                _mask = SkyCore.FindSky(px); _shot = flat;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        static string Remembered => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FightClub_TC", "preview.img");

        static float Value(float x, float y, int period)
        {
            static float Hash(int a, int b) { unchecked { int n = a * 374761393 + b * 668265263; n = (n ^ (n >> 13)) * 1274126177; return (n & 0xffff) / 65535f; } }
            int xi = (int)x, yi = (int)y; float fx = x - xi, fy = y - yi;
            int a = xi % period, b = (xi + 1) % period, c = yi % period, d = (yi + 1) % period;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float top = Hash(a, c) + (Hash(b, c) - Hash(a, c)) * fx, bottom = Hash(a, d) + (Hash(b, d) - Hash(a, d)) * fx;
            return top + (bottom - top) * fy;
        }

        void Render()
        {
            var (wx, slot) = _state();
            if (slot < 0 || slot >= K.TIMES.Length) slot = 7;   // "All Day" shows noon

            // intensity values come from the XML, read once per cycle
            string key = wx + "|" + AppState.XmlP;
            if (key != _cacheKey) {
                _cacheKey = key;
                _cycle = File.Exists(AppState.XmlP)
                    ? Regex.Match(File.ReadAllText(AppState.XmlP), $"<cycle\\s+name=\"{wx}\"[^>]*>[\\s\\S]*?</cycle>").Value : "";
                _inten.Clear();
            }

            float Get(string tag) => float.TryParse(AppState.Vals.GetValueOrDefault(AppState.VKey(wx, tag, slot)), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0;
            Color Col(string tag, bool lit = true)
            {
                float k = lit ? Inten(tag + "_inten", slot) : 1;
                int C(string s) => (int)Math.Clamp(Get(tag + s) * 255 * k, 0, 255);
                return Color.FromArgb(C("_r"), C("_g"), C("_b"));
            }

            Vector3 V(Color c) => new(c.R, c.G, c.B);
            Vector3 top = V(Col("sky_zenith_col")), mid = V(Col("sky_zenith_transition_col")), east = V(Col("sky_azimuth_east_col")),
                    west = V(Col("sky_azimuth_west_col")), front = V(Col("sky_azimuth_transition_col")),
                    cm = V(Col("sky_cloud_mid_col")), cb = V(Col("sky_cloud_base_col")), cs = V(Col("sky_cloud_shadow_col")),
                    sun = V(Col("sky_sun_col")), disc = V(Col("sky_sun_disc_col")), moon = V(Col("sky_moon_col")), fog = V(Col("fog_col", false));
            if (moon.Length() < 60) moon = new Vector3(215, 220, 235);   // unset moon color: show a pale moon

            int hour = int.Parse(K.TIMES[slot][..2]);
            bool night = hour < 6 || hour >= 21;
            double day = Math.Clamp((hour - 6) / 14.0, 0, 1);
            float sx = (float)(W * (0.12 + 0.76 * day)), sy = (float)(HZ - 30 - 200 * Math.Sin(Math.PI * day));
            float time = _clock.ElapsedMilliseconds / 1000f;
            var shot = _shot; var mask = _mask;

            static float Smooth(float a, float b, float v) { float t = Math.Clamp((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
            static int Pack(Vector3 c, int x, int y)
            {
                float dither = ((x * 37 + y * 17) % 16) / 16f - 0.5f;   // hides color banding
                c = Vector3.Clamp(c + new Vector3(dither), Vector3.Zero, new Vector3(255));
                return unchecked((int)0xFF000000) | (int)c.X << 16 | (int)c.Y << 8 | (int)c.Z;
            }

            Vector3 Sky(int x, int y)
            {
                float u = x / (W - 1f), h = Math.Clamp(1 - y / (float)HZ, 0, 1);
                var low = u < 0.5f ? Vector3.Lerp(west, front, u * 2) : Vector3.Lerp(front, east, u * 2 - 1);
                var c = h < 0.4f ? Vector3.Lerp(low, mid, Smooth(0, 0.4f, h)) : Vector3.Lerp(mid, top, Smooth(0.4f, 1, h));

                float dx = x - sx, dy = y - sy, dist = MathF.Sqrt(dx * dx + dy * dy);
                if (!night) {
                    c = Vector3.Lerp(c, sun, 0.6f * MathF.Exp(-dist / 70));
                    c = Vector3.Lerp(c, disc, 1 - Smooth(9, 13, dist));
                } else {
                    if ((x * 7919 + y * 104729) % 1499 == 0) c = Vector3.Lerp(c, new Vector3(255), 0.6f * h);
                    float md = MathF.Sqrt((x - 480) * (x - 480) + (y - 70) * (y - 70));
                    c = Vector3.Lerp(c, moon, 1 - Smooth(12, 14, md) + 0.12f * MathF.Exp(-md / 30));
                }

                // clouds on a flat layer seen in perspective
                float depth = 1 / (h + 0.09f);
                int nx = (int)((x - W / 2) * depth * 0.24f + time * 7) & (NW - 1), ny = (int)(depth * 62 + time * 2) & (NW - 1);
                float n = _noise[ny * NW + nx];
                float cover = Smooth(0.5f, 0.78f, n) * Smooth(0.02f, 0.2f, h);
                if (cover > 0) {
                    float toLight = n - _noise[((ny + 9) & (NW - 1)) * NW + nx];
                    var cloud = Vector3.Lerp(cm, toLight > 0 ? cb : cs, Math.Clamp(Math.Abs(toLight) * 4, 0, 1));
                    cloud = Vector3.Lerp(cloud, sun, night ? 0 : 0.35f * MathF.Exp(-dist / 120));
                    c = Vector3.Lerp(c, cloud, cover * 0.92f);
                }
                return Vector3.Lerp(c, fog, 0.55f * MathF.Pow(1 - h, 7));
            }

            var horizon = Vector3.Lerp(front, fog, 0.4f);
            var far = Vector3.Lerp(horizon * 0.45f, fog, 0.2f);
            var near = horizon * 0.14f;
            Parallel.For(0, H, y => {
                for (int x = 0; x < W; x++) {
                    int i = y * W + x;
                    if (shot != null) { _data[i] = mask![x, y] ? Pack(Sky(x, y * HZ / H), x, y) : shot[i]; continue; }
                    Vector3 c;
                    if (y < HZ) c = y >= _near[x] ? near : y >= _far[x] ? far : Sky(x, y);
                    else {
                        // water: a rippled, darker mirror of what is above it
                        float below = y - HZ;
                        int rx = Math.Clamp(x + (int)(MathF.Sin(below * 0.9f + time * 2.5f + x * 0.03f) * (1 + below * 0.05f)), 0, W - 1);
                        int ry = Math.Max(0, HZ - 1 - (int)(below * 2.2f));
                        c = ry >= _near[rx] ? near : ry >= _far[rx] ? far : Sky(rx, ry);
                        c *= 0.62f - below * 0.0022f;
                        if (!night) c += sun * (0.35f * MathF.Exp(-Math.Abs(x - sx) / 22) * MathF.Max(0, MathF.Sin(below * 1.7f + time * 4)));
                    }
                    _data[i] = Pack(c, x, y);
                }
            });

            var bits = _bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(_data, 0, bits.Scan0, _data.Length);
            _bmp.UnlockBits(bits);
            _view.Invalidate();
        }

        readonly System.Collections.Generic.Dictionary<string, string[]> _inten = new();

        float Inten(string tag, int slot)
        {
            if (!_inten.TryGetValue(tag, out var v))
                _inten[tag] = v = Regex.Match(_cycle, $"<{tag}>([^<]+)</{tag}>").Groups[1].Value
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return slot < v.Length && float.TryParse(v[slot], NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _bmp.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
