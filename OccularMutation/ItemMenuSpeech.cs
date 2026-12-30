using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.CharacterBuilds.UI;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    [HarmonyPatch]
    internal static class ItemMenuSpeech
    {
        private static readonly ConditionalWeakTable<NavigationContext, FrameworkUnityScrollChild> rows =
            new ConditionalWeakTable<NavigationContext, FrameworkUnityScrollChild>();
        private static readonly ConditionalWeakTable<FrameworkUnityScrollChild, UITextSkin[]> ownLabels =
            new ConditionalWeakTable<FrameworkUnityScrollChild, UITextSkin[]>();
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
        private static BaseLineWithTooltip describedLine;
        private static int describedFrame;
        private static NavigationContext descriptionFocus;
        private static string pendingDescription;
        private static string pendingName;
        private static readonly List<UITextSkin> labels = new List<UITextSkin>();
        private static readonly List<string> parts = new List<string>();
        private static readonly HashSet<UITextSkin> held = new HashSet<UITextSkin>();
        private static readonly Dictionary<System.Type, List<FieldInfo>> labelFields = new Dictionary<System.Type, List<FieldInfo>>();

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

        // A row is used again for other data, so only its first labels are sure to be those that Qud made it with.
        [HarmonyPrefix, HarmonyPatch(typeof(FrameworkUnityScrollChild), nameof(FrameworkUnityScrollChild.Setup))]
        private static void Made(FrameworkUnityScrollChild __instance) =>
            ownLabels.GetValue(__instance, row => row.GetComponentsInChildren<UITextSkin>(true));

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
                pendingDescription = null;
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
                text = DescribeRow(row.FrameworkControl, active);
                if (text.Length == 0) text = labelled = Labels(row);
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
                else if (text.Length == 0 && data is EquipmentLineData slot && slot.bodyPart != null) text = Equipment(slot);
                else if (data is CyberneticsTerminalLineData terminalRow) text = Clean(terminalRow.Text);
                else if (data is MenuOption action) text = CharacterCreationSpeech.Describe(action);
                else if (text.Length == 0) text = Clean(data?.Description);
                if (row != null && text != labelled) text = Join(text, AddedLabels(row));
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
                totals = TradeTotals(trade);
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
            string description = active != descriptionFocus || pendingDescription == null ? null
                // Most rows have just said the item's full name. An equipment slot leaves out its statistics.
                : text.Contains(pendingName) ? pendingDescription : Join(pendingName, pendingDescription);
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
            descriptionFocus = null;
            pendingDescription = null;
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

        private static FrameworkUnityScrollChild FocusedRow(NavigationContext active)
        {
            for (var context = active; context != null; context = context.parentContext)
                if (rows.TryGetValue(context, out var row) && row != null && row.scrollContext == context) return row;
            return null;
        }

        private static string Describe(FrameworkContext lone)
        {
            string text = DescribeRow(lone.GetComponent<IFrameworkControl>(), lone.context);
            if (text.Length == 0) text = Labels(lone);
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
            else if (lastWindow is TradeScreen trade) detail = TradeTotals(trade);
            var (item, compared) = Item(lastFocus);
            if (item != null) detail = Join(Description(item, compared), detail);
            return Join(lastPanel, view, lastText, detail, points, SkippedKeys(status ? statusWindow : lastWindow));
        }

        // "Sort Mode: {{y|A-Z}}/{{w|By Class}}": which of them is on shows in its color alone.
        private static readonly Regex chosen = new Regex(@"\{\{[wW]\|[^{}]+\}\}(?=/)|(?<=/)\{\{[wW]\|[^{}]+\}\}");

        internal static string Choice(string description)
        {
            var on = chosen.Match(description ?? "");
            return on.Success ? _S("NowChosen", Clean(description), Clean(on.Value)) : Clean(description);
        }

        // The keys at the bottom of a screen that the arrows pass over. They tell what else can be done, often with the focused row.
        // The arrows themselves and the key that chooses are the same everywhere.
        private static string SkippedKeys(WindowBase window)
        {
            if (window == null) return null;
            var keys = new List<string>();
            string accept = ControlManager.getCommandInputDescription("Accept");
            void Add(MenuOption option)
            {
                string key = string.IsNullOrEmpty(option.InputCommand) ? KeyNames.Name(option.KeyDescription, false) : KeyNames.For(option.InputCommand);
                if (key.Length != 0) keys.Add(Choice(option.Description) + ", " + key);
            }
            // The key that makes the trade has a label of its own.
            if (window is TradeScreen) Add(TradeScreen.OFFER_TRADE);
            // So have the keys that turn Equipment and Tinkering to their other half: "[Tab] show cybernetics".
            if (window is StatusScreensScreen sheet && CharacterSheetSpeech.Tab(sheet) is Component tab)
                foreach (var label in tab.GetComponentsInChildren<UIHotkeySkin>())
                    if (label.text.Length != 0) keys.Add(Clean(KeyNames.Fill(label.text)).TrimStart('|').Replace("[", "").Replace("]", "").Replace(" | ", "; "));
            foreach (var bar in window.GetComponentsInChildren<FrameworkScroller>())
            {
                // What belongs to the focused row, or to the tab around it, is gone from the bar once the focus gets there.
                var passing = new HashSet<string>();
                for (var context = lastFocus; context != null && !bar.scrollContext.IsInside(context); context = context.parentContext)
                    context.menuOptionDescriptions?.ForEach(own => passing.Add(own.InputCommand));
                for (int i = 0; i < bar.choices.Count; i++)
                {
                    if (!(bar.choices[i] is MenuOption option) || option.InputCommand == "NavigationXYAxis" || option.getKeyDescription() == accept) continue;
                    if (!bar.scrollContext.disabled && bar.scrollContext.GetContextAt(i)?.disabled != true && !passing.Contains(option.InputCommand)) continue;
                    Add(option);
                }
            }
            return keys.Count == 0 ? null : _S("Keys", string.Join("; ", keys));
        }

        // Holding Alt on an item opens its description, beside the item Qud compares it with. Both are read as Qud shows them.
        [HarmonyPostfix, HarmonyPatch(typeof(BaseLineWithTooltip), nameof(BaseLineWithTooltip.StartTooltip))]
        private static void TooltipOpened(BaseLineWithTooltip __instance, XRL.World.GameObject go, XRL.World.GameObject compareGo, bool mousePosition)
        {
            // A tooltip under a resting mouse pointer is left alone, but doesn't keep Alt from reading the same row.
            if (mousePosition || __instance.tooltip == null || go == null) return;
            // On a gamepad, Qud asks for the tooltip again in every frame that the button is held.
            bool held = __instance == describedLine && Time.frameCount - describedFrame <= 1;
            describedLine = __instance;
            describedFrame = Time.frameCount;
            if (held) return;
            string name = Clean(Look.GenerateTooltipInformation(go).DisplayName);
            string description = Description(go, compareGo);
            var active = NavigationController.instance.activeContext;
            if (active == lastFocus)
            {
                SpeechWish.Announce(Join(name, description), true);
                return;
            }
            // Moving with Alt held opens the tooltip just before the new row is read, which would cut it off.
            descriptionFocus = active;
            pendingDescription = description;
            pendingName = name;
        }

        // The item of the focused row, and the one that Qud compares it with.
        private static (XRL.World.GameObject, XRL.World.GameObject) Item(NavigationContext active)
        {
            if (FocusedRow(active)?.FrameworkControl is BaseLineWithTooltip line) return (line.tooltipGo, line.tooltipCompareGo);
            var list = CharacterCreationSpeech.FocusedList(active);
            int index = list?.selectedPosition ?? -1;
            return (index >= 0 && index < list.length ? (list.data[index] as PickGameObjectLineData)?.go : null, null);
        }

        private static string Description(XRL.World.GameObject item, XRL.World.GameObject compared)
        {
            string other = XRL.World.GameObject.Validate(compared) && compared.HasPart<XRL.World.Parts.Description>() ? NamedDescription(compared) : null;
            return Join(Described(Look.GenerateTooltipInformation(item)), other == null ? null : _S("ComparedWith"), other);
        }

        private static string NamedDescription(XRL.World.GameObject item)
        {
            var info = Look.GenerateTooltipInformation(item);
            return Join(Clean(info.DisplayName), Described(info));
        }

        private static string Described(Look.TooltipInformation info)
        {
            return Join(Clean(info.SubHeader), Clean(info.WoundLevel), Clean(info.LongDescription));
        }

        private static string Labels(Component row, HashSet<UITextSkin> except = null)
        {
            labels.Clear();
            parts.Clear();
            row.GetComponentsInChildren(false, labels);
            foreach (var label in labels)
            {
                if (except != null && except.Contains(label)) continue;
                string value = VisibleLabel(label);
                if (value == "[+]") value = _S("Collapsed");
                else if (value == "[-]") value = _S("Expanded");
                if (value.Length != 0 && !parts.Contains(value)) parts.Add(value);
            }
            return parts.Count == 0 ? "" : parts.Count == 1 ? parts[0] : Join(parts.ToArray());
        }

        // A label that came into a row after Qud made it, and that none of Qud's own components holds, was put there by a mod.
        private static string AddedLabels(FrameworkUnityScrollChild row)
        {
            held.Clear();
            if (ownLabels.TryGetValue(row, out var own)) held.UnionWith(own);
            foreach (var part in row.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (part == null || part.GetType().Assembly != typeof(UITextSkin).Assembly) continue;
                if (!labelFields.TryGetValue(part.GetType(), out var fields))
                    labelFields[part.GetType()] = fields = AccessTools.GetDeclaredFields(part.GetType()).FindAll(field => !field.IsStatic && field.FieldType == typeof(UITextSkin));
                foreach (var field in fields)
                    if (field.GetValue(part) is UITextSkin label) held.Add(label);
            }
            return Labels(row, held);
        }

        private static string DescribePick(PickGameObjectLineData data, UITextSkin label)
        {
            var item = data.go;
            if (item == null) return Expander(Label(label));
            string context = PickGameObjectScreen.ShowContext ? item.GetListDisplayContext(XRL.The.Player) : null;
            bool owned = PickGameObjectScreen.NotePlayerOwned && item.OwnedByPlayer;
            return Join(Clean(item.DisplayName), owned ? _S("OwnedByYou") : null, Clean(context),
                Behind(label, PickGameObjectScreen.ShowContext ? "[" + context + "]" : owned ? "[owned by you]" : item.DisplayName), _S("Weight", item.GetWeight()));
        }

        private static string Equipment(EquipmentLineData slot)
        {
            var part = slot.bodyPart;
            var item = slot.showCybernetics ? part.Cybernetics : part.Equipped ?? part.DefaultBehavior;
            return Join(Clean(part.GetCardinalDescription()), part.Primary ? _S("Primary") : null,
                item == null ? _S("Empty") : item.DisplayNameOnlyStripped);
        }

        internal static string Label(UITextSkin text) => text == null ? "" : Clean(text.text);

        private static string DescribeRow(IFrameworkControl control, NavigationContext active)
        {
            if (control is InventoryLine item)
            {
                if (item.categoryMode.activeSelf)
                    return Join(Label(item.categoryLabel), _S(Label(item.categoryExpandLabel) == "[+]" ? "Collapsed" : "Expanded"),
                        Label(item.categoryWeightText).Replace('|', ' ').Trim());
                return Join(Label(item.text), Label(item.itemWeightText));
            }
            if (control is EquipmentLine gear && gear.GetNavigationContext() is EquipmentLine.Context equipment && equipment.data?.bodyPart != null)
                return Join(Equipment(equipment.data), Behind(gear.text, equipment.data.bodyPart.GetCardinalDescription()), Behind(gear.itemText, gear.tooltipGo?.DisplayName ?? "-"));
            if (control is CharacterAttributeLine attribute && attribute.GetNavigationContext() is CharacterAttributeLine.Context stat)
                return Join(stat.data?.stat == "CP" ? _S("ComputePower") : Clean(stat.data?.data?.GetDisplayName() ?? stat.data?.stat), Label(attribute.valueText), VisibleLabel(attribute.modifierText),
                    Behind(attribute.attributeText, stat.data?.data?.GetShortDisplayName() ?? stat.data?.stat));
            if (control is TinkeringBitsLine bits && bits.GetNavigationContext() is TinkeringBitsLine.Context bit &&
                bit.data != null && XRL.World.Tinkering.BitType.BitMap.TryGetValue(bit.data.cBit, out var bitType))
                return Join(Clean(bitType.Description), Label(bits.amountText));
            if (control is FactionsLine faction)
                return Join(Label(faction.barText), Label(faction.barReputationText), _S(Label(faction.expanderText).Contains("+") ? "Collapsed" : "Expanded"),
                    VisibleLabel(faction.detailsText), VisibleLabel(faction.detailsText2), VisibleLabel(faction.detailsText3));
            if (control is FilterBarCategoryButton filter)
                return Join(CharacterSheetSpeech.Category(filter.category), _S("Filter"), _S(filter.categoryEnabled ? "On" : "Off"));
            if (control is KeybindRow bind && active is KeybindRow.KeybindRowSubContext box && box.contextType != KeybindRow.SubContextTypes.category)
            {
                int slot = (int)box.contextType;
                var binding = new[] { bind.box1, bind.box2, bind.box3, bind.box4 }[slot];
                return Join(Label(bind.description), _S("Binding", slot + 1), KeyNames.Name(binding.boxText, false));
            }
            if (control is TradeLine trade && trade.context.data != null)
            {
                var data = trade.context.data;
                // Qud flags only item rows as the trader's; a category row knows its column, the trader's being 0.
                bool theirs = data.type == TradeLineDataType.Category ? data.side == 0 : data.traderInventory;
                string side = _S(theirs ? "Theirs" : "Yours");
                if (data.type == TradeLineDataType.Category) return Join(side, Expander(Label(trade.categoryText)));
                return Join(side, Label(trade.text), Price(Label(trade.rightFloatText)),
                    data.numberSelected > 0 ? _S("NumberSelected", data.numberSelected) : null);
            }
            if (control is PickGameObjectLine pick && pick.GetNavigationContext() is PickGameObjectLine.Context picked && picked.data != null)
                return DescribePick(picked.data, pick.text);
            if (control is AbilityManagerLine ability && ability.GetNavigationContext() is AbilityManagerLine.Context entry)
            {
                var data = entry.data;
                if (data?.category != null) return Expander(Label(ability.text));
                return Label(ability.text);
            }
            if (control is TinkeringLine recipe && recipe.GetNavigationContext() is TinkeringLine.Context schematic && schematic.data != null)
            {
                var data = schematic.data;
                if (data.category)
                    return data.categoryName == "~<none>" ? _S("NoSchematics")
                        : Join(Clean(data.categoryName), _S(data.categoryExpanded ? "Expanded" : "Collapsed"), _S("Entries", data.categoryCount),
                            Behind(recipe.categoryText, "[" + data.categoryCount + "]"));
                if (data.mode == 1 && data.modObject == null) return _S("NoApplicableItems");
                // The bits an item breaks down into are easily taken for the cost, which follows its name.
                string name = Clean(WithoutBits(data.mode == 1 ? data.modObject.DisplayName : data.data?.DisplayName));
                return Join(name, Bits(data.cost), Behind(recipe.text, "[" + data.costString + "]"));
            }
            if (control is QuestsLine quest)
                return Join(Expander(Label(quest.titleText)), VisibleLabel(quest.giverText), VisibleLabel(quest.bodyText));
            if (control is JournalLine note)
                return note.GetNavigationContext() is JournalLine.Context journal && journal.data?.entry != null
                    ? Join(CharacterSheetSpeech.Note(journal.data.entry), Behind(note.text, journal.data.entry.GetDisplayText()),
                        Behind(note.headerText, (journal.data.entry as Qud.API.JournalRecipeNote)?.Recipe?.GetDisplayName())) : Join(Expander(VisibleLabel(note.headerText)), VisibleLabel(note.text));
            if (control is MessageLogLine log) return Label(log.text);
            if (control is HelpRow help) return HelpSpeech.Read(help);
            if (control is SkillsAndPowersLine skill && skill.GetNavigationContext() is SkillsAndPowersLine.Context skillEntry)
                return Join(CharacterSheetSpeech.Skill(skillEntry.data), skillEntry.data?.entry?.Skill != null ? Behind(skill.skillText, skillEntry.data.entry.Name)
                    : Behind(skill.powerText, skillEntry.data?.entry?.ModernUIText(skillEntry.data.go)));
            // Every option sits in a row that holds the control of its own type.
            if (control is OptionsRow optionRow) return DescribeRow(optionRow.CurrentControl, active);
            if (control is OptionsCheckboxControl check && check.data != null)
                return Join(Clean(check.data.Title), _S(check.data.Value ? "Checked" : "Unchecked"));
            if (control is OptionsSliderControl slider && slider.data != null)
                return Join(Clean(slider.data.Title), _S("SliderRange", slider.data.Value, slider.data.Min, slider.data.Max));
            if (control is OptionsCategoryControl category && category.data != null)
                return Join(Clean(category.data.Title), _S(category.data.categoryExpanded ? "Expanded" : "Collapsed"));
            if (control is OptionsButtonControl button && button.data != null)
                return Join(Clean(button.data.Title), _S("Button"));
            if (control is OptionsComboBoxControl combo && combo.data != null)
            {
                var list = CharacterCreationSpeech.FocusedList(active);
                int index = list?.selectedPosition ?? -1;
                if (list != null && index >= 0 && index < list.length && list.data[index] is MenuOption option)
                    return Join(Clean(combo.data.Title), Clean(option.Description), option.Id == combo.data.Value ? _S("Selected") : null);
                int selected = System.Array.IndexOf(combo.data.Options, combo.data.Value);
                return Join(Clean(combo.data.Title), selected >= 0 && selected < combo.data.DisplayOptions.Length
                    ? Clean(combo.data.DisplayOptions[selected]) : Clean(combo.data.Value));
            }
            return "";
        }

        // Mods write behind Qud's own text in a label. Rows that are described from their data say that part as well.
        private static string Behind(UITextSkin label, string own) => label == null || !label.isActiveAndEnabled ? null : After(label.text, own);

        internal static string VisibleLabel(UITextSkin text) => text != null && text.isActiveAndEnabled ? Label(text) : "";

        internal static string Bits(XRL.World.Tinkering.BitCost cost)
        {
            if (cost == null || cost.Count == 0) return null;
            var counts = new List<string>();
            foreach (char bit in XRL.World.Tinkering.BitType.BitOrder)
                if (cost.TryGetValue(bit, out int count) && count > 0)
                    counts.Add(count + " " + BitName(bit));
            return counts.Count == 0 ? null : _S("Cost", string.Join(", ", counts));
        }

        // The detail pane marks carried ingredients with a check glyph and missing ones with X.
        internal static string Ingredients(string pane)
        {
            int at = pane?.IndexOf("Ingredients", System.StringComparison.Ordinal) ?? -1;
            if (at < 0) return null;
            var items = new List<string>();
            foreach (var raw in pane.Substring(at + "Ingredients".Length).Split('\n'))
            {
                string line = raw.Trim().Trim('|').Trim();
                if (line.Length == 0) continue;
                if (line == "-or-") items.Add(_S("IngredientOr"));
                else if (line.StartsWith("û ") || line.StartsWith("✓ ")) items.Add(_S("Carried", line.Substring(2).Trim()));
                else if (line.StartsWith("X ")) items.Add(_S("Missing", line.Substring(2).Trim()));
                else items.Add(line);
            }
            return items.Count == 0 ? null : _S("Ingredients", string.Join("; ", items));
        }

        // The totals describe the offer being put together; nothing changes hands until it is offered.
        internal static string TradeTotals(TradeScreen trade)
        {
            var totals = trade?.Totals;
            if (totals == null || totals.Length < 2) return null;
            string funds = _S("YouHave", Count("Drams", XRL.The.Player?.GetFreeDrams() ?? 0));
            if (totals[0] <= 0 && totals[1] <= 0) return Join(_S("NothingOffered"), funds);
            int net = TradeUI.CalculateTrade(totals[0], totals[1]);
            return Join(_S("Offer", TradeUI.FormatPrice(totals[0], TradeScreen.CostMultiple), TradeUI.FormatPrice(totals[1], TradeScreen.CostMultiple)),
                net > 0 ? _S("WouldPay", Count("Drams", net)) : net < 0 ? _S("WouldReceive", Count("Drams", -net)) : _S("EvenTrade"), funds);
        }

        // "[2.86]", before 2.0.213 "[$2.86]". Where nothing is paid the weight stands there, "[5 lbs.]".
        internal static string Price(string shown) => Regex.Replace(shown, @"\[\$?([\d.,]+)\]", found => _S("Drams", found.Groups[1]));

        internal static string Expander(string title)
        {
            if (title.StartsWith("[+] ")) return Join(title.Substring(4), _S("Collapsed"));
            if (title.StartsWith("[-] ")) return Join(title.Substring(4), _S("Expanded"));
            return title;
        }
    }
}
