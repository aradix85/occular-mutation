using XRL;
using XRL.UI;

namespace OccularMutation
{
    // The mod's own options. Qud fills them in, at the start and after each change; their defaults stand in Options.xml.
    [HasOptionFlagUpdate(Prefix = Prefix)]
    internal static class OwnOptions
    {
        private const string Prefix = "OptionOccularMutation";

        [OptionFlag] internal static bool MovementSounds = false, Light = false, Time = false;
        [OptionFlag] internal static string Sightings = null, Surroundings = null;

        internal static void Set(string name, string value) => Options.SetOption(Prefix + name, value);

        internal static void Set(string name, bool value) => Options.SetOption(Prefix + name, value);
    }
}
