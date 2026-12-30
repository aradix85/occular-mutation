using System;
using System.Collections.Generic;
using static OccularMutation.Settings;
using static OccularMutation.SurroundingsText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Which of the things around the player are worth a word, and what is said of them, like SurroundingsText without the game's types.
    internal static class SightText
    {
        // Something in the zone, placed by its offset from the player.
        internal sealed class Sight
        {
            public Rank Rank;
            public string Name;
            public int X, Y;
            public object Key;
            public int Distance => Math.Max(Math.Abs(X), Math.Abs(Y));
        }

        // One thing to say, which can stand for several sights.
        internal sealed class Mention
        {
            public Rank Rank;
            public string Text;
            public int Distance;
            public List<object> Keys = new List<object>();
        }

        // What there is to say about the sights that haven't been mentioned yet, most important and nearest first.
        internal static List<Mention> Mentions(List<Sight> sights, Detail detail, Memory memory, long turn)
        {
            var result = new List<Mention>();
            var singles = new List<Sight>();
            var clusters = new List<Sight>();
            foreach (var sight in sights)
            {
                if (sight.Distance <= Range(sight.Rank, detail)) memory.InRange(sight.Key, turn);
                if (sight.Rank == Rank.Danger || sight.Rank == Rank.Background) clusters.Add(sight);
                else if (sight.Distance <= Range(sight.Rank, detail) && memory.Fresh(sight.Key, turn)) singles.Add(sight);
            }
            foreach (var cluster in Clusters(clusters))
            {
                var nearest = Nearest(cluster);
                if (nearest.Distance > Range(nearest.Rank, detail)) continue;
                bool danger = nearest.Rank == Rank.Danger;
                if (!danger && cluster.Count < Number("Crowd")) continue;
                // A danger is worth a second warning when it is one step away.
                bool close = danger && nearest.Distance <= 1;
                var mention = new Mention { Rank = nearest.Rank, Distance = nearest.Distance };
                bool told = false, warned = false;
                foreach (var sight in cluster)
                {
                    var near = Tuple.Create(sight.Key, "near");
                    memory.InRange(near, turn);
                    told |= !memory.Fresh(sight.Key, turn);
                    warned |= !memory.Fresh(near, turn);
                    mention.Keys.Add(sight.Key);
                    if (close) mention.Keys.Add(near);
                }
                if (close ? warned : told) continue;
                mention.Text = danger ? _S("Danger", nearest.Name, Offset(nearest.X, nearest.Y)) : _S("Together", nearest.Name, cluster.Count, Extent(cluster));
                result.Add(mention);
            }
            var named = new Dictionary<string, List<Sight>>(StringComparer.OrdinalIgnoreCase);
            foreach (var sight in singles)
            {
                // Each way out and landmark gets its own place; several of the same item or furnishing share one.
                string name = sight.Rank < Rank.Goods ? result.Count + "|" + named.Count + "|" + sight.Name : sight.Rank + "|" + sight.Name;
                if (!named.TryGetValue(name, out var group)) named[name] = group = new List<Sight>();
                group.Add(sight);
            }
            foreach (var group in named.Values)
            {
                var nearest = Nearest(group);
                result.Add(new Mention
                {
                    Rank = nearest.Rank, Distance = nearest.Distance, Keys = group.ConvertAll(sight => sight.Key),
                    Text = group.Count == 1 ? nearest.Name + ", " + Offset(nearest.X, nearest.Y) : _S("SeveralOfThem", nearest.Name, group.Count, Offset(nearest.X, nearest.Y))
                });
            }
            result.Sort((a, b) =>
            {
                int order = a.Rank.CompareTo(b.Rank);
                if (order == 0) order = a.Distance.CompareTo(b.Distance);
                return order != 0 ? order : string.CompareOrdinal(a.Text, b.Text);
            });
            return result;
        }

        private static Sight Nearest(List<Sight> sights)
        {
            var nearest = sights[0];
            foreach (var sight in sights) if (sight.Distance < nearest.Distance) nearest = sight;
            return nearest;
        }

        private static string Extent(List<Sight> sights)
        {
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var sight in sights)
            {
                minX = Math.Min(minX, sight.X);
                maxX = Math.Max(maxX, sight.X);
                minY = Math.Min(minY, sight.Y);
                maxY = Math.Max(maxY, sight.Y);
            }
            return SurroundingsText.Extent(minX, maxX, minY, maxY);
        }

        // Sights of the same name and rank that touch each other.
        private static List<List<Sight>> Clusters(List<Sight> sights)
        {
            var at = new Dictionary<string, Sight>();
            foreach (var sight in sights) at[Place(sight, 0, 0)] = sight;
            var clusters = new List<List<Sight>>();
            var used = new HashSet<Sight>();
            foreach (var first in at.Values)
            {
                if (!used.Add(first)) continue;
                var cluster = new List<Sight> { first };
                for (int i = 0; i < cluster.Count; i++)
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (at.TryGetValue(Place(cluster[i], dx, dy), out var next) && used.Add(next)) cluster.Add(next);
                clusters.Add(cluster);
            }
            return clusters;
        }

        private static string Place(Sight sight, int dx, int dy) => sight.Rank + "|" + sight.Name + "|" + (sight.X + dx) + "|" + (sight.Y + dy);

        // What has been mentioned. A thing is mentioned again only after it has been out of range for a while.
        internal sealed class Memory
        {
            private readonly Dictionary<object, long> told = new Dictionary<object, long>();

            internal bool Fresh(object thing, long turn) => !told.TryGetValue(thing, out long last) || turn - last > Number("AgainAfterTurns");

            internal void Tell(object thing, long turn) => told[thing] = turn;

            // Call for everything in range, so that the wait starts when a thing is left behind.
            internal void InRange(object thing, long turn)
            {
                if (!Fresh(thing, turn)) told[thing] = turn;
            }

            internal void Forget(object thing) => told.Remove(thing);

            internal void Clear() => told.Clear();
        }
    }
}
