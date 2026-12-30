using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // A help topic is one row, often longer than the screen. Where Qud's arrows scroll through it, each press reads the next piece.
    [HarmonyPatch]
    internal static class HelpSpeech
    {
        private static HelpRow topic;
        private static int piece;
        private static string source;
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
            return false;
        }

        internal static bool Within(HelpRow row) => row == topic && piece > 0;

        internal static string Read(HelpRow row)
        {
            Enter(row);
            if (piece > 0) return pieces[piece];
            return Join(ItemMenuSpeech.Label(row.categoryDescription), pieces.Count == 0 ? "Collapsed" : "Expanded", pieces.Count == 0 ? null : pieces[0]);
        }

        private static void Enter(HelpRow row)
        {
            string text = row.description.gameObject.activeSelf && texts.TryGetValue(row, out var written) ? written : "";
            if (row == topic && text == source) return;
            topic = row;
            piece = 0;
            source = text;
            string shown = ControlManager.activeControllerType == ControlManager.InputDeviceType.Gamepad ? "Gamepad" : "KB";
            pieces = Pieces(Clean(KeyNames.Fill(device.Replace(text, part => part.Groups[1].Value == shown ? part.Groups[2].Value : ""))));
        }

        // The manual breaks its lines at some 75 letters. A line goes on in the next one unless it ends a sentence or a blank line follows.
        internal static List<string> Pieces(string text)
        {
            var found = new List<string>();
            bool open = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                // "Strength" stands right above the text that it heads.
                if (line.Length == 0) open = false;
                else if (!open) found.Add(line);
                else found[found.Count - 1] += (found[found.Count - 1].Length < 40 && char.IsUpper(line[0]) ? ". " : " ") + line;
                if (line.Length != 0) open = ".!?:".IndexOf(line[line.Length - 1]) < 0;
            }
            return found;
        }
    }
}
