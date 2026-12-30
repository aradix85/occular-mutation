using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Qud.UI;
using XRL.UI;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // While Qud waits for a new key it only lights the border of the chosen place, and it puts the key in the first free one.
    [HarmonyPatch(typeof(KeybindsScreen), nameof(KeybindsScreen.HandleRebindAsync), typeof(GameCommand), typeof(int), typeof(ControlManager.InputDeviceType))]
    internal static class RebindSpeech
    {
        // Where the key went, until the row that gets the focus back has been read with it.
        internal static string Outcome;

        [HarmonyPrefix]
        private static void Waiting(GameCommand command, ControlManager.InputDeviceType deviceType, out List<string> __state)
        {
            __state = Bindings(command, deviceType);
            SpeechWish.Announce(_S("PressAKey"), true);
        }

        [HarmonyPostfix]
        private static async void Bound(GameCommand command, int bindIndex, ControlManager.InputDeviceType deviceType, List<string> __state, Task<bool> __result)
        {
            bool changed = await __result;
            var bindings = Bindings(command, deviceType);
            int place = bindings.FindIndex(binding => !__state.Contains(binding));
            // The row itself says the key when it went where the player chose.
            Outcome = !changed ? _S("NothingChanged") : place < 0 || place == bindIndex ? null : _S("NowBinding", KeyNames.Name(bindings[place], false), place + 1);
        }

        private static List<string> Bindings(GameCommand command, ControlManager.InputDeviceType deviceType) =>
            CommandBindingManager.GetCommandBindings(command.ID, deviceType, forGlyph: false).ToList();
    }
}
