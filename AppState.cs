using System.Collections.Generic;

namespace FightClub_TC
{
    static class AppState
    {
        public static string Base  = "";
        public static string XmlP  = "";

        // Color values: key = "wx|tag_r|slot" e.g. "EXTRASUNNY|sky_zenith_col_r|0"
        public static Dictionary<string, string> Vals = new();

        // Light values: key = "wx|t" -> (ldm, amb)
        public static Dictionary<string, (string ldm, string amb)> Wxv = new();

        public static string CurCat = "Sky Colouring";
        public static int    CurT   = -1;   // -1 = All Day
        public static string CurWx  = "EXTRASUNNY";
        public static Dictionary<int,string> WxSel = new();

        public static string VKey(string wx, string tag, int slot) => $"{wx}|{tag}|{slot}";
        public static string WKey(string wx, int t) => $"{wx}|{t}";

        public static string GV(string wx, string tag, int slot)
        {
            var k = VKey(wx, tag, slot);
            if (!Vals.TryGetValue(k, out var v)) { Vals[k] = "0.0000"; return "0.0000"; }
            return v;
        }

        public static void SV(string wx, string tag, int slot, string val)
        {
            if (!float.TryParse(val, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float f))
                f = 0f;
            Vals[VKey(wx, tag, slot)] = f.ToString("F4",
                System.Globalization.CultureInfo.InvariantCulture);
        }

        public static (string ldm, string amb) GWx(string wx, int t)
        {
            var k = WKey(wx, t);
            if (!Wxv.TryGetValue(k, out var v))
            {
                var d = K.LDEF.TryGetValue(wx, out var dd) ? dd : ("1.0000","0.5000");
                Wxv[k] = d; return d;
            }
            return v;
        }
    }
}
