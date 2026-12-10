using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace SysInfoWpf.Services.NewPc;

public sealed class VnTimeEnv : IVnTimeEnv
{
	private struct SYSTEMTIME
	{
		public ushort wYear;

		public ushort wMonth;

		public ushort wDayOfWeek;

		public ushort wDay;

		public ushort wHour;

		public ushort wMinute;

		public ushort wSecond;

		public ushort wMilliseconds;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DYNAMIC_TIME_ZONE_INFORMATION
	{
		public int Bias;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string StandardName;

		public SYSTEMTIME StandardDate;

		public int StandardBias;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string DaylightName;

		public SYSTEMTIME DaylightDate;

		public int DaylightBias;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string TimeZoneKeyName;

		[MarshalAs(UnmanagedType.U1)]
		public bool DynamicDaylightTimeDisabled;
	}

	private struct LUID
	{
		public uint Low;

		public int High;
	}

	private struct TOKEN_PRIVILEGES
	{
		public int Count;

		public LUID Luid;

		public int Attr;
	}

	private const string TzInfoKey = "SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation";

	private const string TzDbKey = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Time Zones\\";

	private const string AutoTzKey = "SYSTEM\\CurrentControlSet\\Services\\tzautoupdate";

	private static readonly string[] NtpHosts = new string[5] { "time.windows.com", "time.google.com", "time.cloudflare.com", "vn.pool.ntp.org", "asia.pool.ntp.org" };

	private static readonly string[] HttpUrls = new string[3] { "http://www.msftconnecttest.com/connecttest.txt", "http://www.google.com/generate_204", "http://cp.cloudflare.com/generate_204" };

	private static readonly string[] HttpsUrls = new string[3] { "https://www.microsoft.com", "https://www.google.com", "https://www.cloudflare.com" };

	public bool IsAdmin => ElevationService.IsElevated;

	public bool Quick { get; init; }

	public DateTime UtcNow => DateTime.UtcNow;

	public string LiveTimeZoneId()
	{
		try
		{
			TimeZoneInfo.ClearCachedData();
			return TimeZoneInfo.Local.Id;
		}
		catch
		{
			return "";
		}
	}

	public string RegistryTimeZoneId()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation");
			return ((registryKey?.GetValue("TimeZoneKeyName") as string) ?? "").TrimEnd('\0');
		}
		catch
		{
			return "";
		}
	}

	public bool AutoTimeZoneOn()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\tzautoupdate");
			return registryKey?.GetValue("Start") is int num && num != 4;
		}
		catch
		{
			return false;
		}
	}

	public bool DisableAutoTimeZone()
	{
		try
		{
			Run("sc.exe", "stop tzautoupdate", 8000);
			Run("sc.exe", "config tzautoupdate start= disabled", 8000);
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\tzautoupdate", writable: true))
			{
				registryKey?.SetValue("Start", 4, RegistryValueKind.DWord);
			}
			return !AutoTimeZoneOn();
		}
		catch (Exception ex)
		{
			Diag.Silent("VnTime.AutoTz", ex);
			return false;
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetDynamicTimeZoneInformation(ref DYNAMIC_TIME_ZONE_INFORMATION tz);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetSystemTime(ref SYSTEMTIME st);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, int access, out nint token);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool LookupPrivilegeValue(string system, string name, out LUID luid);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TOKEN_PRIVILEGES state, int len, nint prev, nint retLen);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	private static bool EnablePrivilege(string name)
	{
		if (!OpenProcessToken(GetCurrentProcess(), 40, out var token))
		{
			return false;
		}
		try
		{
			if (!LookupPrivilegeValue(null, name, out var luid))
			{
				return false;
			}
			TOKEN_PRIVILEGES state = new TOKEN_PRIVILEGES
			{
				Count = 1,
				Luid = luid,
				Attr = 2
			};
			return AdjustTokenPrivileges(token, disableAll: false, ref state, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
		}
		finally
		{
			CloseHandle(token);
		}
	}

	private static bool ReadTzDb(string id, out byte[] tzi, out string std, out string dlt)
	{
		tzi = null;
		std = (dlt = "");
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Time Zones\\" + id);
		if (registryKey == null)
		{
			return false;
		}
		tzi = registryKey.GetValue("TZI") as byte[];
		std = (registryKey.GetValue("MUI_Std") as string) ?? (registryKey.GetValue("Std") as string) ?? "";
		dlt = (registryKey.GetValue("MUI_Dlt") as string) ?? (registryKey.GetValue("Dlt") as string) ?? "";
		return tzi != null && tzi.Length >= 44;
	}

	private static SYSTEMTIME St(byte[] b, int o)
	{
		return new SYSTEMTIME
		{
			wYear = BitConverter.ToUInt16(b, o),
			wMonth = BitConverter.ToUInt16(b, o + 2),
			wDayOfWeek = BitConverter.ToUInt16(b, o + 4),
			wDay = BitConverter.ToUInt16(b, o + 6),
			wHour = BitConverter.ToUInt16(b, o + 8),
			wMinute = BitConverter.ToUInt16(b, o + 10),
			wSecond = BitConverter.ToUInt16(b, o + 12),
			wMilliseconds = BitConverter.ToUInt16(b, o + 14)
		};
	}

	public bool SetTimeZoneApi(string id)
	{
		try
		{
			if (!ReadTzDb(id, out var tzi, out var std, out var dlt))
			{
				return false;
			}
			EnablePrivilege("SeTimeZonePrivilege");
			DYNAMIC_TIME_ZONE_INFORMATION tz = new DYNAMIC_TIME_ZONE_INFORMATION
			{
				Bias = BitConverter.ToInt32(tzi, 0),
				StandardBias = BitConverter.ToInt32(tzi, 4),
				DaylightBias = BitConverter.ToInt32(tzi, 8),
				StandardDate = St(tzi, 12),
				DaylightDate = St(tzi, 28),
				StandardName = Trunc(std, 31),
				DaylightName = Trunc(dlt, 31),
				TimeZoneKeyName = id,
				DynamicDaylightTimeDisabled = false
			};
			bool flag = SetDynamicTimeZoneInformation(ref tz);
			if (!flag)
			{
				Diag.Log("VnTime", "Warn", "SetDynamicTimeZoneInformation err=" + Marshal.GetLastWin32Error());
			}
			return flag;
		}
		catch (Exception ex)
		{
			Diag.Silent("VnTime.Api", ex);
			return false;
		}
	}

	private static string Trunc(string s, int n)
	{
		if (s.Length <= n)
		{
			return s;
		}
		return s.Substring(0, n);
	}

	public bool SetTimeZoneTzutil(string id)
	{
		try
		{
			return Run(Path.Combine(Environment.SystemDirectory, "tzutil.exe"), "/s \"" + id + "\"", 10000) == 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("VnTime.Tzutil", ex);
			return false;
		}
	}

	public bool SetTimeZoneRegistry(string id)
	{
		try
		{
			if (!ReadTzDb(id, out var tzi, out var std, out var dlt))
			{
				return false;
			}
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation");
			int num = BitConverter.ToInt32(tzi, 0);
			registryKey.SetValue("Bias", num, RegistryValueKind.DWord);
			registryKey.SetValue("ActiveTimeBias", num, RegistryValueKind.DWord);
			registryKey.SetValue("StandardBias", BitConverter.ToInt32(tzi, 4), RegistryValueKind.DWord);
			registryKey.SetValue("DaylightBias", BitConverter.ToInt32(tzi, 8), RegistryValueKind.DWord);
			registryKey.SetValue("StandardStart", tzi[12..28], RegistryValueKind.Binary);
			registryKey.SetValue("DaylightStart", tzi[28..44], RegistryValueKind.Binary);
			registryKey.SetValue("StandardName", std, RegistryValueKind.String);
			registryKey.SetValue("DaylightName", dlt, RegistryValueKind.String);
			registryKey.SetValue("TimeZoneKeyName", id, RegistryValueKind.String);
			registryKey.SetValue("DynamicDaylightTimeDisabled", 0, RegistryValueKind.DWord);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("VnTime.Registry", ex);
			return false;
		}
	}

	public void EnsureTimeService()
	{
		Run("sc.exe", "config w32time start= auto", 8000);
		Run("net.exe", "start w32time", 15000);
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Services\\W32Time\\Parameters");
			registryKey.SetValue("Type", "NTP", RegistryValueKind.String);
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Services\\W32Time\\TimeProviders\\NtpClient");
			registryKey2.SetValue("SpecialPollInterval", 3600, RegistryValueKind.DWord);
		}
		catch
		{
		}
		Run("w32tm.exe", "/config /manualpeerlist:\"time.windows.com,0x9 time.google.com,0x9 time.cloudflare.com,0x9 vn.pool.ntp.org,0x9 asia.pool.ntp.org,0x9\" /syncfromflags:manual /update", 15000);
		Run("w32tm.exe", "/resync /force", 20000);
	}

	public (DateTime Utc, string Source)? NetworkUtc()
	{
		string[] array = (Quick ? NtpHosts[..2] : NtpHosts);
		foreach (string text in array)
		{
			DateTime? dateTime = Ntp(text, Quick ? 1500 : 2500);
			if (dateTime.HasValue)
			{
				DateTime valueOrDefault = dateTime.GetValueOrDefault();
				if (VnTimeLogic.Plausible(valueOrDefault))
				{
					return (valueOrDefault, "NTP " + text);
				}
			}
		}
		List<(double, string)> list = new List<(double, string)>();
		array = HttpUrls;
		foreach (string text2 in array)
		{
			DateTime? dateTime = HttpDate(text2, tls: false);
			if (dateTime.HasValue)
			{
				DateTime valueOrDefault2 = dateTime.GetValueOrDefault();
				if (VnTimeLogic.Plausible(valueOrDefault2))
				{
					list.Add(((valueOrDefault2 - DateTime.UtcNow).TotalSeconds, "HTTP " + new Uri(text2).Host));
				}
			}
		}
		if (!Quick && !VnTimeLogic.Consensus(list.Select(((double Off, string Src) o) => o.Off)).HasValue)
		{
			array = HttpsUrls;
			foreach (string text3 in array)
			{
				DateTime? dateTime = HttpDate(text3, tls: true);
				if (dateTime.HasValue)
				{
					DateTime valueOrDefault3 = dateTime.GetValueOrDefault();
					if (VnTimeLogic.Plausible(valueOrDefault3))
					{
						list.Add(((valueOrDefault3 - DateTime.UtcNow).TotalSeconds, "HTTPS " + new Uri(text3).Host));
					}
				}
			}
		}
		double? num = VnTimeLogic.Consensus(list.Select(((double Off, string Src) o) => o.Off));
		if (num.HasValue)
		{
			double c = num.GetValueOrDefault();
			string item = list.OrderBy(((double Off, string Src) o) => Math.Abs(o.Off - c)).First().Item2;
			int num2 = Enumerable.Count(list, ((double Off, string Src) o) => Math.Abs(o.Off - c) <= 120.0);
			return (DateTime.UtcNow.AddSeconds(c), $"{item} (+{num2 - 1})");
		}
		return null;
	}

	private static DateTime? Ntp(string host, int timeoutMs)
	{
		try
		{
			byte[] array = new byte[48];
			array[0] = 27;
			using UdpClient udpClient = new UdpClient();
			udpClient.Client.ReceiveTimeout = timeoutMs;
			udpClient.Client.SendTimeout = timeoutMs;
			udpClient.Connect(host, 123);
			Stopwatch stopwatch = Stopwatch.StartNew();
			udpClient.Send(array, array.Length);
			IPEndPoint remoteEP = null;
			byte[] array2 = udpClient.Receive(ref remoteEP);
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
			return new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(num).AddMilliseconds((double)num2 * 1000.0 / 4294967296.0) + TimeSpan.FromTicks(stopwatch.Elapsed.Ticks / 2);
		}
		catch
		{
			return null;
		}
	}

	private static DateTime? HttpDate(string url, bool tls)
	{
		try
		{
			using HttpClientHandler httpClientHandler = new HttpClientHandler();
			if (tls)
			{
				httpClientHandler.ServerCertificateCustomValidationCallback = (HttpRequestMessage _, X509Certificate2? __, X509Chain? ___, SslPolicyErrors ____) => true;
			}
			using HttpClient httpClient = new HttpClient(httpClientHandler)
			{
				Timeout = TimeSpan.FromSeconds(5L)
			};
			httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CA05-Time/1");
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Head, url);
			using HttpResponseMessage httpResponseMessage = httpClient.SendAsync(request).GetAwaiter().GetResult();
			return httpResponseMessage.Headers.Date?.UtcDateTime;
		}
		catch
		{
			return null;
		}
	}

	public bool SetSystemUtc(DateTime u)
	{
		try
		{
			EnablePrivilege("SeSystemtimePrivilege");
			SYSTEMTIME st = new SYSTEMTIME
			{
				wYear = (ushort)u.Year,
				wMonth = (ushort)u.Month,
				wDay = (ushort)u.Day,
				wHour = (ushort)u.Hour,
				wMinute = (ushort)u.Minute,
				wSecond = (ushort)u.Second,
				wMilliseconds = (ushort)u.Millisecond
			};
			return SetSystemTime(ref st);
		}
		catch (Exception ex)
		{
			Diag.Silent("VnTime.SetClock", ex);
			return false;
		}
	}

	private static int Run(string exe, string args, int timeoutMs)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(exe, args)
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return -1;
			}
			process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill();
				}
				catch
				{
				}
				return -2;
			}
			return process.ExitCode;
		}
		catch
		{
			return -1;
		}
	}

	public static (string LiveTz, bool AutoTz, double? Drift) Probe()
	{
		VnTimeEnv vnTimeEnv = new VnTimeEnv
		{
			Quick = true
		};
		(DateTime, string)? tuple = vnTimeEnv.NetworkUtc();
		return (LiveTz: vnTimeEnv.LiveTimeZoneId(), AutoTz: vnTimeEnv.AutoTimeZoneOn(), Drift: (!tuple.HasValue) ? ((double?)null) : new double?((DateTime.UtcNow - tuple.Value.Item1).TotalSeconds));
	}
}
