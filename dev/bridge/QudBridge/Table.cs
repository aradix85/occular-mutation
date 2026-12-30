// What the bridge can be asked and told. All of it runs on Unity's thread, between two frames.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RoslynCSharp.Compiler;
using TMPro;
using UnityEngine;
using XRL;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Capabilities;

namespace QudBridge
{
    internal static class Table
    {
        // These only read.
        public static readonly Dictionary<string, Func<string, object>> Queries = new Dictionary<string, Func<string, object>>
            { { "state", State }, { "after", Log.After }, { "texts", Texts }, { "around", Around }, { "rows", _ => Rows().Count } };

        public static readonly Dictionary<string, Func<string, object>> Actions = new Dictionary<string, Func<string, object>>
        {
            { "press", Keys.Press }, { "focus", Focus }, { "old", Keys.Old }, { "begin", Beginning.Start }, { "wish", Wish }, { "eval", Eval }, { "quit", Quit },
        };

        private static object State(string _)
        {
            var player = The.Player;
            var cell = player?.CurrentCell;
            return new
            {
                version = XRLGame.CoreVersion.ToString(), view = GameManager.Instance.CurrentGameView,
                window = Front?.GetType().Name, focused = Application.isFocused,
                zone = cell?.ParentZone?.ZoneID, name = cell?.ParentZone?.DisplayName, x = cell?.X, y = cell?.Y,
                hp = player?.hitpoints, turn = The.Game?.Turns, mods = ModManager.ActiveMods.Select(mod => mod.ID),
            };
        }

        // The options are shown past the game's own list of windows; then it is the one that belongs to the view.
        private static Qud.UI.WindowBase Front => Qud.UI.UIManager.instance?.currentWindow ?? UnityEngine.Object.FindObjectsByType<Qud.UI.WindowBase>(FindObjectsSortMode.None)
            .FirstOrDefault(window => window.GetType().GetCustomAttributes(typeof(UIView), false).Any(view => ((UIView)view).ID == GameManager.Instance.CurrentGameView));

        // The texts of the window in front, with the path of the thing that shows each; "Stage" and the like name another window.
        private static object Texts(string window)
        {
            Component from = window == "" ? Front : Qud.UI.UIManager.getWindow(window);
            return from.GetComponentsInChildren<TMP_Text>().Where(text => text.isActiveAndEnabled &&
                    text.GetComponentsInParent<Canvas>().All(canvas => canvas.enabled)) // a tab behind another is only switched off there
                .Select(text => new[] { Path(text.transform), text.TryGetComponent<UITextSkin>(out var skin)
                    ? ConsoleLib.Console.ColorUtility.StripFormatting(skin.text) : Regex.Replace(text.text, "<[^>]*>", "") })
                .Where(pair => !string.IsNullOrWhiteSpace(pair[1])).ToList();
        }

        // Every row of the window in front, wherever the arrows would come upon it.
        private static List<FrameworkUnityScrollChild> Rows() =>
            Front.GetComponentsInChildren<FrameworkUnityScrollChild>()
                .Where(row => row.context != null && row.GetComponentsInParent<Canvas>().All(canvas => canvas.enabled)).ToList();

        // "3": put the game's focus on that row.
        private static object Focus(string row) => Rows()[int.Parse(row)].context.Activate();

        private static string Path(Transform one) => one.parent == null ? one.name : Path(one.parent) + "/" + one.name;

        // Everything in the zone within that many squares, as it is, seen or not: what the mod says is laid beside this.
        private static object Around(string reach)
        {
            var from = The.Player.CurrentCell;
            return from.ParentZone.GetObjects().Where(thing => thing != The.Player && thing.Render != null && thing.DistanceTo(The.Player) <= int.Parse(reach))
                .OrderBy(thing => thing.DistanceTo(The.Player)).Select(thing => new
                {
                    name = thing.DisplayNameOnlyStripped, blueprint = thing.Blueprint, x = thing.CurrentCell.X - from.X, y = thing.CurrentCell.Y - from.Y,
                    seen = thing.IsVisible() && thing.CurrentCell.IsVisible() && thing.CurrentCell.IsLit(), creature = thing.IsCreature,
                }).ToList();
        }

        // One of the makers' own test commands, as typed at their prompt.
        private static object Wish(string wish)
        {
            GameManager.Instance.gameQueue.queueTask(() => Wishing.HandleWish(The.Player, wish));
            return "asked";
        }

        // C#: an expression, or statements that return something. On Unity's thread; the game's own is GameManager.Instance.gameQueue.
        private static object Eval(string code)
        {
            if (!code.Contains("return")) code = "return " + code + ";";
            var compiler = new RoslynCSharpCompiler(generateInMemory: true) { OutputName = "Eval" + Log.Cursor + "_" + Time.frameCount };
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (!assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location)) compiler.ReferenceAssemblies.Add(AssemblyReference.FromAssembly(assembly));
            var made = compiler.CompileFromSource("using System; using System.Linq; using System.Collections.Generic; using XRL; using XRL.UI; using XRL.World;" +
                " using XRL.World.Parts; using Qud.UI; public static class Snippet { public static object Run() { " + code + " } }");
            if (!made.Success) throw new ArgumentException(string.Join("\n", made.Errors.Where(error => error.IsError)));
            return made.OutputAssembly.GetType("Snippet").GetMethod("Run").Invoke(null, null)?.ToString();
        }

        private static object Quit(string _)
        {
            Application.Quit();
            return "asked";
        }
    }
}
