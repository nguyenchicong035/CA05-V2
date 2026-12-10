using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SysInfoWpf.Services;

namespace SysInfoWpf;

internal static class GpuPnpScanner
{
	private static readonly uint[] TargetVendors = new uint[4] { 4318u, 4098u, 32902u, 20803u };

	private static readonly Regex VenRx = new Regex("VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex DevRx = new Regex("DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex SubRx = new Regex("SUBSYS_([0-9A-F]{8})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RevRx = new Regex("REV_([0-9A-F]{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex DisplayClassCodeRx = new Regex("CC_03(?:00|01|02|80)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly string[] GenericCaptionTokens = new string[7] { "BASIC DISPLAY", "BASIC RENDER", "STANDARD VGA", "VIDEO CONTROLLER", "VGA COMPATIBLE", "PCI DEVICE", "BASE SYSTEM DEVICE" };

	private const string DisplayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

	private const string PnpEnumPciKey = "SYSTEM\\CurrentControlSet\\Enum\\PCI";

	private const int CmProbNotConfigured = 1;

	private const int CmProbDisabled = 22;

	private const int CmProbFailedInstall = 28;

	private const int CrSuccess = 0;

	private const int CrNoSuchDevNode = 13;

	private const uint DnHasProblem = 1024u;

	public static bool IsGenericCaption(string caption)
	{
		if (string.IsNullOrWhiteSpace(caption))
		{
			return true;
		}
		string text = caption.ToUpperInvariant();
		string[] genericCaptionTokens = GenericCaptionTokens;
		foreach (string value in genericCaptionTokens)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		return false;
	}

	public static List<PnpDisplayDevice> Scan()
	{
		List<PnpDisplayDevice> list = new List<PnpDisplayDevice>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		bool requirePresent = false;
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<WmiObj> list2 = new List<WmiObj>();
		try
		{
			foreach (WmiObj item in Wmi.Query("Win32_VideoController", "root\\cimv2", null, "GPU", "Name,Caption,PNPDeviceID,ConfigManagerErrorCode", quiet: true))
			{
				requirePresent = true;
				string text = item.S("PNPDeviceID");
				if (text.StartsWith("PCI\\VEN_", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = item.S("Name");
					if (text2.Length == 0)
					{
						text2 = item.S("Caption");
					}
					dictionary[text] = text2;
					list2.Add(item);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Quét Win32_VideoController (Tầng 1) lỗi", ex);
		}
		try
		{
			foreach (WmiObj item2 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass = 'Display' OR Service = 'nvlddmkm' OR DeviceID LIKE '%VEN_10DE%' OR DeviceID LIKE '%VEN_1002%' OR DeviceID LIKE 'PCI%CC_03%'", "GPU", "Caption,Name,DeviceID,HardwareID,CompatibleID,PNPClass,Service,ConfigManagerErrorCode", quiet: true))
			{
				requirePresent = true;
				string text3 = item2.S("DeviceID");
				if (text3.StartsWith("PCI\\VEN_", StringComparison.OrdinalIgnoreCase))
				{
					List<string> list3 = new List<string>();
					list3.Add(text3);
					list3.AddRange(item2.Strs("HardwareID"));
					list3.AddRange(item2.Strs("CompatibleID"));
					string text4 = item2.S("Caption");
					if (text4.Length == 0)
					{
						text4 = item2.S("Name");
					}
					if (dictionary.TryGetValue(text3, out var value) && value.Length > 0 && IsGenericCaption(text4) && !IsGenericCaption(value))
					{
						text4 = value;
					}
					if (TryBuild(text3, text4, item2.S("PNPClass"), item2.S("Service"), (int)item2.L("ConfigManagerErrorCode"), list3, out var dev) && hashSet.Add(dev.InstanceId))
					{
						list.Add(dev);
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("GPU", "Warn", "Quét Win32_PnPEntity (Tầng 2) lỗi", ex2);
		}
		foreach (WmiObj item3 in list2)
		{
			try
			{
				string text5 = item3.S("PNPDeviceID");
				if (!hashSet.Contains(text5))
				{
					List<string> list4 = new List<string>();
					list4.Add(text5);
					string text6 = item3.S("Name");
					if (text6.Length == 0)
					{
						text6 = item3.S("Caption");
					}
					if (TryBuild(text5, text6, "Display", string.Empty, (int)item3.L("ConfigManagerErrorCode"), list4, out var dev2) && hashSet.Add(dev2.InstanceId))
					{
						list.Add(dev2);
					}
				}
			}
			catch (Exception ex3)
			{
				Diag.Log("GPU", "Warn", "Dựng GPU từ Win32_VideoController lỗi", ex3);
			}
		}
		ScanRegistry(list, hashSet, requirePresent);
		return list;
	}

	private static void ScanRegistry(List<PnpDisplayDevice> result, HashSet<string> seen, bool requirePresent)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\PCI", writable: false);
			if (registryKey == null)
			{
				return;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				if (!text.StartsWith("VEN_", StringComparison.OrdinalIgnoreCase) || !TryHex(VenRx, text, out var value) || Array.IndexOf(TargetVendors, value) < 0)
				{
					continue;
				}
				using RegistryKey registryKey2 = registryKey.OpenSubKey(text, writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames2 = registryKey2.GetSubKeyNames();
				foreach (string text2 in subKeyNames2)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text2, writable: false);
					if (registryKey3 == null)
					{
						continue;
					}
					using (RegistryKey registryKey4 = registryKey3.OpenSubKey("Control", writable: false))
					{
						if (registryKey4 == null)
						{
							continue;
						}
					}
					string text3 = "PCI\\" + text + "\\" + text2;
					if (seen.Contains(text3))
					{
						continue;
					}
					bool flag = QueryDevNode(text3, out var _, out var problem);
					if (requirePresent && !flag)
					{
						continue;
					}
					List<string> list = new List<string>();
					list.Add(text3);
					if (registryKey3.GetValue("HardwareID") is string[] collection)
					{
						list.AddRange(collection);
					}
					if (registryKey3.GetValue("CompatibleIDs") is string[] collection2)
					{
						list.AddRange(collection2);
					}
					string text4 = ((registryKey3.GetValue("FriendlyName") as string) ?? string.Empty).Trim();
					if (text4.Length == 0)
					{
						text4 = ((registryKey3.GetValue("DeviceDesc") as string) ?? string.Empty).Trim();
						int num = text4.LastIndexOf(';');
						if (num >= 0)
						{
							text4 = text4.Substring(num + 1).Trim();
						}
					}
					string text5 = (registryKey3.GetValue("Class") as string) ?? string.Empty;
					if (string.Equals((registryKey3.GetValue("ClassGUID") as string) ?? string.Empty, "{4d36e968-e325-11ce-bfc1-08002be10318}", StringComparison.OrdinalIgnoreCase) && text5.Length == 0)
					{
						text5 = "Display";
					}
					string service = ((registryKey3.GetValue("Service") as string) ?? string.Empty).Trim();
					int errorCode = (flag ? problem : ((registryKey3.GetValue("Driver") == null) ? 28 : 0));
					if (TryBuild(text3, text4, text5, service, errorCode, list, out var dev) && seen.Add(dev.InstanceId))
					{
						result.Add(dev);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Info", "Quét Registry Enum\\PCI tìm GPU lỗi", ex);
		}
	}

	[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

	[DllImport("cfgmgr32.dll", ExactSpelling = true)]
	private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

	private static bool QueryDevNode(string instanceId, out int status, out int problem)
	{
		status = 0;
		problem = 0;
		try
		{
			uint devInst;
			switch (CM_Locate_DevNodeW(out devInst, instanceId, 0u))
			{
			case 13:
				return false;
			default:
				return true;
			case 0:
			{
				if (CM_Get_DevNode_Status(out var status2, out var problem2, devInst, 0u) == 0)
				{
					status = (int)status2;
					problem = (int)(((status2 & 0x400) != 0) ? problem2 : 0);
				}
				return true;
			}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CfgMgr32 " + instanceId, ex);
			return true;
		}
	}

	private static bool TryHex(Regex rx, string text, out uint value)
	{
		value = 0u;
		Match match = rx.Match(text ?? string.Empty);
		if (match.Success)
		{
			return uint.TryParse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
		}
		return false;
	}

	private static bool TryHexAny(Regex rx, IEnumerable<string> texts, out uint value)
	{
		foreach (string text in texts)
		{
			if (TryHex(rx, text, out value))
			{
				return true;
			}
		}
		value = 0u;
		return false;
	}

	private static bool TryBuild(string instanceId, string caption, string pnpClass, string service, int errorCode, List<string> ids, out PnpDisplayDevice dev)
	{
		dev = null;
		if (!TryHex(VenRx, instanceId, out var value) && !TryHexAny(VenRx, ids, out value))
		{
			return false;
		}
		if (Array.IndexOf(TargetVendors, value) < 0)
		{
			return false;
		}
		if (!TryHex(DevRx, instanceId, out var value2) && !TryHexAny(DevRx, ids, out value2))
		{
			return false;
		}
		bool flag = IsGenericCaption(caption);
		bool flag2 = string.Equals(pnpClass, "Display", StringComparison.OrdinalIgnoreCase) | flag;
		if (!flag2)
		{
			foreach (string id in ids)
			{
				if (DisplayClassCodeRx.IsMatch(id))
				{
					flag2 = true;
					break;
				}
			}
		}
		if (!flag2)
		{
			return false;
		}
		if (flag && !DisplayClassCodeRx.IsMatch(string.Join(" ", ids)) && !string.Equals(pnpClass, "Display", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		TryHex(SubRx, instanceId, out var value3);
		if (value3 == 0)
		{
			TryHexAny(SubRx, ids, out value3);
		}
		TryHex(RevRx, instanceId, out var value4);
		if (value4 == 0)
		{
			TryHexAny(RevRx, ids, out value4);
		}
		bool isDriverMissing = (string.Equals(service, "BasicDisplay", StringComparison.OrdinalIgnoreCase) || string.Equals(service, "BasicRender", StringComparison.OrdinalIgnoreCase) || errorCode == 28 || errorCode == 1 || (service.Length == 0 && errorCode != 0 && errorCode != 22)) | flag;
		PnpDisplayDevice pnpDisplayDevice = new PnpDisplayDevice();
		pnpDisplayDevice.InstanceId = instanceId;
		pnpDisplayDevice.Caption = caption ?? string.Empty;
		pnpDisplayDevice.PnpClass = pnpClass ?? string.Empty;
		pnpDisplayDevice.Service = service ?? string.Empty;
		pnpDisplayDevice.ErrorCode = errorCode;
		pnpDisplayDevice.VendorId = value;
		pnpDisplayDevice.DeviceId = value2;
		pnpDisplayDevice.SubSysId = value3;
		pnpDisplayDevice.Revision = value4;
		pnpDisplayDevice.IsDriverMissing = isDriverMissing;
		if (!flag && pnpDisplayDevice.Caption.Length > 0)
		{
			pnpDisplayDevice.ResolvedName = pnpDisplayDevice.Caption.Trim();
			pnpDisplayDevice.NameFromPnp = true;
		}
		else
		{
			GpuSpecRecord gpuSpecRecord = GpuSpecsDb.FindByPciIdString(string.Format(CultureInfo.InvariantCulture, "VEN_{0:X4}&DEV_{1:X4}", value, value2));
			if (gpuSpecRecord != null && !string.IsNullOrWhiteSpace(gpuSpecRecord.CommercialName))
			{
				pnpDisplayDevice.ResolvedName = gpuSpecRecord.CommercialName;
			}
			else
			{
				pnpDisplayDevice.ResolvedName = GpuCollector.VendorNameOf(value) + " GPU [DEV_" + value2.ToString("X4", CultureInfo.InvariantCulture) + "]";
			}
		}
		dev = pnpDisplayDevice;
		return true;
	}
}
