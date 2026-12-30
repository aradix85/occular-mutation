#if BUILD_2_0_211
using System.Collections.Generic;
using HarmonyLib;
using XRL;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // Sifrah games draw their board straight to the console buffer. Render runs
    // after every key, so compare the board state with the last announcement.
    [HarmonyPatch(typeof(SifrahGame), nameof(SifrahGame.Render))]
    internal static class SifrahSpeech
    {
        internal const string View = "Sifrah";

        private static SifrahGame game;
        private static int lastTurn, lastSlot;
        private static bool lastFinished, lastReady;
        private static string lastSlotText;
        private static volatile string prompt;

        internal static string CurrentPrompt() => GameManager.Instance?.CurrentGameView == View ? prompt : null;

        [HarmonyPostfix]
        private static void Read(SifrahGame __instance)
        {
            if (__instance.Slots == null || __instance.Tokens == null) return;
            bool first = __instance != game;
            string overview = Overview(__instance);
            string slot = Slot(__instance, __instance.SlotSelected);
            string ending = __instance.Finished ? _S(__instance.Solved ? "SifrahCompleted" : "SifrahIncomplete") : null;
            bool ready = !__instance.Finished && __instance.TurnReady;
            string phrase;
            if (first) phrase = Join(Clean(__instance.Description), overview, slot, _S("SifrahKeys"));
            else if (__instance.Finished != lastFinished) phrase = Join(ending, overview);
            else if (__instance.Turn != lastTurn) phrase = Join(overview, slot);
            else if (__instance.SlotSelected != lastSlot || slot != lastSlotText) phrase = Join(slot, ready && !lastReady ? _S("SifrahReady") : null);
            else if (ready != lastReady) phrase = ready ? _S("SifrahReady") : null;
            else phrase = null;
            game = __instance;
            lastTurn = __instance.Turn;
            lastSlot = __instance.SlotSelected;
            lastFinished = __instance.Finished;
            lastReady = ready;
            lastSlotText = slot;
            prompt = Join(ending, overview, slot);
            if (string.IsNullOrEmpty(phrase)) return;
            GameManager.Instance.uiQueue.queueTask(() =>
            {
                if (GameManager.Instance.CurrentGameView == View) SpeechWish.Announce(phrase, true);
            });
        }

        internal static string Overview(SifrahGame game)
        {
            string chances = null;
            var status = game.GetStatus();
            if (status != null)
            {
                var lines = new List<string>();
                foreach (var line in status)
                {
                    // Qud's status lines open a colour span without closing it.
                    string text = System.Text.RegularExpressions.Regex.Replace(Clean(line), @"\{\{[^|}]*\|", "").Trim();
                    if (text.Length == 0 || text.EndsWith(":", System.StringComparison.Ordinal)) continue;
                    int split = text.LastIndexOf(' ');
                    lines.Add(split > 0 ? text.Substring(0, split).Trim() + " " + text.Substring(split + 1) : text);
                }
                if (lines.Count > 0) chances = _S("SifrahChances", string.Join(", ", lines));
            }
            return Join(_S("SifrahTurn", game.Turn, game.MaxTurns), _S("SifrahSolved", game.SlotsSolved, game.Slots.Count),
                game.Finished ? null : _S("SifrahChoicesMade", game.ChoicesMadeForTurn, game.TotalChoicesNeededForTurn), chances);
        }

        internal static string Slot(SifrahGame game, int index)
        {
            if (index < 0 || index >= game.Slots.Count) return null;
            var slot = game.Slots[index];
            string state = slot.Solved ? _S("SifrahSolvedWith", Token(game, slot.Token))
                : slot.CurrentMove >= 0 ? _S("SifrahChosen", Token(game, slot.CurrentMove)) : _S("SifrahNoChoice");
            var tried = new List<string>();
            for (int move = 0; move < slot.Moves.Count; move++)
            {
                int token = slot.Moves[move];
                if (token == slot.Token) continue;
                tried.Add(Token(game, token) + ", " + Outcome(game.Tokens[token].EliminatedAt, move));
            }
            return Join(_S("SifrahSlot", index + 1, game.Slots.Count), Clean(slot.Description), state,
                tried.Count == 0 ? null : _S("SifrahTried", string.Join("; ", tried)));
        }

        // A wrong option stays in play while it may still answer another unsolved slot.
        internal static string Outcome(int eliminatedAt, int move) =>
            _S(eliminatedAt == -1 || eliminatedAt > move ? "SifrahFitsAnother" : "SifrahEliminated");

        private static string Token(SifrahGame game, int index) =>
            index >= 0 && index < game.Tokens.Count ? Clean(game.Tokens[index].Description) : _S("SifrahUnknown");
    }
}
#else
namespace OccularMutation
{
    // Sifrah left the game with 2.0.213.
    internal static class SifrahSpeech
    {
        internal static string CurrentPrompt() => null;
    }
}
#endif
