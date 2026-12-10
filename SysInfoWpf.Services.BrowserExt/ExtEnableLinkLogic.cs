using System;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtEnableLinkLogic
{
	public const int CopyAttempts = 5;

	public const string EdgeStoreDetail = "https://microsoftedge.microsoft.com/addons/detail/";

	public static string PageUrl(BrowserKind b, BrowserExtension e)
	{
		if (e != null)
		{
			return BrowserExtLogic.ExtensionsPageUrl(b, e.IdFor(b));
		}
		return "";
	}

	public static string FallbackUrl(BrowserKind b, BrowserExtension e)
	{
		if (e == null)
		{
			return "";
		}
		if (b == BrowserKind.Edge && BrowserExtensionParser.IsExtensionId(e.EdgeId) && !BrowserExtLogic.EdgeFromChromeStore(e, b))
		{
			return "https://microsoftedge.microsoft.com/addons/detail/" + e.EdgeId;
		}
		return ExtWebSearchLogic.StoreUrl(e.ChromeId);
	}

	public static string EdgeStoreArgs(string chromeId)
	{
		string text = ExtWebSearchLogic.StoreUrl(chromeId);
		if (text.Length != 0)
		{
			return "\"" + text + "\"";
		}
		return "";
	}

	public static bool TryCopy(Action<string> set, string text, int attempts = 5, Action wait = null)
	{
		if (set == null || string.IsNullOrEmpty(text))
		{
			return false;
		}
		for (int i = 0; i < Math.Max(1, attempts); i++)
		{
			try
			{
				set(text);
				return true;
			}
			catch (ExternalException)
			{
				if (i < attempts - 1)
				{
					wait?.Invoke();
				}
			}
		}
		return false;
	}
}
