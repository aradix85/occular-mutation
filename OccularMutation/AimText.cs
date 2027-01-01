using System;
using System.Collections.Generic;
using System.Linq;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The wording of aiming announcements. It uses none of the game's types, so dev/SurroundingsChecks can check it.
    internal static class AimText
    {
        // Qud passes 999, 9999 and the like for a size or range without a limit.
        private const int Unlimited = 999;

        // Qud calls the size a radius for every shape. For a cone it is the angle, with the range as the
        // length, and for a line it is the length. A single square has no size, whatever is passed.
        internal static string Shape(string style, int size, int range)
        {
            switch (style)
            {
                case "Cone": return Long(_S("Cone", size), range);
                case "Line": return Long(_S("Line"), size);
                case "Circle": return _S("Circle", size);
                case "Burst": return size <= 0 ? Range(range) : range < Unlimited ? _S("BurstWithin", size, range) : _S("Burst", size);
                default: return Range(range);
            }
        }

        private static string Long(string shape, int length) => length < Unlimited ? _S("Length", shape, length) : shape;

        internal static string Range(int range) => range < Unlimited ? _S("Range", range) : null;

        internal static string Toggled(bool locked) => _S(locked ? "Locked" : "Unlocked");

        internal static string Lock(bool locked, string key) =>
            string.IsNullOrEmpty(key) ? Toggled(locked) : _S(locked ? "LockedKey" : "UnlockedKey", Toggled(locked), key);

        // Null names mean that the player can't tell, which is not the same as nobody. The player comes first, and several
        // of one name are counted; along a path the order says who is hit first, so there each is named in its place.
        internal static string Area(List<string> names, Func<string, string> plural) => names == null ? null
            : names.Count == 0 ? _S("NobodyInTheArea") : _S("InTheArea", names.Count, string.Join(", ", names.OrderBy(name => name != _S("You")).GroupBy(name => name)
                .Select(same => same.Count() == 1 ? same.Key : same.Count() + " " + plural(same.Key))));

        internal static string InTheWay(List<string> names) => Nobody(names) ? null : _S("InTheWay", string.Join(", ", names));

        internal static string InThePath(List<string> names) => Nobody(names) ? null : _S("InThePath", string.Join(", ", names));

        private static bool Nobody(List<string> names) => names == null || names.Count == 0;
    }
}
