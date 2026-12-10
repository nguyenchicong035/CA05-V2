using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;
using SysInfoWpf.Services.Bloat;

namespace SysInfoWpf.Services;

public static class BloatwareService
{
	private sealed class CatalogRule
	{
		public string[] Keywords;

		public BloatwareCategory Category;

		public BloatwareSafety Safety;

		public string Description;

		public string WingetId;

		public string StoreProductId;

		public bool PublisherOnly;

		public bool RequireTrialWord;
	}

	private static readonly CatalogRule[] Catalog = new CatalogRule[25]
	{
		new CatalogRule
		{
			Keywords = new string[2] { "mcafee", "webadvisor" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Recommended,
			WingetId = "McAfee.McAfee",
			StoreProductId = "9WZDNCRFJ354",
			Description = "McAfee / WebAdvisor dùng thử cài sẵn làm nặng máy và hiện popup. Gỡ an toàn vì Windows Defender đã bảo vệ tốt."
		},
		new CatalogRule
		{
			Keywords = new string[2] { "norton", "lifelock" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Recommended,
			WingetId = "Norton.Norton360",
			Description = "Norton Security / 360 bản dùng thử cài sẵn theo máy mới."
		},
		new CatalogRule
		{
			Keywords = new string[1] { "avast" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Recommended,
			WingetId = "Avast.AvastFreeAntivirus",
			Description = "Avast Antivirus cài sẵn theo máy."
		},
		new CatalogRule
		{
			Keywords = new string[1] { "avg" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Recommended,
			WingetId = "AVG.AVGAnitivirusFree",
			Description = "AVG Antivirus cài sẵn theo máy."
		},
		new CatalogRule
		{
			Keywords = new string[6] { "totalav", "pc protect", "scanguard", "rav endpoint", "reason cybersecurity", "safer web" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Recommended,
			Description = "Phần mềm bảo mật / VPN đi kèm bộ cài bên thứ ba (thường tự cài ngầm), khuyên gỡ bỏ."
		},
		new CatalogRule
		{
			Keywords = new string[6] { "kaspersky", "eset", "trend micro", "webroot", "bitdefender", "bkav" },
			Category = BloatwareCategory.TrialAV,
			Safety = BloatwareSafety.Caution,
			RequireTrialWord = true,
			Description = "Antivirus bản dùng thử. Chỉ gỡ nếu bạn không mua bản quyền."
		},
		new CatalogRule
		{
			Keywords = new string[14]
			{
				"hp jumpstart", "hpjumpstarts", "acer collection", "lenovo app explorer", "lenovo welcome", "dell digital delivery", "dell customer connect", "asus giftbox", "asus webstorage", "msi wallpaper",
				"omen gaming hub", "hp privacy settings", "hp documentation", "lenovo now"
			},
			Category = BloatwareCategory.OEM,
			Safety = BloatwareSafety.Recommended,
			Description = "Ứng dụng quảng cáo / giới thiệu khuyến mãi của hãng laptop, hoàn toàn không ảnh hưởng phần cứng."
		},
		new CatalogRule
		{
			Keywords = new string[16]
			{
				"dell supportassist", "hp support assistant", "lenovo vantage", "myasus", "armoury crate", "acer care center", "nitro sense", "predator sense", "msi center", "dragon center",
				"hp smart", "dell update", "dell power manager", "myhp", "lg control center", "samsung settings"
			},
			Category = BloatwareCategory.OEM,
			Safety = BloatwareSafety.Caution,
			Description = "Trung tâm điều khiển của hãng máy (quạt, pin, phím tắt). Chỉ gỡ nếu bạn dùng công cụ gọn nhẹ thay thế."
		},
		new CatalogRule
		{
			Keywords = new string[17]
			{
				"booking.com", "tripadvisor", "expedia", "amazon", "audible", "ebay", "agoda", "aliexpress", "expressvpn", "surfshark",
				"cyberlink", "powerdirector", "photodirector", "evernote", "dropbox promotion", "wildtangent", "pokki"
			},
			Category = BloatwareCategory.Sponsored,
			Safety = BloatwareSafety.Recommended,
			Description = "Ứng dụng đối tác quảng cáo cài sẵn trên laptop mới, gỡ hoàn toàn an toàn."
		},
		new CatalogRule
		{
			Keywords = new string[2] { "tiktok", "bytedance" },
			Category = BloatwareCategory.Sponsored,
			Safety = BloatwareSafety.Recommended,
			WingetId = "BytedancePte.Ltd.TikTok",
			StoreProductId = "9NH2GPH4JZS4",
			Description = "TikTok cài sẵn theo Windows 11, gỡ an toàn."
		},
		new CatalogRule
		{
			Keywords = new string[5] { "instagram", "facebook", "messenger", "whatsapp", "linkedin" },
			Category = BloatwareCategory.Sponsored,
			Safety = BloatwareSafety.Recommended,
			Description = "Shortcut / ứng dụng mạng xã hội gắn sẵn trên Start Menu."
		},
		new CatalogRule
		{
			Keywords = new string[7] { "netflix", "disney+", "disneyplus", "prime video", "amazonvideo", "hulu", "plex" },
			Category = BloatwareCategory.Sponsored,
			Safety = BloatwareSafety.Caution,
			WingetId = "9WZDNCRFJ3TJ",
			StoreProductId = "9WZDNCRFJ3TJ",
			Description = "Ứng dụng xem phim cài sẵn theo máy. Gỡ nếu bạn xem trên trình duyệt."
		},
		new CatalogRule
		{
			Keywords = new string[1] { "spotify" },
			Category = BloatwareCategory.Sponsored,
			Safety = BloatwareSafety.Caution,
			WingetId = "Spotify.Spotify",
			StoreProductId = "9NCBCSZSJRSB",
			Description = "Spotify cài sẵn theo Windows. Có thể gỡ nếu không nghe nhạc bằng Spotify."
		},
		new CatalogRule
		{
			Keywords = new string[9] { "candy crush", "candycrush", "bubble witch", "farm heroes", "march of empires", "royal revolt", "asphalt", "roblox", "minecraft" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			Description = "Game quảng cáo đi kèm Windows, gỡ an toàn để giải phóng bộ nhớ."
		},
		new CatalogRule
		{
			Keywords = new string[2] { "microsoft.549981c3f5f10", "cortana" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			WingetId = "9NFFX4SZZ23L",
			StoreProductId = "9NFFX4SZZ23L",
			Description = "Trợ lý ảo Cortana đời cũ của Microsoft (đã ngừng hỗ trợ), khuyên gỡ bỏ."
		},
		new CatalogRule
		{
			Keywords = new string[7] { "bingnews", "microsoft.bingnews", "bingweather", "microsoft.bingweather", "bingfinance", "bingsports", "bingtravel" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			WingetId = "9WZDNCRFHVFW",
			StoreProductId = "9WZDNCRFHVFW",
			Description = "Ứng dụng Tin tức / Thời tiết / Tài chính MSN Bing chạy ngầm cập nhật liên tục."
		},
		new CatalogRule
		{
			Keywords = new string[5] { "microsoft.gethelp", "microsoft.getstarted", "windowsfeedbackhub", "microsoft.windowsfeedbackhub", " advertising.xaml" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			StoreProductId = "9NBLGGH4R32N",
			Description = "Ứng dụng Mẹo vặt (Tips), Get Help & Feedback Hub của Windows ít khi dùng tới."
		},
		new CatalogRule
		{
			Keywords = new string[2] { "solitairecollection", "microsoft solitaire" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			WingetId = "9WZDNCRFHWD2",
			StoreProductId = "9WZDNCRFHWD2",
			Description = "Game đánh bài Microsoft Solitaire Collection cài sẵn."
		},
		new CatalogRule
		{
			Keywords = new string[6] { "mixedreality.portal", "microsoft.mixedreality", "3dviewer", "microsoft.microsoft3dviewer", "print3d", "mspaint3d" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			StoreProductId = "9NBLGGH42THS",
			Description = "Ứng dụng Thực tế ảo Mixed Reality & 3D Viewer không cần thiết trên laptop thông thường."
		},
		new CatalogRule
		{
			Keywords = new string[6] { "skypeapp", "microsoft.skypeapp", "people", "microsoft.people", "windowscommunicationsapps", "hxoutlook" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Recommended,
			WingetId = "Microsoft.Skype",
			StoreProductId = "9WZDNCRFJ364",
			Description = "Ứng dụng Skype / Danh bạ People / Mail cũ đi kèm Windows."
		},
		new CatalogRule
		{
			Keywords = new string[4] { "zunevideo", "zunemusic", "movies & tv", "films & tv" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Caution,
			StoreProductId = "9WZDNCRFJ3P2",
			Description = "Trình phát phim & nhạc Zune / Media cũ của Windows."
		},
		new CatalogRule
		{
			Keywords = new string[1] { "clipchamp" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Caution,
			WingetId = "Clipchamp.Clipchamp",
			StoreProductId = "9P1J8S7CCWWT",
			Description = "Trình ghép video trực tuyến Clipchamp đi kèm Windows 11."
		},
		new CatalogRule
		{
			Keywords = new string[3] { "copilot", "microsoft.copilot", "windows.ai.copilot" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Caution,
			WingetId = "9NHT9RB2F4HD",
			StoreProductId = "9NHT9RB2F4HD",
			Description = "Trợ lý AI Microsoft Copilot trên thanh tác vụ. Gỡ nếu bạn không dùng."
		},
		new CatalogRule
		{
			Keywords = new string[2] { "officehub", "microsoftofficehub" },
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Caution,
			WingetId = "9WZDNCRD29V9",
			StoreProductId = "9WZDNCRD29V9",
			Description = "Ứng dụng Microsoft 365 Copilot (trước là Office) đi kèm Windows: trang mở tài liệu Office và Copilot cho tài khoản Microsoft 365. Gỡ không ảnh hưởng Word / Excel / PowerPoint đã cài."
		},
		new CatalogRule
		{
			Keywords = new string[15]
			{
				"yourphone", "phoneli", "windows.devhome", "microsoft.devhome", "outlookforwindows", "microsoft.outlookforwindows", "powerautomate", "todos", "microsoft.todos", "whiteboard",
				"onenote", " gamingapp", "xboxapp", "xboxgameoverlay", "xboxgamingoverlay"
			},
			Category = BloatwareCategory.WindowsBundle,
			Safety = BloatwareSafety.Caution,
			Description = "Tiện ích phụ đi kèm Windows 11 (Phone Link, Dev Home, Outlook New, Power Automate, Xbox...). Có thể gỡ nếu không sử dụng và cài lại bất cứ lúc nào."
		}
	};

	private static readonly ConditionalWeakTable<BloatwareItem, object> UserHiveItems = new ConditionalWeakTable<BloatwareItem, object>();

	private static readonly ConcurrentDictionary<string, string> AppxNameCache = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static string HistoryFilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "bloatware_history.json");

	public static async Task<List<BloatwareItem>> ScanBloatwareAsync(IProgress<string> progress, bool includeAllStoreApps = false)
	{
		return await Task.Run(() =>
		{
			List<BloatwareItem> list = new List<BloatwareItem>();
			HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			progress?.Report("Đang quét danh sách phần mềm Win32 / MSI đã cài đặt...");
			DateTime? osOriginal = (includeAllStoreApps ? ((DateTime?)null) : ReadOriginalOsInstallDate());
			bool onlyPreinstalled = !includeAllStoreApps;
			using (RegistryKey hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				ScanUninstallKey(hive, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", list, seen, onlyPreinstalled, osOriginal, userHive: false);
				ScanUninstallKey(hive, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", list, seen, onlyPreinstalled, osOriginal, userHive: false);
			}
			using (RegistryKey hive2 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
			{
				ScanUninstallKey(hive2, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", list, seen, onlyPreinstalled, osOriginal, userHive: true);
			}
			progress?.Report("Đang quét chuyên sâu các gói ứng dụng Microsoft Store (Appx)...");
			ScanAppxPackages(list, seen, includeAllStoreApps);
			progress?.Report("Đang tải icon và tên ứng dụng...");
			Parallel.ForEach(list, new ParallelOptions
			{
				MaxDegreeOfParallelism = 4
			}, (BloatwareItem it) =>
			{
				if (it.IsAppx)
				{
					try
					{
						it.Name = ResolveAppxDisplayName(it.PackageFullName, it.InstallLocation);
					}
					catch
					{
					}
				}
				try
				{
					it.AppIcon = (it.IsAppx ? AppIconResolver.FromAppx(it.InstallLocation) : AppIconResolver.FromWin32(it.DisplayIcon, it.InstallLocation, it.UninstallString));
				}
				catch
				{
				}
			});
			return (from x in list
				orderby x.Safety, x.Category, x.Name
				select x).ToList();
		});
	}

	public static async Task<bool> UninstallItemAsync(BloatwareItem item, IProgress<string> logger, AppRestoreLogic.AppxScope scope = AppRestoreLogic.AppxScope.CurrentUser)
	{
		return await UninstallItemDetailedAsync(item, logger, scope) == BloatRunResult.Applied;
	}

	public static async Task<BloatRunResult> UninstallItemDetailedAsync(BloatwareItem item, IProgress<string> logger, AppRestoreLogic.AppxScope scope = AppRestoreLogic.AppxScope.CurrentUser)
	{
		if (item == null)
		{
			throw new ArgumentNullException("item");
		}
		return await Task.Run(() =>
		{
			if (item.IsAppx && BloatwarePreinstall.IsProtectedPackage(item.PackageFullName))
			{
				logger?.Report(L("⊘ " + item.Name + ": gói hệ thống / thành phần dùng chung — bỏ qua, không gỡ.", "⊘ " + item.Name + ": system / shared component package — skipped, not removed."));
				return BloatRunResult.Skipped;
			}
			if (item.IsAppx && item.ProvisionedOnly)
			{
				if (scope == AppRestoreLogic.AppxScope.CurrentUser)
				{
					logger?.Report(L("⊘ " + item.Name + ": chỉ là gói cấp sẵn, chưa cài cho tài khoản này — bật \"mọi tài khoản + cấp sẵn\" để gỡ.", "⊘ " + item.Name + ": only provisioned, not installed for this account — turn on \"all accounts + provisioned\" to remove it."));
					return BloatRunResult.Skipped;
				}
				switch (AppRestoreLogic.ParsePreflight(RunProcessCode("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(AppRestoreLogic.ProvisionedPreflightScript(item.PackageFullName))), 90000, null)))
				{
				case AppRestoreLogic.Preflight.Missing:
					logger?.Report(L("⊘ " + item.Name + ": gói cấp sẵn không còn (có thể đã gỡ) — bỏ qua, hãy quét lại.", "⊘ " + item.Name + ": the provisioned package is gone (maybe already removed) — skipped, scan again."));
					return BloatRunResult.Skipped;
				default:
					logger?.Report(L("✗ " + item.Name + ": không kiểm tra lại được gói cấp sẵn trước khi gỡ — chưa gỡ.", "✗ " + item.Name + ": could not re-check the provisioned package before removal — not removed."));
					return BloatRunResult.Failed;
				case AppRestoreLogic.Preflight.Ok:
					break;
				}
			}
			else if (item.IsAppx && !string.IsNullOrWhiteSpace(item.PackageFullName))
			{
				switch (AppRestoreLogic.ParsePreflight(AppxNative.Preflight(item.PackageFullName)))
				{
				case AppRestoreLogic.Preflight.Protected:
					logger?.Report(L("⊘ " + item.Name + ": kiểm tra lại thấy là gói framework / hệ thống / không gỡ được — bỏ qua.", "⊘ " + item.Name + ": re-check shows a framework / system / non-removable package — skipped."));
					return BloatRunResult.Skipped;
				case AppRestoreLogic.Preflight.HasDependents:
					logger?.Report(L("⊘ " + item.Name + ": có gói khác đang phụ thuộc vào gói này — bỏ qua để không làm hỏng ứng dụng khác.", "⊘ " + item.Name + ": another package depends on it — skipped so other apps keep working."));
					return BloatRunResult.Skipped;
				case AppRestoreLogic.Preflight.Missing:
					logger?.Report(L("⊘ " + item.Name + ": gói không còn cho tài khoản này (có thể đã gỡ hoặc đã cập nhật) — bỏ qua, hãy quét lại.", "⊘ " + item.Name + ": the package is no longer present for this account (removed or updated) — skipped, scan again."));
					return BloatRunResult.Skipped;
				case AppRestoreLogic.Preflight.QueryFailed:
					logger?.Report(L("✗ " + item.Name + ": không kiểm tra lại được gói trước khi gỡ — chưa gỡ.", "✗ " + item.Name + ": could not re-check the package before removal — not removed."));
					return BloatRunResult.Failed;
				}
			}
			return (!UninstallCore(item, logger, scope)) ? BloatRunResult.Failed : BloatRunResult.Applied;
		});
	}

	private static bool UninstallCore(BloatwareItem item, IProgress<string> logger, AppRestoreLogic.AppxScope scope)
	{
		try
		{
			bool flag = false;
			bool flag2 = false;
			if (item.IsAppx && BloatwarePreinstall.IsProtectedPackage(item.PackageFullName))
			{
				logger?.Report(L("✗ " + item.Name + ": gói hệ thống / thành phần dùng chung — không gỡ.", "✗ " + item.Name + ": system / shared component package — not removed."));
				return false;
			}
			string text = RecordRemovedEntry(item, item.IsAppx ? scope.ToString() : null, out var error);
			if (text == null)
			{
				logger?.Report(L("✗ " + item.Name + ": không lưu được thông tin hoàn tác — chưa gỡ. " + error, "✗ " + item.Name + ": could not save undo info — not uninstalled. " + error));
				return false;
			}
			if (item.IsAppx)
			{
				if (string.IsNullOrWhiteSpace(item.PackageFullName))
				{
					logger?.Report("Không tìm thấy PackageFullName của " + item.Name + ".");
					return false;
				}
				logger?.Report($"Đang gỡ gói Store: {item.Name} ({item.PackageFullName})...");
				string text2 = item.PackageFullName.Split('_')[0];
				logger?.Report((scope == AppRestoreLogic.AppxScope.CurrentUser) ? L("Phạm vi: chỉ tài khoản đang dùng.", "Scope: current account only.") : L("Phạm vi: mọi tài khoản + gói cài sẵn cho tài khoản mới.", "Scope: all accounts + preinstalled package for new accounts."));
				bool cmdOk;
				if (scope == AppRestoreLogic.AppxScope.CurrentUser && !item.ProvisionedOnly)
				{
					cmdOk = AppxNative.RemoveForCurrentUser(item.PackageFullName, 180000, logger);
				}
				else
				{
					string s = ((item.ProvisionedOnly && scope == AppRestoreLogic.AppxScope.AllUsersAndProvisioned) ? AppRestoreLogic.ProvisionedRemoveScript(item.PackageFullName, text2) : AppRestoreLogic.AppxRemoveScript(item.PackageFullName, text2, scope));
					string text3 = Convert.ToBase64String(Encoding.Unicode.GetBytes(s));
					cmdOk = RunProcess("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + text3, 180000, logger);
				}
				return FinishAppxRemoval(item, text, text2, scope, cmdOk, logger);
			}
			string text4 = ((!string.IsNullOrWhiteSpace(item.QuietUninstallString)) ? item.QuietUninstallString : item.UninstallString);
			if (string.IsNullOrWhiteSpace(text4))
			{
				logger?.Report("Không tìm thấy lệnh gỡ cho " + item.Name + ".");
				return false;
			}
			logger?.Report("Đang chạy trình gỡ cài đặt cho: " + item.Name + "...");
			if (text4.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				string text5 = ExtractGuid(text4);
				int num;
				if (text5 != null)
				{
					num = RunUninstallCode(item, "msiexec.exe", "/x " + text5 + " /quiet /norestart", 600000, logger);
				}
				else
				{
					SplitCommand(text4, out var exe, out var args);
					if (string.IsNullOrWhiteSpace(exe))
					{
						return false;
					}
					num = RunUninstallCode(item, exe, args, 600000, logger);
				}
				flag = num == 0 || num == 3010 || num == 1641;
				flag2 = num == 3010 || num == 1641;
				if (flag2)
				{
					logger?.Report(item.Name + ": đã gỡ, cần khởi động lại máy để hoàn tất.");
				}
				goto IL_03e0;
			}
			SplitCommand(text4, out var exe2, out var args2);
			if (string.IsNullOrWhiteSpace(exe2))
			{
				return false;
			}
			bool flag3 = UserHiveItems.TryGetValue(item, out var _);
			bool flag4;
			if (!flag3)
			{
				PortableSetup.OwnUninstall ownUninstall = PortableSetup.ParseOwnUninstall(exe2, args2, Environment.SystemDirectory, PortableSetup.ProgramFilesRoots());
				if ((object)ownUninstall != null)
				{
					flag4 = PortableSetup.RunOwnUninstall(ownUninstall) == 0;
					goto IL_03df;
				}
			}
			flag4 = ((!flag3 && EvKeySetup.IsOwnUninstall(exe2, args2, Environment.SystemDirectory)) ? EvKeySetup.Uninstall(EvKeySetup.RealEnv()) : (RunUninstallCode(item, exe2, args2, 600000, logger) == 0));
			goto IL_03df;
			IL_03df:
			flag = flag4;
			goto IL_03e0;
			IL_03e0:
			bool flag5 = !flag2 && PositivelyStillInstalled(item);
			if (!flag & flag5)
			{
				RemoveHistoryId(text);
			}
			if (flag & flag5)
			{
				logger?.Report("✗ " + item.Name + ": trình gỡ chạy xong nhưng ứng dụng VẪN CÒN trên máy — gỡ KHÔNG thành công.");
				flag = false;
			}
			if (flag)
			{
				logger?.Report("✓ Đã gỡ thành công " + item.Name + " (Đã lưu vào danh sách Hoàn tác / Tải lại).");
			}
			return flag;
		}
		catch (Exception ex)
		{
			logger?.Report("Lỗi khi gỡ " + item.Name + ": " + ex.Message);
			return false;
		}
	}

	public static List<RemovedBloatwareEntry> GetRemovedHistory()
	{
		string error;
		return GetRemovedHistory(out error);
	}

	public static List<RemovedBloatwareEntry> GetRemovedHistory(out string error)
	{
		BloatHistoryStore.Read(HistoryFilePath, out List<RemovedBloatwareEntry> list, out error);
		return list.OrderByDescending((RemovedBloatwareEntry x) => x.RemovedAt).ToList();
	}

	public static bool RecordRemovedItem(BloatwareItem item, string scope = null)
	{
		string error;
		return RecordRemovedEntry(item, scope, out error) != null;
	}

	private static string HistoryKey(RemovedBloatwareEntry e)
	{
		return BloatHistoryStore.IdentityKey(e.IsAppx, e.PackageFamilyName, e.PackageFullName, e.Name, e.Publisher, e.RemovedScope, e.UserSid);
	}

	private static string RecordRemovedEntry(BloatwareItem item, string scope, out string error)
	{
		error = null;
		if (item == null)
		{
			return null;
		}
		RemovedBloatwareEntry entry = new RemovedBloatwareEntry
		{
			Name = item.Name,
			Publisher = item.Publisher,
			Version = item.Version,
			CategoryName = item.CategoryName,
			IsAppx = item.IsAppx,
			PackageFullName = item.PackageFullName,
			PackageFamilyName = item.PackageFamilyName,
			InstallLocation = item.InstallLocation,
			WingetId = item.WingetId,
			StoreProductId = item.StoreProductId,
			RemovedAt = DateTime.Now,
			RemovedScope = scope,
			UserSid = CurrentSid()
		};
		string key = HistoryKey(entry);
		if (!BloatHistoryStore.Update(HistoryFilePath, (List<RemovedBloatwareEntry> list) =>
		{
			list.RemoveAll((RemovedBloatwareEntry x) => HistoryKey(x) == key);
			list.Insert(0, entry);
			return true;
		}, out error))
		{
			return null;
		}
		return entry.Id;
	}

	private static string CurrentSid()
	{
		try
		{
			using WindowsIdentity windowsIdentity = WindowsIdentity.GetCurrent();
			return windowsIdentity.User?.Value;
		}
		catch
		{
			return null;
		}
	}

	private static void RemoveHistoryId(string id)
	{
		BloatHistoryStore.Update(HistoryFilePath, (List<RemovedBloatwareEntry> l) => l.RemoveAll((RemovedBloatwareEntry x) => x.Id == id) > 0, out var _);
	}

	private static bool FinishAppxRemoval(BloatwareItem item, string recId, string pkgName, AppRestoreLogic.AppxScope scope, bool cmdOk, IProgress<string> logger)
	{
		bool? userPresent = PresenceFromExit(AppxNative.CurrentUserPresence(pkgName));
		AppRestoreLogic.AllUsersCheck allUsersCheck = AppRestoreLogic.AllUsersCheck.Unknown;
		if (scope == AppRestoreLogic.AppxScope.AllUsersAndProvisioned)
		{
			allUsersCheck = AppRestoreLogic.ParseAllUsersCheck(RunPsCapture(AppRestoreLogic.AppxAllUsersCheckScript(pkgName), 60000, out var output), output);
		}
		AppRestoreLogic.RemovalOutcome removalOutcome = AppRestoreLogic.DecideAppxRemoval(scope, userPresent, allUsersCheck);
		if (!AppRestoreLogic.KeepUndoRecord(removalOutcome, scope))
		{
			RemoveHistoryId(recId);
		}
		switch (removalOutcome)
		{
		case AppRestoreLogic.RemovalOutcome.Success:
			logger?.Report(cmdOk ? L("✓ Đã gỡ thành công " + item.Name + " (Đã lưu vào danh sách Hoàn tác / Tải lại).", "✓ Uninstalled " + item.Name + " (saved to the Undo / Reinstall list).") : L("✓ " + item.Name + ": lệnh gỡ báo lỗi nhưng hậu kiểm thấy gói đã gỡ đúng phạm vi (đã lưu Hoàn tác).", "✓ " + item.Name + ": the uninstall command reported an error but the post-check shows the package is removed for the chosen scope (undo saved)."));
			return true;
		case AppRestoreLogic.RemovalOutcome.NotRemoved:
			logger?.Report(L("✗ " + item.Name + ": gói VẪN CÒN cho tài khoản này — gỡ KHÔNG thành công.", "✗ " + item.Name + ": the package is STILL present for this account — uninstall failed."));
			return false;
		case AppRestoreLogic.RemovalOutcome.Partial:
			logger?.Report(allUsersCheck switch
			{
				AppRestoreLogic.AllUsersCheck.StillInstalledForOthers => L("⚠ " + item.Name + ": một phần — tài khoản khác vẫn còn ứng dụng (có thể cần tài khoản đó đăng nhập/khởi động lại). Thông tin hoàn tác được giữ.", "⚠ " + item.Name + ": partial — another account still has the app (that account may need to sign in or restart). Undo info kept."), 
				AppRestoreLogic.AllUsersCheck.StillProvisioned => L("⚠ " + item.Name + ": một phần — gói cài sẵn cho tài khoản mới VẪN CÒN. Thông tin hoàn tác được giữ.", "⚠ " + item.Name + ": partial — the preinstalled package for new accounts is STILL there. Undo info kept."), 
				_ => L("⚠ " + item.Name + ": một phần — tài khoản này vẫn còn gói nhưng phạm vi khác đã thay đổi. Thông tin hoàn tác được giữ.", "⚠ " + item.Name + ": partial — this account still has the package but other scopes changed. Undo info kept."), 
			});
			return false;
		default:
			logger?.Report(L("? " + item.Name + ": không xác minh được kết quả gỡ (truy vấn lỗi/hết giờ). Thông tin hoàn tác được giữ.", "? " + item.Name + ": could not verify the uninstall result (query error/timeout). Undo info kept."));
			return false;
		}
	}

	public static void ClearHistory()
	{
		try
		{
			if (File.Exists(HistoryFilePath))
			{
				File.Delete(HistoryFilePath);
			}
		}
		catch
		{
		}
	}

	public static void RemoveFromHistory(RemovedBloatwareEntry entry)
	{
		if (entry == null)
		{
			return;
		}
		string key = HistoryKey(entry);
		BloatHistoryStore.Update(HistoryFilePath, (List<RemovedBloatwareEntry> l) => l.RemoveAll((RemovedBloatwareEntry x) => x.Id == entry.Id || (HistoryKey(x) == key && x.RemovedAt == entry.RemovedAt)) > 0, out var _);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static bool? PresenceFromExit(int code)
	{
		return AppRestoreLogic.PresenceFromExit(code);
	}

	private static bool? PresenceFromWingetExit(int code)
	{
		return AppRestoreLogic.PresenceFromWingetExit(code);
	}

	private static bool? VerifyRestored(RemovedBloatwareEntry entry)
	{
		string text = AppxIdentityName(entry);
		if (entry.IsAppx && !string.IsNullOrWhiteSpace(text))
		{
			return PresenceFromExit(AppxNative.CurrentUserPresence(text));
		}
		string text2 = ((!string.IsNullOrWhiteSpace(entry.WingetId)) ? entry.WingetId : entry.StoreProductId);
		if (string.IsNullOrWhiteSpace(text2))
		{
			return null;
		}
		return PresenceFromWingetExit(RunProcessCode("winget.exe", "list --id \"" + text2.Replace("\"", "") + "\" --exact --accept-source-agreements", 60000, null));
	}

	public static async Task<bool> ReinstallRemovedItemAsync(RemovedBloatwareEntry entry, IProgress<string> logger)
	{
		if (entry == null)
		{
			return false;
		}
		return await Task.Run(() =>
		{
			try
			{
				if (entry.IsAppx && !string.IsNullOrWhiteSpace(entry.InstallLocation))
				{
					string text = Path.Combine(entry.InstallLocation, "AppxManifest.xml");
					if (File.Exists(text))
					{
						logger?.Report("Đang khôi phục tức thì " + entry.Name + " từ gói hệ thống sẵn có...");
						string s = "$ErrorActionPreference='Stop'; Add-AppxPackage -DisableDevelopmentMode -Register '" + text.Replace("'", "''") + "'";
						if (RunProcess("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(s)), 90000, logger) && Verified("✓ Đã khôi phục hoàn tất " + entry.Name + " ngay lập tức!"))
						{
							return true;
						}
					}
				}
				string text2 = AppxIdentityName(entry);
				if (entry.IsAppx && !string.IsNullOrWhiteSpace(text2))
				{
					logger?.Report("Đang kiểm tra bộ đệm gói WindowsApps cho " + entry.Name + "...");
					string text3 = text2.Replace("'", "").Replace("\"", "");
					string s2 = "$ErrorActionPreference='Stop'; $pkg = Get-AppxPackage -AllUsers -Name '" + text3 + "' | Select-Object -First 1; if ($pkg -and $pkg.InstallLocation) { Add-AppxPackage -DisableDevelopmentMode -Register ($pkg.InstallLocation + '\\AppxManifest.xml'); exit 0 } else { exit 1 }";
					if (RunProcess("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(s2)), 90000, logger) && Verified("✓ Đã đăng ký lại thành công gói " + entry.Name + " từ bộ đệm hệ thống!"))
					{
						return true;
					}
				}
				string text4 = ((!string.IsNullOrWhiteSpace(entry.WingetId)) ? entry.WingetId : entry.StoreProductId);
				if (!string.IsNullOrWhiteSpace(text4) && Regex.IsMatch(text4, "^[A-Za-z0-9][A-Za-z0-9._+\\-]{0,127}$"))
				{
					logger?.Report("Đang tải và cài đặt lại " + entry.Name + " qua Windows Package Manager (winget)...");
					string arguments = "install --id \"" + text4 + "\" --exact --accept-package-agreements --accept-source-agreements --silent" + (Regex.IsMatch(text4, "^[0-9A-Z]{12}$") ? " --source msstore" : "");
					if (RunProcess("winget.exe", arguments, 300000, logger) && Verified("✓ Đã tải và cài đặt lại thành công " + entry.Name + "!"))
					{
						return true;
					}
				}
				if (!string.IsNullOrWhiteSpace(entry.StoreProductId))
				{
					logger?.Report("Đang mở Microsoft Store tới trang tải của " + entry.Name + "...");
					Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?ProductId=" + entry.StoreProductId)
					{
						UseShellExecute = true
					});
				}
				else
				{
					string text5 = Uri.EscapeDataString(entry.Name ?? "");
					logger?.Report("Đang mở Microsoft Store tìm kiếm '" + entry.Name + "' để tải lại...");
					Process.Start(new ProcessStartInfo("ms-windows-store://search/?query=" + text5)
					{
						UseShellExecute = true
					});
				}
				logger?.Report("Chưa tự cài lại được " + entry.Name + ": hãy bấm Tải/Cài đặt trong Microsoft Store rồi kiểm tra lại.");
				return false;
			}
			catch (Exception ex)
			{
				logger?.Report("Không thể tự động tải lại " + entry.Name + ": " + ex.Message);
				return false;
			}
		});
		bool Verified(string okMsg)
		{
			if (!AppRestoreLogic.SameUser(entry.UserSid, CurrentSid()))
			{
				logger?.Report(L("⚠ " + entry.Name + " được gỡ từ tài khoản khác — hãy cài lại khi đăng nhập tài khoản đó. Giữ mục trong lịch sử.", "⚠ " + entry.Name + " was removed from another account — reinstall it while signed in to that account. Keeping it in the history."));
				return false;
			}
			bool? flag = VerifyRestored(entry);
			if (flag == true && entry.IsAppx && entry.RemovedScope == "AllUsersAndProvisioned")
			{
				logger?.Report(L("⚠ Một phần: " + entry.Name + " đã có lại cho tài khoản này, nhưng gói cài sẵn và tài khoản khác chưa được khôi phục. Giữ mục trong lịch sử.", "⚠ Partial: " + entry.Name + " is back for this account, but the preinstalled package and other accounts were not restored. Keeping it in the history."));
				return true;
			}
			if (flag == true)
			{
				RemoveFromHistory(entry);
				logger?.Report(okMsg);
				return true;
			}
			logger?.Report((!flag.HasValue) ? L("⚠ Lệnh đã chạy nhưng chưa xác minh được " + entry.Name + " đã cài — giữ mục trong lịch sử.", "⚠ The command ran but " + entry.Name + " could not be verified as installed — keeping it in the history.") : L("⚠ Lệnh báo xong nhưng " + entry.Name + " chưa có cho tài khoản này — thử cách khác.", "⚠ The command reported success but " + entry.Name + " is not present for this account — trying another way."));
			return false;
		}
	}

	internal static DateTime? ReadOriginalOsInstallDate()
	{
		List<long> list = new List<long>();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
			{
				if (registryKey2?.GetValue("InstallDate") is int num)
				{
					list.Add((uint)num);
				}
			}
			using RegistryKey registryKey3 = registryKey.OpenSubKey("SYSTEM\\Setup");
			if (registryKey3 != null)
			{
				foreach (string item in from n in registryKey3.GetSubKeyNames()
					where n.StartsWith("Source OS", StringComparison.OrdinalIgnoreCase)
					select n)
				{
					using RegistryKey registryKey4 = registryKey3.OpenSubKey(item);
					if (registryKey4?.GetValue("InstallDate") is int num2)
					{
						list.Add((uint)num2);
					}
				}
			}
		}
		catch
		{
		}
		return BloatwarePreinstall.OriginalOsInstallDate(list);
	}

	private static void ScanUninstallKey(RegistryKey hive, string subPath, List<BloatwareItem> output, HashSet<string> seen, bool onlyPreinstalled, DateTime? osOriginal, bool userHive)
	{
		try
		{
			using RegistryKey registryKey = hive.OpenSubKey(subPath);
			if (registryKey == null)
			{
				return;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
					if (registryKey2 == null || (registryKey2.GetValue("SystemComponent") is int num && num == 1))
					{
						continue;
					}
					string text = registryKey2.GetValue("DisplayName") as string;
					string text2 = registryKey2.GetValue("UninstallString") as string;
					if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(text2))
					{
						continue;
					}
					string text3 = (registryKey2.GetValue("Publisher") as string) ?? "";
					CatalogRule catalogRule = MatchRule(text, text3);
					if (catalogRule != null && (!onlyPreinstalled || BloatwarePreinstall.IsWin32Preinstalled(BloatwarePreinstall.ParseInstallDate(registryKey2.GetValue("InstallDate") as string), osOriginal, catalogRule.Category == BloatwareCategory.OEM)) && seen.Add("n:" + Normalize(text)))
					{
						BloatwareItem bloatwareItem = new BloatwareItem
						{
							Name = text.Trim(),
							Publisher = text3.Trim(),
							Version = ((registryKey2.GetValue("DisplayVersion") as string) ?? ""),
							InstallLocation = ((registryKey2.GetValue("InstallLocation") as string) ?? ""),
							Category = catalogRule.Category,
							Safety = catalogRule.Safety,
							Description = catalogRule.Description,
							WingetId = catalogRule.WingetId,
							StoreProductId = catalogRule.StoreProductId,
							IsAppx = false,
							IsSelected = (!userHive && catalogRule.Safety == BloatwareSafety.Recommended),
							UninstallString = text2,
							QuietUninstallString = ((registryKey2.GetValue("QuietUninstallString") as string) ?? ""),
							DisplayIcon = ((registryKey2.GetValue("DisplayIcon") as string) ?? "")
						};
						if (userHive)
						{
							UserHiveItems.AddOrUpdate(bloatwareItem, null);
						}
						output.Add(bloatwareItem);
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static void ScanAppxPackages(List<BloatwareItem> output, HashSet<string> seen, bool includeAllStoreApps)
	{
		try
		{
			BloatScopePlan.Clear();
			if (RunPsCapture("$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $prov=@(); try { $prov=@(Get-AppxProvisionedPackage -Online -ErrorAction Stop) } catch { }; $known = $prov.Count -gt 0; $adm = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator); $all=@{}; $allN=@{}; $allKnown=$false; if ($adm) { try { foreach ($q in @(Get-AppxPackage -AllUsers -ErrorAction Stop)) { $c=@($q.PackageUserInformation | Where-Object { \"$($_.InstallState)\" -eq 'Installed' }).Count; $all[$q.PackageFullName]=$c; $allN[$q.Name]=[int]$allN[$q.Name]+$c }; $allKnown=$true } catch { } }; $cur=@(Get-AppxPackage); $mine=@{}; foreach ($q in $cur) { $mine[$q.Name]=1 }; $rows=@($cur | Where-Object { $_.NonRemovable -eq $false -and $_.IsFramework -eq $false -and \"$($_.SignatureKind)\" -ne 'System' } | ForEach-Object { $n=$_.Name; $f=$_.PackageFullName; $pn=@($prov | Where-Object { $_.DisplayName -eq $n } | ForEach-Object { $_.PackageName }); [pscustomobject]@{ Name=$n; PackageFullName=$f; PackageFamilyName=$_.PackageFamilyName; Version=\"$($_.Version)\"; Publisher=$_.Publisher; InstallLocation=$_.InstallLocation; Provisioned=($pn.Count -gt 0); ProvisionKnown=$known; ProvNames=($pn -join '|'); ProvisionedOnly=$false; AllUsersCount=$(if ($allKnown -and $all.ContainsKey($f)) { [int]$all[$f] } else { -1 }) } }); $rows += @($prov | Where-Object { $_.DisplayName -and -not $mine.ContainsKey($_.DisplayName) } | ForEach-Object { $loc=''; try { $loc=Split-Path -Parent ([Environment]::ExpandEnvironmentVariables(\"$($_.InstallLocation)\")) } catch { }; [pscustomobject]@{ Name=$_.DisplayName; PackageFullName=$_.PackageName; PackageFamilyName=''; Version=\"$($_.Version)\"; Publisher=''; InstallLocation=$loc; Provisioned=$true; ProvisionKnown=$true; ProvNames=$_.PackageName; ProvisionedOnly=$true; AllUsersCount=$(if ($allKnown) { [int]$allN[$_.DisplayName] } else { -1 }) } }); $rows | ConvertTo-Json -Compress", 120000, out var output2) < 0 || string.IsNullOrWhiteSpace(output2))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(output2);
			if (jsonDocument.RootElement.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in jsonDocument.RootElement.EnumerateArray())
				{
					AddAppxIfMatched(item, output, seen, includeAllStoreApps);
				}
				return;
			}
			if (jsonDocument.RootElement.ValueKind == JsonValueKind.Object)
			{
				AddAppxIfMatched(jsonDocument.RootElement, output, seen, includeAllStoreApps);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Bloatware.ScanAppx", ex);
		}
	}

	private static void AddAppxIfMatched(JsonElement el, List<BloatwareItem> output, HashSet<string> seen, bool includeAllStoreApps)
	{
		try
		{
			string jsonString = GetJsonString(el, "Name");
			string jsonString2 = GetJsonString(el, "PackageFullName");
			if (string.IsNullOrWhiteSpace(jsonString) || string.IsNullOrWhiteSpace(jsonString2) || BloatwarePreinstall.IsProtectedPackage(jsonString))
			{
				return;
			}
			string text = GetJsonString(el, "Publisher");
			if (text.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
			{
				text = text.Substring(3);
				int num = text.IndexOf(',');
				if (num >= 0)
				{
					text = text.Substring(0, num);
				}
			}
			CatalogRule catalogRule = MatchRule(jsonString, text);
			if ((catalogRule != null || includeAllStoreApps) && (includeAllStoreApps || BloatwarePreinstall.IsAppxPreinstalled(GetJsonBool(el, "Provisioned"), GetJsonBool(el, "ProvisionKnown"))) && seen.Add(BloatwarePreinstall.AppxSeenKey(GetJsonString(el, "PackageFamilyName"), jsonString)))
			{
				bool jsonBool = GetJsonBool(el, "ProvisionedOnly");
				BloatScopePlan.Put(new AppxScopeInfo(jsonString2, BloatwareNames.Choose(null, jsonString), (el.TryGetProperty("AllUsersCount", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var value2)) ? value2 : (-1), BloatScopePlan.SplitNames(GetJsonString(el, "ProvNames")), GetJsonBool(el, "ProvisionKnown"), jsonBool));
				output.Add(new BloatwareItem
				{
					Name = BloatwareNames.Choose(null, jsonString),
					Publisher = text,
					Version = GetJsonString(el, "Version"),
					PackageFullName = jsonString2,
					PackageFamilyName = GetJsonString(el, "PackageFamilyName"),
					InstallLocation = GetJsonString(el, "InstallLocation"),
					ProvisionedOnly = jsonBool,
					Category = (catalogRule?.Category ?? BloatwareCategory.Other),
					Safety = (catalogRule?.Safety ?? BloatwareSafety.Keep),
					Description = (catalogRule?.Description ?? ("Gói ứng dụng Microsoft Store (" + jsonString + "). Có thể gỡ và khôi phục lại từ lịch sử bất cứ lúc nào.")),
					WingetId = (catalogRule?.WingetId ?? ""),
					StoreProductId = (catalogRule?.StoreProductId ?? ""),
					IsAppx = true,
					IsSelected = (catalogRule != null && catalogRule.Safety == BloatwareSafety.Recommended)
				});
			}
		}
		catch
		{
		}
	}

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
	private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, nint ppvReserved);

	private static string ResolveAppxDisplayName(string packageFullName, string installLocation)
	{
		string identity = BloatwareNames.IdentityFromFullName(packageFullName);
		if (string.IsNullOrWhiteSpace(packageFullName))
		{
			return BloatwareNames.Choose(null, identity);
		}
		return AppxNameCache.GetOrAdd(packageFullName, (string _) =>
		{
			string manifestName = null;
			try
			{
				manifestName = ReadManifestDisplayName(packageFullName, identity, installLocation);
			}
			catch (Exception ex)
			{
				Diag.Silent("Bloatware: đọc DisplayName từ AppxManifest", ex);
			}
			return BloatwareNames.Choose(manifestName, identity);
		});
	}

	private static string ReadManifestDisplayName(string packageFullName, string identity, string installLocation)
	{
		if (string.IsNullOrWhiteSpace(installLocation))
		{
			return null;
		}
		string text = Path.Combine(installLocation, "AppxManifest.xml");
		if (!File.Exists(text))
		{
			return null;
		}
		XElement root = XDocument.Load(text).Root;
		if (root == null)
		{
			return null;
		}
		List<string> list = new List<string>();
		string text2 = root.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "Properties")?.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "DisplayName")?.Value;
		if (!string.IsNullOrWhiteSpace(text2))
		{
			list.Add(text2.Trim());
		}
		string text3 = root.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "VisualElements")?.Attribute("DisplayName")?.Value;
		if (!string.IsNullOrWhiteSpace(text3))
		{
			list.Add(text3.Trim());
		}
		foreach (string item in list)
		{
			string text4 = (item.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? ResolveMsResource(item, packageFullName, identity) : item);
			if (BloatwareNames.IsUsableManifestName(text4, identity))
			{
				return text4;
			}
		}
		return null;
	}

	private static string ResolveMsResource(string value, string packageFullName, string identity)
	{
		foreach (string item in BloatwareNames.ResourceUriCandidates(value, identity))
		{
			StringBuilder stringBuilder = new StringBuilder(512);
			if (SHLoadIndirectString("@{" + packageFullName + "?" + item + "}", stringBuilder, stringBuilder.Capacity, IntPtr.Zero) == 0)
			{
				string text = stringBuilder.ToString().Trim();
				if (text.Length > 0)
				{
					return text;
				}
			}
		}
		return null;
	}

	private static bool GetJsonBool(JsonElement el, string property)
	{
		if (el.TryGetProperty(property, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static string GetJsonString(JsonElement el, string property)
	{
		if (el.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String)
		{
			return value.GetString() ?? "";
		}
		return "";
	}

	private static CatalogRule MatchRule(string displayName, string publisher)
	{
		string text = Normalize(displayName);
		bool flag = text.Contains("trial") || (displayName ?? "").IndexOf("dùng thử", StringComparison.OrdinalIgnoreCase) >= 0 || text.Contains("securityscan");
		CatalogRule[] catalog = Catalog;
		foreach (CatalogRule catalogRule in catalog)
		{
			if (catalogRule.RequireTrialWord && !flag)
			{
				continue;
			}
			string[] keywords = catalogRule.Keywords;
			foreach (string keyword in keywords)
			{
				if ((!catalogRule.PublisherOnly && BloatwarePreinstall.KeywordHit(displayName, keyword)) || BloatwarePreinstall.KeywordHit(publisher, keyword))
				{
					return catalogRule;
				}
			}
		}
		return null;
	}

	private static string Normalize(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		string text = s.ToLowerInvariant();
		foreach (char c in text)
		{
			if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	private static int RunPsCapture(string script, int timeoutMs, out string output)
	{
		output = "";
		try
		{
			string text = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
			using Process process = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + text)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return -1;
			}
			output = ProcUtil.Read(process, timeoutMs, out var _);
			return process.HasExited ? process.ExitCode : (-1);
		}
		catch (Exception ex)
		{
			Diag.Silent("Bloatware.RunPsCapture", ex);
			return -1;
		}
	}

	private static int RunUninstallCode(BloatwareItem item, string fileName, string arguments, int timeoutMs, IProgress<string> logger)
	{
		if (!UserHiveItems.TryGetValue(item, out var _) || !ElevationService.IsElevated)
		{
			return RunProcessCode(fileName, arguments, timeoutMs, logger);
		}
		int error;
		using Process process = UserProcess.Start((fileName.IndexOfAny(new char[2] { '\\', '/' }) < 0) ? Path.Combine(Environment.SystemDirectory, fileName) : fileName, arguments, Environment.SystemDirectory, out error);
		if (process == null)
		{
			logger?.Report("✗ " + item.Name + ": " + UserProcess.Reason(error, L));
			return -1;
		}
		if (!process.WaitForExit(timeoutMs))
		{
			logger?.Report(L("Hết thời gian chờ lệnh.", "The command timed out."));
			return -1;
		}
		return process.ExitCode;
	}

	internal static bool RunProcess(string fileName, string arguments, int timeoutMs, IProgress<string> logger)
	{
		return RunProcessCode(fileName, arguments, timeoutMs, logger) == 0;
	}

	internal static int RunProcessCode(string fileName, string arguments, int timeoutMs, IProgress<string> logger)
	{
		if (string.Equals(fileName, "winget.exe", StringComparison.OrdinalIgnoreCase))
		{
			fileName = WingetLocator.Find();
			if (fileName.Length == 0)
			{
				return -1;
			}
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(fileName, arguments)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return -1;
			}
			process.OutputDataReceived += (object _, DataReceivedEventArgs __) =>
			{
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs __) =>
			{
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill();
				}
				catch
				{
				}
				logger?.Report("Hết thời gian chờ lệnh.");
				return -1;
			}
			return process.ExitCode;
		}
		catch (Exception ex)
		{
			logger?.Report("Không chạy được lệnh: " + ex.Message);
			return -1;
		}
	}

	private static bool PositivelyStillInstalled(BloatwareItem item)
	{
		try
		{
			if (item.IsAppx)
			{
				return AppxNative.CurrentUserHas(item.PackageFullName, item.PackageFamilyName) == true;
			}
			string text = Normalize(item.Name);
			if (text.Length == 0)
			{
				return false;
			}
			bool flag = false;
			using (RegistryKey hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				flag |= UninstallKeyHasName(hive, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", text);
				flag |= UninstallKeyHasName(hive, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", text);
			}
			using (RegistryKey hive2 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
			{
				flag |= UninstallKeyHasName(hive2, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", text);
			}
			return flag;
		}
		catch
		{
			return false;
		}
	}

	private static bool UninstallKeyHasName(RegistryKey hive, string subPath, string normalizedName)
	{
		try
		{
			using RegistryKey registryKey = hive.OpenSubKey(subPath);
			if (registryKey == null)
			{
				return false;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
					if (registryKey2 != null)
					{
						string text = registryKey2.GetValue("DisplayName") as string;
						if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(registryKey2.GetValue("UninstallString") as string) && Normalize(text) == normalizedName)
						{
							return true;
						}
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static string AppxIdentityName(RemovedBloatwareEntry entry)
	{
		string[] array = new string[2]
		{
			entry?.PackageFamilyName,
			entry?.PackageFullName
		};
		foreach (string text in array)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				int num = text.IndexOf('_');
				string text2 = ((num > 0) ? text.Substring(0, num) : text).Trim();
				if (text2.Length > 0)
				{
					return text2;
				}
			}
		}
		return "";
	}

	private static string ExtractGuid(string cmd)
	{
		Match match = Regex.Match(cmd ?? "", "\\{[0-9A-Fa-f\\-]{36}\\}");
		if (!match.Success)
		{
			return null;
		}
		return match.Value;
	}

	internal static void SplitCommand(string cmd, out string exe, out string args)
	{
		exe = "";
		args = "";
		if (string.IsNullOrWhiteSpace(cmd))
		{
			return;
		}
		string text = cmd.Trim();
		if (text.StartsWith("\"", StringComparison.Ordinal))
		{
			int num = text.IndexOf('"', 1);
			if (num > 0)
			{
				exe = text.Substring(1, num - 1);
				args = text.Substring(num + 1).Trim();
				return;
			}
		}
		int num2 = -1;
		int num3 = -1;
		int startIndex = 0;
		while ((startIndex = text.IndexOf(".exe", startIndex, StringComparison.OrdinalIgnoreCase)) >= 0)
		{
			int num4 = startIndex + 4;
			if (num4 == text.Length || char.IsWhiteSpace(text[num4]))
			{
				if (num2 < 0)
				{
					num2 = num4;
				}
				try
				{
					if (File.Exists(Environment.ExpandEnvironmentVariables(text.Substring(0, num4))))
					{
						num3 = num4;
					}
				}
				catch
				{
				}
			}
			startIndex = num4;
		}
		int num5 = ((num3 > 0) ? num3 : num2);
		if (num5 > 0)
		{
			exe = Environment.ExpandEnvironmentVariables(text.Substring(0, num5));
			args = text.Substring(num5).Trim();
			return;
		}
		int num6 = text.IndexOf(' ');
		if (num6 > 0)
		{
			exe = text.Substring(0, num6);
			args = text.Substring(num6 + 1).Trim();
		}
		else
		{
			exe = text;
		}
	}
}
