// Everything the game showed and everything the mod said, numbered, in the order it happened. Every answer carries the number
// the log stood at: act, then ask for what came after it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace QudBridge
{
    internal static class Log
    {
        private const int Length = 20000;
        private static readonly Queue<object[]> entries = new Queue<object[]>(); // number, milliseconds, kind, text
        private static readonly DateTime start = DateTime.UtcNow;

        public static int Cursor { get; private set; }

        // The game's own thread writes here too.
        public static void Note(string kind, string text)
        {
            lock (entries)
            {
                entries.Enqueue(new object[] { ++Cursor, (int)(DateTime.UtcNow - start).TotalMilliseconds, kind, text });
                if (entries.Count > Length) entries.Dequeue();
            }
        }

        // "120": what came after number 120.
        public static object After(string cursor)
        {
            int since = int.Parse(cursor);
            lock (entries) return entries.Where(entry => (int)entry[0] > since).ToList();
        }
    }
}
