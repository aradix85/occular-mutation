using System;
using System.Collections.Generic;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Which way a path runs and where it branches, like SurroundingsText without the game's types.
    internal static class PathText
    {
        // A path through one of its squares: the way it runs, and the sides on which another path leaves it.
        internal sealed class Path
        {
            public string Runs;
            public List<string> Branches = new List<string>();
            public List<string> Arms = new List<string>();
        }

        private const int PathLength = 5, PathSight = 12;

        internal static Path Trace(Func<int, int, bool> path, int x, int y)
        {
            int Run(int fromX, int fromY, int dx, int dy)
            {
                int run = 0;
                while (run < PathSight && path(fromX + dx * (run + 1), fromY + dy * (run + 1))) run++;
                return run;
            }
            var result = new Path();
            int north = Run(x, y, 0, -1), south = Run(x, y, 0, 1), east = Run(x, y, 1, 0), west = Run(x, y, -1, 0);
            int vertical = north + south + 1, horizontal = east + west + 1;
            int rising = Run(x, y, 1, -1) + Run(x, y, -1, 1) + 1, falling = Run(x, y, -1, -1) + Run(x, y, 1, 1) + 1;
            int longest = Math.Max(vertical, horizontal);
            if (longest < PathLength)
            {
                if (Math.Max(rising, falling) >= PathLength && rising != falling)
                    result.Runs = _S(rising > falling ? "SouthwestToNortheast" : "NorthwestToSoutheast");
                return result;
            }
            bool upright = vertical >= horizontal;
            Follow(upright);
            // Where a short road meets a longer one, only the short one shows that they cross.
            if (result.Branches.Count == 0 && Math.Min(vertical, horizontal) >= PathLength)
            {
                Follow(!upright);
                if (result.Branches.Count == 0) Follow(upright);
            }
            return result;

            void Follow(bool vertically)
            {
                result.Runs = SpaceText.Runs(!vertically);
                // Another path leaves where this row or column reaches further to a side than those just before and after it.
                int back = 0, forth = 0;
                for (int step = -2; step <= 2; step++)
                {
                    int atX = vertically ? x : x + step, atY = vertically ? y + step : y;
                    if (step == 0 || !path(atX, atY)) continue;
                    back = Math.Max(back, vertically ? Run(atX, atY, -1, 0) : Run(atX, atY, 0, -1));
                    forth = Math.Max(forth, vertically ? Run(atX, atY, 1, 0) : Run(atX, atY, 0, 1));
                }
                bool backward = (vertically ? west : north) >= back + 2, forward = (vertically ? east : south) >= forth + 2;
                result.Branches.Clear();
                result.Arms.Clear();
                if (backward) result.Branches.Add(_S(vertically ? "west" : "north"));
                if (forward) result.Branches.Add(_S(vertically ? "east" : "south"));
                if (vertically ? north > 1 : backward) result.Arms.Add(_S("north"));
                if (vertically ? south > 1 : forward) result.Arms.Add(_S("south"));
                if (vertically ? forward : east > 1) result.Arms.Add(_S("east"));
                if (vertically ? backward : west > 1) result.Arms.Add(_S("west"));
            }
        }

        internal static string PathBranches(Path path) => path.Branches.Count == 0 ? null
            : path.Arms.Count > 3 ? _S("PathCrosses", string.Join(", ", path.Arms)) : _S("PathBranches", Chain("And", path.Branches));
    }
}
