using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Windows.Forms;

namespace FightClub_TC
{
    // ── FiveM detection ───────────────────────────────────────────────────────
    static class FiveM
    {
        public static List<string> FindAll()
        {
            var roots = new List<string>();
            var seen  = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            var desk  = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            var cands = new List<string> {
                Path.Combine(local, "FiveM", "FiveM.app"),
                Path.Combine(local, "FiveM"),
                Path.Combine(desk, "FiveM.app"),
                Path.Combine(desk, "FiveM", "FiveM.app"),
            };

            // Also scan desktop subfolders one level deep
            try {
                foreach (var d in Directory.GetDirectories(desk))
                    cands.Add(d);
            } catch { }

            foreach (var c in cands) {
                try {
                    if (string.IsNullOrEmpty(c)) continue;
                    var norm = Path.GetFullPath(c);
                    if (!seen.Add(norm.ToLowerInvariant())) continue;
                    if (Directory.Exists(Path.Combine(norm, "citizen")))
                        roots.Add(norm);
                } catch { }
            }
            return roots;
        }

        public static string XmlFor(string root) =>
            Path.Combine(root, "citizen", "common", "data", "timecycle", "fightclub_custom.xml");
    }

    // ── Embedded files ────────────────────────────────────────────────────────
    static class Embed
    {
        static Dictionary<string, string>? _cache;

        public static Dictionary<string, string> Files {
            get {
                if (_cache != null) return _cache;
                var asm  = Assembly.GetExecutingAssembly();
                var name = asm.GetManifestResourceNames()
                              .FirstOrDefault(n => n.EndsWith("embed.json"))
                           ?? throw new Exception("embed.json resource not found in assembly");
                using var stream = asm.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                _cache = JsonSerializer.Deserialize<Dictionary<string,string>>(reader.ReadToEnd())
                         ?? new Dictionary<string,string>();
                return _cache;
            }
        }
    }

    // ── Install result ────────────────────────────────────────────────────────
    static class Installer
    {
        public static void RelaunchAsAdmin()
        {
            var exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            try {
                Process.Start(new ProcessStartInfo(exe) {
                    UseShellExecute = true,
                    Verb            = "runas"
                });
            } catch { }
            Application.Exit();
        }
    }

    // ── XML Engine ────────────────────────────────────────────────────────────
    static class XmlEngine
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        static readonly Regex RxCycle = new Regex(
            @"<cycle\s+name=""(\w+)""[^>]*>([\s\S]*?)</cycle>",
            RegexOptions.Compiled);
        static readonly Regex RxRegion = new Regex(
            @"<region\s+name=""GLOBAL"">([\s\S]*?)</region>",
            RegexOptions.Compiled);
        static readonly Regex RxColorTag = new Regex(
            @"<((?:sky|fog)_[a-z_]+?_[rgb])>\s*([^<]+?)\s*</\1>",
            RegexOptions.Compiled);
        static readonly Regex RxLdm = new Regex(
            @"<light_dir_mult>\s*([^<]+?)\s*</light_dir_mult>",
            RegexOptions.Compiled);
        static readonly Regex RxAmb = new Regex(
            @"<light_directional_amb_intensity>\s*([^<]+?)\s*</light_directional_amb_intensity>",
            RegexOptions.Compiled);
        static readonly Regex RxSaveTag = new Regex(
            @"<((?:sky|fog)_\w+?_[rgb]|light_dir_mult|light_directional_amb_intensity)>[^<]+?</\1>",
            RegexOptions.Compiled);

        public static void Load(string xml)
        {
            AppState.Vals.Clear();
            AppState.Wxv.Clear();
            K.ALL_WX = K.ALL_WX.Union(RxCycle.Matches(xml).Select(m => m.Groups[1].Value)).ToArray();

            foreach (Match cm in RxCycle.Matches(xml)) {
                var wx = cm.Groups[1].Value;
                if (!K.ALL_WX.Contains(wx)) continue;
                var block = cm.Groups[2].Value;

                // Parse color tags
                var regionMatch = RxRegion.Match(block);
                var src = regionMatch.Success ? regionMatch.Groups[1].Value : block;
                var seen = new HashSet<string>();

                foreach (Match tm in RxColorTag.Matches(src)) {
                    var tag = tm.Groups[1].Value;
                    if (!seen.Add(tag)) continue;
                    var parts = tm.Groups[2].Value.Trim()
                                  .Split(new[]{' ','\t','\r','\n'}, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < Math.Min(parts.Length, K.TIMES.Length); i++) {
                        if (float.TryParse(parts[i], NumberStyles.Float, CI, out float v))
                            AppState.Vals[AppState.VKey(wx, tag, i)] = v.ToString("F4", CI);
                    }
                }

                // Parse light values
                Parse1D(RxLdm, block, wx, (ti, v) => {
                    var cur = AppState.GWx(wx, ti);
                    AppState.Wxv[AppState.WKey(wx, ti)] = (v, cur.amb);
                });
                Parse1D(RxAmb, block, wx, (ti, v) => {
                    var cur = AppState.GWx(wx, ti);
                    AppState.Wxv[AppState.WKey(wx, ti)] = (cur.ldm, v);
                });
            }
        }

        static void Parse1D(Regex rx, string block, string wx, Action<int, string> set)
        {
            var m = rx.Match(block);
            if (!m.Success) return;
            var parts = m.Groups[1].Value.Trim()
                         .Split(new[]{' ','\t','\r','\n'}, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < Math.Min(parts.Length, K.TIMES.Length); i++) {
                if (float.TryParse(parts[i], NumberStyles.Float, CI, out float v))
                    set(i, v.ToString("F4", CI));
            }
        }

        public static string Save(string original, string? forceWx = null, int forceTime = -1)
        {
            return RxCycle.Replace(original, cm => {
                var wx = cm.Groups[1].Value;
                if (!K.ALL_WX.Contains(wx)) return cm.Value;
                if (forceWx != null && wx != forceWx) return cm.Value;

                // Read edits from the selected cycle
                string srcWx = forceWx ?? wx;

                // Collect current tag values from the cycle block
                var tagVals = new Dictionary<string, List<string>>();
                foreach (Match tm in RxColorTag.Matches(cm.Value)) {
                    var tag = tm.Groups[1].Value;
                    if (tagVals.ContainsKey(tag)) continue;
                    tagVals[tag] = tm.Groups[2].Value.Trim()
                        .Split(new[]{' ','\t','\r','\n'}, StringSplitOptions.RemoveEmptyEntries)
                        .ToList();
                }

                // Overlay user edits from selected cycle
                foreach (var (key, val) in AppState.Vals) {
                    var parts = key.Split('|');
                    if (parts.Length != 3 || parts[0] != srcWx) continue;
                    var tag = parts[1];
                    if (!int.TryParse(parts[2], out int ti)) continue;
                    if (!tagVals.ContainsKey(tag))
                        tagVals[tag] = Enumerable.Repeat("0.0000", K.TIMES.Length).ToList();
                    while (tagVals[tag].Count < K.TIMES.Length) tagVals[tag].Add("0.0000");
                    tagVals[tag][ti] = val;
                }

                // Fill zero slots
                foreach (var lst in tagVals.Values) {
                    while (lst.Count < K.TIMES.Length) lst.Add("0.0000");
                    var first = lst.FirstOrDefault(s =>
                        float.TryParse(s, NumberStyles.Float, CI, out float f) && f != 0f);
                    if (first != null)
                        for (int i = 0; i < lst.Count; i++)
                            if (float.TryParse(lst[i], NumberStyles.Float, CI, out float f) && f == 0f)
                                lst[i] = first;
                }

                // Apply the selected time slot across all slots
                if (forceTime >= 0 && forceTime < K.TIMES.Length) {
                    foreach (var lst in tagVals.Values) {
                        if (lst.Count > forceTime) {
                            string v = lst[forceTime];
                            for (int i = 0; i < lst.Count; i++) lst[i] = v;
                        }
                    }
                }

                // Light values from selected cycle
                var ldmList = new List<string>();
                var ambList = new List<string>();
                for (int ti = 0; ti < K.TIMES.Length; ti++) {
                    int srcTi = (forceTime >= 0) ? forceTime : ti;
                    var wxv = AppState.GWx(srcWx, srcTi);
                    ldmList.Add(wxv.ldm);
                    ambList.Add(wxv.amb);
                }
                tagVals["light_dir_mult"]                  = ldmList;
                tagVals["light_directional_amb_intensity"] = ambList;

                return RxSaveTag.Replace(cm.Value, tm2 => {
                    var tn = tm2.Groups[1].Value;
                    return tagVals.TryGetValue(tn, out var vals)
                        ? $"<{tn}> {string.Join(" ", vals)} </{tn}>"
                        : tm2.Value;
                });
            });
        }
    }
}
