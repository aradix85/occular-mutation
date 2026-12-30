using System;
using System.Collections.Generic;
using HarmonyLib;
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
    [HasGameBasedStaticCache]
    internal static class NearbyNavigation
    {
        internal const string MenuCommand = "OccularMutationNearby";
        internal static readonly string[] SpeechOnlyCommands =
        {
            "OccularMutationNext", "OccularMutationPrevious", "OccularMutationNextCategory", "OccularMutationPreviousCategory", "OccularMutationGuide", "OccularMutationWhere"
        };

        [GameBasedStaticCache(CreateInstance = false)]
        private static volatile Destination tracked;
        [GameBasedStaticCache(CreateInstance = false)]
        private static Destination selected, offered;
        // What Enter is on its way to use, and the edge of the zone it walks to.
        [GameBasedStaticCache(CreateInstance = false)]
        private static Destination errand;
        [GameBasedStaticCache(CreateInstance = false)]
        private static string edge;
        private static int category;
        private static DateTime walkInterrupted;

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
                case "OccularMutationWhere": if (from != null) Where(from); break;
                case "OccularMutationAutowalk": if (from != null) Autowalk(Actor, from, act: false); break;
                case "OccularMutationAct": if (from != null) Autowalk(Actor, from, act: true); break;
                default: return true;
            }
            __result = true;
            return false;
        }

        private static string ListName(Cell from) => _S("List." + (from.ParentZone.IsWorldMap() ? Kind.Place : NearbyKinds.Lists[category]));

        private static string NothingFound(Cell from) => _S("NothingFound", ListName(from));

        private static List<Destination> Current(List<Destination> all, Cell from)
        {
            var kind = NearbyKinds.Lists[category];
            return from.ParentZone.IsWorldMap() ? all : all.FindAll(item => item.Kind == kind || item.Kind == Kind.Tutorial);
        }

        private static string Entry(Destination item, Cell from, int index, int count) =>
            item.Report(from) + ", " + _S("Place", index + 1, count);

        private static void Step(GameObject player, Cell from, int direction)
        {
            var list = Current(NearbyPlaces.All(player, from), from);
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
            var all = NearbyPlaces.All(player, from);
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
            var list = Current(NearbyPlaces.All(player, from), from);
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

        private static void Where(Cell from)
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
                new PointOfInterest
                {
                    DisplayName = target.Name, Object = creature ? target.Object : null,
                    Location = creature ? null : target.Goal.Location, Radius = target.Radius
                }.NavigateTo(target.Player);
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
                    NearbyUse.LookAt(player, seen);
                return;
            }
            var choices = Current(NearbyPlaces.All(player, from), from);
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

        // Go there and do what fits.
        private static void Act(Destination target, Cell from)
        {
            if (target.Kind == Kind.Enemy) { NearbyUse.LookAt(target.Player, target.ObjectCell); return; }
            bool use = NearbyUse.Can(target);
            if (use) target.Radius = Math.Min(target.Radius, 1);
            if (use && target.Distance(from) <= target.Radius)
            {
                NearbyUse.Start(target);
                target.Player.ForfeitTurn(EnergyNeutral: true);
                return;
            }
            Guide(target, from, true);
            if (use) errand = target;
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
                NearbyUse.Start(target);
                return null;
            }
            return moved && !Walking() ? target.Bearing(from) : null;
        }

        private static void Speak(string message) =>
            GameManager.Instance.uiQueue.queueTask(() => SpeechWish.Announce(message, true));
    }
}
