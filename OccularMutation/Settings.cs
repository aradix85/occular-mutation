using System;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The numbers and lists that are a choice stand in Settings.xml, in the same form as the texts and changed in the same way.
    internal static class Settings
    {
        internal static int Number(string id) => int.Parse(_S(id));

        internal static int[] Numbers(string id) => Array.ConvertAll(Names(id), int.Parse);

        internal static string[] Names(string id) => Array.ConvertAll(_S(id).Split(','), name => name.Trim());
    }
}
