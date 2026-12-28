using System.Collections.Generic;

namespace FightClub_TC
{
    static class K
    {
        public static readonly string[] TIMES = {
            "00:00","02:00","04:00","06:00","07:00","08:00","09:00",
            "12:00","15:00","18:00","20:00","22:00","23:00"
        };

        public static string[] ALL_WX = {
            "EXTRASUNNY","CLEAR","CLOUDS","SMOG","FOGGY","OVERCAST","RAIN",
            "THUNDER","CLEARING","NEUTRAL","SNOWLIGHT","BLIZZARD","SNOW","XMAS","HALLOWEEN"
        };

        public static readonly Dictionary<string, string> WX_ICO = new()
        {
            ["EXTRASUNNY"]="☀",  ["CLEAR"]="🌤",    ["CLOUDS"]="⛅",
            ["SMOG"]="🌫",       ["FOGGY"]="🌫",     ["OVERCAST"]="☁",
            ["RAIN"]="🌧",       ["THUNDER"]="⛈",   ["CLEARING"]="🌦",
            ["NEUTRAL"]="●",     ["SNOWLIGHT"]="❄", ["BLIZZARD"]="🌨",
            ["SNOW"]="❄",        ["XMAS"]="🎄",      ["HALLOWEEN"]="🎃"
        };

        // Category name -> (icon, list of (display name, xml tag prefix))
        public static readonly (string icon, (string dname, string tag)[] pars)[] CATS = {
            ("☀", new[] {
                ("Zenith Color",        "sky_zenith_col"),
                ("Zenith Transition",   "sky_zenith_transition_col"),
                ("Azimuth East",        "sky_azimuth_east_col"),
                ("Azimuth Transition",  "sky_azimuth_transition_col"),
                ("Azimuth West",        "sky_azimuth_west_col"),
                ("Sky Plane",           "sky_plane"),
            }),
            ("☁", new[] {
                ("Cloud Mid",    "sky_cloud_mid_col"),
                ("Cloud Base",   "sky_cloud_base_col"),
                ("Cloud Shadow", "sky_cloud_shadow_col"),
                ("Small Cloud",  "sky_small_cloud_col"),
            }),
            ("✦", new[] { ("Moon Color", "sky_moon_col") }),
            ("⊙", new[] { ("Sun Color", "sky_sun_col"), ("Sun Disc", "sky_sun_disc_col") }),
            ("◌", new[] {
                ("Fog Near", "fog_near_col"), ("Fog", "fog_col"),
                ("Fog Moon", "fog_moon_col"),("Fog East", "fog_east_col"),
                ("Fog Haze", "fog_haze_col"),
            }),
        };

        public static readonly string[] CAT_NAMES = {
            "Sky Colouring","Main Clouds","Stars & Moon","Sun Variables","Fog Variables"
        };

        public static readonly Dictionary<string, (string ldm, string amb)> LDEF = new()
        {
            ["EXTRASUNNY"]=("2.0000","1.0000"), ["CLEAR"]    =("1.8000","0.9000"),
            ["CLOUDS"]    =("1.2000","0.6000"), ["SMOG"]     =("0.9000","0.4000"),
            ["FOGGY"]     =("0.8000","0.3000"), ["OVERCAST"] =("0.9000","0.5000"),
            ["RAIN"]      =("0.4000","0.3000"), ["THUNDER"]  =("0.2000","0.0100"),
            ["CLEARING"]  =("1.4000","0.7000"), ["NEUTRAL"]  =("1.2000","0.6000"),
            ["SNOWLIGHT"] =("1.0000","0.6000"), ["BLIZZARD"] =("0.5000","0.4000"),
            ["SNOW"]      =("1.0000","0.6000"), ["XMAS"]     =("1.0000","0.6000"),
            ["HALLOWEEN"] =("0.5000","0.3000"),
        };
    }
}
