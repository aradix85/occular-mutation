using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The description of the item on a row, beside the one Qud compares it with.
    [HarmonyPatch]
    internal static class ItemDescriptionSpeech
    {
        private static BaseLineWithTooltip describedLine;
        private static int describedFrame;
        private static NavigationContext pendingFocus;
        private static string pendingDescription;
        private static string pendingName;

        // Holding Alt on an item opens its description, beside the item Qud compares it with. Both are read as Qud shows them.
        [HarmonyPostfix, HarmonyPatch(typeof(BaseLineWithTooltip), nameof(BaseLineWithTooltip.StartTooltip))]
        private static void TooltipOpened(BaseLineWithTooltip __instance, XRL.World.GameObject go, XRL.World.GameObject compareGo, bool mousePosition)
        {
            // A tooltip under a resting mouse pointer is left alone, but doesn't keep Alt from reading the same row.
            if (mousePosition || __instance.tooltip == null || go == null) return;
            // On a gamepad, Qud asks for the tooltip again in every frame that the button is held.
            bool held = __instance == describedLine && Time.frameCount - describedFrame <= 1;
            describedLine = __instance;
            describedFrame = Time.frameCount;
            if (held) return;
            string name = Clean(Look.GenerateTooltipInformation(go).DisplayName);
            string description = Description(go, compareGo);
            var active = NavigationController.instance.activeContext;
            if (ItemMenuSpeech.HasRead(active))
            {
                SpeechWish.Announce(Join(name, description), true);
                return;
            }
            // Moving with Alt held opens the tooltip just before the new row is read, which would cut it off.
            pendingFocus = active;
            pendingDescription = description;
            pendingName = name;
        }

        // The description that waits for the row that now has the focus, or null.
        internal static string Pending(NavigationContext active, string text) => active != pendingFocus || pendingDescription == null ? null
            // Most rows have just said the item's full name. An equipment slot leaves out its statistics.
            : text.Contains(pendingName) ? pendingDescription : Join(pendingName, pendingDescription);

        internal static void Forget() => pendingDescription = null;

        // The item of the focused row, and the one that Qud compares it with.
        internal static (XRL.World.GameObject, XRL.World.GameObject) Item(NavigationContext active)
        {
            if (ItemMenuSpeech.FocusedRow(active)?.FrameworkControl is BaseLineWithTooltip line) return (line.tooltipGo, line.tooltipCompareGo);
            var list = CharacterCreationSpeech.FocusedList(active);
            int index = list?.selectedPosition ?? -1;
            return (index >= 0 && index < list.length ? (list.data[index] as PickGameObjectLineData)?.go : null, null);
        }

        internal static string Description(XRL.World.GameObject item, XRL.World.GameObject compared)
        {
            string other = XRL.World.GameObject.Validate(compared) && compared.HasPart<XRL.World.Parts.Description>() ? NamedDescription(compared) : null;
            return Join(Described(Look.GenerateTooltipInformation(item)), other == null ? null : _S("ComparedWith"), other);
        }

        private static string NamedDescription(XRL.World.GameObject item)
        {
            var info = Look.GenerateTooltipInformation(item);
            return Join(Clean(info.DisplayName), Described(info));
        }

        private static string Described(Look.TooltipInformation info)
        {
            return Join(Clean(info.SubHeader), Clean(info.WoundLevel), Clean(info.LongDescription));
        }
    }
}
