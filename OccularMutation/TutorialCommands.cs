using System;
using System.Collections.Generic;
using HarmonyLib;
using XRL;

namespace OccularMutation
{
    // The keys of the mod that a lesson of the tutorial lets through.
    internal static class TutorialCommands
    {
        [HarmonyPatch(typeof(JoppaTutorial.FightSnapjaw), nameof(JoppaTutorial.FightSnapjaw.AllowCommand))]
        internal static class InspectionCommand
        {
            [HarmonyPrefix]
            private static bool Allow(JoppaTutorial.FightSnapjaw __instance, string id, ref bool __result)
            {
                if (__instance.step != 200 || (id != NearbyNavigation.MenuCommand && id != "Command:" + NearbyNavigation.MenuCommand)) return true;
                // In this lesson the nearby menu only offers the required Look action.
                __result = true;
                return false;
            }
        }

        // Qud's tutorial refuses unfamiliar commands during some lessons; reading the map is always allowed.
        [HarmonyPatch(typeof(TutorialManager), nameof(TutorialManager.AllowCommand))]
        internal static class ReadOnlyCommands
        {
            private static readonly HashSet<string> allowed = new HashSet<string>(NearbyNavigation.SpeechOnlyCommands)
                { "OccularMutationStatus", "OccularMutationSurroundings", "OccularMutationScan", "OccularMutationCreatures", "OccularMutationToggleSounds", "OccularMutationDetail",
                    "OccularMutationDescribe", "OccularMutationLight", "OccularMutationAbilities" };
            private static readonly System.Reflection.FieldInfo instance = AccessTools.Field(typeof(TutorialManager), "instance");
            private static readonly System.Reflection.FieldInfo showingPopup = AccessTools.Field(typeof(TutorialManager), "ShowingPopup");

            [HarmonyPrefix]
            private static bool Allow(string Command, ref bool __result)
            {
                string id = Command != null && Command.StartsWith("Command:", StringComparison.Ordinal) ? Command.Substring(8) : Command;
                if (id == null || !allowed.Contains(id)) return true;
                var manager = instance?.GetValue(null);
                if (manager != null && showingPopup?.GetValue(manager) is bool showing && showing) return true;
                __result = true;
                return false;
            }
        }
    }
}
