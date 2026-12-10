using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.Power;

namespace SysInfoWpf.Services;

public static class BatteryPowerService
{
	public sealed class OneClickStepReport
	{
		public string Title { get; set; } = "";

		public string ActionDone { get; set; } = "";

		public bool Success { get; set; }

		public string ErrorMessage { get; set; }
	}

	public sealed class OneClickOptimizationReport
	{
		public List<OneClickStepReport> Steps { get; } = new List<OneClickStepReport>();

		public bool AllSucceeded => Steps.TrueForAll((OneClickStepReport s) => s.Success);

		public int SuccessCount => Steps.FindAll((OneClickStepReport s) => s.Success).Count;
	}

	public readonly record struct BatteryModePreset(ProcessorBoostMode BoostDc, ProcessorBoostMode BoostAc, int EnergySaverDc, bool LowerBrightness, int LowPercent, int ReservePercent, int CriticalPercent, bool UltimatePerformance);

	public const int DefaultEnergySaverThreshold = 100;

	public const int ProtectedLowPercent = 25;

	public const int ProtectedReservePercent = 24;

	public const int ProtectedCriticalPercent = 20;

	public const int ProtectedCriticalAction = 2;

	public const int DefaultWindowsLowPercent = 10;

	public const int DefaultWindowsReservePercent = 7;

	public const int DefaultWindowsCriticalPercent = 5;

	public const int DefaultWindowsCriticalAction = 2;

	public static readonly Guid SubgroupProcessor = new Guid("54533251-82be-4824-96c1-47b60b740d00");

	public static readonly Guid SettingProcBoostMode = new Guid("be337238-0d82-4146-a960-4f3749d470c7");

	public static readonly Guid SubgroupEnergySaver = new Guid("de830923-a562-41af-a086-e3a2c6bad2da");

	public static readonly Guid SettingEsThreshold = new Guid("e69653ca-cf7f-4f05-aa73-cb833fa90ad4");

	public static readonly Guid SettingEsBrightness = new Guid("13d09884-f74e-474a-a852-b6bde8ad03a8");

	public const uint EsBrightnessLowered = 70u;

	public const uint EsBrightnessFull = 100u;

	public static readonly Guid SubgroupBattery = new Guid("e73a048d-bf27-4f12-9731-8b2076e8891f");

	public static readonly Guid SettingBattLowLevel = new Guid("8183ba9a-e910-48da-8769-14ae6dc1170a");

	public static readonly Guid SettingBattLowNotif = new Guid("bcded951-187b-4d05-bccc-f7e51960c258");

	public static readonly Guid SettingBattReserveLevel = new Guid("f3c5027d-cd16-4930-aa6b-90db844a8f00");

	public static readonly Guid SettingBattCriticalLevel = new Guid("9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469");

	public static readonly Guid SettingBattCriticalAction = new Guid("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546");

	public const string BoostSettingRegKeyPath = "SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7";

	public const string PolicyPowerSettingsRoot = "SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings";

	private static readonly string[] PolicyBatterySubkeys = new string[6] { "637EA02F-BBCB-4015-8E2C-A1C7B9C0B546", "8183ba9a-e910-48da-8769-14ae6dc1170a", "9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469", "d8742dcb-3e6a-4b3c-b3fe-374623cdcf06", "F3C5027D-CD16-4930-AA6B-90DB844A8F00", "bcded951-187b-4d05-bccc-f7e51960c258" };

	public const string BoostUnlockRegContent = "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7]\r\n\"Attributes\"=dword:00000002\r\n";

	public const string EnableLowBatteryRegContent = "Windows Registry Editor Version 5.00\r\n\r\n; Created by: Nguyen Chi Cong\r\n; Created on: 26/10/2022\r\n; Website: https://hoangngocquanganh.com\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings]\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\637EA02F-BBCB-4015-8E2C-A1C7B9C0B546]\r\n\"DCSettingIndex\"=dword:00000002\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\8183ba9a-e910-48da-8769-14ae6dc1170a]\r\n\"DCSettingIndex\"=dword:00000019\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469]\r\n\"DCSettingIndex\"=dword:00000014\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\d8742dcb-3e6a-4b3c-b3fe-374623cdcf06]\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\F3C5027D-CD16-4930-AA6B-90DB844A8F00]\r\n\"DCSettingIndex\"=dword:00000018\r\n";

	public const string RemoveLowBatteryRegContent = "Windows Registry Editor Version 5.00\r\n\r\n; Created by: Nguyen Chi Cong\r\n; Created on: 26/10/2022\r\n; Website: https://hoangngocquanganh.com\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings]\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\637EA02F-BBCB-4015-8E2C-A1C7B9C0B546]\r\n\"DCSettingIndex\"=-\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\8183ba9a-e910-48da-8769-14ae6dc1170a]\r\n\"DCSettingIndex\"=-\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469]\r\n\"DCSettingIndex\"=-\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\d8742dcb-3e6a-4b3c-b3fe-374623cdcf06]\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\F3C5027D-CD16-4930-AA6B-90DB844A8F00]\r\n\"DCSettingIndex\"=-\r\n";

	private const int ACCESS_SCHEME = 16;

	private const string PowerBackupRoot = "SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\";

	private const string SecBoost = "Boost";

	private const string SecSaver = "Saver";

	private const string SecBattery = "Battery";

	private static readonly string[] PolicyIndexValues = new string[2] { "DCSettingIndex", "ACSettingIndex" };

	private static readonly Regex _guidRx = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

	public static IReadOnlyList<(int Percent, string LabelVi, string LabelEn)> EnergySaverThresholdOptions { get; } = new List<(int, string, string)>
	{
		(100, "Luôn luôn (100% - Mặc định)", "Always (100% - Default)"),
		(50, "Khi pin ≤ 50%", "At 50%"),
		(40, "Khi pin ≤ 40%", "At 40%"),
		(30, "Khi pin ≤ 30%", "At 30%"),
		(20, "Khi pin ≤ 20% (Chuẩn Win)", "At 20% (Windows default)"),
		(10, "Khi pin ≤ 10%", "At 10%"),
		(0, "Không bao giờ (Tắt)", "Never (Off)")
	};

	public static IReadOnlyList<(ProcessorBoostMode Mode, string LabelVi, string LabelEn)> BoostModeOptions { get; } = new List<(ProcessorBoostMode, string, string)>
	{
		(ProcessorBoostMode.Disabled, "Disabled (Tắt Turbo - Mát & Đỡ hao pin)", "Disabled (Off - Cool & Saves battery)"),
		(ProcessorBoostMode.Enabled, "Enabled (Bật tiêu chuẩn)", "Enabled"),
		(ProcessorBoostMode.Aggressive, "Aggressive (Mạnh mẽ - Mặc định)", "Aggressive (Default)"),
		(ProcessorBoostMode.EfficientEnabled, "Efficient Enabled (Tối ưu hiệu quả)", "Efficient Enabled"),
		(ProcessorBoostMode.EfficientAggressive, "Efficient Aggressive (Tối ưu mạnh)", "Efficient Aggressive"),
		(ProcessorBoostMode.AggressiveAtGuaranteed, "Aggressive at Guaranteed", "Aggressive at Guaranteed"),
		(ProcessorBoostMode.EfficientAggressiveAtGuaranteed, "Efficient Aggressive at Guaranteed", "Efficient Aggressive at Guaranteed")
	};

	public static event Action Changed;

	public static uint EsBrightnessValue(bool lowerBrightness)
	{
		if (!lowerBrightness)
		{
			return 100u;
		}
		return 70u;
	}

	public static bool EsBrightnessIsLowered(uint weight)
	{
		return weight < 100;
	}

	[DllImport("powrprof.dll")]
	private static extern uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

	[DllImport("powrprof.dll")]
	private static extern uint PowerEnumerate(nint rootPowerKey, nint schemeGuid, nint subGroupOfPowerSettingsGuid, uint accessFlags, uint index, ref Guid buffer, ref uint bufferSize);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadDCValueIndex(nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint dcValueIndex);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadACValueIndex(nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint acValueIndex);

	[DllImport("powrprof.dll")]
	private static extern uint PowerWriteDCValueIndex(nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint dcValueIndex);

	[DllImport("powrprof.dll")]
	private static extern uint PowerWriteACValueIndex(nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint acValueIndex);

	[DllImport("powrprof.dll")]
	private static extern uint PowerSetActiveScheme(nint userRootPowerKey, ref Guid schemeGuid);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint hMem);

	private static bool TryGetActiveSchemeGuid(out Guid scheme)
	{
		scheme = Guid.Empty;
		nint activePolicyGuid = IntPtr.Zero;
		try
		{
			if (PowerGetActiveScheme(IntPtr.Zero, out activePolicyGuid) == 0 && activePolicyGuid != IntPtr.Zero)
			{
				scheme = (Guid)Marshal.PtrToStructure(activePolicyGuid, typeof(Guid));
				return scheme != Guid.Empty;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.GetActiveScheme", ex);
		}
		finally
		{
			if (activePolicyGuid != IntPtr.Zero)
			{
				LocalFree(activePolicyGuid);
			}
		}
		return false;
	}

	private static List<Guid> GetAllPowerSchemes()
	{
		List<Guid> list = new List<Guid>();
		if (TryGetActiveSchemeGuid(out var scheme) && scheme != Guid.Empty)
		{
			list.Add(scheme);
		}
		try
		{
			for (uint num = 0u; num < 64; num++)
			{
				Guid buffer = Guid.Empty;
				uint bufferSize = (uint)Marshal.SizeOf(typeof(Guid));
				if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16u, num, ref buffer, ref bufferSize) == 0)
				{
					if (buffer != Guid.Empty && !list.Contains(buffer))
					{
						list.Add(buffer);
					}
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.EnumSchemes", ex);
		}
		Guid[] array = new Guid[3]
		{
			new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"),
			new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
			new Guid("a1841308-3541-4fab-bc81-f71556f20b4a")
		};
		foreach (Guid item in array)
		{
			if (!list.Contains(item))
			{
				list.Add(item);
			}
		}
		return list;
	}

	public static bool IsBoostRegistryUnlocked(out int rawAttr)
	{
		rawAttr = 1;
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: false);
			if (registryKey2 != null && registryKey2.GetValue("Attributes") is int num)
			{
				rawAttr = num;
				return num == 2;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.IsBoostRegistryUnlocked", ex);
		}
		return false;
	}

	public static BatteryPowerState GetState()
	{
		BatteryPowerState batteryPowerState = new BatteryPowerState();
		batteryPowerState.UltimateActive = IsUltimateActive();
		batteryPowerState.BoostSettingUnlocked = IsBoostRegistryUnlocked(out var rawAttr);
		batteryPowerState.BoostAttributesRaw = rawAttr;
		try
		{
			if (TryGetActiveSchemeGuid(out var scheme))
			{
				Guid subGroupOfPowerSettingsGuid = SubgroupProcessor;
				Guid powerSettingGuid = SettingProcBoostMode;
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var dcValueIndex) == 0 && dcValueIndex <= 6)
				{
					batteryPowerState.BoostOnBattery = (ProcessorBoostMode)dcValueIndex;
				}
				if (PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var acValueIndex) == 0 && acValueIndex <= 6)
				{
					batteryPowerState.BoostPluggedIn = (ProcessorBoostMode)acValueIndex;
				}
				Guid subGroupOfPowerSettingsGuid2 = SubgroupEnergySaver;
				Guid powerSettingGuid2 = SettingEsThreshold;
				Guid powerSettingGuid3 = SettingEsBrightness;
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid2, ref powerSettingGuid2, out var dcValueIndex2) == 0 && dcValueIndex2 <= 100)
				{
					batteryPowerState.EnergySaverThresholdDc = NormalizeThreshold((int)dcValueIndex2);
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid2, ref powerSettingGuid3, out var dcValueIndex3) == 0)
				{
					batteryPowerState.LowerBrightnessOnSaver = EsBrightnessIsLowered(dcValueIndex3);
				}
				Guid subGroupOfPowerSettingsGuid3 = SubgroupBattery;
				Guid powerSettingGuid4 = SettingBattLowLevel;
				Guid powerSettingGuid5 = SettingBattLowNotif;
				Guid powerSettingGuid6 = SettingBattReserveLevel;
				Guid powerSettingGuid7 = SettingBattCriticalLevel;
				Guid powerSettingGuid8 = SettingBattCriticalAction;
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid3, ref powerSettingGuid4, out var dcValueIndex4) == 0 && dcValueIndex4 <= 100)
				{
					batteryPowerState.LowBatteryLevelDc = (int)dcValueIndex4;
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid3, ref powerSettingGuid5, out var dcValueIndex5) == 0)
				{
					batteryPowerState.LowBatteryNotificationEnabled = dcValueIndex5 != 0;
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid3, ref powerSettingGuid6, out var dcValueIndex6) == 0 && dcValueIndex6 <= 100)
				{
					batteryPowerState.ReserveBatteryLevelDc = (int)dcValueIndex6;
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid3, ref powerSettingGuid7, out var dcValueIndex7) == 0 && dcValueIndex7 <= 100)
				{
					batteryPowerState.CriticalBatteryLevelDc = (int)dcValueIndex7;
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid3, ref powerSettingGuid8, out var dcValueIndex8) == 0 && dcValueIndex8 <= 3)
				{
					batteryPowerState.CriticalBatteryActionDc = (int)dcValueIndex8;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.ReadPowrProf", ex);
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings", writable: false);
			if (registryKey2 != null)
			{
				using (RegistryKey registryKey3 = registryKey2.OpenSubKey("8183ba9a-e910-48da-8769-14ae6dc1170a", writable: false))
				{
					using RegistryKey registryKey4 = registryKey2.OpenSubKey("9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469", writable: false);
					if (registryKey3?.GetValue("DCSettingIndex") is int lowBatteryLevelDc)
					{
						batteryPowerState.HasPolicyOverride = true;
						batteryPowerState.LowBatteryLevelDc = lowBatteryLevelDc;
					}
					if (registryKey4?.GetValue("DCSettingIndex") is int criticalBatteryLevelDc)
					{
						batteryPowerState.HasPolicyOverride = true;
						batteryPowerState.CriticalBatteryLevelDc = criticalBatteryLevelDc;
					}
				}
				using (RegistryKey registryKey5 = registryKey2.OpenSubKey("F3C5027D-CD16-4930-AA6B-90DB844A8F00", writable: false))
				{
					if (registryKey5?.GetValue("DCSettingIndex") is int reserveBatteryLevelDc)
					{
						batteryPowerState.ReserveBatteryLevelDc = reserveBatteryLevelDc;
					}
				}
				using RegistryKey registryKey6 = registryKey2.OpenSubKey("637EA02F-BBCB-4015-8E2C-A1C7B9C0B546", writable: false);
				if (registryKey6?.GetValue("DCSettingIndex") is int criticalBatteryActionDc)
				{
					batteryPowerState.CriticalBatteryActionDc = criticalBatteryActionDc;
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.ReadPolicyReg", ex2);
		}
		batteryPowerState.LowBatteryNotificationOptimized = batteryPowerState.HasPolicyOverride || (batteryPowerState.LowBatteryLevelDc >= 15 && batteryPowerState.CriticalBatteryLevelDc >= 10 && batteryPowerState.CriticalBatteryActionDc == 2);
		return batteryPowerState;
	}

	private static int NormalizeThreshold(int raw)
	{
		if (raw <= 0)
		{
			return 0;
		}
		if (raw >= 95)
		{
			return 100;
		}
		int[] array = new int[6] { 10, 20, 30, 40, 50, 100 };
		int result = 20;
		int num = int.MaxValue;
		int[] array2 = array;
		foreach (int num2 in array2)
		{
			int num3 = Math.Abs(raw - num2);
			if (num3 < num)
			{
				num = num3;
				result = num2;
			}
		}
		return result;
	}

	private static bool ImportRegContent(string regContent, string tempFileName, out string error)
	{
		error = null;
		string text = Path.Combine(Path.GetTempPath(), "qa98_" + Guid.NewGuid().ToString("N") + "_" + tempFileName);
		try
		{
			using (FileStream stream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				using StreamWriter streamWriter = new StreamWriter(stream, new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
				streamWriter.Write(regContent);
			}
			if (RunProcess("reg.exe", "import \"" + text + "\" /reg:64", out var stdErr))
			{
				return true;
			}
			if (RunProcess("regedit.exe", "/s \"" + text + "\"", out var stdErr2))
			{
				return true;
			}
			error = ((!string.IsNullOrWhiteSpace(stdErr)) ? stdErr : stdErr2);
			return false;
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.ImportRegContent", ex);
			error = Diag.UserReason(ex);
			return false;
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryPower.DeleteTempReg", ex2);
			}
		}
	}

	public static bool UnlockProcessorBoostSetting(out string error)
	{
		error = null;
		EnsurePowerBackup("Boost");
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: true) ?? registryKey.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: true);
			registryKey2?.SetValue("Attributes", 2, RegistryValueKind.DWord);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.UnlockBoostRegDirect", ex);
			error = Diag.UserReason(ex);
		}
		if (!IsBoostRegistryUnlocked(out var rawAttr))
		{
			ImportRegContent("Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7]\r\n\"Attributes\"=dword:00000002\r\n", "processor_performance_boost_mode.reg", out var error2);
			if (error == null)
			{
				error = error2;
			}
		}
		if (!IsBoostRegistryUnlocked(out rawAttr))
		{
			RunProcess("reg.exe", "add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7\" /v Attributes /t REG_DWORD /d 2 /f /reg:64", out var _);
		}
		bool flag = IsBoostRegistryUnlocked(out rawAttr);
		if (flag)
		{
			error = null;
		}
		return flag;
	}

	public static bool SetProcessorBoostMode(ProcessorBoostMode onBattery, ProcessorBoostMode pluggedIn, out string error)
	{
		error = null;
		EnsurePowerBackup("Boost");
		if (!IsBoostRegistryUnlocked(out var _))
		{
			UnlockProcessorBoostSetting(out error);
		}
		bool result = false;
		Guid subGroupOfPowerSettingsGuid = SubgroupProcessor;
		Guid powerSettingGuid = SettingProcBoostMode;
		try
		{
			foreach (Guid allPowerScheme in GetAllPowerSchemes())
			{
				Guid schemeGuid = allPowerScheme;
				uint num = PowerWriteDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, (uint)onBattery);
				uint num2 = PowerWriteACValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, (uint)pluggedIn);
				if (num == 0 && num2 == 0)
				{
					result = true;
				}
			}
			if (TryGetActiveSchemeGuid(out var scheme) && PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0)
			{
				result = true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.SetBoostMode", ex);
			error = Diag.UserReason(ex);
		}
		try
		{
			bool flag = RunPowerCfg($"-setdcvalueindex SCHEME_CURRENT 54533251-82be-4824-96c1-47b60b740d00 be337238-0d82-4146-a960-4f3749d470c7 {(uint)onBattery}");
			bool flag2 = RunPowerCfg($"-setacvalueindex SCHEME_CURRENT 54533251-82be-4824-96c1-47b60b740d00 be337238-0d82-4146-a960-4f3749d470c7 {(uint)pluggedIn}");
			bool flag3 = RunPowerCfg("-setactive SCHEME_CURRENT");
			if (flag & flag2 & flag3)
			{
				result = true;
				error = null;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.SetBoostPowerCfg", ex2);
			if (error == null)
			{
				error = Diag.UserReason(ex2);
			}
		}
		RaiseChanged();
		return result;
	}

	public static bool? ReadSaverDimsScreen()
	{
		try
		{
			if (!TryGetActiveSchemeGuid(out var scheme))
			{
				return null;
			}
			Guid subGroupOfPowerSettingsGuid = SubgroupEnergySaver;
			Guid powerSettingGuid = SettingEsBrightness;
			uint dcValueIndex;
			return (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out dcValueIndex) == 0) ? new bool?(EsBrightnessIsLowered(dcValueIndex)) : ((bool?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.ReadSaverDims", ex);
			return null;
		}
	}

	public static void SetSaverDimsScreen(bool lower)
	{
		uint num = EsBrightnessValue(lower);
		Guid subGroupOfPowerSettingsGuid = SubgroupEnergySaver;
		Guid powerSettingGuid = SettingEsBrightness;
		foreach (Guid allPowerScheme in GetAllPowerSchemes())
		{
			Guid schemeGuid = allPowerScheme;
			PowerWriteDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, num);
			PowerWriteACValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, num);
		}
		if (TryGetActiveSchemeGuid(out var scheme))
		{
			PowerSetActiveScheme(IntPtr.Zero, ref scheme);
		}
	}

	public static bool SetEnergySaverThreshold(int thresholdPercent, bool lowerBrightness, out string error)
	{
		error = null;
		int num = Math.Max(0, Math.Min(100, thresholdPercent));
		uint num2 = EsBrightnessValue(lowerBrightness);
		bool result = false;
		EnsurePowerBackup("Saver");
		try
		{
			Guid subGroupOfPowerSettingsGuid = SubgroupEnergySaver;
			Guid powerSettingGuid = SettingEsThreshold;
			Guid powerSettingGuid2 = SettingEsBrightness;
			foreach (Guid allPowerScheme in GetAllPowerSchemes())
			{
				Guid schemeGuid = allPowerScheme;
				uint num3 = PowerWriteDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, (uint)num);
				PowerWriteDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid2, num2);
				if (num3 == 0)
				{
					result = true;
				}
			}
			if (TryGetActiveSchemeGuid(out var scheme))
			{
				PowerSetActiveScheme(IntPtr.Zero, ref scheme);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.SetEnergySaver", ex);
			error = Diag.UserReason(ex);
		}
		try
		{
			bool flag = RunPowerCfg($"-setdcvalueindex SCHEME_CURRENT de830923-a562-41af-a086-e3a2c6bad2da e69653ca-cf7f-4f05-aa73-cb833fa90ad4 {num}");
			RunPowerCfg($"-setdcvalueindex SCHEME_CURRENT de830923-a562-41af-a086-e3a2c6bad2da 13d09884-f74e-474a-a852-b6bde8ad03a8 {num2}");
			bool flag2 = RunPowerCfg("-setactive SCHEME_CURRENT");
			if (flag & flag2)
			{
				result = true;
				error = null;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.SetEnergySaverPowerCfg", ex2);
			if (error == null)
			{
				error = Diag.UserReason(ex2);
			}
		}
		WindowsBatteryLevels.InvalidateCache();
		RaiseChanged();
		return result;
	}

	public static bool SetLowBatteryProtection(bool enable, out string error)
	{
		return SetLowBatteryProtection(enable, 25, 24, 20, out error);
	}

	public static bool SetLowBatteryProtection(bool enable, int lowPercent, int reservePercent, int criticalPercent, out string error)
	{
		return SetLowBatteryProtection(enable, lowPercent, reservePercent, criticalPercent, hibernateOff: false, out error);
	}

	public static bool SetLowBatteryProtection(bool enable, int lowPercent, int reservePercent, int criticalPercent, bool hibernateOff, out string error)
	{
		error = null;
		int num = Math.Max(3, Math.Min(80, criticalPercent));
		int num2 = Math.Max(num + 2, Math.Min(95, lowPercent));
		int num3 = Math.Max(num, Math.Min(num2, reservePercent));
		int num4 = BatteryPolicyLogic.CriticalAction(hibernateOff);
		bool flag = HasPowerBackup("Battery");
		if (enable)
		{
			EnsurePowerBackup("Battery");
		}
		bool flag2 = false;
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			IReadOnlyList<string> readOnlyList = BatteryPolicyLogic.OwnedKeys(ReadPolicyValues(registryKey), HasPowerBackup("Battery"), ReadBackupPolicyValues(registryKey));
			foreach (string item in readOnlyList)
			{
				try
				{
					using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + item, writable: true))
					{
						registryKey2?.DeleteValue("DCSettingIndex", throwOnMissingValue: false);
					}
					DeletePolicySubkeyIfEmpty(registryKey, item);
				}
				catch (Exception ex)
				{
					Diag.Silent("BatteryPower.DeletePolicySubkey", ex);
				}
			}
			if (!enable)
			{
				DeletePolicySubkeyIfEmpty(registryKey, "d8742dcb-3e6a-4b3c-b3fe-374623cdcf06");
			}
			if (readOnlyList.Count > 0)
			{
				RefreshMachinePolicy();
			}
			flag2 = true;
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.SetLowBatteryPolicyReg", ex2);
			error = Diag.UserReason(ex2);
		}
		uint value = (enable ? ((uint)num2) : 10u);
		uint value2 = (enable ? ((uint)num3) : 7u);
		uint value3 = (enable ? ((uint)num) : 5u);
		uint value4 = (enable ? ((uint)num4) : 2u);
		bool flag3 = false;
		try
		{
			Guid subgroupBattery = SubgroupBattery;
			Guid settingBattLowLevel = SettingBattLowLevel;
			Guid settingBattLowNotif = SettingBattLowNotif;
			Guid settingBattReserveLevel = SettingBattReserveLevel;
			Guid settingBattCriticalLevel = SettingBattCriticalLevel;
			Guid settingBattCriticalAction = SettingBattCriticalAction;
			bool waited = false;
			foreach (Guid allPowerScheme in GetAllPowerSchemes())
			{
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattLowLevel, value, ac: false, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattLowLevel, value, ac: true, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattLowNotif, 1u, ac: false, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattLowNotif, 1u, ac: true, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattReserveLevel, value2, ac: false, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattReserveLevel, value2, ac: true, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattCriticalLevel, value3, ac: false, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattCriticalLevel, value3, ac: true, enable, ref waited);
				WritePolicyAwarePowerIndex(allPowerScheme, subgroupBattery, settingBattCriticalAction, value4, ac: false, enable, ref waited);
			}
			if (TryGetActiveSchemeGuid(out var scheme))
			{
				flag3 = PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0;
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("BatteryPower.SetLowBatteryPowrProf", ex3);
			if (error == null)
			{
				error = Diag.UserReason(ex3);
			}
		}
		if (enable)
		{
			try
			{
				using (RegistryKey registryKey3 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
				{
					foreach (KeyValuePair<string, int> item2 in BatteryPolicyLogic.Targets(num2, num3, num, hibernateOff))
					{
						WritePolicyDword(registryKey3, item2.Key, item2.Value);
					}
					using (registryKey3.CreateSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\d8742dcb-3e6a-4b3c-b3fe-374623cdcf06", writable: true))
					{
					}
				}
				RefreshMachinePolicy();
			}
			catch (Exception ex4)
			{
				Diag.Silent("BatteryPower.WriteLowBatteryPolicy", ex4);
				flag2 = false;
				if (error == null)
				{
					error = Diag.UserReason(ex4);
				}
			}
		}
		bool flag4 = true;
		if (enable && !hibernateOff)
		{
			flag4 = SetHibernate(on: true);
			if (!flag4)
			{
				try
				{
					Guid subgroupBattery2 = SubgroupBattery;
					Guid settingBattCriticalAction2 = SettingBattCriticalAction;
					using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
					{
						WritePolicyDword(hklm, "637EA02F-BBCB-4015-8E2C-A1C7B9C0B546", 3);
					}
					RefreshMachinePolicy();
					bool waited2 = true;
					foreach (Guid allPowerScheme2 in GetAllPowerSchemes())
					{
						WritePolicyAwarePowerIndex(allPowerScheme2, subgroupBattery2, settingBattCriticalAction2, 3u, ac: false, applying: true, ref waited2);
					}
					if (TryGetActiveSchemeGuid(out var scheme2))
					{
						PowerSetActiveScheme(IntPtr.Zero, ref scheme2);
					}
					flag4 = true;
				}
				catch (Exception ex5)
				{
					Diag.Silent("BatteryPower.CriticalShutdownFallback", ex5);
				}
			}
		}
		else if (!enable & flag)
		{
			bool flag5 = RestorePowerBackup("Battery");
			RefreshMachinePolicy();
			WindowsBatteryLevels.InvalidateCache();
			RaiseChanged();
			if (!flag5 && error == null)
			{
				error = (LanguageManager.IsEnglish ? "Could not restore the saved power settings." : "Không trả được thiết lập nguồn đã lưu.");
			}
			return flag5;
		}
		WindowsBatteryLevels.InvalidateCache();
		RaiseChanged();
		bool num5 = flag2 & flag3 & flag4;
		if (!num5 && error == null)
		{
			error = (LanguageManager.IsEnglish ? "Low-battery protection could not be verified." : "Không xác nhận được cấu hình bảo vệ pin yếu.");
		}
		return num5;
	}

	private static Dictionary<string, int?> ReadPolicyValues(RegistryKey hklm64)
	{
		Dictionary<string, int?> dictionary = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
		string[] writtenKeys = BatteryPolicyLogic.WrittenKeys;
		foreach (string text in writtenKeys)
		{
			using RegistryKey registryKey = hklm64.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + text, writable: false);
			object obj = registryKey?.GetValue("DCSettingIndex");
			dictionary[text] = ((obj != null) ? new int?(BkInt(obj)) : ((int?)null));
		}
		return dictionary;
	}

	private static Dictionary<string, int?> ReadBackupPolicyValues(RegistryKey hklm64)
	{
		Dictionary<string, int?> dictionary = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
		using RegistryKey registryKey = hklm64.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\Battery", writable: false);
		if (registryKey == null)
		{
			return dictionary;
		}
		string[] policyBatterySubkeys = PolicyBatterySubkeys;
		foreach (string text in policyBatterySubkeys)
		{
			object value = registryKey.GetValue("pol|" + text + "|DCSettingIndex");
			dictionary[text] = ((value != null) ? new int?(BkInt(value)) : ((int?)null));
		}
		return dictionary;
	}

	private static void DeletePolicySubkeyIfEmpty(RegistryKey hklm64, string sub)
	{
		using RegistryKey registryKey = hklm64.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings", writable: true);
		if (registryKey == null)
		{
			return;
		}
		bool flag;
		using (RegistryKey registryKey2 = registryKey.OpenSubKey(sub, writable: false))
		{
			if (registryKey2 == null)
			{
				return;
			}
			flag = registryKey2.ValueCount == 0 && registryKey2.SubKeyCount == 0;
		}
		if (flag)
		{
			registryKey.DeleteSubKey(sub, throwOnMissingSubKey: false);
		}
	}

	[DllImport("userenv.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool RefreshPolicyEx([MarshalAs(UnmanagedType.Bool)] bool bMachine, uint dwOptions);

	private static void RefreshMachinePolicy()
	{
		try
		{
			RefreshPolicyEx(bMachine: true, 1u);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.RefreshPolicy", ex);
		}
	}

	private static void WritePolicyAwarePowerIndex(Guid scheme, Guid sub, Guid setting, uint value, bool ac, bool applying, ref bool waited)
	{
		int num = 0;
		while (true)
		{
			try
			{
				WriteVerifiedPowerIndex(scheme, sub, setting, value, ac);
				if (num > 0)
				{
					waited = true;
				}
				break;
			}
			catch (Win32Exception ex) when (ex.NativeErrorCode == 1260)
			{
				if (waited || num >= 12)
				{
					waited = true;
					if (BatteryPolicyLogic.TolerateBlocked(ex.NativeErrorCode, applying))
					{
						Diag.Silent("BatteryPower.PowerIndexBlocked", ex);
						break;
					}
					throw;
				}
				if (num == 0)
				{
					RefreshMachinePolicy();
				}
				Thread.Sleep(500);
			}
			num++;
		}
	}

	[DllImport("powrprof.dll")]
	[return: MarshalAs(UnmanagedType.U1)]
	private static extern bool IsPwrHibernateAllowed();

	[DllImport("powrprof.dll")]
	private static extern uint CallNtPowerInformation(int level, ref byte input, int inputLen, nint output, int outputLen);

	[DllImport("ntdll.dll")]
	private static extern int RtlAdjustPrivilege(int privilege, [MarshalAs(UnmanagedType.U1)] bool enable, [MarshalAs(UnmanagedType.U1)] bool currentThread, out byte wasEnabled);

	private static bool ReserveHiberFileApi(bool on)
	{
		RtlAdjustPrivilege(15, enable: true, currentThread: false, out var _);
		byte input = (on ? ((byte)1) : ((byte)0));
		return CallNtPowerInformation(10, ref input, 1, IntPtr.Zero, 0) == 0;
	}

	public static bool SetHibernate(bool on)
	{
		return HibernateLogic.Set(on, () => RunPowerCfg(on ? "/hibernate on" : "/hibernate off"), () => ReserveHiberFileApi(on), IsPwrHibernateAllowed);
	}

	private static void WriteVerifiedPowerIndex(Guid scheme, Guid sub, Guid setting, uint value, bool ac)
	{
		uint num = (ac ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value) : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value));
		if (num != 0)
		{
			throw new Win32Exception((int)num);
		}
		num = (ac ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out var acValueIndex) : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out acValueIndex));
		if (num != 0)
		{
			throw new Win32Exception((int)num);
		}
		if (acValueIndex != value)
		{
			throw new InvalidOperationException(LanguageManager.IsEnglish ? "Power setting readback failed." : "Đọc lại thiết lập nguồn không khớp.");
		}
	}

	public static OneClickOptimizationReport RunOneClickOptimization(int lowPercent = 25, int reservePercent = 24, int criticalPercent = 20, bool en = false, bool hibernateOff = false, IProgress<int> progress = null)
	{
		OneClickOptimizationReport oneClickOptimizationReport = new OneClickOptimizationReport();
		progress?.Report(5);
		LeaveUltimatePerformance();
		bool flag = IsBoostRegistryUnlocked(out var _);
		bool flag2 = UnlockProcessorBoostSetting(out var error);
		bool flag3 = SetProcessorBoostMode(ProcessorBoostMode.Disabled, ProcessorBoostMode.Aggressive, out var error2);
		bool flag4 = flag2 & flag3;
		oneClickOptimizationReport.Steps.Add(new OneClickStepReport
		{
			Title = (en ? "1. Disable CPU Turbo Boost on battery" : "1. Tắt tăng tốc CPU (Turbo Boost) khi dùng pin"),
			ActionDone = ((!en) ? (flag ? "Khóa Registry (Attributes = 2) đã có sẵn. Đã đặt chế độ Khi dùng pin = Disabled (0 - Tắt Turbo), Khi cắm sạc = Aggressive (2)." : "Đã cài file processor_performance_boost_mode.reg mở khóa tùy chọn ẩn (Attributes = 2) và đặt Khi dùng pin = Disabled (0 - Tắt Turbo), Khi cắm sạc = Aggressive (2).") : (flag ? "Registry key (Attributes = 2) was already unlocked. Set On battery = Disabled (0), Plugged in = Aggressive (2)." : "Installed processor_performance_boost_mode.reg (Attributes = 2) and set On battery = Disabled (0), Plugged in = Aggressive (2).")),
			Success = flag4,
			ErrorMessage = (flag4 ? null : (error2 ?? error ?? (en ? "Failed to write processor boost mode." : "Không ghi được cấu hình Turbo Boost.")))
		});
		progress?.Report(40);
		bool flag5 = SetEnergySaverThreshold(100, lowerBrightness: true, out var error3);
		oneClickOptimizationReport.Steps.Add(new OneClickStepReport
		{
			Title = (en ? "2. Enable Windows Energy Saver (Always = 100%)" : "2. Bật chế độ Tiết kiệm pin của Windows (Luôn luôn = 100%)"),
			ActionDone = (en ? "Set automatic Energy Saver threshold on battery to Always (100%) and enabled lower screen brightness." : "Đã đặt tự động bật Tiết kiệm pin khi dùng pin ở mức Luôn luôn (100%) kèm giảm nhẹ độ sáng màn hình."),
			Success = flag5,
			ErrorMessage = (flag5 ? null : (error3 ?? (en ? "Failed to set Energy Saver threshold." : "Không đặt được ngưỡng Tiết kiệm pin.")))
		});
		progress?.Report(70);
		int num = Math.Max(3, Math.Min(80, criticalPercent));
		int num2 = Math.Max(num + 2, Math.Min(95, lowPercent));
		int num3 = Math.Max(num, Math.Min(num2, reservePercent));
		bool flag6 = SetLowBatteryProtection(enable: true, num2, num3, num, hibernateOff, out var error4);
		oneClickOptimizationReport.Steps.Add(new OneClickStepReport
		{
			Title = ((!hibernateOff) ? (en ? $"3. Early Low-Battery Warning ({num2}%) & Safe Hibernate ({num}%)" : $"3. Bật cảnh báo pin yếu sớm ({num2}%) & Tự tắt máy bảo vệ pin ({num}%)") : (en ? $"3. Early Low-Battery Warning ({num2}%) & Safe Shut Down ({num}%)" : $"3. Bật cảnh báo pin yếu sớm ({num2}%) & Tự tắt máy bảo vệ pin ({num}%)")),
			ActionDone = ((!hibernateOff) ? (en ? $"Applied low-battery protection policy: Low warning = {num2}%, Reserve = {num3}%, Critical = {num}% (Hibernate) and enabled Windows Hibernate." : $"Đã cài cấu hình bảo vệ pin yếu vào Registry Policy & Power Plan: Nhắc cắm sạc lúc {num2}% · Pin dự trữ {num3}% · Tự lưu việc & Ngủ đông (Hibernate) lúc {num}%.") : (en ? $"Applied low-battery protection policy: Low warning = {num2}%, Reserve = {num3}%, Critical = {num}% (Shut down, Hibernate stays off)." : $"Đã cài cấu hình bảo vệ pin yếu vào Registry Policy & Power Plan: Nhắc cắm sạc lúc {num2}% · Pin dự trữ {num3}% · Tắt máy (Shut down) lúc {num}%, giữ Ngủ đông tắt.")),
			Success = flag6,
			ErrorMessage = (flag6 ? null : (error4 ?? (en ? "Failed to apply low-battery policy." : "Không ghi được cấu hình bảo vệ pin yếu.")))
		});
		progress?.Report(100);
		return oneClickOptimizationReport;
	}

	private static void WritePolicyDword(RegistryKey hklm64, string settingGuid, int value)
	{
		string text = "SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + settingGuid;
		using RegistryKey registryKey = hklm64.OpenSubKey(text, writable: true) ?? hklm64.CreateSubKey(text, writable: true);
		registryKey?.SetValue("DCSettingIndex", value, RegistryValueKind.DWord);
	}

	private static int BkInt(object v, int fallback = 0)
	{
		try
		{
			return (v == null) ? fallback : Convert.ToInt32(v, CultureInfo.InvariantCulture);
		}
		catch
		{
			return fallback;
		}
	}

	private static (Guid Sub, Guid Setting, bool Ac, bool Dc)[] SectionSettings(string section)
	{
		if (!(section == "Boost"))
		{
			if (!(section == "Saver"))
			{
				return new (Guid, Guid, bool, bool)[5]
				{
					(SubgroupBattery, SettingBattLowLevel, true, true),
					(SubgroupBattery, SettingBattLowNotif, true, true),
					(SubgroupBattery, SettingBattReserveLevel, true, true),
					(SubgroupBattery, SettingBattCriticalLevel, true, true),
					(SubgroupBattery, SettingBattCriticalAction, true, true)
				};
			}
			return new (Guid, Guid, bool, bool)[2]
			{
				(SubgroupEnergySaver, SettingEsThreshold, false, true),
				(SubgroupEnergySaver, SettingEsBrightness, false, true)
			};
		}
		return new (Guid, Guid, bool, bool)[1] { (SubgroupProcessor, SettingProcBoostMode, true, true) };
	}

	private static string PlanValueName(Guid scheme, Guid sub, Guid setting, string acdc)
	{
		return "plan|" + scheme.ToString("D") + "|" + sub.ToString("D") + "|" + setting.ToString("D") + "|" + acdc;
	}

	private static bool HasPowerBackup(string section)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\" + section, writable: false);
			return registryKey2 != null && BkInt(registryKey2.GetValue("Captured")) == 1;
		}
		catch
		{
			return false;
		}
	}

	private static void DiscardPowerBackup(string section)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			registryKey.DeleteSubKeyTree("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\" + section, throwOnMissingSubKey: false);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.DiscardBackup", ex);
		}
	}

	private static void EnsurePowerBackup(string section)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\" + section, writable: true);
			if (registryKey2 == null || BkInt(registryKey2.GetValue("Captured")) == 1)
			{
				return;
			}
			foreach (Guid allPowerScheme in GetAllPowerSchemes())
			{
				(Guid, Guid, bool, bool)[] array = SectionSettings(section);
				for (int i = 0; i < array.Length; i++)
				{
					(Guid, Guid, bool, bool) tuple = array[i];
					Guid item = tuple.Item1;
					Guid item2 = tuple.Item2;
					bool item3 = tuple.Item3;
					bool item4 = tuple.Item4;
					Guid schemeGuid = allPowerScheme;
					Guid subGroupOfPowerSettingsGuid = item;
					Guid powerSettingGuid = item2;
					if (item3 && PowerReadACValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var acValueIndex) == 0)
					{
						registryKey2.SetValue(PlanValueName(allPowerScheme, item, item2, "AC"), (int)acValueIndex, RegistryValueKind.DWord);
					}
					if (item4 && PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var dcValueIndex) == 0)
					{
						registryKey2.SetValue(PlanValueName(allPowerScheme, item, item2, "DC"), (int)dcValueIndex, RegistryValueKind.DWord);
					}
				}
			}
			if (section == "Boost")
			{
				using RegistryKey registryKey3 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: false);
				object obj = registryKey3?.GetValue("Attributes");
				registryKey2.SetValue("attr.Exists", (obj != null) ? 1 : 0, RegistryValueKind.DWord);
				if (obj != null)
				{
					registryKey2.SetValue("attr", BkInt(obj), RegistryValueKind.DWord);
				}
			}
			else if (section == "Battery")
			{
				using RegistryKey registryKey4 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings", writable: false);
				string[] policyBatterySubkeys = PolicyBatterySubkeys;
				foreach (string text in policyBatterySubkeys)
				{
					using RegistryKey registryKey5 = registryKey4?.OpenSubKey(text, writable: false);
					registryKey2.SetValue("pol|" + text + ".Exists", (registryKey5 != null) ? 1 : 0, RegistryValueKind.DWord);
					if (registryKey5 == null)
					{
						continue;
					}
					string[] policyIndexValues = PolicyIndexValues;
					foreach (string text2 in policyIndexValues)
					{
						object value = registryKey5.GetValue(text2);
						if (value != null)
						{
							registryKey2.SetValue("pol|" + text + "|" + text2, BkInt(value), RegistryValueKind.DWord);
						}
					}
				}
			}
			registryKey2.SetValue("Captured", 1, RegistryValueKind.DWord);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.Backup", ex);
		}
	}

	private static bool RestorePowerBackup(string section)
	{
		try
		{
			using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\" + section, writable: false);
				if (registryKey2 == null || BkInt(registryKey2.GetValue("Captured")) != 1)
				{
					return false;
				}
				string[] valueNames = registryKey2.GetValueNames();
				foreach (string text in valueNames)
				{
					if (text.StartsWith("plan|", StringComparison.Ordinal))
					{
						string[] array = text.Split('|');
						if (array.Length != 5 || !Guid.TryParse(array[1], out var result) || !Guid.TryParse(array[2], out var result2) || !Guid.TryParse(array[3], out var result3))
						{
							return false;
						}
						uint num = (uint)BkInt(registryKey2.GetValue(text));
						if (array[4] != "AC" && array[4] != "DC")
						{
							return false;
						}
						if (((array[4] == "AC") ? PowerWriteACValueIndex(IntPtr.Zero, ref result, ref result2, ref result3, num) : PowerWriteDCValueIndex(IntPtr.Zero, ref result, ref result2, ref result3, num)) != 0)
						{
							return false;
						}
						if (((array[4] == "AC") ? PowerReadACValueIndex(IntPtr.Zero, ref result, ref result2, ref result3, out var acValueIndex) : PowerReadDCValueIndex(IntPtr.Zero, ref result, ref result2, ref result3, out acValueIndex)) != 0 || acValueIndex != num)
						{
							return false;
						}
					}
				}
				if (section == "Boost" && registryKey2.GetValue("attr.Exists") != null)
				{
					using RegistryKey registryKey3 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: true);
					if (registryKey3 != null)
					{
						if (BkInt(registryKey2.GetValue("attr.Exists")) == 1)
						{
							registryKey3.SetValue("Attributes", BkInt(registryKey2.GetValue("attr"), 1), RegistryValueKind.DWord);
						}
						else
						{
							registryKey3.DeleteValue("Attributes", throwOnMissingValue: false);
						}
					}
				}
				else if (section == "Battery")
				{
					valueNames = PolicyBatterySubkeys;
					foreach (string text2 in valueNames)
					{
						object value = registryKey2.GetValue("pol|" + text2 + ".Exists");
						if (value == null)
						{
							continue;
						}
						if (BkInt(value) == 0)
						{
							using (RegistryKey registryKey4 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings", writable: true))
							{
								registryKey4?.DeleteSubKeyTree(text2, throwOnMissingSubKey: false);
							}
							continue;
						}
						using RegistryKey registryKey5 = registryKey.CreateSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + text2, writable: true);
						string[] policyIndexValues = PolicyIndexValues;
						foreach (string text3 in policyIndexValues)
						{
							object value2 = registryKey2.GetValue("pol|" + text2 + "|" + text3);
							if (value2 != null)
							{
								registryKey5.SetValue(text3, BkInt(value2), RegistryValueKind.DWord);
							}
							else
							{
								registryKey5.DeleteValue(text3, throwOnMissingValue: false);
							}
						}
					}
				}
			}
			if (!TryGetActiveSchemeGuid(out var scheme) || PowerSetActiveScheme(IntPtr.Zero, ref scheme) != 0)
			{
				return false;
			}
			using (RegistryKey registryKey6 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using RegistryKey registryKey7 = registryKey6.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\PowerBackup\\" + section, writable: false);
				if (registryKey7 == null)
				{
					return false;
				}
				if (section == "Boost")
				{
					using RegistryKey registryKey8 = registryKey6.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7");
					object objB = ((BkInt(registryKey7.GetValue("attr.Exists")) == 1) ? registryKey7.GetValue("attr") : null);
					if (!object.Equals(registryKey8?.GetValue("Attributes"), objB))
					{
						return false;
					}
				}
				if (section == "Battery")
				{
					string[] valueNames = PolicyBatterySubkeys;
					foreach (string text4 in valueNames)
					{
						object value3 = registryKey7.GetValue("pol|" + text4 + ".Exists");
						if (value3 == null)
						{
							return false;
						}
						using RegistryKey registryKey9 = registryKey6.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + text4);
						if (BkInt(value3) == 1 != (registryKey9 != null))
						{
							return false;
						}
						string[] policyIndexValues = PolicyIndexValues;
						foreach (string text5 in policyIndexValues)
						{
							if (!object.Equals(registryKey9?.GetValue(text5), registryKey7.GetValue("pol|" + text4 + "|" + text5)))
							{
								return false;
							}
						}
					}
				}
			}
			DiscardPowerBackup(section);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.RestoreBackup", ex);
			return false;
		}
	}

	public static bool RestoreBoostRegistryDefault()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7", writable: true);
			if (registryKey2 != null)
			{
				registryKey2.SetValue("Attributes", 1, RegistryValueKind.DWord);
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.RestoreBoostRegDefault", ex);
		}
		return false;
	}

	public static bool RestoreWindowsDefaults(out string error)
	{
		bool flag = HasPowerBackup("Boost");
		bool flag2 = HasPowerBackup("Saver");
		bool flag3 = SetProcessorBoostMode(ProcessorBoostMode.Aggressive, ProcessorBoostMode.Aggressive, out var error2);
		RestoreBoostRegistryDefault();
		bool flag4 = SetEnergySaverThreshold(20, lowerBrightness: true, out var error3);
		bool flag5 = SetLowBatteryProtection(enable: false, out var error4);
		if (flag)
		{
			RestorePowerBackup("Boost");
		}
		else
		{
			DiscardPowerBackup("Boost");
		}
		if (flag2)
		{
			RestorePowerBackup("Saver");
		}
		else
		{
			DiscardPowerBackup("Saver");
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling", writable: true);
			if (registryKey != null && registryKey.GetValue("PowerThrottlingOff") != null)
			{
				registryKey.DeleteValue("PowerThrottlingOff", throwOnMissingValue: false);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.RestoreThrottling", ex);
		}
		RunPowerCfg("-overlaysetactive 00000000-0000-0000-0000-000000000000");
		WindowsBatteryLevels.InvalidateCache();
		RaiseChanged();
		error = error2 ?? error3 ?? error4;
		return flag3 & flag4 & flag5;
	}

	public static bool ApplyAll(ProcessorBoostMode boostOnBattery, ProcessorBoostMode boostPluggedIn, int energySaverThresholdDc, bool lowerBrightnessOnSaver, bool enableLowBatteryProtection, out string error)
	{
		bool flag = SetProcessorBoostMode(boostOnBattery, boostPluggedIn, out var error2);
		bool flag2 = SetEnergySaverThreshold(energySaverThresholdDc, lowerBrightnessOnSaver, out var error3);
		bool flag3 = SetLowBatteryProtection(enableLowBatteryProtection, out var error4);
		error = error2 ?? error3 ?? error4;
		return flag & flag2 & flag3;
	}

	public static void OpenWindowsPowerOptionsDialog()
	{
		try
		{
			UnlockProcessorBoostSetting(out var _);
			Process.Start(new ProcessStartInfo("control.exe", "powercfg.cpl,,3")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.OpenControlPanel", ex);
		}
	}

	public static string BuildRegFileContent(bool enableLowBatteryNotification)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("Windows Registry Editor Version 5.00");
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7]");
		stringBuilder.AppendLine("\"Attributes\"=dword:00000002");
		stringBuilder.AppendLine();
		if (enableLowBatteryNotification)
		{
			stringBuilder.AppendLine("[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\8183ba9a-e910-48da-8769-14ae6dc1170a]");
			stringBuilder.AppendLine("\"DCSettingIndex\"=dword:00000019");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\f3c5027d-cd16-4930-aa6b-90db844a8f00]");
			stringBuilder.AppendLine("\"DCSettingIndex\"=dword:00000018");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469]");
			stringBuilder.AppendLine("\"DCSettingIndex\"=dword:00000014");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("[HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\637ea02f-bbcb-4015-8e2c-a1c7b9c0b546]");
			stringBuilder.AppendLine("\"DCSettingIndex\"=dword:00000002");
		}
		else
		{
			string[] policyBatterySubkeys = PolicyBatterySubkeys;
			foreach (string text in policyBatterySubkeys)
			{
				stringBuilder.AppendLine("[-HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\" + text.ToLowerInvariant() + "]");
			}
		}
		return stringBuilder.ToString();
	}

	public static string FormatSummaryText(BatteryPowerState st, bool en = false)
	{
		if (st == null)
		{
			st = GetState();
		}
		if (en)
		{
			string value = (st.IsTurboDisabledOnBattery ? "Turbo on Battery: OFF" : $"Turbo on Battery: {st.BoostOnBattery}");
			string value2;
			if (st.EnergySaverThresholdDc >= 100)
			{
				value2 = "Energy Saver: Always ON (100%)";
			}
			else
			{
				value2 = ((st.EnergySaverThresholdDc <= 0) ? "Energy Saver: Off" : $"Energy Saver: Auto at {st.EnergySaverThresholdDc}%");
			}
			string value3 = (st.LowBatteryNotificationOptimized ? "Low-Bat Alert: ON (25%/20%)" : $"Low-Bat Alert: {st.LowBatteryLevelDc}%/{st.CriticalBatteryLevelDc}%");
			return $"{value} · {value2} · {value3}";
		}
		string value4 = (st.IsTurboDisabledOnBattery ? "Turbo khi dùng pin: Đã tắt" : $"Turbo khi dùng pin: {st.BoostOnBattery}");
		string value5;
		if (st.EnergySaverThresholdDc >= 100)
		{
			value5 = "Tiết kiệm pin: Luôn bật (100%)";
		}
		else
		{
			value5 = ((st.EnergySaverThresholdDc <= 0) ? "Tiết kiệm pin: Tắt tự động" : $"Tiết kiệm pin: Tự bật ở {st.EnergySaverThresholdDc}%");
		}
		string value6 = (st.LowBatteryNotificationOptimized ? "Báo pin yếu: Đã bật (25%/20%)" : $"Báo pin yếu: {st.LowBatteryLevelDc}%/{st.CriticalBatteryLevelDc}%");
		return $"{value4} · {value5} · {value6}";
	}

	private static bool RunPowerCfg(string arguments)
	{
		string stdErr;
		return RunProcess("powercfg.exe", arguments, out stdErr);
	}

	private static bool RunPowerCfgOut(string arguments, out string stdout)
	{
		stdout = "";
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("powercfg.exe", arguments)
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
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(6000))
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
			if (task.Wait(3000))
			{
				stdout = task.Result ?? "";
			}
			return process.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}

	private static string FindSchemeGuidByName(string listOutput, string name)
	{
		string[] array = (listOutput ?? "").Split('\n');
		foreach (string text in array)
		{
			if (text.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				Match match = _guidRx.Match(text);
				if (match.Success)
				{
					return match.Value;
				}
			}
		}
		return null;
	}

	public static bool EnableUltimatePerformance(out string log)
	{
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = true;
		RunPowerCfgOut("-list", out var stdout);
		string text = FindSchemeGuidByName(stdout, "Ultimate Performance") ?? FindSchemeGuidByName(stdout, "Hiệu năng tối ưu");
		if (string.IsNullOrEmpty(text) && RunPowerCfgOut("-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", out var stdout2))
		{
			Match match = _guidRx.Match(stdout2 ?? "");
			if (match.Success)
			{
				text = match.Value;
			}
		}
		if (!string.IsNullOrEmpty(text))
		{
			Guid? guid = (TryGetActiveSchemeGuid(out var scheme) ? new Guid?(scheme) : ((Guid?)null));
			flag &= RunPowerCfg("-setactive " + text);
			if (Guid.TryParse(text, out var result))
			{
				CarryOverSchemeSettings(guid, result);
			}
			stringBuilder.Append("Gói nguồn: Ultimate Performance. ");
		}
		else
		{
			flag = false;
			stringBuilder.Append("Không bật được gói Ultimate Performance (máy có thể chặn). ");
		}
		RunPowerCfg("-setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 100");
		RunPowerCfg("-setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 100");
		RunPowerCfg("-setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 100");
		RunPowerCfg("-setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 100");
		RunPowerCfg("-setacvalueindex SCHEME_CURRENT SUB_PROCESSOR SYSCOOLPOL 0");
		RunPowerCfg("-setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR SYSCOOLPOL 0");
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling");
			registryKey?.SetValue("PowerThrottlingOff", 1, RegistryValueKind.DWord);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.ThrottlingOff", ex);
		}
		RunPowerCfg("-setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE 2");
		RunPowerCfg("-setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE 2");
		RunPowerCfg("-setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCFREQMAX 0");
		RunPowerCfg("-setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCFREQMAX 0");
		RunPowerCfg("-overlaysetactive ded574b5-45a0-4f42-8737-46345c09c238");
		RunPowerCfg("-setactive SCHEME_CURRENT");
		stringBuilder.Append("CPU 100% + làm mát Active + rút sạc chạy ngang cắm sạc (tắt Power Throttling, Turbo Aggressive, bỏ giới hạn xung, Power mode Best Performance).");
		log = stringBuilder.ToString();
		return flag;
	}

	private static void CarryOverSchemeSettings(Guid? from, Guid to)
	{
		if (!BatteryPolicyLogic.NeedsCarryOver(from, to))
		{
			return;
		}
		(Guid, Guid, string)[] carryOverSettings = BatteryPolicyLogic.CarryOverSettings;
		for (int i = 0; i < carryOverSettings.Length; i++)
		{
			var (guid, guid2, text) = carryOverSettings[i];
			try
			{
				Guid schemeGuid = from.Value;
				Guid schemeGuid2 = to;
				Guid subGroupOfPowerSettingsGuid = guid;
				Guid powerSettingGuid = guid2;
				if (PowerReadACValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var acValueIndex) == 0)
				{
					PowerWriteACValueIndex(IntPtr.Zero, ref schemeGuid2, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, acValueIndex);
				}
				if (PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, out var dcValueIndex) == 0)
				{
					PowerWriteDCValueIndex(IntPtr.Zero, ref schemeGuid2, ref subGroupOfPowerSettingsGuid, ref powerSettingGuid, dcValueIndex);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryPower.CarryOver." + text, ex);
			}
		}
		try
		{
			if (TryGetActiveSchemeGuid(out var scheme))
			{
				PowerSetActiveScheme(IntPtr.Zero, ref scheme);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.CarryOver.apply", ex2);
		}
	}

	private static string SystemManufacturer()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\BIOS");
			return ((registryKey?.GetValue("SystemManufacturer") as string) ?? "").Trim();
		}
		catch
		{
			return "";
		}
	}

	private static string FindCctk()
	{
		string[] array = new string[3] { "C:\\Program Files (x86)\\Dell\\Command Configure\\X86_64\\cctk.exe", "C:\\Program Files (x86)\\Dell\\Command Configure\\X86\\cctk.exe", "C:\\Program Files\\Dell\\Command Configure\\X86_64\\cctk.exe" };
		foreach (string text in array)
		{
			if (File.Exists(text))
			{
				return text;
			}
		}
		return null;
	}

	public static string TryVendorMaxPerformance()
	{
		string text = SystemManufacturer();
		if (text.IndexOf("Dell", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			string text2 = FindCctk();
			if (text2 != null)
			{
				if (!RunProcess(text2, "--ThermalManagement=UltraPerformance", out var stdErr))
				{
					return "Dell: có cctk nhưng chưa đặt được Ultra Performance (" + (stdErr ?? "").Trim() + ").";
				}
				return "Dell: đã đặt Thermal Management = Ultra Performance.";
			}
			return "Dell: chưa cài Dell Command | Configure (cctk) nên CA05 chưa tự bật Ultra Performance. Mở Dell Power Manager → Thermal Management → Ultra Performance để bật tay.";
		}
		if (text.IndexOf("LENOVO", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Lenovo: chỉnh 'Intelligent Cooling / Performance' trong Lenovo Vantage để ép hiệu năng cao nhất.";
		}
		if (text.IndexOf("HP", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Hewlett", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "HP: chọn chế độ Performance trong HP Command Center / myHP để ép hiệu năng cao nhất.";
		}
		return null;
	}

	private static bool IsUltimateActive()
	{
		try
		{
			if (!TryGetActiveSchemeGuid(out var scheme))
			{
				return false;
			}
			RunPowerCfgOut("-list", out var stdout);
			string text = FindSchemeGuidByName(stdout, "Ultimate Performance") ?? FindSchemeGuidByName(stdout, "Hiệu năng tối ưu");
			Guid result;
			return !string.IsNullOrEmpty(text) && Guid.TryParse(text, out result) && result == scheme;
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.IsUltimate", ex);
			return false;
		}
	}

	private static void LeaveUltimatePerformance()
	{
		try
		{
			if (!TryGetActiveSchemeGuid(out var scheme))
			{
				return;
			}
			RunPowerCfgOut("-list", out var stdout);
			string text = FindSchemeGuidByName(stdout, "Ultimate Performance") ?? FindSchemeGuidByName(stdout, "Hiệu năng tối ưu");
			if (string.IsNullOrEmpty(text) || !Guid.TryParse(text, out var result) || result != scheme)
			{
				return;
			}
			RestoreBalancedScheme();
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling", writable: true))
			{
				if (registryKey != null && registryKey.GetValue("PowerThrottlingOff") != null)
				{
					registryKey.DeleteValue("PowerThrottlingOff", throwOnMissingValue: false);
				}
			}
			RunPowerCfg("-overlaysetactive 00000000-0000-0000-0000-000000000000");
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryPower.LeaveUltimate", ex);
		}
	}

	public static void RestoreBalancedScheme()
	{
		Guid? guid = (TryGetActiveSchemeGuid(out var scheme) ? new Guid?(scheme) : ((Guid?)null));
		RunPowerCfg("-setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
		CarryOverSchemeSettings(guid, new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"));
		RunPowerCfg("-setacvalueindex 381b4222-f694-41f0-9685-ff5bb260df2e SUB_PROCESSOR PROCTHROTTLEMIN 5");
		RunPowerCfg("-setdcvalueindex 381b4222-f694-41f0-9685-ff5bb260df2e SUB_PROCESSOR PROCTHROTTLEMIN 5");
		RunPowerCfg("-setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
	}

	public static BatteryModePreset PreviewMode(BatteryMode mode)
	{
		return mode switch
		{
			BatteryMode.EcoMax => new BatteryModePreset(ProcessorBoostMode.Disabled, ProcessorBoostMode.Disabled, 100, LowerBrightness: true, 30, 28, 25, UltimatePerformance: false), 
			BatteryMode.Balanced => new BatteryModePreset(ProcessorBoostMode.EfficientEnabled, ProcessorBoostMode.Aggressive, 30, LowerBrightness: true, 25, 24, 20, UltimatePerformance: false), 
			BatteryMode.MaxPerformance => new BatteryModePreset(ProcessorBoostMode.Aggressive, ProcessorBoostMode.Aggressive, 0, LowerBrightness: false, 20, 18, 15, UltimatePerformance: true), 
			_ => throw new ArgumentOutOfRangeException("mode"), 
		};
	}

	public static bool ApplyMode(BatteryMode mode, out string error, out string powerLog, out string vendorNote)
	{
		return ApplyMode(mode, hibernateOff: false, out error, out powerLog, out vendorNote);
	}

	public static bool ApplyMode(BatteryMode mode, bool hibernateOff, out string error, out string powerLog, out string vendorNote)
	{
		BatteryModePreset batteryModePreset = PreviewMode(mode);
		powerLog = null;
		vendorNote = null;
		bool flag = true;
		if (batteryModePreset.UltimatePerformance)
		{
			flag = EnableUltimatePerformance(out powerLog);
			vendorNote = TryVendorMaxPerformance();
		}
		else
		{
			LeaveUltimatePerformance();
		}
		bool flag2 = SetProcessorBoostMode(batteryModePreset.BoostDc, batteryModePreset.BoostAc, out var error2);
		bool flag3 = SetEnergySaverThreshold(batteryModePreset.EnergySaverDc, batteryModePreset.LowerBrightness, out var error3);
		bool flag4 = SetLowBatteryProtection(enable: true, batteryModePreset.LowPercent, batteryModePreset.ReservePercent, batteryModePreset.CriticalPercent, hibernateOff, out var error4);
		error = error2 ?? error3 ?? error4;
		return flag2 & flag3 & flag4 & flag;
	}

	public static bool ModeApplied(BatteryMode mode, BatteryPowerState st, int? criticalAction = null)
	{
		if (st == null)
		{
			return false;
		}
		BatteryModePreset batteryModePreset = PreviewMode(mode);
		if (!batteryModePreset.UltimatePerformance && st.UltimateActive)
		{
			return false;
		}
		if (st.BoostOnBattery == batteryModePreset.BoostDc && st.BoostPluggedIn == batteryModePreset.BoostAc && st.EnergySaverThresholdDc == NormalizeThreshold(batteryModePreset.EnergySaverDc) && st.LowBatteryLevelDc == batteryModePreset.LowPercent && st.CriticalBatteryLevelDc == batteryModePreset.CriticalPercent)
		{
			if (criticalAction.HasValue)
			{
				if (st.ReserveBatteryLevelDc == batteryModePreset.ReservePercent)
				{
					return st.CriticalBatteryActionDc == criticalAction;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static (string Vi, string En) BoostLabel(ProcessorBoostMode m)
	{
		foreach (var boostModeOption in BoostModeOptions)
		{
			if (boostModeOption.Mode == m)
			{
				return (Vi: boostModeOption.LabelVi, En: boostModeOption.LabelEn);
			}
		}
		return (Vi: m.ToString(), En: m.ToString());
	}

	private static bool RunProcess(string fileName, string arguments, out string stdErr)
	{
		stdErr = null;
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
				return false;
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(4000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("BatteryPower.KillProc", ex);
				}
				stdErr = "Quá thời gian chờ";
				return false;
			}
			Task.WaitAll(new Task[2] { task, task2 }, 3000);
			stdErr = (task2.IsCompletedSuccessfully ? task2.Result : "");
			return process.ExitCode == 0;
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryPower.RunProcess", ex2);
			stdErr = Diag.UserReason(ex2);
			return false;
		}
	}

	private static void RaiseChanged()
	{
		Action changed = Changed;
		if (changed == null)
		{
			return;
		}
		Delegate[] invocationList = changed.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action)obj)();
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryPower.Changed", ex);
			}
		}
	}
}
