using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Qud.UI;
using XRL;
using XRL.World.Parts;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // What Qud keeps on screen below the map: the loaded weapons, and the abilities with their keys.
    internal static class AbilitySpeech
    {
        internal static void Read() => Read(Weapons, 0, int.MaxValue);

        internal static void ReadPage(string title, int first, int count, int chosen) => Read(() => new List<string> { title }, first, count, chosen);

        internal static void ReadOne(int index) => Read(() => new List<string>(), index, 1);

        // Qud's own thread changes weapons and abilities, the UI thread knows the keys.
        private static void Read(Func<List<string>> before, int first, int count, int chosen = -1)
        {
            var manager = GameManager.Instance;
            manager.gameQueue.queueTask(() =>
            {
                var parts = before();
                var abilities = (The.Player.ActivatedAbilities?.GetAbilityListOrderedByPreference() ?? Enumerable.Empty<ActivatedAbilityEntry>()).Skip(first).Take(count).Select(ability =>
                    (ability.Command, Name: Clean(ability.DisplayName), ability.Enabled, ability.CooldownRounds, On: ability.Toggleable ? ability.ToggleState : (bool?)null)).ToList();
                manager.uiQueue.queueTask(() =>
                {
                    if (manager.CurrentGameView != XRL.UI.Options.StageViewID) return;
                    parts.AddRange(abilities.Select(ability => Ability(Key(ability.Command), ability.Name, ability.Enabled, ability.CooldownRounds, ability.On))
                        .Select((said, at) => at == chosen ? _S("AbilityChosen", said) : said));
                    SpeechWish.Announce(parts.Count == 0 ? _S("NoAbilities") : string.Join(". ", parts), true);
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
                parts.Add(shown.ammoTotal > 0 ? weapon.DisplayNameOnlyStripped + ", " + _S("Place", shown.ammoRemaining, shown.ammoTotal) : text);
            }
            return parts;
        }

        internal static string Ability(string key, string name, bool enabled, int rounds, bool? on)
        {
            if (key.Length > 0) name = key + ", " + name;
            if (on != null) name = _S(on.Value ? "AbilityOn" : "AbilityOff", name);
            return !enabled ? _S("AbilityDisabled", name) : rounds > 0 ? Count("AbilityReadyIn", rounds, name) : name;
        }

        // An ability's own key, or the number that the page of the bar gives it; "1 or Shift+1" is one number, for Shift shows the next page.
        private static string Key(string command)
        {
            string own = KeyNames.For(command);
            if (own.Length > 0) return own;
            foreach (var number in AbilityBar.hotkeyAbilityCommands)
                if (number.Value.Command == command) return KeyNames.All(number.Key).FirstOrDefault() ?? "";
            return "";
        }
    }
}
