using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SacrificialStockpileManager;

// What SSM reads from a SHEPHERD script, parsed the way SHEPHERD itself reads it (its INTEGRATION.md, Part A). This
// file uses no game types, so Tests/ can check it against SHEPHERD's sample files (SHEPHERD.Tests/Fixtures).

/// <summary>One line of a [Reserve] or [Reserve:Name] section: an item kept at an amount, maybe with automatic production.</summary>
internal sealed class ShepherdQuota
{
	public string Pool;

	public string Item;

	/// <summary>"", "M", "L" or "All".</summary>
	public string Mode;

	public double Target;

	/// <summary>The trailing A: the script produces toward the amount (crafts, or refines an ingot).</summary>
	public bool Auto;

	public string Text => Mode == "All" ? "All" : Target.ToString("0.##", CultureInfo.InvariantCulture) + Mode + (Auto ? "A" : "");

	/// <summary>
	/// Reads a quota value as the script does: a plain non-negative amount, then M or L, then A (letters in any case);
	/// or All. Anything else (AllA, a reordered or repeated letter, a negative, text) is ignored by the script: null.
	/// </summary>
	public static ShepherdQuota Parse(string pool, string item, string value)
	{
		string s = (value ?? "").Trim();
		if (s.Length == 0)
		{
			return null;
		}
		if (s.Equals("All", StringComparison.OrdinalIgnoreCase))
		{
			return new ShepherdQuota { Pool = pool, Item = item, Mode = "All" };
		}
		bool auto = char.ToUpperInvariant(s[s.Length - 1]) == 'A';
		if (auto)
		{
			s = s.Substring(0, s.Length - 1);
			if (s.Equals("All", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
		}
		string mode = "";
		char last = s.Length > 0 ? char.ToUpperInvariant(s[s.Length - 1]) : ' ';
		if (last == 'M' || last == 'L')
		{
			mode = last.ToString();
			s = s.Substring(0, s.Length - 1);
		}
		if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double target) || target < 0.0)
		{
			return null;
		}
		return new ShepherdQuota { Pool = pool, Item = item, Mode = mode, Target = target, Auto = auto };
	}
}

/// <summary>A programmable block's Custom Data read as INI, the way MyIni splits it: sections, then key=value lines in order.</summary>
internal static class ShepherdIni
{
	/// <summary>Sections in order, each with its key=value lines as written (key names keep their case; values are raw).</summary>
	public static List<KeyValuePair<string, List<KeyValuePair<string, string>>>> Read(string text)
	{
		List<KeyValuePair<string, List<KeyValuePair<string, string>>>> sections = new List<KeyValuePair<string, List<KeyValuePair<string, string>>>>();
		List<KeyValuePair<string, string>> current = null;
		foreach (string raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
		{
			string line = raw.Trim();
			// MyIni stops at a line of three dashes: what follows is free text.
			if (line == "---")
			{
				break;
			}
			if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal))
			{
				continue;
			}
			if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
			{
				current = new List<KeyValuePair<string, string>>();
				sections.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>(line.Substring(1, line.Length - 2).Trim(), current));
				continue;
			}
			if (current == null)
			{
				continue;
			}
			// A line starting with | continues the last value on a new line.
			if (line.StartsWith("|", StringComparison.Ordinal) && current.Count > 0)
			{
				KeyValuePair<string, string> last = current[current.Count - 1];
				current[current.Count - 1] = new KeyValuePair<string, string>(last.Key, last.Value + "\n" + line.Substring(1));
				continue;
			}
			int equals = line.IndexOf('=');
			if (equals > 0)
			{
				current.Add(new KeyValuePair<string, string>(line.Substring(0, equals).Trim(), line.Substring(equals + 1).Trim()));
			}
		}
		return sections;
	}

	/// <summary>The value as SHEPHERD reads it: cut at the first ; and trimmed.</summary>
	public static string Value(string raw)
	{
		if (raw == null)
		{
			return null;
		}
		int semi = raw.IndexOf(';');
		return (semi >= 0 ? raw.Substring(0, semi) : raw).Trim();
	}
}

/// <summary>The parts of a SHEPHERD programmable block's Custom Data that decide which jobs it does.</summary>
internal sealed class ShepherdConfig
{
	public const double DefaultReactorFillPct = 15.0;

	public const double DefaultGasGenFillPct = 50.0;

	public const double DefaultRefineryFillPct = 30.0;

	public const double DefaultBottleSweepMinutes = 3.0;

	public double ReactorFillPct = DefaultReactorFillPct;

	public double GasGenFillPct = DefaultGasGenFillPct;

	public double RefineryFillPct = DefaultRefineryFillPct;

	public double BottleSweepMinutes = DefaultBottleSweepMinutes;

	public bool DockedProduction;

	public bool DockedFuel;

	/// <summary>From 1.0.50: docked ships are unloaded whenever they're docked, not only on unloadShip.</summary>
	public bool AutoUnloadShip;

	/// <summary>[Categories]: item key to category, for items moved out of their built-in category.</summary>
	public readonly Dictionary<string, string> Categories = new Dictionary<string, string>();

	public readonly List<ShepherdQuota> Quotas = new List<ShepherdQuota>();

	/// <summary>A SHEPHERD block's Custom Data has a [Settings] section with the key refineryFillPct (it adds missing keys on its first save).</summary>
	public static bool Looks(string customData)
	{
		return !string.IsNullOrEmpty(customData) && customData.IndexOf("refineryFillPct", StringComparison.Ordinal) >= 0 && Settings(ShepherdIni.Read(customData)).Any(k => k.Key == "refineryFillPct");
	}

	private static IEnumerable<KeyValuePair<string, string>> Settings(List<KeyValuePair<string, List<KeyValuePair<string, string>>>> sections)
	{
		return sections.Where(s => s.Key.Equals("Settings", StringComparison.OrdinalIgnoreCase)).SelectMany(s => s.Value);
	}

	/// <summary>
	/// Reads the job switches exactly as SHEPHERD does: key names are case-sensitive, a value is cut at the first ;,
	/// a number counts only when it parses (. as the decimal mark) and is in range (otherwise the default applies),
	/// and a boolean is true/false in any case (anything else is false). Quota keys may carry MyObjectBuilder_.
	/// </summary>
	public static ShepherdConfig Parse(string customData)
	{
		ShepherdConfig config = new ShepherdConfig();
		List<KeyValuePair<string, List<KeyValuePair<string, string>>>> sections = ShepherdIni.Read(customData);
		foreach (KeyValuePair<string, string> setting in Settings(sections))
		{
			string value = ShepherdIni.Value(setting.Value);
			switch (setting.Key)
			{
			case "reactorFillPct":
				config.ReactorFillPct = Number(value, 0.0, 100.0, config.ReactorFillPct);
				break;
			case "gasGenFillPct":
				config.GasGenFillPct = Number(value, 0.0, 100.0, config.GasGenFillPct);
				break;
			case "refineryFillPct":
				config.RefineryFillPct = Number(value, 0.0, 100.0, config.RefineryFillPct);
				break;
			case "bottleSweepMinutes":
				config.BottleSweepMinutes = Number(value, 0.0, double.MaxValue, config.BottleSweepMinutes);
				break;
			case "dockedProduction":
				config.DockedProduction = bool.TryParse(value, out bool production) && production;
				break;
			case "dockedFuel":
				config.DockedFuel = bool.TryParse(value, out bool fuel) && fuel;
				break;
			case "autoUnloadShip":
				config.AutoUnloadShip = bool.TryParse(value, out bool unload) && unload;
				break;
			}
		}
		foreach (KeyValuePair<string, List<KeyValuePair<string, string>>> section in sections)
		{
			bool categories = section.Key == "Categories";
			string pool = null;
			if (section.Key.StartsWith("Reserve", StringComparison.OrdinalIgnoreCase))
			{
				string after = section.Key.Substring(7);
				pool = after.Length == 0 ? "" : after[0] == ':' ? after.Substring(1) : null;
			}
			if (!categories && pool == null)
			{
				continue;
			}
			foreach (KeyValuePair<string, string> line in section.Value)
			{
				string item = line.Key.StartsWith("MyObjectBuilder_", StringComparison.Ordinal) ? line.Key.Substring(16) : line.Key;
				string value = ShepherdIni.Value(line.Value);
				if (categories)
				{
					if (item.IndexOf('/') > 0 && !string.IsNullOrWhiteSpace(value))
					{
						config.Categories[item] = value;
					}
				}
				else if (line.Key != "docked")
				{
					ShepherdQuota quota = ShepherdQuota.Parse(pool, item, value);
					if (quota != null)
					{
						config.Quotas.Add(quota);
					}
				}
			}
		}
		return config;
	}

	private static double Number(string text, double low, double high, double fallback)
	{
		return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= low && value <= high ? value : fallback;
	}

	/// <summary>The quota lines that produce toward or take apart an item, from every pool.</summary>
	public IEnumerable<ShepherdQuota> AutoQuotas(string item)
	{
		return Quotas.Where(q => q.Auto && q.Item == item);
	}
}

/// <summary>
/// A [SHEPHERD] status panel: line 1 "SHEPHERD &lt;version&gt; · &lt;health&gt;", line 2 the drawing block's name, line 3 a
/// clock that changes on every redraw. The lines after the last rule are informative only (what it's doing and what
/// needs the player); SSM shows them but builds nothing on them.
/// </summary>
internal sealed class ShepherdPanel
{
	public const string Working = "working";

	public const string Idle = "idle";

	public const string Learning = "learning";

	public const string Halted = "HALTED";

	public const string StandingBy = "standing by";

	private static readonly Regex s_firstLine = new Regex(@"^SHEPHERD (\d+\.\d+\.\d+) · (.+)$", RegexOptions.CultureInvariant);

	public string Version;

	public string Health;

	public string Name;

	public string Clock;

	public List<string> Messages = new List<string>();

	/// <summary>
	/// On a standing-by panel, the leader from its last line "&lt;PB name&gt; on &lt;grid name&gt; leads" (B2), as
	/// "&lt;PB name&gt; on &lt;grid name&gt;" (either name can contain " on ", so it's matched whole); else null.
	/// </summary>
	public string Leader;

	/// <summary>SHEPHERD is doing its jobs (learning moves nothing on purpose, which is still its job).</summary>
	public bool Running => Health == Working || Health == Idle || Health == Learning;

	public static ShepherdPanel Parse(string text)
	{
		string[] lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
		Match first = s_firstLine.Match(lines[0].TrimEnd());
		if (!first.Success)
		{
			return null;
		}
		ShepherdPanel panel = new ShepherdPanel
		{
			Version = first.Groups[1].Value,
			Health = first.Groups[2].Value.Trim(),
			Name = lines.Length > 1 ? lines[1].Trim() : "",
			Clock = lines.Length > 2 ? lines[2].Trim() : ""
		};
		int rule = Array.FindLastIndex(lines, l => l.Trim().Length >= 3 && l.Trim().Trim('─').Length == 0);
		if (rule >= 3)
		{
			// A long message is wrapped onto lines starting with two spaces, which no message does (1.0.45).
			foreach (string line in lines.Skip(rule + 1).Where(l => l.Trim().Length > 0))
			{
				if (line.StartsWith("  ", StringComparison.Ordinal) && panel.Messages.Count > 0)
				{
					panel.Messages[panel.Messages.Count - 1] += " " + line.Trim();
				}
				else
				{
					panel.Messages.Add(line.Trim());
				}
			}
		}
		string last = panel.Messages.LastOrDefault();
		if (panel.Health == StandingBy && last != null && last.EndsWith(" leads", StringComparison.Ordinal) && last.Contains(" on "))
		{
			panel.Leader = last.Substring(0, last.Length - " leads".Length);
		}
		return panel;
	}

	/// <summary>Whether a version is at least major.minor.patch (false when it's unknown).</summary>
	public static bool AtLeast(string version, int major, int minor, int patch)
	{
		string[] parts = (version ?? "").Split('.');
		if (parts.Length != 3 || !int.TryParse(parts[0], out int a) || !int.TryParse(parts[1], out int b) || !int.TryParse(parts[2], out int c))
		{
			return false;
		}
		return a != major ? a > major : b != minor ? b > minor : c >= patch;
	}
}

/// <summary>
/// What a block's name says to a SHEPHERD script: its bracket tags (INTEGRATION.md A1, A3, A4). From 1.0.71 any tag
/// can end in .N to pick screen N of its block (counted from 0), and from 1.0.76 a reserve tag can carry a page,
/// /N above 0, before the screen ([SHEPHERD-RESERVE:Ammo/2.1]). On a block with an inventory both are ignored, so
/// such a tag keeps its meaning. [SHEPHERD-LIGHT] (a status light) is no panel of its own: "Status [SHEPHERD]
/// [SHEPHERD-LIGHT]" is still the status panel, with the same text.
/// </summary>
internal sealed class ShepherdTag
{
	public const string Keyword = "SHEPHERD";

	/// <summary>[SHEPHERD] or [SHEPHERD.N]: the status screen.</summary>
	public bool Status;

	/// <summary>The screen of the first status tag: SHEPHERD draws one status panel per block.</summary>
	public int StatusScreen;

	/// <summary>[SHEPHERD-Off]: the script leaves the block alone.</summary>
	public bool Off;

	/// <summary>[SHEPHERD-Split]: on a connector, nothing beyond it is managed.</summary>
	public bool Split;

	public bool Main;

	public bool Coop;

	/// <summary>[SHEPHERD:...] on a block with an inventory: a category container.</summary>
	public bool Destination;

	/// <summary>
	/// [SHEPHERD:N] with N a number (0-100, decimals allowed): on a reactor, gas generator or refinery (see
	/// ShepherdLink.HasFill) that machine's own fill %, over the [Settings] one, and no destination (SHEPHERD 1.0.85).
	/// -1 when the tag isn't a number. On any other block a number is still a category.
	/// </summary>
	public double FillPct = -1.0;

	/// <summary>[SHEPHERD-RESERVE] or [SHEPHERD-RESERVE:Name]: a reserve-pool container.</summary>
	public bool Reserve;

	/// <summary>How many SHEPHERD tags the name has: on a block without an inventory, each is a screen SHEPHERD draws.</summary>
	public int Tags;

	/// <summary>Containers the script fills itself: Stockpile Manager never moves items into or out of them.</summary>
	public bool Owned => Destination || Reserve;

	/// <summary>The tags in a block name, or null when it has none.</summary>
	public static ShepherdTag Parse(string name)
	{
		if (string.IsNullOrEmpty(name) || name.IndexOf("[" + Keyword, StringComparison.OrdinalIgnoreCase) < 0)
		{
			return null;
		}
		ShepherdTag tag = null;
		int i = 0;
		while (i < name.Length)
		{
			int open = name.IndexOf('[', i);
			if (open < 0)
			{
				break;
			}
			int close = name.IndexOf(']', open + 1);
			if (close < 0)
			{
				break;
			}
			string inner = name.Substring(open + 1, close - open - 1);
			i = close + 1;
			if (!inner.StartsWith(Keyword, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string rest = inner.Substring(Keyword.Length);
			// A1/A3/A4: a trailing .N picks the screen (0 included).
			int screen = 0;
			if (TrailingNumber(rest, '.', out int dot, out int n))
			{
				screen = n;
				rest = rest.Substring(0, dot);
			}
			bool reserve = rest.StartsWith("-RESERVE", StringComparison.OrdinalIgnoreCase);
			// A4: a reserve tag's /N (above 0) is a page; /0 stays part of the pool name.
			if (reserve && TrailingNumber(rest, '/', out int slash, out int page) && page > 0)
			{
				rest = rest.Substring(0, slash);
			}
			tag ??= new ShepherdTag();
			tag.Tags++;
			if (rest.Length == 0)
			{
				if (!tag.Status)
				{
					tag.Status = true;
					tag.StatusScreen = screen;
				}
			}
			else if (rest[0] == ':')
			{
				tag.Destination = true;
				if (double.TryParse(inner.Substring(Keyword.Length + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double fill) && fill >= 0.0 && fill <= 100.0)
				{
					tag.FillPct = fill;
				}
			}
			else if (rest[0] == '-')
			{
				string scope = rest.Substring(1);
				if (scope.Equals("Off", StringComparison.OrdinalIgnoreCase))
				{
					tag.Off = true;
				}
				else if (scope.Equals("Split", StringComparison.OrdinalIgnoreCase))
				{
					tag.Split = true;
				}
				else if (scope.Equals("Main", StringComparison.OrdinalIgnoreCase))
				{
					tag.Main = true;
				}
				else if (scope.Equals("Coop", StringComparison.OrdinalIgnoreCase))
				{
					tag.Coop = true;
				}
				else if (reserve && (scope.Length == 7 || scope[7] == ':'))
				{
					tag.Reserve = true;
				}
			}
		}
		return tag;
	}

	/// <summary>Whether text ends in the separator and digits; the separator's index and the number.</summary>
	private static bool TrailingNumber(string text, char separator, out int index, out int number)
	{
		number = 0;
		int start = text.Length;
		while (start > 0 && char.IsDigit(text[start - 1]))
		{
			start--;
		}
		index = start - 1;
		return start < text.Length && index >= 0 && text[index] == separator
			&& int.TryParse(text.Substring(start), NumberStyles.None, CultureInfo.InvariantCulture, out number);
	}
}

/// <summary>The category and pool names Export setup to SHEPHERD writes.</summary>
internal static class ShepherdNames
{
	/// <summary>A category name for one item, with its type so items of different types don't share it: Ingot/Iron is IronIngot.</summary>
	public static string ItemToken(string key)
	{
		int slash = key.IndexOf('/');
		return slash < 0 ? Token(key) : Token(key.Substring(slash + 1)) + Token(key.Substring(0, slash));
	}

	/// <summary>
	/// A category or pool name: letters and digits only. A tag ends at the first ], a category list splits at commas, a
	/// trailing :#N is read as a priority, a trailing .N as a screen and /N as a page (1.0.71, 1.0.76), and a pool
	/// name is also a Custom Data section header.
	/// </summary>
	public static string Token(string name)
	{
		string token = new string((name ?? "").Where(char.IsLetterOrDigit).ToArray());
		return token.Length == 0 ? "Item" : token;
	}

	/// <summary>The name, or the name with 2, 3... appended (bare digits, never a separator) when it's taken.</summary>
	public static string Unique(HashSet<string> used, string name)
	{
		string candidate = name;
		for (int i = 2; !used.Add(candidate); i++)
		{
			candidate = name + i;
		}
		return candidate;
	}
}
