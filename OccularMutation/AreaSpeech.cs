using System;
using System.Collections.Generic;
using System.Linq;
using Genkit;
using XRL;
using XRL.Language;
using XRL.UI;
using XRL.World;

namespace OccularMutation
{
    // Whom an ability would catch besides what is under the cursor. Qud draws the squares, and creatures on them in red.
    internal static class AreaSpeech
    {
        private const int Unlimited = 999;

        // The figure that Qud calls Radius is an angle for a cone and a length for a line.
        internal static string Shape(PickTarget.PickStyle style, int radius, int range)
        {
            string within = range < Unlimited ? "Range " + range : null;
            switch (style)
            {
                case PickTarget.PickStyle.Cone: return "Cone, angle " + radius + (range < Unlimited ? ", length " + range : "");
                case PickTarget.PickStyle.Line: return Length(radius, range) < Unlimited ? "Line, length " + Length(radius, range) : "Line";
                case PickTarget.PickStyle.EmptyCell: return within;
                default: return radius == 0 ? within : SpokenText.Join(style + ", radius " + radius, within);
            }
        }

        private static int Length(int radius, int range) => radius > 0 ? radius : range;

        internal static string Describe(PickTarget.PickStyle style, int radius, int range, Cell from, Cell to, List<Point> line, Predicate<GameObject> sensed)
        {
            var squares = Squares(style, radius, range, from, to, line).Where(cell => cell != null).Distinct().ToList();
            int away = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
            bool beyond = style == PickTarget.PickStyle.Line ? line.Count - 1 > Length(radius, range)
                : style == PickTarget.PickStyle.Cone ? to != from && !squares.Contains(to) : style != PickTarget.PickStyle.Circle && away > range;
            string reach = beyond ? "Out of range" : null;
            // A confused player sees no creatures marked.
            if (The.Player.IsConfused) return reach;
            var aimed = MissileSpeech.Target(to, The.Player, sensed);
            var caught = squares.SelectMany(cell => cell.Objects).Where(obj => obj != aimed && obj.IsCombatObject() && !obj.HasProperty("HideCon") &&
                ((obj.CurrentCell.IsLit() && obj.IsVisible()) || sensed?.Invoke(obj) == true)).ToList();
            var hostile = caught.FindAll(obj => obj.IsHostileTowards(The.Player)).ConvertAll(obj => obj.DisplayNameOnlyStripped);
            var others = caught.FindAll(obj => !obj.IsHostileTowards(The.Player)).ConvertAll(obj => obj.IsPlayer() ? "you" : obj.DisplayNameOnlyStripped);
            return SpokenText.Join(reach, Caught(style == PickTarget.PickStyle.Line ? "on the line" : "in the area", hostile, others));
        }

        // The squares that PickTarget.ShowPicker draws. The player's own only counts where the effect spreads around a square.
        private static IEnumerable<Cell> Squares(PickTarget.PickStyle style, int radius, int range, Cell from, Cell to, List<Point> line)
        {
            var zone = to.ParentZone;
            switch (style)
            {
                case PickTarget.PickStyle.Cone:
                    return XRL.Rules.Geometry.GetCone(Location2D.Get(from.X, from.Y), Location2D.Get(to.X, to.Y), range, radius)
                        .Select(spot => zone.GetCell(spot.X, spot.Y)).Where(cell => cell != from);
                case PickTarget.PickStyle.Line:
                    return line.Skip(1).Take(Length(radius, range)).Select(point => zone.GetCell(point.X, point.Y));
                case PickTarget.PickStyle.Burst:
                case PickTarget.PickStyle.Circle:
                    return from x in Enumerable.Range(to.X - radius, 2 * radius + 1)
                        from y in Enumerable.Range(to.Y - radius, 2 * radius + 1)
                        where style == PickTarget.PickStyle.Burst || (x - to.X) * (x - to.X) + (y - to.Y) * (y - to.Y) <= radius * radius
                        select zone.GetCell(x, y);
                default:
                    return Enumerable.Empty<Cell>();
            }
        }

        internal static string Caught(string where, List<string> hostile, List<string> others)
        {
            if (hostile.Count + others.Count == 0) return null;
            string friends = others.Count == 0 ? null : "not hostile: " + Counted(others);
            return "Also " + where + (hostile.Count == 0 ? ", " + friends : ": " + Counted(hostile) + (friends == null ? "" : "; " + friends));
        }

        private static string Counted(List<string> names) => string.Join(", ", names.GroupBy(name => name)
            .Select(same => same.Count() == 1 ? same.Key : same.Count() + " " + Grammar.Pluralize(same.Key)));
    }
}
