using HarmonyLib;
using UnityEngine;
using XRL.CharacterBuilds;
using XRL.CharacterBuilds.Qud.UI;
using XRL.CharacterBuilds.UI;
using XRL.Rules;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HarmonyPatch(typeof(EmbarkBuilderOverlayWindow), nameof(EmbarkBuilderOverlayWindow.Update))]
    internal static class CharacterCreationSpeech
    {
        private static EmbarkBuilderModuleWindowDescriptor lastStage;
        private static NavigationContext lastFocus;
        private static string lastRow;
        private static AttributeDataElement lastAttribute;
        private static float nextRead;

        [HarmonyPostfix]
        private static void Read(EmbarkBuilderOverlayWindow __instance)
        {
            var stage = __instance.currentWindowDescriptor;
            var active = NavigationController.instance.activeContext;
            if (stage == null || active == null || !active.IsInside(__instance.globalContext))
            {
                lastStage = null;
                lastFocus = null;
                return;
            }
            if (active == lastFocus && Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 0.15f;
            var list = FocusedList(active);
            int index = list?.selectedPosition ?? -1;
            string row = null, about = null;
            AttributeDataElement stat = null;
            if (list != null && index >= 0 && index < list.data.Count)
            {
                var choice = list.data[index];
                row = stage.window is QudPregenModuleWindow pregens && active.IsInside(pregens.GetNavigationContext())
                    && TutorialManager.currentStep is JoppaTutorial.IntroTutorialStart tutorial
                    ? DescribeTutorialPreset(choice, list, tutorial) : Describe(choice);
                if (choice is AttributeDataElement attribute && attribute.control != null)
                {
                    if (active.IsInside(attribute.control.addButton?.context)) row = Join(row, _S("Raise"));
                    else if (active.IsInside(attribute.control.subtractButton?.context)) row = Join(row, _S("Lower"));
                    // What the attribute does and where its bonus comes from is said once, not again while its value changes.
                    stat = attribute;
                    if (stat != lastAttribute) about = About(stat);
                }
                if (!string.IsNullOrWhiteSpace(row))
                {
                    // The letter that Qud writes under a choice chooses it at once.
                    if (choice is IFrameworkDataHotkey shortcut) row = Join(row, Clean(shortcut.Hotkey).Trim('[', ']').Replace("Alpha", ""));
                    row += ", " + _S("Place", index + 1, list.data.Count);
                    if (list != __instance.menuBar?.scrollContext && __instance.menuBar != null)
                    {
                        foreach (var item in __instance.menuBar.choices)
                        {
                            if (item is MenuOption option && string.IsNullOrEmpty(option.InputCommand)
                                && !string.IsNullOrWhiteSpace(option.Description))
                                row += ". " + Clean(option.Description);
                        }
                    }
                }
            }
            else if (__instance.backButton != null && active.IsInside(__instance.backButton.navigationContext))
                row = _S("BackButton");
            else if (__instance.nextButton != null && active.IsInside(__instance.nextButton.navigationContext))
                row = _S("NextButton");

            bool entering = stage != lastStage;
            if (!entering && active == lastFocus && row == lastRow) return;
            // Some pages show another title than the one in EmbarkModules.xml, such as that of a mod's own kind of character.
            var title = entering ? stage.window?.GetComponentInChildren<FrameworkScroller>(true)?.titleText : null;
            string heading = entering ? Clean(title?.text ?? stage.title) : null;
            if (entering && string.IsNullOrEmpty(heading)) heading = Clean(stage.window?.GetBreadcrumb()?.Title);
            string phrase = Join(heading, row, about);
            if (phrase.Length > 0 && !SpeechWish.Announce(phrase, true)) return;
            lastStage = stage;
            lastFocus = active;
            lastRow = row;
            lastAttribute = stat;
        }

        internal static string About(AttributeDataElement attribute)
        {
#if BUILD_2_0_211
            string bonuses = attribute.BonusSource;
#else
            string bonuses = attribute.Tooltip;
#endif
            return Join(Clean(bonuses).Replace("\n", ", "), Clean(attribute.Description));
        }

        internal static ScrollContext<FrameworkDataElement, NavigationContext> FocusedList(NavigationContext context)
        {
            for (; context != null; context = context.parentContext)
                if (context is ScrollContext<FrameworkDataElement, NavigationContext> list) return list;
            return null;
        }

        internal static string DescribeTutorialPreset(FrameworkDataElement choice, ScrollContext<FrameworkDataElement, NavigationContext> list,
            JoppaTutorial.IntroTutorialStart tutorial)
        {
            if (!(choice is ChoiceWithColorIcon card) || tutorial.AllowOnSelected(choice)) return Describe(choice);
            var allowed = list.data.Find(item => item is ChoiceWithColorIcon && tutorial.AllowOnSelected(item)) as ChoiceWithColorIcon;
            return Join(Clean(card.Title), _S("UnavailableInTutorial"), allowed == null ? null : _S("ChooseInTutorial", Clean(allowed.Title)),
                Clean(card.Description));
        }

        internal static string Describe(FrameworkDataElement choice)
        {
            if (choice is AttributeDataElement attribute)
                return _S("AttributeToRaise", attribute.Attribute, attribute.Value, Stat.GetScoreModifier(attribute.Value), attribute.APToRaise);
            if (choice is ChoiceWithColorIcon icon)
                return Join(Clean(icon.Title), icon.Chosen != null && icon.IsChosen() ? _S("Selected") : null, Clean(icon.Description));
            if (choice is PrefixMenuOption entry)
            {
                // Not cleaned: that makes words of the brackets.
                string prefix = ConsoleLib.Console.ColorUtility.StripFormatting(entry.Prefix);
                // Qud encodes a mutation's selected rank and signed point cost as two brackets.
                int split = prefix.IndexOf("][", System.StringComparison.Ordinal);
                if (prefix.StartsWith("[", System.StringComparison.Ordinal) && split >= 1 && prefix.EndsWith("]", System.StringComparison.Ordinal) &&
                    int.TryParse(prefix.Substring(split + 2, prefix.Length - split - 3), out int cost))
                {
                    string rank = prefix.Substring(1, split - 1).Trim();
                    return Join(Clean(entry.Description), rank == "" ? _S("Unselected") : rank == "■" ? _S("Selected") : _S("Rank", rank),
                        cost < 0 ? _S("GrantsPoints", -cost) : _S("Cost", cost),
                        entry.Prefix.StartsWith("{{K|", System.StringComparison.Ordinal) ? _S("Unavailable") : null, Clean(entry.LongDescription));
                }
                prefix = prefix.Replace("[■]", _S("Selected")).Replace("[ ]", _S("Unselected"));
                return Join((prefix + " " + Clean(entry.Description)).Trim(), Clean(entry.LongDescription));
            }
            if (choice is SummaryBlockData summary) return Join(Clean(summary.Title), Clean(summary.Description));
#if BUILD_2_0_211
            if (choice is StartingLocationData location) return Join(Clean(location.Name), Clean(location.Description));
#else
            if (choice is OriginElement origin) return Join(Clean(origin.Title), Clean(origin.Description));
#endif
            if (choice is CategoryMenuData category) return Clean(category.Title);
            if (choice is MenuOption menu) return Join(ScreenKeys.Choice(menu.Description), menu.KeyDescription, menu.disabled ? _S("Unavailable") : null);
            return Clean(choice?.Description);
        }
    }
}
