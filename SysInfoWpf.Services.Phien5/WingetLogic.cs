using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.History;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal static class WingetLogic
{
	public delegate bool RegisterFn(string family, int timeoutMs, out string error);

	public const string BootstrapVersion = "1.29.380";

	private const string ReleaseBase = "https://github.com/microsoft/winget-cli/releases/download/v1.29.380/";

	public const string BootstrapBundleUrl = "https://github.com/microsoft/winget-cli/releases/download/v1.29.380/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle";

	public const string BootstrapBundleSha256 = "65dea9c01ce08ee7b763366b27c0e651f97db857c11ca9b9c301826c10092f2e";

	public const string BootstrapDepsUrl = "https://github.com/microsoft/winget-cli/releases/download/v1.29.380/DesktopAppInstaller_Dependencies.zip";

	public const string BootstrapDepsSha256 = "ba875afe9d190f61218985ac0292a99d1db710bf93e13c68944ca9d89f0d82d1";

	public const int BootstrapMinBuild = 17763;

	public const int ErrNoPackageFound = -1978335212;

	public const int ErrUpdateNotApplicable = -1978335189;

	public const int ErrRebootRequired = -1978334967;

	public const string AppInstallerStoreUri = "ms-windows-store://pdp/?ProductId=9NBLGGH4NNS1";

	private static readonly Regex Ansi = new Regex("\\x1B\\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled);

	private static readonly string[] Common = new string[1] { "--disable-interactivity" };

	public const string AppInstallerFamily = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";

	public const int ErrNoManifestFound = -1978335210;

	public static string BootstrapArch(Architecture os, int build)
	{
		if (build < 17763)
		{
			return null;
		}
		return os switch
		{
			Architecture.X64 => "x64", 
			Architecture.X86 => "x86", 
			Architecture.Arm64 => "arm64", 
			_ => null, 
		};
	}

	public static List<string> BootstrapDependencyEntries(IEnumerable<string> zipEntries, string arch)
	{
		string prefix = arch + "/";
		return (from e in zipEntries ?? Enumerable.Empty<string>()
			select (e ?? "").Replace('\\', '/') into e
			where e.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && e.EndsWith(".appx", StringComparison.OrdinalIgnoreCase) && e.IndexOf('/', prefix.Length) < 0 && !e.Contains("..")
			select e).ToList();
	}

	public static bool ShaMatches(string actualHex, string pinnedHex)
	{
		if (!string.IsNullOrEmpty(actualHex) && pinnedHex != null && pinnedHex.Length == 64)
		{
			return string.Equals(actualHex, pinnedHex, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static int CharWidth(int cp)
	{
		if (cp == 0)
		{
			return 0;
		}
		if ((cp >= 768 && cp <= 879) || (cp >= 6832 && cp <= 6911) || (cp >= 7616 && cp <= 7679) || (cp >= 8400 && cp <= 8447) || (cp >= 65056 && cp <= 65071) || (cp >= 8203 && cp <= 8207))
		{
			return 0;
		}
		if ((cp >= 4352 && cp <= 4447) || (cp >= 11904 && cp <= 12350) || (cp >= 12353 && cp <= 13311) || (cp >= 13312 && cp <= 19903) || (cp >= 19968 && cp <= 40959) || (cp >= 40960 && cp <= 42191) || (cp >= 44032 && cp <= 55203) || (cp >= 63744 && cp <= 64255) || (cp >= 65072 && cp <= 65103) || (cp >= 65280 && cp <= 65376) || (cp >= 65504 && cp <= 65510) || (cp >= 127744 && cp <= 129791) || (cp >= 131072 && cp <= 262141))
		{
			return 2;
		}
		return 1;
	}

	private static List<string> Cells(string line)
	{
		List<string> list = new List<string>();
		int num = 0;
		while (num < line.Length)
		{
			int cp = CodePoint(line, num, out var len);
			string text = line.Substring(num, len);
			num += len;
			int num2 = CharWidth(cp);
			if (num2 == 0)
			{
				if (list.Count > 0)
				{
					list[list.Count - 1] += text;
				}
				else
				{
					list.Add(text);
				}
				continue;
			}
			list.Add(text);
			if (num2 == 2)
			{
				list.Add("");
			}
		}
		return list;
	}

	private static int CodePoint(string s, int i, out int len)
	{
		if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
		{
			len = 2;
			return char.ConvertToUtf32(s[i], s[i + 1]);
		}
		len = 1;
		return s[i];
	}

	private static string Slice(List<string> cells, int start, int end)
	{
		if (start >= cells.Count)
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = start; i < Math.Min(end, cells.Count); i++)
		{
			stringBuilder.Append(cells[i]);
		}
		return stringBuilder.ToString().Trim();
	}

	private static bool IsBlank(List<string> cells, int col)
	{
		if (col < cells.Count)
		{
			return string.IsNullOrWhiteSpace(cells[col]);
		}
		return true;
	}

	public static List<string> CleanLines(string output)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrEmpty(output))
		{
			return list;
		}
		string[] array = output.Replace("\r\n", "\n").Split('\n');
		foreach (string input in array)
		{
			string text = Ansi.Replace(input, "");
			int num = text.LastIndexOf('\r');
			if (num >= 0)
			{
				text = text.Substring(num + 1);
			}
			list.Add(text.Replace("\b", "").TrimEnd());
		}
		return list;
	}

	private static bool IsDashLine(string s)
	{
		string text = s.Trim();
		if (text.Length >= 10)
		{
			return text.All((char c) => c == '-' || c == '─');
		}
		return false;
	}

	public static List<WingetRow> ParseTable(string output, WingetTableKind kind)
	{
		List<WingetRow> list = new List<WingetRow>();
		List<string> list2 = CleanLines(output);
		int num = list2.FindIndex(IsDashLine);
		if (num < 1)
		{
			return list;
		}
		List<string> header = Cells(list2[num - 1]);
		List<List<string>> list3 = new List<List<string>>();
		for (int i = num + 1; i < list2.Count && !string.IsNullOrWhiteSpace(list2[i]) && !IsDashLine(list2[i]); i++)
		{
			list3.Add(Cells(list2[i]));
		}
		List<int> starts = new List<int>();
		int c;
		for (c = 0; c < header.Count; c++)
		{
			if (!IsBlank(header, c) && (c <= 0 || IsBlank(header, c - 1)) && (c == 0 || list3.All((List<string> cells) => IsBlank(cells, c - 1))))
			{
				starts.Add(c);
			}
		}
		if (starts.Count < 3)
		{
			return list;
		}
		string[] names = starts.Select((int s, int num3) => Slice(header, s, (num3 + 1 < starts.Count) ? starts[num3 + 1] : int.MaxValue).ToLowerInvariant()).ToArray();
		int n = starts.Count;
		int num2 = ((n >= 4) ? (n - 1) : (-1));
		int k = ((n >= 5) ? 3 : (-1));
		if (byName("source") >= 0)
		{
			num2 = byName("source");
		}
		if (byName("available") >= 0)
		{
			k = byName("available");
		}
		else if (byName("match") >= 0)
		{
			k = byName("match");
		}
		else if (n == 4 && num2 == 3)
		{
			k = -1;
		}
		foreach (List<string> item in list3)
		{
			List<string> r = item;
			WingetRow wingetRow = new WingetRow
			{
				Name = Col(0),
				Id = Col(1),
				Version = Col(2),
				Source = Col(num2)
			};
			string text = Col(k);
			if (kind == WingetTableKind.Search)
			{
				wingetRow.Match = text;
			}
			else
			{
				wingetRow.Available = text;
			}
			if (wingetRow.Id.Length == 0)
			{
				break;
			}
			wingetRow.Truncated = new string[5] { wingetRow.Name, wingetRow.Id, wingetRow.Version, text, wingetRow.Source }.Any((string x) => x.EndsWith("…", StringComparison.Ordinal));
			list.Add(wingetRow);
			string Col(int num3)
			{
				if (num3 >= 0 && num3 < n)
				{
					return Slice(r, starts[num3], (num3 + 1 < n) ? starts[num3 + 1] : int.MaxValue);
				}
				return "";
			}
		}
		return list;
		int byName(string en)
		{
			return Array.FindIndex(names, (string x) => x == en);
		}
	}

	public static WingetShowInfo ParseShow(string output)
	{
		WingetShowInfo wingetShowInfo = new WingetShowInfo();
		bool flag = false;
		foreach (string item in CleanLines(output))
		{
			if (item.StartsWith("Found ", StringComparison.Ordinal) && wingetShowInfo.Name.Length == 0)
			{
				string text = item.Substring(6);
				int num = text.LastIndexOf(" [", StringComparison.Ordinal);
				wingetShowInfo.Name = ((num > 0) ? text.Substring(0, num) : text).Trim();
				continue;
			}
			bool flag2 = item.StartsWith(" ", StringComparison.Ordinal);
			if (flag & flag2)
			{
				if (item.Trim().Length > 0)
				{
					wingetShowInfo.Agreements.Add(item.Trim());
				}
				continue;
			}
			flag = false;
			if (flag2)
			{
				continue;
			}
			int num2 = item.IndexOf(':');
			if (num2 > 0)
			{
				string text2 = item.Substring(0, num2).Trim();
				string text3 = item.Substring(num2 + 1).Trim();
				switch (text2)
				{
				case "Publisher":
					wingetShowInfo.Publisher = text3;
					break;
				case "License":
					wingetShowInfo.License = text3;
					break;
				case "License Url":
					wingetShowInfo.LicenseUrl = text3;
					break;
				case "Privacy Url":
					wingetShowInfo.PrivacyUrl = text3;
					break;
				case "Agreements":
					flag = true;
					break;
				}
			}
		}
		return wingetShowInfo;
	}

	public static string[] SearchArgs(string query)
	{
		return new string[5]
		{
			"search",
			"--query",
			query ?? "",
			"--source",
			"winget"
		}.Concat(Common).ToArray();
	}

	public static string[] ListArgs()
	{
		return new string[1] { "list" }.Concat(Common).ToArray();
	}

	public static string[] ListOneArgs(string id)
	{
		return new string[4] { "list", "--id", id, "--exact" }.Concat(Common).ToArray();
	}

	public static string[] UpgradeListArgs()
	{
		return new string[1] { "upgrade" }.Concat(Common).ToArray();
	}

	public static string[] ShowArgs(string id, string version = "")
	{
		return new string[6] { "show", "--id", id, "--exact", "--source", "winget" }.Concat((!AppCatalog.IsPinnedVersion(version)) ? Array.Empty<string>() : new string[2] { "--version", version }).Concat(Common).ToArray();
	}

	public static bool IsSafeId(string id)
	{
		if (!string.IsNullOrWhiteSpace(id) && !id.EndsWith("…", StringComparison.Ordinal) && !id.StartsWith("-", StringComparison.Ordinal) && id.IndexOfAny(new char[3] { '\r', '\n', '"' }) < 0)
		{
			return id.Length <= 260;
		}
		return false;
	}

	public static string[] ActionArgs(WingetAction action, string id, bool fromWingetSource, bool userAcceptedAgreements)
	{
		if (!IsSafeId(id))
		{
			throw new ArgumentException("bad id", "id");
		}
		List<string> list = new List<string>
		{
			action switch
			{
				WingetAction.Uninstall => "uninstall", 
				WingetAction.Install => "install", 
				_ => "upgrade", 
			},
			"--id",
			id,
			"--exact"
		};
		if (fromWingetSource && action != WingetAction.Uninstall)
		{
			list.Add("--source");
			list.Add("winget");
		}
		if (userAcceptedAgreements && action != WingetAction.Uninstall)
		{
			list.Add("--accept-package-agreements");
		}
		list.AddRange(Common);
		return list.ToArray();
	}

	public static bool VerifyAfter(WingetAction action, string id, IEnumerable<WingetRow> listAfter)
	{
		WingetRow wingetRow = (listAfter ?? Enumerable.Empty<WingetRow>()).FirstOrDefault((WingetRow r) => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
		return action switch
		{
			WingetAction.Install => wingetRow != null, 
			WingetAction.Uninstall => wingetRow == null, 
			_ => wingetRow != null && wingetRow.Available.Length == 0, 
		};
	}

	public static bool SameId(string listed, string id)
	{
		listed = (listed ?? "").Trim();
		id = id ?? "";
		if (string.Equals(listed, id, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string text = listed.TrimEnd(new char[2] { '…', '.' });
		if (text.Length >= 6 && text.Length < listed.Length)
		{
			return id.StartsWith(text, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool? VersionState(string installed, string approved)
	{
		approved = (approved ?? "").Trim();
		if (approved.Length == 0)
		{
			return true;
		}
		installed = (installed ?? "").Trim();
		if (installed.Length == 0 || !char.IsDigit(installed[0]) || installed.Contains('…'))
		{
			return null;
		}
		if (string.Equals(installed, approved, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		int? num = SoftwareDetectLogic.CompareVersions(installed, approved);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			return valueOrDefault >= 0;
		}
		return null;
	}

	public static WingetVerify VerifyInstalled(string id, string approvedVersion, IEnumerable<WingetRow> listAfter)
	{
		List<WingetRow> list = (listAfter ?? Enumerable.Empty<WingetRow>()).Where((WingetRow r) => r != null && SameId(r.Id, id)).ToList();
		if (list.Count == 0)
		{
			return WingetVerify.NotFound;
		}
		List<bool?> list2 = list.Select((WingetRow r) => VersionState(r.Version, approvedVersion)).ToList();
		if (!list2.Contains(true))
		{
			if (!list2.Contains(false))
			{
				return WingetVerify.Unverified;
			}
			return WingetVerify.Outdated;
		}
		return WingetVerify.Verified;
	}

	public static string MissingAppRuntime(string registerOutput)
	{
		if (string.IsNullOrEmpty(registerOutput))
		{
			return null;
		}
		Match match = Regex.Match(registerOutput, "Microsoft\\.WindowsAppRuntime\\.(\\d{1,2}\\.\\d{1,2})\\b", RegexOptions.CultureInvariant);
		if (!match.Success || registerOutput.IndexOf("framework", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return null;
		}
		return match.Groups[1].Value;
	}

	public static bool RegisterAppInstaller(RegisterFn register, Func<string, bool> installRuntime)
	{
		if (register("Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", 90000, out var error))
		{
			return true;
		}
		string text = MissingAppRuntime(error);
		if (text == null || !installRuntime(text))
		{
			return false;
		}
		string error2;
		return register("Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", 90000, out error2);
	}

	public static string AppRuntimeInstallerUrl(string version, bool arm64)
	{
		return $"https://aka.ms/windowsappsdk/{version}/latest/windowsappruntimeinstall-{(arm64 ? "arm64" : "x64")}.exe";
	}

	public static bool IsWingetVersion(ProcResult r)
	{
		if (r != null && r.Started && !r.TimedOut && r.ExitCode == 0)
		{
			return Regex.IsMatch(r.Out ?? "", "^\\s*v?\\d+\\.\\d+", RegexOptions.Multiline);
		}
		return false;
	}

	public static string DescribeExit(WingetAction action, ProcResult r)
	{
		if (r == null || !r.Started)
		{
			return L("Không chạy được winget.", "Could not run winget.");
		}
		if (r.TimedOut)
		{
			return L("winget chạy quá lâu, đã dừng chờ.", "winget took too long; stopped waiting.");
		}
		if (HubListLogic.IsCancelExit(r.ExitCode))
		{
			return L("Đã dừng theo yêu cầu", "Stopped on request");
		}
		string text = action switch
		{
			WingetAction.Uninstall => L("Gỡ", "Uninstall"), 
			WingetAction.Install => L("Cài", "Install"), 
			_ => L("Nâng cấp", "Upgrade"), 
		};
		string text2 = DownloadNetError.WingetDnsHost(r.ExitCode, r.Out + "\n" + r.Err);
		if (text2 != null)
		{
			var (vi, en) = DownloadNetError.Message(text2);
			return L(vi, en);
		}
		switch (r.ExitCode)
		{
		case 0:
			return action switch
			{
				WingetAction.Uninstall => L("Gỡ xong.", "Uninstalled."), 
				WingetAction.Install => L("Cài xong.", "Installed."), 
				_ => L("Nâng cấp xong.", "Upgraded."), 
			};
		case -1978335212:
			if (action != WingetAction.Upgrade)
			{
				return L("Không tìm thấy gói này trên winget.", "This package was not found on winget.");
			}
			return L("winget không nhận ra bản đang cài của phần mềm này nên chưa cập nhật được. Thử lại, hoặc chọn Cài lại.", "winget could not match the installed copy of this app, so it was not updated. Try again, or choose Reinstall.");
		case -1978335210:
			return L("Kho winget không còn phiên bản này của gói.", "This version of the package is no longer on winget.");
		case -1978335189:
			return L("Không có bản nâng cấp phù hợp.", "No applicable upgrade.");
		case -1978334967:
			return L("Đã chạy xong, cần khởi động lại máy để hoàn tất.", "Done; restart the PC to finish.");
		case -1978335224:
			return L("Tải trình cài không được. Thử lại sau.", "Downloading the installer failed. Try again later.");
		case -2147012889:
			return L("Không tải được trình cài: máy không tìm thấy máy chủ tải của hãng (lỗi DNS / mạng). Kiểm tra mạng hoặc đổi DNS rồi thử lại.", "Could not download the installer: this PC cannot find the publisher's download server (DNS / network error). Check the network or change DNS, then try again.");
		case -2147012867:
			return L("Không tải được trình cài: không kết nối được máy chủ tải của hãng. Kiểm tra mạng rồi thử lại.", "Could not download the installer: cannot connect to the publisher's download server. Check the network, then try again.");
		case -2147012894:
			return L("Không tải được trình cài: máy chủ tải của hãng phản hồi quá lâu. Thử lại sau.", "Could not download the installer: the publisher's download server timed out. Try again later.");
		case -2147012721:
			return L("Không tải được trình cài: lỗi kết nối bảo mật (thường do giờ máy sai). Kiểm tra ngày giờ rồi thử lại.", "Could not download the installer: secure connection error (often a wrong PC clock). Check the date and time, then try again.");
		case -2145844844:
			return L("Không tải được trình cài: hãng đã gỡ tệp này khỏi máy chủ (404). Báo CA05 để cập nhật danh mục.", "Could not download the installer: the publisher removed this file from its server (404). Report it to CA05 to update the catalog.");
		case -2145844845:
			return L("Không tải được trình cài: máy chủ của hãng từ chối tải (403). Thử lại sau hoặc tải từ trang hãng.", "Could not download the installer: the publisher's server refused the download (403). Try again later or download from the publisher's site.");
		case -1978335216:
			return L("Không có trình cài nào của gói này phù hợp với máy này.", "None of this package's installers are applicable to this PC.");
		case -1978335215:
			return L("Mã băm tệp trình cài không khớp danh mục, đã dừng để an toàn.", "The installer file's hash does not match the manifest; stopped for safety.");
		case -1978334975:
			return L("Phần mềm đang chạy. Thoát phần mềm rồi thử lại.", "The app is running. Exit it, then try again.");
		case -1978334959:
			return L("Phần mềm đang được một phần mềm khác sử dụng. Đóng phần mềm đó rồi thử lại.", "The app is in use by another app. Close it, then try again.");
		case -1978334974:
			return L("Đang có một lượt cài khác chạy. Thử lại sau.", "Another installation is already in progress. Try again later.");
		case -1978334973:
			return L("Có tệp đang được sử dụng. Thoát phần mềm liên quan rồi thử lại.", "One or more files are in use. Exit the related app, then try again.");
		case -1978334972:
		{
			(string, string) missingDependencyText = InstallExitTable.MissingDependencyText;
			return L(missingDependencyText.Item1, missingDependencyText.Item2);
		}
		case -1978334960:
			return L("Cài thành phần phụ thuộc của gói không được.", "Failed to install the package's dependencies.");
		case -1978334971:
			return L("Máy hết dung lượng trống. Giải phóng dung lượng rồi thử lại.", "There's no more space on this PC. Free up space, then try again.");
		case -1978334970:
			return L("Không đủ bộ nhớ để cài. Đóng bớt phần mềm rồi thử lại.", "Not enough memory to install. Close other apps, then try again.");
		case -1978334969:
			return L("Trình cài cần kết nối mạng. Kết nối mạng rồi thử lại.", "The installer needs an internet connection. Connect, then try again.");
		case -1978334968:
			return L("Trình cài của nhà phát hành báo lỗi trong lúc cài.", "The publisher's installer reported an error during installation.");
		case -1978334966:
			return L("Cài không được: cần khởi động lại máy rồi thử lại.", "Installation failed: restart the PC, then try again.");
		case -1978334965:
			return L("Máy sẽ khởi động lại để hoàn tất cài đặt.", "The PC will restart to finish installation.");
		case -1978334964:
			return L("Lượt cài đã bị hủy.", "The installation was cancelled.");
		case -1978334963:
			return L("Máy đã có một phiên bản khác của phần mềm này.", "Another version of this app is already installed.");
		case -1978334962:
			return L("Máy đang có bản mới hơn bản trong danh mục.", "A higher version of this app is already installed.");
		case -1978334961:
			return L("Chính sách của tổ chức trên máy này chặn cài đặt. Liên hệ quản trị viên.", "Organization policy on this PC blocks installation. Contact your admin.");
		case -1978334958:
			return L("Trình cài báo tham số không hợp lệ.", "The installer reported an invalid parameter.");
		case -1978334957:
			return L("Gói này không hỗ trợ hệ thống của máy này.", "This package is not supported by this system.");
		case -1978334956:
			return L("Trình cài không hỗ trợ nâng cấp bản đang có.", "The installer does not support upgrading the existing copy.");
		case -1978334955:
			return L("Trình cài báo lỗi riêng của nhà phát hành.", "The installer failed with a publisher-specific error.");
		default:
		{
			string text3 = "0x" + r.ExitCode.ToString("X8");
			return L(text + " lỗi (mã " + text3 + ").", text + " failed (code " + text3 + ").");
		}
		}
	}

	public static string Tail(string output, int maxLines = 4)
	{
		List<string> list = (from l in CleanLines(output)
			where l.Trim().Length > 0 && !Regex.IsMatch(l, "^[\\s\\-\\\\|/█▒]+$") && !l.Contains("█") && !l.Contains("▒")
			select l).ToList();
		return string.Join("\n", list.Skip(Math.Max(0, list.Count - maxLines)));
	}

	internal static string[] ApprovedArgs(WingetAction action, string id, string version, string arch, bool interactive, bool userAccepted = false, bool force = false, string locale = "", string scope = "")
	{
		bool flag = StoreInstall.IsLatest(version);
		if (!(AppCatalog.IsPinnedVersion(version) | flag) || action == WingetAction.Uninstall)
		{
			throw new ArgumentException("bad approved package version", "version");
		}
		List<string> list = ActionArgs(action, id, fromWingetSource: true, userAccepted).ToList();
		if (!flag)
		{
			list.AddRange(new string[2] { "--version", version });
		}
		list.Add(interactive ? "--interactive" : "--silent");
		if (userAccepted)
		{
			list.Add("--accept-source-agreements");
		}
		if (force && action == WingetAction.Install)
		{
			list.Add("--force");
		}
		AddArch(list, arch);
		AddScope(list, scope);
		AddLocale(list, locale);
		return list.ToArray();
	}

	public static bool ShouldRetryWithoutVersion(string[] args, ProcResult r, bool cancelled)
	{
		if (!cancelled && r != null && r.Started && !r.TimedOut && (r.ExitCode == -1978335212 || r.ExitCode == -1978335210) && args != null)
		{
			int num = Array.IndexOf(args, "--version");
			if (num >= 0)
			{
				return num + 1 < args.Length;
			}
		}
		return false;
	}

	public static string[] WithoutVersion(string[] args)
	{
		int num = Array.IndexOf(args ?? Array.Empty<string>(), "--version");
		if (num >= 0 && num + 1 < args.Length)
		{
			return args.Take(num).Concat(args.Skip(num + 2)).ToArray();
		}
		return args;
	}

	public static (string Vi, string En) VersionFallbackNote(string gone, string installed)
	{
		installed = InstallHistoryLogic.KnownVersion(installed);
		if (installed.Length <= 0)
		{
			return (Vi: "Bản " + gone + " không còn trên winget — đã cài bản mới nhất", En: "Version " + gone + " is no longer on winget — installed the latest version");
		}
		return (Vi: "Bản " + gone + " không còn trên winget — đã cài bản mới nhất v" + installed, En: "Version " + gone + " is no longer on winget — installed the latest v" + installed);
	}

	private static void AddArch(List<string> args, string arch)
	{
		bool flag;
		switch (arch)
		{
		case "x86":
		case "x64":
		case "arm64":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			args.AddRange(new string[2] { "--architecture", arch });
		}
	}

	public static string ScopeFor(string catalogScope, bool elevated)
	{
		string text = (catalogScope ?? "").Trim().ToLowerInvariant();
		if ((!(text == "machine") && !(text == "user")) || 1 == 0)
		{
			if (!elevated)
			{
				return "";
			}
			return "machine";
		}
		return text;
	}

	public static string ScopeFor(WingetAction action, string catalogScope, bool elevated)
	{
		if (action != WingetAction.Upgrade)
		{
			return ScopeFor(catalogScope, elevated);
		}
		return "";
	}

	private static void AddScope(List<string> args, string scope)
	{
		if ((scope == "machine" || scope == "user") ? true : false)
		{
			args.AddRange(new string[2] { "--scope", scope });
		}
	}

	private static void AddLocale(List<string> args, string locale)
	{
		if (WingetLocales.IsValid(locale))
		{
			args.AddRange(new string[2] { "--locale", locale });
		}
	}

	public static string[] WithIncludePinned(WingetAction action, bool store, string[] args)
	{
		if (action != WingetAction.Upgrade || store || args == null || Array.IndexOf(args, "--include-pinned") >= 0)
		{
			return args;
		}
		return args.Concat(new string[1] { "--include-pinned" }).ToArray();
	}

	public static bool IsSystemNotSupported(ProcResult r, bool cancelled)
	{
		if (!cancelled && r != null && r.Started && !r.TimedOut)
		{
			return r.ExitCode == -1978334957;
		}
		return false;
	}

	public static string[] WithInstallerType(string[] args, string type)
	{
		bool flag = args == null;
		bool flag2;
		if (!flag)
		{
			if (type != null)
			{
				int length = type.Length;
				if (length != 3)
				{
					if (length != 4)
					{
						if (length == 8 && type == "nullsoft")
						{
							goto IL_00d4;
						}
					}
					else
					{
						char c = type[0];
						if (c != 'b')
						{
							if (c != 'i')
							{
								if (c == 'm' && type == "msix")
								{
									goto IL_00d4;
								}
							}
							else if (type == "inno")
							{
								goto IL_00d4;
							}
						}
						else if (type == "burn")
						{
							goto IL_00d4;
						}
					}
				}
				else
				{
					char c = type[0];
					if (c != 'e')
					{
						if (c != 'm')
						{
							if (c == 'w' && type == "wix")
							{
								goto IL_00d4;
							}
						}
						else if (type == "msi")
						{
							goto IL_00d4;
						}
					}
					else if (type == "exe")
					{
						goto IL_00d4;
					}
				}
			}
			flag2 = false;
			goto IL_00da;
		}
		goto IL_00df;
		IL_00d4:
		flag2 = true;
		goto IL_00da;
		IL_00da:
		flag = !flag2;
		goto IL_00df;
		IL_00df:
		if (flag)
		{
			return args;
		}
		List<string> list = new List<string>(args);
		int num = list.IndexOf("--installer-type");
		if (num >= 0)
		{
			if (num + 1 < list.Count)
			{
				list[num + 1] = type;
			}
			else
			{
				list.Add(type);
			}
		}
		else
		{
			list.AddRange(new string[2] { "--installer-type", type });
		}
		return list.ToArray();
	}

	public static string[] AutoArgs(WingetAction action, string id, bool force = false, string locale = "", string arch = "", bool userAccepted = true, string scope = "")
	{
		if (!IsSafeId(id))
		{
			throw new ArgumentException("bad id", "id");
		}
		if (action == WingetAction.Uninstall)
		{
			throw new ArgumentException("auto uninstall is not allowed", "action");
		}
		List<string> list = new List<string>
		{
			(action == WingetAction.Install) ? "install" : "upgrade",
			"--id",
			id,
			"--exact",
			"--source",
			"winget",
			"--silent"
		};
		if (userAccepted)
		{
			list.AddRange(new string[2] { "--accept-package-agreements", "--accept-source-agreements" });
		}
		list.Add("--disable-interactivity");
		if (force && action == WingetAction.Install)
		{
			list.Add("--force");
		}
		AddArch(list, arch);
		AddScope(list, scope);
		AddLocale(list, locale);
		return list.ToArray();
	}
}
