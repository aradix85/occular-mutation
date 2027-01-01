using System.Collections.Generic;
using XRL.World;
using XRL.World.Effects;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Creatures out of sight that the player hears, smells or senses. Qud draws them on the map: with their own picture
    // once the player knows what they are, before that as a question mark.
    internal static class SenseSpeech
    {
        internal static IEnumerable<(GameObject Creature, string How, bool Known)> Around(Cell cell, GameObject player)
        {
            foreach (var obj in cell.ParentZone.FastSquareSearch(cell.X, cell.Y, 80, "Brain"))
            {
                if (obj == player || obj.CurrentCell == null || (obj.IsVisible() && obj.CurrentCell.IsLit())) continue;
                var (how, known) = Perceived(obj, player);
                if (how != null) yield return (obj, how, known);
            }
        }

        private static (string How, bool Known) Perceived(GameObject obj, GameObject player)
        {
            string how = null;
            bool known = false;
            // Some are kept from these senses, and Qud then draws nothing.
            bool sharp = obj.CanHypersensesDetect();
            foreach (var effect in obj.Effects)
            {
                if (!sharp && !(effect is SenseRobotEffect)) continue;
                var (sense, identified) = Sense(effect, player);
                if (sense == null || (how != null && !identified)) continue;
                how = sense;
                known = identified;
            }
            return (how, known);
        }

        private static (string, bool) Sense(Effect effect, GameObject player)
        {
            switch (effect)
            {
                case HeightenedHearingEffect hearing when hearing.Listener == player: return (_S("Heard"), hearing.Identified);
                case HeightenedSmellEffect smell when smell.Smeller == player: return (_S("Smelled"), smell.Identified);
                case SensePsychicEffect mind when mind.Listener == player: return (_S("Sensed"), mind.Identified);
                case SenseRobotEffect machine when machine.Listener == player: return (_S("Sensed"), machine.Identified);
                default: return (null, false);
            }
        }

        // "snapjaw scavenger, heard, 4 west".
        internal static string Name(GameObject creature, string how, bool known, Cell from) =>
            Name(creature, how, known) + ", " + ExplorationSpeech.Offset(creature.CurrentCell.X - from.X, creature.CurrentCell.Y - from.Y);

        private static string Name(GameObject creature, string how, bool known) => (known ? creature.DisplayNameOnlyStripped : _S("Something")) + ", " + how;

        // The same without the place, for one at which the player aims; null when it is in sight or not perceived.
        internal static string Name(GameObject creature, GameObject player)
        {
            var (how, known) = Perceived(creature, player);
            return how == null || creature.IsVisible() ? null : Name(creature, how, known);
        }
    }
}
