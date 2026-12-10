using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class SystemRepairService
{
	public class WifiProfileItem : WifiSavedProfile
	{
	}

	public class DnsResult
	{
		public bool Ok { get; set; }

		public string Message { get; set; }

		public DnsPresetLogic.DnsOutcome Outcome { get; set; } = DnsPresetLogic.DnsOutcome.Failed;
	}

	public sealed class VnTimeResult
	{
		public bool Ok;

		public string Report = "";
	}

	private struct SYSTEMTIME
	{
		public ushort Year;

		public ushort Month;

		public ushort DayOfWeek;

		public ushort Day;

		public ushort Hour;

		public ushort Minute;

		public ushort Second;

		public ushort Milliseconds;
	}

	private static readonly (string Path, string Name)[] FastStartupValues = new (string, string)[1] { ("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power", "HiberbootEnabled") };

	private static readonly (string Path, string Name)[] TelemetryValues = new (string, string)[4]
	{
		("SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry"),
		("SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "DisableCommercialDataOptIn"),
		("SYSTEM\\CurrentControlSet\\Services\\DiagTrack", "Start"),
		("SYSTEM\\CurrentControlSet\\Services\\dmwappushservice", "Start")
	};

	private static readonly (string Path, string Name)[] VbsValues = new (string, string)[2]
	{
		("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", "Enabled"),
		("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "EnableVirtualizationBasedSecurity")
	};

	private const string RepairBackupRoot = "SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\";

	public const string VnTimeZoneId = "SE Asia Standard Time";

	private static readonly string[] NtpHosts = new string[6] { "time.cloudflare.com", "time.google.com", "vn.pool.ntp.org", "time.windows.com", "time.nist.gov", "asia.pool.ntp.org" };

	private static readonly (string Path, string Name)[] TzAutoUpdateValues = new (string, string)[1] { ("SYSTEM\\CurrentControlSet\\Services\\tzautoupdate", "Start") };

	private static string UltimateRecordPath => Path.Combine(AppPaths.Local, "ultimate_scheme.txt");

	[DllImport("psapi.dll")]
	private static extern int EmptyWorkingSet(nint hwProc);

	private static string ReadNameServer(string nicId, bool v6)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + (v6 ? "Tcpip6" : "Tcpip") + "\\Parameters\\Interfaces\\" + nicId);
			return (registryKey?.GetValue("NameServer") as string) ?? "";
		}
		catch
		{
			return null;
		}
	}

	public static string GetActiveNetworkSummary()
	{
		try
		{
			List<NetworkInterface> list = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !NetAdapterFilter.IsVirtualOrFilter(n.Name, n.Description, n.OperationalStatus == OperationalStatus.Up, n.NetworkInterfaceType)
				select n).ToList();
			if (list.Count == 0)
			{
				return L("Chưa phát hiện kết nối mạng đang hoạt động.", "No active network connection found.");
			}
			List<string> list2 = new List<string>();
			foreach (NetworkInterface item2 in list.Take(2))
			{
				List<string> list3 = (from a in item2.GetIPProperties().DnsAddresses
					where a.AddressFamily == AddressFamily.InterNetwork
					select a.ToString()).ToList();
				string text = list3.FirstOrDefault() ?? "";
				string text2 = text switch
				{
					"94.140.14.14" => "AdGuard", 
					"8.8.8.8" => "Google", 
					"1.1.1.1" => "Cloudflare", 
					_ => null, 
				};
				string text3 = ((list3.Count > 0) ? (" (" + text + ")") : "");
				List<string> list4 = list2;
				string item;
				if (text2 != null)
				{
					item = item2.Name + ": DNS " + text2 + text3;
				}
				else
				{
					item = ((list3.Count == 0) ? L(item2.Name + ": DNS tự động", item2.Name + ": automatic DNS") : L(item2.Name + ": DNS nhà mạng" + text3, item2.Name + ": ISP DNS" + text3));
				}
				list4.Add(item);
			}
			return string.Join("  ·  ", list2);
		}
		catch
		{
			return "Sẵn sàng cấu hình DNS & sửa lỗi mạng.";
		}
	}

	public static string GetCurrentDnsSummary()
	{
		return GetActiveNetworkSummary();
	}

	public static string GetActiveDnsPreset()
	{
		try
		{
			NetworkInterface networkInterface = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !NetAdapterFilter.IsVirtualOrFilter(n.Name, n.Description, n.OperationalStatus == OperationalStatus.Up, n.NetworkInterfaceType)
				select n).OrderByDescending((NetworkInterface n) =>
			{
				try
				{
					return n.GetIPProperties().GatewayAddresses.Any((GatewayIPAddressInformation g) => g?.Address != null && !g.Address.Equals(IPAddress.Any)) ? 1 : 0;
				}
				catch
				{
					return 0;
				}
			}).FirstOrDefault();
			if (networkInterface == null)
			{
				return "";
			}
			string staticServers = "";
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\" + networkInterface.Id))
			{
				staticServers = (registryKey?.GetValue("NameServer") as string) ?? "";
			}
			string firstDns = networkInterface.GetIPProperties().DnsAddresses.FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "";
			return DnsPresetLogic.ActivePreset(staticServers, firstDns);
		}
		catch
		{
			return "";
		}
	}

	public static async Task<DnsResult> ApplyDnsPresetAsync(string presetName, string primaryDns, string secondaryDns)
	{
		return await Task.Run(() =>
		{
			List<NetworkInterface> list = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.OperationalStatus == OperationalStatus.Up && (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet || n.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT) && !NetAdapterFilter.IsVirtualOrFilter(n.Name, n.Description, n.OperationalStatus == OperationalStatus.Up, n.NetworkInterfaceType)
				select n).ToList();
			List<NetworkInterface> list2 = list.Where((NetworkInterface n) =>
			{
				try
				{
					return n.GetIPProperties().GatewayAddresses.Any((GatewayIPAddressInformation g) => g?.Address != null && !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.IPv6Any));
				}
				catch
				{
					return false;
				}
			}).ToList();
			if (list2.Count > 0)
			{
				list = list2;
			}
			if (list.Count == 0)
			{
				return new DnsResult
				{
					Ok = false,
					Message = "Không tìm thấy card mạng Wi-Fi hoặc Ethernet thật nào đang kết nối (đã bỏ qua card ảo VMware / Hyper-V / VPN)."
				};
			}
			(string Primary, string Secondary) tuple = DnsPresetLogic.Ipv6For(primaryDns);
			string item = tuple.Primary;
			string item2 = tuple.Secondary;
			int num = 0;
			List<DnsPresetLogic.DnsOutcome> list3 = new List<DnsPresetLogic.DnsOutcome>();
			StringBuilder stringBuilder = new StringBuilder();
			foreach (NetworkInterface item3 in list)
			{
				string name = item3.Name;
				string text;
				try
				{
					text = item3.GetIPProperties().GetIPv4Properties().Index.ToString(CultureInfo.InvariantCulture);
				}
				catch
				{
					text = "\"" + name + "\"";
				}
				bool flag = string.IsNullOrWhiteSpace(primaryDns);
				bool flag2 = item3.Supports(NetworkInterfaceComponent.IPv6) && (flag || item != null);
				if (flag)
				{
					Netsh("interface ipv4 set dnsservers name=" + text + " source=dhcp");
					if (flag2)
					{
						Netsh("interface ipv6 set dnsservers name=" + text + " source=dhcp");
					}
				}
				else
				{
					if (Netsh($"interface ipv4 set dnsservers name={text} static {primaryDns} primary validate=no") && !string.IsNullOrWhiteSpace(secondaryDns))
					{
						Netsh($"interface ipv4 add dnsservers name={text} {secondaryDns} index=2 validate=no");
					}
					if (flag2 && Netsh($"interface ipv6 set dnsservers name={text} static {item} primary validate=no") && item2 != null)
					{
						Netsh($"interface ipv6 add dnsservers name={text} {item2} index=2 validate=no");
					}
				}
				string text2 = ReadNameServer(item3.Id, v6: false);
				(bool, bool) tuple2 = ((text2 == null) ? (false, false) : DnsPresetLogic.CheckServers(text2, primaryDns, secondaryDns));
				(bool, bool) tuple3 = (true, true);
				if (flag2)
				{
					string text3 = ReadNameServer(item3.Id, v6: true);
					tuple3 = ((text3 == null) ? (false, false) : DnsPresetLogic.CheckServers(text3, flag ? null : item, flag ? null : item2));
				}
				DnsPresetLogic.DnsOutcome dnsOutcome = DnsPresetLogic.NicOutcome(tuple2.Item1, tuple2.Item2, tuple3.Item1, tuple3.Item2);
				list3.Add(dnsOutcome);
				if (dnsOutcome != DnsPresetLogic.DnsOutcome.Failed)
				{
					num++;
					stringBuilder.AppendLine(flag ? L("✓ [" + name + "] Đã chuyển về DNS tự động (DHCP của nhà mạng).", "✓ [" + name + "] Switched to automatic DNS (ISP DHCP).") : L($"✓ [{name}] Đã đặt {presetName}: {primaryDns}.", $"✓ [{name}] Set {presetName}: {primaryDns}."));
					if (!tuple2.Item2)
					{
						stringBuilder.AppendLine(flag ? L("  ⚠ [" + name + "] DNS IPv4 chưa về tự động hoàn toàn.", "  ⚠ [" + name + "] IPv4 DNS is not fully automatic yet.") : L($"  ⚠ [{name}] DNS phụ IPv4 ({secondaryDns}) không đặt được.", $"  ⚠ [{name}] Secondary IPv4 DNS ({secondaryDns}) was not set."));
					}
					if (flag2 && (!tuple3.Item1 || !tuple3.Item2))
					{
						stringBuilder.AppendLine(L("  ⚠ [" + name + "] DNS IPv6 không đặt được hoặc chưa đủ (card có thể tắt IPv6).", "  ⚠ [" + name + "] IPv6 DNS was not set or is incomplete (IPv6 may be disabled on the adapter)."));
					}
				}
				else
				{
					stringBuilder.AppendLine(L("✗ [" + name + "] Không đổi được DNS (card có thể do VPN / phần mềm quản lý mạng khóa). Thử tắt VPN rồi bấm lại.", "✗ [" + name + "] Could not change DNS (a VPN or network management software may lock the adapter). Turn off the VPN and try again."));
				}
			}
			bool flag3 = RunCmdExit("ipconfig /flushdns", 20000) == 0;
			stringBuilder.AppendLine(flag3 ? L("• Đã làm mới bộ nhớ đệm DNS (ipconfig /flushdns). Trình duyệt có thể cần mở lại để nhận DNS mới.", "• DNS cache flushed (ipconfig /flushdns). Browsers may need restarting to pick up the new DNS.") : L("⚠ Không làm mới được bộ nhớ đệm DNS (ipconfig /flushdns lỗi) — khởi động lại máy hoặc chạy lại lệnh.", "⚠ Could not flush the DNS cache (ipconfig /flushdns failed) — restart the PC or run it again."));
			DnsPresetLogic.DnsOutcome dnsOutcome2 = DnsPresetLogic.Combine(list3, flag3);
			if (dnsOutcome2 == DnsPresetLogic.DnsOutcome.Partial)
			{
				stringBuilder.Insert(0, L("⚠ Chỉ áp dụng được một phần — xem chi tiết từng card bên dưới.", "⚠ Only partly applied — see each adapter below.") + Environment.NewLine);
			}
			return new DnsResult
			{
				Ok = (num > 0),
				Outcome = dnsOutcome2,
				Message = stringBuilder.ToString().Trim()
			};
		});
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static async Task<(bool AllOk, string Log)> ResetNetworkStackAsync()
	{
		return await Task.Run(() =>
		{
			StringBuilder sb = new StringBuilder();
			bool allOk = true;
			sb.AppendLine("=== KẾT QUẢ LÀM MỚI & SỬA LỖI MẠNG TOÀN DIỆN ===");
			Step("ipconfig /flushdns", "Xóa bộ nhớ đệm DNS (ipconfig /flushdns).");
			Step("netsh winsock reset", "Đặt lại Winsock Catalog về mặc định (netsh winsock reset).");
			Step("netsh int ip reset", "Đặt lại ngăn xếp TCP/IP (netsh int ip reset).");
			Step("arp -d *", "Làm sạch bộ đệm ARP.");
			sb.AppendLine(allOk ? "\nMạng đã được làm mới. Nếu một số kết nối yêu cầu nạp lại driver sâu, hãy khởi động lại máy khi thuận tiện." : L("\n⚠ Có bước làm mới mạng chưa thành công — xem các dòng ✗ bên trên.", "\n⚠ Some network reset steps failed — see the ✗ lines above."));
			return (allOk: allOk, sb.ToString());
			void Step(string cmd, string okText)
			{
				int num = RunCmdExit(cmd);
				if (num != 0)
				{
					allOk = false;
				}
				sb.AppendLine((num == 0) ? ("✓ " + okText) : ("✗ " + okText + " — thất bại (mã " + num + "), cần quyền Administrator."));
			}
		});
	}

	public static async Task<(bool Ok, string Log)> FlushDnsAsync()
	{
		int num = await Task.Run(() => RunCmdExit("ipconfig /flushdns"));
		return (Ok: num == 0, Log: (num == 0) ? L("✓ Đã xóa bộ nhớ đệm DNS (ipconfig /flushdns).", "✓ DNS cache flushed (ipconfig /flushdns).") : L($"✗ Xóa bộ nhớ đệm DNS thất bại (mã {num}).", $"✗ Failed to flush the DNS cache (code {num})."));
	}

	public static async Task<List<WifiProfileItem>> GetSavedWifiPasswordsAsync()
	{
		return await Task.Run(() =>
		{
			List<WifiProfileItem> list = new List<WifiProfileItem>();
			try
			{
				string text = RunCmdOutput("netsh wlan show profiles");
				if (string.IsNullOrWhiteSpace(text))
				{
					return list;
				}
				foreach (Match item in Regex.Matches(text, "^\\s+[^:\\r\\n]+?\\s:\\s(.+?)\\s*$", RegexOptions.Multiline))
				{
					string text2 = item.Groups[1].Value.Trim();
					if (!string.IsNullOrWhiteSpace(text2))
					{
						string password = "";
						string securityType = "WPA2/WPA3-Personal";
						if (!TryReadWifiProfileXml(text2, out password, out var auth))
						{
							string input = RunCmdOutput("netsh wlan show profile name=\"!CA05_SSID!\" key=clear", 15000, new Dictionary<string, string> { ["CA05_SSID"] = text2.Replace("\"", "") });
							Match match = Regex.Match(input, "(?:Key Content|Nội dung khóa)\\s*:\\s*(.+)", RegexOptions.IgnoreCase);
							if (match.Success)
							{
								password = match.Groups[1].Value.Trim();
							}
							Match match2 = Regex.Match(input, "(?:Authentication|Xác thực)\\s*:\\s*(.+)", RegexOptions.IgnoreCase);
							if (match2.Success)
							{
								securityType = match2.Groups[1].Value.Trim();
							}
						}
						else if (!string.IsNullOrWhiteSpace(auth))
						{
							securityType = auth;
						}
						list.Add(new WifiProfileItem
						{
							Ssid = text2,
							Password = password,
							SecurityType = securityType
						});
					}
				}
			}
			catch
			{
			}
			return list.OrderBy((WifiProfileItem x) => x.Ssid).ToList();
		});
	}

	private static bool TryReadWifiProfileXml(string ssid, out string password, out string auth)
	{
		password = "";
		auth = "";
		string text = Path.Combine(Path.GetTempPath(), "qa98_wlan_" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.CreateDirectory(text);
			RunCmdOutput("netsh wlan export profile name=\"!CA05_SSID!\" key=clear folder=\"!CA05_DIR!\"", 15000, new Dictionary<string, string>
			{
				["CA05_SSID"] = ssid.Replace("\"", ""),
				["CA05_DIR"] = text
			});
			string text2 = Directory.GetFiles(text, "*.xml").FirstOrDefault();
			if (text2 == null)
			{
				return false;
			}
			XDocument xDocument = XDocument.Load(text2);
			List<XElement> all = xDocument.Descendants().ToList();
			if (!string.Equals(Val("protected"), "true", StringComparison.OrdinalIgnoreCase))
			{
				password = Val("keyMaterial");
			}
			string text3 = Val("authentication");
			switch (text3.ToUpperInvariant())
			{
			case "OPEN":
				auth = "Open";
				break;
			case "SHARED":
				auth = "Shared (WEP)";
				break;
			case "WPAPSK":
				auth = "WPA-Personal";
				break;
			case "WPA2PSK":
				auth = "WPA2-Personal";
				break;
			case "WPA3SAE":
				auth = "WPA3-Personal";
				break;
			case "WPA":
				auth = "WPA-Enterprise";
				break;
			case "WPA2":
				auth = "WPA2-Enterprise";
				break;
			case "WPA3ENT":
			case "WPA3ENT192":
				auth = "WPA3-Enterprise";
				break;
			default:
				auth = text3;
				break;
			}
			return true;
			string Val(string local)
			{
				return all.FirstOrDefault((XElement e) => e.Name.LocalName == local)?.Value?.Trim() ?? "";
			}
		}
		catch
		{
			return false;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public static async Task<WindowsLicenseInfo> GetWindowsLicenseInfoAsync()
	{
		return await Task.Run(() =>
		{
			WindowsLicenseInfo windowsLicenseInfo = new WindowsLicenseInfo();
			try
			{
				Task<string> task = Task.Run(() => RunCmdOutput("powershell -NoProfile -Command \"(Get-CimInstance -ClassName SoftwareLicensingService).OA3xOriginalProductKey\"", 20000));
				Func<string> func = () => RunCmdOutput("cscript //nologo %windir%\\system32\\slmgr.vbs /xpr", 20000);
				Func<string> func2 = () => RunCmdOutput("cscript //nologo %windir%\\system32\\slmgr.vbs /dli", 20000);
				string result = task.GetAwaiter().GetResult();
				if (!string.IsNullOrWhiteSpace(result))
				{
					Match match = Regex.Match(result, "([A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5})", RegexOptions.IgnoreCase);
					if (match.Success)
					{
						windowsLicenseInfo.BiosProductKey = match.Groups[1].Value.ToUpperInvariant();
					}
				}
				if (string.IsNullOrWhiteSpace(windowsLicenseInfo.BiosProductKey))
				{
					Match match2 = Regex.Match(RunCmdOutput("wmic path softwarelicensingservice get OA3xOriginalProductKey"), "([A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5}-[A-Z0-9]{5})", RegexOptions.IgnoreCase);
					if (match2.Success)
					{
						windowsLicenseInfo.BiosProductKey = match2.Groups[1].Value.ToUpperInvariant();
					}
				}
				bool flag = false;
				try
				{
					using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT LicenseStatus, GracePeriodRemaining, Description FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					List<(uint, uint, string)> list = new List<(uint, uint, string)>();
					foreach (ManagementObject item4 in managementObjectCollection)
					{
						using (item4)
						{
							list.Add((Convert.ToUInt32(item4["LicenseStatus"] ?? ((object)0u)), Convert.ToUInt32(item4["GracePeriodRemaining"] ?? ((object)0u)), (item4["Description"] as string) ?? ""));
						}
					}
					int num = RepairParsers.PickLicenseIndex(list.Select(((uint St, uint Grace, string Desc) r) => r.St).ToList());
					if (num >= 0)
					{
						(uint, uint, string) tuple = list[num];
						uint item = tuple.Item1;
						uint item2 = tuple.Item2;
						string item3 = tuple.Item3;
						windowsLicenseInfo.State = RepairParsers.LicenseStateOf(item);
						windowsLicenseInfo.Permanent = item == 1 && item2 == 0;
						windowsLicenseInfo.ActivationStatus = RepairParsers.ActivationText(item, item2, item3);
						windowsLicenseInfo.LicenseChannel = RepairParsers.ChannelOf(item3);
						flag = true;
					}
				}
				catch
				{
				}
				string output = (flag ? "" : func());
				if (!flag)
				{
					(windowsLicenseInfo.State, windowsLicenseInfo.Permanent, windowsLicenseInfo.ActivationStatus) = RepairParsers.ParseXpr(output);
				}
				string text = (flag ? "" : func2());
				if (!string.IsNullOrWhiteSpace(text))
				{
					Match match3 = Regex.Match(text, "(?:Product Key Channel|Kênh khóa sản phẩm)\\s*:\\s*(.+)", RegexOptions.IgnoreCase);
					if (match3.Success)
					{
						windowsLicenseInfo.LicenseChannel = match3.Groups[1].Value.Trim();
					}
					Match match4 = Regex.Match(text, "(?:Name|Tên)\\s*:\\s*(.+)", RegexOptions.IgnoreCase);
					if (match4.Success && string.IsNullOrWhiteSpace(windowsLicenseInfo.LicenseChannel))
					{
						windowsLicenseInfo.LicenseChannel = match4.Groups[1].Value.Trim();
					}
				}
			}
			catch (Exception ex)
			{
				windowsLicenseInfo.ActivationStatus = "Lỗi khi kiểm tra: " + ex.Message;
			}
			return windowsLicenseInfo;
		});
	}

	public static async Task<PowerStorageTweaksInfo> GetPowerStorageTweaksInfoAsync()
	{
		return await Task.Run(() =>
		{
			PowerStorageTweaksInfo powerStorageTweaksInfo = new PowerStorageTweaksInfo();
			try
			{
				string text = "C:\\hiberfil.sys";
				if (File.Exists(text))
				{
					powerStorageTweaksInfo.IsHibernateEnabled = true;
					try
					{
						powerStorageTweaksInfo.HiberfilSizeBytes = new FileInfo(text).Length;
					}
					catch
					{
					}
				}
				else
				{
					using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power");
					if (registryKey?.GetValue("HibernateEnabled") is int num && num == 1)
					{
						powerStorageTweaksInfo.IsHibernateEnabled = true;
					}
				}
				object hiberFileType = null;
				try
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power");
					hiberFileType = registryKey2?.GetValue("HiberFileType");
				}
				catch
				{
				}
				powerStorageTweaksInfo.HiberFile = RepairParsers.ClassifyHiberFile(powerStorageTweaksInfo.IsHibernateEnabled, hiberFileType);
				using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power"))
				{
					object obj3 = registryKey3?.GetValue("HiberbootEnabled");
					powerStorageTweaksInfo.IsFastStartupEnabled = obj3 is int num2 && num2 == 1;
					powerStorageTweaksInfo.IsFastStartupEffective = RepairParsers.FastStartupEffective(obj3, powerStorageTweaksInfo.IsHibernateEnabled);
				}
				string item = RunSystemExe("powercfg.exe", "/getactivescheme", 15000).Output;
				powerStorageTweaksInfo.IsUltimatePerformanceActive = item.IndexOf("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase) >= 0 || item.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0;
				using RegistryKey registryKey4 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection");
				powerStorageTweaksInfo.IsTelemetryDisabled = registryKey4?.GetValue("AllowTelemetry") is int num3 && num3 == 0;
			}
			catch
			{
			}
			return powerStorageTweaksInfo;
		});
	}

	public static async Task<string> SetHibernateStateAsync(bool enable)
	{
		return await Task.Run(() =>
		{
			long num = 0L;
			try
			{
				FileInfo fileInfo = new FileInfo("C:\\hiberfil.sys");
				if (fileInfo.Exists)
				{
					num = fileInfo.Length;
				}
			}
			catch
			{
			}
			if (!BatteryPowerService.SetHibernate(enable))
			{
				if (!enable)
				{
					return L("✗ Không tắt được Ngủ đông. Hãy chạy CA05 bằng quyền Administrator.", "✗ Could not turn off Hibernate. Run CA05 as Administrator.");
				}
				return L("✗ Không bật được Ngủ đông. Hãy chạy CA05 bằng quyền Administrator; một số máy (Modern Standby / ảo hóa) không hỗ trợ Hibernate.", "✗ Could not turn on Hibernate. Run CA05 as Administrator; some devices (Modern Standby / virtualized) do not support Hibernate.");
			}
			(bool, RepairParsers.HiberFile) tuple = ReadHiberState();
			if (enable)
			{
				if (!tuple.Item1)
				{
					return L("⚠ powercfg báo xong nhưng Hibernate vẫn chưa bật (có thể bị chính sách hoặc phần cứng chặn). Kiểm tra lại bằng \"powercfg /a\".", "⚠ powercfg finished but Hibernate is still off (it may be blocked by policy or hardware). Check with \"powercfg /a\".");
				}
				if (tuple.Item2 == RepairParsers.HiberFile.Reduced)
				{
					int item = RunSystemExe("powercfg.exe", "/h /type full").ExitCode;
					tuple = ReadHiberState();
					if (item != 0 || tuple.Item2 != RepairParsers.HiberFile.Full)
					{
						return L($"⚠ Hibernate đang bật với tệp RÚT GỌN — chỉ dùng cho Fast Startup, chưa có Ngủ đông. Đổi sang tệp đầy đủ không thành công (mã {item}). Chạy \"powercfg /h /type full\" bằng Administrator.", $"⚠ Hibernate is on with a REDUCED file — Fast Startup only, Hibernate itself is not available. Switching to a full file failed (code {item}). Run \"powercfg /h /type full\" as Administrator.");
					}
				}
				return L("✓ Đã BẬT chế độ Ngủ đông (Hibernate) với tệp hiberfil.sys đầy đủ trên ổ C:.", "✓ Hibernate is ON with a full hiberfil.sys on drive C:.");
			}
			if (tuple.Item1)
			{
				return L("⚠ powercfg báo xong nhưng Hibernate vẫn đang bật. Kiểm tra lại bằng \"powercfg /a\".", "⚠ powercfg finished but Hibernate is still on. Check with \"powercfg /a\".");
			}
			return (num <= 0) ? L("✓ Đã TẮT chế độ Ngủ đông (Hibernate). Fast Startup cũng ngừng có hiệu lực.", "✓ Hibernate is OFF. Fast Startup no longer takes effect either.") : L("✓ Đã TẮT chế độ Ngủ đông (Hibernate) và xóa hiberfil.sys — giải phóng " + StorageToolsService.FormatBytes(num) + " ổ C:. Fast Startup cũng ngừng có hiệu lực.", "✓ Hibernate is OFF and hiberfil.sys was removed — freed " + StorageToolsService.FormatBytes(num) + " on drive C:. Fast Startup no longer takes effect either.");
		});
	}

	private static (bool Enabled, RepairParsers.HiberFile File) ReadHiberState()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power");
			bool num = registryKey?.GetValue("HibernateEnabled") is int num2 && num2 == 1;
			return (Enabled: num, File: RepairParsers.ClassifyHiberFile(num, registryKey?.GetValue("HiberFileType")));
		}
		catch
		{
			return (Enabled: false, File: RepairParsers.HiberFile.Unknown);
		}
	}

	private static object ReadHiberboot()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power");
			return registryKey?.GetValue("HiberbootEnabled");
		}
		catch
		{
			return null;
		}
	}

	public static async Task<string> SetFastStartupStateAsync(bool enable)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (enable)
				{
					int num = ((!ReadHiberState().Enabled) ? RunSystemExe("powercfg.exe", "-h on").ExitCode : 0);
					if (num != 0 || !ReadHiberState().Enabled)
					{
						return L($"⚠ Chưa bật được Hibernate (powercfg -h on, mã {num}) — Fast Startup cần Hibernate. Chưa bật Fast Startup. Kiểm tra máy có hỗ trợ Hibernate (\"powercfg /a\"), đủ dung lượng ổ C và không bị chính sách (GPO) chặn.", $"⚠ Could not turn on Hibernate (powercfg -h on, code {num}) — Fast Startup requires Hibernate. Fast Startup was NOT turned on. Check that the device supports Hibernate (\"powercfg /a\"), drive C has enough space and no policy (GPO) blocks it.");
					}
					bool num2 = HasHklmBackup("FastStartup") && RegInt(BackedUpValue("FastStartup", 0), 1) != 0 && RestoreHklmValues("FastStartup", FastStartupValues);
					DiscardHklmBackup("FastStartup");
					if (!num2)
					{
						using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power");
						registryKey.SetValue("HiberbootEnabled", 1, RegistryValueKind.DWord);
					}
					(bool, RepairParsers.HiberFile) tuple = ReadHiberState();
					if (!RepairParsers.FastStartupEffective(ReadHiberboot(), tuple.Item1))
					{
						return L("⚠ Đã ghi cấu hình nhưng Fast Startup vẫn chưa có hiệu lực (đọc lại không khớp). Có thể bị chính sách chặn.", "⚠ The setting was written but Fast Startup still does not take effect (read-back mismatch). A policy may be blocking it.");
					}
					return (tuple.Item2 == RepairParsers.HiberFile.Reduced) ? L("✓ Đã BẬT Khởi động nhanh (Fast Startup). Tệp ngủ đông đang ở dạng RÚT GỌN — đủ cho Fast Startup, nhưng menu nguồn không có Ngủ đông.", "✓ Fast Startup is ON. The hibernation file is REDUCED — enough for Fast Startup, but Hibernate is not offered in the power menu.") : L("✓ Đã BẬT Khởi động nhanh (Fast Startup).", "✓ Fast Startup is ON.");
				}
				BackupHklmValues("FastStartup", FastStartupValues);
				using (RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power"))
				{
					registryKey2.SetValue("HiberbootEnabled", 0, RegistryValueKind.DWord);
				}
				object obj = ReadHiberboot();
				if (obj is int && (int)obj != 0)
				{
					return L("⚠ Đã ghi cấu hình nhưng đọc lại HiberbootEnabled vẫn khác 0 — Fast Startup có thể vẫn bật (chính sách/phần mềm khác ghi đè).", "⚠ The setting was written but HiberbootEnabled still reads non-zero — Fast Startup may still be on (overridden by policy/another program).");
				}
				return L("✓ Đã TẮT Khởi động nhanh (Fast Startup). Laptop khi tắt máy sẽ ngắt nguồn triệt để, khắc phục lỗi tụt pin qua đêm hoặc chập chờn bàn phím/driver.", "✓ Fast Startup is OFF. Shutting down now fully powers off the laptop, fixing overnight battery drain and flaky keyboard/driver issues.");
			}
			catch (Exception ex)
			{
				return L("Lỗi khi cấu hình Fast Startup: " + ex.Message, "Fast Startup configuration error: " + ex.Message);
			}
		});
	}

	public static async Task<string> ActivateUltimatePerformanceAsync()
	{
		return await Task.Run(() =>
		{
			string text = RepairParsers.FindUltimateScheme(RunCmdOutput("powercfg /list"));
			bool flag = false;
			if (text == null || text == "e9a42b02-d5df-448d-aa00-03f14749eb61")
			{
				string text2 = RepairParsers.FirstGuid(RunCmdOutput("powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61"));
				if (text2 != null)
				{
					text = text2;
					flag = true;
				}
			}
			if (text == null)
			{
				return "✗ Bản Windows này không có gói nguồn Ultimate Performance (thường gặp trên máy dùng Modern Standby).";
			}
			string text3 = RepairParsers.FirstGuid(RunCmdOutput("powercfg /getactivescheme"));
			(string, string) tuple = ReadUltimateRecord();
			if (text3 != null && !text3.Equals(text, StringComparison.OrdinalIgnoreCase))
			{
				WriteUltimateRecord(text3, flag ? text : tuple.Item2);
			}
			else if (flag)
			{
				WriteUltimateRecord(tuple.Item1, text);
			}
			RunCmdExit("powercfg /setactive " + text);
			return (RunCmdOutput("powercfg /getactivescheme").IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) ? "✗ Đã tạo gói Ultimate Performance nhưng Windows không cho kích hoạt (máy Modern Standby chỉ cho dùng gói Balanced)." : "✓ Đã kích hoạt gói nguồn Ultimate Performance (Hiệu năng tột đỉnh). Máy giữ xung nhịp cao nhất — nên dùng khi cắm sạc.";
		});
	}

	private static (string PreviousGuid, string CreatedGuid) ReadUltimateRecord()
	{
		try
		{
			if (!File.Exists(UltimateRecordPath))
			{
				return (PreviousGuid: null, CreatedGuid: null);
			}
			string[] array = File.ReadAllLines(UltimateRecordPath);
			return (PreviousGuid: (array.Length != 0) ? RepairParsers.FirstGuid(array[0]) : null, CreatedGuid: (array.Length > 1) ? RepairParsers.FirstGuid(array[1]) : null);
		}
		catch (Exception ex)
		{
			Diag.Silent("Repair.UltimateRead", ex);
			return (PreviousGuid: null, CreatedGuid: null);
		}
	}

	private static void WriteUltimateRecord(string previousGuid, string createdGuid)
	{
		try
		{
			Directory.CreateDirectory(AppPaths.Local);
			File.WriteAllLines(UltimateRecordPath, new string[2]
			{
				previousGuid ?? "",
				createdGuid ?? ""
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("Repair.UltimateWrite", ex);
		}
	}

	public static async Task<string> DeactivateUltimatePerformanceAsync()
	{
		return await Task.Run(() =>
		{
			string powercfgList = RunCmdOutput("powercfg /list");
			string ultimateGuid = RepairParsers.FindUltimateScheme(powercfgList);
			(string, string) tuple = ReadUltimateRecord();
			string text = RepairParsers.PickUltimateRestoreScheme(powercfgList, tuple.Item1, ultimateGuid);
			if (text == null)
			{
				return L("✗ Không tìm thấy gói nguồn nào khác để trở về.", "✗ No other power plan was found to return to.");
			}
			RunCmdExit("powercfg /setactive " + text);
			if (RunCmdOutput("powercfg /getactivescheme").IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
			{
				return L("✗ Windows không cho đổi gói nguồn. Ultimate Performance vẫn đang bật.", "✗ Windows did not allow the power plan change. Ultimate Performance is still on.");
			}
			if (tuple.Item2 != null && !tuple.Item2.Equals(text, StringComparison.OrdinalIgnoreCase))
			{
				RunCmdExit("powercfg /delete " + tuple.Item2);
			}
			try
			{
				File.Delete(UltimateRecordPath);
			}
			catch (Exception ex)
			{
				Diag.Silent("Repair.UltimateClear", ex);
			}
			return (!text.Equals(tuple.Item1, StringComparison.OrdinalIgnoreCase)) ? L("✓ Đã bỏ kích hoạt Ultimate Performance. Không còn thông tin gói ban đầu nên máy về gói Cân bằng.", "✓ Ultimate Performance is off. The original plan was not recorded, so the PC is back on Balanced.") : L("✓ Đã bỏ kích hoạt Ultimate Performance và trở về gói nguồn ban đầu.", "✓ Ultimate Performance is off and the original power plan is back.");
		});
	}

	public static async Task<string> SetTelemetryStateAsync(bool disable)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (disable)
				{
					BackupHklmValues("Telemetry", TelemetryValues);
					RunSystemExe("sc.exe", "stop DiagTrack", 15000);
					RunSystemExe("sc.exe", "config DiagTrack start= disabled", 15000);
					RunSystemExe("sc.exe", "stop dmwappushservice", 15000);
					RunSystemExe("sc.exe", "config dmwappushservice start= disabled", 15000);
					using (RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection"))
					{
						registryKey.SetValue("AllowTelemetry", 0, RegistryValueKind.DWord);
						registryKey.SetValue("DisableCommercialDataOptIn", 1, RegistryValueKind.DWord);
					}
					return "✓ Đã TẮT Windows Telemetry & Diagnostic Data (Đã vô hiệu hóa DiagTrack & dmwappushservice). Giúp giảm tải triệt để Disk 100% và CPU ngầm!";
				}
				if (HasHklmBackup("Telemetry"))
				{
					string[] array = new string[2] { "DiagTrack", "dmwappushservice" };
					int[] array2 = new int[2] { 2, 3 };
					for (int i = 0; i < array.Length; i++)
					{
						object obj = BackedUpValue("Telemetry", 2 + i);
						if (obj != null)
						{
							int num = RegInt(obj, 3);
							if (num == 4)
							{
								num = array2[i];
							}
							RunSystemExe("sc.exe", "config " + array[i] + " start= " + ScStartMode(num), 15000);
							if (num == 2)
							{
								RunSystemExe("sc.exe", "start " + array[i], 15000);
							}
						}
					}
					RestoreHklmValues("Telemetry", TelemetryValues, new int[2] { 2, 3 });
					return "✓ Đã khôi phục Telemetry về đúng cấu hình gốc trước khi CA05 tắt.";
				}
				RunSystemExe("sc.exe", "config DiagTrack start= auto", 15000);
				RunSystemExe("sc.exe", "start DiagTrack", 15000);
				RunSystemExe("sc.exe", "config dmwappushservice start= demand", 15000);
				using (RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", writable: true))
				{
					registryKey2?.DeleteValue("AllowTelemetry", throwOnMissingValue: false);
					registryKey2?.DeleteValue("DisableCommercialDataOptIn", throwOnMissingValue: false);
				}
				return "✓ Đã bật lại Telemetry mặc định của Windows (đã gỡ chính sách CA05 ghi).";
			}
			catch (Exception ex)
			{
				return "Lỗi khi chỉnh Telemetry: " + ex.Message;
			}
		});
	}

	public static async Task<List<ContextMenuItem>> GetContextMenuItemsAsync()
	{
		return await Task.Run(() =>
		{
			List<ContextMenuItem> list = new List<ContextMenuItem>();
			(string, string)[] array = new (string, string)[3]
			{
				("Directory\\Background\\shellex\\ContextMenuHandlers", "Desktop / Nền thư mục"),
				("Directory\\shellex\\ContextMenuHandlers", "Thư mục (Folders)"),
				("*\\shellex\\ContextMenuHandlers", "Tệp tin (All Files)")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text, targetLocation) = array[i];
				try
				{
					using RegistryKey registryKey = Registry.ClassesRoot.OpenSubKey(text);
					if (registryKey != null)
					{
						string[] subKeyNames = registryKey.GetSubKeyNames();
						foreach (string text2 in subKeyNames)
						{
							try
							{
								using RegistryKey registryKey2 = registryKey.OpenSubKey(text2);
								string clsidOrCommand = registryKey2?.GetValue("")?.ToString() ?? "";
								list.Add(new ContextMenuItem
								{
									RegistryPath = text,
									KeyName = text2,
									TargetLocation = targetLocation,
									ClsidOrCommand = clsidOrCommand
								});
							}
							catch
							{
							}
						}
					}
				}
				catch
				{
				}
			}
			return (from x in list
				orderby x.TargetLocation, x.CleanName
				select x).ToList();
		});
	}

	public static async Task<string> ToggleContextMenuItemAsync(ContextMenuItem item, bool enable)
	{
		return await Task.Run(() =>
		{
			try
			{
				using RegistryKey registryKey = Registry.ClassesRoot.OpenSubKey(item.RegistryPath, writable: true);
				if (registryKey != null)
				{
					string keyName = item.KeyName;
					string text = keyName.TrimStart('-');
					string text2 = (enable ? text : ("-" + text));
					if (!string.Equals(keyName, text2, StringComparison.OrdinalIgnoreCase))
					{
						using (RegistryKey registryKey2 = registryKey.OpenSubKey(keyName))
						{
							if (registryKey2 == null)
							{
								return "Không tìm thấy khóa " + keyName;
							}
							using RegistryKey registryKey3 = registryKey.CreateSubKey(text2);
							string[] valueNames = registryKey2.GetValueNames();
							foreach (string name in valueNames)
							{
								registryKey3.SetValue(name, registryKey2.GetValue(name), registryKey2.GetValueKind(name));
							}
						}
						registryKey.DeleteSubKeyTree(keyName, throwOnMissingSubKey: false);
						string text3 = item.ClsidOrCommand;
						if (string.IsNullOrWhiteSpace(text3) || !text3.Trim().StartsWith("{"))
						{
							text3 = (text.StartsWith("{") ? text : null);
						}
						if (text3 != null)
						{
							using RegistryKey registryKey4 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Shell Extensions\\Blocked");
							if (enable)
							{
								registryKey4.DeleteValue(text3.Trim(), throwOnMissingValue: false);
							}
							else
							{
								registryKey4.SetValue(text3.Trim(), text + " (CA05)", RegistryValueKind.String);
							}
						}
						item.KeyName = text2;
						return $"✓ Đã {(enable ? "BẬT" : "TẮT")} mục '{text}' trong menu chuột phải ({item.TargetLocation}).";
					}
					return $"Mục '{text}' đã ở trạng thái {(enable ? "Bật" : "Tắt")}.";
				}
				return "Không tìm thấy nhánh Registry " + item.RegistryPath;
			}
			catch (Exception ex)
			{
				return "Lỗi khi đổi trạng thái menu: " + ex.Message;
			}
		});
	}

	public static async Task<(int ProcessesTrimmed, long FreedBytesEstimate, string Summary, int FreedMb)> CleanRamWorkingSetAsync()
	{
		return await Task.Run(() =>
		{
			int num = 0;
			long num2 = 0L;
			long num3 = 0L;
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					num2 += process.WorkingSet64;
					if (process.Handle != IntPtr.Zero && EmptyWorkingSet(process.Handle) != 0)
					{
						num++;
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
			GC.Collect();
			GC.WaitForPendingFinalizers();
			processes = Process.GetProcesses();
			foreach (Process process2 in processes)
			{
				try
				{
					num3 += process2.WorkingSet64;
				}
				catch
				{
				}
				finally
				{
					process2.Dispose();
				}
			}
			long num4 = Math.Max(0L, num2 - num3);
			int item = (int)Math.Max(1L, num4 / 1048576);
			string value = StorageToolsService.FormatBytes(num4);
			return (count: num, freed: num4, L($"✓ Đã thu gọn Working Set của {num} tiến trình (khoảng {value} RAM vật lý tạm thời trống). Windows sẽ nạp lại khi ứng dụng cần — việc này không làm máy chạy nhanh hơn.", $"✓ Trimmed the Working Set of {num} processes (about {value} of physical RAM temporarily free). Windows pages it back in when apps need it — this does not make the PC faster."), freedMb: item);
		});
	}

	public static async Task<string> RebuildIconCacheAndRestartExplorerAsync()
	{
		return await Task.Run(() =>
		{
			StringBuilder stringBuilder = new StringBuilder();
			try
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
				string path = Path.Combine(folderPath, "Microsoft", "Windows", "Explorer");
				KillExplorerInCurrentSession();
				int num = 0;
				string path2 = Path.Combine(folderPath, "IconCache.db");
				if (File.Exists(path2))
				{
					try
					{
						File.SetAttributes(path2, FileAttributes.Normal);
						File.Delete(path2);
						num++;
					}
					catch
					{
					}
				}
				if (Directory.Exists(path))
				{
					foreach (string item in Directory.GetFiles(path, "iconcache*.db").Concat(Directory.GetFiles(path, "thumbcache*.db")))
					{
						try
						{
							File.Delete(item);
							num++;
						}
						catch
						{
						}
					}
				}
				bool flag = EnsureExplorerRunning();
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(85, 1, stringBuilder2);
				handler.AppendLiteral("✓ Đã dọn ");
				handler.AppendFormatted(num);
				handler.AppendLiteral(" tệp bộ đệm Icon/Thumbnail bị lỗi và khởi động lại Windows Explorer mượt mà.");
				stringBuilder2.AppendLine(ref handler);
				if (!flag)
				{
					stringBuilder.AppendLine(ExplorerManualHint());
				}
			}
			catch (Exception ex)
			{
				bool flag2 = EnsureExplorerRunning();
				stringBuilder.AppendLine("Lỗi khi làm mới Icon Cache: " + ex.Message);
				if (!flag2)
				{
					stringBuilder.AppendLine(ExplorerManualHint());
				}
			}
			return stringBuilder.ToString().Trim();
		});
	}

	private static string ExplorerManualHint()
	{
		return L("⚠ Chưa mở lại được Windows Explorer. Nhấn Ctrl+Shift+Esc → Chạy tác vụ mới → gõ explorer → OK.", "⚠ Could not restart Windows Explorer. Press Ctrl+Shift+Esc → Run new task → type explorer → OK.");
	}

	private static bool EnsureExplorerRunning()
	{
		int num = CurrentSessionId();
		for (int i = 0; i < 10; i++)
		{
			Process[] processesByName = Process.GetProcessesByName("explorer");
			bool flag = false;
			Process[] array = processesByName;
			foreach (Process process in array)
			{
				try
				{
					if (process.SessionId == num)
					{
						flag = true;
					}
				}
				catch
				{
				}
				process.Dispose();
			}
			if (flag)
			{
				return true;
			}
			Thread.Sleep(300);
		}
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe")
			{
				UseShellExecute = true
			});
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("SystemRepair", "Warn", "Không mở lại được explorer.exe: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static int CurrentSessionId()
	{
		try
		{
			using Process process = Process.GetCurrentProcess();
			return process.SessionId;
		}
		catch
		{
			return -1;
		}
	}

	private static void KillExplorerInCurrentSession()
	{
		int num = CurrentSessionId();
		Process[] processesByName = Process.GetProcessesByName("explorer");
		foreach (Process process in processesByName)
		{
			try
			{
				if (process.SessionId == num)
				{
					process.Kill();
					process.WaitForExit(3000);
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
	}

	private static bool RestartExplorer()
	{
		KillExplorerInCurrentSession();
		return EnsureExplorerRunning();
	}

	public static async Task<(bool Ok, string Log)> RunSystemHealthCheckAsync(IProgress<string> progress = null, IProgress<int> percent = null)
	{
		return await Task.Run(() =>
		{
			StringBuilder stringBuilder = new StringBuilder();
			progress?.Report("Đang kiểm tra tính toàn vẹn kho ảnh hệ thống Windows (DISM /CheckHealth)...");
			(string, int, bool) tuple = RunCmdOutputEx("powershell -NoProfile -NonInteractive -Command \"(Repair-WindowsImage -Online -CheckHealth).ImageHealthState\"", 300000);
			string a = (tuple.Item1 ?? "").Replace("\0", "").Trim();
			bool flag = !tuple.Item3 && tuple.Item2 == 0 && string.Equals(a, "Healthy", StringComparison.OrdinalIgnoreCase);
			stringBuilder.AppendLine("=== 1. KIỂM TRA KHO HỆ THỐNG (DISM /CheckHealth) ===");
			if (tuple.Item3)
			{
				stringBuilder.AppendLine(L("✗ DISM quá thời gian (5 phút) — đã dừng, chưa có kết quả.", "✗ DISM timed out (5 minutes) — stopped, no result."));
			}
			else if (flag)
			{
				stringBuilder.AppendLine(L("✓ Kho ảnh hệ thống: Healthy (không hỏng).", "✓ Image store: Healthy (no corruption)."));
			}
			else if (string.Equals(a, "Repairable", StringComparison.OrdinalIgnoreCase))
			{
				stringBuilder.AppendLine(L("✗ Kho ảnh hệ thống: Repairable — bị hỏng, sửa được bằng DISM /RestoreHealth.", "✗ Image store: Repairable — corrupted, fix it with DISM /RestoreHealth."));
			}
			else if (string.Equals(a, "NonRepairable", StringComparison.OrdinalIgnoreCase))
			{
				stringBuilder.AppendLine(L("✗ Kho ảnh hệ thống: NonRepairable — hỏng nặng, cần sửa bằng bộ cài Windows.", "✗ Image store: NonRepairable — badly damaged, repair it from Windows setup media."));
			}
			else
			{
				stringBuilder.AppendLine(L($"✗ DISM không chạy được (mã {tuple.Item2}).", $"✗ DISM failed (code {tuple.Item2})."));
			}
			progress?.Report("Đang quét xác minh chữ ký tệp hệ thống (SFC /verifyonly)...");
			(string, int, bool) tuple2 = RunCmdOutputEx("sfc.exe /verifyonly", 1800000, null, PercentReporter(percent, 0, 100));
			string text = (tuple2.Item1 ?? "").Replace("\0", "");
			RepairParsers.SfcState sfcState = RepairParsers.ClassifySfc(text, tuple2.Item2, tuple2.Item3);
			bool flag2 = sfcState == RepairParsers.SfcState.Clean;
			stringBuilder.AppendLine("\n=== 2. QUÉT TỆP HỆ THỐNG WINDOWS (SFC /verifyonly) ===");
			if (tuple2.Item3)
			{
				stringBuilder.AppendLine(L("✗ SFC quá thời gian (30 phút) — đã dừng, chưa xác định được.", "✗ SFC timed out (30 minutes) — stopped, undetermined."));
			}
			else
			{
				switch (sfcState)
				{
				case RepairParsers.SfcState.Corrupt:
					stringBuilder.AppendLine(L($"✗ SFC thấy tệp hệ thống hỏng (mã {tuple2.Item2}) — chạy SFC /scannow để sửa.", $"✗ SFC found corrupted system files (code {tuple2.Item2}) — run SFC /scannow to fix."));
					break;
				case RepairParsers.SfcState.Clean:
					stringBuilder.AppendLine(L("✓ SFC không thấy vi phạm toàn vẹn (mã 0).", "✓ SFC found no integrity violations (code 0)."));
					break;
				default:
					stringBuilder.AppendLine(L($"⚠ SFC chưa xác định được (mã {tuple2.Item2}, kết quả rỗng/không rõ) — chạy lại SFC /scannow nếu nghi ngờ.", $"⚠ SFC undetermined (code {tuple2.Item2}, empty/unclear output) — run SFC /scannow if in doubt."));
					break;
				}
			}
			if (!string.IsNullOrWhiteSpace(text))
			{
				stringBuilder.AppendLine(text.Trim());
			}
			return (flag & flag2, stringBuilder.ToString());
		});
	}

	public static async Task<(RepairParsers.RepairOutcome Outcome, string Log)> RunWindowsRepairAsync(IProgress<string> progress = null, IProgress<int> percent = null)
	{
		return await Task.Run(() =>
		{
			StringBuilder stringBuilder = new StringBuilder();
			progress?.Report(L("Bước 1/3: DISM RestoreHealth (có thể 10–30 phút, cần mạng nếu kho ảnh hỏng)...", "Step 1/3: DISM RestoreHealth (may take 10–30 minutes, needs internet if the image is damaged)..."));
			(string, int, bool) tuple = RunCmdOutputEx("dism.exe /Online /Cleanup-Image /RestoreHealth", 3600000, null, PercentReporter(percent, 0, 50));
			bool flag = tuple.Item2 == 3010;
			string text = "";
			if (!tuple.Item3)
			{
				(string, int, bool) tuple2 = RunCmdOutputEx("powershell -NoProfile -NonInteractive -Command \"(Repair-WindowsImage -Online -CheckHealth).ImageHealthState\"", 300000);
				if (!tuple2.Item3 && tuple2.Item2 == 0)
				{
					text = (tuple2.Item1 ?? "").Replace("\0", "").Trim();
				}
			}
			bool flag2 = !tuple.Item3 && ((tuple.Item2 == 0) | flag) && string.Equals(text, "Healthy", StringComparison.OrdinalIgnoreCase);
			stringBuilder.AppendLine(L("=== 1. DISM RestoreHealth ===", "=== 1. DISM RestoreHealth ==="));
			StringBuilder stringBuilder2 = stringBuilder;
			string value = (tuple.Item3 ? L("✗ DISM quá thời gian (60 phút) — đã dừng.", "✗ DISM timed out (60 minutes) — stopped.") : (flag2 ? L($"✓ Kho ảnh hệ thống: Healthy (mã {tuple.Item2}).", $"✓ Image store: Healthy (code {tuple.Item2}).") : L($"✗ DISM chưa sửa được kho ảnh (mã {tuple.Item2}, trạng thái: {((text.Length == 0) ? "?" : text)}). Kiểm tra mạng / Windows Update, hoặc dùng nguồn sửa từ bộ cài Windows chính hãng.", $"✗ DISM could not repair the image (code {tuple.Item2}, state: {((text.Length == 0) ? "?" : text)}). Check the network / Windows Update, or use genuine Windows setup media as the repair source.")));
			stringBuilder2.AppendLine(value);
			progress?.Report(L("Bước 2/3: SFC /scannow (5–20 phút)...", "Step 2/3: SFC /scannow (5–20 minutes)..."));
			(string, int, bool) tuple3 = RunCmdOutputEx("sfc.exe /scannow", 3600000, null, PercentReporter(percent, 50, 95));
			string text2 = (tuple3.Item1 ?? "").Replace("\0", "");
			RepairParsers.ScannowState scannowState = RepairParsers.ClassifyScannow(text2, tuple3.Item3);
			stringBuilder.AppendLine(L("\n=== 2. SFC /scannow ===", "\n=== 2. SFC /scannow ==="));
			StringBuilder stringBuilder3 = stringBuilder;
			stringBuilder3.AppendLine(scannowState switch
			{
				RepairParsers.ScannowState.Clean => L($"✓ Không có tệp hệ thống hỏng (mã {tuple3.Item2}).", $"✓ No corrupted system files (code {tuple3.Item2})."), 
				RepairParsers.ScannowState.Repaired => L($"✓ Đã sửa tệp hệ thống hỏng (mã {tuple3.Item2}).", $"✓ Corrupted system files were repaired (code {tuple3.Item2})."), 
				RepairParsers.ScannowState.Unrepaired => L($"✗ Còn tệp hỏng SFC không sửa được (mã {tuple3.Item2}) — xem %WinDir%\\Logs\\CBS\\CBS.log.", $"✗ Some corrupted files could not be fixed (code {tuple3.Item2}) — see %WinDir%\\Logs\\CBS\\CBS.log."), 
				RepairParsers.ScannowState.RebootPending => L($"⚠ Đang có sửa chữa chờ khởi động lại (mã {tuple3.Item2}) — khởi động lại rồi chạy lại.", $"⚠ A repair is pending a restart (code {tuple3.Item2}) — restart, then run again."), 
				RepairParsers.ScannowState.Failed => L($"✗ SFC không thực hiện được (mã {tuple3.Item2}).", $"✗ SFC could not run (code {tuple3.Item2})."), 
				_ => tuple3.Item3 ? L("✗ SFC quá thời gian (60 phút) — chưa xác định.", "✗ SFC timed out (60 minutes) — undetermined.") : L($"⚠ Chưa xác định được kết quả SFC (mã {tuple3.Item2}).", $"⚠ SFC result undetermined (code {tuple3.Item2})."), 
			});
			progress?.Report(L("Bước 3/3: Kiểm tra lại kho ảnh (DISM CheckHealth)...", "Step 3/3: Re-checking the image store (DISM CheckHealth)..."));
			(string, int, bool) tuple4 = RunCmdOutputEx("powershell -NoProfile -NonInteractive -Command \"(Repair-WindowsImage -Online -CheckHealth).ImageHealthState\"", 300000);
			string text3 = ((tuple4.Item3 || tuple4.Item2 != 0) ? null : (tuple4.Item1 ?? "").Replace("\0", "").Trim());
			stringBuilder.AppendLine(L("\n=== 3. Xác minh lại ===", "\n=== 3. Verification ==="));
			stringBuilder.AppendLine((text3 == null) ? L("⚠ Không đọc lại được trạng thái kho ảnh.", "⚠ Could not re-read the image state.") : L("Kho ảnh sau khi sửa: " + text3, "Image store after repair: " + text3));
			RepairParsers.RepairOutcome repairOutcome = RepairParsers.CombineRepair(flag2, flag, scannowState, text3);
			if (flag)
			{
				stringBuilder.AppendLine(L("⚠ Windows yêu cầu KHỞI ĐỘNG LẠI để hoàn tất sửa chữa.", "⚠ Windows requires a RESTART to finish the repair."));
			}
			stringBuilder3 = stringBuilder;
			stringBuilder3.Insert(0, repairOutcome switch
			{
				RepairParsers.RepairOutcome.Success => L("✓ Sửa Windows xong và đã xác minh.", "✓ Windows repair finished and verified."), 
				RepairParsers.RepairOutcome.RebootRequired => L("⚠ Đã sửa — cần khởi động lại để hoàn tất.", "⚠ Repaired — a restart is needed to finish."), 
				RepairParsers.RepairOutcome.Partial => L("⚠ Chỉ sửa được một phần / chưa xác minh đủ — xem từng bước.", "⚠ Only partly repaired / not fully verified — see each step."), 
				_ => L("✗ Sửa Windows không thành công.", "✗ Windows repair did not succeed."), 
			} + Environment.NewLine);
			if (!string.IsNullOrWhiteSpace(text2))
			{
				stringBuilder.AppendLine().AppendLine(text2.Trim());
			}
			return (outcome: repairOutcome, stringBuilder.ToString());
		});
	}

	public static async Task<BitLockerDriveInfo> GetBitLockerInfoAsync(string drive = "C:")
	{
		return await Task.Run(() =>
		{
			BitLockerDriveInfo bitLockerDriveInfo = new BitLockerDriveInfo
			{
				DriveLetter = drive
			};
			try
			{
				string text = RunCmdOutput("manage-bde -status " + drive);
				if (!string.IsNullOrWhiteSpace(text))
				{
					BitLockerStatus bitLockerStatus = BitLockerStatus.ParseManageBdeStatus(text);
					bitLockerDriveInfo.IsEncrypted = bitLockerStatus.IsEncrypted;
					if (bitLockerStatus.IsDecrypting)
					{
						bitLockerDriveInfo.ProtectionStatus = $"Đang GIẢI MÃ ({bitLockerStatus.PercentageEncrypted.GetValueOrDefault():0.#}% còn mã hóa)";
					}
					else if (bitLockerStatus.Conversion == BitLockerStatus.ConversionState.EncryptionInProgress)
					{
						bitLockerDriveInfo.ProtectionStatus = $"Đang MÃ HÓA ({bitLockerStatus.PercentageEncrypted.GetValueOrDefault():0.#}%)";
					}
					else if (bitLockerStatus.IsEncrypted && bitLockerStatus.ProtectionOn == true)
					{
						bitLockerDriveInfo.ProtectionStatus = "Đang BẬT (Được bảo vệ)";
					}
					else if (bitLockerStatus.IsEncrypted)
					{
						bitLockerDriveInfo.ProtectionStatus = "Đã mã hóa · đang TẠM DỪNG bảo vệ";
					}
					else if (bitLockerStatus.Conversion == BitLockerStatus.ConversionState.FullyDecrypted || bitLockerStatus.ProtectionOn == false)
					{
						bitLockerDriveInfo.ProtectionStatus = "Đã TẮT (Không mã hóa)";
					}
					else
					{
						bitLockerDriveInfo.ProtectionStatus = "Không đọc được trạng thái (cần quyền Administrator)";
					}
					if (bitLockerStatus.IsLocked == true)
					{
						bitLockerDriveInfo.ProtectionStatus = L("Ổ đang KHÓA (Locked) — nhập mã khôi phục 48 số để mở trước khi sửa. ", "Drive is LOCKED — enter the 48-digit recovery key to unlock before repair. ") + bitLockerDriveInfo.ProtectionStatus;
					}
					Match match = Regex.Match(text, "(?:Encryption Method|Phương thức mã hóa)\\s*:\\s*(.+)", RegexOptions.IgnoreCase);
					if (match.Success)
					{
						bitLockerDriveInfo.EncryptionMethod = match.Groups[1].Value.Trim();
					}
				}
				string text2 = RunCmdOutput("manage-bde -protectors -get " + drive);
				if (!string.IsNullOrWhiteSpace(text2))
				{
					Match match2 = Regex.Match(text2, "\\b(\\d{6}-\\d{6}-\\d{6}-\\d{6}-\\d{6}-\\d{6}-\\d{6}-\\d{6})\\b");
					if (match2.Success)
					{
						bitLockerDriveInfo.RecoveryKey = match2.Groups[1].Value.Trim();
					}
				}
			}
			catch (Exception ex)
			{
				bitLockerDriveInfo.ProtectionStatus = "Lỗi khi đọc: " + ex.Message;
			}
			return bitLockerDriveInfo;
		});
	}

	public static async Task<SystemTweaksState> GetSystemTweaksStateAsync()
	{
		return await Task.Run(() =>
		{
			SystemTweaksState systemTweaksState = new SystemTweaksState();
			try
			{
				using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32"))
				{
					systemTweaksState.IsClassicContextMenuEnabled = registryKey != null;
				}
				using (RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation"))
				{
					systemTweaksState.IsDualBootTimeFixEnabled = registryKey2?.GetValue("RealTimeIsUniversal") is int num && num == 1;
				}
				using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity"))
				{
					systemTweaksState.IsVbsDisabled = registryKey3?.GetValue("Enabled") is int num2 && num2 == 0;
				}
				using RegistryKey registryKey4 = Registry.CurrentUser.OpenSubKey("System\\GameConfigStore");
				systemTweaksState.IsGameDvrDisabled = registryKey4?.GetValue("GameDVR_Enabled") is int num3 && num3 == 0;
			}
			catch
			{
			}
			return systemTweaksState;
		});
	}

	public static async Task<string> SetClassicContextMenuStateAsync(bool enable)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (enable)
				{
					using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32"))
					{
						registryKey.SetValue("", "");
					}
					bool flag = RestartExplorer();
					return "✓ Đã BẬT Menu Chuột Phải kiểu Windows 10 đầy đủ (Đã khởi động lại Explorer để áp dụng)." + (flag ? "" : ("\n" + ExplorerManualHint()));
				}
				Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", throwOnMissingSubKey: false);
				bool flag2 = RestartExplorer();
				return "✓ Đã khôi phục Menu Chuột Phải mặc định của Windows 11." + (flag2 ? "" : ("\n" + ExplorerManualHint()));
			}
			catch (Exception ex)
			{
				return "Lỗi khi cấu hình Menu Chuột Phải: " + ex.Message;
			}
		});
	}

	public static async Task<string> SetDualBootTimeFixAsync(bool enable)
	{
		return await Task.Run(() =>
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation");
				if (enable)
				{
					registryKey.SetValue("RealTimeIsUniversal", 1, RegistryValueKind.DWord);
					return "✓ Đã BẬT sửa lỗi lệch giờ Dual Boot (Windows lưu giờ UTC trong BIOS giống Linux/macOS). Từ nay không còn bị lệch 7 tiếng!";
				}
				registryKey.DeleteValue("RealTimeIsUniversal", throwOnMissingValue: false);
				return "✓ Đã trả về chuẩn giờ mặc định của Windows (LocalTime).";
			}
			catch (Exception ex)
			{
				return "Lỗi cấu hình Dual Boot Time: " + ex.Message;
			}
		});
	}

	public static async Task<string> SetVbsStateAsync(bool disable)
	{
		return await Task.Run(() =>
		{
			try
			{
				bool flag = false;
				if (disable)
				{
					BackupHklmValues("Vbs", VbsValues);
				}
				else if (HasHklmBackup("Vbs") && RegInt(BackedUpValue("Vbs", 0), 1) != 0 && RegInt(BackedUpValue("Vbs", 1), 1) != 0)
				{
					flag = RestoreHklmValues("Vbs", VbsValues);
				}
				if (!disable)
				{
					DiscardHklmBackup("Vbs");
				}
				if (!flag)
				{
					using (RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity"))
					{
						registryKey.SetValue("Enabled", (!disable) ? 1 : 0, RegistryValueKind.DWord);
					}
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard");
					registryKey2.SetValue("EnableVirtualizationBasedSecurity", (!disable) ? 1 : 0, RegistryValueKind.DWord);
				}
				return disable ? "✓ Đã TẮT Cách ly lõi (VBS / Memory Integrity). Giúp tăng 5–15% FPS khi chơi game và giải phóng CPU! (Cần khởi động lại máy để có hiệu lực)" : "✓ Đã BẬT lại Cách ly lõi (VBS / Memory Integrity) bảo mật của Windows 11.";
			}
			catch (Exception ex)
			{
				return "Lỗi cấu hình VBS: " + ex.Message;
			}
		});
	}

	private static bool CA05OwnsGameDvrPolicy()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\CA05");
			return registryKey?.GetValue("GameDvrPolicyOwned") is int num && num == 1;
		}
		catch
		{
			return false;
		}
	}

	private static void SetGameDvrPolicyOwned(bool owned)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\CA05");
			if (owned)
			{
				registryKey.SetValue("GameDvrPolicyOwned", 1, RegistryValueKind.DWord);
			}
			else
			{
				registryKey.DeleteValue("GameDvrPolicyOwned", throwOnMissingValue: false);
			}
		}
		catch
		{
		}
	}

	public static async Task<string> SetGameDvrStateAsync(bool disable)
	{
		return await Task.Run(() =>
		{
			try
			{
				using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("System\\GameConfigStore"))
				{
					registryKey.SetValue("GameDVR_Enabled", (!disable) ? 1 : 0, RegistryValueKind.DWord);
				}
				using (RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR"))
				{
					registryKey2.SetValue("AppCaptureEnabled", (!disable) ? 1 : 0, RegistryValueKind.DWord);
				}
				try
				{
					if (disable)
					{
						using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR", writable: false))
						{
							if (registryKey3 != null && registryKey3.GetValue("AllowGameDVR") != null && !CA05OwnsGameDvrPolicy())
							{
								return L("⚠ Đã tắt Game DVR cho tài khoản này. Chính sách toàn máy (AllowGameDVR) do Group Policy/phần mềm khác đặt — CA05 giữ nguyên, không đè.", "⚠ Game DVR is off for this account. The machine-wide policy (AllowGameDVR) is set by Group Policy/another program — CA05 left it intact.");
							}
						}
						using (RegistryKey registryKey4 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR"))
						{
							registryKey4.SetValue("AllowGameDVR", 0, RegistryValueKind.DWord);
						}
						SetGameDvrPolicyOwned(owned: true);
					}
					else
					{
						object obj;
						using (RegistryKey registryKey5 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR", writable: false))
						{
							obj = registryKey5?.GetValue("AllowGameDVR");
						}
						switch (RepairParsers.DecideGameDvrUndo(CA05OwnsGameDvrPolicy(), obj))
						{
						case RepairParsers.GameDvrUndo.Delete:
						{
							using (RegistryKey registryKey6 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR", writable: true))
							{
								registryKey6?.DeleteValue("AllowGameDVR", throwOnMissingValue: false);
							}
							SetGameDvrPolicyOwned(owned: false);
							break;
						}
						case RepairParsers.GameDvrUndo.ClearFlagOnly:
							SetGameDvrPolicyOwned(owned: false);
							break;
						case RepairParsers.GameDvrUndo.Foreign:
							SetGameDvrPolicyOwned(owned: false);
							return L($"⚠ Đã bật lại Game DVR cho tài khoản này. Chính sách toàn máy AllowGameDVR đã bị đổi thành \"{obj}\" sau khi CA05 đặt — CA05 giữ nguyên, không gỡ.", $"⚠ Game DVR is back on for this account. The machine-wide AllowGameDVR policy was changed to \"{obj}\" after CA05 set it — CA05 left it intact.");
						case RepairParsers.GameDvrUndo.NotOwnedPresent:
							return L("⚠ Đã bật lại Game DVR cho tài khoản này. Chính sách toàn máy (AllowGameDVR) do Group Policy/phần mềm khác đặt — CA05 giữ nguyên, không gỡ.", "⚠ Game DVR is back on for this account. The machine-wide policy (AllowGameDVR) is set by Group Policy/another program — CA05 left it intact.");
						}
					}
				}
				catch (Exception ex) when (ex is UnauthorizedAccessException || ex is SecurityException)
				{
					return disable ? L("⚠ Đã tắt Game DVR cho tài khoản này, nhưng CHƯA đặt chính sách toàn máy (AllowGameDVR) — cần chạy CA05 bằng Administrator.", "⚠ Game DVR is off for this account, but the machine-wide policy (AllowGameDVR) was NOT set — run CA05 as Administrator.") : L("⚠ Đã bật lại Game DVR cho tài khoản này, nhưng CHƯA gỡ chính sách toàn máy (AllowGameDVR) — cần chạy CA05 bằng Administrator.", "⚠ Game DVR is back on for this account, but the machine-wide policy (AllowGameDVR) was NOT removed — run CA05 as Administrator.");
				}
				return disable ? L("✓ Đã TẮT Xbox Game DVR & Quay màn hình ngầm. Chống giật lag game và giảm tải ổ đĩa.", "✓ Xbox Game DVR & background recording are OFF. Reduces game stutter and disk load.") : L("✓ Đã bật lại Xbox Game DVR mặc định.", "✓ Xbox Game DVR is back to default (on).");
			}
			catch (Exception ex2)
			{
				return L("Lỗi cấu hình Game DVR: " + ex2.Message, "Game DVR configuration error: " + ex2.Message);
			}
		});
	}

	public static async Task<(List<BsodCrashItem> Items, bool MinidumpDenied)> GetRecentBsodCrashesAsync()
	{
		return await Task.Run(() =>
		{
			List<BsodCrashItem> list = new List<BsodCrashItem>();
			bool item = false;
			try
			{
				string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
				if (Directory.Exists(path))
				{
					foreach (FileInfo item2 in (from f in new DirectoryInfo(path).GetFiles("*.dmp")
						orderby f.LastWriteTime descending
						select f).Take(10))
					{
						BsodCrashItem bsodCrashItem = new BsodCrashItem
						{
							FileName = item2.Name,
							FilePath = item2.FullName,
							CrashTime = item2.LastWriteTime,
							BugCheckCode = ""
						};
						try
						{
							byte[] array = new byte[128];
							int num = 0;
							using (FileStream fileStream = new FileStream(item2.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
							{
								int num2;
								for (; num < array.Length; num += num2)
								{
									if ((num2 = fileStream.Read(array, num, array.Length - num)) <= 0)
									{
										break;
									}
								}
							}
							uint? num3 = ((num >= 64) ? RepairParsers.MinidumpBugCheck(array) : ((uint?)null));
							if (num3.HasValue)
							{
								bsodCrashItem.BugCheckCode = RepairParsers.FormatBugCheck(num3.Value);
								bsodCrashItem.CausedByDriver = RepairParsers.BugCheckName(num3.Value);
							}
						}
						catch
						{
						}
						if (string.IsNullOrWhiteSpace(bsodCrashItem.BugCheckCode) || bsodCrashItem.BugCheckCode.Length < 3)
						{
							bsodCrashItem.BugCheckCode = "BugCheck Minidump";
						}
						list.Add(bsodCrashItem);
					}
				}
			}
			catch (UnauthorizedAccessException)
			{
				item = true;
			}
			catch (SecurityException)
			{
				item = true;
			}
			catch
			{
			}
			try
			{
				if (list.Count == 0)
				{
					string[] array2 = (RunCmdOutput("powershell -NoProfile -Command \"Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-WER-SystemErrorReporting'; Id=1001} -MaxEvents 5 -ErrorAction SilentlyContinue | ForEach-Object { $_.TimeCreated.ToString('o') + '|' + $_.Properties[0].Value }\"", 20000) ?? "").Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
					foreach (string text in array2)
					{
						int num5 = text.IndexOf('|');
						if (num5 > 0)
						{
							DateTime.TryParse(text.Substring(0, num5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var result);
							Match match = Regex.Match(text.Substring(num5 + 1), "0x[0-9a-fA-F]+");
							uint result2 = 0u;
							bool flag = match.Success && uint.TryParse(match.Value.Substring(2), NumberStyles.HexNumber, null, out result2);
							list.Add(new BsodCrashItem
							{
								FileName = "Nhật ký hệ thống (BugCheck 1001)",
								FilePath = "Event Viewer → System",
								CrashTime = ((result == default(DateTime)) ? DateTime.Now : result.ToLocalTime()),
								BugCheckCode = (flag ? RepairParsers.FormatBugCheck(result2) : "BugCheck"),
								CausedByDriver = (flag ? RepairParsers.BugCheckName(result2) : "")
							});
						}
					}
				}
			}
			catch
			{
			}
			return (list: list, denied: item);
		});
	}

	private static bool Netsh(string args, int timeoutMs = 15000)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return false;
			}
			process.OutputDataReceived += (object o, DataReceivedEventArgs e) =>
			{
			};
			process.ErrorDataReceived += (object o, DataReceivedEventArgs e) =>
			{
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return false;
			}
			return process.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}

	private static int RegInt(object v, int fallback = 0)
	{
		try
		{
			return (v == null) ? fallback : Convert.ToInt32(v);
		}
		catch
		{
			return fallback;
		}
	}

	private static void BackupHklmValues(string feature, (string Path, string Name)[] values)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, writable: true);
			if (registryKey == null || RegInt(registryKey.GetValue("Captured")) == 1)
			{
				return;
			}
			for (int i = 0; i < values.Length; i++)
			{
				object obj = null;
				RegistryValueKind registryValueKind = RegistryValueKind.DWord;
				using (RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey(values[i].Path, writable: false))
				{
					obj = registryKey2?.GetValue(values[i].Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
					if (obj != null)
					{
						registryValueKind = registryKey2.GetValueKind(values[i].Name);
					}
				}
				registryKey.SetValue(i + ".Exists", (obj != null) ? 1 : 0, RegistryValueKind.DWord);
				if (obj != null)
				{
					registryKey.SetValue(i + ".Kind", (int)registryValueKind, RegistryValueKind.DWord);
					registryKey.SetValue(i + ".Value", obj, registryValueKind);
				}
			}
			registryKey.SetValue("Captured", 1, RegistryValueKind.DWord);
		}
		catch
		{
		}
	}

	private static object BackedUpValue(string feature, int index)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, writable: false);
			if (registryKey == null || RegInt(registryKey.GetValue("Captured")) != 1)
			{
				return null;
			}
			return (RegInt(registryKey.GetValue(index + ".Exists")) == 1) ? registryKey.GetValue(index + ".Value") : null;
		}
		catch
		{
			return null;
		}
	}

	private static bool HasHklmBackup(string feature)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, writable: false);
			return registryKey != null && RegInt(registryKey.GetValue("Captured")) == 1;
		}
		catch
		{
			return false;
		}
	}

	private static bool RestoreHklmValues(string feature, (string Path, string Name)[] values, ICollection<int> skipIndex = null)
	{
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, writable: false))
		{
			if (registryKey == null || RegInt(registryKey.GetValue("Captured")) != 1)
			{
				return false;
			}
			for (int i = 0; i < values.Length; i++)
			{
				if (skipIndex != null && skipIndex.Contains(i))
				{
					continue;
				}
				(string Path, string Name) tuple = values[i];
				string item = tuple.Path;
				string item2 = tuple.Name;
				object value = registryKey.GetValue(i + ".Value");
				if (RegInt(registryKey.GetValue(i + ".Exists")) == 1 && value != null)
				{
					RegistryValueKind valueKind = (RegistryValueKind)RegInt(registryKey.GetValue(i + ".Kind"), 4);
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(item, writable: true);
					registryKey2.SetValue(item2, value, valueKind);
				}
				else
				{
					using RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey(item, writable: true);
					registryKey3?.DeleteValue(item2, throwOnMissingValue: false);
				}
			}
		}
		try
		{
			Registry.LocalMachine.DeleteSubKeyTree("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, throwOnMissingSubKey: false);
		}
		catch
		{
		}
		return true;
	}

	private static void DiscardHklmBackup(string feature)
	{
		try
		{
			Registry.LocalMachine.DeleteSubKeyTree("SOFTWARE\\HNQA\\LapCheck\\RepairBackup\\" + feature, throwOnMissingSubKey: false);
		}
		catch
		{
		}
	}

	private static string ScStartMode(int start)
	{
		return start switch
		{
			0 => "boot", 
			1 => "system", 
			4 => "disabled", 
			2 => "auto", 
			_ => "demand", 
		};
	}

	internal static (string Output, int ExitCode) RunSystemExe(string exeName, string args, int timeoutMs = 60000)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exeName), args ?? "")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = OemEncoding(),
				StandardErrorEncoding = OemEncoding()
			});
			if (process == null)
			{
				return (Output: "", ExitCode: -1);
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemRepair.RunSystemExe.kill", ex);
				}
				return (Output: "", ExitCode: -1);
			}
			return (Output: task.Wait(3000) ? (task.Result ?? "") : "", ExitCode: process.ExitCode);
		}
		catch (Exception ex2)
		{
			Diag.Silent("SystemRepair.RunSystemExe." + exeName, ex2);
			return (Output: "", ExitCode: -1);
		}
	}

	private static Encoding OemEncoding()
	{
		return ProcUtil.OemEncoding();
	}

	private static int RunCmdExit(string command, int timeoutMs = 60000)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c " + command)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = Environment.SystemDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return -1;
			}
			process.OutputDataReceived += (object o, DataReceivedEventArgs e) =>
			{
			};
			process.ErrorDataReceived += (object o, DataReceivedEventArgs e) =>
			{
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return -1;
			}
			return process.ExitCode;
		}
		catch
		{
			return -1;
		}
	}

	private static void RunCmd(string command)
	{
		RunCmdOutput(command);
	}

	private static string RunCmdOutput(string command, int timeoutMs = 15000, IDictionary<string, string> env = null)
	{
		return RunCmdOutputEx(command, timeoutMs, env).Output;
	}

	private static Action<string> PercentReporter(IProgress<int> percent, int from, int to)
	{
		if (percent == null)
		{
			return null;
		}
		int last = -1;
		return (string line) =>
		{
			double? num = RepairProgressParser.ParsePercent(line);
			if (num.HasValue)
			{
				int num2 = RepairProgressParser.MapToOverall(num.Value, from, to);
				if (num2 != last)
				{
					last = num2;
					percent.Report(num2);
				}
			}
		};
	}

	private static (string Output, int ExitCode, bool TimedOut) RunCmdOutputEx(string command, int timeoutMs = 15000, IDictionary<string, string> env = null, Action<string> onLine = null)
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ((env != null) ? "/v:on " : "") + "/c chcp 65001 >nul & " + command)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = Environment.SystemDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			};
			if (env != null)
			{
				foreach (KeyValuePair<string, string> item2 in env)
				{
					processStartInfo.Environment[item2.Key] = item2.Value;
				}
			}
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return (Output: "", ExitCode: -1, TimedOut: false);
			}
			StringBuilder sb = new StringBuilder();
			process.OutputDataReceived += (object o, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					lock (sb)
					{
						sb.AppendLine(e.Data);
					}
					if (onLine != null)
					{
						try
						{
							onLine(e.Data);
						}
						catch (Exception)
						{
						}
					}
				}
			};
			process.ErrorDataReceived += (object o, DataReceivedEventArgs e) =>
			{
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			bool flag = !process.WaitForExit(timeoutMs);
			int item = -1;
			if (flag)
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
			}
			else
			{
				process.WaitForExit();
				item = process.ExitCode;
			}
			lock (sb)
			{
				return (Output: sb.ToString(), ExitCode: item, TimedOut: flag);
			}
		}
		catch
		{
			return (Output: "", ExitCode: -1, TimedOut: false);
		}
	}

	public static string GetVnTimeSummary()
	{
		try
		{
			TimeZoneInfo local = TimeZoneInfo.Local;
			return ((local.Id == "SE Asia Standard Time" || local.BaseUtcOffset == TimeSpan.FromHours(7)) ? "Đúng múi giờ VN (UTC+7)" : ("Sai múi giờ: " + local.DisplayName.Split(')')[0].TrimStart('('))) + " · " + DateTime.Now.ToString("HH:mm:ss dd/MM");
		}
		catch
		{
			return "Không đọc được múi giờ";
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetSystemTime(ref SYSTEMTIME st);

	private static DateTime? QueryNtpUtc(string host, int timeoutMs = 2500)
	{
		try
		{
			byte[] array = new byte[48];
			array[0] = 27;
			using UdpClient udpClient = new UdpClient();
			udpClient.Client.ReceiveTimeout = timeoutMs;
			udpClient.Client.SendTimeout = timeoutMs;
			udpClient.Connect(host, 123);
			DateTime utcNow = DateTime.UtcNow;
			udpClient.Send(array, array.Length);
			IPEndPoint remoteEP = null;
			byte[] array2 = udpClient.Receive(ref remoteEP);
			TimeSpan timeSpan = DateTime.UtcNow - utcNow;
			if (array2.Length < 48)
			{
				return null;
			}
			ulong num = ((ulong)array2[40] << 24) | ((ulong)array2[41] << 16) | ((ulong)array2[42] << 8) | array2[43];
			ulong num2 = ((ulong)array2[44] << 24) | ((ulong)array2[45] << 16) | ((ulong)array2[46] << 8) | array2[47];
			if (num == 0L)
			{
				return null;
			}
			double value = (double)num2 * 1000.0 / 4294967296.0;
			return new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(num).AddMilliseconds(value) + TimeSpan.FromTicks(timeSpan.Ticks / 2);
		}
		catch
		{
			return null;
		}
	}

	private static DateTime? QueryHttpUtc()
	{
		string[] array = new string[3] { "https://www.cloudflare.com", "https://www.google.com", "https://www.microsoft.com" };
		foreach (string requestUri in array)
		{
			try
			{
				using HttpClient httpClient = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(5L)
				};
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Head, requestUri);
				using HttpResponseMessage httpResponseMessage = httpClient.SendAsync(request).GetAwaiter().GetResult();
				if (httpResponseMessage.Headers.Date.HasValue)
				{
					return httpResponseMessage.Headers.Date.Value.UtcDateTime;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static bool RestoreTimeZoneAutoUpdate()
	{
		object obj = BackedUpValue("TzAutoUpdate", 0);
		if (!HasHklmBackup("TzAutoUpdate"))
		{
			return false;
		}
		if (obj != null)
		{
			RunCmdOutput("sc config tzautoupdate start= " + ScStartMode(RegInt(obj, 3)), 10000);
		}
		DiscardHklmBackup("TzAutoUpdate");
		return true;
	}

	public static async Task<VnTimeResult> SyncVietnamTimeAsync()
	{
		return await Task.Run(() =>
		{
			VnTimeResult vnTimeResult = new VnTimeResult();
			StringBuilder stringBuilder = new StringBuilder();
			try
			{
				RunCmdOutput("tzutil /s \"SE Asia Standard Time\"", 10000);
				BackupHklmValues("TzAutoUpdate", TzAutoUpdateValues);
				try
				{
					using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\tzautoupdate", writable: true);
					registryKey?.SetValue("Start", 4, RegistryValueKind.DWord);
				}
				catch
				{
				}
				try
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Services\\W32Time\\Parameters");
					registryKey2.SetValue("Type", "NTP", RegistryValueKind.String);
				}
				catch
				{
				}
				try
				{
					using RegistryKey registryKey3 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Services\\W32Time\\TimeProviders\\NtpClient");
					registryKey3.SetValue("SpecialPollInterval", 3600, RegistryValueKind.DWord);
				}
				catch
				{
				}
				TimeZoneInfo.ClearCachedData();
				bool flag = TimeZoneInfo.Local.BaseUtcOffset == TimeSpan.FromHours(7);
				stringBuilder.AppendLine(flag ? "✓ Múi giờ: (UTC+07:00) Bangkok, Hà Nội, Jakarta" : "⚠ Chưa đặt được múi giờ (cần chạy quyền Administrator)");
				RunCmdOutput("sc config w32time start= auto", 10000);
				RunCmdOutput("net start w32time");
				RunCmdOutput("w32tm /config /manualpeerlist:\"time.cloudflare.com,0x9 time.google.com,0x9 vn.pool.ntp.org,0x9 time.windows.com,0x9 time.nist.gov,0x9\" /syncfromflags:manual /reliable:yes /update");
				RunCmdOutput("w32tm /resync /force", 20000);
				DateTime? dateTime = null;
				string value = "";
				string[] ntpHosts = NtpHosts;
				foreach (string text in ntpHosts)
				{
					dateTime = QueryNtpUtc(text);
					if (dateTime.HasValue)
					{
						value = text;
						break;
					}
				}
				if (!dateTime.HasValue)
				{
					dateTime = QueryHttpUtc();
					if (dateTime.HasValue)
					{
						value = "HTTPS (UDP 123 bị chặn)";
					}
				}
				if (!dateTime.HasValue)
				{
					stringBuilder.AppendLine("⚠ Không kết nối được máy chủ giờ nào – kiểm tra Internet/tường lửa rồi thử lại.");
					vnTimeResult.Ok = false;
				}
				else
				{
					double num = Math.Abs((DateTime.UtcNow - dateTime.Value).TotalSeconds);
					if (num > 2.0)
					{
						DateTime value2 = dateTime.Value;
						SYSTEMTIME st = new SYSTEMTIME
						{
							Year = (ushort)value2.Year,
							Month = (ushort)value2.Month,
							Day = (ushort)value2.Day,
							Hour = (ushort)value2.Hour,
							Minute = (ushort)value2.Minute,
							Second = (ushort)value2.Second,
							Milliseconds = (ushort)value2.Millisecond
						};
						bool flag2 = SetSystemTime(ref st);
						stringBuilder.AppendLine(flag2 ? $"✓ Đã chỉnh đồng hồ (lệch {num:0.#} giây) theo {value}" : $"⚠ Lệch {num:0.#} giây nhưng không ghi được giờ (cần quyền Administrator)");
						vnTimeResult.Ok = flag2 & flag;
					}
					else
					{
						StringBuilder stringBuilder2 = stringBuilder;
						StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(35, 2, stringBuilder2);
						handler.AppendLiteral("✓ Giờ đã chuẩn (lệch ");
						handler.AppendFormatted(num, "0.#");
						handler.AppendLiteral(" giây so với ");
						handler.AppendFormatted(value);
						handler.AppendLiteral(")");
						stringBuilder2.AppendLine(ref handler);
						vnTimeResult.Ok = flag;
					}
				}
				stringBuilder.AppendLine("\ud83d\udd52 Giờ Việt Nam hiện tại: " + DateTime.Now.ToString("HH:mm:ss dd/MM/yyyy"));
			}
			catch (Exception ex)
			{
				stringBuilder.AppendLine("Lỗi đồng bộ giờ: " + ex.Message);
				vnTimeResult.Ok = false;
			}
			vnTimeResult.Report = stringBuilder.ToString().TrimEnd();
			return vnTimeResult;
		});
	}
}
