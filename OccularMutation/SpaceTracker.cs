using System;
using System.Collections.Generic;
using static OccularMutation.SpaceText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Turns the shapes met along a walk into announcements.
    internal sealed class SpaceTracker
    {
        private bool started, left;
        private long room;
        private Shape last;
        private string lastRuns, before, pending, openings, exits, pendingExits;
        private List<Way> ways, pendingWays;

        internal void Reset()
        {
            started = left = false;
            room = -1;
            last = Shape.Open;
            lastRuns = before = pending = openings = exits = pendingExits = null;
            ways = pendingWays = null;
        }

        private static string State(Shape kind, string runs) => kind + "|" + runs;

        // What to say about the space the player is now in, or null. The most important shapes are kept at the brief level.
        internal string Enter(Space space, bool outside, bool brief)
        {
            bool first = !started;
            started = true;
            string opening = space.Openings.Count == 0 ? null : _S("Opening", Chain("And", space.Openings));
            bool opens = opening != null && opening != openings && !first && last == Shape.Corridor;
            openings = opening;
            if (space.Ways != null) return Follow(space, first, outside, brief);
            pendingWays = null;
            string state = State(space.Shape, space.Runs), current = State(last, lastRuns);
            bool enclosed = space.Shape == Shape.Room || space.Shape == Shape.Chamber;
            if (!first && state == current && !(enclosed && left))
            {
                pending = null;
                left = false;
                if (enclosed && !brief) return NewExits(space);
                return opens && !brief ? opening : null;
            }
            // Back in the room announced last, after a step into its doorway or a narrow place.
            if (enclosed && left && space.Id == room)
            {
                Settle(space);
                return null;
            }
            // Natural caves are ragged, so most shapes must last for two steps.
            bool sure = first || (enclosed && left) || space.Shape == Shape.Room || space.Shape == Shape.Doorway || space.Shape == Shape.DeadEnd || state == pending;
            pending = state;
            if (!sure) return null;
            // Turning round at a dead end leads back to the corridor the player already knows.
            bool back = last == Shape.DeadEnd && state == before;
            before = space.Shape == Shape.DeadEnd ? current : null;
            Settle(space);
            if (enclosed) exits = space.Exits;
            if (back || (brief && space.Shape != Shape.Doorway && space.Shape != Shape.DeadEnd)) return null;
            return space.Text + (opening == null ? "" : ". " + opening);
        }

        // Where there is no corridor or room, such as in most caves, follow the ways the player can go.
        private string Follow(Space space, bool first, bool outside, bool brief)
        {
            pending = null;
            if (space.Shape == Shape.Gap) left = true;
            if (Same(space.Ways, ways))
            {
                pendingWays = null;
                return null;
            }
            bool sure = first || last == Shape.Doorway || Same(space.Ways, pendingWays);
            pendingWays = space.Ways;
            if (!sure) return null;
            Settle(space);
            bool open = space.Ways.Count == 1 && space.Ways[0].Width >= 8;
            return brief || (first && outside && open) ? null : space.Text;
        }

        // More of a room comes into view as the player walks through it, and with it more ways out.
        private string NewExits(Space space)
        {
            bool changed = space.Exits != exits, sure = changed && space.Exits == pendingExits;
            pendingExits = changed ? space.Exits : null;
            if (!sure) return null;
            pendingExits = null;
            return exits = space.Exits;
        }

        private void Settle(Space space)
        {
            last = space.Shape;
            if (space.Shape == Shape.Room || space.Shape == Shape.Chamber) room = space.Id;
            lastRuns = space.Runs;
            pending = null;
            pendingWays = null;
            pendingExits = null;
            // Turning round at a dead end, the player already knows where this leads.
            if (space.Shape != Shape.DeadEnd) ways = space.Ways;
            left = space.Shape == Shape.Doorway || space.Shape == Shape.Gap;
        }

        // Walking shifts every direction a little, so only a larger turn or another number of ways is news.
        private static bool Same(List<Way> a, List<Way> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            int Turn(int from, int to) => Math.Min((to - from + 8) % 8, (from - to + 8) % 8);
            var left = new List<Way>(b);
            foreach (var way in a)
            {
                int match = left.FindIndex(other => (way.Width >= 8) == (other.Width >= 8) &&
                    (way.Width >= 8 || (Turn(way.From, other.From) <= 1 && Turn(way.To, other.To) <= 1)));
                if (match < 0) return false;
                left.RemoveAt(match);
            }
            return true;
        }
    }
}
