using System;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The wording and rules of light and time of day, like SurroundingsText without the game's types.
    internal static class LightText
    {
        internal enum Band { Blind, Dark, Near, Dim, Full }

        private const int NearReach = 10, DimReach = 40, Margin = 2;

        private static Band ReachBand(int reach) => reach <= 0 ? Band.Dark : reach <= NearReach ? Band.Near : reach <= DimReach ? Band.Dim : Band.Full;

        // How light it is. The reach is the number of squares lit before darkness, or less than zero when every direction
        // ends at a wall first. In a small space that says nothing about the light, so the previous band stays.
        internal static Band LightBand(int reach, bool enclosed, Band? previous)
        {
            bool known = previous.HasValue && previous.Value > Band.Dark;
            if (reach < 0) return enclosed && known ? previous.Value : Band.Full;
            var band = ReachBand(reach);
            if (!known || band == Band.Dark || band == previous.Value) return band;
            // Two squares past the edge of a band, so that flickering light doesn't repeat it.
            return band > previous.Value ? Max(previous.Value, ReachBand(reach - Margin)) : Min(previous.Value, ReachBand(reach + Margin));
        }

        private static Band Max(Band a, Band b) => a > b ? a : b;

        private static Band Min(Band a, Band b) => a < b ? a : b;

        internal static string LightLine(Band band, int reach, bool daylight, string source)
        {
            switch (band)
            {
                case Band.Blind: return _S("Blind");
                case Band.Dark: return _S("Darkness");
                case Band.Full: return _S(daylight ? "FullDaylight" : "WellLit");
            }
            if (reach < 0) return source == null ? _S("LitToTheWalls") : _S("LitToTheWallsBy", source);
            string line = _S(band == Band.Dim ? "Dim" : "DarkBeyond", Count("Squares", reach));
            return source == null ? line : _S("AndLitBy", line, source);
        }

        // Qud's daylight is a circle around the player that grows by a square each turn after dawn and shrinks again at dusk.
        internal static int DaylightReach(int turnOfDay)
        {
            if (turnOfDay < 250) return 0;
            if (turnOfDay < 913) return turnOfDay - 250;
            return Math.Max(0, 80 - (turnOfDay - 913));
        }

        // The turn at which daylight is wide enough to be called full, the last turn before it shrinks, and nightfall.
        private const int FirstLight = 251, FullDaylight = 293, DuskBegins = 913, Nightfall = 993;

        // The game's names for the parts of the day, in plain words.
        internal static string PlainTime(string period) => Find("Time." + period);

        internal static string Period(string period)
        {
            string plain = PlainTime(period);
            return plain == null ? period : _S("TimeInPlainWords", period, plain);
        }

        // What daylight is about to do outdoors, or null while nothing changes soon.
        internal static string Forecast(int turnOfDay)
        {
            if (turnOfDay > 150 && turnOfDay < FirstLight) return _S("FirstLightIn", In(FirstLight - turnOfDay));
            if (turnOfDay >= FirstLight && turnOfDay < FullDaylight) return _S("FullDaylightIn", In(FullDaylight - turnOfDay));
            if (turnOfDay > 900 && turnOfDay < DuskBegins)
                return _S("LightFailsIn", In(DuskBegins - turnOfDay), In(Nightfall - turnOfDay));
            return turnOfDay >= DuskBegins && turnOfDay < Nightfall ? _S("FullDarkIn", In(Nightfall - turnOfDay)) : null;
        }

        private static string In(int turns) => turns < 5 ? _S("InAFewTurns") : _S("InAboutTurns", Math.Max(10, (turns + 5) / 10 * 10));
    }
}
