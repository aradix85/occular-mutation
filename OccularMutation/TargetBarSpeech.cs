using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // The bar shown while looking, aiming and choosing. Most of it names keys, which are read on request. What can change
    // under the player's hands is said when it does: the ways of firing and when they are ready, whether the target is
    // marked, and how wide an effect is. The lock is said by the classes that read each picker.
    [HarmonyPatch(typeof(PickTargetWindow), nameof(PickTargetWindow.Update))]
    internal static class TargetBarSpeech
    {
        // A bar divides the parts, but "2 - Wounding Fire" follows the one before it with a space or nothing.
        private static readonly Regex division = new Regex(@"\s*\|\s*|\s*(?=\b\w+ - )|\s+(?=\[)");
        private static readonly Regex state = new Regex(@"^\w+ - |^marked target|^radius|^entire map", RegexOptions.IgnoreCase);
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
            string news = Divided ? News(Clean(last), Clean(text), last.Length == 0 && !TargetSpeech.Introduces && view == "PickTarget") : null;
            last = text;
            SpeechWish.Announce(news, false);
        }

        internal static string Current => last.Length == 0 ? null : Divided ? string.Join(", ", Parts(Clean(last)).Select(Truly)) : TargetSpeech.Question(Clean(last));

        // While an ability is aimed Qud's bar offers to unlock, whether the cursor is locked or not.
        private static string Truly(string part) => TargetSpeech.Locked == false ? Regex.Replace(part, "unlock", "lock", RegexOptions.IgnoreCase) : part;

        internal static string News(string before, string after, bool whole) =>
            string.Join(", ", Parts(after).Where(part => whole || (state.IsMatch(part) && !Parts(before).Contains(part))));

        // The bars for a direction and for placing a field are read whole.
        private static bool Divided => GameManager.Instance.CurrentGameView != "PickTarget" || PickTargetWindow.currentMode == PickTargetWindow.TargetMode.PickCells;

        private static List<string> Parts(string text) => division.Split(text).Where(part => part.Length > 0).ToList();
    }
}
