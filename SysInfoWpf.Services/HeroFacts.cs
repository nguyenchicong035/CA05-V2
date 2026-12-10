using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class HeroFacts
{
	public string Title = "";

	public string Subtitle = "";

	public List<KeyValuePair<string, string>> Chips = new List<KeyValuePair<string, string>>();

	public bool Any
	{
		get
		{
			if (Title.Length <= 0)
			{
				return Chips.Count > 0;
			}
			return true;
		}
	}

	public string Chip(string label)
	{
		return Chips.FirstOrDefault((KeyValuePair<string, string> c) => c.Key == label).Value ?? "";
	}
}
