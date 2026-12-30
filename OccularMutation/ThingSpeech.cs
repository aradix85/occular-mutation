using System;
using System.Collections.Generic;
using XRL.World;
using XRL.World.Parts;
using static OccularMutation.SpokenText;
using Rank = OccularMutation.SurroundingsText.Rank;
using Sight = OccularMutation.SightText.Sight;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Finds what is around the player and ranks it. Only what the player can see counts, and fixtures seen before.
    internal static class ThingSpeech
    {
        // The game's pathfinding gives a square this weight or more when it goes out of its way to avoid the gas there.
        private const int AvoidedGas = 10;

        // What weighs no more than this stands in the way without harm, such as a campfire.
        private const int Harmless = 10;

        // From this temperature on Qud's pathfinding avoids a thing for its heat.
        private const int Hot = 200;

        // The part of the ranking that depends only on the kind of object.
        private static readonly Dictionary<string, Rank?> kinds = new Dictionary<string, Rank?>();

        internal static List<Sight> Sights(Cell from, GameObject player, SurroundingsText.Detail detail, int towardsX, int towardsY, bool allWater = false)
        {
            var sights = new List<Sight>();
            var zone = from.ParentZone;
            int dangerRange = SurroundingsText.Range(Rank.Danger, detail);
            for (int y = 0; y < zone.Height; y++)
                for (int x = 0; x < zone.Width; x++)
                {
                    var cell = zone.GetCell(x, y);
                    if (cell == null || cell == from || !cell.IsExplored()) continue;
                    // Deep water matters while walking towards it, or when the player asks.
                    bool ahead = allWater || (x - from.X) * towardsX + (y - from.Y) * towardsY > 0;
                    foreach (var obj in cell.Objects)
                    {
                        if (obj == player || obj.Render == null || !obj.Render.Visible) continue;
                        bool near = Math.Max(Math.Abs(x - from.X), Math.Abs(y - from.Y)) <= dangerRange;
                        // Some plants that hurt whoever steps on them are creatures to Qud. SightingSpeech tells of the others.
                        if (obj.IsCreature && !(near && Avoided(cell, obj, player))) continue;
                        var sight = Danger(cell, obj, player, ahead, near);
                        bool needsSight = sight != null || obj.Physics?.Takeable == true;
                        if (sight == null)
                        {
                            var rank = RankOf(obj);
                            if (rank == null) continue;
                            // Naming an object takes the game a while, so leave out what is too far off. Plants are named
                            // further away, because a group is measured as a whole.
                            int range = SurroundingsText.Range(rank.Value, detail);
                            if (range == 0 || (rank != Rank.Background && Math.Max(Math.Abs(x - from.X), Math.Abs(y - from.Y)) > range)) continue;
                            sight = new Sight { Rank = rank.Value, Key = obj, Name = needsSight ? obj.DisplayNameOnlyStripped : LightSpeech.Named(obj) };
                        }
                        if (string.IsNullOrWhiteSpace(sight.Name) || !NearbyPlaces.Seen(cell, obj, needsSight)) continue;
                        sight.X = x - from.X;
                        sight.Y = y - from.Y;
                        sights.Add(sight);
                    }
                }
            return sights;
        }

        // Fire and gas spread from square to square, so they are remembered by name rather than as single objects.
        private static Sight Danger(Cell cell, GameObject obj, GameObject player, bool ahead, bool near)
        {
            string name = null;
            object key = obj;
            if (obj.IsAflame())
            {
                name = _S("OnFire", LightSpeech.Named(obj));
                key = "fire";
            }
            else if (obj.HasPart<Gas>())
            {
                if (cell.GetNavigationWeightFor(player, IgnoreCreatures: true) >= AvoidedGas) key = name = LightSpeech.Named(obj);
            }
            else if (!player.IsFlying)
            {
                if (obj.IsOpenLiquidVolume() && !cell.HasBridge())
                {
                    if (obj.IsDangerousOpenLiquidVolume()) name = Clean(obj.LiquidVolume.GetLiquidName());
                    else if (ahead && obj.IsSwimmingDepthLiquid()) name = _S("DeepWater", Clean(obj.LiquidVolume.GetLiquidName()));
                }
                else if (obj.GetPart<StairsDown>()?.PullDown == true) name = LightSpeech.Named(obj);
            }
            if (name == null && near && Avoided(cell, obj, player))
            {
                name = LightSpeech.Named(obj);
                // Beside a fire the ground itself is too hot; what burns there says more than its name.
                if (obj.Physics?.Temperature > Hot)
                {
                    name = _S("Heat", ExplorationSpeech.VisibleTile(cell));
                    key = "heat";
                }
            }
            return name == null ? null : new Sight { Rank = Rank.Danger, Name = name, Key = key };
        }

        // What Qud's own pathfinding goes around or stops a walk for: a web, a plant that hurts, a mine that was found, and
        // whatever a mod adds. What is still hidden answers as if it were not there, and nobody walks into what is solid.
        // Gas, liquid and shafts are judged above.
        private static bool Avoided(Cell cell, GameObject obj, GameObject player)
        {
            // One that is stuck weighs as much as a wall itself.
            if (obj.IsCreature) return Stops(cell, obj, player);
            if (obj.HasPart<Gas>() || obj.IsOpenLiquidVolume() || obj.HasPart<StairsDown>() || obj.ConsiderSolidFor(player)) return false;
            var weigh = GetNavigationWeightEvent.FromPool();
            weigh.Actor = player;
            weigh.Cell = cell;
            weigh.Object = obj;
            weigh.Nav = Zone.CalculateNav(player, Autoexploring: true, IgnoreCreatures: true);
            weigh.Weight = obj.GetIntProperty("NavigationWeight");
            obj.HandleEvent(weigh);
            bool heavy = weigh.Weight > Harmless;
            GetNavigationWeightEvent.ResetTo(ref weigh);
            return heavy || Stops(cell, obj, player);
        }

        private static bool Stops(Cell cell, GameObject obj, GameObject player)
        {
            var stop = PooledEvent<InterruptAutowalkEvent>.FromPool();
            stop.Actor = player;
            stop.Cell = cell;
            return !obj.HandleEvent(stop) && stop.IndicateObject == obj;
        }

        private static Rank? RankOf(GameObject obj)
        {
            if (NearbyKinds.IsExit(obj)) return obj.GetPart<StairsDown>()?.PullDown == true ? (Rank?)null : Rank.Exit;
            if (obj.Physics?.Takeable == true) return Rank.Goods;
            if (obj.GetPart<Harvestable>()?.Ripe == true) return Rank.Furnishing;
            if (!kinds.TryGetValue(obj.Blueprint, out var rank)) kinds[obj.Blueprint] = rank = Kind(obj);
            return rank;
        }

        internal static bool IsPlant(GameObjectBlueprint blueprint) => blueprint.DescendsFrom("Plant") || blueprint.DescendsFrom("Fungus");

        private static Rank? Kind(GameObject obj)
        {
            var blueprint = obj.GetBlueprint();
            if (IsPlant(blueprint)) return Rank.Background;
            if (obj.IsWall() || blueprint.DescendsFrom("Walkway")) return null;
            if (blueprint.DescendsFrom("Sign") || obj.HasPart<Shrine>() || obj.HasPart<Campfire>() || obj.HasPart<SmartuseLooks>()) return Rank.Landmark;
            if (obj.HasPart<Container>()) return Rank.Goods;
            return blueprint.DescendsFrom("Furniture") || blueprint.DescendsFrom("Statue") ? Rank.Furnishing : (Rank?)null;
        }
    }
}
