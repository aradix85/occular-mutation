using System;
using System.Collections.Generic;
using System.IO;
using OccularMutation;
using Qud.UI;

internal static class WordingChecks
{
    private static int failed;

    private static void Same(string name, object expected, object actual)
    {
        bool passed = Equals(expected, actual);
        Console.WriteLine((passed ? "ok      " : "FAILED  ") + name);
        if (passed) return;
        failed++;
        Console.WriteLine("        expected: " + expected + "\n        actual:   " + actual);
    }

    private static int Main()
    {
        // Qud asks for the names of its data files while it starts.
        Same("an ordinary text before the files are read", "Factions", SpokenText.Clean("{{W|Factions}}"));
        string here = Path.GetDirectoryName(typeof(WordingChecks).Assembly.Location);
        foreach (string file in new[] { "Strings.xml", "Settings.xml" })
            using (var texts = System.Xml.XmlReader.Create(Path.Combine(here, file))) Wording.Read(texts);
        Text();
        Status();
        Messages();
        Popups();
        Aiming();
        Abilities();
        Places();
        Texts();
        Console.WriteLine(failed == 0 ? "All checks passed." : failed + " failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void Text()
    {
        Same("sentences are joined once", "Door. Locked! North", SpokenText.Join("Door", null, " ", "Locked!", "North"));
        Same("colours are not spoken", "bronze dagger", SpokenText.Clean("{{w|bronze}} dagger"));
        Same("a weapon's figures are named", "dagger, PV 4, damage 1d4", SpokenText.ForOutput("dagger \u001a4 \u00031d4"));
        Same("a strength cap is named", "axe, PV 4, up to 6", SpokenText.ForOutput("axe \u001a4/6"));
        Same("armour's figures are named", "cloak, AV 1, DV -1", SpokenText.ForOutput("cloak \u00041 \t-1"));
        Same("a weapon's figures, with the signs since 2.0.213", "dagger, PV 4, up to 6, damage 1d4", SpokenText.ForOutput("dagger \u21924/6 \u26651d4"));
        Same("no strength cap, with the sign since 2.0.213", "axe, PV 4, no strength cap", SpokenText.ForOutput("axe \u21924/\u221e"));
        Same("armour's figures, with the signs since 2.0.213", "cloak, AV 1, DV -1", SpokenText.ForOutput("cloak \u26661 \u25cb-1"));
        Same("the list bullet since 2.0.213 is dropped as well", "Night vision", SpokenText.ForOutput("\u2219 Night vision"));
        Same("an ingredient you carry", "Ingredients: copper wire, carried",
            RowSpeech.Needed("{{K|| Bit Cost |}}\n{{R|A}}{{G|B}}\n\n{{K|| Ingredients |}}\n{{G|\u00fb}} copper wire\n"));
        Same("ingredients you miss, and a liquid, since 2.0.213", "Ingredients: copper wire, missing; or; iron, missing. Liquid: 1 oil, carried; 0/2 acid, missing",
            RowSpeech.Needed("{{K|| Bit Cost |}}\nAB\n\n{{K|| Ingredients |}}\n{{R|X}} copper wire\n\n-or-\n\n{{R|X}} iron\n\n{{K|| Liquid |}}\n{{g|\u2713}} 1 oil\n{{R|X}} 0/2 acid\n"));
        Same("several things on a square", "chest, table and torch", Wording.Chain("And", new List<string> { "chest", "table", "torch" }));
        Same("several with figures of their own", "dagger, PV 5; table and torch", Wording.Chain("And", new List<string> { "dagger, PV 5", "table", "torch" }));
        Same("a recipe that needs bits only", "", RowSpeech.Needed("{{K|| Bit Cost |}}\nAB"));
        Same("a key of the numeric pad in a text of 2.0.213", "Press numpad minus to go up", SpokenText.ForOutput("Press \u200bNumpad -\u200b to go up"));
        Same("a help topic in pieces", "1. Walk around|Press the arrows to move over the map, or click on the square to go to.|Then rest.", string.Join("|",
            HelpSpeech.Pieces("1. Walk around\n\nPress the arrows to move over the map, or click on the \nsquare to go to.\nThen rest.\n")));
        Same("names in the credits", "Special thanks|Ashenai|Luke J.|Gibbed", string.Join("|", HelpSpeech.Pieces("  Special thanks\n  Ashenai\n  Luke J.\n  Gibbed\n")));
        Same("which way of sorting is on", "Sort Mode: A-Z/By Class, now By Class", ScreenKeys.Choice("Sort Mode: {{y|A-Z}}/{{w|By Class}}"));
        Same("the same before 2.0.213", "Sort Mode: Category/A-Z, now Category", ScreenKeys.Choice("Sort Mode: {{W|Category}}/A-Z"));
        Same("a key without a choice", "Close Menu", ScreenKeys.Choice("{{W|Close Menu}}"));
        Same("a question for a direction", "Talk. Select a direction", TargetSpeech.Question("Talk | [Select a direction]"));
        Same("the bar for placing a field", "[Space]/[5] Start Wall - 9 squares left - Escape-Cancel", TargetSpeech.Question("[Space]/[5] Start Wall - 9 squares left - Escape-Cancel"));
        Same("one without a verb", "Select a direction", TargetSpeech.Question("[Select a direction]"));
        Same("a price", "2.86 drams", TradeSpeech.Price("[2.86]"));
        Same("a price before 2.0.213", "0.29 drams", TradeSpeech.Price("[$0.29]"));
        Same("a weight is no price", "[5 lbs.]", TradeSpeech.Price("[5 lbs.]"));
        Same("a tick", "Checked, waterskin", SpokenText.ForOutput("[\u221a] waterskin"));
        Same("no tick", "Unchecked, Joppa", SpokenText.ForOutput("[ ] Joppa"));
        Same("a key between brackets is no tick", "[Space] Continue", SpokenText.ForOutput("[Space] Continue"));
        Same("what a mod writes behind a name", "[cross-type]", SpokenText.After("    {{w|dagger}} [{{B|B}}] {{Y|[cross-type]}}", "[{{B|B}}]"));
        Same("nothing behind the name", "", SpokenText.After("{{G|*}}Right Hand", "Right Hand"));
        Same("a name that was cut short", null, SpokenText.After("A long note about a pl...", "A long note about a place"));
        Same("a list bullet is dropped, an accent stays", "Night vision\nù-shaped", SpokenText.ForOutput("\u00f9 Night vision\nù-shaped"));
    }

    private static void Status()
    {
        Same("hit points", "HP 21 of 21", ExplorationSpeech.Hud("HP: 21 / 21"));
        Same("level", "Level 1. Experience 0 of 220", ExplorationSpeech.Hud("LVL: 1 Exp: 0 / 220"));
        Same("load and water", "117 of 330 lb, 96 drams", ExplorationSpeech.Hud("117/330# 96$"));
        Same("warmth, with the sign since 2.0.213", "Temperature 25 degrees", ExplorationSpeech.Hud("T: 25\u00b0"));
        Same("cold", "Temperature -5 degrees", ExplorationSpeech.Hud("T: -5ø"));
        Same("well", 0, TurnSpeech.HealthBand(11, 20));
        Same("half is low", 1, TurnSpeech.HealthBand(10, 20));
        Same("a quarter is critical", 2, TurnSpeech.HealthBand(5, 20));
        Same("dead says nothing", 0, TurnSpeech.HealthBand(0, 20));
        Same("a blocked direction", "North, brinestalk wall", ExplorationSpeech.ScanLine("North", 0, "brinestalk wall"));
        Same("an open direction", "East, 3 open, then zone edge", ExplorationSpeech.ScanLine("East", 3, "zone edge"));
    }

    private static void Messages()
    {
        List<string> none = new List<string>(), poison = new List<string> { "poisoned" };
        Same("a new effect", "Now poisoned", TurnSpeech.EffectChanges(none, poison, none));
        Same("an effect that ends", "No longer poisoned", TurnSpeech.EffectChanges(poison, none, none));
        Same("words that only float over the map", "long sword broken",
            FloatingSpeech.Unsaid(new List<string> { "long sword broken" }, new List<string> { "You unequip your long sword." }));
        Same("floating words that the log has too", "",
            FloatingSpeech.Unsaid(new List<string> { "critical hit" }, new List<string> { "You critically hit (x3) for 5 damage!" }));
        Same("the same words twice in a turn", "broke free", FloatingSpeech.Unsaid(new List<string> { "broke free", "broke free" }, none));
        Same("the same word in another form", "", FloatingSpeech.Unsaid(new List<string> { "long sword broken" }, new List<string> { "Your long sword breaks." }));
        Same("another word that looks like it", "long sword broken", FloatingSpeech.Unsaid(new List<string> { "long sword broken" }, new List<string> { "You block with your long sword." }));
        Same("a short word that looks like another", "free", FloatingSpeech.Unsaid(new List<string> { "free" }, new List<string> { "You are on fire!" }));
        Same("words that float up from somebody else", "snapjaw: mobility impaired",
            FloatingSpeech.Unsaid(new List<string> { "snapjaw: mobility impaired" }, new List<string> { "You feel mobility impaired." }));
        Same("a figure that floats up", "", FloatingSpeech.Unsaid(new List<string> { "-3" }, none));
        Same("an effect the log named", null, TurnSpeech.EffectChanges(none, poison, new List<string> { "You are poisoned!" }));
        Same("an effect the log named of somebody else", "Now poisoned", TurnSpeech.EffectChanges(none, poison, new List<string> { "The snapjaw is poisoned!" }));
        Same("hunger that got worse", "Hungry", TurnSpeech.NewNeeds(new List<string> { "Sated", "Quenched" }, new List<string> { "Hungry", "Quenched" }, none));
        Same("hunger that the log named", null, TurnSpeech.NewNeeds(new List<string> { "Hungry" }, new List<string> { "Famished" }, new List<string> { "You are famished!" }));
        Same("hunger that stayed", null, TurnSpeech.NewNeeds(new List<string> { "Sated", "Quenched" }, new List<string> { "Sated", "Quenched" }, none));
        Same("nothing changed", null, TurnSpeech.EffectChanges(poison, poison, none));
        Same("what was not heard comes after", "Chest, 1 of 2. You find a torch", SpeechWish.WithUnheard("Chest, 1 of 2", new List<string> { "You find a torch" }, false));
        Same("or before", "You find a torch. Chest, 1 of 2", SpeechWish.WithUnheard("Chest, 1 of 2", new List<string> { "You find a torch" }, true));
        Same("what is said already is not repeated", "You find a torch. Chest", SpeechWish.WithUnheard("You find a torch. Chest", new List<string> { "You find a torch" }, true));
    }

    private static void Popups()
    {
        var items = new List<QudMenuItem> { new QudMenuItem { text = "{{W|Look}}" }, new QudMenuItem { text = "Walk away." } };
        var buttons = new List<QudMenuItem> { new QudMenuItem { text = "{{W|[Esc]}} Cancel" } };
        Same("a row and its place", "Look, 1 of 2", PopupSpeech.DescribeChoice(0, 0, items, buttons, null));
        Same("a row that ends its own sentence", "Walk away. 2 of 2", PopupSpeech.DescribeChoice(1, 0, items, buttons, null));
        Same("a button", "[Esc] Cancel, button", PopupSpeech.DescribeChoice(2, 0, items, buttons, null));
        Same("an empty field", "Edit field, blank.", PopupSpeech.DescribeChoice(0, 1, items, buttons, ""));
        Same("nothing chosen", "", PopupSpeech.DescribeChoice(-1, 0, items, buttons, null));
        Same("a typed letter", "c", PopupSpeech.Echo("ab", "abc"));
        Same("a deleted space", "Deleted space", PopupSpeech.Echo("ab ", "ab"));
        Same("the last letter deleted", "Blank", PopupSpeech.Echo("a", ""));
        Same("a collapsed heading", "Quests. Collapsed", RowLabels.Expander("[+] Quests"));
    }

    private static void Aiming()
    {
        Same("nothing in between", "Clear shot", MissileSpeech.CoverBand(0f));
        Same("a little", "Light cover", MissileSpeech.CoverBand(0.2f));
        Same("half", "Partial cover", MissileSpeech.CoverBand(0.5f));
        Same("much", "Heavy cover", MissileSpeech.CoverBand(0.8f));
        Same("a wall", "Blocked", MissileSpeech.CoverBand(1f));
        Same("a cone's figures", "Cone, angle 40, length 6", AreaSpeech.Shape(XRL.UI.PickTarget.PickStyle.Cone, 40, 6));
        Same("a line's length", "Line, length 9", AreaSpeech.Shape(XRL.UI.PickTarget.PickStyle.Line, 9, 9999));
        Same("a burst", "Burst, radius 2. Range 8", AreaSpeech.Shape(XRL.UI.PickTarget.PickStyle.Burst, 2, 8));
        Same("a square without a reach", null, AreaSpeech.Shape(XRL.UI.PickTarget.PickStyle.EmptyCell, 1, 9999));
        Same("nobody else", null, AreaSpeech.Caught("Also in the area", new List<string>(), new List<string>()));
        Same("enemies and others", "Also in the area: Mehmet; not hostile: you", AreaSpeech.Caught("Also in the area", new List<string> { "Mehmet" }, new List<string> { "you" }));
        Same("only others", "Also on the line, not hostile: you", AreaSpeech.Caught("Also on the line", new List<string>(), new List<string> { "you" }));
    }

    private static void Abilities()
    {
        Same("an ability that is ready", "1, Sprint", AbilitySpeech.Ability("1", "Sprint", true, 0, null));
        Same("one that is on and cools down", "2, Phasing, on, ready in 1 round", AbilitySpeech.Ability("2", "Phasing", true, 1, true));
        Same("one without a key that can't be used", "Recharge, disabled", AbilitySpeech.Ability("", "Recharge", false, 5, null));
        Same("a rest that is over", "Resting until healed, ended. Turn: 35", StatusLineSpeech.Ended("Resting until healed... Turn: 35"));
        Same("the bar tells only what changed", "2 - Wounding Fire", TargetBarSpeech.News("1 - Suppressive Fire 2 - Wounding Fire (not marked) | Fire Missile Weapon",
            "1 - Suppressive Fire 2 - Wounding Fire | Fire Missile Weapon", false));
        Same("the whole bar where nothing else introduces it", "Quills, radius 3, Space-Select", TargetBarSpeech.News("", "Quills | radius 3 | Space-Select", true));
        Same("the lock while firing", "Unlocked", TargetBarSpeech.News("Space-select | unlock (F1) | Fire Missile Weapon", "Space-select | lock (F1) | Fire Missile Weapon", false));
        Same("the lock while looking", "Locked", TargetBarSpeech.News("Look | Escape | (F1) Lock | W Walk", "Look | Escape | (F1) Unlock | W Walk", false));
        Same("another width", "radius 4", TargetBarSpeech.News("Quills | radius 3 | Space-Select", "Quills | radius 4 | Space-Select", false));
    }

    // Texts that the code asks for by a name it puts together; one that is missing would stop a key in the middle of a game.
    private static void Texts()
    {
        var ids = new List<string>(SpaceText.Compass) { "List." + Kind.Place };
        foreach (var detail in Enum.GetNames(typeof(SurroundingsText.Detail))) ids.Add("Detail." + detail);
        foreach (var kind in NearbyKinds.Lists) ids.Add("List." + kind);
        foreach (char icon in "\ue802\ue809\ue814\ue816\ue818") ids.Add("Key." + icon);
        foreach (var rank in Enum.GetNames(typeof(SurroundingsText.Rank))) Same("three distances for " + rank, 3, Settings.Numbers("Distance." + rank).Length);
        foreach (var id in ids) Same("a text for " + id, true, Wording.Find(id) != null);
        Same("a change that fits", null, Refused("Distance.Exit", "9,9 ,15"));
        Same("is taken", 15, Settings.Numbers("Distance.Exit")[2]);
        Same("a number short", typeof(FormatException), Refused("Distance.Exit", "9, 9"));
        Same("a number with a sign behind it", typeof(FormatException), Refused("LowHealthPercent", "50%"));
        Same("a place that is not filled", typeof(FormatException), Refused("Drams", "{1} drams"));
        Same("a stray brace", typeof(FormatException), Refused("Drams", "{0 drams"));
        Same("and nothing of those is taken", 50, Settings.Number("LowHealthPercent"));
        Same("a mutation and what it costs", "Chimera. Unselected. Cost 1", CharacterCreationSpeech.Describe(new XRL.UI.Framework.PrefixMenuOption { Prefix = "[ ][1]", Description = "Chimera" }));
        Same("a mutation of a rank that gives points", "Myopia. Rank 2. Grants 3 points", CharacterCreationSpeech.Describe(new XRL.UI.Framework.PrefixMenuOption { Prefix = "[2][-3]", Description = "Myopia" }));
        Same("one credit", "1 credit", SpokenText.ForOutput("1\u00a2"));
        Same("many credits", "1,000 credits", SpokenText.ForOutput("1,000\u00a2"));
    }

    private static Type Refused(string id, string text)
    {
        try { Wording.Read(System.Xml.XmlReader.Create(new StringReader("<occularmutation><text ID=\"" + id + "\" Value=\"" + text + "\"/></occularmutation>"))); }
        catch (Exception error) { return error.GetType(); }
        return null;
    }

    private static void Places()
    {
        Same("three axes", "1 zone east, 2 zones north, 1 level down", WorldMapSpeech.ZoneOffset(1, -2, 1));
        Same("here", "this zone", WorldMapSpeech.ZoneOffset(0, 0, 0));
        Same("a biome is no landmark", false, WorldMapSpeech.IsLandmark("Salt Marsh"));
        Same("a village is", true, WorldMapSpeech.IsLandmark("Joppa"));
    }
}
