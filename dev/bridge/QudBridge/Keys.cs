// A keyboard of the bridge's own. Its keys go into Unity's input system like those of a real one, so the game's bindings, layers
// and repeats all apply. Screens that a mod draws itself read keys in the old way, through the game's queue: `old` serves those.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace QudBridge
{
    internal static class Keys
    {
        // Names of the game's that are not Unity's; a digit is one too, for Unity would take it as a number.
        private static readonly Dictionary<string, Key> names = new Dictionary<string, Key>
            { { "ctrl", Key.LeftCtrl }, { "shift", Key.LeftShift }, { "alt", Key.LeftAlt }, { "[", Key.LeftBracket }, { "]", Key.RightBracket } };
        private static readonly Queue<Key[]> waiting = new Queue<Key[]>();
        private static InputSettings.BackgroundBehavior usual;
        private static Keyboard keyboard;
        private static float next;

        // Names as in the game's Commands.xml: "F6 ctrl+pageDown upArrow".
        public static object Press(string argument)
        {
            if (waiting.Count == 0)
            {
                usual = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; // only for as long as it takes
                if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>("Bridge");
                InputSystem.EnableDevice(keyboard); // like every keyboard it goes off when the game loses the foreground
            }
            var keys = argument.Split(' ').Select(one => one.Split('+')
                .Select(name => names.TryGetValue(name, out var key) ? key : (Key)Enum.Parse(typeof(Key), char.IsDigit(name[0]) ? "Digit" + name : name, true))
                .ToArray()).ToList();
            foreach (var key in keys)
            {
                waiting.Enqueue(key);
                waiting.Enqueue(new Key[0]);
            }
            return keys.Count;
        }

        // Names of Unity's KeyCode: "Escape N".
        public static object Old(string argument)
        {
            foreach (string name in argument.Split(' '))
                ConsoleLib.Console.Keyboard.PushKey((KeyCode)Enum.Parse(typeof(KeyCode), name, true));
            return "pushed";
        }

        // A key stays down for a moment and up for a moment, as under a finger.
        public static void Tick()
        {
            if (waiting.Count == 0 || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.03f;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(waiting.Dequeue()));
            if (waiting.Count > 0) return;
            InputSystem.settings.backgroundBehavior = usual;
            Log.Note("keys", "done");
        }
    }
}
