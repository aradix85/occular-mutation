using System;
using System.Collections.Generic;
using XRL.World;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // What the lists of the locator are made of.
    internal static class NearbyPlaces
    {
        internal static List<Destination> All(GameObject player, Cell from)
        {
            if (from.ParentZone.IsWorldMap()) return WorldPlaces(from, player);
            var all = Find(from, player);
            all.AddRange(WorldMapSpeech.NearbyNotes(from.ParentZone).ConvertAll(note =>
                new Destination { Name = note.Name, Edge = note.Edge, Note = note.Note, Kind = Kind.Note, Player = player }));
            var lists = NearbyKinds.Lists;
            return all.FindAll(item => item.Kind == Kind.Tutorial || Array.IndexOf(lists, item.Kind) >= 0);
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
                tutorial = new Destination
                {
                    Name = _S(!chestLesson ? "TutorialTarget" : at == marked ? "TutorialChest" : "TutorialChestApproach"),
                    Kind = Kind.Tutorial, Goal = marked, Player = player, Object = chestLesson ? chest : null, ObjectCell = chestLesson ? at : null,
                    Radius = chestLesson && at == marked ? 1 : 0
                };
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
                    result.Add(new Destination
                    {
                        Name = Join(obj == null ? name : NearbyKinds.Name(obj, player, name), Clean(point.Explanation)),
                        Kind = obj == null ? Kind.Note : NearbyKinds.Of(obj, player) ?? Kind.Thing, Known = true,
                        Goal = cell, ObjectCell = obj?.CurrentCell, Object = obj, Player = player,
                        Radius = Math.Max(obj?.IsCreature == true ? 1 : 0, point.GetAppropriateRadius(player))
                    });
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
                        result.Add(new Destination
                        {
                            Name = NearbyKinds.Name(obj, player, obj.DisplayNameOnlyStripped), Kind = kind.Value, Player = player, Object = obj,
                            Goal = cell, ObjectCell = cell, Radius = NearbyKinds.IsLoose(obj) || NearbyKinds.IsStairs(obj) ? 0 : 1
                        });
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
                result.Add(new Destination
                {
                    Name = place.Name, Kind = Kind.Place, Goal = goal, Player = player,
                    Hint = WorldMapSpeech.ArrivalHint(place.Note)
                });
            }
            var marked = TutorialSpeech.MapDestination;
            if (marked != null && marked != from && marked.ParentZone == from.ParentZone)
            {
                var known = result.Find(place => place.Goal == marked);
                result.Remove(known);
                result.Insert(0, new Destination
                {
                    Name = known == null ? _S("TutorialTarget") : _S("TutorialTargetAt", known.Name), Kind = Kind.Tutorial,
                    Goal = marked, Player = player, Hint = known?.Hint
                });
            }
            return result;
        }
    }
}
