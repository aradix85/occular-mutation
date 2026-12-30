using XRL;

namespace OccularMutation
{
    // Gives Wording the tables of texts of all mods, in Qud's own order: Strings.xml first, then what a later mod or a translation has.
    [HasModSensitiveStaticCache]
    internal static class WordingFiles
    {
        [ModSensitiveCacheInit]
        public static void Load()
        {
            foreach (var xml in DataManager.YieldXMLStreamsWithRoot("strings", IncludeBase: false)) Wording.Read(xml);
        }
    }
}
