using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FightClub_TC
{
    // Finds the sky in a picture and takes its real colors. No UI and no model, works on a pixel array.
    static class SkyCore
    {
        record struct P(int X, int Y, Color C);

        static int Diff(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
        static int Light(Color c) => (c.R * 3 + c.G * 6 + c.B) / 10;
        static int Chroma(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
        static bool Plant(Color c) => c.G > c.R + 8 && c.G > c.B + 8;

        public static bool[,] FindSky(Color[,] px)
        {
            int w = px.GetLength(0), h = px.GetLength(1);
            var sky = new bool[w, h];
            var queue = new Queue<(int x, int y)>();
            (int dx, int dy)[] steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

            void Seed(int x, int y)
            {
                if (sky[x, y] || Plant(px[x, y])) return;
                sky[x, y] = true; queue.Enqueue((x, y));
            }

            // grow down from the top edge; a sharp change (roof, tree, mountain) stops it
            for (int x = 0; x < w; x++)
                if (x == 0 || Diff(px[x, 0], px[x - 1, 0]) < 30) Seed(x, 0);
            while (queue.Count > 0) {
                var (x, y) = queue.Dequeue();
                foreach (var (dx, dy) in steps) {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || sky[nx, ny]) continue;
                    if (Diff(px[x, y], px[nx, ny]) < 24) Seed(nx, ny);
                }
            }

            // clouds with hard edges are holes in the sky: whatever the ground cannot reach is sky too
            var ground = new bool[w, h];
            void Ground(int x, int y)
            {
                if (ground[x, y] || sky[x, y]) return;
                ground[x, y] = true; queue.Enqueue((x, y));
            }
            for (int x = 0; x < w; x++) Ground(x, h - 1);
            for (int y = h / 2; y < h; y++) { Ground(0, y); Ground(w - 1, y); }
            while (queue.Count > 0) {
                var (x, y) = queue.Dequeue();
                foreach (var (dx, dy) in steps) {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < w && ny < h) Ground(nx, ny);
                }
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    if (!ground[x, y] && !Plant(px[x, y])) sky[x, y] = true;
            return sky;
        }

        static Color Median(List<P> l)
        {
            int Mid(Func<Color, int> f) => l.Select(p => f(p.C)).OrderBy(v => v).ElementAt(l.Count / 2);
            return Color.FromArgb(Mid(c => c.R), Mid(c => c.G), Mid(c => c.B));
        }

        // splits a height band into clear sky (more colorful) and clouds
        static (List<P> clear, List<P> cloud) Split(List<P> band)
        {
            var ordered = band.OrderBy(p => Light(p.C)).ToList();
            Color a = ordered[ordered.Count / 20].C, b = ordered[ordered.Count * 19 / 20].C;
            var first = new List<P>(); var second = new List<P>();
            for (int i = 0; i < 6; i++) {
                first = band.Where(p => Diff(p.C, a) <= Diff(p.C, b)).ToList();
                second = band.Where(p => Diff(p.C, a) > Diff(p.C, b)).ToList();
                if (first.Count == 0 || second.Count == 0) return (band, new List<P>());
                a = Median(first); b = Median(second);
            }
            if (Diff(a, b) < 45) return (band, new List<P>());
            var (clear, cloud) = Chroma(a) >= Chroma(b) ? (first, second) : (second, first);
            // hardly any clear sky in this band: keep what is really there
            return clear.Count < band.Count / 10 ? (band, cloud) : (clear, cloud);
        }

        // null = this picture has no usable sky
        public static Dictionary<string, Color>? Measure(Color[,] px)
        {
            int w = px.GetLength(0), h = px.GetLength(1);
            var mask = FindSky(px);
            var sky = new List<P>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (mask[x, y]) sky.Add(new P(x, y, px[x, y]));
            if (sky.Count < w * h * 8 / 100) return null;

            // the sky covers a good part of the top edge and is blue, bright, or a dark night tone
            int topEdge = sky.Count(p => p.Y < h / 20);
            Color typical = Median(sky);
            bool skyTone = typical.B >= typical.R - 10 || Light(typical) > 105;
            if (!skyTone || topEdge < w * (h / 20) * 30 / 100) return null;

            List<P> Band(double from, double to) =>
                sky.GetRange((int)(sky.Count * from), Math.Max(1, (int)(sky.Count * (to - from))));

            var clouds = new List<P>();
            for (int i = 0; i < 5; i++) clouds.AddRange(Split(Band(i * 0.2, i * 0.2 + 0.2)).cloud);
            Color Clear(List<P> band) => Median(Split(band).clear);

            var low = Band(0.75, 1);
            Color Side(bool right)
            {
                var part = low.Where(p => right ? p.X >= w * 2 / 3 : p.X < w / 3).ToList();
                return Clear(part.Count > 20 ? part : low);
            }

            Color zenith = Clear(Band(0, 0.12)), upper = Clear(Band(0.25, 0.4)),
                  middle = Clear(Band(0.45, 0.6)), horizon = Clear(Band(0.85, 1));

            var pool = (clouds.Count > sky.Count / 50 ? clouds : sky).OrderBy(p => Light(p.C)).ToList();
            Color Cloud(double at) => Median(pool.GetRange((int)(pool.Count * Math.Max(0, at - 0.07)),
                Math.Max(1, pool.Count * 14 / 100)));
            Color light = Cloud(0.85), shade = Cloud(0.15), cloud = Cloud(0.5);

            var brightest = sky.OrderByDescending(p => Light(p.C)).Take(Math.Max(1, sky.Count / 200)).ToList();
            Color sun = Median(brightest);

            return new Dictionary<string, Color> {
                ["zenith"] = zenith, ["zenith_trans"] = upper,
                ["azimuth_east"] = Side(true), ["azimuth_trans"] = horizon, ["azimuth_west"] = Side(false),
                ["sky_plane"] = middle,
                ["cloud_mid"] = cloud, ["cloud_base"] = light, ["cloud_shadow"] = shade, ["small_cloud"] = light,
                ["sun"] = sun, ["sun_disc"] = sun,
                ["fog_near"] = horizon, ["fog"] = horizon, ["fog_east"] = Side(true), ["fog_haze"] = horizon,
            };
        }
    }
}
