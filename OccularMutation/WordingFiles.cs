using System;
using System.Linq;
using System.Xml;
using HarmonyLib;
using XRL;

namespace OccularMutation
{
    // Gives Wording the files of all mods: ours first, then what others change in it, in the order in which Qud loads them. The files
    // have a root of their own, for the texts in a file with the game's root <strings> would take the place of words of the game.
    // It reads as soon as Qud knows all mods and before it starts anything else, for that already asks the mod for texts.
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.ResetModSensitiveStaticCaches))]
    internal static class WordingFiles
    {
        [HarmonyPrefix]
        private static void Load()
        {
            var ours = ModManager.GetMod(typeof(WordingFiles).Assembly);
            foreach (var file in DataManager.GetXMLFilesWithRoot("occularmutation").OrderBy(file => file.Mod != ours))
            {
                // Not with Qud's own reader, which takes a file for the old character set of its font.
                try { using (var xml = XmlReader.Create(file.Path)) Wording.Read(xml); }
                // An error of somebody else's file would leave the start of the game unfinished.
                catch (Exception error) { MetricsManager.LogPotentialModError(file.Mod, file.Path + ": " + error.Message); }
            }
        }
    }
}
