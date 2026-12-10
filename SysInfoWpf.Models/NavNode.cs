using System.Collections.Generic;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class NavNode
{
	public string Title { get; set; }

	public string Key { get; set; }

	public string Icon { get; set; }

	public List<NavNode> Children { get; set; } = new List<NavNode>();

	public string Description { get; set; }

	public bool IsSelected { get; set; }

	public bool IsGroup => Children.Count > 0;

	public override string ToString()
	{
		string text;
		if (!LanguageManager.IsEnglish)
		{
			text = Title;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = LanguageManager.Translate(Title ?? "", toEnglish: true);
		}
		return text;
	}
}
