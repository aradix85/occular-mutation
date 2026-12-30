using System;
using System.Collections.Generic;
using static OccularMutation.Settings;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The wording and rules of the surroundings announcements. Nothing here uses the game's types,
    // so dev/SurroundingsChecks.csproj can check them without starting it.
    internal static class SurroundingsText
    {
        internal enum Detail { Off, Brief, Standard, Full }
        internal enum Rank { Danger, Exit, Landmark, Goods, Furnishing, Background }

        // Joins sentences, starting each with a capital letter.
        internal static string Sentences(params string[] parts) => Sentences((IEnumerable<string>)parts);

        internal static string Sentences(IEnumerable<string> parts)
        {
            var result = new List<string>();
            foreach (string part in parts)
            {
                string text = part?.Trim().TrimEnd('.');
                if (!string.IsNullOrEmpty(text)) result.Add(Capital(text));
            }
            return result.Count == 0 ? null : string.Join(". ", result) + ".";
        }

        internal static string Capital(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);

        internal static Detail ParseDetail(string option) => Enum.TryParse(option, true, out Detail detail) ? detail : Detail.Brief;

        internal static Detail NextDetail(Detail detail) => detail == Detail.Full ? Detail.Off : detail + 1;

        // How many squares off things of a rank are worth naming.
        internal static int Range(Rank rank, Detail detail) => detail == Detail.Off ? 0 : Numbers("Distance." + rank)[(int)detail - 1];

        // The most things to name in one step.
        internal static int Limit(Detail detail) => detail == Detail.Off ? 0 : Numbers("MostThings")[(int)detail - 1];

        internal static string Offset(int x, int y)
        {
            if (x == 0 && y == 0) return _S("OwnSquare");
            return Pair(x == 0 ? null : AlongRow(Math.Abs(x), x), y == 0 ? null : AlongColumn(Math.Abs(y), y));
        }

        // A distance to one side, "3 west"; it can be a text itself, "2 to 4".
        internal static string AlongRow(object distance, int x) => _S(x < 0 ? "ToWest" : "ToEast", distance);

        internal static string AlongColumn(object distance, int y) => _S(y < 0 ? "ToNorth" : "ToSouth", distance);

        private static string Pair(string horizontal, string vertical) =>
            horizontal == null ? vertical : vertical == null ? horizontal : horizontal + ", " + vertical;

        // Where a stretch of squares lies, leaving out a direction in which it reaches past the player on both sides.
        internal static string Extent(int minX, int maxX, int minY, int maxY) =>
            Pair(Span(minX, maxX, AlongRow), Span(minY, maxY, AlongColumn)) ?? _S("AllAround");

        private static string Span(int min, int max, Func<object, int, string> along)
        {
            if (min <= 0 && max >= 0) return null;
            int near = Math.Min(Math.Abs(min), Math.Abs(max)), far = Math.Max(Math.Abs(min), Math.Abs(max));
            return along(near == far ? near.ToString() : _S("FromTo", near, far), max);
        }
    }
}
