using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace OccularMutation
{
    // What the mod says stands in Strings.xml. The code names a text by its ID, as Qud does with XRL.Language.Strings, which it has only
    // since 2.0.213. Nothing here uses the game's types; WordingFiles reads the files.
    internal static class Wording
    {
        private static readonly Dictionary<string, string> texts = new Dictionary<string, string>();

        // A text that comes later takes the place of one with the same ID, so another mod or a translation can change it.
        internal static void Read(XmlReader xml)
        {
            while (xml.Read())
                if (xml.NodeType == XmlNodeType.Element && xml.Name == "text") Take(xml.GetAttribute("ID"), xml.GetAttribute("Value"));
        }

        // One that does not fit in the place of ours is refused here, for where it is used it would stop the game in the middle of a turn.
        private static void Take(string id, string text)
        {
            if (texts.TryGetValue(id, out var ours))
            {
                if (Numbers(ours) != 0 && Numbers(text) != Numbers(ours)) throw new FormatException(id + " takes " + Numbers(ours) + " whole numbers, not \"" + text + "\"");
                int places = place.Matches(ours).Cast<Match>().Select(one => int.Parse(one.Groups[1].Value) + 1).DefaultIfEmpty(0).Max();
                string.Format(text, new object[places]); // throws at a place that is not filled, or a stray brace
            }
            texts[id] = text;
        }

        private static readonly Regex place = new Regex(@"\{(\d+)");

        // How many numbers a text is a list of; 0 for any other text.
        private static int Numbers(string text)
        {
            var parts = text.Split(',');
            return parts.All(part => int.TryParse(part, out int number) && number >= 0) ? parts.Length : 0;
        }

        internal static string _S(string id, params object[] parts) => string.Format(texts[id], parts);

        // For a number of things. A text for that one number, such as "Drams.1", goes before the one for any number.
        internal static string Count(string id, int count, params object[] more) =>
            _S(texts.ContainsKey(id + "." + count) ? id + "." + count : id, more.Prepend(count).ToArray());

        // What the file says of something of Qud's own, such as a key or a part of the day; null when it leaves that out.
        internal static string Find(string id) => texts.TryGetValue(id, out var text) ? text : null;

        // Several as one, the text between the last two: "chest, table and torch". Where one has a comma of its own a semicolon divides them, as in Qud.
        internal static string Chain(string id, List<string> parts)
        {
            if (parts.Count < 2) return string.Concat(parts);
            string between = parts.Exists(part => part.Contains(",")) ? "; " : ", ";
            return _S(id, string.Join(between, parts.GetRange(0, parts.Count - 1)), parts[parts.Count - 1]);
        }
    }
}
