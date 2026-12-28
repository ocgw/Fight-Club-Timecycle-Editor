using System;
using System.IO;
using System.Windows.Forms;

namespace FightClub_TC
{
    // Makes sure a saved timecycle file really lands where FiveM reads it
    static class Deploy
    {
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FiveM", "FiveM.app", "citizen", "common", "data", "timecycle");

        public static void ToCitizen(IWin32Window owner, string saved)
        {
            try {
                string target = Path.Combine(Folder, Path.GetFileName(saved));
                if (string.Equals(Path.GetFullPath(saved), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
                if (!Directory.Exists(Folder)) {
                    MessageBox.Show(owner, "Saved to:\n" + saved + "\n\nThe FiveM timecycle folder was not found, so the game will not see it:\n" + Folder, "Not in FiveM");
                    return;
                }
                string warn = File.Exists(target) ? "The existing file will be backed up first."
                    : "There is no file with this name there, so FiveM may ignore it.";
                if (MessageBox.Show(owner, $"You saved to:\n{saved}\n\nFiveM reads from:\n{Folder}\n\nCopy it there now? {warn}",
                        "Copy to FiveM", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                if (File.Exists(target) && !File.Exists(target + ".bak")) File.Copy(target, target + ".bak");
                File.Copy(saved, target, true);
                MessageBox.Show(owner, "Copied. Close FiveM completely and start it again.", "Done");
            }
            catch (Exception ex) { MessageBox.Show(owner, ex.Message, "Copy failed"); }
        }
    }
}
