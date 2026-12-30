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
            lastSeen = new HashSet<GameObject>();
            hostiles.Clear();
            companions.Clear();
        }

        internal static int HealthBand(int value, int maximum)
        {
            if (maximum <= 0 || value <= 0) return 0;
            if (4L * value <= maximum) return 2;
            return 2L * value <= maximum ? 1 : 0;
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
            string sensed = world ? null : Sensed(cell, player);
            string sighted = world ? null : Join(Sightings(cell, player, newZone, walking), sensed);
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

        internal const string SightingsOption = "OptionOccularMutationSightings";
        private static HashSet<GameObject> lastSeen = new HashSet<GameObject>();
        // Where each hostile creature in view was last seen.
        private static readonly Dictionary<GameObject, Cell> hostiles = new Dictionary<GameObject, Cell>();

        // Creatures that Qud named itself since the last turn, when it stopped autoexplore or autowalk for them.
        private static readonly HashSet<GameObject> named = new HashSet<GameObject>();

        [HarmonyLib.HarmonyPatch(typeof(GameObject), nameof(GameObject.GenerateSpotMessage))]
        internal static class Spotted
        {
            [HarmonyLib.HarmonyPostfix]
            private static void Named(GameObject who) => named.Add(who);
        }

        // Creatures that came into view since the last turn. Autoexplore and autowalk lead past corners, so whoever
        // was in view on the way counts as in view until the walk ends.
        private static string Sightings(Cell cell, GameObject player, bool newZone, bool walking)
        {
            string mode = Options.GetOption(SightingsOption, "Hostile");
            var seen = new HashSet<GameObject>();
            var arrivals = new List<GameObject>();
            foreach (var obj in cell.ParentZone.FastSquareVisibility(cell.X, cell.Y, 80, "Brain", player,
                VisibleToPlayerOnly: true, IncludeWalls: true, skip: player))
            {
                if (obj.CurrentCell == null || !obj.CurrentCell.IsLit() || !obj.IsCreature) continue;
                seen.Add(obj);
                if ((newZone || !lastSeen.Contains(obj)) && (mode == "All" || (mode == "Hostile" && obj.IsHostileTowards(player))) &&
                    !named.Contains(obj)) arrivals.Add(obj);
            }
            named.Clear();
            bool passing = walking && !newZone;
            string lost = mode == "Off" || newZone || passing ? null : Lost(cell, seen);
            if (passing) lastSeen.UnionWith(seen);
            else
            {
                lastSeen = seen;
                hostiles.Clear();
            }
            foreach (var obj in seen) if (obj.IsHostileTowards(player)) hostiles[obj] = obj.CurrentCell;
            if (arrivals.Count == 0) return lost;
            arrivals.Sort((a, b) => a.DistanceTo(player).CompareTo(b.DistanceTo(player)));
            return Join(lost, Sighting(arrivals.ConvertAll(obj => (obj.IsHostileTowards(player) ? _S("Hostile", obj.DisplayNameOnlyStripped) : obj.DisplayNameOnlyStripped) + ", " +
                ExplorationSpeech.Offset(obj.CurrentCell.X - cell.X, obj.CurrentCell.Y - cell.Y))));
        }

        // Hostile creatures that are still about but can't be seen any more. Qud says so itself about the current target.
        private static string Lost(Cell cell, HashSet<GameObject> seen)
        {
            var lost = new List<string>();
            foreach (var entry in hostiles)
            {
                var obj = entry.Key;
                if (seen.Contains(obj) || obj == Sidebar.CurrentTarget || !obj.IsValid() || obj.IsInGraveyard() ||
                    obj.CurrentCell?.ParentZone != cell.ParentZone) continue;
                lost.Add(_S("LastSeen", obj.DisplayNameOnlyStripped, ExplorationSpeech.Offset(entry.Value.X - cell.X, entry.Value.Y - cell.Y)));
            }
            return LostSight(lost);
        }

        private static HashSet<GameObject> lastSensed = new HashSet<GameObject>();

        // Hostile creatures out of sight that the player now knows by another sense.
        private static string Sensed(Cell cell, GameObject player)
        {
            var known = new HashSet<GameObject>();
            var names = new List<string>();
            foreach (var (creature, how, identified) in SenseSpeech.Around(cell, player))
            {
                if (!identified || !creature.IsHostileTowards(player)) continue;
                known.Add(creature);
                if (!lastSensed.Contains(creature) && !lastSeen.Contains(creature) && !named.Contains(creature)) names.Add(SenseSpeech.Name(creature, how, true, cell));
            }
            lastSensed = known;
            return names.Count == 0 || Options.GetOption(SightingsOption, "Hostile") == "Off" ? null : string.Join("; ", names);
        }

        internal static string LostSight(List<string> creatures)
        {
            const int shown = 3;
            if (creatures.Count == 0) return null;
            var parts = creatures.GetRange(0, Math.Min(shown, creatures.Count));
            if (creatures.Count > shown) parts.Add(_S("More", creatures.Count - shown));
            return _S("LostSightOf", string.Join("; ", parts));
        }

        internal static string Sighting(List<string> creatures)
        {
            const int shown = 4;
            if (creatures.Count == 0) return null;
            var parts = creatures.GetRange(0, Math.Min(shown, creatures.Count));
            if (creatures.Count > shown) parts.Add(_S("More", creatures.Count - shown));
            return _S("InView", string.Join("; ", parts));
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
            const int shown = 5;
            names = names.FindAll(name => !string.IsNullOrWhiteSpace(name));
            if (names.Count == 0) return null;
            var parts = names.GetRange(0, Math.Min(shown, names.Count));
            if (names.Count > shown) parts.Add(_S("More", names.Count - shown));
            return _S("Underfoot", string.Join(", ", parts));
        }
    }
}
