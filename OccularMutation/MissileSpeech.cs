using System;
using System.Collections.Generic;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Rules;
using XRL.World;
using XRL.World.Parts;
using static OccularMutation.SpokenText;

namespace OccularMutation
{
    // Firing and throwing use MissileWeapon.ShowPicker, a targeting loop separate
    // from PickTarget. It recomputes the line to the reticle every frame.
    [HarmonyPatch]
    internal static class MissileSpeech
    {
        internal const string View = "FireMissileWeapon";

        private sealed class Session
        {
            public string Introduction;
            // Beyond the middle range a throw can fall short; negative where there is none.
            public int Range, MidRange;
            public int X = int.MinValue, Y;
            public bool? Locked;
            // The last key pressed, until the picker has acted on it.
            public Keys Key;
        }

        private static volatile Session session;
        private static int throwing;

        [HarmonyPrefix, HarmonyPatch(typeof(Combat), nameof(Combat.ThrowWeapon))]
        private static void StartThrow() => throwing++;

        // The picker's lock, which it remembers from one shot to the next. For a confused player it does nothing.
        private static readonly FieldInfo lockActive = AccessTools.Field(typeof(MissileWeapon), "LockActive");

        private static bool? Locked => lockActive == null || The.Player.IsConfused ? (bool?)null : (bool)lockActive.GetValue(null);

        [HarmonyFinalizer, HarmonyPatch(typeof(Combat), nameof(Combat.ThrowWeapon))]
        private static void EndThrow() => throwing = Math.Max(0, throwing - 1);

        [HarmonyPrefix, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        private static void StartFire(int Range, GameObject Projectile, int MidRange)
        {
            // Firing passes the loaded projectile, or the shooter when the weapon has none; then the weapons are named.
            string item = Projectile == null || Projectile.IsPlayer() ? (throwing > 0 ? null : Weapons()) : Projectile.DisplayNameOnlyStripped;
            string action = Join(throwing > 0 ? "Throw" : "Fire", item);
            // Bows and guns report 999, Qud's unlimited range.
            session = new Session { Introduction = Join(action, Range < AimText.Unlimited ? "Range " + Range : null),
                Range = Range, MidRange = MidRange, Locked = Locked };
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        private static void EndFire() => session = null;

        private static string Weapons()
        {
            var weapons = The.Player?.GetMissileWeapons();
            if (weapons == null || weapons.Count == 0) return null;
            return string.Join(" and ", weapons.ConvertAll(weapon => weapon.DisplayNameOnlyStripped));
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        internal static IEnumerable<CodeInstruction> ObserveFire(IEnumerable<CodeInstruction> instructions)
        {
            var line = AccessTools.Method(typeof(Zone), nameof(Zone.Line),
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool) });
            return AimSpeech.Redirect(AimSpeech.Redirect(instructions, line, AccessTools.Method(typeof(MissileSpeech), nameof(AimLine))),
                AimSpeech.ReadKey, AccessTools.Method(typeof(MissileSpeech), nameof(ReadFireKey)));
        }

        private static Keys ReadFireKey(bool mapDirectionToArrows, bool pumpActions, bool wait)
        {
            var key = Keyboard.getvk(mapDirectionToArrows, pumpActions, wait);
            var current = session;
            if (current != null) current.Key = key;
            return key;
        }

        private static List<Point> AimLine(int fromX, int fromY, int x, int y, bool readOnly)
        {
            var points = Zone.Line(fromX, fromY, x, y, readOnly);
            var current = session;
            if (current == null) return points;
            var key = current.Key;
            current.Key = Keys.None;
            bool moved = x != current.X || y != current.Y;
            if (!moved && key == Keys.None) return points;
            current.X = x;
            current.Y = y;
            try
            {
                if (moved) Describe(current, points);
                else Unmoved(current, key);
            }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[OccularMutation] Aim description failed: " + error.Message); }
            return points;
        }

        // A key that left the cursor where it was: the lock was toggled, the creature it would have jumped to is out of range,
        // or the map ends there.
        private static void Unmoved(Session current, Keys key)
        {
            if (current.Locked != Locked)
            {
                current.Locked = Locked;
                Say(current, AimText.Toggled(current.Locked == true), false);
            }
            else if (AimSpeech.Moves(key)) Say(current, Join(BeyondRange(current, key), AimText.NotMoved), false);
        }

        private static string BeyondRange(Session current, Keys key)
        {
            var from = The.PlayerCell;
            if (current.Locked != true || from == null) return null;
            int direction = key - Keys.NumPad1;
            var creatures = new List<GameObject>();
            MissileWeapon.GetObjectListCone(current.X + direction % 3 - 1, current.Y + 1 - direction / 3, creatures, directions[direction]);
            var cell = creatures.Count == 0 ? null : creatures[0].CurrentCell;
            if (cell == null || Math.Max(Math.Abs(cell.X - from.X), Math.Abs(cell.Y - from.Y)) <= current.Range) return null;
            return "Out of range: " + creatures[0].DisplayNameOnlyStripped + ", " + ExplorationSpeech.Offset(cell.X - from.X, cell.Y - from.Y);
        }

        // In the order of the numpad keys.
        private static readonly string[] directions = { "sw", "s", "se", "w", null, "e", "nw", "n", "ne" };

        private static void Say(Session current, string text, bool withLock)
        {
            bool? locked = withLock ? current.Locked : null;
            GameManager.Instance.uiQueue.queueTask(() =>
            {
                if (session == current && GameManager.Instance.CurrentGameView == View)
                    SpeechWish.Announce(locked == null ? text : Join(text, AimSpeech.Lock(locked.Value)), true);
            });
        }

        private static void Describe(Session current, List<Point> points)
        {
            var player = The.Player;
            var from = player?.CurrentCell;
            var zone = from?.ParentZone;
            var cell = zone?.GetCell(current.X, current.Y);
            if (cell == null) return;
            int distance = Math.Max(0, points.Count - 1);
            string blockers = AimText.Path("In the way", AimSpeech.Seen(AimSpeech.Along(zone, points, 1, points.Count - 1), player));
            float cover = 0f;
            // The picker shows a confused player no cover.
            bool covered = distance > 0 && !player.IsConfused;
            if (covered)
            {
                var path = MissileWeapon.CalculateMissilePath(zone, from.X, from.Y, cell.X, cell.Y, IncludeStart: false,
                    IncludeCover: true, MapCalculated: true, Actor: player);
                // The first is the player's own square, as in the line.
                if (path?.Cover != null && path.Cover.Count > 0) cover = path.Cover[Math.Min(path.Cover.Count - 1, distance)];
            }
            string reach = distance > current.Range ? "Out of range" : current.MidRange >= 0 && distance > current.MidRange ? "May fall short" : null;
            string text = Join(current.Introduction, ExplorationSpeech.Offset(cell.X - from.X, cell.Y - from.Y), Aimed(cell, player),
                reach, blockers, covered ? CoverBand(cover) : null);
            // The first reading ends with the lock, so that the target is heard before it.
            bool first = current.Introduction != null;
            current.Introduction = null;
            Say(current, text, first);
        }

        internal static string Aimed(Cell cell, GameObject player)
        {
            if (cell == player.CurrentCell) return AimText.You;
            var target = cell.GetCombatTarget(player, IgnoreFlight: true, Phase: 5, AllowInanimate: false);
            if (target == null) return ExplorationSpeech.VisibleTile(cell);
            if (!AimSpeech.InView(target)) return AimSpeech.Sensed(target, player) ?? ExplorationSpeech.VisibleTile(cell);
            var description = target.GetPart<Description>();
            return Join(target.DisplayNameOnlyStripped, Clean(Strings.WoundLevel(target)), Clean(description?.GetFeelingDescription()),
                Clean(description?.GetDifficultyDescription()));
        }

        // The picker colours the path by cumulative cover with these thresholds.
        internal static string CoverBand(float cover) =>
            cover >= 1f ? "Blocked" : cover >= 0.8f ? "Heavy cover" : cover >= 0.5f ? "Partial cover" : cover >= 0.2f ? "Light cover" : "Clear shot";
    }
}
