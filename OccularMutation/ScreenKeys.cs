using System.Collections.Generic;
using System.Text.RegularExpressions;
using Qud.UI;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The keys that a screen names, and which way of what they choose is on.
    internal static class ScreenKeys
    {
        // "Sort Mode: {{y|A-Z}}/{{w|By Class}}": which of them is on shows in its color alone.
        private static readonly Regex chosen = new Regex(@"\{\{[wW]\|[^{}]+\}\}(?=/)|(?<=/)\{\{[wW]\|[^{}]+\}\}");

        internal static string Choice(string description)
        {
            var on = chosen.Match(description ?? "");
            return on.Success ? _S("NowChosen", Clean(description), Clean(on.Value)) : Clean(description);
        }

        // The keys at the bottom of a screen that the arrows pass over. They tell what else can be done, often with the focused row.
        // The arrows themselves and the key that chooses are the same everywhere.
        internal static string Skipped(WindowBase window, NavigationContext focus)
        {
            if (window == null) return null;
            var keys = new List<string>();
            string accept = ControlManager.getCommandInputDescription("Accept");
            void Add(MenuOption option)
            {
                string key = string.IsNullOrEmpty(option.InputCommand) ? KeyNames.Name(option.KeyDescription, false) : KeyNames.For(option.InputCommand);
                if (key.Length != 0) keys.Add(Choice(option.Description) + ", " + key);
            }
            // The key that makes the trade has a label of its own.
            if (window is TradeScreen) Add(TradeScreen.OFFER_TRADE);
            // So have the keys that turn Equipment and Tinkering to their other half: "[Tab] show cybernetics".
            if (window is StatusScreensScreen sheet && CharacterSheetSpeech.Tab(sheet) is Component tab)
                foreach (var label in tab.GetComponentsInChildren<UIHotkeySkin>())
                    if (label.text.Length != 0) keys.Add(Clean(KeyNames.Fill(label.text)).TrimStart('|').Replace("[", "").Replace("]", "").Replace(" | ", "; "));
            foreach (var bar in window.GetComponentsInChildren<FrameworkScroller>())
            {
                // What belongs to the focused row, or to the tab around it, is gone from the bar once the focus gets there.
                var passing = new HashSet<string>();
                for (var context = focus; context != null && !bar.scrollContext.IsInside(context); context = context.parentContext)
                    context.menuOptionDescriptions?.ForEach(own => passing.Add(own.InputCommand));
                for (int i = 0; i < bar.choices.Count; i++)
                {
                    if (!(bar.choices[i] is MenuOption option) || option.InputCommand == "NavigationXYAxis" || option.getKeyDescription() == accept) continue;
                    if (!bar.scrollContext.disabled && bar.scrollContext.GetContextAt(i)?.disabled != true && !passing.Contains(option.InputCommand)) continue;
                    Add(option);
                }
            }
            return keys.Count == 0 ? null : _S("Keys", string.Join("; ", keys));
        }
    }
}
