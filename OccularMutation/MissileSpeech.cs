using System;
using System.Collections.Generic;
using HarmonyLib;
using XRL;
using XRL.Rules;
using XRL.World;
using XRL.World.Parts;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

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
            public int Range;
            public int X = int.MinValue, Y;
            public bool Arrow;
        }

        private static volatile Session session;
        private static readonly System.Reflection.FieldInfo locked = AccessTools.Field(typeof(MissileWeapon), "LockActive");
        private static int throwing;

        [HarmonyPrefix, HarmonyPatch(typeof(Combat), nameof(Combat.ThrowWeapon))]
        private static void StartThrow() => throwing++;

        private const int UnlimitedRange = 999;

        [HarmonyFinalizer, HarmonyPatch(typeof(Combat), nameof(Combat.ThrowWeapon))]
        private static void EndThrow() => throwing = Math.Max(0, throwing - 1);

        [HarmonyPrefix, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        private static void StartFire(int Range, GameObject Projectile)
        {
            // Firing passes the loaded projectile, or the shooter when the weapon has none; then the weapons are named.
            string item = Projectile == null || Projectile.IsPlayer() ? (throwing > 0 ? null : Weapons()) : Projectile.DisplayNameOnlyStripped;
            string action = Join(_S(throwing > 0 ? "Throw" : "Fire"), item);
            // Bows and guns report 999, Qud's unlimited range.
            session = new Session { Introduction = Join(action, Range < UnlimitedRange ? _S("Range", Range) : null, TargetSpeech.Lock((bool)locked.GetValue(null))), Range = Range };
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        private static void EndFire() => session = null;

        private static string Weapons()
        {
            var weapons = The.Player?.GetMissileWeapons();
            if (weapons == null || weapons.Count == 0) return null;
            return Chain("And", weapons.ConvertAll(weapon => weapon.DisplayNameOnlyStripped));
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.ShowPicker))]
        internal static IEnumerable<CodeInstruction> ObserveFire(IEnumerable<CodeInstruction> instructions)
        {
            var line = AccessTools.Method(typeof(Zone), nameof(Zone.Line),
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool) });
            var observer = AccessTools.Method(typeof(MissileSpeech), nameof(AimLine));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(line)) instruction.operand = observer;
                yield return instruction;
            }
        }

        internal static void ArrowPressed()
        {
            if (session != null) session.Arrow = true;
        }

        private static List<Point> AimLine(int fromX, int fromY, int x, int y, bool readOnly)
        {
            var points = Zone.Line(fromX, fromY, x, y, readOnly);
            var current = session;
            if (current == null) return points;
            if (x == current.X && y == current.Y)
            {
                TargetSpeech.Stay(ref current.Arrow);
                return points;
            }
            current.Arrow = false;
            current.X = x;
            current.Y = y;
            try { Describe(current, points); }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[OccularMutation] Aim description failed: " + error.Message); }
            return points;
        }

        private static void Describe(Session current, List<Point> points)
        {
            var player = The.Player;
            var from = player?.CurrentCell;
            var zone = from?.ParentZone;
            var cell = zone?.GetCell(current.X, current.Y);
            if (cell == null) return;
            int distance = Math.Max(0, points.Count - 1);
            var blockers = new List<string>();
            // A confused player sees nobody marked, and no cover.
            bool clear = !player.IsConfused;
            for (int i = 1; clear && i < points.Count - 1; i++)
            {
                var step = zone.GetCell(points[i].X, points[i].Y);
                if (step == null || !step.IsVisible() || !step.IsLit()) continue;
                var obstacle = step.GetCombatTarget(player, IgnoreFlight: true, Phase: 5, AllowInanimate: false);
                if (obstacle != null && obstacle.IsVisible()) blockers.Add(obstacle.DisplayNameOnlyStripped);
            }
            float cover = 0f;
            if (distance > 0 && clear)
            {
                var path = MissileWeapon.CalculateMissilePath(zone, from.X, from.Y, cell.X, cell.Y, IncludeStart: false,
                    IncludeCover: true, MapCalculated: true, Actor: player);
                if (path?.Cover != null && path.Cover.Count > 0) cover = path.Cover[Math.Min(path.Cover.Count - 1, distance - 1)];
            }
            string text = Join(current.Introduction, ExplorationSpeech.Offset(cell.X - from.X, cell.Y - from.Y), Aimed(cell, player),
                distance > current.Range ? _S("OutOfRange") : null, blockers.Count == 0 ? null : _S("InTheWay", string.Join(", ", blockers)), distance > 0 && clear ? CoverBand(cover) : null);
            current.Introduction = null;
            GameManager.Instance.uiQueue.queueTask(() =>
            {
                if (session == current && GameManager.Instance.CurrentGameView == View) SpeechWish.Announce(text, true);
            });
        }

        // Who is aimed at on that square, as far as the player perceives anybody there. Qud passes over one that is camouflaged.
        internal static GameObject Target(Cell cell, GameObject player, Predicate<GameObject> sensed = null)
        {
            var target = cell.GetCombatTarget(player, IgnoreFlight: true, Phase: 5, AllowInanimate: false);
            if (target == null || target.HasProperty("HideCon")) return null;
            return (cell.IsLit() && target.IsVisible()) || sensed?.Invoke(target) == true ? target : null;
        }

        internal static string Aimed(Cell cell, GameObject player, Predicate<GameObject> sensed = null)
        {
            var target = Target(cell, player, sensed);
            if (target == null) return ExplorationSpeech.VisibleTile(cell);
            if (target == player) return _S("You");
            var description = target.GetPart<Description>();
            return Join(target.DisplayNameOnlyStripped, Clean(Strings.WoundLevel(target)), Clean(description?.GetFeelingDescription()),
                Clean(description?.GetDifficultyDescription()));
        }

        // The picker colours the path by cumulative cover with these thresholds.
        internal static string CoverBand(float cover) =>
            _S(cover >= 1f ? "NoShot" : cover >= 0.8f ? "HeavyCover" : cover >= 0.5f ? "PartialCover" : cover >= 0.2f ? "LightCover" : "ClearShot");
    }
}
