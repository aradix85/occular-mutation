using System;
using System.Collections.Generic;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The locator follows the layout other screen reader mods use: Page Up and Page Down step
    // through nearby targets, Ctrl with them changes the category, Home toggles walking guidance,
    // End speaks the way to the target, and Delete autowalks. Enter autowalks and does there what fits, on the map as in the menu
    // that F3 makes of the list. Insert is left to screen readers.
    [HarmonyPatch(typeof(CommandEvent), nameof(CommandEvent.Send), new[] { typeof(GameObject), typeof(string),
        typeof(GameObject), typeof(Cell), typeof(int), typeof(bool), typeof(bool), typeof(GameObject) })]
    internal static class NearbyNavigation
    {
        internal const string MenuCommand = "OccularMutationNearby";
        internal static readonly string[] SpeechOnlyCommands =
        {
            "OccularMutationNext", "OccularMutationPrevious", "OccularMutationNextCategory", "OccularMutationPreviousCategory", "OccularMutationGuide", "OccularMutationWhere"
        };

        private sealed class Destination
        {
            public string Name, Hint;
            public Kind Kind;
            public Cell Goal, ObjectCell;
            // A place on the journal's map, and which edge of this zone leads there.
            public JournalMapNote Note;
            public string Edge;
            public GameObject Object, Player;
            public int Radius;
            // Qud itself keeps track of it out of sight: one of its points of interest.
            public bool Known;

            public bool Navigable => Goal != null;
            public int Distance(Cell from) => Goal == null ? 0 : Math.Max(Math.Abs(Goal.X - from.X), Math.Abs(Goal.Y - from.Y));
            public string Bearing(Cell from) => ExplorationSpeech.Offset(Goal.X - from.X, Goal.Y - from.Y);

            // Creatures move; follow them while they stay in view, or while Qud walks to them. A marked place lies elsewhere from every zone.
            public void Refresh(Cell from)
            {
                if (Note != null && from != null && !from.ParentZone.IsWorldMap()) (Name, Edge) = WorldMapSpeech.From(from.ParentZone, Note);
                if (Object?.IsCreature != true || !Object.IsValid()) return;
                var at = Object.CurrentCell;
                if (at?.ParentZone == from?.ParentZone && (Known || Walking() || (at.IsVisible() && at.IsLit() && Object.IsVisible()))) ObjectCell = Goal = at;
            }

            public bool Available(Cell from) => Player == The.Player && (Goal == null ? from?.ParentZone.IsWorldMap() == false
                : from?.ParentZone == Goal.ParentZone && (Object == null || (Object.IsValid() && Object.CurrentCell == ObjectCell)));

            public string Report(Cell from) => Goal == null ? Name : Distance(from) > 0 && Distance(from) <= Radius
                ? Join(_S("WithinReach", Name), Bearing(from)) : Name + ", " + Bearing(from);

            public string Arrival(Cell from) => Join(_S("Arrived"), Report(from), Hint);

            public bool Same(Destination other) => other != null &&
                (Object != null ? Object == other.Object : Note != null ? Note == other.Note : Kind == other.Kind && Goal == other.Goal && Name == other.Name);
        }

        private static volatile Destination tracked;
        private static Destination selected;
        private static Destination offered;
        // What Enter is on its way to use, and the edge of the zone it walks to.
        private static Destination errand;
        private static string edge;
        private static int category;
        private static DateTime walkInterrupted;

        [HarmonyPatch(typeof(JoppaTutorial.FightSnapjaw), nameof(JoppaTutorial.FightSnapjaw.AllowCommand))]
        internal static class InspectionCommand
        {
            [HarmonyPrefix]
            private static bool Allow(JoppaTutorial.FightSnapjaw __instance, string id, ref bool __result)
            {
                if (__instance.step != 200 || (id != MenuCommand && id != "Command:" + MenuCommand)) return true;
                // In this lesson the nearby menu only offers the required Look action.
                __result = true;
                return false;
            }
        }

        // Autowalk stops on any key, Delete included; remembering when lets Delete stop a walk rather than restart it.
        [HarmonyPatch]
        internal static class WalkInterrupted
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var method in typeof(AutoAct).GetMethods())
                    if (method.Name == nameof(AutoAct.Interrupt)) yield return method;
            }

            [HarmonyPrefix]
            private static void Note()
            {
                if (!Walking()) return;
                walkInterrupted = DateTime.UtcNow;
                errand = null;
            }
        }

        // A lesson can clear a walk that was paused to pick something up. Qud then still reports the paused part as movement.
        internal static bool Walking() => AutoAct.IsActive() && AutoAct.IsAnyMovement();

        // Qud's tutorial refuses unfamiliar commands during some lessons; reading the map is always allowed.
        [HarmonyPatch(typeof(TutorialManager), nameof(TutorialManager.AllowCommand))]
        internal static class ReadOnlyCommands
        {
            private static readonly HashSet<string> allowed = new HashSet<string>(SpeechOnlyCommands)
                { "OccularMutationStatus", "OccularMutationSurroundings", "OccularMutationScan", "OccularMutationCreatures", "OccularMutationToggleSounds", "OccularMutationDetail",
                    "OccularMutationDescribe", "OccularMutationLight", "OccularMutationAbilities" };
            private static readonly System.Reflection.FieldInfo instance = AccessTools.Field(typeof(TutorialManager), "instance");
            private static readonly System.Reflection.FieldInfo showingPopup = AccessTools.Field(typeof(TutorialManager), "ShowingPopup");

            [HarmonyPrefix]
            private static bool Allow(string Command, ref bool __result)
            {
                string id = Command != null && Command.StartsWith("Command:", StringComparison.Ordinal) ? Command.Substring(8) : Command;
                if (id == null || !allowed.Contains(id)) return true;
                var manager = instance?.GetValue(null);
                if (manager != null && showingPopup?.GetValue(manager) is bool showing && showing) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPrefix]
        private static bool Open(GameObject Actor, string Command, ref bool __result)
        {
            if (Command == null || !Command.StartsWith("OccularMutation", StringComparison.Ordinal) || Actor != The.Player) return true;
            var from = Actor.CurrentCell;
            switch (Command)
            {
                case MenuCommand: if (from != null) Choose(Actor, from); break;
                case "OccularMutationNext": if (from != null) Step(Actor, from, 1); break;
                case "OccularMutationPrevious": if (from != null) Step(Actor, from, -1); break;
                case "OccularMutationNextCategory": if (from != null) ChangeCategory(Actor, from, 1); break;
                case "OccularMutationPreviousCategory": if (from != null) ChangeCategory(Actor, from, -1); break;
                case "OccularMutationGuide": if (from != null) ToggleGuidance(Actor, from); break;
                case "OccularMutationWhere": if (from != null) Where(Actor, from); break;
                case "OccularMutationAutowalk": if (from != null) Autowalk(Actor, from, act: false); break;
                case "OccularMutationAct": if (from != null) Autowalk(Actor, from, act: true); break;
                default: return true;
            }
            __result = true;
            return false;
        }

        private static string ListName(Cell from) => _S("List." + (from.ParentZone.IsWorldMap() ? Kind.Place : NearbyKinds.Lists[category]));

        private static string NothingFound(Cell from) => _S("NothingFound", ListName(from));

        private static List<Destination> All(GameObject player, Cell from)
        {
            if (from.ParentZone.IsWorldMap()) return WorldPlaces(from, player);
            var all = Find(from, player);
            all.AddRange(WorldMapSpeech.NearbyNotes(from.ParentZone).ConvertAll(note =>
                new Destination { Name = note.Name, Edge = note.Edge, Note = note.Note, Kind = Kind.Note, Player = player }));
            var lists = NearbyKinds.Lists;
            return all.FindAll(item => item.Kind == Kind.Tutorial || Array.IndexOf(lists, item.Kind) >= 0);
        }

        private static List<Destination> Current(List<Destination> all, Cell from)
        {
            var kind = NearbyKinds.Lists[category];
            return from.ParentZone.IsWorldMap() ? all : all.FindAll(item => item.Kind == kind || item.Kind == Kind.Tutorial);
        }

        private static string Entry(Destination item, Cell from, int index, int count) =>
            item.Report(from) + ", " + _S("Place", index + 1, count);

        private static void Step(GameObject player, Cell from, int direction)
        {
            var list = Current(All(player, from), from);
            if (list.Count == 0)
            {
                selected = null;
                Speak(NothingFound(from));
                return;
            }
            int index = list.FindIndex(item => item.Same(selected));
            // A new tutorial target comes up first, wherever the selection was.
            bool tutorial = list[0].Kind == Kind.Tutorial;
            if (tutorial && !list[0].Same(offered)) index = 0;
            else index = index < 0 ? (direction > 0 ? 0 : list.Count - 1) : (index + direction + list.Count) % list.Count;
            if (tutorial) offered = list[0];
            selected = list[index];
            Speak(Entry(selected, from, index, list.Count));
        }

        private static void ChangeCategory(GameObject player, Cell from, int direction)
        {
            var all = All(player, from);
            bool world = from.ParentZone.IsWorldMap();
            // Past the empty lists; the target of a tutorial is in all of them.
            if (!world && !all.Exists(item => item.Kind != Kind.Tutorial))
            {
                selected = all.Count > 0 ? all[0] : null;
                Speak(selected == null ? _S("NothingInAnyList") : Entry(selected, from, 0, 1));
                return;
            }
            var lists = NearbyKinds.Lists;
            if (!world)
                do category = (category + direction + lists.Length) % lists.Length;
                while (!all.Exists(item => item.Kind == lists[category]));
            var list = Current(all, from);
            selected = list.Count > 0 ? list[0] : null;
            Speak(list.Count == 0 ? NothingFound(from) : Join(_S("ListFound", ListName(from), list.Count), Entry(selected, from, 0, list.Count)));
        }

        private static bool Still(Destination target, Cell from)
        {
            target?.Refresh(from);
            return target?.Available(from) == true;
        }

        // The selection, or the first entry of the category when nothing is selected yet.
        private static Destination Target(GameObject player, Cell from)
        {
            if (Still(selected, from)) return selected;
            var list = Current(All(player, from), from);
            selected = list.Count > 0 ? list[0] : null;
            return selected;
        }

        private static void ToggleGuidance(GameObject player, Cell from)
        {
            var current = tracked;
            if (current != null && current.Available(from) && (selected == null || current.Same(selected)))
            {
                tracked = null;
                Speak(_S("GuidanceStopped"));
                return;
            }
            var target = Target(player, from);
            if (target == null) { Speak(NothingFound(from)); return; }
            Guide(target, from, false);
        }

        private static void Where(GameObject player, Cell from)
        {
            var current = tracked;
            if (Still(current, from)) Speak(current.Report(from));
            else if (Still(selected, from)) Speak(selected.Report(from));
            else Speak(TutorialSpeech.Guidance(from) ?? NothingSelected());
        }

        private static string NothingSelected()
        {
            string key = KeyNames.For("OccularMutationNext");
            return Join(_S("NothingSelected"), string.IsNullOrEmpty(key) ? null : _S("ChoosesTarget", key));
        }

        private static void Autowalk(GameObject player, Cell from, bool act)
        {
            if (Walking())
            {
                AutoAct.Interrupt();
                Speak(_S("AutowalkStopped"));
                return;
            }
            if ((DateTime.UtcNow - walkInterrupted).TotalMilliseconds < 400)
            {
                Speak(_S("AutowalkStopped"));
                return;
            }
            errand = null;
            // Only what was chosen is used, never the next best.
            if (act)
            {
                if (Still(selected, from)) Act(selected, from);
                else Speak(selected == null ? NothingSelected() : _S("NotHere", selected.Name));
                return;
            }
            var target = Target(player, from);
            if (target == null) { Speak(NothingFound(from)); return; }
            Guide(target, from, true);
        }

        private static bool AtEdge(Cell from, string side) => side == "north" ? from.Y == 0 : side == "south" ? from.Y == from.ParentZone.Height - 1
            : side == "west" ? from.X == 0 : from.X == from.ParentZone.Width - 1;

        private static string EdgeReached(string side) => _S("AtTheEdge", _S(side));

        private static void Guide(Destination target, Cell from, bool walk)
        {
            if (!target.Navigable)
            {
                if (!walk || target.Edge == null) Speak(target.Name);
                else if (AtEdge(from, target.Edge)) Speak(EdgeReached(target.Edge));
                else
                {
                    edge = target.Edge;
                    ConsoleLib.Console.Keyboard.PushCommand("CmdMoveFar" + edge.Substring(0, 1).ToUpperInvariant());
                    Speak(Join(_S("AutowalkToEdge", _S(edge)), target.Name));
                }
                return;
            }
            if (target.Distance(from) <= target.Radius) { tracked = null; Speak(Join(target.Report(from), target.Hint)); return; }
            tracked = target;
            if (walk)
            {
                // Use the same entry point and avoidance reset as Qud's Backspace menu.
                bool creature = target.Object?.IsCreature == true;
                XRLCore.Core.PlayerAvoid.Clear();
                new PointOfInterest { DisplayName = target.Name, Object = creature ? target.Object : null,
                    Location = creature ? null : target.Goal.Location, Radius = target.Radius }.NavigateTo(target.Player);
            }
            Speak(Join(_S(walk ? "Autowalk" : "GuidanceOn"), target.Report(from)));
        }

        private static void Choose(GameObject player, Cell from)
        {
            if (TutorialManager.currentStep is JoppaTutorial.FightSnapjaw inspection && inspection.step == 200 &&
                inspection.snapjaw?.CurrentCell is Cell seen && seen.ParentZone == from.ParentZone)
            {
                string entry = _S("LookAt", inspection.snapjaw.DisplayNameOnlyStripped, ExplorationSpeech.Offset(seen.X - from.X, seen.Y - from.Y));
                if (Popup.PickOption(_S("NearbyDestinations"), Options: new[] { entry }, AllowEscape: true, ForceNewPopup: true) == 0)
                    LookAt(player, seen);
                return;
            }
            var choices = Current(All(player, from), from);
            var labels = choices.ConvertAll(item => item.Report(from));
            if (tracked != null && tracked.Available(from)) labels.Add(_S("StopGuidanceTo", tracked.Name));
            if (labels.Count == 0)
            {
                Popup.Show(NothingFound(from));
                return;
            }
            int chosen = Popup.PickOption(ListName(from), Options: labels, AllowEscape: true, ForceNewPopup: true,
                DefaultSelected: Math.Max(0, choices.FindIndex(item => item.Same(selected))));
            from = player.CurrentCell;
            if (chosen < 0) return;
            if (chosen == choices.Count)
            {
                tracked = null;
                Speak(_S("GuidanceStopped"));
                return;
            }
            selected = choices[chosen];
            Act(selected, from);
        }

        // Go there and do what fits. What Space does next to it is Qud's own rule; a loose thing is picked up.
        private static void Act(Destination target, Cell from)
        {
            if (target.Kind == Kind.Enemy) { LookAt(target.Player, target.ObjectCell); return; }
            bool use = target.Kind != Kind.Tutorial && target.Object != null &&
                (NearbyKinds.IsLoose(target.Object) || SmartUse.CanPlayerSmartUse(target.Object, 100));
            if (use) target.Radius = Math.Min(target.Radius, 1);
            if (use && target.Distance(from) <= target.Radius)
            {
                Use(target);
                target.Player.ForfeitTurn(EnergyNeutral: true);
                return;
            }
            Guide(target, from, true);
            if (use) errand = target;
        }

        private static void Use(Destination target)
        {
            AutoAct.Setting = "";
            AutoAct.Action = new Using { Target = target };
        }

        // An action of Qud's own kind, so that it falls where any action of the player falls in a turn.
        private sealed class Using : OngoingAction
        {
            public Destination Target;

            // Qud walks past an enemy in view to use something as well; the walk there has stopped for it already.
            public override bool ShouldHostilesInterrupt() => false;

            // The use can start an action itself, such as taking everything from a chest. It finds the place free, and the
            // setter then hands it over as what comes next.
            public override void Complete()
            {
                AutoAct.Setting = "";
                AutoAct.Action = null;
                Do();
                AutoAct.Action = this;
            }

            private void Do()
            {
                if (NearbyKinds.IsLoose(Target.Object)) The.Player.FireEvent(Event.New("CommandTakeObject", "Object", Target.Object));
                else SmartUse.PlayerPerformSmartUse(Target.Object, 100);
            }
        }

        private static void LookAt(GameObject player, Cell cell)
        {
            if (!TutorialManager.AllowCommand("CmdLook")) return;
            if (player.GetTotalConfusion() > 0) ConsoleLib.Console.Keyboard.PushCommand("CmdLook");
            else Look.ShowLooker(0, cell.X, cell.Y);
        }

        // Everything the player can see in the zone, plus remembered doors, stairs and containers.
        private static List<Destination> Find(Cell from, GameObject player)
        {
            var result = new List<Destination>();
            var zone = from.ParentZone;
            var marked = TutorialSpeech.MapDestination;
            var chest = (TutorialManager.currentStep as JoppaTutorial.MoveToChest)?.chest;
            Destination tutorial = null;
            // Next to the stairs the lesson points at the Ascend button instead of the map.
            if (marked == null && TutorialManager.currentStep is JoppaTutorial.ExploreStairs climb && climb.stairsUp?.CurrentCell is Cell stairs &&
                stairs.ParentZone == zone && stairs.IsExplored()) marked = stairs;
            if (marked?.ParentZone == zone)
            {
                var at = chest?.CurrentCell;
                bool chestLesson = at?.ParentZone == zone && Math.Max(Math.Abs(at.X - marked.X), Math.Abs(at.Y - marked.Y)) <= 1;
                tutorial = new Destination { Name = _S(!chestLesson ? "TutorialTarget" : at == marked ? "TutorialChest" : "TutorialChestApproach"),
                    Kind = Kind.Tutorial, Goal = marked, Player = player, Object = chestLesson ? chest : null, ObjectCell = chestLesson ? at : null,
                    Radius = chestLesson && at == marked ? 1 : 0 };
                string edge = TutorialSpeech.MapEdge;
                if (edge != null)
                {
                    tutorial.Name = _S("TutorialTargetAtEdge", _S(edge));
                    tutorial.Hint = _S("WalkIntoNextArea", _S(edge));
                }
                var fight = TutorialManager.currentStep as JoppaTutorial.FightSnapjaw;
                if (fight?.step >= 200 && fight.step <= 400 && fight.snapjaw?.CurrentCell == marked)
                {
                    tutorial.Name = fight.snapjaw.DisplayNameOnlyStripped;
                    tutorial.Object = fight.snapjaw;
                    tutorial.ObjectCell = marked;
                    tutorial.Radius = 1;
                }
            }
            var listed = new HashSet<GameObject>();
            if (tutorial?.Object != null) listed.Add(tutorial.Object);
            var points = GetPointsOfInterestEvent.GetFor(player);
            if (points != null)
                foreach (var point in points)
                {
                    var obj = point.Object;
                    var cell = point.Location == null ? obj?.CurrentCell : zone.GetCell(point.Location);
                    if (cell?.ParentZone != zone) continue;
                    if (obj == player || (obj != null && (obj.CurrentCell?.ParentZone != zone || !listed.Add(obj)))) continue;
                    string name = Clean(point.DisplayName);
                    result.Add(new Destination { Name = Join(obj == null ? name : NearbyKinds.Name(obj, player, name), Clean(point.Explanation)),
                        Kind = obj == null ? Kind.Note : NearbyKinds.Of(obj, player) ?? Kind.Thing, Known = true,
                        Goal = cell, ObjectCell = obj?.CurrentCell, Object = obj, Player = player,
                        Radius = Math.Max(obj?.IsCreature == true ? 1 : 0, point.GetAppropriateRadius(player)) });
                }
            for (int y = 0; y < zone.Height; y++)
            for (int x = 0; x < zone.Width; x++)
            {
                var cell = zone.GetCell(x, y);
                if (cell == null || !cell.IsExplored()) continue;
                foreach (var obj in cell.Objects)
                {
                    if (obj == player || listed.Contains(obj) || obj.Render == null) continue;
                    var kind = NearbyKinds.Of(obj, player);
                    if (kind == null || !Seen(cell, obj, obj.IsCreature || NearbyKinds.IsLoose(obj))) continue;
                    result.Add(new Destination { Name = NearbyKinds.Name(obj, player, obj.DisplayNameOnlyStripped), Kind = kind.Value, Player = player, Object = obj,
                        Goal = cell, ObjectCell = cell, Radius = NearbyKinds.IsLoose(obj) || NearbyKinds.IsStairs(obj) ? 0 : 1 });
                }
            }
            result.Sort((a, b) =>
            {
                int order = a.Distance(from).CompareTo(b.Distance(from));
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            // Of a field of plants, a pool or a chasm the nearest square is as good as any.
            var plenty = new HashSet<string>();
            result.RemoveAll(item => (item.Kind == Kind.Supply || NearbyKinds.IsShaft(item.Object)) && !plenty.Add(item.Name));
            if (tutorial != null) result.Insert(0, tutorial);
            return result;
        }

        // Moving things count only while in view; fixtures stay listed once their square has been seen.
        internal static bool Seen(Cell cell, GameObject obj, bool needsSight)
        {
            if (cell.IsVisible() && cell.IsLit()) return obj == null || obj.IsVisible();
            if (needsSight || !cell.IsExplored()) return false;
            return obj == null || (obj.Render?.Visible == true && obj.GetPart<XRL.World.Parts.Hidden>()?.Found != false);
        }

        private static List<Destination> WorldPlaces(Cell from, GameObject player)
        {
            var result = new List<Destination>();
            foreach (var place in WorldMapSpeech.Places(from.ParentZone, from))
            {
                var goal = from.ParentZone.GetCell(place.X, place.Y);
                if (goal == null) continue;
                result.Add(new Destination { Name = place.Name, Kind = Kind.Place, Goal = goal, Player = player,
                    Hint = WorldMapSpeech.ArrivalHint(place.Note) });
            }
            var marked = TutorialSpeech.MapDestination;
            if (marked != null && marked != from && marked.ParentZone == from.ParentZone)
            {
                var known = result.Find(place => place.Goal == marked);
                result.Remove(known);
                result.Insert(0, new Destination { Name = known == null ? _S("TutorialTarget") : _S("TutorialTargetAt", known.Name), Kind = Kind.Tutorial,
                    Goal = marked, Player = player, Hint = known?.Hint });
            }
            return result;
        }

        internal static bool Guiding(Cell from) => tracked?.Available(from) == true;

        internal static string Review(Cell from)
        {
            var target = tracked;
            return target != null && target.Available(from) ? target.Report(from) : null;
        }

        // While guiding, each manual step reads the remaining offset; the name was given when guidance started.
        internal static string OnTurn(Cell from, bool moved)
        {
            if (edge != null && (AtEdge(from, edge) || !Walking()))
            {
                string reached = AtEdge(from, edge) ? EdgeReached(edge) : null;
                edge = null;
                if (reached != null) return reached;
            }
            var target = tracked;
            if (target == null) return null;
            target.Refresh(from);
            if (!target.Available(from))
            {
                tracked = errand = null;
                // On the way Qud can already have picked it up from beside it, and says so.
                bool taken = target.Object != null && target.Kind != Kind.Creature && target.Object.CurrentCell == null;
                return target.Player != The.Player || taken ? null : _S("GuidanceEnded");
            }
            if (target.Distance(from) <= target.Radius)
            {
                tracked = null;
                if (errand != target) return target.Arrival(from);
                errand = null;
                Use(target);
                return null;
            }
            return moved && !Walking() ? target.Bearing(from) : null;
        }

        private static void Speak(string message) =>
            GameManager.Instance.uiQueue.queueTask(() => SpeechWish.Announce(message, true));
    }
}
