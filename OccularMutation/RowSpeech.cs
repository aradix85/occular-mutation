using System.Collections.Generic;
using Qud.UI;
using XRL.UI;
using XRL.UI.Framework;
using static OccularMutation.RowLabels;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // A row of any of Qud's lists in words, by the kind of its control. Empty for a kind that is read by its labels.
    internal static class RowSpeech
    {
        internal static string Describe(IFrameworkControl control, NavigationContext active)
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
                return Join(side, Label(trade.text), TradeSpeech.Price(Label(trade.rightFloatText)),
                    data.numberSelected > 0 ? _S("NumberSelected", data.numberSelected) : null);
            }
            if (control is PickGameObjectLine pick && pick.GetNavigationContext() is PickGameObjectLine.Context picked && picked.data != null)
                return Pick(picked.data, pick.text);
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
            if (control is OptionsRow optionRow) return Describe(optionRow.CurrentControl, active);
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
                if (FocusedList.Chosen(active) is MenuOption option)
                    return Join(Clean(combo.data.Title), Clean(option.Description), option.Id == combo.data.Value ? _S("Selected") : null);
                int selected = System.Array.IndexOf(combo.data.Options, combo.data.Value);
                return Join(Clean(combo.data.Title), selected >= 0 && selected < combo.data.DisplayOptions.Length
                    ? Clean(combo.data.DisplayOptions[selected]) : Clean(combo.data.Value));
            }
            return "";
        }

        private static string Pick(PickGameObjectLineData data, UITextSkin label)
        {
            var item = data.go;
            if (item == null) return Expander(Label(label));
            string context = PickGameObjectScreen.ShowContext ? item.GetListDisplayContext(XRL.The.Player) : null;
            bool owned = PickGameObjectScreen.NotePlayerOwned && item.OwnedByPlayer;
            return Join(Clean(item.DisplayName), owned ? _S("OwnedByYou") : null, Clean(context),
                Behind(label, PickGameObjectScreen.ShowContext ? "[" + context + "]" : owned ? "[owned by you]" : item.DisplayName), _S("Weight", item.GetWeight()));
        }

        internal static string Equipment(EquipmentLineData slot)
        {
            var part = slot.bodyPart;
            var item = slot.showCybernetics ? part.Cybernetics : part.Equipped ?? part.DefaultBehavior;
            return Join(Clean(part.GetCardinalDescription()), part.Primary ? _S("Primary") : null,
                item == null ? _S("Empty") : item.DisplayNameOnlyStripped);
        }

        internal static string Bits(XRL.World.Tinkering.BitCost cost)
        {
            if (cost == null || cost.Count == 0) return null;
            var counts = new List<string>();
            foreach (char bit in XRL.World.Tinkering.BitType.BitOrder)
                if (cost.TryGetValue(bit, out int count) && count > 0)
                    counts.Add(count + " " + BitName(bit));
            return counts.Count == 0 ? null : _S("Cost", string.Join(", ", counts));
        }

        // What a recipe needs besides bits: below "| Ingredients |" in the detail pane, and since 2.0.213 below "| Liquid |". A check stands
        // before what the player carries and an X before what is missing. Not cleaned as a whole: that makes a word of the check.
        internal static string Needed(string pane)
        {
            string title = null;
            List<string> things = new List<string>(), liquids = new List<string>();
            foreach (var raw in ConsoleLib.Console.ColorUtility.StripFormatting(pane).Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line[0] == '|') title = line.Trim('|', ' ');
                else if (title == "Ingredients") things.Add(Need(line));
                else if (title == "Liquid") liquids.Add(Need(line));
            }
            return Join(things.Count == 0 ? null : _S("Ingredients", string.Join("; ", things)), liquids.Count == 0 ? null : _S("Liquid", string.Join("; ", liquids)));
        }

        private static string Need(string line) => line == "-or-" ? _S("IngredientOr") : line[0] == 'û' || line[0] == '✓' ? _S("Carried", Clean(line.Substring(1)))
            : line.StartsWith("X ", System.StringComparison.Ordinal) ? _S("Missing", Clean(line.Substring(2))) : Clean(line);
    }
}
