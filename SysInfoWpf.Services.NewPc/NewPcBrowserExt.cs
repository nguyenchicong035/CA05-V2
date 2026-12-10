using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcBrowserExt
{
	public const string GroupId = "bext";

	public const string Prefix = "bext:";

	public const int OrderBase = 9000;

	public const string WebIdPrefix = "cws-";

	public const string IconOpt = "cws_icon";

	public const string UnrevOpt = "cws_unrev";

	public const string TargetKey = "target";

	public const string TargetVerKey = "target_v";

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static string TaskId(BrowserExtension e)
	{
		return "bext:" + e?.Id;
	}

	public static string ExtId(NewPcTask t)
	{
		if (t == null || !t.Id.StartsWith("bext:", StringComparison.Ordinal))
		{
			return "";
		}
		return t.Id.Substring("bext:".Length);
	}

	public static NewPcTask Group(bool anyDefault)
	{
		return new NewPcTask
		{
			Id = "bext",
			Vi = "Tiện ích trình duyệt",
			En = "Browser extensions",
			SubVi = "Chrome / Edge · cài từ cửa hàng chính thức, trình duyệt hỏi bật ở lần mở tới",
			SubEn = "Chrome / Edge · from the official store, the browser asks to enable it on next launch",
			IconKey = "browserext",
			Tab = NewPcTab.BrowserExt,
			Stage = NewPcStage.App,
			Order = 9000,
			IsGroup = true,
			DefaultSelected = anyDefault
		};
	}

	public static NewPcTask Child(BrowserExtension e, int index)
	{
		return new NewPcTask
		{
			Id = TaskId(e),
			Vi = e.Name,
			En = e.NameFor(english: true),
			SubVi = ((e.Publisher.Length > 0) ? (e.Publisher + " · " + e.DescriptionVi) : e.DescriptionVi),
			SubEn = ((e.Publisher.Length > 0) ? (e.Publisher + " · " + e.DescriptionEn) : e.DescriptionEn),
			IconKey = "browserext",
			Tab = NewPcTab.BrowserExt,
			Stage = NewPcStage.App,
			Order = 9001 + index,
			ParentId = "bext",
			DefaultSelected = e.NewPcDefault
		};
	}

	public static (NewPcState S, string Vi, string En) BaseState(IReadOnlyDictionary<BrowserKind, ExtBrowserState> states)
	{
		if (BrowserExtLogic.PresentEverywhere(states))
		{
			return (S: NewPcState.Present, Vi: "", En: "");
		}
		if (states == null || !states.Values.Any((ExtBrowserState s) =>
		{
			bool flag = (uint)s <= 1u;
			return !flag;
		}))
		{
			return (S: NewPcState.Pending, Vi: "máy chưa có Chrome / Edge hợp với tiện ích này — sẽ dò lại lúc chạy", En: "no matching Chrome / Edge on this PC yet — checked again when running");
		}
		return (S: NewPcState.Pending, Vi: "", En: "");
	}

	public static bool IsChild(NewPcTask t)
	{
		if (t != null && !t.IsGroup)
		{
			return t.Id.StartsWith("bext:", StringComparison.Ordinal);
		}
		return false;
	}

	public static bool IsWeb(BrowserExtension e)
	{
		return e?.Id.StartsWith("cws-", StringComparison.Ordinal) ?? false;
	}

	public static bool IsWeb(NewPcTask t)
	{
		if (IsChild(t))
		{
			return ExtId(t).StartsWith("cws-", StringComparison.Ordinal);
		}
		return false;
	}

	public static BrowserExtension CatalogMatch(IEnumerable<BrowserExtension> catalog, string chromeId)
	{
		if (!string.IsNullOrEmpty(chromeId))
		{
			return (catalog ?? Enumerable.Empty<BrowserExtension>()).FirstOrDefault((BrowserExtension e) => e != null && !IsWeb(e) && string.Equals(e.ChromeId, chromeId, StringComparison.Ordinal));
		}
		return null;
	}

	public static (BrowserExtension E, NewPcTask T) WebChild(ExtWebItem it, int order)
	{
		BrowserExtension browserExtension = ExtWebSearchLogic.ToExtension(it);
		if (browserExtension == null)
		{
			return (E: null, T: null);
		}
		string text = ExtWebSearchLogic.Stats(it.Rating, it.Users, english: false);
		string text2 = ExtWebSearchLogic.Stats(it.Rating, it.Users, english: true);
		NewPcTask newPcTask = new NewPcTask
		{
			Id = TaskId(browserExtension),
			Vi = browserExtension.Name,
			En = browserExtension.NameFor(english: true),
			SubVi = (it.Curated ? "Chrome Web Store" : "Chrome Web Store · chưa qua CA05 duyệt"),
			SubEn = (it.Curated ? "Chrome Web Store" : "Chrome Web Store · not reviewed by CA05"),
			IconKey = "browserext",
			Tab = NewPcTab.BrowserExt,
			Stage = NewPcStage.App,
			Order = order,
			ParentId = "bext",
			DefaultSelected = false
		};
		if (text.Length > 0)
		{
			newPcTask.SubVi = newPcTask.SubVi + " · " + text;
			newPcTask.SubEn = newPcTask.SubEn + " · " + text2;
		}
		if (ExtWebSearchLogic.IsStoreIcon(it.IconUrl))
		{
			newPcTask.Options["cws_icon"] = it.IconUrl;
		}
		newPcTask.Options["cws_unrev"] = (it.Curated ? "0" : "1");
		newPcTask.Selected = true;
		bool touched = (newPcTask.DefaultsApplied = true);
		newPcTask.Touched = touched;
		return (E: browserExtension, T: newPcTask);
	}

	public static bool IsWebOption(string key)
	{
		if (!(key == "cws_icon"))
		{
			return key == "cws_unrev";
		}
		return true;
	}

	public static ProfileBrowserExt ToRecord(NewPcTask t)
	{
		if (!IsWeb(t))
		{
			return null;
		}
		string text = ExtId(t).Substring("cws-".Length);
		if (!BrowserExtensionParser.IsExtensionId(text))
		{
			return null;
		}
		string value;
		string value2;
		return new ProfileBrowserExt
		{
			ChromeId = text,
			Name = (t.Vi ?? ""),
			Icon = ((t.Options.TryGetValue("cws_icon", out value) && ExtWebSearchLogic.IsStoreIcon(value)) ? value : ""),
			Unreviewed = (!t.Options.TryGetValue("cws_unrev", out value2) || !(value2 == "0"))
		};
	}

	public static List<ExtWebItem> AcceptRecords(IEnumerable<ProfileBrowserExt> records, BrowserExtSearchConfig cfg)
	{
		if (cfg == null)
		{
			cfg = BrowserExtSearchConfig.Off;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		List<ExtWebItem> list = new List<ExtWebItem>();
		foreach (ProfileBrowserExt item in records ?? Enumerable.Empty<ProfileBrowserExt>())
		{
			string text = (item?.ChromeId ?? "").Trim();
			if (!BrowserExtensionParser.IsExtensionId(text) || cfg.BlockIds.Contains(text) || !hashSet.Add(text))
			{
				continue;
			}
			string text2 = new string((item.Name ?? "").Where((char c) => !char.IsControl(c)).ToArray()).Trim();
			if (text2.Length > 120)
			{
				text2 = text2.Substring(0, 120);
			}
			string low = text2.ToLowerInvariant();
			if (!cfg.BlockWords.Any((string w) => low.Contains(w, StringComparison.Ordinal)))
			{
				list.Add(new ExtWebItem
				{
					Id = text,
					Name = ((text2.Length > 0) ? text2 : text),
					IconUrl = (ExtWebSearchLogic.IsStoreIcon(item.Icon) ? item.Icon : ""),
					Curated = !item.Unreviewed
				});
				if (list.Count >= 200)
				{
					break;
				}
			}
		}
		return list;
	}

	public static HashSet<string> ApplyNewDefaults(IEnumerable<NewPcTask> tasks, ICollection<string> seen)
	{
		HashSet<string> hashSet = new HashSet<string>(seen ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(hashSet, StringComparer.OrdinalIgnoreCase);
		foreach (NewPcTask item in (tasks ?? Enumerable.Empty<NewPcTask>()).Where(IsChild))
		{
			hashSet2.Add(item.Id);
			if (!hashSet.Contains(item.Id))
			{
				NewPcTask newPcTask = item;
				bool flag = item.DefaultSelected;
				if (flag)
				{
					NewPcState state = item.State;
					bool flag2 = ((state == NewPcState.Present || state == NewPcState.Unsupported) ? true : false);
					flag = !flag2;
				}
				newPcTask.Selected = flag;
				item.DefaultsApplied = true;
			}
		}
		return hashSet2;
	}

	public static void SetGroup(IEnumerable<NewPcTask> kids, bool on)
	{
		foreach (NewPcTask item in kids ?? Enumerable.Empty<NewPcTask>())
		{
			item.Selected = on && item.DefaultSelected && item.Plannable;
			item.Touched = true;
		}
	}

	public static int CountCollapsed(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> source = (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) => t != null && t.Selected && !t.IsGroup).ToList();
		return Enumerable.Count(source, (NewPcTask t) => !IsChild(t)) + (source.Any(IsChild) ? 1 : 0);
	}

	public static (NewPcState S, string Vi, string En) ZipBaseState(ExtZipState s)
	{
		return s switch
		{
			ExtZipState.Installed => (S: NewPcState.Present, Vi: "", En: ""), 
			ExtZipState.UpdateAvailable => (S: NewPcState.UpdateAvailable, Vi: "có bản mới", En: "update available"), 
			_ => (S: NewPcState.Pending, Vi: "bản cá nhân (ZIP) — CA05 giải nén, bạn tự tải vào trình duyệt", En: "personal build (ZIP) — CA05 unpacks it, you load it in the browser"), 
		};
	}

	public static bool MigrateDefaultTarget(IDictionary<string, string> opts)
	{
		if (opts == null || (opts.TryGetValue("target_v", out var value) && value == "2"))
		{
			return false;
		}
		opts["target_v"] = "2";
		if (opts.TryGetValue("target", out var value2) && BrowserExtTarget.Parse(value2) == ExtTarget.Both)
		{
			opts["target"] = BrowserExtTarget.ToKey(ExtTarget.Chrome);
		}
		return true;
	}

	public static IReadOnlyDictionary<BrowserKind, ExtBrowserState> ForTarget(BrowserExtension e, IReadOnlyDictionary<BrowserKind, ExtBrowserState> states, ExtTarget? target)
	{
		if (target.HasValue)
		{
			ExtTarget valueOrDefault = target.GetValueOrDefault();
			if (states != null)
			{
				List<BrowserKind> keep = BrowserExtTarget.Targets(e, valueOrDefault);
				return states.Where((KeyValuePair<BrowserKind, ExtBrowserState> kv) => keep.Contains(kv.Key)).ToDictionary((KeyValuePair<BrowserKind, ExtBrowserState> kv) => kv.Key, (KeyValuePair<BrowserKind, ExtBrowserState> kv) => kv.Value);
			}
		}
		return states;
	}

	public static ExtTarget TargetOf(NewPcTask t, string progId, IEnumerable<BrowserKind> present)
	{
		string value;
		return BrowserExtTarget.Normalize((t != null && t.Options.TryGetValue("target", out value)) ? BrowserExtTarget.Parse(value) : ((ExtTarget?)null), progId, present);
	}

	public static NewPcResult Run(BrowserExtension e, BrowserExtSnapshot snap, IExtRegistry reg, ExtTarget? target = null)
	{
		if (e == null)
		{
			return new NewPcResult(NewPcState.Unsupported, "Tiện ích không còn trong danh mục đã duyệt.", "The extension is no longer in the approved catalog.");
		}
		IReadOnlyDictionary<BrowserKind, ExtBrowserState> states = ForTarget(e, snap.StatesOf(e.Id), target);
		List<BrowserKind> list = BrowserExtSnapshot.Browsers.Where((BrowserKind b) => states.TryGetValue(b, out var value) && value == ExtBrowserState.NotInstalled).ToList();
		if (list.Count == 0)
		{
			if (BrowserExtLogic.PresentEverywhere(states))
			{
				return new NewPcResult(NewPcState.Present);
			}
			return new NewPcResult(NewPcState.NeedsAction, NoBrowserText(e).Vi, NoBrowserText(e).En);
		}
		try
		{
			BrowserExtLogic.Apply(reg, BrowserExtLogic.InstallWrites(e, list, snap.Is64));
		}
		catch (Exception ex) when ((ex is UnauthorizedAccessException || ex is SecurityException || ex is IOException) ? true : false)
		{
			return new NewPcResult(NewPcState.Failed, "Không ghi được khoá cài tiện ích (cần quyền quản trị).", "Could not write the extension install key (administrator rights needed).");
		}
		(string, string) tuple = InstalledNotice(list);
		return new NewPcResult(NewPcState.Success, tuple.Item1, tuple.Item2);
	}

	public static (string Vi, string En) InstalledNotice(IReadOnlyCollection<BrowserKind> targets)
	{
		string text = BrowserNames(targets);
		return Bi("Lần mở " + text + " tới, trình duyệt sẽ hỏi bật tiện ích — bấm Bật tiện ích.", "Next time you open " + text + ", the browser will ask to enable the extension — click Enable extension.");
	}

	public static (string Vi, string En) NoBrowserText(BrowserExtension e)
	{
		string text = BrowserNames(BrowserExtSnapshot.Browsers.Where((BrowserKind b) => e != null && e.Supports(b)).ToList());
		return Bi("Máy chưa có " + text + " — cài trình duyệt rồi chạy lại.", text + " is not on this PC — install the browser and run again.");
	}

	public static string BrowserNames(IEnumerable<BrowserKind> list)
	{
		List<BrowserKind> list2 = (from b in (list ?? Enumerable.Empty<BrowserKind>()).Distinct()
			orderby b
			select b).ToList();
		if (list2.Count != 0)
		{
			return string.Join(" / ", list2.Select((BrowserKind b) => (b != BrowserKind.Chrome) ? "Edge" : "Chrome"));
		}
		return "Chrome / Edge";
	}
}
