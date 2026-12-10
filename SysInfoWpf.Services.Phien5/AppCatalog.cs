using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal static class AppCatalog
{
	public static readonly IReadOnlyList<CatalogApp> Apps = new CatalogApp[79]
	{
		A("Trình duyệt", "Browsers", "Google Chrome", "Google.Chrome", "https://www.google.com/chrome/"),
		A("Trình duyệt", "Browsers", "Mozilla Firefox", "Mozilla.Firefox", "https://www.mozilla.org/firefox/"),
		A("Trình duyệt", "Browsers", "Microsoft Edge", "Microsoft.Edge", "https://www.microsoft.com/edge"),
		A("Trình duyệt", "Browsers", "Cốc Cốc", "CocCoc.CocCoc", "https://coccoc.com/"),
		A("Trình duyệt", "Browsers", "Brave", "Brave.Brave", "https://brave.com/"),
		A("Trình duyệt", "Browsers", "Opera", "Opera.Opera", "https://www.opera.com/"),
		A("Nén / giải nén", "Archivers", "7-Zip", "7zip.7zip", "https://www.7-zip.org/"),
		A("Nén / giải nén", "Archivers", "WinRAR", "RARLab.WinRAR", "https://www.win-rar.com/"),
		A("Nén / giải nén", "Archivers", "Bandizip", "Bandisoft.Bandizip", "https://www.bandisoft.com/bandizip/"),
		A("Liên lạc", "Communication", "Zalo", "VNGCorp.Zalo", "https://zalo.me/"),
		A("Liên lạc", "Communication", "Telegram Desktop", "Telegram.TelegramDesktop", "https://desktop.telegram.org/"),
		A("Liên lạc", "Communication", "Zoom Workplace", "Zoom.Zoom", "https://zoom.us/"),
		A("Liên lạc", "Communication", "Discord", "Discord.Discord", "https://discord.com/"),
		A("Liên lạc", "Communication", "Microsoft Teams", "Microsoft.Teams", "https://www.microsoft.com/microsoft-teams/download-app"),
		A("Liên lạc", "Communication", "Mozilla Thunderbird", "Mozilla.Thunderbird", "https://www.thunderbird.net/"),
		A("Liên lạc", "Communication", "Slack", "SlackTechnologies.Slack", "https://slack.com/"),
		A("Điều khiển từ xa", "Remote access", "UltraViewer", "DucFabulous.UltraViewer", "https://ultraviewer.net/"),
		A("Điều khiển từ xa", "Remote access", "TeamViewer", "TeamViewer.TeamViewer", "https://www.teamviewer.com/"),
		A("Điều khiển từ xa", "Remote access", "AnyDesk", "AnyDesk.AnyDesk", "https://anydesk.com/"),
		A("Văn phòng / PDF", "Office / PDF", "LibreOffice", "TheDocumentFoundation.LibreOffice", "https://www.libreoffice.org/"),
		A("Văn phòng / PDF", "Office / PDF", "Adobe Acrobat Reader (64-bit)", "Adobe.Acrobat.Reader.64-bit", "https://www.adobe.com/acrobat/pdf-reader.html"),
		A("Văn phòng / PDF", "Office / PDF", "Foxit PDF Reader", "Foxit.FoxitReader", "https://www.foxit.com/pdf-reader/"),
		A("Văn phòng / PDF", "Office / PDF", "SumatraPDF", "SumatraPDF.SumatraPDF", "https://www.sumatrapdfreader.org/"),
		A("Văn phòng / PDF", "Office / PDF", "Notepad++", "Notepad++.Notepad++", "https://notepad-plus-plus.org/"),
		A("Đa phương tiện", "Media", "VLC media player", "VideoLAN.VLC", "https://www.videolan.org/vlc/"),
		A("Đa phương tiện", "Media", "PotPlayer", "Daum.PotPlayer", "https://potplayer.tv/"),
		A("Đa phương tiện", "Media", "K-Lite Codec Pack Standard", "CodecGuide.K-LiteCodecPack.Standard", "https://codecguide.com/download_kl.htm"),
		A("Đa phương tiện", "Media", "HandBrake", "HandBrake.HandBrake", "https://handbrake.fr/"),
		A("Đa phương tiện", "Media", "Spotify", "Spotify.Spotify", "https://www.spotify.com/"),
		A("Đa phương tiện", "Media", "OBS Studio", "OBSProject.OBSStudio", "https://obsproject.com/"),
		A("Đa phương tiện", "Media", "Audacity", "Audacity.Audacity", "https://www.audacityteam.org/"),
		A("Đa phương tiện", "Media", "GIMP", "GIMP.GIMP.3", "https://www.gimp.org/"),
		A("Đa phương tiện", "Media", "Krita", "KDE.Krita", "https://krita.org/"),
		A("Đa phương tiện", "Media", "ShareX", "ShareX.ShareX", "https://getsharex.com/"),
		A("Kiểm tra phần cứng", "Hardware tools", "CPU-Z", "CPUID.CPU-Z", "https://www.cpuid.com/softwares/cpu-z.html"),
		A("Kiểm tra phần cứng", "Hardware tools", "GPU-Z", "TechPowerUp.GPU-Z", "https://www.techpowerup.com/gpuz/"),
		A("Kiểm tra phần cứng", "Hardware tools", "CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "https://crystalmark.info/en/software/crystaldiskinfo/"),
		A("Kiểm tra phần cứng", "Hardware tools", "CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "https://crystalmark.info/en/software/crystaldiskmark/"),
		A("Kiểm tra phần cứng", "Hardware tools", "Rufus", "Rufus.Rufus", "https://rufus.ie/"),
		A("Bộ gõ", "Input Methods", "UniKey", "UniKey.UniKey", "https://www.unikey.org/"),
		A("Bộ gõ", "Input Methods", "EVKey", "lamquangminh.EVKey", "https://github.com/lamquangminh/EVKey"),
		A("Bộ gõ", "Input Methods", "Sogou Pinyin (搜狗输入法)", "Sogou.SogouInput", "https://pinyin.sogou.com/"),
		A("Bộ gõ", "Input Methods", "QQ Pinyin (QQ拼音输入法)", "Tencent.QQPinyin", "https://qq.pinyin.cn/"),
		A("Bộ gõ", "Input Methods", "Weasel – RIME (小狼毫)", "Rime.Weasel", "https://rime.im/"),
		A("Bộ gõ", "Input Methods", "Google Japanese Input (Google 日本語入力)", "Google.JapaneseIME", "https://www.google.co.jp/ime/"),
		A("Bộ gõ", "Input Methods", "OpenKey", "Tuyenvm.OpenKey", "https://github.com/tuyenvm/OpenKey"),
		A("Bộ gõ", "Input Methods", "Baidu Pinyin (百度输入法)", "Baidu.BaiduPinyin", "https://shurufa.baidu.com/"),
		A("Bộ gõ", "Input Methods", "iFlytek Input (讯飞输入法)", "iFlytek.iFlyIME", "https://srf.xunfei.cn/"),
		A("Bộ gõ", "Input Methods", "Palm Input (手心输入法)", "360.PalmInput", "https://www.xinshuru.com/"),
		A("Bộ gõ", "Input Methods", "Doubao Input (豆包输入法)", "ByteDance.DoubaoInputMethod", "https://shurufa.doubao.com/pc"),
		A("Bộ gõ", "Input Methods", "Sogou Wubi (搜狗五笔输入法)", "Sogou.SogouWBInput", "https://wubi.sogou.com/"),
		A("Bộ gõ", "Input Methods", "QQ Wubi (QQ五笔输入法)", "Tencent.QQWubi", "https://qq.pinyin.cn/wubi/"),
		A("Bộ gõ", "Input Methods", "CorvusSKK", "nathancorvussolis.corvusskk", "https://github.com/nathancorvussolis/corvusskk"),
		A("Bộ gõ", "Input Methods", "Avro Keyboard (Bangla)", "OmicronLab.Avro", "https://www.omicronlab.com/avro-keyboard.html"),
		A("Bộ gõ", "Input Methods", "Beeftext", "Beeftext.Beeftext", "https://beeftext.org/"),
		A("Tiện ích", "Utilities", "PowerToys", "Microsoft.PowerToys", "https://learn.microsoft.com/windows/powertoys/"),
		A("Tiện ích", "Utilities", "WinDirStat", "WinDirStat.WinDirStat", "https://windirstat.net/"),
		A("Tiện ích", "Utilities", "Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "https://learn.microsoft.com/sysinternals/downloads/process-explorer"),
		A("Tiện ích", "Utilities", "KeePassXC", "KeePassXCTeam.KeePassXC", "https://keepassxc.org/"),
		A("Tiện ích", "Utilities", "Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "https://www.revouninstaller.com/"),
		A("Tiện ích", "Utilities", "Everything", "voidtools.Everything", "https://www.voidtools.com/"),
		A("Tiện ích", "Utilities", "Windows Terminal", "Microsoft.WindowsTerminal", "https://learn.microsoft.com/windows/terminal/"),
		A("Trò chơi", "Games", "Steam", "Valve.Steam", "https://store.steampowered.com/"),
		A("Trò chơi", "Games", "Epic Games Launcher", "EpicGames.EpicGamesLauncher", "https://store.epicgames.com/"),
		A("Lập trình", "Development", "Visual Studio Code", "Microsoft.VisualStudioCode", "https://code.visualstudio.com/"),
		A("Lập trình", "Development", "Git", "Git.Git", "https://git-scm.com/"),
		A("Lập trình", "Development", "Python 3.12", "Python.Python.3.12", "https://www.python.org/"),
		A("Lập trình", "Development", "Node.js LTS", "OpenJS.NodeJS.LTS", "https://nodejs.org/"),
		A("Lập trình", "Development", "Python 3.14", "Python.Python.3.14", "https://www.python.org/"),
		A("Môi trường chạy", "Runtimes", ".NET Desktop Runtime 10", "Microsoft.DotNet.DesktopRuntime.10", "https://dotnet.microsoft.com/download/dotnet/10.0"),
		A("Môi trường chạy", "Runtimes", ".NET Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8", "https://dotnet.microsoft.com/download/dotnet/8.0"),
		A("Môi trường chạy", "Runtimes", ".NET Runtime 10", "Microsoft.DotNet.Runtime.10", "https://dotnet.microsoft.com/download/dotnet/10.0"),
		A("Môi trường chạy", "Runtimes", "ASP.NET Core Runtime 10", "Microsoft.DotNet.AspNetCore.10", "https://dotnet.microsoft.com/download/dotnet/10.0"),
		A("Môi trường chạy", "Runtimes", "Visual C++ Redistributable (x64)", "Microsoft.VCRedist.2015+.x64", "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"),
		A("Môi trường chạy", "Runtimes", "Visual C++ Redistributable (x86)", "Microsoft.VCRedist.2015+.x86", "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"),
		A("Môi trường chạy", "Runtimes", "Visual C++ Redistributable (ARM64)", "Microsoft.VCRedist.2015+.arm64", "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"),
		A("Môi trường chạy", "Runtimes", "DirectX End-User Runtime", "Microsoft.DirectX", "https://www.microsoft.com/download/details.aspx?id=35"),
		A("Môi trường chạy", "Runtimes", "Eclipse Temurin 21 JRE", "EclipseAdoptium.Temurin.21.JRE", "https://adoptium.net/temurin/releases/?version=21"),
		A("Môi trường chạy", "Runtimes", "Java Runtime Environment", "Oracle.JavaRuntimeEnvironment", "https://www.java.com/")
	};

	private static CatalogApp A(string vi, string en, string name, string id, string site = "")
	{
		return new CatalogApp
		{
			CategoryVi = vi,
			CategoryEn = en,
			Name = name,
			Id = id,
			Site = site
		};
	}

	public static IReadOnlyList<CatalogApp> FromSignedCatalog(SoftwareCatalog catalog, CpuArch arch, string clientVersion, int osBuild, ISoftwareInstaller directInstaller = null, bool hasWinget = true)
	{
		Dictionary<string, SoftwareCategory> categories = (from c in catalog.Categories
			group c by c.Slug).ToDictionary((IGrouping<string, SoftwareCategory> g) => g.Key, (IGrouping<string, SoftwareCategory> g) => g.First());
		Dictionary<string, CatalogApp> dictionary = new Dictionary<string, CatalogApp>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (SoftwarePackage p in catalog.Packages.OrderBy((SoftwarePackage softwarePackage) => categories.GetValueOrDefault(softwarePackage.Category)?.Order ?? int.MaxValue))
		{
			PackageAction action = p.Action;
			bool flag = ((action == PackageAction.Unknown || action == PackageAction.Blocked) ? true : false);
			if (flag || p.Module.Length > 0)
			{
				continue;
			}
			List<SoftwareVersion> source = p.Versions.Where((SoftwareVersion v) => v.Type == InstallerType.Winget && (p.WingetId.Length == 0 || string.Equals(v.WingetId, p.WingetId, StringComparison.OrdinalIgnoreCase))).ToList();
			SoftwareVersion softwareVersion = ((SoftwareCenterPlanner.IsAutoAction(p.Action) && osBuild >= p.MinOsBuild) ? source.Where((SoftwareVersion v) =>
			{
				bool flag2 = v.Invalid.Length == 0;
				if (flag2)
				{
					SourceStatus status = v.Status;
					bool flag3 = (uint)(status - 1) <= 1u;
					flag2 = flag3;
				}
				return flag2 && SoftwareCenterPlanner.ArchRank(v.Arch, arch) >= 0 && (IsPinnedVersion(v.Version) || StoreInstall.IsLatest(v.Version)) && (v.MinClientVersion.Length == 0 || SoftwareCenterPlanner.CompareVersion(clientVersion, v.MinClientVersion) >= 0);
			}).OrderByDescending((SoftwareVersion v) => v.Version, Comparer<string>.Create(SoftwareCenterPlanner.CompareVersion)).ThenBy((SoftwareVersion v) => SoftwareCenterPlanner.ArchRank(v.Arch, arch))
				.FirstOrDefault() : null);
			if (softwareVersion == null)
			{
				softwareVersion = ((SoftwareCenterPlanner.IsAutoAction(p.Action) && osBuild >= p.MinOsBuild) ? p.Versions.FirstOrDefault((SoftwareVersion v) => v.Type == InstallerType.MsStore && v.Invalid.Length == 0 && v.Status != SourceStatus.Broken && SoftwareCenterPlanner.ArchRank(v.Arch, arch) >= 0 && (v.MinClientVersion.Length == 0 || SoftwareCenterPlanner.CompareVersion(clientVersion, v.MinClientVersion) >= 0)) : null);
			}
			SoftwareVersion softwareVersion2 = null;
			if (directInstaller != null && SoftwareCenterPlanner.IsAutoAction(p.Action) && osBuild >= p.MinOsBuild)
			{
				SoftwareVersion softwareVersion3 = p.Versions.Where((SoftwareVersion v) =>
				{
					InstallerType type = v.Type;
					bool flag2 = ((type == InstallerType.Winget || type == InstallerType.MsStore) ? true : false);
					return !flag2 && v.Invalid.Length == 0 && SoftwareCenterPlanner.ArchRank(v.Arch, arch) >= 0;
				}).OrderByDescending((SoftwareVersion v) => v.Version, Comparer<string>.Create(SoftwareCenterPlanner.CompareVersion)).ThenBy((SoftwareVersion v) => SoftwareCenterPlanner.ArchRank(v.Arch, arch))
					.FirstOrDefault();
				if (softwareVersion3 != null && SoftwareCenterPlanner.HasLiveSource(softwareVersion3) && (softwareVersion3.MinClientVersion.Length == 0 || SoftwareCenterPlanner.CompareVersion(clientVersion, softwareVersion3.MinClientVersion) >= 0))
				{
					try
					{
						if (directInstaller.CanInstall(p, softwareVersion3) == SoftwareInstallError.None)
						{
							softwareVersion2 = softwareVersion3;
						}
					}
					catch (Exception)
					{
					}
				}
			}
			SoftwareVersion softwareVersion4 = (((softwareVersion2 != null) & hasWinget) ? softwareVersion : null);
			if (softwareVersion2 != null)
			{
				softwareVersion = null;
			}
			else if (!hasWinget && softwareVersion != null && directInstaller != null && p.Versions.Any((SoftwareVersion v) =>
			{
				InstallerType type = v.Type;
				bool flag2 = ((type == InstallerType.Winget || type == InstallerType.MsStore) ? true : false);
				return !flag2;
			}))
			{
				softwareVersion = null;
			}
			InstallBlocker blocker = InstallBlocker.None;
			string arches = "";
			if (softwareVersion == null && softwareVersion2 == null && SoftwareCenterPlanner.IsAutoAction(p.Action))
			{
				List<SoftwareVersion> list = p.Versions.Where((SoftwareVersion v) => v.Invalid.Length == 0).ToList();
				if (p.MinOsBuild > 0 && osBuild > 0 && osBuild < p.MinOsBuild)
				{
					blocker = InstallBlocker.OsTooOld;
				}
				else if (list.Count > 0 && list.All((SoftwareVersion v) => v.Arch != CpuArch.Unknown && SoftwareCenterPlanner.ArchRank(v.Arch, arch) < 0))
				{
					blocker = InstallBlocker.WrongArch;
					arches = string.Join(", ", list.Select((SoftwareVersion v) => ArchName(v.Arch)).Distinct());
				}
				else if (list.Count > 0 && list.All((SoftwareVersion v) => v.MinClientVersion.Length > 0 && SoftwareCenterPlanner.CompareVersion(clientVersion, v.MinClientVersion) < 0))
				{
					blocker = InstallBlocker.ClientTooOld;
				}
			}
			string text = softwareVersion?.WingetId ?? ((p.WingetId.Length > 0) ? p.WingetId : (source.FirstOrDefault((SoftwareVersion v) => v.Invalid.Length == 0)?.WingetId ?? ""));
			SoftwareCategory valueOrDefault = categories.GetValueOrDefault(p.Category);
			CatalogApp catalogApp = new CatalogApp
			{
				Id = text,
				Name = p.NameEn,
				NameVi = p.NameVi,
				Site = p.OfficialUrl,
				IconUrl = p.IconUrl,
				CategoryKey = p.Category,
				CategoryVi = (valueOrDefault?.NameVi ?? ""),
				CategoryEn = (valueOrDefault?.NameEn ?? ""),
				Revision = catalog.Revision,
				ExpiresAt = catalog.ExpiresAt,
				ApprovedVersion = ((softwareVersion ?? softwareVersion2)?.Version ?? ""),
				ApprovedArchitecture = ((softwareVersion ?? softwareVersion2)?.ArchRaw ?? ""),
				ApprovedScope = (softwareVersion?.Scope ?? ""),
				Interactive = ((softwareVersion2 != null) ? (!DirectRunsSilent(softwareVersion2)) : (p.Action == PackageAction.ApprovedInteractiveInstall)),
				Detection = (softwareVersion ?? softwareVersion2 ?? p.Versions.FirstOrDefault((SoftwareVersion v) => v.Invalid.Length == 0 && (!v.Detect.IsEmpty || v.Detection.Count > 0))),
				DirectPackage = ((softwareVersion2 != null) ? p : null),
				DirectVersion = softwareVersion2,
				ApprovedWinget = softwareVersion,
				ApprovedWingetPackage = ((softwareVersion != null) ? p : null),
				Blocker = blocker,
				MinOsBuild = p.MinOsBuild,
				Arches = arches,
				Featured = p.Featured,
				PostInstall = p.PostInstall,
				HwVendor = p.HwVendor
			};
			if (softwareVersion4 != null)
			{
				string wingetId = softwareVersion4.WingetId;
				if (wingetId != null && wingetId.Length > 0 && (text.Length == 0 || string.Equals(softwareVersion4.WingetId, text, StringComparison.OrdinalIgnoreCase)))
				{
					catalogApp = catalogApp with
					{
						NextVersion = catalogApp with
						{
							Id = softwareVersion4.WingetId,
							ApprovedVersion = softwareVersion4.Version,
							ApprovedArchitecture = softwareVersion4.ArchRaw,
							ApprovedScope = (softwareVersion4.Scope ?? ""),
							Interactive = (p.Action == PackageAction.ApprovedInteractiveInstall),
							Detection = softwareVersion4,
							DirectPackage = null,
							DirectVersion = null,
							ApprovedWinget = softwareVersion4,
							ApprovedWingetPackage = p
						}
					};
				}
			}
			string key = ((text.Length == 0) ? (":" + p.Slug) : text);
			if (!dictionary.TryGetValue(key, out var value))
			{
				dictionary[key] = catalogApp;
				dictionary2[key] = p.Slug;
			}
			else if (HubRound4Logic.PreferDuplicate(catalogApp.ApprovedVersion.Length > 0, p.Slug, value.ApprovedVersion.Length > 0, dictionary2[key]))
			{
				dictionary[key] = catalogApp;
				dictionary2[key] = p.Slug;
			}
		}
		return dictionary.Values.ToList();
	}

	public static bool DirectRunsSilent(SoftwareVersion v)
	{
		bool flag = v.UsesSilentArgs;
		if (!flag)
		{
			bool flag2 = !v.NeedsUserClick;
			if (flag2)
			{
				InstallerType type = v.Type;
				bool flag3 = ((type == InstallerType.Msi || type == InstallerType.ZipPortable) ? true : false);
				bool flag4 = flag3;
				if (!flag4)
				{
					InstallerType type2 = v.Type;
					bool flag5 = ((type2 == InstallerType.ExeInteractive || type2 == InstallerType.WebInstaller) ? true : false);
					bool flag6 = flag5;
					if (flag6)
					{
						bool flag7;
						switch (v.Kind)
						{
						case InstallerKind.None:
						case InstallerKind.Inno:
						case InstallerKind.Nsis:
						case InstallerKind.InstallShieldBasicMsi:
						case InstallerKind.Burn:
						case InstallerKind.Squirrel:
						case InstallerKind.Dup:
							flag7 = true;
							break;
						default:
							flag7 = false;
							break;
						}
						flag6 = flag7;
					}
					flag4 = flag6;
				}
				flag2 = flag4;
			}
			flag = flag2;
		}
		return flag;
	}

	public static string ArchName(CpuArch a)
	{
		return a switch
		{
			CpuArch.X64 => "x64", 
			CpuArch.X86 => "x86", 
			CpuArch.Arm64 => "ARM64", 
			CpuArch.Neutral => "neutral", 
			_ => "?", 
		};
	}

	internal static bool IsPinnedVersion(string version)
	{
		if (version != null)
		{
			return Regex.IsMatch(version, "\\A[0-9][A-Za-z0-9._+-]{0,127}\\z", RegexOptions.CultureInvariant);
		}
		return false;
	}

	public static Dictionary<string, WingetRow> IndexInstalled(IEnumerable<WingetRow> installed)
	{
		Dictionary<string, WingetRow> dictionary = new Dictionary<string, WingetRow>(StringComparer.OrdinalIgnoreCase);
		foreach (WingetRow item in installed ?? Enumerable.Empty<WingetRow>())
		{
			if (item.IdUsable && !dictionary.ContainsKey(item.Id))
			{
				dictionary[item.Id] = item;
			}
		}
		return dictionary;
	}
}
