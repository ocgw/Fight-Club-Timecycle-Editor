using System;
using System.Collections.Generic;
using System.Drawing;

namespace FightClub_TC
{
    static class SkyMeasure
    {
        public static Dictionary<string, Color>? Measure(Bitmap source)
        {
            double k = Math.Min(1.0, 360.0 / Math.Max(source.Width, source.Height));
            using var img = new Bitmap(source, Math.Max(8, (int)(source.Width * k)), Math.Max(8, (int)(source.Height * k)));
            var px = new Color[img.Width, img.Height];
            for (int x = 0; x < img.Width; x++)
                for (int y = 0; y < img.Height; y++) px[x, y] = img.GetPixel(x, y);
            return SkyCore.Measure(px);
        }
    }
}
