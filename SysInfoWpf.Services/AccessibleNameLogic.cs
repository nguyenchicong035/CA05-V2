using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class AccessibleNameLogic
{
	public static string Pick(string content, IEnumerable<string> texts, string toolTip)
	{
		string text = Clean(content);
		if (text != null)
		{
			return text;
		}
		if (texts != null)
		{
			foreach (string text3 in texts)
			{
				string text2 = Clean(text3);
				if (text2 != null)
				{
					return text2;
				}
			}
		}
		return Clean(toolTip);
	}

	public static bool IsTypeNameText(string text, string typeFullName)
	{
		if (string.IsNullOrEmpty(text))
		{
			return true;
		}
		if (!string.IsNullOrEmpty(typeFullName) && string.Equals(text, typeFullName, StringComparison.Ordinal))
		{
			return true;
		}
		if (!text.StartsWith("SysInfoWpf.", StringComparison.Ordinal) && !text.StartsWith("System.Windows.", StringComparison.Ordinal))
		{
			return text.StartsWith("Item: SysInfoWpf.", StringComparison.Ordinal);
		}
		return true;
	}

	public static string Clean(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		s = s.Trim();
		string text = s;
		foreach (char c in text)
		{
			if (!char.IsWhiteSpace(c) && (c < '\ue000' || c > '\uf8ff') && c != '▾' && c != '◀' && c != '▶')
			{
				return s;
			}
		}
		return null;
	}
}
