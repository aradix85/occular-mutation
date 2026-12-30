using System;
using Qud.API;
using XRL;
using XRL.World;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // A target of the locator: a thing, a square, or a place in another zone.
    internal sealed class Destination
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
            if (at?.ParentZone == from?.ParentZone && (Known || NearbyNavigation.Walking() || (at.IsVisible() && at.IsLit() && Object.IsVisible()))) ObjectCell = Goal = at;
        }

        public bool Available(Cell from) => Player == The.Player && (Goal == null ? from?.ParentZone.IsWorldMap() == false
            : from?.ParentZone == Goal.ParentZone && (Object == null || (Object.IsValid() && Object.CurrentCell == ObjectCell)));

        public string Report(Cell from) => Goal == null ? Name : Distance(from) > 0 && Distance(from) <= Radius
            ? Join(_S("WithinReach", Name), Bearing(from)) : Name + ", " + Bearing(from);

        public string Arrival(Cell from) => Join(_S("Arrived"), Report(from), Hint);

        public bool Same(Destination other) => other != null &&
            (Object != null ? Object == other.Object : Note != null ? Note == other.Note : Kind == other.Kind && Goal == other.Goal && Name == other.Name);
    }
}
