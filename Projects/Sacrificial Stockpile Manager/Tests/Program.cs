using System;
using System.IO;
using System.Linq;

namespace SacrificialStockpileManager;

/// <summary>
/// Stockpile Manager's side of the contract test with SHEPHERD: its parsers against SHEPHERD's sample files (status
/// panels for each health word, the default [Settings]), plus the reading rules in SHEPHERD's INTEGRATION.md, Part A.
/// </summary>
internal static class Program
{
	private static int s_failed;

	private static int s_passed;

	private static int Main()
	{
		string fixtures = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures");
		Panels(fixtures);
		Settings(fixtures);
		ReadingRules();
		Quotas();
		Tags();
		ExportNames();
		Console.WriteLine();
		Console.WriteLine($"{s_passed} passed, {s_failed} failed");
		return s_failed == 0 ? 0 : 1;
	}

	private static void Check(bool ok, string what)
	{
		if (ok)
		{
			s_passed++;
			Console.WriteLine("ok    " + what);
		}
		else
		{
			s_failed++;
			Console.WriteLine("FAIL  " + what);
		}
	}

	// A3: line 1 "SHEPHERD <version> · <health>", line 2 the block's name, line 3 a clock; \r\n and \n alike.
	private static void Panels(string fixtures)
	{
		(string file, string health, bool running, string name)[] samples =
		{
			("status-working.txt", "working", true, "Base PB"),
			("status-idle.txt", "idle", true, "Base PB"),
			("status-learning.txt", "learning", true, "Base PB"),
			("status-halted.txt", "HALTED", false, "Base PB"),
			("status-standing-by.txt", "standing by", false, "Shuttle PB"),
		};
		foreach ((string file, string health, bool running, string name) in samples)
		{
			string text = File.ReadAllText(Path.Combine(fixtures, file));
			foreach (string variant in new[] { text.Replace("\r\n", "\n"), text.Replace("\r\n", "\n").Replace("\n", "\r\n") })
			{
				string ending = variant.Contains("\r\n") ? "CRLF" : "LF";
				ShepherdPanel panel = ShepherdPanel.Parse(variant);
				Check(panel != null, $"{file} ({ending}): line 1 is a status panel");
				if (panel == null)
				{
					continue;
				}
				Check(panel.Health == health, $"{file} ({ending}): health '{panel.Health}' is '{health}'");
				Check(panel.Running == running, $"{file} ({ending}): counts as doing its jobs: {running}");
				Check(panel.Name == name, $"{file} ({ending}): line 2 is the block's name '{name}'");
				Check(System.Text.RegularExpressions.Regex.IsMatch(panel.Clock, @"^\d\d:\d\d:\d\d$"), $"{file} ({ending}): line 3 is a clock");
				Check(System.Text.RegularExpressions.Regex.IsMatch(panel.Version, @"^\d+\.\d+\.\d+$"), $"{file} ({ending}): version '{panel.Version}' is MAJOR.MINOR.PATCH");
				Check(health == "standing by" || panel.Messages.LastOrDefault() == "craft Component/SteelPlate: no Main assembler", $"{file} ({ending}): a wrapped message reads as one ('{panel.Messages.LastOrDefault()}')");
			}
		}
		// B2: a standing-by panel's last line names the leader, which Unload docked ships runs unloadShip on.
		Check(ShepherdPanel.Parse(File.ReadAllText(Path.Combine(fixtures, "status-standing-by.txt")))?.Leader == "Base PB on Base", "status-standing-by.txt: the leader is 'Base PB on Base'");
		Check(ShepherdPanel.Parse(File.ReadAllText(Path.Combine(fixtures, "status-working.txt")))?.Leader == null, "status-working.txt: a running panel names no leader");
		string wrapped = "SHEPHERD 1.0.50 · standing by\nShuttle PB\n11:46:15\n─────\nCargo Shuttle PB on Long Haul\n  Freighter leads";
		Check(ShepherdPanel.Parse(wrapped)?.Leader == "Cargo Shuttle PB on Long Haul Freighter", "a leader line wrapped at statusWrapChars reads as one");
		Check(ShepherdPanel.Parse("SHEPHERD 1.0.50 · standing by\nShuttle PB\n11:46:15\n─────\nsomething else")?.Leader == null, "a standing-by panel without a leader line names none");
		Check(ShepherdPanel.Parse("SHEPHERD v1.0.21 running\nBase PB") == null, "the Echo's first line is not a panel");
		Check(ShepherdPanel.Parse("Some LCD text") == null, "other text is not a panel");
		Check(ShepherdPanel.AtLeast("1.0.21", 1, 0, 21) && !ShepherdPanel.AtLeast("1.0.5", 1, 0, 21) && ShepherdPanel.AtLeast("1.1.0", 1, 0, 21) && !ShepherdPanel.AtLeast(null, 1, 0, 21), "version comparison");
		Check(!ShepherdPanel.AtLeast("1.0.50", 1, 0, 51) && ShepherdPanel.AtLeast("1.0.51", 1, 0, 51) && ShepherdPanel.AtLeast("1.1.0", 1, 0, 51), "1.0.50 is before 1.0.51, which crafts the renamed Warfare 3 blueprints");
	}

	// A1 and A2: the default Custom Data marks SHEPHERD and gives the defaults.
	private static void Settings(string fixtures)
	{
		string text = File.ReadAllText(Path.Combine(fixtures, "settings-defaults.ini"));
		Check(ShepherdConfig.Looks(text), "settings-defaults.ini: detected as a SHEPHERD block's Custom Data");
		ShepherdConfig config = ShepherdConfig.Parse(text);
		Check(config.ReactorFillPct == 15.0 && config.GasGenFillPct == 50.0 && config.RefineryFillPct == 30.0, "settings-defaults.ini: fill % 15 / 50 / 30");
		Check(config.BottleSweepMinutes == 3.0, "settings-defaults.ini: bottleSweepMinutes 3");
		Check(!config.DockedFuel && !config.DockedProduction, "settings-defaults.ini: dockedFuel and dockedProduction false");
		Check(!config.AutoUnloadShip, "settings-defaults.ini: autoUnloadShip false");
		Check(ShepherdConfig.Parse("[Settings]\nrefineryFillPct=30\nautoUnloadShip=TRUE").AutoUnloadShip, "autoUnloadShip=TRUE: true");
		Check(!ShepherdConfig.Looks("[Settings]\nreactorFillPct=15"), "no refineryFillPct: not SHEPHERD");
		Check(!ShepherdConfig.Looks("[Other]\nrefineryFillPct=30"), "refineryFillPct outside [Settings]: not SHEPHERD");
	}

	// A2 "How a value is read".
	private static void ReadingRules()
	{
		Check(ShepherdConfig.Parse("[Settings]\nrefineryFillPct=30\nrefineryFillPct2=0").RefineryFillPct == 30.0, "other keys don't count");
		Check(ShepherdConfig.Parse("[Settings]\nrefineryFillPct=0 ; SSM does it").RefineryFillPct == 0.0, "a ; comment is cut off");
		Check(ShepherdConfig.Parse("[Settings]\nRefineryFillPct=0").RefineryFillPct == 30.0, "keys are case-sensitive (wrong case: default)");
		Check(ShepherdConfig.Parse("[Settings]\nrefineryFillPct=150").RefineryFillPct == 30.0, "out of range: default");
		Check(ShepherdConfig.Parse("[Settings]\nreactorFillPct=-1").ReactorFillPct == 15.0, "negative fill %: default");
		Check(ShepherdConfig.Parse("[Settings]\ngasGenFillPct=12,5").GasGenFillPct == 50.0, "a comma decimal doesn't parse: default");
		Check(ShepherdConfig.Parse("[Settings]\ngasGenFillPct=12.5").GasGenFillPct == 12.5, "a . decimal parses");
		Check(ShepherdConfig.Parse("[Settings]\nbottleSweepMinutes=0").BottleSweepMinutes == 0.0, "bottleSweepMinutes 0 switches bottles off");
		Check(ShepherdConfig.Parse("[Settings]\nbottleSweepMinutes=-2").BottleSweepMinutes == 3.0, "bottleSweepMinutes below 0: default");
		Check(ShepherdConfig.Parse("[Settings]\ndockedFuel=TRUE").DockedFuel, "booleans in any case");
		Check(!ShepherdConfig.Parse("[Settings]\ndockedFuel=yes").DockedFuel, "a boolean that isn't true/false is false");
	}

	// A5.1: quota lines.
	private static void Quotas()
	{
		ShepherdConfig config = ShepherdConfig.Parse(string.Join("\n",
			"[Reserve]",
			"Component/SteelPlate=500ma",
			"MyObjectBuilder_Component/Motor=100A",
			"Ingot/Iron=All",
			"Component/Girder=AllA",
			"Component/Display=-5",
			"Component/Computer=lots",
			"[Reserve:Ship]",
			"docked=true",
			"Ammo/Missile=20L ; spare",
			"[Categories]",
			"MyObjectBuilder_Ingot/Uranium=Fuel"));
		ShepherdQuota plate = config.Quotas.FirstOrDefault(q => q.Item == "Component/SteelPlate");
		Check(plate != null && plate.Mode == "M" && plate.Auto && plate.Target == 500.0 && plate.Pool == "", "500ma: M with A, letters in any case, default pool");
		Check(config.Quotas.Any(q => q.Item == "Component/Motor" && q.Mode == "" && q.Auto), "MyObjectBuilder_ prefix stripped; plain amount with A");
		Check(config.Quotas.Any(q => q.Item == "Ingot/Iron" && q.Mode == "All"), "All");
		Check(!config.Quotas.Any(q => q.Item == "Component/Girder" || q.Item == "Component/Display" || q.Item == "Component/Computer"), "AllA, a negative and text are ignored");
		Check(!config.Quotas.Any(q => q.Item == "docked"), "docked=true is a pool setting, not an item");
		Check(config.Quotas.Any(q => q.Item == "Ammo/Missile" && q.Mode == "L" && !q.Auto && q.Pool == "Ship"), "a named pool, with a ; comment cut off");
		Check(config.Categories.TryGetValue("Ingot/Uranium", out string category) && category == "Fuel", "[Categories] line, prefix stripped");
		Check(config.AutoQuotas("Component/SteelPlate").Count() == 1 && !config.AutoQuotas("Ammo/Missile").Any(), "quota lines with A");
	}

	// A1, A3, A4: tags in block names. From 1.0.71 any tag can end in .N (a screen); from 1.0.76 a reserve tag can
	// carry a page, /N above 0, before the screen. [SHEPHERD-LIGHT] is a status light, never a panel of its own.
	private static void Tags()
	{
		ShepherdTag tag = ShepherdTag.Parse("Cockpit [SHEPHERD.1]");
		Check(tag != null && tag.Status && tag.StatusScreen == 1, "[SHEPHERD.1]: the status panel, on screen 1");
		tag = ShepherdTag.Parse("LCD [SHEPHERD]");
		Check(tag != null && tag.Status && tag.StatusScreen == 0, "[SHEPHERD]: the status panel, on screen 0");
		tag = ShepherdTag.Parse("Status [SHEPHERD] [SHEPHERD-LIGHT]");
		Check(tag != null && tag.Status && tag.StatusScreen == 0 && tag.Tags == 2, "Status [SHEPHERD] [SHEPHERD-LIGHT]: still the status panel, screen 0, two screens' worth of tags");
		tag = ShepherdTag.Parse("Light [SHEPHERD-LIGHT]");
		Check(tag != null && !tag.Status && !tag.Owned, "[SHEPHERD-LIGHT] alone: not a status panel");
		tag = ShepherdTag.Parse("PB [SHEPHERD-LOG.1]");
		Check(tag != null && !tag.Status && !tag.Owned && !tag.Off, "[SHEPHERD-LOG.1]: nothing Stockpile Manager acts on");
		tag = ShepherdTag.Parse("Cargo [SHEPHERD:Ores.1]");
		Check(tag != null && tag.Destination && !tag.Status, "[SHEPHERD:Ores.1]: a category container");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-RESERVE/2]")?.Reserve == true, "[SHEPHERD-RESERVE/2]: a reserve container (default pool, page 2)");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-RESERVE.1]")?.Reserve == true, "[SHEPHERD-RESERVE.1]: a reserve container (screen 1)");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-RESERVE:Ammo/2.1]")?.Reserve == true, "[SHEPHERD-RESERVE:Ammo/2.1]: a reserve container");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-RESERVE:Ammo/0]")?.Reserve == true, "[SHEPHERD-RESERVE:Ammo/0]: a reserve container (the pool Ammo/0)");
		Check(ShepherdTag.Parse("Cargo [shepherd-reserve:Ammo]")?.Reserve == true, "keyword and scope in any case");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-RESERVED]")?.Reserve != true, "[SHEPHERD-RESERVED] is not a reserve tag");
		Check(ShepherdTag.Parse("Cargo [SHEPHERD-Off.1]")?.Off == true, "[SHEPHERD-Off.1]: still Off (the screen is ignored on an inventory block)");
		Check(ShepherdTag.Parse("Assembler [SHEPHERD-Main.0]")?.Main == true, "[SHEPHERD-Main.0]: still Main");
		tag = ShepherdTag.Parse("PB [SHEPHERD.2] [SHEPHERD.1]");
		Check(tag != null && tag.StatusScreen == 2, "two status tags: the first one's screen");
		Check(ShepherdTag.Parse("Cargo [Other]") == null, "no SHEPHERD tag: null");
	}

	// Export setup to SHEPHERD: category and pool names are letters and digits only, so none ends in :#N, .N or /N.
	private static void ExportNames()
	{
		System.Collections.Generic.HashSet<string> used = new System.Collections.Generic.HashSet<string>();
		string ammo = ShepherdNames.Unique(used, ShepherdNames.Token("Ammo/2"));
		string ore = ShepherdNames.Unique(used, ShepherdNames.Token("Ore.1"));
		string again = ShepherdNames.Unique(used, ShepherdNames.Token("Ammo/2"));
		Check(ammo == "Ammo2" && ore == "Ore1" && again == "Ammo22", $"block names 'Ammo/2' and 'Ore.1' export as {ammo}, {ore}, {again}");
		Check(new[] { ammo, ore, again, ShepherdNames.ItemToken("Ingot/Iron"), ShepherdNames.Token("Box [x]:#2, y") }.All(n => n.All(char.IsLetterOrDigit)), "exported names have no / . : # [ ] or ,");
		Check(ShepherdNames.ItemToken("Ingot/Iron") == "IronIngot", "an item's category name is IronIngot for Ingot/Iron");
	}
}
