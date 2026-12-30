using System;
using System.Collections.Generic;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using static OccularMutation.SpokenText;
using Band = OccularMutation.LightText.Band;
using static OccularMutation.Settings;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // How far the player can see before darkness, and what gives the light. This reads the game's own light map,
    // so torches, weather, night vision and blindness all count. Call it only after a redraw, which fills that map.
    internal static class LightSpeech
    {
        private const int SmallSpace = 10;

        internal sealed class Lamp
        {
            public GameObject Object;
            public Cell Cell;
            public int Distance;
            public string Describe(Cell from) => Named(Object) + ", " + ExplorationSpeech.Offset(Cell.X - from.X, Cell.Y - from.Y);
        }

        internal sealed class Reading
        {
            public Band Band;
            public int Reach;
            public bool Enclosed, Outside, Underground;
            public int Daylight; // what a storm leaves of it
            public string Source;
            public Lamp Over; // the nearest fixed light that reaches the player
            public List<Lamp> Distant = new List<Lamp>();
        }

        private static Band? lastBand;
        private static bool? lastUnderground;
        private static bool lastLamp;
        private static int? lastDaylight; // while last outdoors

        internal static void Reset()
        {
            lastBand = null;
            lastUnderground = null;
            lastLamp = false;
            lastDaylight = null;
        }

        internal static int TurnOfDay => Calendar.CurrentDaySegment / 10;

        internal static Reading Measure(Cell cell, GameObject player)
        {
            var zone = cell.ParentZone;
            var reading = new Reading { Reach = -1, Outside = zone.IsOutside(), Underground = zone.IsInside() && zone.Z > 10 };
            int daylight = reading.Outside ? Left(LightText.DaylightReach(TurnOfDay)) : 0;
            reading.Daylight = daylight;
            if (player.HasEffect<Blind>())
            {
                reading.Band = Band.Blind;
                return reading;
            }
            if (!cell.IsLit()) reading.Reach = 0;
            else
            {
                int longest = 0;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int squares = Lit(cell, dx, dy, out bool dark);
                        if (dx != 0 && dy != 0) squares = (int)Math.Round(squares * 1.4);
                        longest = Math.Max(longest, squares);
                        if (dark) reading.Reach = Math.Max(reading.Reach, squares);
                    }
                reading.Enclosed = longest <= SmallSpace;
                // Every direction can be dark right away while the player's own square is lit.
                if (reading.Reach == 0) reading.Reach = 1;
            }
            reading.Band = LightText.LightBand(reading.Reach, reading.Enclosed, lastBand);

            foreach (var lamp in Lamps(zone, cell))
            {
                if (lamp.Distance <= Radius(lamp.Object) && cell.IsLit() && zone.CalculateLOS(lamp.Cell, cell))
                {
                    if (reading.Over == null) reading.Over = lamp;
                }
                else if (lamp.Cell.IsVisible() && lamp.Cell.IsLit() && lamp.Object.IsVisible()) reading.Distant.Add(lamp);
            }
            // Daylight that reaches as far as the player sees needs no other explanation.
            if (reading.Reach != 0 && daylight < Math.Max(1, reading.Reach - 1)) reading.Source = Carried(player) ?? reading.Over?.Describe(cell) ?? Sight(cell);
            return reading;
        }

        private static readonly Daylight sun = new Daylight();

        // What is left of daylight in a storm that darkens it. Qud asks the same for its own light.
        private static int Left(int daylight)
        {
            var level = LightLevel.Light;
            GetAmbientLightEvent.Send(sun, "Daylight", ref level, ref daylight);
            return daylight;
        }

        // What daylight is about to do; nothing that shows while a storm darkens it.
        internal static string Forecast()
        {
            int daylight = LightText.DaylightReach(TurnOfDay);
            return Left(daylight) < daylight ? null : LightText.Forecast(TurnOfDay);
        }

        // Squares lit in one direction, and whether darkness rather than a wall or the zone edge ends them.
        private static int Lit(Cell cell, int dx, int dy, out bool dark)
        {
            dark = false;
            for (int step = 1; ; step++)
            {
                var next = cell.ParentZone.GetCell(cell.X + dx * step, cell.Y + dy * step);
                if (next == null) return step - 1;
                if (!next.IsLit())
                {
                    dark = true;
                    return step - 1;
                }
                if (next.IsOccluding()) return step;
            }
        }

        internal static ILightSource Source(GameObject obj) =>
            obj.GetPartDescendedFrom<ILightSource>(source => !source.IsDarkvision() && source.IsActive());

        private static int Radius(GameObject obj) => Source(obj)?.GetRadius() ?? 0;

        // Lights that stand or lie in the zone, nearest first. Creatures that glow are left to the creature announcements.
        private static List<Lamp> Lamps(Zone zone, Cell from)
        {
            var lamps = new List<Lamp>();
            foreach (var obj in zone.YieldObjects())
                if (obj.CurrentCell != null && obj.Render != null && obj.Render.Visible && !obj.IsCreature && Source(obj) != null)
                    lamps.Add(new Lamp { Object = obj, Cell = obj.CurrentCell, Distance = (int)Math.Ceiling(from.RealDistanceTo(obj.CurrentCell)) });
            lamps.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return lamps;
        }

        internal static string Named(GameObject obj) =>
            Clean(obj.GetDisplayName(Stripped: true, Short: true, BaseOnly: true));

        // The strongest light the player wears or holds.
        private static string Carried(GameObject player)
        {
            GameObject best = null;
            var equipped = player.GetEquippedObjects();
            if (equipped == null) return null;
            foreach (var obj in equipped)
                if (Source(obj) != null && (best == null || Radius(obj) > Radius(best))) best = obj;
            return best == null ? null : _S("YourLight", Named(best));
        }

        private static string Sight(Cell cell)
        {
            switch (cell.GetLight())
            {
                case LightLevel.Darkvision: return _S("YourNightVision");
                case LightLevel.Dimvision: return _S("YourDarkVision");
                case LightLevel.Radar:
                case LightLevel.LitRadar: return _S("YourRadar");
                default: return null;
            }
        }

        // The light and the time, whether or not they changed.
        internal static string Describe(Cell cell, GameObject player)
        {
            string period = LightText.Period(Calendar.GetTime());
            if (cell.ParentZone.IsWorldMap()) return SurroundingsText.Sentences(period);
            var now = Measure(cell, player);
            var lines = new List<string> { period, _S(now.Underground ? "Underground" : now.Outside ? "Outdoors" : "Indoors"),
                LightText.LightLine(now.Band, now.Reach, now.Daylight > 0, now.Source) };
            if (now.Outside) lines.Add(Forecast());
            var equipped = player.GetEquippedObjects();
            if (equipped != null)
                foreach (var obj in equipped)
                    foreach (var part in obj.PartsList)
                        if (part is ILightSource source && !source.IsDarkvision())
                            lines.Add(source.IsActive() ? _S("LampIsLit", Named(obj), Count("Squares", source.GetRadius())) : _S("LampIsOut", Named(obj)));
            return SurroundingsText.Sentences(lines);
        }

        // What changed about the light since the last call.
        internal static void Changes(Cell cell, GameObject player, SightText.Memory memory, long turn, List<string> lines)
        {
            var now = Measure(cell, player);
            if (now.Underground && lastUnderground != true) lines.Add(_S("Underground"));
            else if (!now.Underground && lastUnderground == true) lines.Add(_S("AboveGround"));
            int clock = LightText.DaylightReach(TurnOfDay);
            bool nightfall = now.Outside && clock == 0 && lastDaylight > 0;
            bool firstLight = now.Outside && now.Daylight > 0 && lastDaylight == 0;
            bool changed = now.Band != lastBand || nightfall;
            if (nightfall) lines.Add(_S("Night"));
            else if (firstLight && now.Band < Band.Full) lines.Add(_S("FirstLight"));
            if (changed) lines.Add(LightText.LightLine(now.Band, now.Reach, now.Daylight > 0, now.Source));
            // While daylight is what the player sees by, say what it does next.
            if (now.Outside && now.Band != Band.Blind && (firstLight || (changed && now.Daylight > 0 && now.Source == null && now.Band < Band.Full)))
                lines.Add(Forecast());
            bool partial = now.Band == Band.Near || now.Band == Band.Dim;
            if (now.Over != null)
            {
                memory.InRange(now.Over.Object, turn);
                if (partial && !changed && !lastLamp && memory.Fresh(now.Over.Object, turn)) lines.Add(_S("LitBy", now.Over.Describe(cell)));
                if (partial) memory.Tell(now.Over.Object, turn);
            }
            if (now.Band == Band.Dark || partial)
            {
                int shown = 0;
                foreach (var lamp in now.Distant)
                {
                    memory.InRange(lamp.Object, turn);
                    if (shown == Number("MostFarLights") || !memory.Fresh(lamp.Object, turn)) continue;
                    memory.Tell(lamp.Object, turn);
                    lines.Add(_S("LightInTheDark", ExplorationSpeech.Offset(lamp.Cell.X - cell.X, lamp.Cell.Y - cell.Y), Named(lamp.Object)));
                    shown++;
                }
            }
            lastBand = now.Band;
            lastUnderground = now.Underground;
            lastLamp = now.Over != null;
            if (now.Outside) lastDaylight = clock;
        }
    }
}
