using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class BitLockerService
{
	public enum Block
	{
		AutoEncrypt,
		RemovableDrives,
		ContextMenu,
		ControlPanel,
		Service
	}

	private const string Ns = "root\\CIMV2\\Security\\MicrosoftVolumeEncryption";

	public static readonly Block[] AllBlocks = new Block[5]
	{
		Block.AutoEncrypt,
		Block.RemovableDrives,
		Block.ContextMenu,
		Block.ControlPanel,
		Block.Service
	};

	private const string AutoEncKey = "SYSTEM\\CurrentControlSet\\Control\\BitLocker";

	private const string FveKey = "SOFTWARE\\Policies\\Microsoft\\FVE";

	private const string SvcKey = "SYSTEM\\CurrentControlSet\\Services\\BDESVC";

	private const string ExplorerPol = "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer";

	private const string CplName = "Microsoft.BitLockerDriveEncryption";

	private const string CplValue = "CA05_BitLocker";

	private static readonly string[] HiddenVerbs = new string[7] { "change-passphrase", "change-pin", "encrypt-bde", "encrypt-bde-elev", "manage-bde", "resume-bde", "resume-bde-elev" };

	private static readonly (string Name, int Value)[] FveValues = new (string, int)[4]
	{
		("RDVConfigureBDE", 0),
		("RDVAllowBDE", 0),
		("RDVDenyCrossOrg", 1),
		("RDVDisableBDE", 0)
	};

	private const string BlockBackupKey = "SOFTWARE\\HNQA\\CA05\\BitLockerBlockBackup";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static Task<List<BlVolume>> ScanAsync()
	{
		return ScanCore(includeRecoveryKeys: true);
	}

	public static Task<List<BlVolume>> ScanStatusAsync()
	{
		return ScanCore(includeRecoveryKeys: false);
	}

	private static Task<List<BlVolume>> ScanCore(bool includeRecoveryKeys)
	{
		return Task.Run(() =>
		{
			List<BlVolume> list = new List<BlVolume>();
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2\\Security\\MicrosoftVolumeEncryption", "SELECT * FROM Win32_EncryptableVolume"))
			{
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				bool flag = default;
				foreach (ManagementObject mo in managementObjectCollection)
				{
					using (mo)
					{
						string text = ((mo["DriveLetter"] as string) ?? "").Trim().ToUpperInvariant();
						BlVolume blVolume = new BlVolume
						{
							Drive = text,
							DeviceId = ((mo["DeviceID"] as string) ?? "")
						};
						blVolume.VolumeType = TryInt(() => mo["VolumeType"], -1);
						blVolume.Protection = TryInt(() => mo["ProtectionStatus"], -1);
						ManagementBaseObject conv = Invoke(mo, "GetConversionStatus");
						if (Ok(conv))
						{
							blVolume.Conversion = TryInt(() => conv["ConversionStatus"], -1);
							blVolume.Percent = TryInt(() => conv["EncryptionPercentage"], -1);
						}
						ManagementBaseObject lk = Invoke(mo, "GetLockStatus");
						if (Ok(lk))
						{
							blVolume.Lock = TryInt(() => lk["LockStatus"], -1);
						}
						if (blVolume.VolumeType != 0 && blVolume.Lock != 1)
						{
							ManagementBaseObject managementBaseObject = Invoke(mo, "IsAutoUnlockEnabled");
							int num;
							if (Ok(managementBaseObject))
							{
								object obj = managementBaseObject["IsAutoUnlockEnabled"];
								if (obj is bool)
								{
									flag = (bool)obj;
									num = 1;
								}
								else
								{
									num = 0;
								}
							}
							else
							{
								num = 0;
							}
							blVolume.AutoUnlock = (byte)((uint)num & (flag ? 1u : 0u)) != 0;
						}
						if (includeRecoveryKeys && blVolume.Lock != 1)
						{
							blVolume.RecoveryKeys = ReadRecoveryKeys(mo);
						}
						blVolume.Protectors = ReadProtectorKinds(mo);
						if (text.Length > 0)
						{
							try
							{
								DriveInfo driveInfo = new DriveInfo(text);
								if (driveInfo.IsReady)
								{
									blVolume.Label = driveInfo.VolumeLabel ?? "";
									blVolume.SizeGb = (double)driveInfo.TotalSize / 1000000000.0;
								}
							}
							catch
							{
							}
						}
						if (blVolume.VolumeType < 0)
						{
							blVolume.VolumeType = ((!string.Equals(text, Environment.GetEnvironmentVariable("SystemDrive"), StringComparison.OrdinalIgnoreCase)) ? 1 : 0);
						}
						list.Add(blVolume);
					}
				}
			}
			return list.OrderBy((BlVolume v) => v.Drive, StringComparer.OrdinalIgnoreCase).ToList();
		});
	}

	private static List<string> ReadRecoveryKeys(ManagementObject mo)
	{
		List<string> list = new List<string>();
		try
		{
			ManagementBaseObject methodParameters = mo.GetMethodParameters("GetKeyProtectors");
			methodParameters["KeyProtectorType"] = 3u;
			if (mo.InvokeMethod("GetKeyProtectors", methodParameters, null)?["VolumeKeyProtectorID"] is string[] array)
			{
				string[] array2 = array;
				foreach (string value in array2)
				{
					ManagementBaseObject methodParameters2 = mo.GetMethodParameters("GetKeyProtectorNumericalPassword");
					methodParameters2["VolumeKeyProtectorID"] = value;
					if (mo.InvokeMethod("GetKeyProtectorNumericalPassword", methodParameters2, null)?["NumericalPassword"] is string { Length: >0 } text)
					{
						list.Add(text);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLocker.Keys", ex);
		}
		return list;
	}

	private static List<BitLockerProtectors.Kind> ReadProtectorKinds(ManagementObject mo)
	{
		try
		{
			ManagementBaseObject methodParameters = mo.GetMethodParameters("GetKeyProtectors");
			ManagementBaseObject managementBaseObject = mo.InvokeMethod("GetKeyProtectors", methodParameters, null);
			if (!Ok(managementBaseObject))
			{
				return null;
			}
			List<BitLockerProtectors.Kind> list = new List<BitLockerProtectors.Kind>();
			if (managementBaseObject["VolumeKeyProtectorID"] is string[] array)
			{
				string[] array2 = array;
				foreach (string value in array2)
				{
					ManagementBaseObject methodParameters2 = mo.GetMethodParameters("GetKeyProtectorType");
					methodParameters2["VolumeKeyProtectorID"] = value;
					ManagementBaseObject o = mo.InvokeMethod("GetKeyProtectorType", methodParameters2, null);
					list.Add(Ok(o) ? BitLockerProtectors.FromWmiType(TryInt(() => o["KeyProtectorType"], 0)) : BitLockerProtectors.Kind.Unknown);
				}
			}
			return list;
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLocker.Protectors", ex);
			return null;
		}
	}

	public static async Task<List<BitLockerProtectors.Kind>> ReadProtectorsAsync(string drive)
	{
		List<BitLockerProtectors.Kind> list = await Task.Run(() =>
		{
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2\\Security\\MicrosoftVolumeEncryption", "SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '" + drive + "'");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
				if (managementObjectEnumerator.MoveNext())
				{
					ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
					using (managementObject)
					{
						return ReadProtectorKinds(managementObject);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("BitLocker.ProtectorsWmi", ex);
			}
			return (List<BitLockerProtectors.Kind>)null;
		});
		if (list != null)
		{
			return list;
		}
		return BitLockerProtectors.ParseManageBde((await RunAsync("manage-bde -protectors -get " + drive, 30000)).Item2);
	}

	private static bool Ok(ManagementBaseObject o)
	{
		try
		{
			return o != null && Convert.ToUInt32(o["ReturnValue"] ?? ((object)1u)) == 0;
		}
		catch
		{
			return false;
		}
	}

	private static ManagementBaseObject Invoke(ManagementObject mo, string method)
	{
		try
		{
			return mo.InvokeMethod(method, null, null);
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLocker." + method, ex);
			return null;
		}
	}

	private static int TryInt(Func<object> get, int def)
	{
		try
		{
			object obj = get();
			return (obj == null) ? def : Convert.ToInt32(obj);
		}
		catch
		{
			return def;
		}
	}

	public static Task<Tuple<bool, string, bool>> UnlockAsync(string drive, string secret)
	{
		return Task.Run(() =>
		{
			string text = BitLockerLogic.NormalizeRecoveryKey(secret);
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2\\Security\\MicrosoftVolumeEncryption", "SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '" + drive + "'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						using (managementObject)
						{
							string methodName = ((text != null) ? "UnlockWithNumericalPassword" : "UnlockWithPassphrase");
							ManagementBaseObject methodParameters = managementObject.GetMethodParameters(methodName);
							methodParameters[(text != null) ? "NumericalPassword" : "Passphrase"] = text ?? secret;
							uint num = Convert.ToUInt32(managementObject.InvokeMethod(methodName, methodParameters, null)?["ReturnValue"] ?? ((object)1u));
							if (num == 0)
							{
								return Tuple.Create(item1: true, L("✓ " + drive + ": đã mở khóa", "✓ " + drive + ": unlocked"), item3: false);
							}
							return Tuple.Create(item1: false, L($"✗ {drive}: {((text != null) ? "mã khôi phục" : "mật khẩu")} không đúng (mã lỗi 0x{num:X8})", $"✗ {drive}: wrong {((text != null) ? "recovery key" : "password")} (error 0x{num:X8})"), item3: true);
						}
					}
				}
				return Tuple.Create(item1: false, L("✗ Không thấy ổ " + drive, "✗ Drive " + drive + " not found"), item3: false);
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, "✗ " + drive + ": " + Diag.Reason(ex), item3: false);
			}
		});
	}

	public static async Task<Tuple<bool, string>> DecryptAsync(string drive)
	{
		Tuple<int, string, string> tuple = await RunAsync("manage-bde -off " + drive, 60000);
		return Tuple.Create(tuple.Item1 == 0, (tuple.Item1 == 0) ? L("✓ " + drive + ": bắt đầu giải mã", "✓ " + drive + ": decryption started") : ("✗ " + drive + ": " + Tail(tuple.Item2 + " " + tuple.Item3)));
	}

	public static async Task<Tuple<bool, string>> ResumeConversionAsync(string drive)
	{
		Tuple<int, string, string> tuple = await RunAsync("manage-bde -resume " + drive, 60000);
		return Tuple.Create(tuple.Item1 == 0, (tuple.Item1 == 0) ? L("✓ " + drive + ": tiếp tục giải mã đang tạm dừng", "✓ " + drive + ": paused decryption resumed") : ("✗ " + drive + ": " + Tail(tuple.Item2 + " " + tuple.Item3)));
	}

	public static async Task<Tuple<bool, string>> ClearAutoUnlockAsync(string osDrive)
	{
		Tuple<int, string, string> tuple = await RunAsync("manage-bde -autounlock -ClearAllKeys " + osDrive, 60000);
		return Tuple.Create(tuple.Item1 == 0, (tuple.Item1 == 0) ? L("✓ " + osDrive + ": gỡ khóa tự mở khóa của các ổ dữ liệu (để giải mã được ổ Windows)", "✓ " + osDrive + ": cleared data-drive auto-unlock keys (so the Windows drive can be decrypted)") : ("✗ " + osDrive + ": " + Tail(tuple.Item2 + " " + tuple.Item3)));
	}

	private static string Tail(string s)
	{
		s = (s ?? "").Trim();
		if (s.Length <= 220)
		{
			return s;
		}
		return s.Substring(s.Length - 220);
	}

	private static Task<Tuple<int, string, string>> RunAsync(string command, int timeoutMs)
	{
		return Task.Run(() =>
		{
			try
			{
				if (command.StartsWith("manage-bde ", StringComparison.OrdinalIgnoreCase))
				{
					using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "manage-bde.exe"), command.Substring("manage-bde ".Length))
					{
						UseShellExecute = false,
						CreateNoWindow = true,
						RedirectStandardOutput = true,
						RedirectStandardError = true,
						StandardOutputEncoding = ProcUtil.OemEncoding(),
						StandardErrorEncoding = ProcUtil.OemEncoding()
					});
					if (process == null)
					{
						return Tuple.Create(-1, "", "manage-bde.exe");
					}
					string text = ProcUtil.Read(process, timeoutMs, out var stderr);
					return Tuple.Create(process.ExitCode, text ?? "", stderr ?? "");
				}
				return Tuple.Create(-3, "", "unsupported command");
			}
			catch (Exception ex)
			{
				return Tuple.Create(-3, "", ex.Message);
			}
		});
	}

	public static string BlockLabel(Block b)
	{
		return b switch
		{
			Block.AutoEncrypt => L("Chặn Windows tự mã hóa ổ (Device Encryption sau khi cài / đăng nhập tài khoản Microsoft)", "Stop Windows auto-encrypting drives (Device Encryption after setup / Microsoft account sign-in)"), 
			Block.RemovableDrives => L("Chặn mã hóa BitLocker cho USB / ổ cứng rời", "Block BitLocker on USB / removable drives"), 
			Block.ContextMenu => L("Ẩn “Bật BitLocker” khỏi menu chuột phải ổ đĩa (giữ “Mở khóa ổ”)", "Hide “Turn on BitLocker” from the drive right-click menu (keeps “Unlock drive”)"), 
			Block.ControlPanel => L("Ẩn BitLocker khỏi Control Panel", "Hide BitLocker from Control Panel"), 
			Block.Service => L("Tắt dịch vụ BitLocker (BDESVC) — chỉ khi mọi ổ đã giải mã xong", "Disable the BitLocker service (BDESVC) — only when every drive is fully decrypted"), 
			_ => b.ToString(), 
		};
	}

	private static string BackupTag(string key, string name)
	{
		return key.Replace('\\', '|') + "|" + name;
	}

	private static void BackupThenSet(string key, string name, int blockedValue)
	{
		using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\BitLockerBlockBackup", writable: true);
		using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(key, writable: true);
		string name2 = BackupTag(key, name);
		if (registryKey.GetValue(name2) == null)
		{
			registryKey.SetValue(name2, (registryKey2.GetValue(name) is int num) ? num.ToString() : "<none>", RegistryValueKind.String);
		}
		registryKey2.SetValue(name, blockedValue, RegistryValueKind.DWord);
	}

	private static void RestoreOrDelete(string key, string name)
	{
		string name2 = BackupTag(key, name);
		string text = null;
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\CA05\\BitLockerBlockBackup", writable: true))
		{
			if (registryKey != null)
			{
				text = registryKey.GetValue(name2) as string;
				registryKey.DeleteValue(name2, throwOnMissingValue: false);
			}
		}
		using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(key, writable: true);
		if (text == null)
		{
			registryKey2.DeleteValue(name, throwOnMissingValue: false);
			return;
		}
		int? num = BitLockerLogic.RestoreValue(text);
		if (num.HasValue)
		{
			registryKey2.SetValue(name, num.Value, RegistryValueKind.DWord);
		}
		else
		{
			registryKey2.DeleteValue(name, throwOnMissingValue: false);
		}
	}

	private static bool IsBitLockerCpl(string v)
	{
		if (!string.Equals(v, "Microsoft.BitLockerDriveEncryption", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(v, "BitLocker Drive Encryption", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsApplicable(Block b)
	{
		try
		{
			switch (b)
			{
			case Block.ContextMenu:
				return HiddenVerbs.Any((string v) =>
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Classes\\Drive\\shell\\" + v);
					return registryKey2 != null;
				});
			case Block.Service:
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\BDESVC");
				return registryKey != null;
			}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLocker.Applicable", ex);
		}
		return true;
	}

	public static bool IsBlocked(Block b)
	{
		try
		{
			switch (b)
			{
			case Block.AutoEncrypt:
			{
				using RegistryKey registryKey4 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\BitLocker");
				return registryKey4?.GetValue("PreventDeviceEncryption") is int num4 && num4 == 1;
			}
			case Block.RemovableDrives:
			{
				using RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\FVE");
				return registryKey3?.GetValue("RDVAllowBDE") is int num3 && num3 == 0;
			}
			case Block.ContextMenu:
			{
				string[] hiddenVerbs = HiddenVerbs;
				foreach (string text in hiddenVerbs)
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Classes\\Drive\\shell\\" + text);
					if (registryKey2 != null)
					{
						return registryKey2.GetValue("ProgrammaticAccessOnly") != null;
					}
				}
				return false;
			}
			case Block.ControlPanel:
			{
				RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer\\DisallowCpl");
				try
				{
					return k != null && k.GetValueNames().Any((string n) => IsBitLockerCpl(k.GetValue(n) as string));
				}
				finally
				{
					if (k != null)
					{
						((IDisposable)k).Dispose();
					}
				}
			}
			case Block.Service:
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\BDESVC");
				return registryKey?.GetValue("Start") is int num && num == 4;
			}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLocker.IsBlocked", ex);
		}
		return false;
	}

	public static Tuple<bool, string> SetBlock(Block b, bool on)
	{
		try
		{
			switch (b)
			{
			case Block.AutoEncrypt:
				if (on)
				{
					BackupThenSet("SYSTEM\\CurrentControlSet\\Control\\BitLocker", "PreventDeviceEncryption", 1);
				}
				else
				{
					RestoreOrDelete("SYSTEM\\CurrentControlSet\\Control\\BitLocker", "PreventDeviceEncryption");
				}
				break;
			case Block.RemovableDrives:
			{
				(string, int)[] fveValues = FveValues;
				for (int num = 0; num < fveValues.Length; num++)
				{
					var (name, blockedValue) = fveValues[num];
					if (on)
					{
						BackupThenSet("SOFTWARE\\Policies\\Microsoft\\FVE", name, blockedValue);
					}
					else
					{
						RestoreOrDelete("SOFTWARE\\Policies\\Microsoft\\FVE", name);
					}
				}
				break;
			}
			case Block.ContextMenu:
			{
				if (!IsApplicable(b))
				{
					return Tuple.Create(item1: true, "• " + BlockLabel(b) + L(" — Windows này không có mục đó", " — not present on this Windows"));
				}
				List<string> list2 = new List<string>();
				IEnumerable<string> enumerable;
				if (!on)
				{
					enumerable = HiddenVerbs.Concat(new string[1] { "unlock-bde" });
				}
				else
				{
					IEnumerable<string> hiddenVerbs = HiddenVerbs;
					enumerable = hiddenVerbs;
				}
				foreach (string item in enumerable)
				{
					try
					{
						using RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Classes\\Drive\\shell\\" + item, writable: true);
						if (registryKey3 != null)
						{
							if (on)
							{
								registryKey3.SetValue("ProgrammaticAccessOnly", "", RegistryValueKind.String);
							}
							else
							{
								registryKey3.DeleteValue("ProgrammaticAccessOnly", throwOnMissingValue: false);
							}
						}
					}
					catch (Exception ex)
					{
						list2.Add(item);
						Diag.Silent("BitLocker.Verb." + item, ex);
					}
				}
				if (list2.Count > 0)
				{
					return Tuple.Create(item1: false, "✗ " + BlockLabel(b) + L(": không ghi được ", ": could not write ") + string.Join(", ", list2));
				}
				break;
			}
			case Block.ControlPanel:
			{
				RegistryKey list = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer\\DisallowCpl", writable: true);
				try
				{
					if (on)
					{
						list.SetValue("CA05_BitLocker", "Microsoft.BitLockerDriveEncryption", RegistryValueKind.String);
					}
					else
					{
						foreach (string item2 in (from n in list.GetValueNames()
							where IsBitLockerCpl(list.GetValue(n) as string)
							select n).ToList())
						{
							list.DeleteValue(item2, throwOnMissingValue: false);
						}
					}
					using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", writable: true);
					if (on)
					{
						registryKey2.SetValue("DisallowCpl", 1, RegistryValueKind.DWord);
					}
					else if (list.ValueCount == 0)
					{
						registryKey2.DeleteValue("DisallowCpl", throwOnMissingValue: false);
					}
				}
				finally
				{
					if (list != null)
					{
						((IDisposable)list).Dispose();
					}
				}
				break;
			}
			case Block.Service:
			{
				using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\BDESVC", writable: true))
				{
					if (registryKey == null)
					{
						return Tuple.Create(item1: false, L("Máy không có dịch vụ BDESVC (Windows không có BitLocker)", "No BDESVC service (this Windows has no BitLocker)"));
					}
					registryKey.SetValue("Start", on ? 4 : 3, RegistryValueKind.DWord);
				}
				break;
			}
			}
			bool flag = IsBlocked(b) == on;
			return Tuple.Create(flag, (flag ? "✓ " : "✗ ") + (on ? "" : L("Gỡ chặn: ", "Unblocked: ")) + BlockLabel(b));
		}
		catch (Exception ex2)
		{
			return Tuple.Create(item1: false, "✗ " + BlockLabel(b) + ": " + Diag.Reason(ex2));
		}
	}
}
