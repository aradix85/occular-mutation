using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using XRL;
using XRL.World;

namespace OccularMutation
{
    // Some things Qud only shows as words that float up from a creature, such as "*long sword broken*" or "*mobility impaired*".
    [HarmonyPatch, HasGameBasedStaticCache]
    internal static class FloatingSpeech
    {
        private static readonly Regex word = new Regex(@"\p{L}{4,}"), vowel = new Regex("[aeiouy]", RegexOptions.IgnoreCase);
        [GameBasedStaticCache(ClearInstance = true)]
        private static readonly List<string> shown = new List<string>();

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets() =>
            AccessTools.GetDeclaredMethods(typeof(GameObject)).FindAll(method => method.Name == nameof(GameObject.ParticleText));

        [HarmonyPostfix]
        private static void Shown(GameObject __instance, string Text)
        {
            string text = SpokenText.Clean(Text).Trim('*', ' ');
            if (__instance.IsPlayer()) shown.Add(text);
            else if (word.IsMatch(text) && __instance.IsVisible()) shown.Add(__instance.DisplayNameOnlyStripped + ": " + text);
        }

        // What floated up since the previous call and was not said in other words.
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
            var held = word.Matches(line).Cast<Match>().Select(match => Stem(match.Value)).ToHashSet();
            return word.Matches(text).Cast<Match>().All(match => held.Contains(Stem(match.Value)));
        }

        // The first letter and the next consonants, which the forms of an English word share: broken and breaks, rusted and rusts.
        private static string Stem(string word)
        {
            string stem = word.Substring(0, 1) + vowel.Replace(word.Substring(1), "");
            // Too few of them would make "fire" and "free" the same.
            return (stem.Length < 3 ? word : stem.Substring(0, 3)).ToLowerInvariant();
        }
    }
}
