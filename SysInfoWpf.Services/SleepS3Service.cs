using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using SysInfoWpf.Services.Power;

namespace SysInfoWpf.Services;

public static class SleepS3Service
{
	private const string MarkKey = "SOFTWARE\\CA05";

	private const string MarkValue = "S3OverrideSetUtc";

	private static string _pcfgA;

	private static long _pcfgAAt = -4611686018427387904L;

	private static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

	public static bool AutoUndone { get; private set; }

	[DllImport("powrprof.dll")]
	private static extern uint CallNtPowerInformation(int level, nint input, int inputLen, byte[] output, int outputLen);

	private static (bool AoAc, bool S3)? Caps()
	{
		byte[] array = new byte[76];
		try
		{
			return (CallNtPowerInformation(4, IntPtr.Zero, 0, array, array.Length) == 0) ? new (bool, bool)?((array[20] != 0, array[5] != 0)) : (((bool, bool)?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("S3.caps", ex);
			return null;
		}
	}

	private static string PowercfgA()
	{
		long tickCount = Environment.TickCount64;
		if (tickCount - Interlocked.Read(in _pcfgAAt) < 5000)
		{
			return _pcfgA;
		}
		_pcfgA = PowercfgARun();
		Interlocked.Exchange(ref _pcfgAAt, tickCount);
		return _pcfgA;
	}

	private static string PowercfgARun()
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/a")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true
			});
			if (process == null)
			{
				return null;
			}
			string stderr;
			return ProcUtil.Read(process, 6000, out stderr);
		}
		catch (Exception ex)
		{
			Diag.Silent("S3.powercfg", ex);
			return null;
		}
	}

	public static bool OverrideOn()
	{
		try
		{
			using RegistryKey registryKey = Hklm.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power");
			return registryKey?.GetValue("PlatformAoAcOverride") is int num && num == 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("S3.read", ex);
			return false;
		}
	}

	public static S3Support Support()
	{
		(bool, bool)? tuple = Caps();
		if (!tuple.HasValue)
		{
			return S3Support.Unknown;
		}
		return SleepS3Logic.Classify(tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item1 ? SleepS3Logic.FirmwareS3(PowercfgA()) : ((bool?)null));
	}

	public static void Set(bool on)
	{
		var (subkey, name, num) = SleepS3Logic.Op(on);
		using RegistryKey registryKey = Hklm.CreateSubKey(subkey, writable: true);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			registryKey.SetValue(name, valueOrDefault, RegistryValueKind.DWord);
		}
		else
		{
			registryKey.DeleteValue(name, throwOnMissingValue: false);
		}
		using RegistryKey registryKey2 = Hklm.CreateSubKey("SOFTWARE\\CA05", writable: true);
		if (on)
		{
			registryKey2.SetValue("S3OverrideSetUtc", DateTime.UtcNow.Ticks.ToString(), RegistryValueKind.String);
		}
		else
		{
			registryKey2.DeleteValue("S3OverrideSetUtc", throwOnMissingValue: false);
		}
	}

	private static int? ReadInt(string key, string name)
	{
		try
		{
			using RegistryKey registryKey = Hklm.OpenSubKey(key);
			return (registryKey?.GetValue(name) is int value) ? new int?(value) : ((int?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("S3.menu.read", ex);
			return null;
		}
	}

	public static bool MenuShown()
	{
		return SleepS3Logic.MenuShown(ReadInt("SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer", "ShowSleepOption"), ReadInt("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FlyoutMenuSettings", "ShowSleepOption"));
	}

	private static bool CsDisabled()
	{
		return ReadInt("SYSTEM\\CurrentControlSet\\Control\\Power", "CsEnabled") == 0;
	}

	public static bool Ready()
	{
		return SleepS3Logic.Ready(Support(), MenuShown());
	}

	public static bool Fixable()
	{
		return SleepS3Logic.Fixable(Support(), OverrideOn(), CsDisabled());
	}

	public static bool RestartPending()
	{
		return SleepS3Logic.RestartPending(Support());
	}

	public static void Enable()
	{
		using (RegistryKey registryKey = Hklm.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer", writable: true))
		{
			object objVal = registryKey?.GetValue("ShowSleepOption");
			if (objVal is int && (int)objVal == 0)
			{
				registryKey.DeleteValue("ShowSleepOption", throwOnMissingValue: false);
			}
		}
		using (RegistryKey registryKey2 = Hklm.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FlyoutMenuSettings", writable: true))
		{
			registryKey2.SetValue("ShowSleepOption", 1, RegistryValueKind.DWord);
		}
		if (!Fixable())
		{
			return;
		}
		Set(on: false);
		using RegistryKey registryKey3 = Hklm.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power", writable: true);
		object obj = registryKey3?.GetValue("CsEnabled");
		if (obj is int && (int)obj == 0)
		{
			registryKey3.DeleteValue("CsEnabled", throwOnMissingValue: false);
		}
	}

	public static void VerifyAfterReboot()
	{
		try
		{
			DateTime? setUtc = null;
			using (RegistryKey registryKey = Hklm.OpenSubKey("SOFTWARE\\CA05"))
			{
				if (registryKey?.GetValue("S3OverrideSetUtc") is string s && long.TryParse(s, out var result))
				{
					setUtc = new DateTime(result, DateTimeKind.Utc);
				}
			}
			if (!setUtc.HasValue)
			{
				return;
			}
			(bool, bool)? tuple = Caps();
			if (!tuple.HasValue)
			{
				return;
			}
			DateTime bootUtc = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
			switch (SleepS3Logic.AfterReboot(OverrideOn(), setUtc, bootUtc, tuple.Value.Item2 && !tuple.Value.Item1))
			{
			case S3Verdict.Ok:
			{
				using RegistryKey registryKey2 = Hklm.CreateSubKey("SOFTWARE\\CA05", writable: true);
				registryKey2.DeleteValue("S3OverrideSetUtc", throwOnMissingValue: false);
				break;
			}
			case S3Verdict.Undo:
				Set(on: false);
				AutoUndone = true;
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("S3.verify", ex);
		}
	}
}
