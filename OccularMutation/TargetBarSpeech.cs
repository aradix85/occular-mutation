using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using XRL.UI;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // The bar shown while looking, aiming and choosing. Most of it names keys, which stay the same and are read on request.
    // What carries a figure can change under the player's hands: ways of firing and when they are ready, how wide an effect
    // is, which of the things on a square is looked at, whether the view is locked.
    [HarmonyPatch(typeof(PickTargetWindow), nameof(PickTargetWindow.Update))]
    internal static class TargetBarSpeech
    {
        // "2 - Wounding Fire" has only a space before it, everything else a bar.
        private static readonly Regex division = new Regex(@"\s*\|\s*|\s+(?=\S+ - )");
        private static string last = "";

        [HarmonyPostfix]
        private static void Read()
        {
            string view = GameManager.Instance?.CurrentGameView;
            if (view != "Looker" && view != MissileSpeech.View && view != "PickTarget")
            {
                if (last.Length > 0) PickTargetWindow.currentText = last = ""; // else the next picker would open with it
                return;
            }
            string text = PickTargetWindow.currentText ?? "";
            if (text == last) return;
            bool cells = view != "PickTarget" || PickTargetWindow.currentMode == PickTargetWindow.TargetMode.PickCells; // the others are read whole
            string news = cells ? News(Clean(last), Clean(text), last.Length == 0 && !TargetSpeech.Introduces && view == "PickTarget") : null;
            last = text;
            SpeechWish.Announce(news, false);
        }

        internal static string Current => last.Length == 0 ? null : string.Join(", ", Parts(Clean(last)));

        internal static string News(string before, string after, bool whole) =>
            string.Join(", ", Parts(after).Where(part => whole || (part.Any(char.IsDigit) && before.IndexOf(part, StringComparison.Ordinal) < 0)));

        private static IEnumerable<string> Parts(string text) => division.Split(text).Where(part => part.Length > 0);
    }
}
