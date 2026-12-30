using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using static OccularMutation.SpokenText;
using static OccularMutation.Settings;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HarmonyPatch(typeof(PlayerStatusBar), nameof(PlayerStatusBar.Update))]
    internal static class ExplorationSpeech
    {
        private static readonly int[] dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] dy = { -1, -1, 0, 1, 1, 1, 0, -1 };

        [HarmonyPostfix]
        private static void ReadCommands(PlayerStatusBar __instance)
        {
            var manager = GameManager.Instance;
            if (manager == null || manager.CurrentGameView != Options.StageViewID ||
                !UnityEngine.Application.isFocused) return;
            if (ControlManager.isCommandDown("OccularMutationToggleSounds", skipTutorialCheck: true))
            {
                bool enabled = !OwnOptions.MovementSounds;
                OwnOptions.Set(nameof(OwnOptions.MovementSounds), enabled ? "Yes" : "No");
                SpeechWish.Announce(_S(enabled ? "MovementSoundsOn" : "MovementSoundsOff"), true);
                return;
            }
            if (Down("OccularMutationDetail"))
            {
                SpeechWish.Announce(_S("SurroundingsLevel", _S("Detail." + SurroundingsSpeech.NextDetail())), true);
                return;
            }
            if (Down("OccularMutationAbilities"))
            {
                AbilitySpeech.Read();
                return;
            }
            string command = Down("OccularMutationStatus") ? "status" : Down("OccularMutationSurroundings") ? "adjacent"
                : Down("OccularMutationScan") ? "scan" : Down("OccularMutationCreatures") ? "creatures"
                : Down("OccularMutationDescribe") ? "describe" : Down("OccularMutationLight") ? "light" : null;
            if (command == null) return;
            string vitals = null, details = null;
            if (command == "status")
            {
                vitals = Hud(__instance.HPBar?.text?.text);
                details = Join(Hud(__instance.FoodStatusText?.text), Hud(__instance.XPBar?.text?.text), Hud(__instance.WeightText?.text),
                    Hud(__instance.TempText?.text), Hud(__instance.TimeText?.GetComponent<UITextSkin>()?.text), Figures(__instance));
            }

            manager.gameQueue.queueTask(() =>
            {
                var cell = The.PlayerCell;
                if (cell?.ParentZone == null || manager.CurrentGameView != Options.StageViewID) return;
                string text = command == "status" ? Join(Location(cell), vitals, Effects(The.Player), details)
                    : command == "adjacent" ? Adjacent(cell) : command == "scan" ? Scan(cell)
                    : command == "describe" ? SurroundingsSpeech.Describe(cell, The.Player) : command == "light" ? LightSpeech.Describe(cell, The.Player)
                    : Creatures(cell);
                manager.uiQueue.queueTask(() =>
                {
                    if (manager.CurrentGameView == Options.StageViewID) SpeechWish.Announce(text, true);
                });
            });
        }

        // These only read, so Qud's tutorial filter does not apply to them.
        private static bool Down(string command) => ControlManager.isCommandDown(command, skipTutorialCheck: true);

        internal static string Location(Cell cell, bool named = true)
        {
            var zone = cell.ParentZone;
            return Join(named ? Clean(zone.DisplayName) : null, _S("ColumnAndRow", cell.X + 1, cell.Y + 1),
                zone.IsWorldMap() ? WorldMapSpeech.Describe(cell) : null);
        }

        // The short figures of the status bar, such as "AV: 3" and "DV: 6".
        private static string Figures(PlayerStatusBar bar)
        {
            var figures = new List<string>();
            foreach (var block in bar.GetComponentsInChildren<StatusBarStatBlock>())
                foreach (var text in block.GetComponentsInChildren<UITextSkin>())
                    if (Clean(text.text).Length > 0) figures.Add(Clean(text.text).Replace(":", ""));
            return string.Join(", ", figures);
        }

        // Status bar text uses # for pounds, $ for drams and ø or ° for degrees.
        private static readonly (Regex Shown, string Id)[] figures =
        {
            (new Regex(@"^LVL:\s*(\d+)\s*Exp:\s*(\d+)\s*/\s*(\d+)$"), "Level"), (new Regex(@"^HP:\s*(\d+)\s*/\s*(\d+)$"), "Health"),
            (new Regex(@"^T:\s*(-?\d+)\s*[ø°]$"), "Temperature"), (new Regex(@"(\d+)\s*/\s*(\d+)#"), "Load"), (new Regex(@"(-?\d+)\$"), "Drams")
        };

        internal static string Hud(string text)
        {
            text = Clean(text);
            if (text.Length == 0) return text;
            foreach (var (shown, id) in figures) text = shown.Replace(text, found => _S(id, found.Groups[1], found.Groups[2], found.Groups[3]));
            return text.Trim().TrimEnd(',');
        }

        internal static List<string> EffectNames(GameObject player)
        {
            var names = new List<string>();
            if (player?.Effects == null) return names;
            foreach (var effect in player.Effects)
            {
                if (effect == null || effect.SuppressInStageDisplay() || effect.Duration <= 0) continue;
#if !BUILD_2_0_211
                if (!effect.Visible) continue; // the game keeps it out of its own list
#endif
                // Qud leaves these three out of the player's list, because it draws them on the player.
                string name = Clean(effect.GetDescription() ?? (effect is Burning || effect is Freezing || effect is Frozen ? effect.DisplayName : null));
                if (name.Length > 0 && !names.Contains(name)) names.Add(name);
            }
            return names;
        }

        internal static string Effects(GameObject player)
        {
            var names = EffectNames(player);
            return names.Count == 0 ? _S("NoEffects") : _S("Effects", string.Join(", ", names));
        }

        internal static string Offset(int x, int y) => SurroundingsText.Offset(x, y);

        internal static string VisibleTile(Cell cell) => TileName(cell, true);

        // The world map is drawn in full, so its terrain is named without a sight check.
        internal static string TileName(Cell cell, bool requireSight)
        {
            if (cell == null) return _S("ZoneEdge");
            if (requireSight && (!cell.IsVisible() || !cell.IsLit())) return Unseen(cell);
            var shown = cell.GetHighestRenderLayerObject(obj => (!requireSight || obj.IsVisible()) && obj.HasPart("Description") && !obj.IsPlayer());
            return shown == null ? _S("ClearSquare") : Clean(shown.DisplayName);
        }

        // Why a square can't be seen: nothing lights it, or something is in the way.
        private static string Unseen(Cell cell)
        {
            var from = The.PlayerCell;
            return _S(from != null && from.ParentZone == cell.ParentZone && !cell.IsLit() &&
                cell.ParentZone.CalculateLOS(from, cell.X, cell.Y) ? "DarkSquare" : "OutOfSight");
        }

        // All that Qud would list of a square, the uppermost first; where that is nothing, what is seen there.
        private static string Things(Cell cell)
        {
            if (cell == null || !cell.IsVisible() || !cell.IsLit()) return VisibleTile(cell);
            var names = cell.Objects.Where(obj => obj.HasPart("Description") && !obj.HasTag("Cosmetic") && obj.ShouldShowInNearbyItemsList())
                .OrderByDescending(obj => obj.Render?.RenderLayer ?? 0).Select(obj => Clean(obj.DisplayName)).Distinct().ToList();
            return names.Count == 0 ? VisibleTile(cell) : Chain("And", names);
        }

        private static string Adjacent(Cell cell)
        {
            var tiles = new string[dx.Length];
            for (int i = 0; i < tiles.Length; i++)
                tiles[i] = Compass(i) + ", " + Things(cell.ParentZone.GetCell(cell.X + dx[i], cell.Y + dy[i]));
            return string.Join(". ", tiles);
        }

        // Walk each compass line until something stops sight or movement.
        internal static string Scan(Cell cell)
        {
            var player = The.Player;
            var zone = cell.ParentZone;
            var lines = new string[dx.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                int open = 0;
                string end = _S("ZoneEdge");
                for (int step = 1; ; step++)
                {
                    var next = zone.GetCell(cell.X + dx[i] * step, cell.Y + dy[i] * step);
                    if (next == null) break;
                    if (!next.IsVisible() || !next.IsLit())
                    {
                        end = next.IsExplored() && next.IsSolidFor(player) ? Solid(next, player, false) : Unseen(next);
                        break;
                    }
                    var creature = next.GetCombatTarget(player, IgnoreFlight: true, AllowInanimate: false);
                    if (creature != null && creature.IsVisible())
                    {
                        end = creature.DisplayNameOnlyStripped;
                        break;
                    }
                    if (next.IsSolidFor(player))
                    {
                        end = Solid(next, player, true);
                        break;
                    }
                    open++;
                }
                lines[i] = ScanLine(Compass(i), open, end);
            }
            return string.Join(". ", lines);
        }

        private static string Compass(int way) => SurroundingsText.Capital(_S(SpaceText.Compass[way]));

        internal static string ScanLine(string direction, int open, string end) =>
            direction + ", " + (open == 0 ? end : _S("OpenThen", open, end));

        internal static string Solid(Cell cell, GameObject player, bool visible)
        {
            var solid = cell.GetSolidObjectsFor(player).Find(obj => obj != player && (!visible || obj.IsVisible()));
            return solid == null ? _S("BlockedSquare") : Clean(solid.DisplayName);
        }

        private static string Creatures(Cell cell)
        {
            int radius = Number("CreatureSquares");
            var player = The.Player;
            var nearby = cell.ParentZone.FastSquareVisibility(cell.X, cell.Y, radius, "Brain", player,
                VisibleToPlayerOnly: true, IncludeWalls: true, skip: player);
            var entries = new List<GameObject>(nearby);
            entries.RemoveAll(obj => obj.CurrentCell == null || !obj.CurrentCell.IsLit());
            entries.Sort((left, right) => left.DistanceTo(player).CompareTo(right.DistanceTo(player)));
            var lines = new List<string>();
            var target = Sidebar.CurrentTarget;
            if (target?.CurrentCell?.ParentZone == cell.ParentZone && target.IsVisible())
            {
                var about = target.GetPart<XRL.World.Parts.Description>();
                lines.Add(Join(_S("CurrentTarget", target.DisplayNameOnlyStripped), Clean(Strings.WoundLevel(target)), Clean(about?.GetFeelingDescription()), Clean(about?.GetDifficultyDescription()),
                    Offset(target.CurrentCell.X - cell.X, target.CurrentCell.Y - cell.Y)));
            }
            lines.Add(Count("CreaturesNear", entries.Count, radius));
            foreach (var obj in entries)
            {
                var description = obj.GetPart<XRL.World.Parts.Description>();
                lines.Add(Join(Clean(obj.DisplayName) + ", " + Offset(obj.CurrentCell.X - cell.X, obj.CurrentCell.Y - cell.Y),
                    Clean(Strings.WoundLevel(obj)), Clean(description?.GetFeelingDescription()),
                    obj.IsHostileTowards(player) ? Clean(description?.GetDifficultyDescription()) : null));
            }
            foreach (var (creature, how, known) in SenseSpeech.Around(cell, player)) lines.Add(SenseSpeech.Name(creature, how, known, cell));
            return string.Join(". ", lines) + ".";
        }
    }
}
