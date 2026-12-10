using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class DriverStoreService
{
	public sealed class DriverEntry
	{
		public string Oem;

		public string Original;

		public string Provider;

		public string Class;

		public string Version;

		public string Display => (string.IsNullOrWhiteSpace(Provider) ? "" : (Provider + " · ")) + (string.IsNullOrWhiteSpace(Class) ? (Original ?? Oem) : Class);

		public string Sub => Oem + (string.IsNullOrWhiteSpace(Original) ? "" : ("  ·  " + Original)) + (string.IsNullOrWhiteSpace(Version) ? "" : ("  ·  " + Version));
	}

	public static string QuickGroup(string driverClass)
	{
		string c = driverClass ?? "";
		if (Has(new string[3] { "Display", "Monitor", "ComputeAccelerator" }))
		{
			return "display";
		}
		if (Has(new string[4] { "Net", "NetService", "NetClient", "NetTrans" }))
		{
			return "network";
		}
		if (Has(new string[4] { "Media", "AudioProcessingObject", "AudioEndpoint", "SoftwareComponent" }))
		{
			return "audio";
		}
		if (Has(new string[1] { "Bluetooth" }))
		{
			return "bluetooth";
		}
		if (Has(new string[6] { "HDC", "SCSIAdapter", "DiskDrive", "Volume", "USB", "Extension" }))
		{
			return "storage";
		}
		if (Has(new string[5] { "System", "Firmware", "SoftwareDevice", "SecurityDevices", "Sensor" }))
		{
			return "system";
		}
		return null;
		bool Has(params string[] names)
		{
			return names.Any((string n) => c.Equals(n, StringComparison.OrdinalIgnoreCase));
		}
	}

	private static (DateTime Date, Version Ver) ParseVersion(string text)
	{
		string[] array = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
		DateTime.TryParse((array.Length != 0) ? array[0] : "", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result);
		Version.TryParse((array.Length > 1) ? array[1] : "", out Version result2);
		return (Date: result, Ver: result2 ?? new Version(0, 0));
	}

	public static HashSet<int> LatestPerDriver(IList<DriverEntry> drivers)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < drivers.Count; i++)
		{
			string key = (drivers[i].Original ?? drivers[i].Oem) + "|" + drivers[i].Provider;
			if (!dictionary.TryGetValue(key, out var value))
			{
				dictionary[key] = i;
				continue;
			}
			var (dateTime, version) = ParseVersion(drivers[i].Version);
			var (dateTime2, version2) = ParseVersion(drivers[value].Version);
			if (dateTime > dateTime2 || (dateTime == dateTime2 && version > version2))
			{
				dictionary[key] = i;
			}
		}
		return new HashSet<int>(dictionary.Values);
	}

	public static string SafeFolderName(string name, string fallback)
	{
		string text = new string((name ?? "").Select((char ch) => (!Path.GetInvalidFileNameChars().Contains(ch)) ? ch : '_').ToArray()).Trim().TrimEnd('.');
		if (text.Length != 0 && !(text == ".."))
		{
			return text;
		}
		return fallback;
	}

	public static string BackupTargetFolder(string root, DriverEntry d, bool byDate, bool byClass, bool byProvider, DateTime now)
	{
		string text = root;
		if (byDate)
		{
			text = Path.Combine(text, "Driver_" + now.ToString("yyyy-MM-dd_HHmm"));
		}
		if (byClass)
		{
			text = Path.Combine(text, SafeFolderName(d.Class, "Other"));
		}
		if (byProvider)
		{
			text = Path.Combine(text, SafeFolderName(d.Provider, "Unknown"));
		}
		return text;
	}

	public static List<DriverEntry> EnumThirdPartyDrivers()
	{
		List<DriverEntry> list = new List<DriverEntry>();
		string text = RunCapture("pnputil.exe", "/enum-drivers");
		if (string.IsNullOrWhiteSpace(text))
		{
			return list;
		}
		DriverEntry driverEntry = null;
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].TrimEnd();
			int num = text2.IndexOf(':');
			if (num <= 0)
			{
				if (string.IsNullOrWhiteSpace(text2) && driverEntry != null && !string.IsNullOrEmpty(driverEntry.Oem))
				{
					list.Add(driverEntry);
					driverEntry = null;
				}
				continue;
			}
			string text3 = text2.Substring(0, num).Trim();
			string text4 = text2.Substring(num + 1).Trim();
			if (text3.IndexOf("Published Name", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("Tên đã phát hành", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (driverEntry != null && !string.IsNullOrEmpty(driverEntry.Oem))
				{
					list.Add(driverEntry);
				}
				driverEntry = new DriverEntry
				{
					Oem = text4
				};
			}
			else if (driverEntry != null)
			{
				if (text3.IndexOf("Original Name", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("Tên gốc", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					driverEntry.Original = text4;
				}
				else if (text3.IndexOf("Provider", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("Nhà cung cấp", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					driverEntry.Provider = text4;
				}
				else if (text3.IndexOf("Class Name", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("Tên lớp", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					driverEntry.Class = text4;
				}
				else if (text3.IndexOf("Driver Version", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("Phiên bản", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					driverEntry.Version = text4;
				}
			}
		}
		if (driverEntry != null && !string.IsNullOrEmpty(driverEntry.Oem))
		{
			list.Add(driverEntry);
		}
		list.Sort((DriverEntry a, DriverEntry b) => string.Compare(a.Class + a.Provider, b.Class + b.Provider, StringComparison.CurrentCultureIgnoreCase));
		return list;
	}

	private static string RunCapture(string exe, string args)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(exe, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return "";
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(30000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
			}
			return task.Wait(3000) ? (task.Result ?? "") : "";
		}
		catch
		{
			return "";
		}
	}
}
