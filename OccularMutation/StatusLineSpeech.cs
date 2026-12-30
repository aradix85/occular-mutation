using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL;
using XRL.UI;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The line at the bottom of the screen in which Qud says that it saves, waits, rests or makes a place. What is under way has
    // dots: most of it is over at once, so it is said when it still stands after a second, and once, however far it counts.
    // What counts, turns mostly, is what the player waits for, so its end is said, however short it was.
    [HarmonyPatch(typeof(LoadingStatusWindow), nameof(LoadingStatusWindow.Update))]
    internal static class StatusLineSpeech
    {
        private const string dots = "...";
        private static readonly Regex count = new Regex(@"\d+");
        private static string last = "";
        private static float since;
        private static bool said;

        [HarmonyPostfix]
        private static void Read(LoadingStatusWindow __instance, float ___CurrentAlpha)
        {
            if (The.Game == null) return; // Qud itself is still starting
            string line = ___CurrentAlpha > 0f ? Clean(__instance.StatusText.text) : "";
            if (count.Replace(line, "") != count.Replace(last, ""))
            {
                // Waiting ends in "Done waiting.", but of a rest until healed the line only goes.
                if (line.Length == 0 && last.Contains(dots) && count.IsMatch(last)) SpeechWish.Announce(Ended(last), false);
                since = Time.unscaledTime;
                said = false;
            }
            last = line;
            if (said || line.Length == 0 || OwnFiles.Loaded.ContainsKey(line)) return;
            bool underWay = line.Contains(dots);
            if (underWay && (!__instance.WantsToBeSeen || Time.unscaledTime - since < 1f)) return;
            said = true;
            SpeechWish.Announce(line, false, carry: !underWay);
        }

        internal static string Ended(string line) => line.Replace(dots, _S("WaitingEnded"));

        // Qud also names there each of its own files that it loads when it first needs one; that is no news.
        [HarmonyPatch(typeof(Loading), nameof(Loading.LoadTask))]
        private static class OwnFiles
        {
            internal static readonly ConcurrentDictionary<string, bool> Loaded = new ConcurrentDictionary<string, bool>(); // Qud loads on its own thread

            [HarmonyPrefix]
            private static void Load(string description) => Loaded[Clean(description)] = true;
        }
    }
}
