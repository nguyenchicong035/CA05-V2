using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class DriverBlockService
{
	private sealed class RestrictionsSnapshot
	{
		public Dictionary<string, (object Value, RegistryValueKind Kind)> Values = new Dictionary<string, (object, RegistryValueKind)>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, string> SubValues;
	}

	private const string WuPolicyKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate";

	private const string MdmUpdateKey = "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update";

	private const string MdmDefaultExcludeKey = "SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\ExcludeWUDriversInQualityUpdate";

	private const string DriverSearchingKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching";

	private const string PolicyDriverSearchingKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching";

	private const string RestrictionsKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions";

	private const string DenyIdsSubKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs";

	private const string DenyIdsValue = "DenyDeviceIDs";

	private const string RetroactiveValue = "DenyDeviceIDsRetroactive";

	private const string NameStoreValue = "CA05BlockedDeviceNames";

	private const string Qa98StateKey = "SOFTWARE\\HNQA\\LapCheck\\DriverBlock";

	private const string GlobalBackupKey = "SOFTWARE\\HNQA\\LapCheck\\DriverBlock\\GlobalBackup";

	private const string OwnedIdsValue = "OwnedDenyIds";

	private static readonly (string Path, string Name)[] GlobalValues = new (string, string)[6]
	{
		("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"),
		("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate"),
		("SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\ExcludeWUDriversInQualityUpdate", "value"),
		("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", "SearchOrderConfig"),
		("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "SearchOrderConfig"),
		("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "DontSearchWindowsUpdate")
	};

	[DllImport("kernel32.dll")]
	private static extern int GetOEMCP();

	private static RegistryKey OpenHklm64(string subKey, bool writable = false)
	{
		RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		if (!writable)
		{
			return registryKey.OpenSubKey(subKey, writable: false);
		}
		return registryKey.CreateSubKey(subKey, writable: true);
	}

	public static bool IsQa98GlobalBlockActive()
	{
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\HNQA\\LapCheck\\DriverBlock\\GlobalBackup");
			return registryKey != null && ConvertToInt(registryKey.GetValue("Captured")) == 1;
		}
		catch
		{
			return false;
		}
	}

	private static void CaptureGlobalBackup()
	{
		using RegistryKey registryKey = OpenHklm64("SOFTWARE\\HNQA\\LapCheck\\DriverBlock\\GlobalBackup", writable: true);
		if (ConvertToInt(registryKey.GetValue("Captured")) == 1)
		{
			return;
		}
		for (int i = 0; i < GlobalValues.Length; i++)
		{
			object obj = null;
			RegistryValueKind registryValueKind = RegistryValueKind.DWord;
			try
			{
				using RegistryKey registryKey2 = OpenHklm64(GlobalValues[i].Path);
				obj = registryKey2?.GetValue(GlobalValues[i].Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
				if (obj != null)
				{
					registryValueKind = registryKey2.GetValueKind(GlobalValues[i].Name);
				}
			}
			catch
			{
			}
			if (GlobalValues[i].Name == "ExcludeWUDriversInQualityUpdate" && WindowsUpdateControlService.TryGetHardBackupOriginal(GlobalValues[i].Path, GlobalValues[i].Name, out var value, out var kind))
			{
				obj = value;
				registryValueKind = kind;
			}
			registryKey.SetValue("v" + i + ".Exists", (obj != null) ? 1 : 0, RegistryValueKind.DWord);
			if (obj != null)
			{
				registryKey.SetValue("v" + i + ".Kind", (int)registryValueKind, RegistryValueKind.DWord);
				registryKey.SetValue("v" + i + ".Value", obj, registryValueKind);
			}
		}
		registryKey.SetValue("Captured", 1, RegistryValueKind.DWord);
	}

	private static bool RestoreGlobalBackup()
	{
		using (RegistryKey registryKey = OpenHklm64("SOFTWARE\\HNQA\\LapCheck\\DriverBlock\\GlobalBackup"))
		{
			if (registryKey == null || ConvertToInt(registryKey.GetValue("Captured")) != 1)
			{
				return false;
			}
			List<Exception> list = new List<Exception>();
			for (int i = 0; i < GlobalValues.Length; i++)
			{
				var (subKey, name) = GlobalValues[i];
				try
				{
					object value = registryKey.GetValue("v" + i + ".Value");
					if (registryKey.GetValue("v" + i + ".Exists") == null || (ConvertToInt(registryKey.GetValue("v" + i + ".Exists")) == 1 && value == null))
					{
						throw new InvalidOperationException(LanguageManager.IsEnglish ? "Incomplete driver policy backup." : "Bản sao chính sách driver không đầy đủ.");
					}
					if (ConvertToInt(registryKey.GetValue("v" + i + ".Exists")) == 1 && value != null)
					{
						RegistryValueKind valueKind = (RegistryValueKind)ConvertToInt(registryKey.GetValue("v" + i + ".Kind"), 4);
						using RegistryKey registryKey2 = OpenHklm64(subKey, writable: true);
						registryKey2.SetValue(name, value, valueKind);
					}
					else
					{
						using (RegistryKey registryKey3 = OpenHklm64(subKey))
						{
							if (registryKey3 == null)
							{
								continue;
							}
						}
						using RegistryKey registryKey4 = OpenHklm64(subKey, writable: true);
						registryKey4.DeleteValue(name, throwOnMissingValue: false);
					}
					using RegistryKey registryKey5 = OpenHklm64(subKey);
					bool flag = ConvertToInt(registryKey.GetValue("v" + i + ".Exists")) == 1;
					object obj = registryKey5?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
					if ((flag && (value == null || !StructuralComparisons.StructuralEqualityComparer.Equals(value, obj) || registryKey5.GetValueKind(name) != (RegistryValueKind)ConvertToInt(registryKey.GetValue("v" + i + ".Kind")))) || (!flag && obj != null))
					{
						throw new InvalidOperationException(LanguageManager.IsEnglish ? "Driver policy restore verification failed." : "Không xác nhận được chính sách driver đã khôi phục.");
					}
				}
				catch (Exception item)
				{
					list.Add(item);
				}
			}
			if (list.Count > 0)
			{
				throw new AggregateException(list);
			}
		}
		using (RegistryKey registryKey6 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
		{
			registryKey6.DeleteSubKeyTree("SOFTWARE\\HNQA\\LapCheck\\DriverBlock\\GlobalBackup", throwOnMissingSubKey: false);
		}
		return true;
	}

	private static HashSet<string> LoadOwnedIds(RegistryKey restrictionsKey)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\HNQA\\LapCheck\\DriverBlock");
			if (registryKey?.GetValue("OwnedDenyIds") is string[] array)
			{
				string[] array2 = array;
				foreach (string text in array2)
				{
					if (!string.IsNullOrWhiteSpace(text))
					{
						hashSet.Add(text.Trim());
					}
				}
				return hashSet;
			}
		}
		catch
		{
		}
		if (restrictionsKey != null)
		{
			foreach (string key in ReadNameMap(restrictionsKey).Keys)
			{
				hashSet.Add(key);
			}
		}
		return hashSet;
	}

	private static void SaveOwnedIds(HashSet<string> owned)
	{
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\HNQA\\LapCheck\\DriverBlock", writable: true);
			registryKey.SetValue("OwnedDenyIds", owned.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToArray(), RegistryValueKind.MultiString);
		}
		catch (Exception ex) when (!(ex is UnauthorizedAccessException))
		{
			throw new InvalidOperationException(LanguageManager.IsEnglish ? "Could not save the list of IDs CA05 owns." : "Không lưu được danh sách ID do CA05 sở hữu.", ex);
		}
	}

	private static Encoding OemEncoding()
	{
		try
		{
			return Encoding.GetEncoding(GetOEMCP());
		}
		catch
		{
			try
			{
				Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
				return Encoding.GetEncoding(GetOEMCP());
			}
			catch
			{
				return Encoding.UTF8;
			}
		}
	}

	private static void EnsureAdmin()
	{
		using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
		if (!new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator))
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để thay đổi chính sách chặn cập nhật Driver.");
		}
	}

	public static DriverBlockSnapshot ReadSnapshot()
	{
		DriverBlockSnapshot driverBlockSnapshot = new DriverBlockSnapshot
		{
			BlockedHardwareIds = new List<BlockedDriverEntry>()
		};
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate");
			if (registryKey != null)
			{
				driverBlockSnapshot.GlobalExcludeWUDrivers = ConvertToInt(registryKey.GetValue("ExcludeWUDriversInQualityUpdate")) == 1;
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey2 = OpenHklm64("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update");
			if (registryKey2 != null)
			{
				driverBlockSnapshot.MdmExcludeWUDrivers = ConvertToInt(registryKey2.GetValue("ExcludeWUDriversInQualityUpdate")) == 1;
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey3 = OpenHklm64("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching");
			if (registryKey3 != null && registryKey3.GetValue("SearchOrderConfig") != null)
			{
				driverBlockSnapshot.SearchOrderConfig = ConvertToInt(registryKey3.GetValue("SearchOrderConfig"));
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey4 = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions");
			if (registryKey4 != null)
			{
				Dictionary<string, (string, string)> dictionary = ReadNameMap(registryKey4);
				foreach (string item in ReadBlockedHardwareIdList(registryKey4))
				{
					if (!string.IsNullOrWhiteSpace(item))
					{
						dictionary.TryGetValue(item, out var value);
						string text;
						if (!string.IsNullOrWhiteSpace(value.Item1))
						{
							(text, _) = value;
						}
						else
						{
							text = item;
						}
						string text2 = text;
						string classDisplay = ((!string.IsNullOrWhiteSpace(value.Item2)) ? value.Item2 : "Thiết bị phần cứng");
						driverBlockSnapshot.BlockedHardwareIds.Add(new BlockedDriverEntry
						{
							HardwareId = item,
							DeviceName = text2,
							ClassDisplay = classDisplay,
							IconKey = GuessIconByClass(classDisplay, text2)
						});
					}
				}
				int num = ConvertToInt(registryKey4.GetValue("DenyDeviceIDs"));
				driverBlockSnapshot.PerDeviceRestrictionEnabled = num == 1 && driverBlockSnapshot.BlockedHardwareIds.Count > 0;
			}
		}
		catch
		{
		}
		driverBlockSnapshot.TotalBlockedDevices = driverBlockSnapshot.BlockedHardwareIds.Count;
		return driverBlockSnapshot;
	}

	public static void SetGlobalDriverBlock(bool block)
	{
		EnsureAdmin();
		try
		{
			if (block)
			{
				CaptureGlobalBackup();
				using (RegistryKey registryKey = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", writable: true))
				{
					if (block)
					{
						registryKey.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
					}
					else
					{
						registryKey.DeleteValue("ExcludeWUDriversInQualityUpdate", throwOnMissingValue: false);
					}
				}
				try
				{
					using (RegistryKey registryKey2 = OpenHklm64("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", writable: true))
					{
						if (block)
						{
							registryKey2.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
						}
						else
						{
							registryKey2.DeleteValue("ExcludeWUDriversInQualityUpdate", throwOnMissingValue: false);
						}
					}
					using RegistryKey registryKey3 = OpenHklm64("SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\ExcludeWUDriversInQualityUpdate", writable: true);
					registryKey3.SetValue("value", block ? 1 : 0, RegistryValueKind.DWord);
				}
				catch
				{
				}
				using (RegistryKey registryKey4 = OpenHklm64("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", writable: true))
				{
					registryKey4.SetValue("SearchOrderConfig", (!block) ? 1 : 0, RegistryValueKind.DWord);
				}
				using RegistryKey registryKey5 = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", writable: true);
				if (block)
				{
					registryKey5.SetValue("SearchOrderConfig", 2, RegistryValueKind.DWord);
					registryKey5.SetValue("DontSearchWindowsUpdate", 1, RegistryValueKind.DWord);
				}
				else
				{
					registryKey5.DeleteValue("SearchOrderConfig", throwOnMissingValue: false);
					registryKey5.DeleteValue("DontSearchWindowsUpdate", throwOnMissingValue: false);
				}
				return;
			}
			RestoreGlobalBackup();
		}
		catch (UnauthorizedAccessException inner)
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để ghi chính sách chặn cập nhật Driver.", inner);
		}
	}

	public static async Task<List<PnpDeviceItem>> ScanInstalledDevicesAsync()
	{
		return await Task.Run(() =>
		{
			List<PnpDeviceItem> list = new List<PnpDeviceItem>();
			HashSet<string> blocked = new HashSet<string>(ReadSnapshot().BlockedHardwareIds.Select((BlockedDriverEntry x) => x.HardwareId), StringComparer.OrdinalIgnoreCase);
			Dictionary<string, (string, string, string)> dictionary = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase);
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT DeviceID, HardWareID, DriverVersion, DriverDate, DriverProviderName FROM Win32_PnPSignedDriver");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item4 in managementObjectCollection)
				{
					try
					{
						string text = (item4["DeviceID"] as string) ?? "";
						string text2 = (item4["HardWareID"] as string) ?? "";
						string item = (item4["DriverVersion"] as string) ?? "";
						string item2 = (item4["DriverProviderName"] as string) ?? "";
						string item3 = FormatWmiDate((item4["DriverDate"] as string) ?? "");
						if (!string.IsNullOrWhiteSpace(text))
						{
							dictionary[text] = (item, item3, item2);
						}
						if (!string.IsNullOrWhiteSpace(text2) && !dictionary.ContainsKey(text2))
						{
							dictionary[text2] = (item, item3, item2);
						}
					}
					catch
					{
					}
					finally
					{
						item4.Dispose();
					}
				}
			}
			catch
			{
			}
			try
			{
				using ManagementObjectSearcher managementObjectSearcher2 = new ManagementObjectSearcher("SELECT Name, Manufacturer, PNPClass, HardwareID, DeviceID, Status FROM Win32_PnPEntity");
				using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (ManagementObject item5 in managementObjectCollection2)
				{
					try
					{
						string text3 = ((item5["Name"] as string) ?? "").Trim();
						if (!string.IsNullOrWhiteSpace(text3))
						{
							string text4 = ((item5["Manufacturer"] as string) ?? "").Trim();
							string text5 = ((item5["PNPClass"] as string) ?? "").Trim();
							string text6 = ((item5["DeviceID"] as string) ?? "").Trim();
							string deviceStatus = ((item5["Status"] as string) ?? "OK").Trim();
							string[] array = (from x in (item5["HardwareID"] as string[]) ?? Array.Empty<string>()
								where !string.IsNullOrWhiteSpace(x)
								select x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
							if (array.Length != 0)
							{
								string text7 = array[0];
								if (hashSet.Add(text3 + "|" + text7))
								{
									string deviceClass = MapDeviceClass(text5, text3);
									string deviceClassDisplay = DisplayDeviceClass(deviceClass, text5);
									string deviceManagerCategory = MapDeviceManagerCategory(deviceClass, text5);
									string driverVersion = "";
									string driverDate = "";
									string text8 = "";
									(string, string, string) value2;
									if (!string.IsNullOrEmpty(text6) && dictionary.TryGetValue(text6, out var value))
									{
										(driverVersion, driverDate, text8) = value;
									}
									else if (dictionary.TryGetValue(text7, out value2))
									{
										(driverVersion, driverDate, text8) = value2;
									}
									if ((string.IsNullOrWhiteSpace(text4) || text4.StartsWith("(Standard", StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrWhiteSpace(text8))
									{
										text4 = text8;
									}
									bool isBlocked = array.Any((string id) => blocked.Contains(id));
									list.Add(new PnpDeviceItem
									{
										Name = text3,
										Manufacturer = text4,
										PnpClassRaw = text5,
										DeviceClass = deviceClass,
										DeviceClassDisplay = deviceClassDisplay,
										DeviceManagerCategory = deviceManagerCategory,
										HardwareId = text7,
										AllHardwareIds = array.ToList(),
										DriverVersion = driverVersion,
										DriverDate = driverDate,
										DriverProvider = text8,
										DeviceStatus = deviceStatus,
										IconKey = GetIconKeyForClass(deviceClass, text5),
										IsBlocked = isBlocked
									});
								}
							}
						}
					}
					catch
					{
					}
					finally
					{
						item5.Dispose();
					}
				}
			}
			catch
			{
			}
			return (from x in list
				orderby PriorityOrder(x.DeviceClass), x.Name
				select x).ToList();
		});
	}

	public static void BlockDeviceHardwareId(string hardwareId, string deviceName, string classDisplay = null)
	{
		if (string.IsNullOrWhiteSpace(hardwareId))
		{
			throw new ArgumentException("Hardware ID trống.", "hardwareId");
		}
		EnsureAdmin();
		try
		{
			AddHardwareIds(new BlockedDriverEntry[1]
			{
				new BlockedDriverEntry
				{
					HardwareId = hardwareId.Trim(),
					DeviceName = deviceName,
					ClassDisplay = classDisplay
				}
			});
		}
		catch (UnauthorizedAccessException inner)
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để ghi chính sách chặn driver.", inner);
		}
	}

	private static void AddHardwareIds(IEnumerable<BlockedDriverEntry> entries)
	{
		List<BlockedDriverEntry> list = entries.Where((BlockedDriverEntry e) => e != null && !string.IsNullOrWhiteSpace(e.HardwareId)).ToList();
		if (list.Count == 0)
		{
			return;
		}
		using RegistryKey registryKey = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", writable: true);
		List<string> current = ReadBlockedHardwareIdList(registryKey, strict: true);
		HashSet<string> owned = LoadOwnedIds(registryKey);
		(List<string>, HashSet<string>, List<string>) tuple = DriverBlockVerify.PlanAdd(current, owned, list.Select((BlockedDriverEntry e) => e.HardwareId));
		Dictionary<string, (string, string)> dictionary = ReadNameMap(registryKey);
		HashSet<string> hashSet = new HashSet<string>(tuple.Item3, StringComparer.OrdinalIgnoreCase);
		foreach (BlockedDriverEntry item3 in list)
		{
			string text = item3.HardwareId.Trim();
			if (hashSet.Contains(text))
			{
				string item = (string.IsNullOrWhiteSpace(item3.DeviceName) ? text : item3.DeviceName.Trim());
				string item2 = (string.IsNullOrWhiteSpace(item3.ClassDisplay) ? "Thiết bị phần cứng" : item3.ClassDisplay);
				dictionary[text] = (item, item2);
			}
		}
		RestrictionsSnapshot snap = SnapshotRestrictions(registryKey);
		SaveOwnedIds(tuple.Item2);
		try
		{
			WriteBlockedHardwareIds(registryKey, tuple.Item1, dictionary);
		}
		catch
		{
			RestoreRestrictions(registryKey, snap);
			try
			{
				SaveOwnedIds(owned);
			}
			catch
			{
			}
			throw;
		}
	}

	private static RestrictionsSnapshot SnapshotRestrictions(RegistryKey key)
	{
		RestrictionsSnapshot restrictionsSnapshot = new RestrictionsSnapshot();
		string[] array = new string[3] { "DenyDeviceIDs", "DenyDeviceIDsRetroactive", "CA05BlockedDeviceNames" };
		foreach (string text in array)
		{
			object value = key.GetValue(text, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
			if (value != null)
			{
				restrictionsSnapshot.Values[text] = (value, key.GetValueKind(text));
			}
		}
		RegistryKey sub = key.OpenSubKey("DenyDeviceIDs", writable: false);
		try
		{
			if (sub != null)
			{
				restrictionsSnapshot.SubValues = sub.GetValueNames().ToDictionary((string n) => n, (string n) => (sub.GetValue(n) as string) ?? "");
			}
		}
		finally
		{
			if (sub != null)
			{
				((IDisposable)sub).Dispose();
			}
		}
		return restrictionsSnapshot;
	}

	private static void RestoreRestrictions(RegistryKey key, RestrictionsSnapshot snap)
	{
		string[] array = new string[3] { "DenyDeviceIDs", "DenyDeviceIDsRetroactive", "CA05BlockedDeviceNames" };
		foreach (string text in array)
		{
			try
			{
				if (snap.Values.TryGetValue(text, out (object, RegistryValueKind) value))
				{
					key.SetValue(text, value.Item1, value.Item2);
				}
				else
				{
					key.DeleteValue(text, throwOnMissingValue: false);
				}
			}
			catch
			{
			}
		}
		try
		{
			key.DeleteSubKeyTree("DenyDeviceIDs", throwOnMissingSubKey: false);
		}
		catch
		{
		}
		if (snap.SubValues == null)
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = key.CreateSubKey("DenyDeviceIDs", writable: true);
			foreach (KeyValuePair<string, string> subValue in snap.SubValues)
			{
				registryKey.SetValue(subValue.Key, subValue.Value, RegistryValueKind.String);
			}
		}
		catch
		{
		}
	}

	public static void UnblockDeviceHardwareId(string hardwareId)
	{
		if (string.IsNullOrWhiteSpace(hardwareId))
		{
			return;
		}
		EnsureAdmin();
		hardwareId = hardwareId.Trim();
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", writable: true);
			HashSet<string> hashSet = LoadOwnedIds(registryKey);
			if (!hashSet.Any((string x) => string.Equals(x, hardwareId, StringComparison.OrdinalIgnoreCase)))
			{
				throw new InvalidOperationException("Hardware ID này do Group Policy hoặc phần mềm khác đặt — CA05 không gỡ để giữ chính sách hợp lệ. Hãy dùng chính công cụ đã tạo mục này (vd Group Policy) để gỡ.");
			}
			List<string> list = ReadBlockedHardwareIdList(registryKey, strict: true);
			list.RemoveAll((string x) => string.Equals(x, hardwareId, StringComparison.OrdinalIgnoreCase));
			hashSet.RemoveWhere((string x) => string.Equals(x, hardwareId, StringComparison.OrdinalIgnoreCase));
			Dictionary<string, (string, string)> dictionary = ReadNameMap(registryKey);
			dictionary.Remove(hardwareId);
			RestrictionsSnapshot snap = SnapshotRestrictions(registryKey);
			try
			{
				WriteBlockedHardwareIds(registryKey, list, dictionary);
			}
			catch
			{
				RestoreRestrictions(registryKey, snap);
				throw;
			}
			SaveOwnedIds(hashSet);
		}
		catch (UnauthorizedAccessException inner)
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để gỡ chính sách chặn driver.", inner);
		}
	}

	public static void ClearAllBlockedDevices()
	{
		EnsureAdmin();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", writable: true);
			if (registryKey2 == null)
			{
				return;
			}
			HashSet<string> owned = LoadOwnedIds(registryKey2);
			bool flag = false;
			RegistryKey sub = registryKey2.OpenSubKey("DenyDeviceIDs", writable: true);
			try
			{
				if (sub != null)
				{
					Dictionary<string, string> original = sub.GetValueNames().ToDictionary((string n) => n, (string n) => (sub.GetValue(n) as string) ?? "");
					List<string> list = DriverBlockVerify.SurvivorsAfterUnblock(from n in original.Keys
						orderby (!int.TryParse(n, out var result)) ? int.MaxValue : result
						select original[n], (string id) => owned.Contains(id));
					try
					{
						foreach (string key in original.Keys)
						{
							try
							{
								sub.DeleteValue(key, throwOnMissingValue: false);
							}
							catch
							{
							}
						}
						for (int num = 0; num < list.Count; num++)
						{
							sub.SetValue((num + 1).ToString(CultureInfo.InvariantCulture), list[num], RegistryValueKind.String);
						}
					}
					catch
					{
						foreach (KeyValuePair<string, string> item in original)
						{
							try
							{
								sub.SetValue(item.Key, item.Value, RegistryValueKind.String);
							}
							catch
							{
							}
						}
						throw;
					}
					flag = list.Count > 0;
				}
			}
			finally
			{
				if (sub != null)
				{
					((IDisposable)sub).Dispose();
				}
			}
			if (registryKey2.GetValue("DenyDeviceIDs") is string[] source)
			{
				string[] array = source.Where((string x) => !string.IsNullOrWhiteSpace(x) && !owned.Contains(x.Trim())).ToArray();
				if (array.Length != 0)
				{
					registryKey2.SetValue("DenyDeviceIDs", array, RegistryValueKind.MultiString);
					flag = true;
				}
				else
				{
					registryKey2.DeleteValue("DenyDeviceIDs", throwOnMissingValue: false);
				}
			}
			Dictionary<string, (string, string)> dictionary = ReadNameMap(registryKey2);
			foreach (string item2 in owned)
			{
				dictionary.Remove(item2);
			}
			if (!flag)
			{
				try
				{
					registryKey2.DeleteSubKeyTree("DenyDeviceIDs", throwOnMissingSubKey: false);
				}
				catch
				{
				}
				registryKey2.DeleteValue("DenyDeviceIDs", throwOnMissingValue: false);
				registryKey2.DeleteValue("DenyDeviceIDsRetroactive", throwOnMissingValue: false);
				registryKey2.DeleteValue("CA05BlockedDeviceNames", throwOnMissingValue: false);
			}
			else
			{
				if (registryKey2.GetValue("DenyDeviceIDs") == null)
				{
					registryKey2.SetValue("DenyDeviceIDs", 1, RegistryValueKind.DWord);
				}
				WriteNameMap(registryKey2, dictionary);
			}
			SaveOwnedIds(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
		}
		catch (UnauthorizedAccessException inner)
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để xóa danh sách chặn driver.", inner);
		}
	}

	public static void BlockMultipleHardwareIds(IEnumerable<BlockedDriverEntry> entries)
	{
		if (entries == null)
		{
			return;
		}
		EnsureAdmin();
		try
		{
			AddHardwareIds(entries);
		}
		catch (UnauthorizedAccessException inner)
		{
			throw new UnauthorizedAccessException("Cần chạy CA05 bằng quyền Administrator để ghi chính sách chặn driver.", inner);
		}
	}

	public static void SetTwoLayerBlock(bool block, IEnumerable<PnpDeviceItem> devices)
	{
		EnsureAdmin();
		if (block)
		{
			SetGlobalDriverBlock(block: true);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			List<BlockedDriverEntry> list = new List<BlockedDriverEntry>();
			if (devices != null)
			{
				foreach (PnpDeviceItem device in devices)
				{
					if (device != null && !string.IsNullOrWhiteSpace(device.HardwareId))
					{
						string text = device.HardwareId.Trim();
						if (DriverBlockVerify.ShouldHardLockOnBlockAll(device.PnpClassRaw, text) && hashSet.Add(text))
						{
							list.Add(new BlockedDriverEntry
							{
								HardwareId = text,
								DeviceName = (string.IsNullOrWhiteSpace(device.Name) ? text : device.Name),
								ClassDisplay = (string.IsNullOrWhiteSpace(device.DeviceClassDisplay) ? "Thiết bị phần cứng" : device.DeviceClassDisplay)
							});
						}
					}
				}
			}
			BlockMultipleHardwareIds(list);
		}
		else
		{
			SetGlobalDriverBlock(block: false);
			ClearAllBlockedDevices();
		}
	}

	private static void PutValue(DriverBlockVerify.PolicyReading r, string key, object raw)
	{
		if (raw == null)
		{
			return;
		}
		try
		{
			r.Values[key] = ConvertToInt(raw).ToString(CultureInfo.InvariantCulture);
		}
		catch
		{
		}
	}

	public static DriverBlockVerify.PolicyReading ReadRegistryPolicyReading()
	{
		DriverBlockVerify.PolicyReading r = new DriverBlockVerify.PolicyReading
		{
			Available = true
		};
		ReadKey("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", new (string, string)[1] { ("ExcludeWUDriversInQualityUpdate", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\ExcludeWUDriversInQualityUpdate") });
		ReadKey("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", new (string, string)[1] { ("ExcludeWUDriversInQualityUpdate", "HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update\\ExcludeWUDriversInQualityUpdate") });
		ReadKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", new (string, string)[1] { ("SearchOrderConfig", "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching\\SearchOrderConfig") });
		ReadKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", new (string, string)[2]
		{
			("SearchOrderConfig", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\SearchOrderConfig"),
			("DontSearchWindowsUpdate", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\DontSearchWindowsUpdate")
		});
		ReadKey("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", new (string, string)[2]
		{
			("DenyDeviceIDs", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs"),
			("DenyDeviceIDsRetroactive", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDsRetroactive")
		});
		try
		{
			using RegistryKey registryKey = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions");
			if (registryKey != null)
			{
				r.DenyDeviceIds = ReadBlockedHardwareIdList(registryKey, strict: true);
			}
		}
		catch (Exception ex)
		{
			r.DenyDeviceIdsKnown = false;
			r.Error = ex.Message;
		}
		return r;
		void ReadKey(string path, params (string Name, string Key)[] values)
		{
			try
			{
				using RegistryKey registryKey2 = OpenHklm64(path);
				(string, string)[] array = values;
				for (int i = 0; i < array.Length; i++)
				{
					(string, string) tuple = array[i];
					PutValue(r, tuple.Item2, registryKey2?.GetValue(tuple.Item1));
				}
			}
			catch (Exception ex2)
			{
				(string, string)[] array = values;
				for (int i = 0; i < array.Length; i++)
				{
					(string, string) tuple2 = array[i];
					r.UnknownKeys.Add(tuple2.Item2);
				}
				r.Error = ex2.Message;
			}
		}
	}

	private static Tuple<bool, string> RunRegQueryRaw(string keyPath, string valueName)
	{
		try
		{
			string arguments = (string.IsNullOrWhiteSpace(valueName) ? ("query \"HKLM\\" + keyPath + "\" /reg:64") : $"query \"HKLM\\{keyPath}\" /v {valueName} /reg:64");
			using Process process = Process.Start(new ProcessStartInfo("reg.exe", arguments)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return Tuple.Create(item1: false, "");
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			string text = ProcUtil.Read(process, 10000, out var stderr);
			int num;
			string item;
			if (stopwatch.ElapsedMilliseconds < 10000 && process.HasExited)
			{
				num = ((process.ExitCode == 0) ? 1 : 0);
				if (num != 0)
				{
					item = text ?? "";
					goto IL_0102;
				}
			}
			else
			{
				num = 0;
			}
			item = stderr ?? "";
			goto IL_0102;
			IL_0102:
			return Tuple.Create((byte)num != 0, item);
		}
		catch
		{
			return Tuple.Create(item1: false, "");
		}
	}

	public static async Task<DriverBlockVerify.PolicyReading> ReadRegExePolicyReadingAsync()
	{
		return await Task.Run(() =>
		{
			DriverBlockVerify.PolicyReading policyReading = new DriverBlockVerify.PolicyReading
			{
				Available = false,
				Error = "reg.exe không chạy được"
			};
			bool flag = false;
			Tuple<string, string, string, bool>[] array = new Tuple<string, string, string, bool>[7]
			{
				Tuple.Create("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\ExcludeWUDriversInQualityUpdate", item4: false),
				Tuple.Create("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate", "HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update\\ExcludeWUDriversInQualityUpdate", item4: false),
				Tuple.Create("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", "SearchOrderConfig", "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching\\SearchOrderConfig", item4: false),
				Tuple.Create("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "SearchOrderConfig", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\SearchOrderConfig", item4: false),
				Tuple.Create("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "DontSearchWindowsUpdate", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\DontSearchWindowsUpdate", item4: false),
				Tuple.Create("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", "DenyDeviceIDs", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs", item4: false),
				Tuple.Create("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", "DenyDeviceIDsRetroactive", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDsRetroactive", item4: false)
			};
			foreach (Tuple<string, string, string, bool> tuple in array)
			{
				Tuple<bool, string> tuple2 = RunRegQueryRaw(tuple.Item1, tuple.Item2);
				if (!tuple2.Item1)
				{
					try
					{
						using RegistryKey registryKey = OpenHklm64(tuple.Item1);
						if (registryKey == null || registryKey.GetValue(tuple.Item2) == null)
						{
							flag = true;
							continue;
						}
					}
					catch
					{
					}
					policyReading.UnknownKeys.Add(tuple.Item3);
					policyReading.Error = tuple2.Item2;
				}
				else
				{
					flag = true;
					if (DriverBlockVerify.ParseRegExeOutput(tuple2.Item2, tuple.Item4).Values.TryGetValue(tuple.Item2, out var value))
					{
						policyReading.Values[tuple.Item3] = value;
					}
				}
			}
			Tuple<bool, string> tuple3 = RunRegQueryRaw("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs", null);
			if (tuple3.Item1)
			{
				flag = true;
				DriverBlockVerify.RegExeKeyResult regExeKeyResult = DriverBlockVerify.ParseRegExeOutput(tuple3.Item2, isDenySubkey: true);
				policyReading.DenyDeviceIds = regExeKeyResult.DenyIds;
			}
			else
			{
				try
				{
					using RegistryKey registryKey2 = OpenHklm64("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs");
					policyReading.DenyDeviceIdsKnown = registryKey2 == null;
				}
				catch
				{
					policyReading.DenyDeviceIdsKnown = false;
				}
				if (!policyReading.DenyDeviceIdsKnown)
				{
					policyReading.Error = tuple3.Item2;
				}
			}
			if (flag)
			{
				policyReading.Available = true;
			}
			return policyReading;
		});
	}

	public static async Task<DriverBlockVerify.PolicyReading> ReadGpresultPolicyReadingAsync()
	{
		return await Task.Run(() =>
		{
			DriverBlockVerify.PolicyReading policyReading = new DriverBlockVerify.PolicyReading
			{
				Available = false,
				Error = "gpresult không chạy được"
			};
			try
			{
				Encoding encoding = OemEncoding();
				using Process process = Process.Start(new ProcessStartInfo("gpresult.exe", "/z /scope:computer")
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = encoding,
					StandardErrorEncoding = encoding
				});
				if (process == null)
				{
					return policyReading;
				}
				string text = ProcUtil.Read(process, 45000, out var stderr);
				if (string.IsNullOrWhiteSpace(text))
				{
					policyReading.Error = (string.IsNullOrWhiteSpace(stderr) ? "gpresult không trả kết quả (có thể cần quyền admin)" : stderr.Trim());
					return policyReading;
				}
				DriverBlockVerify.GpresultResult gpresultResult = DriverBlockVerify.ParseGpresultOutput(text);
				policyReading.EffectivePolicies = gpresultResult.EffectivePolicies;
				policyReading.AppliedGpos = gpresultResult.AppliedGpos;
				policyReading.Available = true;
				policyReading.Error = null;
				return policyReading;
			}
			catch (Exception ex)
			{
				policyReading.Error = ex.Message;
				return policyReading;
			}
		});
	}

	public static async Task<string> VerifyDriverBlockDeepAsync()
	{
		return await Task.Run(() =>
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("=== ĐỐI CHIẾU REGISTRY THẬT BẰNG TIẾN TRÌNH REG.EXE (64-BIT) ===");
			stringBuilder.AppendLine("[1] Nhánh Group Policy Windows Update (ExcludeWUDriversInQualityUpdate):");
			stringBuilder.AppendLine(RunRegQuery("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[2] Nhánh MDM PolicyManager (Đồng bộ Windows Home / Pro):");
			stringBuilder.AppendLine(RunRegQuery("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[3] Nhánh tìm kiếm Driver tự động (DriverSearching\\SearchOrderConfig):");
			stringBuilder.AppendLine(RunRegQuery("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", "SearchOrderConfig"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[4] Nhánh chặn theo từng thiết bị (DeviceInstall\\Restrictions & Subkey DenyDeviceIDs):");
			stringBuilder.AppendLine(RunRegQuery("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions", null));
			stringBuilder.AppendLine(RunRegQuery("SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs", null));
			DriverBlockSnapshot driverBlockSnapshot = ReadSnapshot();
			stringBuilder.AppendLine();
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(139, 2, stringBuilder2);
			handler.AppendLiteral("=> KẾT LUẬN XÁC MINH: Chặn toàn bộ Driver = ");
			handler.AppendFormatted(driverBlockSnapshot.GlobalExcludeWUDrivers ? ("ĐÃ BẬT (GPO" + (driverBlockSnapshot.MdmExcludeWUDrivers ? " + MDM ✓)" : ")")) : "ĐANG TẮT");
			handler.AppendLiteral("  |  Số thiết bị đang chặn riêng lẻ: ");
			handler.AppendFormatted(driverBlockSnapshot.TotalBlockedDevices);
			handler.AppendLiteral(" thiết bị (Retroactive = 0: an toàn, không ngắt thiết bị).");
			stringBuilder2.AppendLine(ref handler);
			return stringBuilder.ToString();
		});
	}

	public static async Task<bool> RefreshGpUpdateAsync()
	{
		return await Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo("gpupdate.exe", "/target:computer /force")
				{
					UseShellExecute = false,
					CreateNoWindow = true
				});
				if (process == null)
				{
					return false;
				}
				if (!process.WaitForExit(30000))
				{
					try
					{
						process.Kill();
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
		});
	}

	private static List<string> ReadBlockedHardwareIdList(RegistryKey restrictionsKey, bool strict = false)
	{
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RegistryKey registryKey = restrictionsKey.OpenSubKey("DenyDeviceIDs", writable: false);
			if (registryKey != null)
			{
				foreach (string item in from n in registryKey.GetValueNames()
					orderby (!int.TryParse(n, out var result)) ? int.MaxValue : result
					select n)
				{
					if (!string.IsNullOrWhiteSpace(item))
					{
						string text = registryKey.GetValue(item) as string;
						if (!string.IsNullOrWhiteSpace(text) && hashSet.Add(text.Trim()))
						{
							list.Add(text.Trim());
						}
					}
				}
			}
		}
		catch
		{
			if (strict)
			{
				throw;
			}
		}
		try
		{
			if (restrictionsKey.GetValue("DenyDeviceIDs") is string[] array)
			{
				string[] array2 = array;
				foreach (string text2 in array2)
				{
					if (!string.IsNullOrWhiteSpace(text2) && hashSet.Add(text2.Trim()))
					{
						list.Add(text2.Trim());
					}
				}
			}
		}
		catch
		{
			if (strict)
			{
				throw;
			}
		}
		return list;
	}

	private static void WriteBlockedHardwareIds(RegistryKey restrictionsKey, List<string> ids, Dictionary<string, (string Name, string ClassDisplay)> names)
	{
		List<string> list = (from x in ids
			where !string.IsNullOrWhiteSpace(x)
			select x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 0)
		{
			restrictionsKey.DeleteValue("DenyDeviceIDs", throwOnMissingValue: false);
			restrictionsKey.DeleteValue("DenyDeviceIDsRetroactive", throwOnMissingValue: false);
			restrictionsKey.DeleteValue("CA05BlockedDeviceNames", throwOnMissingValue: false);
			try
			{
				restrictionsKey.DeleteSubKeyTree("DenyDeviceIDs", throwOnMissingSubKey: false);
				return;
			}
			catch
			{
				return;
			}
		}
		restrictionsKey.SetValue("DenyDeviceIDs", 1, RegistryValueKind.DWord);
		restrictionsKey.SetValue("DenyDeviceIDsRetroactive", DriverBlockVerify.RetroactiveToWrite(restrictionsKey.GetValue("DenyDeviceIDsRetroactive")), RegistryValueKind.DWord);
		try
		{
			restrictionsKey.DeleteSubKeyTree("DenyDeviceIDs", throwOnMissingSubKey: false);
		}
		catch
		{
		}
		using (RegistryKey registryKey = restrictionsKey.CreateSubKey("DenyDeviceIDs", writable: true))
		{
			for (int num = 0; num < list.Count; num++)
			{
				registryKey.SetValue((num + 1).ToString(CultureInfo.InvariantCulture), list[num], RegistryValueKind.String);
			}
		}
		WriteNameMap(restrictionsKey, names);
	}

	private static Dictionary<string, (string Name, string ClassDisplay)> ReadNameMap(RegistryKey key)
	{
		Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
		if (!(key.GetValue("CA05BlockedDeviceNames") is string[] array))
		{
			return dictionary;
		}
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (!string.IsNullOrEmpty(text))
			{
				string[] array3 = text.Split('|');
				if (array3.Length >= 2 && !string.IsNullOrWhiteSpace(array3[0]))
				{
					string item = ((array3.Length >= 3 && !string.IsNullOrWhiteSpace(array3[2])) ? array3[2] : "Thiết bị phần cứng");
					dictionary[array3[0].Trim()] = (array3[1].Trim(), item);
				}
			}
		}
		return dictionary;
	}

	private static void WriteNameMap(RegistryKey key, Dictionary<string, (string Name, string ClassDisplay)> map)
	{
		List<string> list = new List<string>();
		foreach (KeyValuePair<string, (string, string)> item in map)
		{
			list.Add(item.Key + "|" + item.Value.Item1 + "|" + (item.Value.Item2 ?? "Thiết bị phần cứng"));
		}
		if (list.Count == 0)
		{
			key.DeleteValue("CA05BlockedDeviceNames", throwOnMissingValue: false);
		}
		else
		{
			key.SetValue("CA05BlockedDeviceNames", list.ToArray(), RegistryValueKind.MultiString);
		}
	}

	private static string RunRegQuery(string keyPath, string valueName)
	{
		try
		{
			string arguments = (string.IsNullOrWhiteSpace(valueName) ? ("query \"HKLM\\" + keyPath + "\" /reg:64") : $"query \"HKLM\\{keyPath}\" /v {valueName} /reg:64");
			using Process process = Process.Start(new ProcessStartInfo("reg.exe", arguments)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return "[reg.exe] không chạy được: " + keyPath;
			}
			string text = ProcUtil.Read(process, 10000, out var stderr);
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text.TrimEnd();
			}
			return string.IsNullOrWhiteSpace(stderr) ? ("[reg.exe] (Chưa có khóa/giá trị trong HKLM\\" + keyPath + ")") : ("[reg.exe] (Chưa thiết lập: " + keyPath + ((valueName != null) ? ("\\" + valueName) : "") + ")");
		}
		catch (Exception ex)
		{
			return "[reg.exe] lỗi khi đọc " + keyPath + ": " + ex.Message;
		}
	}

	private static int ConvertToInt(object v, int fallback = 0)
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

	private static string FormatWmiDate(string wmiDate)
	{
		if (string.IsNullOrWhiteSpace(wmiDate) || wmiDate.Length < 8)
		{
			return "";
		}
		if (DateTime.TryParseExact(wmiDate.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
		{
			return result.ToString("dd/MM/yyyy");
		}
		return "";
	}

	private static int PriorityOrder(string deviceClass)
	{
		return deviceClass switch
		{
			"Display" => 1, 
			"Audio" => 2, 
			"Network" => 3, 
			"Touchpad" => 4, 
			"Bluetooth" => 5, 
			"Camera" => 6, 
			"Biometric" => 7, 
			"USB" => 8, 
			"DiskDrive" => 9, 
			"Processor" => 10, 
			_ => 20, 
		};
	}

	private static string MapDeviceClass(string pnpClass, string name)
	{
		string text = (name ?? "").ToLowerInvariant();
		switch (pnpClass)
		{
		case "Display":
			return "Display";
		case "Media":
		case "AudioEndpoint":
			return "Audio";
		case "Net":
			return "Network";
		case "Bluetooth":
			return "Bluetooth";
		case "Image":
		case "Camera":
			return "Camera";
		case "Biometric":
			return "Biometric";
		case "Keyboard":
			return "Keyboard";
		case "Mouse":
		case "HIDClass":
			if (text.Contains("touchpad") || text.Contains("touch pad") || text.Contains("precision") || text.Contains("elan") || text.Contains("synaptics") || text.Contains("mouse"))
			{
				return "Touchpad";
			}
			return pnpClass;
		default:
			return pnpClass ?? "";
		}
	}

	private static string DisplayDeviceClass(string deviceClass, string pnpClass)
	{
		switch (deviceClass)
		{
		case "Display":
			return "Card màn hình (GPU)";
		case "Audio":
			return "Âm thanh (Audio)";
		case "Network":
			return "Mạng & Wi-Fi";
		case "Touchpad":
			return "Touchpad & Chuột";
		case "Bluetooth":
			return "Bluetooth";
		case "Camera":
			return "Camera / Webcam";
		case "Biometric":
			return "Vân tay / Windows Hello";
		case "Keyboard":
			return "Bàn phím";
		case "Mouse":
			return "Chuột";
		case "HIDClass":
			return "Thiết bị giao tiếp (HID)";
		case "System":
			return "Thiết bị hệ thống (Chipset)";
		case "USB":
			return "Bộ điều khiển USB";
		case "Processor":
			return "Vi xử lý (CPU)";
		case "DiskDrive":
		case "SCSIAdapter":
			return "Ổ cứng & Lưu trữ";
		case "Monitor":
			return "Màn hình hiển thị";
		case "Battery":
			return "Pin & Nguồn (ACPI)";
		default:
			if (!string.IsNullOrWhiteSpace(pnpClass))
			{
				return pnpClass;
			}
			return "Thiết bị khác";
		}
	}

	private static string MapDeviceManagerCategory(string deviceClass, string pnpClass)
	{
		switch (deviceClass)
		{
		case "Display":
			return "Display adapters (Card màn hình / GPU)";
		case "Audio":
			return "Sound, video and game controllers (Âm thanh)";
		case "Network":
			return "Network adapters (Mạng LAN & Wi-Fi)";
		case "Mouse":
		case "Touchpad":
			return "Mice and other pointing devices (Chuột & Touchpad)";
		case "Bluetooth":
			return "Bluetooth (Thiết bị không dây)";
		case "Camera":
			return "Cameras (Webcam / IR Camera)";
		case "Biometric":
			return "Biometric devices (Bảo mật vân tay / Khuôn mặt)";
		case "Keyboard":
			return "Keyboards (Bàn phím)";
		case "Monitor":
			return "Monitors (Màn hình)";
		case "DiskDrive":
		case "SCSIAdapter":
			return "Disk drives & Storage controllers (Ổ đĩa & NVMe)";
		case "Processor":
			return "Processors (Vi xử lý CPU)";
		case "Battery":
			return "Batteries (Pin & Sạc ACPI)";
		case "USB":
			return "Universal Serial Bus controllers (Cổng USB)";
		case "HIDClass":
			return "Human Interface Devices (Thiết bị ngoại vi HID)";
		case "System":
			return "System devices (Chipset & Thiết bị hệ thống)";
		default:
			if (!string.IsNullOrWhiteSpace(pnpClass))
			{
				return pnpClass + " (" + DisplayDeviceClass(deviceClass, pnpClass) + ")";
			}
			return "Other devices (Thiết bị phần cứng khác)";
		}
	}

	public static string GetIconKeyForClass(string deviceClass, string pnpClass)
	{
		switch (deviceClass)
		{
		case "Display":
			return "gpu";
		case "Audio":
			return "audio";
		case "Network":
			return "wifi";
		case "Mouse":
		case "Keyboard":
		case "Touchpad":
			return "key";
		case "Bluetooth":
			return "net";
		case "Monitor":
		case "Camera":
			return "disp";
		case "Biometric":
			return "sec";
		case "DiskDrive":
		case "SCSIAdapter":
			return "disk";
		case "Processor":
			return "cpu";
		case "Battery":
			return "bat";
		case "USB":
			return "usb";
		case "System":
			return "board";
		default:
			return "driver";
		}
	}

	private static string GuessIconByClass(string classDisplay, string devName)
	{
		string text = (classDisplay + " " + devName).ToLowerInvariant();
		if (text.Contains("gpu") || text.Contains("màn hình") || text.Contains("graphics") || text.Contains("nvidia") || text.Contains("radeon") || text.Contains("uhd") || text.Contains("iris"))
		{
			return "gpu";
		}
		if (text.Contains("âm thanh") || text.Contains("audio") || text.Contains("realtek") || text.Contains("sound"))
		{
			return "audio";
		}
		if (text.Contains("mạng") || text.Contains("wi-fi") || text.Contains("wireless") || text.Contains("ethernet") || text.Contains("lan"))
		{
			return "wifi";
		}
		if (text.Contains("touchpad") || text.Contains("chuột") || text.Contains("phím") || text.Contains("mouse") || text.Contains("keyboard"))
		{
			return "key";
		}
		if (text.Contains("usb"))
		{
			return "usb";
		}
		return "driver";
	}
}
