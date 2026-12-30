using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.UI;
using XRL.World;
using ConsoleLib.Console;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HarmonyPatch]
    internal static class TargetSpeech
    {
        private sealed class Session
        {
            public string Introduction;
            public int X = int.MinValue;
            public int Y;
            public GameObject Object;
            public GameObject TooltipObject;
            public string Tooltip;
            public string Instructions;
            // While an ability is aimed.
            public PickTarget.PickStyle? Style;
            public int Radius, Range;
            public bool Locked, Arrow;
            // Whom the player perceives beside those in view.
            public System.Predicate<GameObject> Sensed;
            // Looking at a companion can open another picker, and goes on after it.
            public Session Before;
        }

        private static volatile Session session;

        // Whether this class says what is being aimed or looked at.
        internal static bool Introduces => session != null;

        // Whether the cursor is locked while an ability is aimed; null at any other time.
        internal static bool? Locked => session?.Style == null ? (bool?)null : session.Locked;

        private static void End() => session = session?.Before;

        internal static string Lock(bool locked) => _S(locked ? "Locked" : "Unlocked");

        [HarmonyPrefix, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowPicker))]
        private static void StartAim(PickTarget.PickStyle Style, int Radius, int Range, System.Predicate<GameObject> ExtraVisibility, string Label, bool Locked)
        {
            session = new Session
            {
                Introduction = Join(_S("Aim"), Clean(Label), AreaSpeech.Shape(Style, Radius, Range), Lock(Locked)),
                Style = Style, Radius = Radius, Range = Range, Locked = Locked, Sensed = ExtraVisibility, Before = session
            };
        }

        // While locked, the arrows go from creature to creature; Qud shows nowhere that it changed, nor why the cursor stays where it is.
        [HarmonyPostfix, HarmonyPatch(typeof(Keyboard), nameof(Keyboard.getvk), typeof(bool), typeof(bool), typeof(bool))]
        private static void Pressed(Keys __result)
        {
            bool arrow = __result >= Keys.NumPad1 && __result <= Keys.NumPad9 && __result != Keys.NumPad5;
            if (arrow) MissileSpeech.ArrowPressed();
            var current = session;
            if (current == null) return;
            current.Arrow = arrow;
            if (current.Style == null) return;
            if (__result != Keys.F1 && !(__result == Keys.MouseEvent && Keyboard.CurrentMouseEvent.Event == "Command:CmdLockUnlock")) return;
            current.Locked = !current.Locked;
            string state = Lock(current.Locked);
            GameManager.Instance.uiQueue.queueTask(() => SpeechWish.Announce(state, true));
        }

        // An arrow key that left the cursor where it was: at the edge, or because nothing in reach lies that way.
        internal static void Stay(ref bool arrow)
        {
            if (arrow) GameManager.Instance.uiQueue.queueTask(() => SpeechWish.Announce(_S("NoFarther"), true));
            arrow = false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Look), nameof(Look.ShowLooker))]
        private static void StartLook() => session = new Session { Introduction = Join(_S("Look"), Lock(Look.bLocked)), Before = session };

        [HarmonyPrefix, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowFieldPicker))]
        private static void StartField(string What) => session = new Session { Introduction = Join(_S("PlaceField"), Clean(What)), Before = session };

        [HarmonyFinalizer, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowFieldPicker))]
        private static void EndField() => End();

        [HarmonyPostfix, HarmonyPatch(typeof(PickTargetWindow), nameof(PickTargetWindow.Update))]
        private static void DirectionPrompt()
        {
            if (GameManager.Instance?.CurrentGameView != "PickTarget" ||
                PickTargetWindow.currentMode != PickTargetWindow.TargetMode.PickDirection) return;
            string text = System.Threading.Volatile.Read(ref pendingDirection);
            if (text != null && text == PickTargetWindow.currentText && SpeechWish.Announce(Question(Clean(text)), true))
                System.Threading.Interlocked.CompareExchange(ref pendingDirection, null, text);
        }

        // "Talk | [Select a direction]"
        internal static string Question(string text) => Join(System.Array.ConvertAll(text.Split('|'), part => Regex.Replace(part.Trim(), @"^\[([^\[\]]*)\]$", "$1")));

        private static string pendingDirection;

        [HarmonyPrefix, HarmonyPatch(typeof(PickDirection), nameof(PickDirection.ShowPicker))]
        private static void StartDirection(string Label) =>
            System.Threading.Volatile.Write(ref pendingDirection, (string.IsNullOrEmpty(Label) ? "" : Label + " | ") + "[Select a direction]");

        [HarmonyFinalizer, HarmonyPatch(typeof(PickDirection), nameof(PickDirection.ShowPicker))]
        private static void EndDirection() => System.Threading.Volatile.Write(ref pendingDirection, null);

        [HarmonyFinalizer, HarmonyPatch(typeof(Look), nameof(Look.ShowLooker))]
        private static void EndLook() => End();

        [HarmonyFinalizer, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowPicker))]
        private static void EndAim() => End();

        // The camera focus can stay on the player until the first keyboard movement.
        // Observe the endpoint the picker gives its line renderer, including on entry.
        [HarmonyTranspiler, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowPicker))]
        internal static IEnumerable<CodeInstruction> ObserveAim(IEnumerable<CodeInstruction> instructions)
        {
            var line = AccessTools.Method(typeof(Zone), nameof(Zone.Line),
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(List<Point>) });
            var observer = AccessTools.Method(typeof(TargetSpeech), nameof(DrawAimLine));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(line)) instruction.operand = observer;
                yield return instruction;
            }
        }

        private static void DrawAimLine(int fromX, int fromY, int x, int y, List<Point> points)
        {
            Zone.Line(fromX, fromY, x, y, points);
            var current = session;
            if (current?.Style == null) return;
            if (x == current.X && y == current.Y)
            {
                Stay(ref current.Arrow);
                return;
            }
            current.Arrow = false;
            var zone = The.PlayerCell?.ParentZone;
            var cell = zone?.GetCell(x, y);
            if (cell == null) return;
            string description = null;
            // An error here would leave the game in its picker.
            try
            {
                description = Join(MissileSpeech.Aimed(cell, The.Player, current.Sensed),
                    AreaSpeech.Describe(current.Style.Value, current.Radius, current.Range, zone.GetCell(fromX, fromY), cell, points, current.Sensed));
            }
            catch (System.Exception error) { UnityEngine.Debug.LogWarning("[OccularMutation] Area description failed: " + error); }
            Say(current, x, y, null, description, "PickTarget");
        }

        // Look has finished visibility filtering and stacked-object selection when it
        // publishes lookingAt. Its buffer then holds the corresponding cursor position.
        [HarmonyTranspiler, HarmonyPatch(typeof(Look), nameof(Look.ShowLooker))]
        internal static IEnumerable<CodeInstruction> ObserveLook(IEnumerable<CodeInstruction> instructions)
        {
            var selection = AccessTools.Field(typeof(Look), nameof(Look.lookingAt));
            var buffer = AccessTools.Field(typeof(Look), "Buffer");
            var observer = AccessTools.Method(typeof(TargetSpeech), nameof(ReadLook));
            OpCode previous = OpCodes.Nop;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (previous != OpCodes.Ldnull && instruction.opcode == OpCodes.Stsfld && Equals(instruction.operand, selection))
                {
                    yield return new CodeInstruction(OpCodes.Ldsfld, buffer);
                    yield return new CodeInstruction(OpCodes.Call, observer);
                }
                previous = instruction.opcode;
            }
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowFieldPicker))]
        internal static IEnumerable<CodeInstruction> ObserveField(IEnumerable<CodeInstruction> instructions)
        {
            var focus = AccessTools.Field(typeof(ScreenBuffer), nameof(ScreenBuffer.focusPosition));
            var observer = AccessTools.Method(typeof(TargetSpeech), nameof(ReadField));
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, focus))
                    yield return new CodeInstruction(OpCodes.Call, observer);
            }
        }

        private static void ReadField()
        {
            var current = session;
            if (current == null) return;
            var pos = PickTarget.Buffer.focusPosition;
            var instructions = PickTargetWindow.currentText;
            if (current.X == pos.x && current.Y == pos.y && current.Instructions == instructions)
            {
                Stay(ref current.Arrow);
                return;
            }
            current.Arrow = false;
            var player = The.PlayerCell;
            if (player == null) return;
            var tile = ExplorationSpeech.VisibleTile(player.ParentZone.GetCell(pos.x, pos.y));
            if (instructions != current.Instructions && Options.ModernUI)
                tile = Join(tile, Clean(instructions));
            current.Instructions = instructions;
            Say(current, pos.x, pos.y, null, tile, "PickTarget");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Look), nameof(Look.GenerateTooltipInformation))]
        private static void Tooltip(GameObject go, Look.TooltipInformation __result)
        {
            var current = session;
            if (current == null || GameManager.Instance?.CurrentGameView != "Looker") return;
            current.TooltipObject = go;
            current.Tooltip = Join(Clean(__result.DisplayName), Clean(__result.SubHeader),
                Clean(__result.WoundLevel), Clean(__result.LongDescription));
        }

        private static void ReadLook(ScreenBuffer buffer)
        {
            var current = session;
            if (current == null) return;
            var pos = buffer.focusPosition;
            var obj = Look.lookingAt;
            if (current.X == pos.x && current.Y == pos.y && current.Object == obj)
            {
                Stay(ref current.Arrow);
                return;
            }
            current.Arrow = false;
            var player = The.PlayerCell;
            if (player == null) return;
            string description = obj == null ? ExplorationSpeech.VisibleTile(player.ParentZone.GetCell(pos.x, pos.y))
                : obj == current.TooltipObject ? current.Tooltip : Clean(obj.DisplayName);
            Say(current, pos.x, pos.y, obj, description, "Looker");
        }

        private static void Say(Session current, int x, int y, GameObject obj, string description, string view)
        {
            var player = The.PlayerCell;
            if (player == null) return;
            current.X = x;
            current.Y = y;
            current.Object = obj;
            string text = Join(current.Introduction, ExplorationSpeech.Offset(x - player.X, y - player.Y), description);
            current.Introduction = null;
            GameManager.Instance.uiQueue.queueTask(() =>
            {
                if (session == current && GameManager.Instance.CurrentGameView == view) SpeechWish.Announce(text, true);
            });
        }
    }
}
