using System;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Parts;
using static OccularMutation.SpokenText;
using static OccularMutation.Settings;
using static OccularMutation.Wording;

namespace OccularMutation
{
    internal enum Kind { Tutorial, Loot, Creature, Enemy, Supply, Exit, Thing, Note, Place }

    // The lists of the locator, in the order the keys go through them, and what goes in which. What a thing is, Qud itself is asked.
    internal static class NearbyKinds
    {
        internal static Kind[] Lists => Array.ConvertAll(Names("Lists"), name => (Kind)Enum.Parse(typeof(Kind), name));

        // The first list that takes it; null for what is only scenery.
        internal static Kind? Of(GameObject obj, GameObject player)
        {
            if (obj.IsCreature) return obj.IsHostileTowards(player) ? Kind.Enemy : Kind.Creature;
            if (IsExit(obj)) return Kind.Exit;
            // A chest that autoexplore would still open: not empty, not opened before, nobody's.
            if (obj.ShouldAutoexploreAsChest() || (IsLoose(obj) && !IsAnothers(obj))) return Kind.Loot;
            bool useful = SmartUse.CanPlayerSmartUse(obj);
            if (useful && (obj.IsOpenLiquidVolume() || ThingSpeech.IsPlant(obj.GetBlueprint()))) return Kind.Supply;
            return useful || IsLoose(obj) || obj.HasPart<Container>() ? Kind.Thing : (Kind?)null;
        }

        internal static bool IsExit(GameObject obj) => IsStairs(obj) || obj.HasPart<Door>();

        // Hatches and the like have only the tag, some hidden ways down only the part.
        internal static bool IsStairs(GameObject obj) => obj.HasTagOrProperty("Stairs") || obj.HasPart<StairsUp>() || obj.HasPart<StairsDown>();

        internal static bool IsShaft(GameObject obj) => obj?.GetPart<StairsDown>()?.PullDown == true;

        // What lies about to be picked up. Qud lets most furniture be carried too, chests included.
        internal static bool IsLoose(GameObject obj) => obj.IsTakeable() && !obj.HasPart<Container>() && !obj.GetBlueprint().DescendsFrom("Furniture");

        private static bool IsAnothers(GameObject obj) => obj.IsOwned() && !obj.OwnedByPlayer;

        // The name with what matters about it for who chooses.
        internal static string Name(GameObject obj, GameObject player, string name)
        {
            if (!obj.IsCreature) return IsAnothers(obj) ? _S("NotYours", name) : name;
            if (obj.IsHostileTowards(player))
            {
                string danger = Clean(obj.GetPart<Description>()?.GetDifficultyDescription());
                return _S("Hostile", name) + (danger.Length > 0 ? ", " + danger.ToLowerInvariant() : "");
            }
            return obj.IsMerchant() ? _S("Trades", name) : name;
        }
    }
}
