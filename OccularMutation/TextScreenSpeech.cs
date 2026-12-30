using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleLib.Console;
using Genkit;
using HarmonyLib;
using XRL;

namespace OccularMutation
{
    // Screens that are drawn as text into the console, without a window of the modern interface. Only mods still have them.
    // The whole screen is read when it opens, after that each row that changed; of those the chosen one, if it stands out.
    [HarmonyPatch(typeof(TextConsole), nameof(TextConsole.DrawBuffer))]
    internal static class TextScreenSpeech
    {
        private static readonly Regex word = new Regex(@"\p{L}{2,}");
        private static readonly HashSet<string> readElsewhere = new HashSet<string> { "WorldCreationProgress", "Sifrah" };
        private static string lastView, failedView;
        private static HashSet<(string, bool)> lastRows;
        private static Point2D lastFocus;

        [HarmonyPostfix]
        private static void Drawn(ScreenBuffer Buffer)
        {
            // An error here would stop the game from drawing.
            try { Read(Buffer); }
            catch (System.Exception error)
            {
                // It is drawn many times a second.
                string view = GameManager.Instance?.CurrentGameView;
                if (view != failedView) UnityEngine.Debug.LogError("[OccularMutation] Text screen " + view + ": " + error);
                failedView = view;
            }
        }

        private static void Read(ScreenBuffer Buffer)
        {
            var manager = GameManager.Instance;
            string view = manager?.CurrentGameView;
            var info = view == null || readElsewhere.Contains(view) ? null : manager.GetViewData(view);
            if (info == null || !info.ForceFullscreen || !string.IsNullOrEmpty(info.UICanvas))
            {
                lastView = null;
                return;
            }
            bool opened = view != lastView;
            var rows = Rows(Buffer);
            string news = opened ? SpokenText.Join(rows.Select(row => row.Text).ToArray()) : News(rows, lastRows);
            string focus = opened || Buffer.focusPosition != lastFocus ? At(Buffer.focusPosition) : null;
            lastView = view;
            lastRows = new HashSet<(string, bool)>(rows);
            lastFocus = Buffer.focusPosition;
            string phrase = SpokenText.Join(focus, news);
            if (phrase.Length > 0) manager.uiQueue.queueTask(() => SpeechWish.Announce(phrase, true));
        }

        internal static string News(List<(string Text, bool Chosen)> rows, HashSet<(string, bool)> before)
        {
            var changed = rows.FindAll(row => !before.Contains(row));
            if (changed.Exists(row => row.Chosen)) changed = changed.FindAll(row => row.Chosen);
            return SpokenText.Join(changed.Take(Settings.Number("MostChangedRows")).Select(row => row.Text).ToArray());
        }

        // The square that the screen points at, as far as it says so.
        private static string At(Point2D focus)
        {
            var from = The.PlayerCell;
            var cell = focus == Point2D.invalid ? null : from?.ParentZone?.GetCell(focus.x, focus.y);
            return cell == null ? null : ExplorationSpeech.Offset(cell.X - from.X, cell.Y - from.Y) + ", " + ExplorationSpeech.VisibleTile(cell);
        }

        // Lines and blocks, by their place in Qud's font and in Unicode.
        private static bool IsLine(char shown) => (shown >= '\u00b0' && shown <= '\u00df') || (shown >= '\u2500' && shown <= '\u25ff');

        // Each row that holds words. A picture, a line or a wide gap divides it; the map behind it is all pictures.
        private static List<(string Text, bool Chosen)> Rows(ScreenBuffer buffer)
        {
            var rows = new List<(string, bool)>();
            var text = new StringBuilder();
            for (int y = 0; y < buffer.Height; y++)
            {
                text.Clear();
                bool bright = false;
                for (int x = 0; x < buffer.Width; x++)
                {
                    var shown = buffer[x, y];
                    bool drawn = shown.Tile == null && shown.Char >= ' ' && !IsLine(shown.Char);
                    text.Append(drawn ? shown.Char : '\t');
                    bright |= drawn && char.IsLetter(shown.Char) && shown.Foreground == ColorUtility.ColorMap['C'];
                }
                var parts = Regex.Split(text.ToString(), @"\s*\t\s*|\s{2,}").Where(part => word.IsMatch(part)).ToList();
                if (parts.Count > 0) rows.Add((string.Join(", ", parts.Select(part => part.Trim('[', ']', ' '))), bright || parts[0].StartsWith(">", System.StringComparison.Ordinal)));
            }
            return rows;
        }
    }
}
