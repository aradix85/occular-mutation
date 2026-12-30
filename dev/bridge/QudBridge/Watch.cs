// What fills the log. "say" and "queue" are the mod's words at the one place where they go to the screen reader; in a test game
// they stop there. "message", "popup", "float" (words over the
// map) and "view" are what a sighted player gets to see.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL;
using XRL.Core;
using XRL.UI;

namespace QudBridge
{
    [HasModSensitiveStaticCache]
    internal static class Watch
    {
        private static bool on;
        private static string view;

        // Runs when all mods are compiled, before the first of them speaks.
        [ModSensitiveCacheInit]
        public static void Begin()
        {
            if (on || !Server.Start()) return;
            on = true;
            // Errors that a trial brings about are not for the makers: Unity would send them.
            if (!Server.Own) UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
            Application.logMessageReceivedThreaded += (text, trace, kind) =>
            {
                if (kind != LogType.Log && kind != LogType.Warning) Log.Note("error", text + "\n" + trace);
                else if (text.StartsWith("MODERROR", StringComparison.Ordinal)) Log.Note("error", text);
            };
#if BUILD_2_0_211
            XRLCore.RegisterNewMessageLogEntryCallback(text => Log.Note("message", ConsoleLib.Console.ColorUtility.StripFormatting(text)));
#else
            XRLCore.RegisterNewMessageLogEntryCallback(entry => Log.Note("message", ConsoleLib.Console.ColorUtility.StripFormatting(entry.Text)));
#endif

            var harmony = new Harmony("QudBridge.Watch");
            HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(Watch), name);
            harmony.Patch(AccessTools.Method(typeof(ControlManager), "Update"), postfix: Mine(nameof(Tick)));
            harmony.Patch(AccessTools.Method(typeof(PopupMessage), nameof(PopupMessage.ShowPopup)), prefix: Mine(nameof(Popup)));
            // Every way to show words over the map ends in one of these two, after the game has seen to it that they are in sight.
            foreach (var (type, name) in new[] { (typeof(ParticleManager), "Add"), (typeof(CombatJuice), "floatingText") })
                harmony.Patch(AccessTools.GetDeclaredMethods(type).Where(method => method.Name == name)
                    .OrderBy(method => method.GetParameters().Length).Last(), prefix: Mine(nameof(Float))); // the others call that one

            foreach (var method in AccessTools.GetDeclaredMethods(typeof(ControlManager)).Where(method => method.Name.StartsWith("GetButton", StringComparison.Ordinal))) // the others ask InFront's flag already
                harmony.Patch(method, transpiler: Mine(nameof(AskGame)));

            var speech = AccessTools.TypeByName("OccularMutation.SpeechProbe");
            if (speech == null)
            {
                Log.Note("error", "Occular Mutation is not there, or did not compile: nothing that it says will be in this log. Player.log has the reason.");
                return;
            }
            harmony.Patch(AccessTools.Method(speech, "Speak"), prefix: Mine(nameof(Speak)));
            if (!Server.Silent) return;
            harmony.Patch(AccessTools.Method(speech, "Load"), prefix: Mine(nameof(Skip)));
            harmony.Patch(AccessTools.Constructor(speech), prefix: Mine(nameof(Skip)));
        }

        private static IEnumerable<CodeInstruction> AskGame(IEnumerable<CodeInstruction> code) =>
            code.MethodReplacer(AccessTools.PropertyGetter(typeof(Application), nameof(Application.isFocused)), AccessTools.Method(typeof(Watch), nameof(InFront)));

        private static bool InFront() => XRLCore.bThreadFocus;

        private static bool Skip() => false;

        private static bool Speak(string phrase, bool interrupt)
        {
            Log.Note(interrupt ? "say" : "queue", phrase);
            return !Server.Silent;
        }

        private static void Popup(string title, string message) =>
            Log.Note("popup", ConsoleLib.Console.ColorUtility.StripFormatting(title + "\n" + message).Trim());

        private static void Float(object[] __args)
        {
            string text = ConsoleLib.Console.ColorUtility.StripFormatting(__args.OfType<string>().First());
            if (text.Count(char.IsLetter) > 2) Log.Note("float", text); // sparks and smoke are drawn with single characters
        }

        private static void Tick()
        {
            // Else the game stands still, and the bridge with it, while the player is in another window to ask something.
            Application.runInBackground = true;
            string now = GameManager.Instance?.CurrentGameView;
            if (now != view) Log.Note("view", view = now);
            Keys.Tick();
            Beginning.Tick();
            Server.Tick();
        }
    }
}
