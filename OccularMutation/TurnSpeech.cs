using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using XRL;
using XRL.Core;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using static OccularMutation.SpokenText;
using static OccularMutation.Settings;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HasModSensitiveStaticCache]
    internal static class TurnSpeech
    {
        private static GameObject lastPlayer;
        private static Zone lastZone;
        private static int lastX, lastY;
        private static int lastHealthBand;
        private static List<string> lastEffects = new List<string>();
        private static List<string> lastNeeds = new List<string>();
        private static readonly Regex aboutPlayer = new Regex(@"\byou(r|rs|rself)?\b", RegexOptions.IgnoreCase);

        [ModSensitiveCacheInit]
        public static void Register()
        {
            XRLCore.RemoveOnBeginPlayerTurnCallback(ReadTurn);
            XRLCore.RegisterOnBeginPlayerTurnCallback(ReadTurn);
            lastPlayer = null;
            lastZone = null;
            lastEffects = new List<string>();
            SightingSpeech.Reset();
            companions.Clear();
        }

        internal static int HealthBand(int value, int maximum)
        {
            if (maximum <= 0 || value <= 0) return 0;
            if (100L * value <= Number("CriticalHealthPercent") * maximum) return 2;
            return 100L * value <= Number("LowHealthPercent") * maximum ? 1 : 0;
        }

        // Effects the log has not already announced in this turn's messages.
        internal static string EffectChanges(List<string> before, List<string> after, List<string> messages)
        {
            var parts = new List<string>();
            foreach (var name in after)
                if (!before.Contains(name) && !Mentioned(name, messages)) parts.Add(_S("NowAffected", name));
            foreach (var name in before)
                if (!after.Contains(name) && !Mentioned(name, messages)) parts.Add(_S("NoLongerAffected", name));
            return parts.Count == 0 ? null : Join(parts.ToArray());
        }

        // Hunger and thirst, as the status bar words them. Most of their changes Qud tells with a sound only.
        private static List<string> Needs(GameObject player)
        {
#if BUILD_2_0_211
            var stomach = player.GetPart<XRL.World.Parts.Stomach>();
            var shown = new[] { stomach?.FoodStatus(), stomach?.WaterStatus() };
#else
            var shown = new[] { Sidebar.NutritionStage?.ColoredLabel, Sidebar.HydrationStage?.ColoredLabel };
#endif
            return new List<string>(shown).ConvertAll(Clean).FindAll(name => name.Length > 0);
        }

        internal static string NewNeeds(List<string> before, List<string> after, List<string> messages)
        {
            var changed = after.FindAll(name => !before.Contains(name) && !Mentioned(name, messages));
            return changed.Count == 0 ? null : string.Join(", ", changed);
        }

        // Only a message about the player counts: "The snapjaw is stunned!" says nothing about you.
        private static bool Mentioned(string effect, List<string> messages)
        {
            string word = effect.Split(' ', '(')[0];
            foreach (var message in messages.FindAll(line => aboutPlayer.IsMatch(line)))
                if (message.IndexOf(effect, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (word.Length >= 4 && message.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            return false;
        }

        // World map steps leave the player with energy, so Qud stays inside one player turn
        // and the begin-turn callback does not fire; MovementSpeech reports those steps here.
        internal static void ReadWorldStep() => ReadTurn(XRLCore.Core);

        // Climbing onto the world map makes it the active zone without starting a turn; read the arrival then.
        [HarmonyLib.HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.SetActiveZone), new[] { typeof(Zone) })]
        internal static class WorldArrival
        {
            [HarmonyLib.HarmonyPostfix]
            private static void Arrive(Zone Z)
            {
                if (Z != null && Z.IsWorldMap() && The.Player?.CurrentCell?.ParentZone == Z) ReadTurn(XRLCore.Core);
            }
        }

        private static void ReadTurn(XRLCore core)
        {
            var player = The.Player;
            var cell = player?.CurrentCell;
            var messages = MessageLogSpeech.TakeRecent();
            if (cell?.ParentZone == null) return;
            SurroundingsSpeech.Due();
            bool newPlayer = player != lastPlayer;
            bool newZone = newPlayer || cell.ParentZone != lastZone;
            bool moved = !newZone && (cell.X != lastX || cell.Y != lastY);
            bool world = cell.ParentZone.IsWorldMap();
            bool walking = NearbyNavigation.Walking();
            string where = null, here = null;
            if (newZone)
            {
                // Qud usually logs the name of the zone as you arrive, and the log is read as well.
                string name = Clean(cell.ParentZone.DisplayName);
                bool logged = name.Length > 0 && messages.Exists(line => line.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                where = ExplorationSpeech.Location(cell, !logged);
            }
            else if (moved && world && !walking)
                where = WorldMapSpeech.NotesAt(cell);
            else if (moved && !world && !walking)
                here = Underfoot(cell, player, messages);

            // Analgesia replaces the numeric HUD readout with wound descriptions.
            int band = player.GetIntProperty("Analgesia") > 0 ? 0 : HealthBand(player.hitpoints, player.baseHitpoints);
            string health = null;
            if (band > (newPlayer ? 0 : lastHealthBand))
                health = _S(band == 2 ? "CriticalHealth" : "LowHealth", player.hitpoints, player.baseHitpoints);
            var effects = ExplorationSpeech.EffectNames(player);
            var needs = Needs(player);
            // Famished is an effect as well.
            needs.RemoveAll(need => effects.Exists(effect => effect.Equals(need, StringComparison.OrdinalIgnoreCase)));
            string changes = newPlayer ? null : EffectChanges(lastEffects, effects, messages);
            string floated = FloatingSpeech.TakeUnsaid(new List<string>(messages) { changes ?? "" });
            if (floated.Length > 0) changes = Join(floated, changes);
            string needed = newPlayer ? null : NewNeeds(lastNeeds, needs, messages);
            if (needed != null) changes = Join(changes, needed);
            string wounds = Wounds(player);
            if (wounds != null) changes = Join(changes, wounds);
            // First who is heard: whoever was in view until now is only said to be lost.
            string sensed = world ? null : SightingSpeech.Sensed(cell, player);
            string sighted = world ? null : Join(SightingSpeech.Changes(cell, player, newZone, walking), sensed);
            if (string.IsNullOrEmpty(sighted)) sighted = null;
            // Reaching the world map does not start a turn, so its first step can arrive as a zone change.
            string guidance = NearbyNavigation.OnTurn(cell, moved || newZone);
            lastPlayer = player;
            lastZone = cell.ParentZone;
            lastX = cell.X;
            lastY = cell.Y;
            lastHealthBand = band;
            lastEffects = effects;
            lastNeeds = needs;
            if (where == null && here == null && health == null && guidance == null && changes == null && sighted == null) return;
            var manager = GameManager.Instance;
            // Keep alerts separate so rapid travel cannot overwrite a health warning or a sighting.
            string channel = health != null ? "OccularMutation.Health" : newZone ? "OccularMutation.Zone" : sighted != null ? "OccularMutation.Sighting"
                : changes != null ? "OccularMutation.Effects" : "OccularMutation.Step";
            manager?.uiQueue?.queueSingletonTask(channel, () =>
            {
                if (manager.CurrentGameView == Options.StageViewID && player == The.Player && cell.ParentZone == The.PlayerCell?.ParentZone)
                    SpeechWish.Announce(Join(health, where, sighted, guidance, here, changes), health != null);
            }, OverwritePrevious: true);
        }

        // How badly each companion was hurt when it was last seen.
        private static readonly Dictionary<GameObject, int> companions = new Dictionary<GameObject, int>();

        // Companions whose health fell to half or to a quarter, worded as Qud does when you look at them.
        private static string Wounds(GameObject player)
        {
            var hurt = new List<string>();
            foreach (var companion in player.GetCompanions())
            {
                if (!companion.IsVisible()) continue;
                int band = HealthBand(companion.hitpoints, companion.baseHitpoints);
                if (companions.TryGetValue(companion, out int before) && band > before)
                    hurt.Add(companion.DisplayNameOnlyStripped + ", " + Clean(Strings.WoundLevel(companion)).ToLowerInvariant());
                companions[companion] = band;
            }
            return hurt.Count == 0 ? null : string.Join("; ", hurt);
        }

        // Items, stairs and containers in the square the player just stepped onto, unless Qud's own
        // "You pass by ..." named them. With its terse messages, or a mod that hides that line, it does not.
        private static string Underfoot(Cell cell, GameObject player, List<string> messages)
        {
            var names = new List<string>();
            foreach (var obj in cell.Objects)
            {
                if (obj == player || obj.Render == null || !obj.IsVisible() || obj.IsCreature) continue;
                if (obj.Physics?.Takeable == true || NearbyKinds.IsStairs(obj) || obj.HasPart("Container"))
                    if (!messages.Exists(line => line.IndexOf(obj.DisplayNameOnlyStripped, StringComparison.OrdinalIgnoreCase) >= 0))
                        names.Add(Clean(obj.DisplayName));
            }
            return Here(names);
        }

        internal static string Here(List<string> names)
        {
            names = names.FindAll(name => !string.IsNullOrWhiteSpace(name));
            return names.Count == 0 ? null : _S("Underfoot", string.Join(", ", First(Number("MostUnderfoot"), names)));
        }
    }
}
