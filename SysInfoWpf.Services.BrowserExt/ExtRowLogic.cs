using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtRowLogic
{
	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.CultureInvariant);

	public static ExtChipKind? Chip(ExtBrowserState s, bool waitingEnable)
	{
		if (waitingEnable)
		{
			return ExtChipKind.Waiting;
		}
		switch (s)
		{
		case ExtBrowserState.Installed:
		case ExtBrowserState.InstalledByQa:
			return ExtChipKind.Have;
		case ExtBrowserState.Pending:
			return ExtChipKind.Waiting;
		case ExtBrowserState.NotInstalled:
			return ExtChipKind.Missing;
		default:
			return null;
		}
	}

	public static (string Vi, string En) ChipText(BrowserKind b, ExtChipKind k)
	{
		string text = ((b == BrowserKind.Chrome) ? "Chrome" : "Edge");
		return k switch
		{
			ExtChipKind.Have => (Vi: text + ": Đã có", En: text + ": Installed"), 
			ExtChipKind.Waiting => (Vi: text + ": Chờ bật", En: text + ": Waiting to enable"), 
			_ => (Vi: text + ": Chưa cài", En: text + ": Not installed"), 
		};
	}

	public static string OneLine(string s)
	{
		return Spaces.Replace(s ?? "", " ").Trim();
	}

	public static List<ExtWebItem> Sort(IEnumerable<ExtWebItem> items, ExtSort sort)
	{
		List<ExtWebItem> list = (items ?? Enumerable.Empty<ExtWebItem>()).Where((ExtWebItem i) => i != null).ToList();
		return sort switch
		{
			ExtSort.Rating => (from p in list.Select((ExtWebItem x, int i) => (x: x, i: i))
				orderby p.x.Rating descending, p.x.Ratings descending, p.i
				select p.x).ToList(), 
			ExtSort.Users => (from p in list.Select((ExtWebItem x, int i) => (x: x, i: i))
				orderby p.x.Users descending, p.i
				select p.x).ToList(), 
			_ => list, 
		};
	}
}
