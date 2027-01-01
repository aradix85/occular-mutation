using System;
using System.Collections.Generic;
using System.Reflection;
using ConsoleLib.Console;
using Genkit;
using HarmonyLib;
using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;

namespace OccularMutation
{
    // What the ability picker, the missile picker and Look have in common.
    internal static class AimSpeech
    {
        internal static readonly MethodInfo ReadKey = AccessTools.Method(typeof(Keyboard), nameof(Keyboard.getvk),
            new[] { typeof(bool), typeof(bool), typeof(bool) });

        // Sends a picker's calls to one method to another with the same signature.
        internal static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> instructions, MethodInfo from, MethodInfo to)
        {
            int found = 0;
            foreach (var instruction in instructions)
            {
                if (from != null && instruction.Calls(from))
                {
                    instruction.operand = to;
                    found++;
                }
                yield return instruction;
            }
            if (found == 0) UnityEngine.Debug.LogWarning("[OccularMutation] Aiming can't be fully read: no call for " + to.Name + " to observe.");
        }

        // The pickers read every direction as a key of the numpad.
        internal static bool Moves(Keys key) => key >= Keys.NumPad1 && key <= Keys.NumPad9 && key != Keys.NumPad5;

        // Call on the UI thread, where every key bound to the command can be named.
        internal static string Lock(bool locked) => AimText.Lock(locked, KeyNames.For("CmdLockUnlock"));

        // The squares the picker marks for an ability, apart from lines.
        internal static List<Cell> Area(Zone zone, PickTarget.PickStyle style, int size, int range, int fromX, int fromY, int x, int y)
        {
            var cells = new List<Cell>();
            if (style == PickTarget.PickStyle.Cone)
            {
                foreach (var place in XRL.Rules.Geometry.GetCone(Location2D.Get(fromX, fromY), Location2D.Get(x, y), range, size))
                    Add(cells, zone.GetCell(place.X, place.Y));
                return cells;
            }
            for (int row = y - size; row <= y + size; row++)
                for (int column = x - size; column <= x + size; column++)
                    if (style != PickTarget.PickStyle.Circle || (column - x) * (column - x) + (row - y) * (row - y) <= size * size)
                        Add(cells, zone.GetCell(column, row));
            return cells;
        }

        // The squares of a line from one index up to, but not including, another.
        internal static List<Cell> Along(Zone zone, List<Point> points, int start, int end)
        {
            var cells = new List<Cell>();
            for (int i = start; i < end && i < points.Count; i++) Add(cells, zone.GetCell(points[i].X, points[i].Y));
            return cells;
        }

        private static void Add(List<Cell> cells, Cell cell)
        {
            if (cell != null) cells.Add(cell);
        }

        // Who the player can see there, in order. Null while confused, when the pickers stop marking creatures.
        internal static List<string> Seen(List<Cell> cells, GameObject player)
        {
            if (player.IsConfused) return null;
            var names = new List<string>();
            foreach (var cell in cells)
                foreach (var obj in cell.Objects)
                {
                    if (obj == player) names.Add(AimText.You);
                    else if (obj.IsCombat && InView(obj)) names.Add(Side(obj, player) + obj.DisplayNameOnlyStripped);
                }
            return names;
        }

        // In the dark the player still sees who stands beside them. Qud's own lock passes over one that is camouflaged.
        internal static bool InView(GameObject obj) => obj.IsVisible() && !obj.HasProperty("HideCon");

        // A mind out of sight, at which Sunder Mind can be aimed. Qud draws it with a question mark until the player knows whose it is.
        internal static string Sensed(GameObject obj, GameObject player)
        {
            if (obj.IsVisible() || !obj.CanHypersensesDetect()) return null;
            foreach (var effect in obj.Effects)
                if (effect is SensePsychicEffect mind && mind.Listener == player)
                    return (mind.Identified ? obj.DisplayNameOnlyStripped : "something") + ", sensed";
            return null;
        }

        private static string Side(GameObject obj, GameObject player) => obj.IsPlayerLed() || obj.IsAlliedTowards(player) ? "ally "
            : obj.IsHostileTowards(player) ? "" : "neutral ";
    }
}
