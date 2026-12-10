using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal static class HubListLogic
{
	public enum UpdateHold
	{
		None,
		PerUserCopy,
		SameProductOther,
		PerUserSelfUpdates
	}

	public const int WingetCancelled = -1978334964;

	public const int HresultCancelled = -2147023673;

	public const int ErrorCancelled = 1223;

	public const int MsiUserExit = 1602;

	public static readonly TimeSpan DialogHintAfter = TimeSpan.FromMinutes(2L);

	public const int DetachedVerifyDelayMs = 5000;

	public const int BackgroundCheckMs = 60000;

	public static readonly TimeSpan BackgroundMaxWait = TimeSpan.FromMinutes(45L);

	public const int WingetInstallerFailed = -1978335226;

	private static readonly HashSet<string> EditionWords = new HashSet<string>(StringComparer.Ordinal)
	{
		"reader", "dc", "free", "lite", "pro", "professional", "standard", "std", "full", "edition",
		"home", "x64", "x86", "arm64", "64bit", "32bit", "bit", "version", "continuous"
	};

	public const int CardChunk = 48;

	public const int WingetPackageAlreadyInstalled = -1978335135;

	public const int WingetRebootInitiated = -1978334965;

	public const int WingetAnotherVersionInstalled = -1978334963;

	public const int WingetHigherVersionInstalled = -1978334962;

	public const double DockWidth = 320.0;

	public const double OverlayBelow = 420.0;

	public const double CardMinWidth = 250.0;

	public static (string Vi, string En) DialogHintTitle => (Vi: "Trình cài có thể đang mở một hộp thoại chờ bạn (VD đòi quyền quản trị)", En: "The installer may be showing a dialog waiting for you (e.g. asking for administrator rights)");

	public static (string Vi, string En) AdminWarnTitle => (Vi: "CA05 đang chạy không có quyền quản trị", En: "CA05 is not running as administrator");

	public static (string Vi, string En) AdminWarnBody => (Vi: "Gói này cài cho toàn máy: Windows có thể hỏi quyền (UAC) hoặc trình cài báo cần quyền quản trị. Nếu lỗi, mở CA05 bằng quyền quản trị rồi thử lại.", En: "This package installs for all users: Windows may ask for permission (UAC) or the installer may say administrator rights are required. If it fails, open CA05 as administrator, then try again.");

	public static (string Vi, string En) NotInstalledNeedsAdminText => (Vi: "Chưa cài được: trình cài cho cả máy cần quyền quản trị — mở CA05 bằng quyền quản trị rồi thử lại", En: "Not installed: this machine-wide installer needs administrator rights — run CA05 as administrator and try again");

	public static (string Vi, string En) BackgroundText => (Vi: "Đang tải / cài nền — kiểm lại sau. Trình cài đã thoát nhưng còn tiến trình chạy nền; CA05 tự kiểm lại mỗi phút.", En: "Downloading / installing in the background — check again later. The installer exited but a background process is still running; CA05 checks again every minute.");

	public static (string Vi, string En) BackgroundShort => (Vi: "Đang tải / cài nền — kiểm lại sau", En: "Downloading / installing in the background — check again later");

	public static (string Vi, string En) SameProductPresentText => (Vi: "Máy đã có bản cùng sản phẩm (VD bản đầy đủ) nên trình cài từ chối. Không cần cài thêm.", En: "A version of the same product (e.g. the full edition) is already installed, so the installer refused. No need to install it.");

	public static bool IsCancelExit(int? code)
	{
		switch (code)
		{
		case -2147023673:
		case -1978334964:
		case 1223:
		case 1602:
			return true;
		default:
			return false;
		}
	}

	public static int? DirectExitCode(int? exit, SoftwareInstallError? error)
	{
		return exit ?? (error switch
		{
			SoftwareInstallError.UacDeclined => (int?)1223, 
			SoftwareInstallError.UserCancelled => 1602, 
			_ => null, 
		});
	}

	public static bool ShowDialogHint(TimeSpan sinceLastMove, bool installing)
	{
		if (installing)
		{
			return sinceLastMove >= DialogHintAfter;
		}
		return false;
	}

	public static bool NeedsAdminWarn(bool elevated, bool msi, string catalogScope)
	{
		if (!elevated)
		{
			if (!msi)
			{
				return string.Equals(catalogScope, "machine", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static (string Vi, string En) DialogHintBody(bool elevated)
	{
		if (!elevated)
		{
			return (Vi: "Kiểm tra cửa sổ trình cài hoặc thanh tác vụ. CA05 đang chạy không có quyền quản trị: nếu trình cài báo cần quyền quản trị, bấm OK, rồi mở CA05 bằng quyền quản trị và cài lại.", En: "Check the installer window or the taskbar. CA05 is not running as administrator: if the installer says administrator rights are required, press OK, then open CA05 as administrator and install again.");
		}
		return (Vi: "Kiểm tra cửa sổ trình cài hoặc thanh tác vụ và trả lời hộp thoại đó. CA05 không tự dừng trình cài.", En: "Check the installer window or the taskbar and answer that dialog. CA05 does not stop the installer on its own.");
	}

	public static bool MaybeMachineWide(InstallerType? type, string scope, bool store)
	{
		if (store)
		{
			return false;
		}
		bool flag;
		switch (type)
		{
		case InstallerType.ZipPortable:
		case InstallerType.Msix:
		case InstallerType.MsStore:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return false;
		}
		return !string.Equals((scope ?? "").Trim(), "user", StringComparison.OrdinalIgnoreCase);
	}

	public static int MachineWideCount(IEnumerable<(InstallerType? Type, string Scope, bool Store)> items)
	{
		return items?.Count(((InstallerType? Type, string Scope, bool Store) i) => MaybeMachineWide(i.Type, i.Scope, i.Store)) ?? 0;
	}

	public static bool ShowNotElevatedBatchWarn(bool elevated, int machineWide)
	{
		if (!elevated)
		{
			return machineWide > 0;
		}
		return false;
	}

	public static (string Vi, string En) NotElevatedBatchText(int n)
	{
		return (Vi: $"CA05 đang chạy không có quyền quản trị — {n} gói có thể không cài được (trình cài cho cả máy). Mở lại CA05 bằng quyền quản trị để cài đủ.", En: $"CA05 is not running as administrator — {n} packages may fail to install (machine-wide installers). Reopen CA05 as administrator to install them all.");
	}

	public static int DetachedVerifyTries(InstallerKind kind)
	{
		if (kind != InstallerKind.Squirrel)
		{
			return 0;
		}
		return 12;
	}

	public static int WingetLateVerifyTries(InstallerKind kind, int? exitCode)
	{
		if (exitCode != 0)
		{
			return 0;
		}
		int result;
		if (kind == InstallerKind.Squirrel)
		{
			result = 12;
		}
		else
		{
			bool flag = (uint)kind <= 1u;
			result = (flag ? 6 : 0);
		}
		return result;
	}

	public static bool EnterBackgroundWait(bool uninstall, int? exitCode, bool seen, int aliveProcesses)
	{
		if (!uninstall && exitCode == 0 && !seen)
		{
			return aliveProcesses > 0;
		}
		return false;
	}

	public static BackgroundVerify BackgroundStep(bool seen, bool treeAlive, TimeSpan elapsed)
	{
		if (!seen)
		{
			if (!treeAlive || !(elapsed < BackgroundMaxWait))
			{
				return BackgroundVerify.Unverified;
			}
			return BackgroundVerify.Wait;
		}
		return BackgroundVerify.Done;
	}

	public static bool SeenAfterInstall(SoftwareDetectResult declared, DetectRule rule, Func<bool> registryFound)
	{
		if (HubRound4Logic.Decide(declared, rule).Decision != HubDetectDecision.Installed)
		{
			return registryFound?.Invoke() ?? false;
		}
		return true;
	}

	public static bool IsInstallerRefusal(int? exitCode)
	{
		switch (exitCode)
		{
		case -1978335226:
		case 1603:
			return true;
		default:
			return false;
		}
	}

	public static bool RefusedButPresent(int? exitCode, bool seenOnPc, bool sameProductInstalled)
	{
		if (IsInstallerRefusal(exitCode))
		{
			return seenOnPc | sameProductInstalled;
		}
		return false;
	}

	public static string ProductCore(string name)
	{
		IEnumerable<string> values = from w in Regex.Split((name ?? "").ToLowerInvariant(), "[^a-z0-9+]+")
			where w.Length > 0 && !EditionWords.Contains(w) && !w.All(char.IsDigit)
			select w;
		return string.Join(" ", values);
	}

	public static bool SameProductFamily(string wanted, string installed)
	{
		string text = ProductCore(wanted);
		string text2 = ProductCore(installed);
		if (text.Length > 0 && text == text2)
		{
			if (!text.Contains(' '))
			{
				return text.Length >= 6;
			}
			return true;
		}
		return false;
	}

	public static UpdateHold HoldUpdate(bool perUser, InstallerType? type, string scope, string matchedName, params string[] catalogNames)
	{
		bool flag = type == InstallerType.Msi || string.Equals((scope ?? "").Trim(), "machine", StringComparison.OrdinalIgnoreCase);
		if (perUser & flag)
		{
			return UpdateHold.PerUserCopy;
		}
		bool flag2 = perUser && (scope ?? "").Trim().Length == 0;
		if (flag2)
		{
			bool flag3;
			switch (type)
			{
			case InstallerType.ZipPortable:
			case InstallerType.Msix:
			case InstallerType.MsStore:
				flag3 = true;
				break;
			default:
				flag3 = false;
				break;
			}
			flag2 = !flag3;
		}
		if (flag2)
		{
			return UpdateHold.PerUserSelfUpdates;
		}
		string m = (matchedName ?? "").Trim();
		List<string> list = (catalogNames ?? Array.Empty<string>()).Where((string n) => !string.IsNullOrWhiteSpace(n)).ToList();
		if (m.Length == 0 || list.Count == 0)
		{
			return UpdateHold.None;
		}
		if (list.Any((string n) => string.Equals(n.Trim(), m, StringComparison.OrdinalIgnoreCase) || SoftwareDetectLogic.SameApp(n, m)))
		{
			return UpdateHold.None;
		}
		if (!list.Any((string n) => SameProductFamily(n, m)))
		{
			return UpdateHold.None;
		}
		return UpdateHold.SameProductOther;
	}

	public static bool IsPerUserInstall(bool hkcu, string installLocation, string localAppData)
	{
		if (hkcu)
		{
			return true;
		}
		string text = (installLocation ?? "").Trim().Trim('"').TrimEnd(new char[2] { '\\', '/' });
		string text2 = (localAppData ?? "").Trim().TrimEnd(new char[2] { '\\', '/' });
		if (text.Length > 0 && text2.Length > 0)
		{
			if (!string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
			{
				return text.StartsWith(text2 + "\\", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static (string Vi, string En) HoldReason(UpdateHold hold)
	{
		switch (hold)
		{
		case UpdateHold.PerUserCopy:
		case UpdateHold.PerUserSelfUpdates:
			return (Vi: "bản theo tài khoản người dùng, tự cập nhật trong ứng dụng", En: "per-user copy, updates itself inside the app");
		case UpdateHold.SameProductOther:
			return (Vi: "máy có bản cùng sản phẩm", En: "a version of the same product is installed");
		default:
			return (Vi: "", En: "");
		}
	}

	public static (string Vi, string En) UpdateHoldText(UpdateHold hold)
	{
		return hold switch
		{
			UpdateHold.PerUserCopy => (Vi: "Bản này cài theo tài khoản người dùng — tự cập nhật trong ứng dụng. Muốn bản cho cả máy thì chọn Cài lại.", En: "This copy is installed for your user account — it updates itself inside the app. Choose Reinstall to get the all-users version."), 
			UpdateHold.PerUserSelfUpdates => (Vi: "Bản này cài theo tài khoản người dùng và tự cập nhật trong ứng dụng.", En: "This copy is installed for your user account and updates itself inside the app."), 
			UpdateHold.SameProductOther => (Vi: "Máy đã có bản cùng sản phẩm.", En: "A version of the same product is already installed."), 
			_ => (Vi: "", En: ""), 
		};
	}

	public static bool UnverifiedNeedsAdmin(bool elevated, string catalogScope)
	{
		if (!elevated)
		{
			return !string.Equals((catalogScope ?? "").Trim(), "user", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static (string Vi, string En) UnverifiedMessage(bool elevated, string catalogScope, (string Vi, string En) normal)
	{
		if (!UnverifiedNeedsAdmin(elevated, catalogScope))
		{
			return normal;
		}
		return NotInstalledNeedsAdminText;
	}

	public static int NextChunkEnd(int built, int total, int chunk = 48)
	{
		return Math.Min(Math.Max(0, total), Math.Max(0, built) + Math.Max(1, chunk));
	}

	public static bool NeedMore(int built, int total, double offset, double viewport, double extent, double margin = 600.0)
	{
		if (built < total)
		{
			return offset + viewport >= extent - margin;
		}
		return false;
	}

	public static bool IsRebootExit(int code)
	{
		if (code != -1978334967 && code != -1978334965 && code != 1641)
		{
			return code == 3010;
		}
		return true;
	}

	public static bool IsRebootExit(long code)
	{
		return IsRebootExit((int)code);
	}

	public static bool IsAlreadyInstalledExit(int code)
	{
		if (code == -1978335135 || (uint)(code - -1978334963) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static bool IsAlreadyInstalledExit(long code)
	{
		return IsAlreadyInstalledExit((int)code);
	}

	public static bool NoForceRetry(int code)
	{
		if (!IsAlreadyInstalledExit(code))
		{
			return code == -1978334965;
		}
		return true;
	}

	public static bool NoForceRetry(long code)
	{
		return NoForceRetry((int)code);
	}

	public static WingetOutcome ClassifyWinget(bool timedOut, int exitCode, bool verified)
	{
		if (timedOut)
		{
			return WingetOutcome.Failed;
		}
		if (InstallExitTable.Classify(InstallerFamily.Winget, exitCode) == ExitClass.AlreadyCurrent)
		{
			if (!verified)
			{
				return WingetOutcome.Failed;
			}
			return WingetOutcome.Done;
		}
		if (exitCode == 0 || IsRebootExit(exitCode) || IsAlreadyInstalledExit(exitCode))
		{
			if (!verified)
			{
				return WingetOutcome.Unverified;
			}
			return WingetOutcome.Done;
		}
		return WingetOutcome.Failed;
	}

	public static async Task DrainAsync<T>(Queue<T> queue, Func<T, Task> runOne, Action<T, Exception> onItemError, Action onIdle)
	{
		try
		{
			while (queue.Count > 0)
			{
				T item = queue.Dequeue();
				try
				{
					await runOne(item);
				}
				catch (Exception arg)
				{
					onItemError(item, arg);
				}
			}
		}
		finally
		{
			onIdle();
		}
	}

	public static bool NeedsVerifyAfterKill(bool msi, bool wasInstalling, SoftwareInstallError error)
	{
		if (msi & wasInstalling)
		{
			if (error != SoftwareInstallError.InstallerTimedOut)
			{
				return error == SoftwareInstallError.UserCancelled;
			}
			return true;
		}
		return false;
	}

	public static HubConflict Conflict(bool startingOffice, bool appsBusy, bool officeBusy)
	{
		if (!startingOffice)
		{
			if (!officeBusy)
			{
				return HubConflict.None;
			}
			return HubConflict.OfficeBusy;
		}
		if (!appsBusy)
		{
			return HubConflict.None;
		}
		return HubConflict.AppsBusy;
	}

	public static HubBlock Block(bool remote, bool hasApproved, bool expired, bool direct, bool hasWinget)
	{
		if (remote && hasApproved)
		{
			if (!expired)
			{
				if (direct || hasWinget)
				{
					return HubBlock.None;
				}
				return HubBlock.NeedsWinget;
			}
			return HubBlock.Expired;
		}
		return HubBlock.OfficialOnly;
	}

	public static string CatalogLine(long rev, long issuedAt, long nowUnix, string source, bool en)
	{
		List<string> list = new List<string> { L($"Danh mục: rev {rev}", $"Catalog: rev {rev}") };
		if (issuedAt > 0 && nowUnix >= issuedAt)
		{
			long num = (nowUnix - issuedAt) / 60;
			long num2 = num / 60;
			long value = num2 / 24;
			List<string> list2 = list;
			string item;
			if (num < 1)
			{
				item = L("vừa cập nhật", "updated just now");
			}
			else if (num < 60)
			{
				item = L($"cập nhật {num} phút trước", $"updated {num} min ago");
			}
			else
			{
				item = ((num2 < 48) ? L($"cập nhật {num2} giờ trước", $"updated {num2} h ago") : L($"cập nhật {value} ngày trước", $"updated {value} days ago"));
			}
			list2.Add(item);
		}
		string text = source switch
		{
			"cpanel" => L("nguồn máy chủ chính", "main server"), 
			"pages" => L("nguồn dự phòng", "backup source"), 
			"cache" => L("bản lưu trên máy (chưa kết nối được máy chủ)", "saved copy (server unreachable)"), 
			_ => "", 
		};
		if (text.Length > 0)
		{
			list.Add(text);
		}
		return string.Join(" · ", list);
		string L(string vi, string e)
		{
			if (!en)
			{
				return vi;
			}
			return e;
		}
	}

	public static string CardSubline(string publisher, string version, string fallback)
	{
		string text = string.Join(" · ", from x in new string[2] { publisher, version }
			where !string.IsNullOrWhiteSpace(x)
			select x.Trim());
		string text2;
		if (text.Length <= 0)
		{
			text2 = fallback;
			if (text2 == null)
			{
				return "";
			}
		}
		else
		{
			text2 = text;
		}
		return text2;
	}

	public static SoftwarePackage PackageFor(CatalogApp app, SoftwareCatalog catalog)
	{
		if (app == null)
		{
			return null;
		}
		if (app.DirectPackage != null)
		{
			return app.DirectPackage;
		}
		if (catalog == null)
		{
			return null;
		}
		return catalog.Packages.FirstOrDefault((SoftwarePackage p) => p.Module.Length == 0 && (SameId(p.WingetId) || p.Versions.Any((SoftwareVersion v) => SameId(v.WingetId)))) ?? catalog.Packages.FirstOrDefault((SoftwarePackage p) => p.Module.Length == 0 && p.NameEn == app.Name && p.OfficialUrl == app.Site);
		bool SameId(string id)
		{
			if (app.Id.Length > 0)
			{
				return string.Equals(id, app.Id, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	public static bool LicenseMatch(LicenseLabel license, ICollection<LicenseLabel> on)
	{
		if (on != null && on.Count != 0)
		{
			return on.Contains(license);
		}
		return true;
	}

	public static WingetRowGate GateWingetRow(string id, string source, ISet<string> approved, bool hubSelectable)
	{
		if (!WingetLogic.IsSafeId(id))
		{
			return WingetRowGate.BadId;
		}
		if (!string.IsNullOrEmpty(source) && !string.Equals(source, "winget", StringComparison.OrdinalIgnoreCase))
		{
			return WingetRowGate.NotWingetSource;
		}
		if (approved == null || !approved.Contains(id))
		{
			return WingetRowGate.NotApproved;
		}
		if (!hubSelectable)
		{
			return WingetRowGate.NotInstallableHere;
		}
		return WingetRowGate.Ok;
	}

	public static bool DockOverlay(double contentWidth)
	{
		return contentWidth < 420.0;
	}

	public static long PlanSize(CatalogApp c)
	{
		if (c?.DirectVersion == null)
		{
			return (c?.ApprovedWinget?.Size).GetValueOrDefault();
		}
		return c.DirectVersion.Size;
	}

	public static (long Known, int Missing) DownloadTotal(IEnumerable<long> sizes)
	{
		long num = 0L;
		int num2 = 0;
		foreach (long size in sizes)
		{
			if (size > 0)
			{
				num += size;
			}
			else
			{
				num2++;
			}
		}
		return (Known: num, Missing: num2);
	}

	public static string DownloadTotalText(long known, int missing)
	{
		if (known > 0)
		{
			return ((missing > 0) ? "≈ " : "") + StorageToolsService.FormatBytes(known);
		}
		return null;
	}

	public static int CardColumns(double gridWidth, bool overlay)
	{
		return 1;
	}
}
