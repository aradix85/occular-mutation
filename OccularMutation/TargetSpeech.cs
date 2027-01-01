using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Language;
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
            public PickTarget.PickStyle Style;
            public int Size, Range;
            // Null where there is no lock to speak of.
            public bool? Locked;
            // Whether the last key should have moved the cursor.
            public bool Moving;
            // Looking at a companion can open another picker, and goes on after it.
            public Session Before;
        }

        private static volatile Session session;

        private static void End() => session = session?.Before;

        // Whether this class says what is being aimed or looked at.
        internal static bool Introduces => session != null;

        internal static bool? Locked => session?.Locked;

        [HarmonyPrefix, HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowPicker))]
        private static void StartAim(PickTarget.PickStyle Style, int Radius, int Range, string Label, bool Locked)
        {
            // Pounce gives its line no length, only a range.
            int size = Style == PickTarget.PickStyle.Line && Radius <= 0 ? Range : Radius;
            session = new Session
            {
                Introduction = Join(_S("Aim"), Clean(Label), AimText.Shape(Style.ToString(), size, Range)),
                // The picker takes no notice of its lock while the player is confused.
                Style = Style, Size = size, Range = Range, Locked = The.Player.IsConfused ? (bool?)null : Locked, Before = session
            };
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Look), nameof(Look.ShowLooker))]
        private static void StartLook() =>
            // On the world map the cursor moves one square at a time whatever the lock says.
            session = new Session { Introduction = _S("Look"), Locked = The.Player?.OnWorldMap() == true ? (bool?)null : Look.bLocked, Before = session };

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
        internal static string Question(string text) => Join(Array.ConvertAll(text.Split('|'), part => Regex.Replace(part.Trim(), @"^\[([^\[\]]*)\]$", "$1")));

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
            return AimSpeech.Redirect(AimSpeech.Redirect(instructions, line, AccessTools.Method(typeof(TargetSpeech), nameof(DrawAimLine))),
                AimSpeech.ReadKey, AccessTools.Method(typeof(TargetSpeech), nameof(ReadAimKey)));
        }

        private static Keys ReadKey(bool mapDirectionToArrows, bool pumpActions, bool wait)
        {
            var key = Keyboard.getvk(mapDirectionToArrows, pumpActions, wait);
            var current = session;
            if (current != null) current.Moving = AimSpeech.Moves(key);
            return key;
        }

        // The picker keeps its lock in a local variable, and its text always says "unlock" in the
        // modern interface. So follow the same keys that the picker toggles the lock on.
        private static Keys ReadAimKey(bool mapDirectionToArrows, bool pumpActions, bool wait)
        {
            var key = ReadKey(mapDirectionToArrows, pumpActions, wait);
            var current = session;
            if (current?.Locked != null && (key == Keys.F1 || (key == Keys.MouseEvent && Keyboard.CurrentMouseEvent.Event == "Command:CmdLockUnlock")))
            {
                current.Locked = !current.Locked;
                SayLock(current, "PickTarget");
            }
            return key;
        }

        private static void SayLock(Session current, string view) => Say(current, AimText.Toggled(current.Locked == true), view);

        private static void Say(Session current, string text, string view) => GameManager.Instance.uiQueue.queueTask(() =>
        {
            if (session == current && GameManager.Instance.CurrentGameView == view) SpeechWish.Announce(text, true);
        });

        // Whether the cursor is where it was. A key that should have moved it met the edge of the map or of the range, or a
        // square that the picker refuses.
        private static bool Stays(Session current, int x, int y, bool same, string view)
        {
            bool stays = same && x == current.X && y == current.Y;
            if (stays && current.Moving) Say(current, _S("NotMoved"), view);
            current.Moving = false;
            return stays;
        }

        private static void DrawAimLine(int fromX, int fromY, int x, int y, List<Point> points)
        {
            Zone.Line(fromX, fromY, x, y, points);
            var current = session;
            if (current == null || Stays(current, x, y, true, "PickTarget")) return;
            var zone = The.PlayerCell?.ParentZone;
            if (zone == null) return;
            string description = null;
            // An error here would leave the game in its picker.
            try { description = Describe(current, zone, fromX, fromY, x, y, points); }
            catch (Exception error) { UnityEngine.Debug.LogError("[OccularMutation] Aim: " + error); }
            Say(current, x, y, null, description, "PickTarget");
        }

        private static string Describe(Session current, Zone zone, int fromX, int fromY, int x, int y, List<Point> points)
        {
            var player = The.Player;
            string aimed = MissileSpeech.Aimed(zone.GetCell(x, y), player);
            int distance = Math.Max(Math.Abs(x - fromX), Math.Abs(y - fromY));
            string area(List<Cell> cells) => AimText.Area(AimSpeech.Seen(cells, player), name => Grammar.Pluralize(name));
            switch (current.Style)
            {
                case PickTarget.PickStyle.Line:
                    // The picker leaves creatures beyond the line's length marked, but the ability stops short of them.
                    // Whoever is under the cursor has just been read, and the first square holds whoever or whatever sets out.
                    int end = current.Size < points.Count - 1 ? current.Size + 1 : points.Count - 1;
                    return Join(aimed, distance > current.Size ? _S("OutOfRange") : null,
                        AimText.InThePath(AimSpeech.Seen(AimSpeech.Along(zone, points, 1, end), player)));
                case PickTarget.PickStyle.Cone:
                    // A cone stops at its length, however far away the cursor is.
                    var cone = AimSpeech.Area(zone, current.Style, current.Size, current.Range, fromX, fromY, x, y);
                    return Join(aimed, cone.Contains(zone.GetCell(x, y)) ? null : _S("OutOfRange"), area(cone));
                case PickTarget.PickStyle.Burst:
                case PickTarget.PickStyle.Circle:
                    // The picker sets no limit on circles.
                    if (current.Style == PickTarget.PickStyle.Burst && distance > current.Range) return Join(aimed, _S("OutOfRange"));
                    return Join(aimed, current.Size <= 0 ? null
                        : area(AimSpeech.Area(zone, current.Style, current.Size, current.Range, fromX, fromY, x, y)));
                default:
                    return Join(aimed, distance > current.Range ? _S("OutOfRange") : null);
            }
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
            foreach (var instruction in AimSpeech.Redirect(instructions, AimSpeech.ReadKey, AccessTools.Method(typeof(TargetSpeech), nameof(ReadKey))))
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
            foreach (var instruction in AimSpeech.Redirect(instructions, AimSpeech.ReadKey, AccessTools.Method(typeof(TargetSpeech), nameof(ReadKey))))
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
            if (Stays(current, pos.x, pos.y, current.Instructions == instructions, "PickTarget")) return;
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
            if (current.Locked != null && current.Locked != Look.bLocked)
            {
                current.Locked = Look.bLocked;
                SayLock(current, "Looker");
            }
            var pos = buffer.focusPosition;
            var obj = Look.lookingAt;
            if (Stays(current, pos.x, pos.y, current.Object == obj, "Looker")) return;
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
            // The first reading ends with the lock, so that the target is heard before it.
            bool? locked = current.Introduction == null ? null : current.Locked;
            current.Introduction = null;
            GameManager.Instance.uiQueue.queueTask(() =>
            {
                if (session == current && GameManager.Instance.CurrentGameView == view)
                    SpeechWish.Announce(locked == null ? text : Join(text, AimSpeech.Lock(locked.Value)), true);
            });
        }
    }
}
