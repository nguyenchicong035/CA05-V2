using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.NewPc;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Profiles;

public static class ProfilePlanLogic
{
	public sealed class ApplyResult
	{
		public List<string> MissingSoftware { get; } = new List<string>();

		public List<string> MissingSettings { get; } = new List<string>();
	}

	public readonly record struct JobCounts(int Succeeded, int Failed, int Cancelled, int Unverified, int Running, bool PendingReboot);

	public const string OfficeRowId = "office:manager";

	public const string SourcePrefix = "profile:";

	private const string PackageOptionKey = "wingetId";

	public const string RetiredDriverCheckId = "driver:check";

	public const string RetiredDriverWuId = "driver:wu";

	public const string MetKey = "alreadyMet";

	private static readonly HashSet<string> MachineExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bitlocker:os", "wu:block", "sys:dualboot", "tweak:hags_on" };

	public static (string Vi, string En) RetiredDriverNote => Bi("Kiểm tra thiếu driver đã chuyển sang Công cụ → Driver; bỏ qua mục này", "Driver check moved to Tools → Driver; this item is skipped");

	public static bool IsRetired(string id)
	{
		if (!string.Equals(id, "driver:check", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(id, "driver:wu", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static bool IsMetToggle(NewPcTask t)
	{
		if (t != null && t.Toggle && !t.IsGroup && t.State == NewPcState.Present)
		{
			return t.Options.ContainsKey("alreadyMet");
		}
		return false;
	}

	private static bool InProfile(NewPcTask t)
	{
		if (t != null && !t.IsGroup && t.Id != "office:manager")
		{
			if (!t.Toggle || t.State != NewPcState.Present)
			{
				return t.Selected;
			}
			return IsMetToggle(t);
		}
		return false;
	}

	public static Profile FromTasks(IEnumerable<NewPcTask> tasks, string name, string description, DateTime nowUtc, ProfileAdvanced advanced = null)
	{
		Profile profile = new Profile
		{
			Name = (name ?? "").Trim(),
			Description = (description ?? ""),
			CreatedUtc = nowUtc,
			Advanced = advanced
		};
		List<NewPcTask> source = (tasks ?? Enumerable.Empty<NewPcTask>()).ToList();
		NewPcTask newPcTask = source.FirstOrDefault((NewPcTask newPcTask2) => newPcTask2 != null && newPcTask2.IsGroup && newPcTask2.Id == "bext");
		if (newPcTask != null && newPcTask.Options.TryGetValue("target", out var value))
		{
			ExtTarget? extTarget = BrowserExtTarget.Parse(value);
			if (extTarget.HasValue)
			{
				ExtTarget valueOrDefault = extTarget.GetValueOrDefault();
				profile.NewPcOptions = new ProfileNewPcOptions
				{
					BextTarget = BrowserExtTarget.ToKey(valueOrDefault)
				};
			}
		}
		foreach (NewPcTask t in source.Where(InProfile))
		{
			string w;
			if (NewPcOffice.IsOffice(t.Id))
			{
				Profile profile2 = profile;
				if (profile2.Office == null)
				{
					ProfileOffice profileOffice = (profile2.Office = NewPcOffice.ToProfile(t.Options));
				}
			}
			else if (t.Options.TryGetValue("wingetId", out w) && ProfileFormat.IsPackageId(w))
			{
				if (!profile.Software.Any((ProfileSoftware s) => string.Equals(s.Id, w, StringComparison.OrdinalIgnoreCase)))
				{
					profile.Software.Add(new ProfileSoftware
					{
						Id = w,
						Version = ProfileFormatToken(t.Approved)
					});
				}
			}
			else
			{
				if (!ProfileFormat.IsSettingId(t.Id) || t.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) || profile.Settings.Any((ProfileSetting s) => string.Equals(s.Id, t.Id, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				ProfileSetting profileSetting = new ProfileSetting
				{
					Id = t.Id
				};
				foreach (KeyValuePair<string, string> item in t.Options.Where((KeyValuePair<string, string> o) => ProfileFormat.IsSafeOption(o.Key, o.Value) && !string.Equals(o.Key, "alreadyMet", StringComparison.OrdinalIgnoreCase) && !NewPcBrowserExt.IsWebOption(o.Key)))
				{
					profileSetting.Options[item.Key] = item.Value;
				}
				profile.Settings.Add(profileSetting);
				ProfileBrowserExt rec = NewPcBrowserExt.ToRecord(t);
				if (rec != null)
				{
					Profile profile2 = profile;
					if (!(profile2.BrowserExtensions ?? (profile2.BrowserExtensions = new List<ProfileBrowserExt>())).Any((ProfileBrowserExt x) => x.ChromeId == rec.ChromeId))
					{
						profile.BrowserExtensions.Add(rec);
					}
				}
			}
		}
		ProfileFormat.Seal(profile);
		return profile;
	}

	public static string MachineWant(string id, bool doOn, bool? now)
	{
		if (!now.HasValue || string.IsNullOrEmpty(id) || !ProfileFormat.IsSettingId(id) || MachineExcluded.Contains(id))
		{
			return null;
		}
		if (id.StartsWith("battery:", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (string.Equals(id, "win:sleeps3", StringComparison.OrdinalIgnoreCase))
		{
			if (!now.Value)
			{
				return null;
			}
			return "on";
		}
		if (id.StartsWith("tweak:", StringComparison.Ordinal))
		{
			if (now.Value != doOn)
			{
				return null;
			}
			if (!doOn)
			{
				return "off";
			}
			return "on";
		}
		if (id.StartsWith("win:", StringComparison.OrdinalIgnoreCase) || id.StartsWith("sys:", StringComparison.OrdinalIgnoreCase))
		{
			if (!now.Value)
			{
				return "off";
			}
			return "on";
		}
		return null;
	}

	public static Profile FromMachine(IEnumerable<(string Id, string Installed)> installedCatalogApps, IEnumerable<string> unmatchedApps, string name, DateTime nowUtc, IEnumerable<(string Id, bool DoOn, bool? Now)> toggles = null)
	{
		Profile profile = new Profile
		{
			Name = (name ?? "").Trim(),
			CreatedUtc = nowUtc
		};
		foreach (var item in from g in installedCatalogApps.Where(((string Id, string Installed) a) => ProfileFormat.IsPackageId(a.Id)).GroupBy(((string Id, string Installed) a) => a.Id, StringComparer.OrdinalIgnoreCase)
			select g.First())
		{
			profile.Software.Add(new ProfileSoftware
			{
				Id = item.Id,
				Version = ProfileFormatToken(item.Installed)
			});
		}
		foreach (var t in toggles ?? Enumerable.Empty<(string, bool, bool?)>())
		{
			string text = MachineWant(t.Id, t.DoOn, t.Now);
			if (text != null && !profile.Settings.Any((ProfileSetting s) => string.Equals(s.Id, t.Id, StringComparison.OrdinalIgnoreCase)))
			{
				ProfileSetting profileSetting = new ProfileSetting
				{
					Id = t.Id
				};
				profileSetting.Options["want"] = text;
				if (NewPcSystemLogic.FeatureOff(t.Id))
				{
					profileSetting.Options["sem"] = "x";
				}
				profile.Settings.Add(profileSetting);
			}
		}
		foreach (string item2 in (from n in unmatchedApps
			where !string.IsNullOrWhiteSpace(n)
			select n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).Take(300))
		{
			profile.Notes.Add(item2);
		}
		ProfileFormat.Seal(profile);
		return profile;
	}

	private static string ProfileFormatToken(string v)
	{
		v = (v ?? "").Trim();
		if (v.Length <= 0 || v.Length > 64 || !v.All((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c) && c < '\u0080';
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '.' || c == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}))
		{
			return "latest";
		}
		return v;
	}

	public static ApplyResult ApplyTo(Profile p, IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> source = tasks.Where((NewPcTask t) => t != null).ToList();
		List<NewPcTask> list = source.Where((NewPcTask t) => !t.IsGroup).ToList();
		ApplyResult applyResult = new ApplyResult();
		ExtTarget? extTarget = BextTargetOf(p);
		if (extTarget.HasValue)
		{
			ExtTarget valueOrDefault = extTarget.GetValueOrDefault();
			NewPcTask newPcTask = source.FirstOrDefault((NewPcTask t) => t.IsGroup && t.Id == "bext");
			if (newPcTask != null)
			{
				newPcTask.Options["target"] = BrowserExtTarget.ToKey(valueOrDefault);
			}
		}
		foreach (NewPcTask item in list)
		{
			item.Selected = false;
			item.Touched = true;
			item.DefaultsApplied = true;
			item.Options.Remove("alreadyMet");
		}
		foreach (ProfileSoftware item2 in p.Software)
		{
			NewPcTask newPcTask2 = NewPcPlan.FindByPackage(list, item2.Id);
			if (newPcTask2 == null)
			{
				applyResult.MissingSoftware.Add(item2.Id);
			}
			else
			{
				newPcTask2.Selected = !BlocksPostInstall(newPcTask2);
			}
		}
		foreach (ProfileSetting setting in p.Settings)
		{
			if (IsRetired(setting.Id))
			{
				continue;
			}
			string id = NewPcSystemLogic.MergedId(setting.Id);
			if (setting.Options.TryGetValue("want", out var value) && string.Equals(value, "keep", StringComparison.OrdinalIgnoreCase) && list.Any((NewPcTask x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			NewPcTask newPcTask3 = list.FirstOrDefault((NewPcTask x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
			if (newPcTask3 == null || newPcTask3.Options.ContainsKey("wingetId"))
			{
				applyResult.MissingSettings.Add(setting.Id);
				continue;
			}
			bool flag = newPcTask3.Selected && !newPcTask3.WantOn;
			bool wantOn = newPcTask3.WantOn;
			newPcTask3.Selected = !BlocksPostInstall(newPcTask3);
			foreach (KeyValuePair<string, string> item3 in setting.Options.Where((KeyValuePair<string, string> o) => ProfileFormat.IsSafeOption(o.Key, o.Value) && !string.Equals(o.Key, "wingetId", StringComparison.OrdinalIgnoreCase) && !string.Equals(o.Key, "alreadyMet", StringComparison.OrdinalIgnoreCase)))
			{
				newPcTask3.Options[item3.Key] = item3.Value;
			}
			if (!setting.Options.ContainsKey("sem"))
			{
				newPcTask3.Options.Remove("sem");
			}
			if (!setting.Options.ContainsKey("want"))
			{
				newPcTask3.Options.Remove("want");
			}
			NewPcSystemLogic.MigrateWant(newPcTask3.Id, newPcTask3.Options);
			if (flag)
			{
				newPcTask3.Options["want"] = "off";
			}
			if (newPcTask3.Toggle && newPcTask3.State == NewPcState.Present && newPcTask3.WantOn != wantOn)
			{
				newPcTask3.Set(NewPcState.Pending, newPcTask3.ReasonVi, newPcTask3.ReasonEn);
			}
		}
		if (p.Office != null)
		{
			NewPcTask newPcTask4 = list.FirstOrDefault((NewPcTask x) => string.Equals(x.Id, "office:deploy", StringComparison.OrdinalIgnoreCase));
			if (newPcTask4 != null && NewPcOffice.ProductByKey(p.Office.Product) != null)
			{
				newPcTask4.Selected = true;
				foreach (KeyValuePair<string, string> item4 in NewPcOffice.OptionsOf(p.Office))
				{
					newPcTask4.Options[item4.Key] = item4.Value;
				}
			}
		}
		return applyResult;
	}

	public static ExtTarget? BextTargetOf(Profile p)
	{
		return BrowserExtTarget.Parse(p?.NewPcOptions?.BextTarget);
	}

	public static (int ToDo, int Present) LoadCounts(Profile p, IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> list = (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) => t != null && !t.IsGroup).ToList();
		HashSet<NewPcTask> hashSet = new HashSet<NewPcTask>();
		if (p != null)
		{
			foreach (ProfileSoftware item in p.Software)
			{
				NewPcTask newPcTask = NewPcPlan.FindByPackage(list, item.Id);
				if (newPcTask != null)
				{
					hashSet.Add(newPcTask);
				}
			}
			foreach (ProfileSetting item2 in p.Settings.Where((ProfileSetting s) => !IsRetired(s.Id)))
			{
				string id = NewPcSystemLogic.MergedId(item2.Id);
				NewPcTask newPcTask2 = list.FirstOrDefault((NewPcTask x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
				if (newPcTask2 != null && !newPcTask2.Options.ContainsKey("wingetId"))
				{
					hashSet.Add(newPcTask2);
				}
			}
			if (p.Office != null)
			{
				NewPcTask newPcTask3 = list.FirstOrDefault((NewPcTask x) => string.Equals(x.Id, "office:deploy", StringComparison.OrdinalIgnoreCase));
				if (newPcTask3 != null)
				{
					hashSet.Add(newPcTask3);
				}
			}
		}
		return (ToDo: Enumerable.Count(hashSet, (NewPcTask t) => t.Selected), Present: Enumerable.Count(hashSet, (NewPcTask t) => !t.Selected && NewPcPlan.IsOnMachine(t.State)));
	}

	public static (string Vi, string En) LoadedText(string name, int toDo, int present, bool review)
	{
		if (!review)
		{
			return Bi($"Đã nạp hồ sơ \"{name}\": {toDo} mục cần làm, {present} đã có sẵn.", $"Loaded profile \"{name}\": {toDo} to do, {present} already present.");
		}
		return Bi($"Đã nạp hồ sơ \"{name}\": {toDo} mục cần làm, {present} đã có sẵn. Xem lại rồi bấm Bắt đầu.", $"Loaded profile \"{name}\": {toDo} to do, {present} already present. Review it, then click Start.");
	}

	public static List<NewPcRule> RulesOf(ProfileAdvanced a)
	{
		return (from r in (a?.Rules ?? new List<ProfileRule>()).Select((ProfileRule r) =>
			{
				NewPcRule newPcRule = new NewPcRule
				{
					After = NewPcSystemLogic.MergedId(r.After),
					Target = NewPcSystemLogic.MergedId(r.Target)
				};
				NewPcRule newPcRule2 = newPcRule;
				string when = r.When;
				NewPcRuleWhen when2 = ((when == "failed") ? NewPcRuleWhen.Failed : ((when == "finished") ? NewPcRuleWhen.Finished : NewPcRuleWhen.Success));
				newPcRule2.When = when2;
				NewPcRule newPcRule3 = newPcRule;
				string action = r.Action;
				NewPcRuleAction action2 = ((action == "skip") ? NewPcRuleAction.Skip : ((action == "stop") ? NewPcRuleAction.Stop : NewPcRuleAction.RunNext));
				newPcRule3.Action = action2;
				return newPcRule;
			})
			where r.After.Length > 0 && !IsRetired(r.After) && !IsRetired(r.Target)
			select r).ToList();
	}

	public static List<string> OrderOf(ProfileAdvanced a)
	{
		return (a?.Order ?? new List<string>()).Select(NewPcSystemLogic.MergedId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static ProfileAdvanced AdvancedOf(bool custom, IEnumerable<string> order, IEnumerable<NewPcRule> rules)
	{
		List<ProfileRule> list = (rules ?? Enumerable.Empty<NewPcRule>()).Where((NewPcRule r) => r != null && ProfileFormat.IsSettingId(r.After) && (r.Action == NewPcRuleAction.Stop || ProfileFormat.IsSettingId(r.Target))).Select((NewPcRule r) =>
		{
			ProfileRule profileRule = new ProfileRule
			{
				After = r.After,
				Target = ((r.Action == NewPcRuleAction.Stop) ? "" : r.Target)
			};
			ProfileRule profileRule2 = profileRule;
			profileRule2.When = r.When switch
			{
				NewPcRuleWhen.Failed => "failed", 
				NewPcRuleWhen.Finished => "finished", 
				_ => "success", 
			};
			ProfileRule profileRule3 = profileRule;
			profileRule3.Action = r.Action switch
			{
				NewPcRuleAction.Skip => "skip", 
				NewPcRuleAction.Stop => "stop", 
				_ => "run", 
			};
			return profileRule;
		}).ToList();
		List<string> order2 = (custom ? (order ?? Enumerable.Empty<string>()).Where((string x) => ProfileFormat.IsSettingId(x) || ProfileFormat.IsPackageId(x)).Take(500).ToList() : new List<string>());
		if (!custom && list.Count == 0)
		{
			return null;
		}
		return new ProfileAdvanced
		{
			CustomOrder = custom,
			Order = order2,
			Rules = list
		};
	}

	private static bool BlocksPostInstall(NewPcTask t)
	{
		NewPcStage stage = t.Stage;
		bool flag = (uint)(stage - 1) <= 1u;
		if (flag && t.State == NewPcState.NeedsAction)
		{
			return !t.AwaitingTerms;
		}
		return false;
	}

	public static List<ProfilePreviewRow> Preview(Profile p, Func<string, ProfileAppFacts> app, Func<string, (string Vi, string En)?> setting, bool online, Func<string, bool> directCached, Func<ProfileSetting, bool> settingDone = null)
	{
		List<ProfilePreviewRow> list = new List<ProfilePreviewRow>();
		foreach (ProfileSoftware item2 in p.Software)
		{
			ProfileAppFacts profileAppFacts = app(item2.Id);
			if (profileAppFacts == null)
			{
				list.Add(Row("software:" + item2.Id, item2.Id, item2.Id, ProfilePreviewState.NotApplicable, Bi("không còn trong danh mục đã ký — CA05 không tự thay bằng gói khác", "no longer in the signed catalog — CA05 does not substitute another package")));
				continue;
			}
			string key = "software:" + item2.Id;
			ProfilePreviewState s;
			(string, string) tuple;
			if (!profileAppFacts.CanInstall)
			{
				s = ProfilePreviewState.NotApplicable;
				tuple = Bi("danh mục đã hết hạn — mở lại Cài phần mềm khi có mạng", "the catalog expired — reopen Install Software when online");
			}
			else if (profileAppFacts.Present)
			{
				s = ProfilePreviewState.Present;
				tuple = ((profileAppFacts.Installed.Length > 0) ? Bi("bản " + profileAppFacts.Installed, "version " + profileAppFacts.Installed) : Bi("", ""));
			}
			else if (!profileAppFacts.Direct && !profileAppFacts.HasWinget)
			{
				s = ProfilePreviewState.NotApplicable;
				tuple = Bi("máy chưa có winget", "winget is not on this PC");
			}
			else if (profileAppFacts.Interactive)
			{
				s = ProfilePreviewState.NotApplicable;
				tuple = Bi("trình cài của hãng cần bạn thao tác — cài trong Cài phần mềm", "the publisher's installer needs your input — install it from Install Software");
			}
			else if (!online && !profileAppFacts.Direct)
			{
				s = ProfilePreviewState.NotApplicable;
				tuple = Bi("cần mạng cho mục này (gói winget không có bản tải thẳng)", "this item needs internet (winget package without a direct download)");
			}
			else if (!online && !directCached(item2.Id))
			{
				s = ProfilePreviewState.NotApplicable;
				tuple = Bi("cần mạng cho mục này (bộ cài chưa có trong cache)", "this item needs internet (installer not in the cache)");
			}
			else
			{
				s = ((!profileAppFacts.HasUpdate) ? ProfilePreviewState.WillInstall : ProfilePreviewState.WillUpdate);
				tuple = ((!online) ? Bi("từ cache bộ cài", "from the installer cache") : Bi("", ""));
				if (item2.Version != "latest" && profileAppFacts.Approved.Length > 0 && !string.Equals(item2.Version, profileAppFacts.Approved, StringComparison.OrdinalIgnoreCase))
				{
					tuple = Join(tuple, (Vi: $"danh mục đang duyệt bản {profileAppFacts.Approved} (hồ sơ gợi ý {item2.Version})", En: $"the catalog approves version {profileAppFacts.Approved} (profile suggests {item2.Version})"));
				}
			}
			list.Add(Row(key, profileAppFacts.NameVi, profileAppFacts.NameEn, s, tuple));
		}
		if (p.Office != null)
		{
			OfficeProduct officeProduct = NewPcOffice.ProductByKey(p.Office.Product);
			list.Add((officeProduct != null) ? Row("office", officeProduct.NameVi, officeProduct.NameEn, ProfilePreviewState.WillInstall, (Vi: "cài bằng Office Deployment Tool trong cùng hàng đợi. " + Profile.OfficeLicense.Vi + ".", En: "installed with the Office Deployment Tool in the same queue. " + Profile.OfficeLicense.En + ".")) : Row("office", "Microsoft Office", "Microsoft Office", ProfilePreviewState.NotApplicable, (Vi: "triển khai trong Office Manager theo tùy chọn hồ sơ (cần bạn thao tác). " + Profile.OfficeLicense.Vi + ".", En: "deploy in Office Manager with the profile's options (needs your input). " + Profile.OfficeLicense.En + ".")));
		}
		foreach (ProfileSetting item3 in p.Settings.Where((ProfileSetting profileSetting) => !string.Equals(profileSetting.Id, "driver:wu", StringComparison.OrdinalIgnoreCase)))
		{
			(string, string)? tuple2 = setting(NewPcSystemLogic.MergedId(item3.Id));
			if (string.Equals(item3.Id, "driver:check", StringComparison.OrdinalIgnoreCase))
			{
				(string, string) tuple3 = Bi("Kiểm tra thiếu driver", "Check for missing drivers");
				list.Add(Row("settings:" + item3.Id, tuple3.Item1, tuple3.Item2, ProfilePreviewState.NotApplicable, RetiredDriverNote));
			}
			else
			{
				List<ProfilePreviewRow> list2 = list;
				ProfilePreviewRow item;
				if (tuple2.HasValue)
				{
					item = ((settingDone != null && settingDone(item3)) ? Row("settings:" + item3.Id, tuple2.Value.Item1, tuple2.Value.Item2, ProfilePreviewState.Present, Bi("máy đã đúng như hồ sơ", "this PC already matches the profile")) : Row("settings:" + item3.Id, tuple2.Value.Item1, tuple2.Value.Item2, ProfilePreviewState.WillInstall, Bi("áp dụng theo thứ tự của Thiết lập máy mới", "applied in New PC Setup order")));
				}
				else
				{
					item = Row("settings:" + item3.Id, item3.Id, item3.Id, ProfilePreviewState.NotApplicable, Bi("bản CA05 này không có mục thiết lập này", "this CA05 version does not have this setting"));
				}
				list2.Add(item);
			}
		}
		return list;
	}

	private static (string Vi, string En) Join((string Vi, string En) a, (string Vi, string En) b)
	{
		string item;
		if (a.Vi.Length == 0)
		{
			(item, _) = b;
		}
		else
		{
			item = a.Vi + " · " + b.Vi;
		}
		return (Vi: item, En: (a.En.Length == 0) ? b.En : (a.En + " · " + b.En));
	}

	private static ProfilePreviewRow Row(string key, string vi, string en, ProfilePreviewState s, (string Vi, string En) why)
	{
		return new ProfilePreviewRow(key, vi ?? "", en ?? "", s, why.Vi ?? "", why.En ?? "");
	}

	public static string JobSource(string profileName)
	{
		return "profile:" + (profileName ?? "").Trim();
	}

	public static (string Vi, string En)? SourceLabel(string source)
	{
		if (source == null || !source.StartsWith("profile:", StringComparison.Ordinal))
		{
			return null;
		}
		string text = source.Substring("profile:".Length);
		return ("Hồ sơ " + text, "Profile " + text);
	}

	public static JobCounts CountJobs(IEnumerable<InstallJob> jobs, string source, DateTime sinceUtc)
	{
		List<InstallJob> source2 = jobs.Where((InstallJob j) => j != null && j.Source == source && j.CreatedUtc >= sinceUtc).ToList();
		return new JobCounts(Enumerable.Count(source2, (InstallJob j) => j.State == JobState.Done), Enumerable.Count(source2, (InstallJob j) => j.State == JobState.Failed), Enumerable.Count(source2, (InstallJob j) => j.State == JobState.Cancelled), Enumerable.Count(source2, (InstallJob j) => j.State == JobState.Unverified), Enumerable.Count(source2, (InstallJob j) => !j.Finished), source2.Any((InstallJob j) => j.PendingReboot));
	}

	public static (string Vi, string En) JobSummary(JobCounts c)
	{
		return (Vi: $"Phần mềm (Lịch sử cài): thành công {c.Succeeded} · lỗi {c.Failed} · bỏ qua {c.Cancelled} · chưa xác minh {c.Unverified}", En: $"Software (install history): succeeded {c.Succeeded} · failed {c.Failed} · skipped {c.Cancelled} · unverified {c.Unverified}");
	}
}
