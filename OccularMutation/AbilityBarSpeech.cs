using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Qud.UI;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The bar of abilities below the map shows a page at a time, and one of them can be chosen for the key "Use selected ability".
    internal static class AbilityBarSpeech
    {
        // From 2.0.213 on holding Shift shows the next page, and letting go goes back.
        private static readonly FieldInfo shift = AccessTools.Field(typeof(AbilityBar), "shift");
        private static int last;
        private static bool turned, choosing;

        [HarmonyPatch]
        private static class Turning
        {
            private static IEnumerable<MethodBase> TargetMethods() =>
                new[] { AccessTools.Method(typeof(AbilityBar), nameof(AbilityBar.MovePage)), AccessTools.Method(typeof(AbilityBar), nameof(AbilityBar.MoveToPage)) };

            [HarmonyPostfix]
            private static void Turned() => turned = true;
        }

        [HarmonyPatch(typeof(AbilityBar), nameof(AbilityBar.Update))]
        private static class Page
        {
            [HarmonyPostfix]
            private static void Read(AbilityBar __instance, int ___offset, int ___numPerPage, int ___lastCount, int ___SelectedAbility)
            {
                if (___numPerPage < 1 || (shift != null && (bool)shift.GetValue(__instance))) return;
                bool byKey = turned;
                turned = false;
                int page = ___offset / ___numPerPage;
                if (page == last) return;
                last = page;
                string place = _S("Place", page + 1, (___lastCount - 1) / ___numPerPage + 1);
                if (byKey) AbilitySpeech.ReadPage(_S("Page", place), ___offset, ___numPerPage, choosing ? ___SelectedAbility : -1);
                else SpeechWish.Announce(_S("AbilityBarPage", place), false); // the page that was up is gone, with the abilities on it
            }
        }

        [HarmonyPatch(typeof(AbilityBar), nameof(AbilityBar.MoveSelection))]
        private static class Selection
        {
            [HarmonyPostfix]
            private static void Read(int ___offset, int ___SelectedAbility)
            {
                if (!ControlManager.isCommandMapped("Use Ability")) return; // then Qud does not mark it
                choosing = true;
                AbilitySpeech.ReadOne(___offset + ___SelectedAbility);
            }
        }
    }
}
