using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Qud.UI;
using XRL;
using XRL.World.Parts;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // What Qud keeps on screen below the map: the loaded weapons, and the abilities with their keys.
    internal static class AbilitySpeech
    {
        // Qud's own thread changes weapons and abilities, the UI thread knows the keys.
        internal static void Read()
        {
            var manager = GameManager.Instance;
            manager.gameQueue.queueTask(() =>
            {
                var parts = Weapons();
                var abilities = (The.Player.ActivatedAbilities?.GetAbilityListOrderedByPreference() ?? Enumerable.Empty<ActivatedAbilityEntry>()).Select(ability =>
                    (ability.Command, Name: Clean(ability.DisplayName), ability.Enabled, ability.CooldownRounds, On: ability.Toggleable ? ability.ToggleState : (bool?)null)).ToList();
                manager.uiQueue.queueTask(() =>
                {
                    if (manager.CurrentGameView != XRL.UI.Options.StageViewID) return;
                    parts.AddRange(abilities.Select(ability => Ability(Key(ability.Command), ability.Name, ability.Enabled, ability.CooldownRounds, ability.On)));
                    SpeechWish.Announce(parts.Count == 0 ? "No abilities" : string.Join(". ", parts), true);
                });
            });
        }

        private static List<string> Weapons()
        {
            var parts = new List<string>();
            foreach (var weapon in The.Player.GetMissileWeapons() ?? new List<XRL.World.GameObject>())
            {
                var shown = new MissileWeaponArea.MissileWeaponAreaWeaponStatus();
                string text = Clean(weapon.GetPart<MissileWeapon>()?.Status(shown));
                parts.Add(shown.ammoTotal > 0 ? weapon.DisplayNameOnlyStripped + ", " + shown.ammoRemaining + " of " + shown.ammoTotal : text);
            }
            return parts;
        }

        internal static string Ability(string key, string name, bool enabled, int rounds, bool? on) =>
            (key.Length > 0 ? key + ", " : "") + name + (on == null ? "" : on.Value ? ", on" : ", off") +
            (!enabled ? ", disabled" : rounds > 0 ? ", ready in " + rounds + (rounds == 1 ? " round" : " rounds") : "");

        private static readonly Regex firstKey = new Regex(@"^.*?(?=,| or |$)");

        // An ability's own key, or the number that the page of the bar gives it; "1 or Shift+1" is one number, for Shift shows the next page.
        private static string Key(string command)
        {
            string own = KeyNames.For(command);
            if (own.Length > 0) return own;
            foreach (var number in AbilityBar.hotkeyAbilityCommands)
                if (number.Value.Command == command) return firstKey.Match(KeyNames.For(number.Key)).Value;
            return "";
        }
    }
}
