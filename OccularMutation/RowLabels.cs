using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The texts that stand on the labels of a row, those that a mod added among them.
    [HarmonyPatch]
    internal static class RowLabels
    {
        private static readonly ConditionalWeakTable<FrameworkUnityScrollChild, UITextSkin[]> ownLabels =
            new ConditionalWeakTable<FrameworkUnityScrollChild, UITextSkin[]>();
        private static readonly List<UITextSkin> labels = new List<UITextSkin>();
        private static readonly List<string> parts = new List<string>();
        private static readonly HashSet<UITextSkin> held = new HashSet<UITextSkin>();
        private static readonly Dictionary<System.Type, List<FieldInfo>> labelFields = new Dictionary<System.Type, List<FieldInfo>>();

        // A row is used again for other data, so only its first labels are sure to be those that Qud made it with.
        [HarmonyPrefix, HarmonyPatch(typeof(FrameworkUnityScrollChild), nameof(FrameworkUnityScrollChild.Setup))]
        private static void Made(FrameworkUnityScrollChild __instance) =>
            ownLabels.GetValue(__instance, row => row.GetComponentsInChildren<UITextSkin>(true));

        internal static string Label(UITextSkin text) => text == null ? "" : Clean(text.text);

        internal static string VisibleLabel(UITextSkin text) => text != null && text.isActiveAndEnabled ? Label(text) : "";

        internal static string All(Component row, HashSet<UITextSkin> except = null)
        {
            labels.Clear();
            parts.Clear();
            row.GetComponentsInChildren(false, labels);
            foreach (var label in labels)
            {
                if (except != null && except.Contains(label)) continue;
                string value = VisibleLabel(label);
                if (value == "[+]") value = _S("Collapsed");
                else if (value == "[-]") value = _S("Expanded");
                if (value.Length != 0 && !parts.Contains(value)) parts.Add(value);
            }
            return parts.Count == 0 ? "" : parts.Count == 1 ? parts[0] : Join(parts.ToArray());
        }

        // A label that came into a row after Qud made it, and that none of Qud's own components holds, was put there by a mod.
        internal static string Added(FrameworkUnityScrollChild row)
        {
            held.Clear();
            if (ownLabels.TryGetValue(row, out var own)) held.UnionWith(own);
            foreach (var part in row.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (part == null || part.GetType().Assembly != typeof(UITextSkin).Assembly) continue;
                if (!labelFields.TryGetValue(part.GetType(), out var fields))
                    labelFields[part.GetType()] = fields = AccessTools.GetDeclaredFields(part.GetType()).FindAll(field => !field.IsStatic && field.FieldType == typeof(UITextSkin));
                foreach (var field in fields)
                    if (field.GetValue(part) is UITextSkin label) held.Add(label);
            }
            return All(row, held);
        }

        // Mods write behind Qud's own text in a label. Rows that are described from their data say that part as well.
        internal static string Behind(UITextSkin label, string own) => label == null || !label.isActiveAndEnabled ? null : After(label.text, own);

        internal static string Expander(string title)
        {
            if (title.StartsWith("[+] ", System.StringComparison.Ordinal)) return Join(title.Substring(4), _S("Collapsed"));
            if (title.StartsWith("[-] ", System.StringComparison.Ordinal)) return Join(title.Substring(4), _S("Expanded"));
            return title;
        }
    }
}
