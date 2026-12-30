using HarmonyLib;
using Qud.UI;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // The notices that slide into a corner of the screen, such as an achievement or the progress towards one.
    [HarmonyPatch(typeof(Notification), nameof(Notification.Enqueue))]
    internal static class NotificationSpeech
    {
        [HarmonyPostfix]
        private static void Shown(string Title, string Text, int? Value, int? MaxValue)
        {
            string notice = Join(Clean(Text), Clean(Title), Value == null || MaxValue == null ? null : _S("Place", Value, MaxValue));
            GameManager.Instance?.uiQueue?.queueTask(() => SpeechWish.Announce(notice, false));
        }
    }
}
