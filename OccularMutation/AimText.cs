using System;
using System.Collections.Generic;
using System.Linq;

namespace OccularMutation
{
    // The wording of aiming announcements. It uses none of the game's types, so dev/SurroundingsChecks can check it.
    internal static class AimText
    {
        // Qud passes 999, 9999 and the like for a size or range without a limit.
        internal const int Unlimited = 999;

        // Qud calls the size a radius for every shape. For a cone it is the angle, with the range as the
        // length, and for a line it is the length. A single square has no size, whatever is passed.
        internal static string Shape(string style, int size, int range)
        {
            switch (style)
            {
                case "Cone": return List("Cone", size + " degrees", Limit("length", range));
                case "Line": return List("Line", Limit("length", size));
                case "Circle": return List("Circle", "radius " + size);
                case "Burst": return size > 0 ? List("Radius " + size, Limit("range", range)) : Limit("Range", range);
                default: return Limit("Range", range);
            }
        }

        private static string Limit(string name, int squares) => squares < Unlimited ? name + " " + squares : null;

        private static string List(params string[] parts)
        {
            var said = new List<string>(parts);
            said.RemoveAll(string.IsNullOrEmpty);
            return string.Join(", ", said);
        }

        internal const string You = "you", NotMoved = "Cursor not moved";

        internal static string Toggled(bool locked) => locked ? "Locked to creatures" : "Unlocked";

        internal static string Lock(bool locked, string key) =>
            string.IsNullOrEmpty(key) ? Toggled(locked) : Toggled(locked) + ", " + key + (locked ? " to unlock" : " to lock to creatures");

        // Null names mean that the player can't tell, which is not the same as nobody. The player comes first, and several
        // of one name are counted; along a path the order says who is hit first, so there each is named in its place.
        internal static string Area(List<string> names, Func<string, string> plural) => names == null ? null
            : names.Count == 0 ? "Nobody in the area" : "In the area, " + names.Count + ": " + string.Join(", ", names.OrderBy(name => name != You).GroupBy(name => name)
                .Select(same => same.Count() == 1 ? same.Key : same.Count() + " " + plural(same.Key)));

        internal static string Path(string label, List<string> names) =>
            names == null || names.Count == 0 ? null : label + ": " + string.Join(", ", names);
    }
}
