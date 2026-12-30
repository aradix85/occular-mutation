using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.CharacterBuilds.UI;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.RowLabels;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HarmonyPatch]
    internal static class ItemMenuSpeech
    {
        private static readonly ConditionalWeakTable<NavigationContext, FrameworkUnityScrollChild> rows =
            new ConditionalWeakTable<NavigationContext, FrameworkUnityScrollChild>();
        private static readonly ConditionalWeakTable<NavigationContext, EmbarkBuilderModuleBackButton> buttons =
            new ConditionalWeakTable<NavigationContext, EmbarkBuilderModuleBackButton>();
        private static NavigationContext lastFocus;
        private static NavigationContext pendingFocus;
        private static NavigationContext loneFocus;
        private static FrameworkContext lastLone;
        private static FrameworkContext loneControl;
        private static string lastText;
        private static float nextRead;
        private static StatusScreensScreen statusWindow;
        private static string pendingTitle;
        private static WindowBase lastWindow;
        private static string lastView;
        private static string lastPanel;
        private static UITextSkin screenTitle;
        private static string lastTotals;
        private static string lastPoints;
        private static string lastMode;
        private static bool lastCybernetics;
        private static string lastFilter;

        private static readonly Regex pounds = new Regex(@"([\d.,]+)#");

        [HarmonyPostfix, HarmonyPatch(typeof(StatusScreensScreen), nameof(StatusScreensScreen.UpdateActiveScreen))]
        private static void StatusChanged(StatusScreensScreen __instance, IStatusScreen ___activeScreen)
        {
            statusWindow = __instance;
            pendingTitle = Clean(___activeScreen?.GetTabString());
            if (___activeScreen is CharacterStatusScreen sheet)
                pendingTitle = Join(pendingTitle, Label(sheet.nameText), Label(sheet.classText), pounds.Replace(Label(sheet.levelText), found => _S("Weight", found.Groups[1])).Replace(" ¯ ", ". ").Replace(" » ", ". "));
            lastPoints = CharacterSheetSpeech.Points(___activeScreen);
            lastMode = CharacterSheetSpeech.Mode(___activeScreen);
            // Qud keeps the cybernetics view when the sheet closes, but may open on the carried items, so Read names it on a body part.
            lastCybernetics = ___activeScreen is InventoryAndEquipmentStatusScreen gear && gear.showCybernetics;
            if (___activeScreen is InventoryAndEquipmentStatusScreen) lastMode = _S("Equipment");
            lastFilter = CharacterSheetSpeech.Filter(__instance, ___activeScreen);
            pendingTitle = Join(pendingTitle, ___activeScreen is InventoryAndEquipmentStatusScreen ? null : lastMode, lastPoints, CharacterSheetSpeech.Load(___activeScreen));
            nextRead = 0;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(EmbarkBuilderModuleBackButton), nameof(EmbarkBuilderModuleBackButton.Awake))]
        private static void ButtonReady(EmbarkBuilderModuleBackButton __instance)
        {
            var context = __instance.navigationContext;
            if (context == null) return;
            buttons.Remove(context);
            buttons.Add(context, __instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(FrameworkUnityScrollChild), nameof(FrameworkUnityScrollChild.Setup))]
        private static void Bound(FrameworkUnityScrollChild __instance, ScrollChildContext scrollContext)
        {
            rows.Remove(scrollContext);
            rows.Add(scrollContext, __instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(FrameworkUnityController), nameof(FrameworkUnityController.Update))]
        private static void Read(FrameworkUnityController __instance)
        {
            var active = __instance.controller.activeContext;
            var window = UIManager.instance?.currentWindow;
            var view = GameManager.Instance?.CurrentGameView;
            bool popup = view == "PopupMessage" || view == "DynamicPopupMessage";
            if (active == null || view == "EmbarkBuilder" || popup || (window is MainMenu main && active.IsInside(main.globalContext)))
            {
                lastFocus = null;
                pendingFocus = null;
                ItemDescriptionSpeech.Forget();
                lastLone = null;
                // After a popup the row is read again, and not what the screen is called.
                if (popup) return;
                lastWindow = null;
                lastPanel = null;
                return;
            }
            // Unity can move focus before a pooled row and its detail pane have rebound.
            if (active != pendingFocus)
            {
                pendingFocus = active;
                return;
            }
            if (active == lastFocus && Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 0.15f;
            string text = active is FrameworkSearchInput.SearchContext search
                ? Join(_S("Search"), string.IsNullOrEmpty(search.inputText) ? _S("Blank") : search.inputText) : "";
            WindowBase owner = null;
            if (buttons.TryGetValue(active, out var button) && button != null && button.navigationContext == active)
            {
                owner = button.GetComponentInParent<WindowBase>();
                text = Join(Clean(button.menuOption?.Description), _S("Button"));
            }
            var row = text.Length == 0 ? FocusedRow(active) : null;
            string labelled = null;
            if (row != null)
            {
                owner = row.GetComponentInParent<WindowBase>();
                text = RowSpeech.Describe(row.FrameworkControl, active);
                if (text.Length == 0) text = labelled = All(row);
            }
            if (owner != null) window = owner;
            // Qud shows its options outside its own list of windows, so nothing tells whose search field this is.
            else if (window == null) window = lastWindow;
            bool status = statusWindow != null && active != null && active.IsInside(statusWindow.screenGlobalContext);
            var list = CharacterCreationSpeech.FocusedList(active);
            int index = list?.selectedPosition ?? -1;
            if (list != null && index >= 0 && index < list.length)
            {
                var data = list.data[index];
                if (data is ButtonBar.ButtonBarButtonData tab) text = Join(Clean(tab.label), _S("Tab"));
                else if (data is SaveInfoData save && save.SaveGame != null)
                    text = Join(Clean(save.SaveGame.Name), Clean(save.SaveGame.Description), Clean(save.SaveGame.Info),
                        _S("LastSaved", save.SaveGame.SaveTime), row?.FrameworkControl is SaveManagementRow saved && saved.modsDiffer.activeSelf ? _S("ModsDiffer") : null);
                else if (text.Length == 0 && data is EquipmentLineData slot && slot.bodyPart != null) text = RowSpeech.Equipment(slot);
                else if (data is CyberneticsTerminalLineData terminalRow) text = Clean(terminalRow.Text);
                else if (data is MenuOption action) text = CharacterCreationSpeech.Describe(action);
                else if (text.Length == 0) text = Clean(data?.Description);
                if (row != null && text != labelled) text = Join(text, Added(row));
                if (text.Length != 0 && !(window is BookScreen) && !(row?.FrameworkControl is HelpRow topic && HelpSpeech.Within(topic))) text += ", " + _S("Place", index + 1, list.length);
            }
            var lone = text.Length == 0 ? Lone(active) : null;
            if (lone != null) text = Describe(lone);
            // The checkbox for advanced options sends the focus into the list as it changes.
            string left = active == lastFocus || lastLone == null ? null : Describe(lastLone);
            if (left == lastText) left = null;
            string panel = null;
            var number = AskNumberScreen.instance;
            var summary = GameSummaryScreen.instance;
            if (number != null && active.IsInside(number.navigationContext))
            {
                window = number;
                text = Join(Label(number.messageText), Label(number.numberText), text);
            }
            else if (summary != null && active.IsInside(summary.vertNav))
            {
                window = summary;
                panel = Join(Label(summary.nameText), Label(summary.causeText), Label(summary.detailsText));
            }
            else if (window is BookScreen book)
            {
                string title = book.Book?.Title;
                if (title == null && book.BookID != null && BookUI.Books.TryGetValue(book.BookID, out var volume)) title = volume.Title;
                panel = Join(Clean(title), _S("Page", _S("Place", Label(book.leftPageNumber), Label(book.rightPageNumber))));
            }
            else if (window is PickGameObjectScreen picker) panel = Label(picker.titleText);
            else if (window is TradeScreen shop) panel = Label(shop.traderNames[0]);
            else if (window is CyberneticsTerminalScreen terminal && terminal.displayScroller.choices.Count > 0 &&
                terminal.displayScroller.choices[0] is CyberneticsTerminalLineData intro) panel = Join(Clean(intro.Text), Label(terminal.footerTextSkin));
            else
            {
                // Where a full screen of Qud's shows its title, the label has this name. Ended runs and achievements share a screen, so it can change.
                if (window != lastWindow) screenTitle = window == null ? null
                    : System.Array.Find(window.GetComponentsInChildren<UITextSkin>(true), label => label.name == "header");
                panel = Label(screenTitle);
            }
            string heading = status ? pendingTitle : null;
            if (lastWindow != window || panel != lastPanel) heading = Join(heading, panel);
            if (RebindSpeech.Outcome != null) heading = Join(RebindSpeech.Outcome, heading);
            string totals = null, changedTotals = null;
            if (window is TradeScreen trade)
            {
                totals = TradeSpeech.Totals(trade);
                if (window == lastWindow && lastTotals != null && totals != lastTotals) changedTotals = totals;
            }
            // Points are spent through a popup, so what a tab last said outlasts the reset that a popup causes above.
            var sheetTab = status ? CharacterSheetSpeech.Tab(statusWindow) : null;
            string points = status ? CharacterSheetSpeech.Points(sheetTab) : lastPoints;
            string mode = status ? CharacterSheetSpeech.Mode(sheetTab) : lastMode;
            bool cybernetics = lastCybernetics;
            if (sheetTab is InventoryAndEquipmentStatusScreen inventory)
            {
                cybernetics = inventory.showCybernetics;
                var bodyPart = Slot(active);
                mode = bodyPart == null && cybernetics == lastCybernetics ? lastMode
                    : _S(bodyPart?.showCybernetics ?? cybernetics ? "Cybernetics" : "Equipment");
            }
            bool changedMode = mode != lastMode || cybernetics != lastCybernetics;
            string filters = status ? CharacterSheetSpeech.Filter(statusWindow, sheetTab) : lastFilter;
            string changedPoints = points != lastPoints ? points : null;
            string description = ItemDescriptionSpeech.Pending(active, text);
            // A focused filter button already says that it was turned on. In the Journal, these buttons choose the section.
            bool turnedOn = row?.FrameworkControl is FilterBarCategoryButton filterButton && filterButton.categoryEnabled && text != lastText;
            string changedView = Join(changedMode && !(turnedOn && sheetTab is JournalStatusScreen) ? mode : null,
                filters != lastFilter && !turnedOn ? filters : null);
            if (window != lastWindow || active != lastFocus || text != lastText || !string.IsNullOrEmpty(heading) || left != null || changedTotals != null ||
                changedPoints != null || changedView.Length != 0 || description != null)
            {
                string phrase = Join(left, heading, changedView, text, changedTotals, changedPoints, description);
                if (phrase.Length > 0 && !SpeechWish.Announce(phrase, true)) return;
                if (status) pendingTitle = null;
                RebindSpeech.Outcome = null;
            }
            ItemDescriptionSpeech.Forget();
            lastTotals = totals;
            lastPoints = points;
            lastMode = mode;
            lastCybernetics = cybernetics;
            lastFilter = filters;
            lastFocus = active;
            lastLone = lone;
            lastWindow = window;
            lastView = view;
            lastPanel = panel;
            lastText = text;
        }

        internal static FrameworkUnityScrollChild FocusedRow(NavigationContext active)
        {
            for (var context = active; context != null; context = context.parentContext)
                if (rows.TryGetValue(context, out var row) && row != null && row.scrollContext == context) return row;
            return null;
        }

        private static string Describe(FrameworkContext lone)
        {
            string text = RowSpeech.Describe(lone.GetComponent<IFrameworkControl>(), lone.context);
            if (text.Length == 0) text = All(lone);
            // Qud writes a text with keys in it on a label of another kind.
            if (text.Length == 0) text = Clean(KeyNames.Fill(lone.GetComponentInChildren<UIHotkeySkin>()?.text ?? ""));
            return text;
        }

        // What takes the focus outside a list, such as the checkbox beside the search field of the options.
        private static FrameworkContext Lone(NavigationContext active)
        {
            if (active == loneFocus) return loneControl;
            loneFocus = active;
            var all = Resources.FindObjectsOfTypeAll<FrameworkContext>();
            loneControl = null;
            for (var context = active; context != null && loneControl == null; context = context.parentContext)
                loneControl = System.Array.Find(all, one => one.isActiveAndEnabled && one.context == context);
            return loneControl;
        }

        // The focused body part on the Equipment tab, or null among the carried items.
        private static EquipmentLineData Slot(NavigationContext active)
        {
            if (FocusedRow(active)?.FrameworkControl is EquipmentLine line && line.GetNavigationContext() is EquipmentLine.Context slot &&
                slot.data?.bodyPart != null) return slot.data;
            var list = CharacterCreationSpeech.FocusedList(active);
            int index = list?.selectedPosition ?? -1;
            return list != null && index >= 0 && index < list.length ? list.data[index] as EquipmentLineData : null;
        }

        internal static bool HasRead(NavigationContext focus) => focus == lastFocus;

        internal static string CurrentFocus()
        {
            if (lastFocus == null || lastFocus != NavigationController.instance.activeContext ||
                lastView != GameManager.Instance?.CurrentGameView) return null;
            string detail = null;
            string points = null;
            string view = null;
            bool status = statusWindow != null && lastFocus.IsInside(statusWindow.screenGlobalContext);
            if (status)
            {
                var tab = CharacterSheetSpeech.Tab(statusWindow);
                // Rows don't say which of the two views they are in.
                if (Slot(lastFocus)?.showCybernetics == true) view = _S("Cybernetics");
                // Only a row has details. On a tab, filter or search field, the panes still show the last row's.
                detail = CharacterSheetSpeech.Details(FocusedRow(lastFocus)?.FrameworkControl, tab);
                points = Join(CharacterSheetSpeech.Points(tab), CharacterSheetSpeech.Load(tab));
            }
            else if (lastWindow is AbilityManagerScreen abilities) detail = VisibleLabel(abilities.rightSideDescriptionArea);
            else if (lastWindow is TradeScreen trade) detail = TradeSpeech.Totals(trade);
            var (item, compared) = ItemDescriptionSpeech.Item(lastFocus);
            if (item != null) detail = Join(ItemDescriptionSpeech.Description(item, compared), detail);
            return Join(lastPanel, view, lastText, detail, points, ScreenKeys.Skipped(status ? statusWindow : lastWindow, lastFocus));
        }
    }
}
