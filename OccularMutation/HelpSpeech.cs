using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // A help topic is one row, often longer than the screen. Where Qud's arrows scroll through it, each press reads the next piece.
    [HarmonyPatch]
    internal static class HelpSpeech
    {
        private static HelpRow topic;
        private static int piece;
        private static string read;
        private static readonly ConditionalWeakTable<HelpRow, string> texts = new ConditionalWeakTable<HelpRow, string>();
        // "{{?KB|Press ~CmdLook}}{{?Gamepad|...}}": Qud shows only what is for the device in use.
        private static readonly Regex device = new Regex(@"\{\{\?(KB|Gamepad)\|((?:[^{}]|\{\{[^{}]*\}\})*)\}\}");
        private static List<string> pieces = new List<string>();

        [HarmonyPostfix, HarmonyPatch(typeof(HelpScreen), nameof(HelpScreen.Show))]
        private static void Opened() => topic = null;

        [HarmonyPostfix, HarmonyPatch(typeof(HelpRow), nameof(HelpRow.setData))]
        private static void Filled(HelpRow __instance, FrameworkDataElement data)
        {
            texts.Remove(__instance);
            if (data is HelpDataRow topic) texts.Add(__instance, topic.HelpText);
        }

        // Whoever comes back to a topic begins at its title again.
        [HarmonyPostfix, HarmonyPatch(typeof(HelpRow), nameof(HelpRow.Update))]
        private static void Left(HelpRow __instance)
        {
            if (__instance == topic && !__instance.selectedMode) topic = null;
        }

        // At the first and the last piece the press is left to the list, which goes to the next topic.
        [HarmonyPrefix, HarmonyPatch(typeof(HelpRow), nameof(HelpRow.HandleUpDown))]
        private static bool Step(HelpRow __instance)
        {
            Enter(__instance);
            var press = NavigationController.currentEvent;
            int next = piece + Math.Sign(press.axisValue ?? 0);
            if (next < 0 || next >= pieces.Count) return false;
            piece = next;
            press.Handle();
            // The page goes along, for whoever looks at it.
            var page = ScrollViewCalcs.GetScrollViewCalcs((RectTransform)__instance.transform);
            float place = page.contentTop + (page.contentBottom - page.contentTop) * piece / pieces.Count;
            if (place < page.scrollTop || place > page.scrollBottom) page.ScrollToContentTop(Mathf.Min(place, page.contentHeight - page.scrollHeight));
            return false;
        }

        internal static bool Within(HelpRow row) => row == topic && piece > 0;

        internal static string Read(HelpRow row)
        {
            Enter(row);
            if (piece > 0) return pieces[piece];
            return Join(ItemMenuSpeech.Label(row.categoryDescription), _S(pieces.Count == 0 ? "Collapsed" : "Expanded"), pieces.Count == 0 ? null : pieces[0]);
        }

        private static void Enter(HelpRow row)
        {
            string text = row.description.gameObject.activeSelf && texts.TryGetValue(row, out var source) ? source : "";
            if (row == topic && text == read) return;
            topic = row;
            piece = 0;
            read = text;
            string shown = ControlManager.activeControllerType == ControlManager.InputDeviceType.Gamepad ? "Gamepad" : "KB";
            string written = Clean(device.Replace(text, part => part.Groups[1].Value == shown ? part.Groups[2].Value : ""));
            // Cut before the keys are filled in, for they change how long a line is.
            pieces = Pieces(written).ConvertAll(KeyNames.Fill);
        }

        // The manual breaks its lines at some 75 letters. Only a full line that ends no sentence goes on in the next one; a heading, a name
        // in the credits or a sentence is a piece of its own.
        internal static List<string> Pieces(string text)
        {
            var found = new List<string>();
            bool goesOn = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length != 0 && goesOn) found[found.Count - 1] += " " + line;
                else if (line.Length != 0) found.Add(line);
                goesOn = line.Length >= 50 && ".!?:".IndexOf(line[line.Length - 1]) < 0;
            }
            return found;
        }
    }
}
