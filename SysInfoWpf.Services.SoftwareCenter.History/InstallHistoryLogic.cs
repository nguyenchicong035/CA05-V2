using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.SoftwareCenter.History;

public static class InstallHistoryLogic
{
	private static readonly Regex CodePart = new Regex("\\s*\\((?:mã thoát|mã|exit code|code)\\s+(?<c>[^)]+)\\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public static HistoryOutcome Outcome(JobState s)
	{
		return s switch
		{
			JobState.Done => HistoryOutcome.Success, 
			JobState.Unverified => HistoryOutcome.Unverified, 
			JobState.Failed => HistoryOutcome.Failed, 
			_ => HistoryOutcome.Cancelled, 
		};
	}

	public static List<InstallJob> Filter(IEnumerable<InstallJob> jobs, HistoryResult result, HistoryRange range, string query, DateTime nowLocal)
	{
		DateTime from = range switch
		{
			HistoryRange.Today => nowLocal.Date, 
			HistoryRange.Days7 => nowLocal.AddDays(-7.0), 
			HistoryRange.Days30 => nowLocal.AddDays(-30.0), 
			_ => DateTime.MinValue, 
		};
		string q = (query ?? "").Trim();
		return (from j in (jobs ?? Enumerable.Empty<InstallJob>()).Where((InstallJob j) => j != null && InstallJobStore.IsFinished(j.State)).Where((InstallJob j) =>
			{
				switch (result)
				{
				case HistoryResult.Success:
					return j.State == JobState.Done;
				case HistoryResult.Failed:
					return j.State == JobState.Failed;
				case HistoryResult.Unverified:
					return j.State == JobState.Unverified;
				case HistoryResult.NotSuccess:
					return j.State != JobState.Done;
				case HistoryResult.Install:
				{
					string action = j.Action;
					bool flag = ((action == "upgrade" || action == "uninstall") ? true : false);
					return !flag;
				}
				case HistoryResult.Upgrade:
					return j.Action == "upgrade";
				case HistoryResult.Uninstall:
					return j.Action == "uninstall";
				default:
					return true;
				}
			})
			where Local(j.UpdatedUtc) >= @from
			where q.Length == 0 || Has(j.Name, q) || Has(j.WingetId, q) || Has(j.Slug, q)
			orderby j.UpdatedUtc descending
			select j).ToList();
	}

	public static (int Total, int Success, int NotSuccess, int Removed) Stats30(IEnumerable<InstallJob> jobs, DateTime nowLocal)
	{
		List<InstallJob> list = Filter(jobs, HistoryResult.All, HistoryRange.Days30, "", nowLocal);
		int num = Enumerable.Count(list, (InstallJob j) => j.State == JobState.Done);
		return (Total: list.Count, Success: num, NotSuccess: list.Count - num, Removed: Enumerable.Count(list, (InstallJob j) => j.State == JobState.Done && j.Action == "uninstall"));
	}

	public static IReadOnlyList<(HistoryResult Key, string Text)> ResultChips(bool en)
	{
		return new (HistoryResult, string)[5]
		{
			(HistoryResult.All, L(en, "Tất cả", "All")),
			(HistoryResult.Install, L(en, "Cài mới", "New installs")),
			(HistoryResult.Upgrade, L(en, "Cập nhật", "Updates")),
			(HistoryResult.Uninstall, L(en, "Gỡ", "Uninstalls")),
			(HistoryResult.NotSuccess, L(en, "Chưa thành công", "Not successful"))
		};
	}

	public static HistoryRetry RetryKind(InstallJob j)
	{
		if (j == null || j.State != JobState.Failed)
		{
			return HistoryRetry.Reinstall;
		}
		if (!(j.Action == "uninstall"))
		{
			return HistoryRetry.RetryInstall;
		}
		return HistoryRetry.RetryUninstall;
	}

	public static List<InstallJob> Merge(IEnumerable<InstallJob> disk, IEnumerable<InstallJob> pending)
	{
		Dictionary<string, InstallJob> byId = new Dictionary<string, InstallJob>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (InstallJob item in (disk ?? Enumerable.Empty<InstallJob>()).Concat(pending ?? Enumerable.Empty<InstallJob>()))
		{
			if (item != null)
			{
				string text = item.Id ?? "";
				if (!byId.ContainsKey(text))
				{
					list.Add(text);
				}
				byId[text] = item;
			}
		}
		return list.Select((string id) => byId[id]).ToList();
	}

	public static bool CanOpen(InstallJob j)
	{
		if (j != null && j.State == JobState.Done)
		{
			return j.Action != "uninstall";
		}
		return false;
	}

	public static List<(DateTime Day, List<InstallJob> Items)> GroupByDay(IEnumerable<InstallJob> jobs)
	{
		return (from j in jobs
			group j by Local(j.UpdatedUtc).Date into g
			select (Key: g.Key, g.ToList())).ToList();
	}

	private static DateTime Local(DateTime utc)
	{
		return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
	}

	private static bool Has(string s, string q)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return CultureInfo.InvariantCulture.CompareInfo.IndexOf(s, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
		}
		return false;
	}

	public static string ActionText(string action, bool en)
	{
		return action switch
		{
			"upgrade" => L(en, "Cập nhật", "Update"), 
			"reinstall" => L(en, "Cài lại", "Reinstall"), 
			"uninstall" => L(en, "Gỡ", "Uninstall"), 
			_ => L(en, "Cài", "Install"), 
		};
	}

	public static string OutcomeText(HistoryOutcome o, bool en)
	{
		return o switch
		{
			HistoryOutcome.Success => L(en, "Thành công", "Succeeded"), 
			HistoryOutcome.Failed => L(en, "Lỗi", "Failed"), 
			HistoryOutcome.Unverified => L(en, "Chưa xác minh được", "Not verified"), 
			_ => L(en, "Đã huỷ", "Cancelled"), 
		};
	}

	public static string Message(InstallJob j, bool en)
	{
		string text = (en ? j.MessageEn : j.MessageVi);
		if (!string.IsNullOrWhiteSpace(text))
		{
			return SplitCode(text).Text;
		}
		return Outcome(j.State) switch
		{
			HistoryOutcome.Success => (j.Action == "uninstall") ? L(en, "Đã gỡ xong.", "Uninstalled.") : L(en, "Đã cài xong.", "Installed."), 
			HistoryOutcome.Unverified => L(en, "Trình cài đã chạy nhưng chưa thấy phần mềm trên máy.", "The installer ran, but the app was not found on this PC."), 
			HistoryOutcome.Failed => L(en, "Không hoàn tất. Mở Chi tiết để xem mã lỗi gốc.", "Did not finish. Open Details for the original error code."), 
			_ => L(en, "Đã huỷ hoặc bỏ khỏi hàng đợi.", "Cancelled or removed from the queue."), 
		};
	}

	public static bool FixedLater(InstallJob j, IEnumerable<InstallJob> all)
	{
		if (j == null || (j.State != JobState.Failed && j.State != JobState.Unverified))
		{
			return false;
		}
		bool un = j.Action == "uninstall";
		return (all ?? Enumerable.Empty<InstallJob>()).Any((InstallJob k) => k != null && k.State == JobState.Done && k.CreatedUtc > j.CreatedUtc && k.Action == "uninstall" == un && ((j.WingetId.Length <= 0) ? (j.Slug.Length > 0 && string.Equals(k.Slug, j.Slug, StringComparison.OrdinalIgnoreCase)) : string.Equals(k.WingetId, j.WingetId, StringComparison.OrdinalIgnoreCase)));
	}

	public static string FixedLaterText(bool en)
	{
		return L(en, "Đã khắc phục ở lần sau", "Fixed by a later attempt");
	}

	public static string KnownVersion(string v)
	{
		if (!string.IsNullOrWhiteSpace(v) && !(v.Trim() == "?"))
		{
			return v.Trim();
		}
		return "";
	}

	public static string VersionText(InstallJob j)
	{
		string text = KnownVersion(j?.FromVersion);
		string text2 = KnownVersion(j?.TargetVersion);
		if (j?.Action == "uninstall")
		{
			if (text.Length <= 0)
			{
				return text2;
			}
			return "v" + text;
		}
		if (text2.Length == 0)
		{
			if (text.Length <= 0)
			{
				return "";
			}
			return "v" + text;
		}
		if (text.Length == 0)
		{
			return "→ " + text2;
		}
		if (!string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
		{
			return "v" + text + " → v" + text2;
		}
		return "v" + text2;
	}

	public static (string Text, string Code) SplitCode(string message)
	{
		if (string.IsNullOrEmpty(message))
		{
			return (Text: "", Code: "");
		}
		Match match = CodePart.Match(message);
		if (!match.Success)
		{
			return (Text: message, Code: "");
		}
		return (Text: CodePart.Replace(message, "").Trim(), Code: match.Groups["c"].Value.Trim());
	}

	public static string CodeText(string errorCode)
	{
		if (!int.TryParse(errorCode, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return errorCode ?? "";
		}
		if (result >= 0 && result <= 65535)
		{
			return result.ToString(CultureInfo.InvariantCulture);
		}
		return "0x" + result.ToString("X8", CultureInfo.InvariantCulture) + " (" + result.ToString(CultureInfo.InvariantCulture) + ")";
	}

	public static string ReinstallNote(string historyVersion, string approvedVersion, bool en)
	{
		string text = (historyVersion ?? "").Trim();
		string text2 = (approvedVersion ?? "").Trim();
		if (text2.Length == 0)
		{
			return L(en, "Gói này không còn bản được duyệt trong danh mục — không cài lại được.", "This package no longer has an approved version in the catalog — it can't be reinstalled.");
		}
		if (text.Length == 0 || string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return L(en, $"Bản {text} trong lịch sử không còn được duyệt. CA05 sẽ cài bản đã duyệt hiện tại {text2}.", $"Version {text} from the history is no longer approved. CA05 will install the current approved version {text2}.");
	}
}
