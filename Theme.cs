using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FightClub_TC
{
    static class Th
    {
        public static readonly Color BG    = ColorFromHex("#0d0d13");
        public static readonly Color BG2   = ColorFromHex("#141420");
        public static readonly Color BG3   = ColorFromHex("#1c1c28");
        public static readonly Color BG4   = ColorFromHex("#242432");
        public static readonly Color BG5   = ColorFromHex("#2e2e3e");
        public static readonly Color ACC   = ColorFromHex("#1a1a28");
        public static readonly Color RED   = ColorFromHex("#2563eb");
        public static readonly Color TEAL  = ColorFromHex("#00b8d4");
        public static readonly Color FG    = ColorFromHex("#dde1f0");
        public static readonly Color FG2   = ColorFromHex("#6a6e90");
        public static readonly Color FG3   = ColorFromHex("#3e4058");
        public static readonly Color GREEN = ColorFromHex("#22a85a");
        public static readonly Color WARN  = ColorFromHex("#e8900c");

        static Color ColorFromHex(string h)
        {
            h = h.TrimStart('#');
            return Color.FromArgb(
                Convert.ToInt32(h[0..2], 16),
                Convert.ToInt32(h[2..4], 16),
                Convert.ToInt32(h[4..6], 16));
        }

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static double EaseOut(double t) => 1.0 - Math.Pow(1.0 - Math.Clamp(t, 0, 1), 3);
        public static double EaseOutQuint(double t) => 1.0 - Math.Pow(1.0 - Math.Clamp(t, 0, 1), 5);

        public static void FillRoundRect(Graphics g, Brush br, Rectangle r, int rad)
        {
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            if (rad <= 0) { g.FillRectangle(br, r); return; }
            int d = rad * 2;
            using var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right-d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
            p.CloseFigure(); g.FillPath(br, p);
        }

        public static void DrawRoundRect(Graphics g, Pen pen, Rectangle r, int rad)
        {
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            if (rad <= 0) { g.DrawRectangle(pen, r); return; }
            int d = rad * 2;
            using var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right-d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
            p.CloseFigure(); g.DrawPath(pen, p);
        }
    }
}
