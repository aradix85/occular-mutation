using System.Collections.Generic;
using XRL.UI;
using XRL.World;
using static OccularMutation.Settings;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Who comes into view and who goes out of it, turn by turn.
    internal static class SightingSpeech
    {
        internal const string SightingsOption = "OptionOccularMutationSightings";
        private static HashSet<GameObject> lastSeen = new HashSet<GameObject>();
        private static HashSet<GameObject> lastSensed = new HashSet<GameObject>();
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

        internal static void Reset()
        {
            lastSeen = new HashSet<GameObject>();
            hostiles.Clear();
        }

        // Creatures that came into view since the last turn. Autoexplore and autowalk lead past corners, so whoever
        // was in view on the way counts as in view until the walk ends.
        internal static string Changes(Cell cell, GameObject player, bool newZone, bool walking)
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

        // Hostile creatures out of sight that the player now knows by another sense.
        internal static string Sensed(Cell cell, GameObject player)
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
            return creatures.Count == 0 ? null : _S("LostSightOf", string.Join("; ", First(Number("MostLostSight"), creatures)));
        }

        internal static string Sighting(List<string> creatures)
        {
            return creatures.Count == 0 ? null : _S("InView", string.Join("; ", First(Number("MostInView"), creatures)));
        }
    }
}
