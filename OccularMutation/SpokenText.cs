using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleLib.Console;
using XRL.World.Tinkering;

namespace OccularMutation
{
    internal static class SpokenText
    {
        // EmbarkModules.xml and genotype descriptions use tile 249 as a list bullet, and since 2.0.213 the Unicode one.
        // Match them only in their list-marker position so names and prose keep their accents.
        private static readonly char[] bullets = { '\u00f9', '\u2219' };
        private static readonly Regex listBullet = new Regex(@"(?m)^([ \t]*)[\u00f9\u2219][ \t]+");
        // Qud marks key names it inserts into text; a symbol there is a key, not punctuation.
        private static readonly Regex hotkey = new Regex(@"\{\{hotkey\|([^{}]+)\}\}");
        // Since 2.0.213 KeyNames marks them, with a space that takes no room, because the colours are often gone before a text gets here.
        internal const char KeyMark = '\u200b';
        private static readonly Regex markedKey = new Regex(KeyMark + "([^" + KeyMark + "]*)" + KeyMark);
        // Lists to choose from draw a tick: nothing, a black square or a check mark between brackets.
        private static readonly Regex tick = new Regex(@"\[([ \u25a0\u00fe\u221a\u00fb\u2713])\][ \t]*");
        // Item names carry their stats as font glyphs: 0x04 armor (AV), a tab for dodge (DV), 0x1A penetration (PV)
        // with an optional strength cap, and 0x03 damage. Since 2.0.213 they are the Unicode signs of TextConstants.xml:
        // diamond, circle, arrow and heart, with those for adaptive and for infinite.
        private static readonly Regex armorStats = new Regex(@"\s*[\u0004\u2666](-?\d+)(?:\s*[\t\u25cb](-?\d+))?");
        private static readonly Regex dodgeStat = new Regex(@"\u25cb(-?\d+)");
        private static readonly Regex penetration = new Regex(@"\s*[\u001a\u2192]([\u00f7\u2248])?([+-]?\d+)?(?:/(\d+|[\u00ec\u221e]))?");
        private static readonly Regex damage = new Regex(@"\s*[\u0003\u2665](\S+)");
        // Colors are written "{{B|C}}", or "&BC" once Qud has prepared a message for display.
        private const string bitMark = @"\{\{[A-Za-z]?\||\}\}|[&^][A-Za-z]";
        private const string bitRun = "(?:" + bitMark + @"|[A-D1-8\a\u2022\u2219]|\(\d+\))+";
        private static readonly Regex bitToken = new Regex(bitMark + @"|[A-D1-8\a\u2022\u2219]|\(\d+\)");
        private static readonly Regex bitTag = new Regex(@"\s*((?:\{\{[A-Za-z]?\||[&^][A-Za-z])*)<(" + bitRun + ")>");
        private static readonly Regex looseBits = new Regex(@"(?<=\s)" + bitRun + @"(?= bits?\b)");
        private static readonly char[] statGlyphs = { '\u0004', '\u2666', '\u25cb', '\u001a', '\u2192', '\u0003', '\u2665' };
        private static readonly char[] keyboardIcons = { '\ue816', '\ue818', '\ue802', '\ue809', '\ue814' };

        // Signs that stand for a word: a heart before a favorite recipe, a check before a finished step, a cent for credits.
        private static readonly (Regex Sign, string Word)[] signs =
        {
            (new Regex(@"\u2665 (?=\S)"), "Favorite, "), (new Regex(@"(?m)^\u2713 "), "Done, "), (new Regex(@"\b1[\u009b\u00a2]"), "1 credit"),
            (new Regex(@"(\d)[\u009b\u00a2]"), "$1 credits")
        };

        internal static string ForOutput(string text)
        {
            if (text == null) return null;
            if (text.IndexOf(KeyMark) >= 0) text = markedKey.Replace(text, match => KeyNames.InText(match.Groups[1].Value));
            foreach (var (sign, meaning) in signs) text = sign.Replace(text, meaning);
            if (text.IndexOfAny(bullets) >= 0) text = listBullet.Replace(text, "$1");
            if (text.IndexOfAny(statGlyphs) >= 0) text = Stats(text);
            if (text.IndexOf('[') >= 0) text = tick.Replace(text, match => match.Groups[1].Value == " " ? "Unchecked, " : "Checked, ");
            if (text.IndexOfAny(keyboardIcons) < 0) return text;
            return text.Replace("\ue816", "Ctrl").Replace("\ue818", "Alt").Replace("\ue802", "Shift")
                .Replace("\ue809", "left mouse button").Replace("\ue814", "right mouse button");
        }

        private static string Stats(string text)
        {
            text = armorStats.Replace(text, m => ", AV " + m.Groups[1].Value + (m.Groups[2].Success ? ", DV " + m.Groups[2].Value : ""));
            text = dodgeStat.Replace(text, "DV $1");
            text = penetration.Replace(text, m => !m.Groups[1].Success && !m.Groups[2].Success ? m.Value :
                ", PV " + (m.Groups[1].Success ? "adaptive " : "") + m.Groups[2].Value +
                (!m.Groups[3].Success ? "" : !char.IsDigit(m.Groups[3].Value[0]) ? ", no strength cap" : ", up to " + m.Groups[3].Value));
            text = damage.Replace(text, ", damage $1");
            // A stat right after an opening bracket or at the start needs no comma.
            return text.Replace("(, ", "(").TrimStart(',', ' ');
        }

        // Qud writes bits as "<CD>" or as dots, each in its own color, and only the Tinkering screen explains them.
        // This has to run before the colors are stripped: they tell bits from keys such as "<1>", and dots from each other.
        internal static string NameBits(string text)
        {
            if (text == null || text.IndexOf("bit", System.StringComparison.Ordinal) < 0 && text.IndexOf('<') < 0) return text;
            text = bitTag.Replace(text, match =>
            {
                string bits = BitNames(match.Groups[2].Value, false);
                if (bits == null) return match.Value;
                string before = ColorUtility.StripFormatting(text.Substring(0, match.Index));
                string link = before.EndsWith("bits", System.StringComparison.Ordinal) ? ": "
                    : string.CompareOrdinal(text, match.Index + match.Length, " bits", 0, 5) == 0 ? " " : ", bits: ";
                return match.Groups[1].Value + link + bits;
            });
            return looseBits.Replace(text, match => BitNames(match.Value, true) ?? match.Value);
        }

        internal static string WithoutBits(string text) => text == null ? null :
            bitTag.Replace(text, match => BitNames(match.Groups[2].Value, false) == null ? match.Value : match.Groups[1].Value);

        // Null if any character isn't a bit in its own color.
        private static string BitNames(string marked, bool single)
        {
            var colors = new Stack<char>();
            var counts = new SortedDictionary<int, KeyValuePair<char, int>>();
            char color = ' ';
            int last = -1;
            foreach (Match token in bitToken.Matches(marked))
            {
                string value = token.Value;
                if (value == "}}") color = colors.Count > 0 ? colors.Pop() : ' ';
                else if (value.StartsWith("{{"))
                {
                    colors.Push(color);
                    if (value.Length > 3) color = value[2];
                }
                else if (value[0] == '&') color = value[1];
                else if (value[0] == '^') continue;
                else if (value[0] == '(')
                {
                    // "C(5)" stands for five.
                    if (last < 0) return null;
                    counts[last] = new KeyValuePair<char, int>(counts[last].Key, counts[last].Value + int.Parse(value.Trim('(', ')')) - 1);
                }
                else
                {
                    if (!BitType.BitMap.ContainsKey(color) || "\a\u2022\u2219".IndexOf(value[0]) < 0 && value[0] != BitType.CharTranslateBit(color)) return null;
                    last = BitType.GetBitSortOrder(color);
                    counts[last] = new KeyValuePair<char, int>(color, (counts.TryGetValue(last, out var had) ? had.Value : 0) + 1);
                }
            }
            if (counts.Count == 0) return null;
            var names = new List<string>();
            foreach (var bit in counts.Values)
                names.Add((single && counts.Count == 1 && bit.Value == 1 ? "" : bit.Value + " ") + BitName(bit.Key));
            return string.Join(", ", names);
        }

        internal static string BitName(char bit) =>
            BitType.BitMap.TryGetValue(bit, out var type) ? ColorUtility.StripFormatting(type.Description) : bit.ToString();

        internal static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            if (text.IndexOf("{{hotkey|", System.StringComparison.Ordinal) >= 0)
                text = hotkey.Replace(text, match => KeyNames.Name(match.Groups[1].Value, false));
            return ForOutput(ColorUtility.StripFormatting(NameBits(text))).Trim();
        }

        // What stands in a text behind a part of it, or null when that part isn't there.
        internal static string After(string text, string own)
        {
            text = Clean(text);
            own = Clean(own);
            int at = own.Length == 0 ? -1 : text.IndexOf(own, System.StringComparison.Ordinal);
            return at < 0 ? null : text.Substring(at + own.Length).Trim();
        }

        internal static string Join(params string[] parts)
        {
            var result = new StringBuilder();
            foreach (string part in parts)
            {
                if (string.IsNullOrWhiteSpace(part)) continue;
                if (result.Length > 0)
                    result.Append(".!?:".IndexOf(result[result.Length - 1]) >= 0 ? " " : ". ");
                result.Append(part.Trim());
            }
            return result.ToString();
        }
    }
}
