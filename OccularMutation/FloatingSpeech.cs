using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using XRL.World;

namespace OccularMutation
{
    // Some things Qud only shows as words that float up from a creature, such as "*long sword broken*".
    [HarmonyPatch]
    internal static class FloatingSpeech
    {
        private static readonly Regex word = new Regex(@"\p{L}{4,}");
        private static readonly List<string> shown = new List<string>();

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets() =>
            AccessTools.GetDeclaredMethods(typeof(GameObject)).FindAll(method => method.Name == nameof(GameObject.ParticleText));

        [HarmonyPostfix]
        private static void Shown(GameObject __instance, string Text)
        {
            if (__instance.IsPlayer()) shown.Add(SpokenText.Clean(Text).Trim('*', ' '));
        }

        // What floated up from the player since the previous call and was not said in other words.
        internal static string TakeUnsaid(List<string> said)
        {
            string result = Unsaid(shown, said);
            shown.Clear();
            return result;
        }

        internal static string Unsaid(List<string> shown, List<string> said) =>
            SpokenText.Join(shown.Distinct().Where(text => word.IsMatch(text) && !said.Exists(line => HoldsWords(line, text))).ToArray());

        private static bool HoldsWords(string line, string text)
        {
            foreach (Match match in word.Matches(text))
                if (line.IndexOf(match.Value, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }
    }
}
