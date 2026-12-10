using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtBulkLogic
{
	public static ExtBrowserState StateOf(bool supported, bool browserPresent, bool regKey, bool inProfile)
	{
		if (!supported)
		{
			return ExtBrowserState.NotSupported;
		}
		if (inProfile)
		{
			if (!regKey)
			{
				return ExtBrowserState.Installed;
			}
			return ExtBrowserState.InstalledByQa;
		}
		if (!browserPresent)
		{
			return ExtBrowserState.BrowserMissing;
		}
		if (!regKey)
		{
			return ExtBrowserState.NotInstalled;
		}
		return ExtBrowserState.Pending;
	}

	public static List<ExtBulkOp> Plan(IEnumerable<ExtBulkItem> items, bool install, ExtTarget target, IEnumerable<BrowserKind> present)
	{
		List<ExtBulkOp> list = new List<ExtBulkOp>();
		HashSet<BrowserKind> hashSet = (present ?? Enumerable.Empty<BrowserKind>()).ToHashSet();
		HashSet<(string, BrowserKind)> hashSet2 = new HashSet<(string, BrowserKind)>();
		foreach (ExtBulkItem item in items ?? Enumerable.Empty<ExtBulkItem>())
		{
			if (item == null)
			{
				continue;
			}
			foreach (BrowserKind item2 in BrowserExtTarget.BrowsersOf(target))
			{
				string text = item.IdFor(item2);
				if (!BrowserExtensionParser.IsExtensionId(text) || !hashSet2.Add((item.Key, item2)))
				{
					continue;
				}
				ExtBrowserState extBrowserState = item.StateOf(item2);
				if (install)
				{
					if (item.Ext != null && !item.Ext.UsesZip && hashSet.Contains(item2) && extBrowserState == ExtBrowserState.NotInstalled)
					{
						list.Add(new ExtBulkOp(item.Key, item2, text, ExtBulkOpKind.WriteKey));
					}
					continue;
				}
				switch (BrowserExtLogic.RemoveAction(extBrowserState))
				{
				case ExtRemoveAction.DeleteRegistry:
					list.Add(new ExtBulkOp(item.Key, item2, text, ExtBulkOpKind.DeleteKey));
					break;
				case ExtRemoveAction.OpenExtensionsPage:
					list.Add(new ExtBulkOp(item.Key, item2, text, ExtBulkOpKind.OpenPage));
					break;
				}
			}
		}
		return list;
	}

	public static int ItemCount(IEnumerable<ExtBulkOp> ops)
	{
		return (ops ?? Enumerable.Empty<ExtBulkOp>()).Select((ExtBulkOp o) => o.Key).Distinct(StringComparer.Ordinal).Count();
	}

	public static List<ExtBulkItem> NeedsConfirm(IEnumerable<ExtBulkItem> items, IEnumerable<ExtBulkOp> ops)
	{
		HashSet<string> keys = (from o in ops ?? Enumerable.Empty<ExtBulkOp>()
			where o.Kind == ExtBulkOpKind.WriteKey
			select o.Key).ToHashSet(StringComparer.Ordinal);
		return (items ?? Enumerable.Empty<ExtBulkItem>()).Where((ExtBulkItem i) => i != null && !i.Curated && keys.Contains(i.Key)).ToList();
	}

	public static ExtBulkResult Execute(IExtRegistry reg, IEnumerable<ExtBulkItem> items, IEnumerable<ExtBulkOp> ops, bool is64, Action<ExtBulkOp, Exception> onError = null)
	{
		ExtBulkResult extBulkResult = new ExtBulkResult();
		Dictionary<string, ExtBulkItem> dictionary = new Dictionary<string, ExtBulkItem>(StringComparer.Ordinal);
		foreach (ExtBulkItem item in items ?? Enumerable.Empty<ExtBulkItem>())
		{
			if (item != null)
			{
				dictionary[item.Key] = item;
			}
		}
		foreach (ExtBulkOp item2 in ops ?? Enumerable.Empty<ExtBulkOp>())
		{
			try
			{
				switch (item2.Kind)
				{
				case ExtBulkOpKind.WriteKey:
				{
					List<ExtRegWrite> list = ((dictionary.TryGetValue(item2.Key, out var value) && value.Ext != null) ? BrowserExtLogic.InstallWrites(value.Ext, new BrowserKind[1] { item2.Browser }, is64) : new List<ExtRegWrite>());
					if (list.Count == 0)
					{
						extBulkResult.Failed.Add(item2.Key);
						break;
					}
					BrowserExtLogic.Apply(reg, list);
					if (!extBulkResult.Installed.TryGetValue(item2.Key, out var value2))
					{
						value2 = (extBulkResult.Installed[item2.Key] = new List<BrowserKind>());
					}
					value2.Add(item2.Browser);
					break;
				}
				case ExtBulkOpKind.DeleteKey:
					BrowserExtLogic.RemoveRegistry(reg, item2.Browser, item2.ExtId, is64);
					extBulkResult.Removed.Add(item2.Key);
					break;
				default:
					extBulkResult.OpenPages.Add(item2);
					break;
				}
			}
			catch (Exception arg)
			{
				extBulkResult.Failed.Add(item2.Key);
				onError?.Invoke(item2, arg);
			}
		}
		return extBulkResult;
	}

	public static string Summary(int installed, int removed, int failed, bool english)
	{
		if (english)
		{
			return $"Installed {installed}, removed {removed}, failed {failed}";
		}
		return $"Đã cài {installed}, gỡ {removed}, lỗi {failed}";
	}

	public static string ConfirmManyMessage(IEnumerable<ExtWebItem> items, bool english, string browsers)
	{
		List<ExtWebItem> list = (items ?? Enumerable.Empty<ExtWebItem>()).Where((ExtWebItem i) => i != null).ToList();
		if (list.Count == 1)
		{
			return ExtWebSearchLogic.ConfirmMessage(list[0], english, browsers);
		}
		browsers = (string.IsNullOrEmpty(browsers) ? "Chrome" : browsers);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(english ? $"{list.Count} extensions have not been reviewed by CA05. They come straight from the Chrome Web Store." : $"{list.Count} tiện ích chưa qua CA05 duyệt. Tiện ích lấy thẳng từ Chrome Web Store.");
		foreach (ExtWebItem item in list)
		{
			List<string> list2 = (from p in item.Permissions
				select ExtWebSearchLogic.Permission(p, english) into x
				where x.Risky
				select x.Text).Distinct().ToList();
			stringBuilder.Append("\n\n• ").Append(item.Name);
			if (list2.Count == 0)
			{
				stringBuilder.Append(english ? ": no risky permissions." : ": không xin quyền rủi ro.");
				continue;
			}
			foreach (string item2 in list2)
			{
				stringBuilder.Append("\n   – ").Append(item2);
			}
		}
		stringBuilder.Append("\n\n").Append(english ? ("Only install them if you trust the developers. Install to " + browsers + "?") : ("Chỉ cài nếu bạn tin nhà phát triển. Cài vào " + browsers + "?"));
		return stringBuilder.ToString();
	}
}
