using System.Xml;
using HarmonyLib;
using XRL;

namespace OccularMutation
{
    // Gives Wording the files of all mods, in Qud's own order: Strings.xml first, then what a later mod or a translation has. The files
    // have a root of their own, for the texts in a file with the game's root <strings> would take the place of words of the game.
    // It reads as soon as Qud knows all mods and before it starts anything else, for that already asks the mod for texts.
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.ResetModSensitiveStaticCaches))]
    internal static class WordingFiles
    {
        [HarmonyPrefix]
        private static void Load()
        {
            foreach (var file in DataManager.GetXMLFilesWithRoot("occularmutation"))
            {
                // Not with Qud's own reader, which takes a file for the old character set of its font.
                try { using (var xml = XmlReader.Create(file.Path)) Wording.Read(xml); }
                catch (XmlException error) { MetricsManager.LogPotentialModError(file.Mod, file.Path + ": " + error.Message); }
            }
        }
    }
}
