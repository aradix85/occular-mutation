using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;

namespace OccularMutation
{
    // What Enter does at a target of the locator.
    internal static class NearbyUse
    {
        // What Space does next to it is Qud's own rule; a loose thing is picked up.
        internal static bool Can(Destination target) => target.Kind != Kind.Tutorial && target.Object != null &&
            (NearbyKinds.IsLoose(target.Object) || SmartUse.CanPlayerSmartUse(target.Object, 100));

        internal static void Start(Destination target)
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

        internal static void LookAt(GameObject player, Cell cell)
        {
            if (!TutorialManager.AllowCommand("CmdLook")) return;
            if (player.GetTotalConfusion() > 0) ConsoleLib.Console.Keyboard.PushCommand("CmdLook");
            else Look.ShowLooker(0, cell.X, cell.Y);
        }
    }
}
