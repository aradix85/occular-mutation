using System.Collections.Generic;
using System.Linq;
using Qud.UI;
using XRL;
using XRL.World.Parts;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // What Qud keeps on screen below the map: the loaded weapons and the abilities with their keys.
    internal static class AbilitySpeech
    {
        // On the UI thread: the page of the ability bar that is shown decides which ability has which number key.
        internal static string Describe()
        {
            var parts = new List<string>();
            foreach (var weapon in The.Player.GetMissileWeapons() ?? new List<XRL.World.GameObject>())
            {
                var shown = new MissileWeaponArea.MissileWeaponAreaWeaponStatus();
                string text = Clean(weapon.GetPart<MissileWeapon>()?.Status(shown));
                parts.Add(shown.ammoTotal > 0 ? weapon.DisplayNameOnlyStripped + ", " + shown.ammoRemaining + " of " + shown.ammoTotal : text);
            }
            foreach (var button in AbilityBar.instance.GetComponentsInChildren<AbilityBarButton>())
            {
                var ability = The.Player.ActivatedAbilities.AbilityByGuid.Values.FirstOrDefault(entry => entry.Command == button.command);
                if (ability == null) continue;
                parts.Add(Ability(Key(ability.Command), Clean(ability.DisplayName), ability.Enabled, ability.CooldownRounds,
                    ability.Toggleable ? ability.ToggleState : (bool?)null));
            }
            return parts.Count == 0 ? "No abilities" : string.Join(". ", parts);
        }

        internal static string Ability(string key, string name, bool enabled, int rounds, bool? on) =>
            (key.Length > 0 ? key + ", " : "") + name + (on == null ? "" : on.Value ? ", on" : ", off") +
            (!enabled ? ", disabled" : rounds > 0 ? ", ready in " + rounds + (rounds == 1 ? " round" : " rounds") : "");

        // An ability's own key, or the number that the bar gives it.
        private static string Key(string command)
        {
            string own = KeyNames.For(command);
            if (own.Length > 0) return own;
            foreach (var number in AbilityBar.hotkeyAbilityCommands)
                if (number.Value.Command == command) return KeyNames.For(number.Key).Split(' ')[0]; // the number alone, of all its keys
            return "";
        }
    }
}
