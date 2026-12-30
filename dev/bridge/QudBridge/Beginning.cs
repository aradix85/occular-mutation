// From the main menu into a game: the steps of a player who picks a ready-made character.
using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleLib.Console;
using UnityEngine;
using XRL.CharacterBuilds;
using XRL.CharacterBuilds.Qud;

namespace QudBridge
{
    internal static class Beginning
    {
        private static readonly Queue<Func<bool>> steps = new Queue<Func<bool>>(); // each is tried until it says yes
        private static float next;

        private static T Module<T>() where T : AbstractEmbarkBuilderModule =>
            GameManager.Instance.gameObject.GetComponent<EmbarkBuilder>()?.GetModule<T>();

        // "SEED,MODE,PRESET": the same seed gives the same world. A mode or preset left out is Roleplay, the first preset.
        public static object Start(string argument)
        {
            string[] words = (argument + ",,").Split(',');
            string mode = words[1] == "" ? "Roleplay" : words[1];
            Add(() =>
            {
                if (!(Qud.UI.UIManager.instance.currentWindow is Qud.UI.MainMenu)) return false; // with many mods the menu listens later than its view is there
                ConsoleLib.Console.Keyboard.PushMouseEvent("Pick:New Game");
                return true;
            });
            Add(() =>
            {
                var modes = Module<QudGamemodeModule>();
                if (modes == null) return false;
                modes.builder.info.GameSeed = words[0];
                modes.SelectMode(mode);
                return true;
            });
            Add(() => { Module<QudChartypeModule>().selectType("Pregen"); return true; });
            Add(() =>
            {
                var presets = Module<QudPregenModule>();
                presets.SelectPregen(words[2] == "" ? presets.pregens.Keys.First() : words[2]);
                return true;
            });
            Add(() => { Module<QudPregenModule>().builder.exitWithInfo(); return true; });
            return "begun";
        }

        private static void Add(Func<bool> step) => steps.Enqueue(step);

        public static void Tick()
        {
            if (steps.Count == 0 || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1;
            try
            {
                if (steps.Peek()()) steps.Dequeue();
            }
            catch
            {
                steps.Clear(); // a mode or preset that is not there would fail again every second
                throw;
            }
        }
    }
}
