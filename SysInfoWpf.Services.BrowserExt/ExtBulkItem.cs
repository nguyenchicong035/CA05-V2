using System.Collections.Generic;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class ExtBulkItem
{
	public string Key = "";

	public string Name = "";

	public BrowserExtension Ext;

	public bool Curated = true;

	public Dictionary<BrowserKind, ExtBrowserState> States = new Dictionary<BrowserKind, ExtBrowserState>();

	public Dictionary<BrowserKind, string> Ids = new Dictionary<BrowserKind, string>();

	public string IdFor(BrowserKind b)
	{
		string text;
		if (Ext == null)
		{
			if (!Ids.TryGetValue(b, out var value))
			{
				return "";
			}
			text = value;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = Ext.IdFor(b);
		}
		return text;
	}

	public ExtBrowserState StateOf(BrowserKind b)
	{
		if (!States.TryGetValue(b, out var value))
		{
			return ExtBrowserState.NotSupported;
		}
		return value;
	}
}
