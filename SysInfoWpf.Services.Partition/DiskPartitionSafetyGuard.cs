using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services.Partition;

public static class DiskPartitionSafetyGuard
{
	private struct SYSTEM_POWER_STATUS
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public int BatteryLifeTime;

		public int BatteryFullLifeTime;
	}

	public const string BadDiskBanner = "Ổ đĩa có dấu hiệu tổn thương vật lý / nguy cơ hỏng hóc cao. Tính năng phân vùng bị khóa cứng để tránh chết ổ giữa chừng. Hãy sao lưu dữ liệu ngay lập tức!";

	public const string UnknownBitLockerText = "Windows (WMI) không trả được trạng thái mã hóa của ổ này - CA05 coi như ĐANG BẬT BitLocker: dời / chép sẽ chép TOÀN BỘ vùng (không bỏ khối trống), các thao tác cấm trên ổ BitLocker (đổi serial, chuyển NTFS, chỉ sửa bảng phân vùng...) sẽ bị từ chối. Nếu ổ có BitLocker, hãy lưu mã khôi phục trước.";

	private const uint FSCTL_IS_VOLUME_DIRTY = 589944u;

	public const int PreflightMinBattery = 50;

	private static readonly string[] SnapshotProcs = new string[6] { "srtasks", "rstrui", "wbengine", "vssadmin", "sdclt", "wbadmin" };

	private static string ResumeListPath => Path.Combine(AppPaths.Common, "bitlocker_resume.txt");

	public static IEnumerable<GateResult> HealthAndThermal(DiskLayout d, IReadOnlyList<DiskDriveInfo> fresh = null)
	{
		DiskDriveInfo info = null;
		try
		{
			info = (fresh ?? Collector.DiskDrives)?.FirstOrDefault((DiskDriveInfo x) => x.Index == d.Number);
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionSafetyGuard.Catch", ex);
		}
		if (info == null || !info.HasSmart)
		{
			yield return new GateResult
			{
				Level = GateLevel.Warn,
				Gate = "health",
				Title = "Không đọc được S.M.A.R.T của ổ " + d.Number,
				Detail = "Không kiểm tra được sức khỏe ổ (ổ USB / RAID / thiếu quyền). Chỉ tiếp tục nếu bạn chắc ổ còn tốt và đã sao lưu."
			};
		}
		else
		{
			List<string> list = new List<string>();
			if (info.HealthPercent.HasValue && info.HealthPercent.Value < 80.0)
			{
				list.Add("sức khỏe " + info.HealthPercent.Value.ToString("0") + " % (< 80 %)");
			}
			string[] array = new string[3] { "05", "C5", "C6" };
			foreach (string id in array)
			{
				SmartAttribute smartAttribute = info.AtaAttributes.FirstOrDefault((SmartAttribute x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
				if (smartAttribute != null && smartAttribute.Raw > 0)
				{
					list.Add("thuộc tính " + id + " (" + smartAttribute.Name + ") = " + smartAttribute.Raw);
				}
			}
			if (info.AvailableSparePercent.HasValue && info.AvailableSparePercent.Value < 10)
			{
				list.Add("vùng dự phòng NVMe " + info.AvailableSparePercent + " % (< 10 %)");
			}
			if (info.CriticalWarning.HasValue && info.CriticalWarning.Value != 0)
			{
				list.Add("cờ cảnh báo NVMe 0x" + info.CriticalWarning.Value.ToString("X2"));
			}
			if (info.MediaAndDataIntegrityErrors.HasValue && info.MediaAndDataIntegrityErrors.Value != 0)
			{
				list.Add("lỗi dữ liệu NVMe = " + info.MediaAndDataIntegrityErrors);
			}
			if (list.Count > 0)
			{
				yield return new GateResult
				{
					Level = GateLevel.Block,
					Gate = "health",
					Title = "Ổ đĩa có dấu hiệu tổn thương vật lý / nguy cơ hỏng hóc cao. Tính năng phân vùng bị khóa cứng để tránh chết ổ giữa chừng. Hãy sao lưu dữ liệu ngay lập tức!",
					Detail = "Ổ " + d.Number + ": " + string.Join("; ", list)
				};
			}
			else
			{
				yield return new GateResult
				{
					Level = GateLevel.Ok,
					Gate = "health",
					Title = "Sức khỏe ổ " + d.Number + " tốt",
					Detail = (info.HealthPercent.HasValue ? (info.HealthPercent.Value.ToString("0") + " %, không có sector lỗi") : "Không có sector lỗi")
				};
			}
		}
		double? num2 = info?.TemperatureC;
		try
		{
			string text = info?.Model ?? "";
			double? num3 = null;
			if (text.Length > 0)
			{
				SensorReading[] array2 = App.Sensors?.Latest ?? new SensorReading[0];
				foreach (SensorReading sensorReading in array2)
				{
					if (sensorReading != null && sensorReading.Kind == SensorKind.Temperature && string.Equals(sensorReading.HardwareType, "Storage", StringComparison.OrdinalIgnoreCase))
					{
						string text2 = sensorReading.Hardware ?? "";
						if (text2.Length != 0 && (text.IndexOf(text2, StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) && sensorReading.Value > 0.0 && (!num3.HasValue || sensorReading.Value > num3.Value))
						{
							num3 = sensorReading.Value;
						}
					}
				}
			}
			if (num3.HasValue)
			{
				num2 = num3;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskPartitionSafetyGuard.Catch", ex2);
		}
		if (num2.HasValue)
		{
			if (num2.Value >= 70.0)
			{
				yield return new GateResult
				{
					Level = GateLevel.Block,
					Gate = "thermal",
					Title = "Ổ " + d.Number + " quá nóng: " + num2.Value.ToString("0") + " °C (≥ 70 °C)",
					Detail = "Khóa thực thi để tránh SSD tự ngắt kết nối khi đang ghi. Để máy nguội rồi thử lại."
				};
			}
			else if (num2.Value >= 65.0)
			{
				yield return new GateResult
				{
					Level = GateLevel.Warn,
					Gate = "thermal",
					Title = "Ổ " + d.Number + " khá nóng: " + num2.Value.ToString("0") + " °C",
					Detail = "Nên bật quạt / kê cao máy / đợi nguội dưới 65 °C trước khi chia ổ."
				};
			}
			else
			{
				yield return new GateResult
				{
					Level = GateLevel.Ok,
					Gate = "thermal",
					Title = "Nhiệt độ ổ " + d.Number + ": " + num2.Value.ToString("0") + " °C",
					Detail = "An toàn"
				};
			}
		}
	}

	public static BitLockerState BitLocker(char letter)
	{
		BitLockerState bitLockerState = new BitLockerState
		{
			Letter = letter
		};
		try
		{
			ManagementScope managementScope = new ManagementScope("\\\\.\\root\\CIMV2\\Security\\MicrosoftVolumeEncryption");
			managementScope.Connect();
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(managementScope, new ObjectQuery("SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '" + letter + ":'"));
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					bitLockerState.Conversion = Convert.ToInt32(item["ConversionStatus"] ?? ((object)(-1)));
					bitLockerState.Protection = Convert.ToInt32(item["ProtectionStatus"] ?? ((object)(-1)));
					if (bitLockerState.Conversion < 0 || bitLockerState.Protection < 0 || bitLockerState.Protection == 2)
					{
						bitLockerState.Unknown = true;
					}
					try
					{
						ManagementBaseObject managementBaseObject = item.InvokeMethod("GetLockStatus", null, null);
						if (managementBaseObject == null || managementBaseObject["LockStatus"] == null)
						{
							bitLockerState.Unknown = true;
						}
						else
						{
							bitLockerState.Locked = Convert.ToInt32(managementBaseObject["LockStatus"]) == 1;
						}
					}
					catch (Exception ex)
					{
						bitLockerState.Unknown = true;
						Diag.Silent("DiskPartitionSafetyGuard.Catch", ex);
					}
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch (Exception ex2)
		{
			bitLockerState.Unknown = true;
			Diag.Silent("Partition.BitLocker", ex2);
		}
		return bitLockerState;
	}

	public static List<string> RecoveryKeys(char letter)
	{
		List<string> list = new List<string>();
		try
		{
			ManagementScope managementScope = new ManagementScope("\\\\.\\root\\CIMV2\\Security\\MicrosoftVolumeEncryption");
			managementScope.Connect();
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(managementScope, new ObjectQuery("SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '" + letter + ":'"));
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					using ManagementBaseObject managementBaseObject = item.GetMethodParameters("GetKeyProtectors");
					managementBaseObject["KeyProtectorType"] = 3;
					string[] array = (item.InvokeMethod("GetKeyProtectors", managementBaseObject, null)?["VolumeKeyProtectorID"] as string[]) ?? new string[0];
					foreach (string text in array)
					{
						using ManagementBaseObject managementBaseObject2 = item.GetMethodParameters("GetKeyProtectorNumericalPassword");
						managementBaseObject2["VolumeKeyProtectorID"] = text;
						string text2 = item.InvokeMethod("GetKeyProtectorNumericalPassword", managementBaseObject2, null)?["NumericalPassword"] as string;
						if (!string.IsNullOrEmpty(text2))
						{
							list.Add(text + "   " + text2);
						}
					}
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Partition.RecoveryKeys", ex);
		}
		return list;
	}

	public static IEnumerable<GateResult> BitLockerGates(DiskLayout d)
	{
		foreach (PartInfo item in d.Parts.Where((PartInfo x) => x.Letter != '\0'))
		{
			BitLockerState bitLockerState = BitLocker(item.Letter);
			if (bitLockerState.Conversion == 2 || bitLockerState.Conversion == 3 || bitLockerState.Conversion == 4 || bitLockerState.Conversion == 5)
			{
				yield return new GateResult
				{
					Level = GateLevel.Block,
					Gate = "bitlocker",
					Title = "Ổ " + item.Letter + ": đang mã hóa / giải mã BitLocker dở dang",
					Detail = "Cấm mọi thao tác cho tới khi BitLocker chạy xong (xem trong Control Panel → BitLocker)."
				};
			}
			else if (bitLockerState.Locked)
			{
				yield return new GateResult
				{
					Level = GateLevel.Block,
					Gate = "bitlocker",
					Title = "Ổ " + item.Letter + ": đang bị khóa BitLocker",
					Detail = "Hãy mở khóa ổ bằng mật khẩu / mã khôi phục trong File Explorer trước."
				};
			}
			else if (bitLockerState.Protection == 1)
			{
				yield return new GateResult
				{
					Level = GateLevel.Warn,
					Gate = "bitlocker",
					Title = "Ổ " + item.Letter + ": đang bật BitLocker",
					Detail = "Bắt buộc lưu lại MÃ KHÔI PHỤC 48 chữ số trước khi chia ổ.",
					Action = "bitlocker-key:" + item.Letter
				};
			}
			else if (bitLockerState.Unknown)
			{
				yield return new GateResult
				{
					Level = GateLevel.Warn,
					Gate = "bitlocker",
					Title = "Ổ " + item.Letter + ": không xác định được trạng thái BitLocker",
					Detail = "Windows (WMI) không trả được trạng thái mã hóa của ổ này - CA05 coi như ĐANG BẬT BitLocker: dời / chép sẽ chép TOÀN BỘ vùng (không bỏ khối trống), các thao tác cấm trên ổ BitLocker (đổi serial, chuyển NTFS, chỉ sửa bảng phân vùng...) sẽ bị từ chối. Nếu ổ có BitLocker, hãy lưu mã khôi phục trước."
				};
			}
		}
	}

	[DllImport("kernel32.dll")]
	private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

	public static (bool HasBattery, bool Ac, int Percent) Power()
	{
		if (!GetSystemPowerStatus(out var s))
		{
			return (HasBattery: true, Ac: false, Percent: -1);
		}
		if ((s.BatteryFlag & 0x80) != 0)
		{
			return (HasBattery: false, Ac: true, Percent: -1);
		}
		return (HasBattery: true, Ac: s.ACLineStatus == 1, Percent: (s.BatteryLifePercent == byte.MaxValue || s.BatteryFlag == byte.MaxValue) ? (-1) : s.BatteryLifePercent);
	}

	public static GateResult PowerGate()
	{
		(bool, bool, int) tuple = Power();
		string text = PowerAdvice.For(tuple.Item1, tuple.Item3 >= 0, tuple.Item3, tuple.Item2);
		if (text.Length <= 0)
		{
			return new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "power",
				Title = "Nguồn điện",
				Detail = ((!tuple.Item1) ? "Máy không dùng pin" : (tuple.Item2 ? "Đang cắm sạc" : ("Pin " + tuple.Item3 + "%")))
			};
		}
		return new GateResult
		{
			Level = GateLevel.Warn,
			Gate = "power",
			Title = "Pin",
			Detail = text
		};
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, out uint outBuf, int outSize, out int ret, nint ov);

	public static bool? IsDirty(char letter)
	{
		try
		{
			using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + letter + ":", 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (safeFileHandle.IsInvalid)
			{
				return null;
			}
			if (!DeviceIoControl(safeFileHandle, 589944u, IntPtr.Zero, 0, out var outBuf, 4, out var _, IntPtr.Zero))
			{
				return null;
			}
			return (outBuf & 1) != 0;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static IEnumerable<GateResult> DirtyGates(DiskLayout d)
	{
		foreach (PartInfo item in d.Parts.Where((PartInfo x) => x.Letter != '\0' && (x.FileSystem == "NTFS" || x.FileSystem == "ReFS")))
		{
			if (IsDirty(item.Letter) == true)
			{
				yield return new GateResult
				{
					Level = GateLevel.Block,
					Hard = true,
					Gate = "dirty",
					Title = "Ổ " + item.Letter + ": hệ thống tệp đang có lỗi (cờ dirty)",
					Detail = "Bắt buộc chạy kiểm tra sửa lỗi (chkdsk) trước khi chia ổ.",
					Action = "chkdsk:" + item.Letter
				};
			}
		}
	}

	public static List<GateResult> RunPreflightSafetyCheck(IEnumerable<DiskLayout> disks, IList<PartitionOperation> ops, bool bootMode)
	{
		List<GateResult> list = new List<GateResult>();
		List<DiskLayout> dl = disks.ToList();
		List<char> list2 = new List<char>();
		foreach (PartitionOperation o in ops)
		{
			if (o.OldLetter != '\0')
			{
				list2.Add(char.ToUpperInvariant(o.OldLetter));
			}
			DiskLayout diskLayout = dl.FirstOrDefault((DiskLayout x) => x.Number == o.DiskNumber);
			PartInfo partInfo = diskLayout?.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == o.PartitionNumber);
			if (partInfo != null && partInfo.Letter != '\0')
			{
				list2.Add(char.ToUpperInvariant(partInfo.Letter));
			}
			if (diskLayout == null || !diskLayout.IsBoot)
			{
				continue;
			}
			foreach (PartInfo item in diskLayout.Parts.Where((PartInfo x) => x.IsBoot && x.Letter != '\0'))
			{
				list2.Add(char.ToUpperInvariant(item.Letter));
			}
		}
		char c = '\0';
		try
		{
			c = DiskPartitionManagerService.SystemLetter();
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionSafetyGuard.Catch", ex);
		}
		foreach (char item2 in list2.Distinct())
		{
			BitLockerState bitLockerState;
			try
			{
				bitLockerState = BitLocker(item2);
			}
			catch (Exception)
			{
				continue;
			}
			if (bitLockerState.Conversion >= 2 && bitLockerState.Conversion <= 5)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Block,
					Hard = true,
					Gate = "bitlocker",
					Title = "Ổ " + item2 + ": đang mã hóa / giải mã BitLocker dở dang",
					Detail = "Chờ BitLocker chạy xong (Control Panel → BitLocker) rồi bấm Kiểm tra lại.",
					Action = "recheck"
				});
			}
			else if (bitLockerState.Locked)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Block,
					Hard = true,
					Gate = "bitlocker",
					Title = "Ổ " + item2 + ": đang bị khóa BitLocker",
					Detail = "Mở khóa ổ trong File Explorer (mật khẩu / mã khôi phục) rồi bấm Kiểm tra lại.",
					Action = "recheck"
				});
			}
			else if (bitLockerState.Protection == 1)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Block,
					Hard = true,
					Gate = "bitlocker",
					Title = "Ổ " + item2 + ": đang bật mã hóa BitLocker / Device Encryption",
					Detail = "Ổ đĩa đang bật mã hóa BitLocker. Vui lòng Tạm dừng (Suspend) BitLocker trước khi thay đổi phân vùng để tránh bị khóa màn hình Recovery Key." + ((item2 == char.ToUpperInvariant(c)) ? (" (Ổ Windows: tự bật lại sau " + (bootMode ? "2" : "1") + " lần khởi động lại.)") : " (Ổ dữ liệu: CA05 tự bật lại khi thao tác xong.)"),
					Action = "bitlocker-suspend:" + item2
				});
			}
			else if (bitLockerState.Unknown)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Warn,
					Gate = "bitlocker",
					Title = "Ổ " + item2 + ": không xác định được trạng thái BitLocker",
					Detail = "Windows (WMI) không trả được trạng thái mã hóa của ổ này - CA05 coi như ĐANG BẬT BitLocker: dời / chép sẽ chép TOÀN BỘ vùng (không bỏ khối trống), các thao tác cấm trên ổ BitLocker (đổi serial, chuyển NTFS, chỉ sửa bảng phân vùng...) sẽ bị từ chối. Nếu ổ có BitLocker, hãy lưu mã khôi phục trước.",
					Action = "recheck"
				});
			}
		}
		list.Add(PreflightPower());
		list.Add(PreflightVss());
		if (ops.Any((PartitionOperation partitionOperation) => dl.Any((DiskLayout d) => d.Number == partitionOperation.DiskNumber && d.IsBoot)))
		{
			try
			{
				WinReGuard.State state = WinReGuard.Capture();
				list.Add(new GateResult
				{
					Level = GateLevel.Ok,
					Gate = "winre",
					Title = "Windows RE",
					Detail = (state.Enabled ? ("Đang bật" + ((state.Location.Length > 0) ? (" (" + state.Location + ")") : "") + " - đã lưu cấu hình, CA05 tự cấu hình lại sau khi xong nếu cần.") : "Đang tắt - không thay đổi.")
				});
			}
			catch (Exception ex3)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Warn,
					Gate = "winre",
					Title = "Không đọc được cấu hình Windows RE",
					Detail = ex3.Message
				});
			}
		}
		if (bootMode)
		{
			list.Add(new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "faststartup",
				Title = "Khởi động lại",
				Detail = "Fast Startup (khởi động nhanh) sẽ được tạm tắt; máy khởi động lại ĐẦY ĐỦ (Restart), không ngủ đông lai - NTFS không bị khóa / đánh dấu dở dang. Cài đặt được trả lại khi xong."
			});
		}
		return list;
	}

	public static GateResult PreflightPower()
	{
		return PowerVerdict(Power());
	}

	public static GateResult PowerVerdict((bool HasBattery, bool Ac, int Percent) p)
	{
		return PreflightRules.PowerVerdict(p);
	}

	public static GateResult PreflightVss()
	{
		List<string> list = new List<string>();
		bool vssService = false;
		try
		{
			string[] snapshotProcs = SnapshotProcs;
			foreach (string text in snapshotProcs)
			{
				if (Process.GetProcessesByName(text).Length != 0)
				{
					list.Add(text + ".exe");
				}
			}
			vssService = Process.GetProcessesByName("VSSVC").Length != 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionSafetyGuard.Catch", ex);
		}
		return VssVerdict(list, vssService);
	}

	public static GateResult VssVerdict(IList<string> busy, bool vssService)
	{
		return PreflightRules.VssVerdict(busy, vssService);
	}

	public static string SuspendBitLocker(char letter, int rebootCount)
	{
		char c = '\0';
		try
		{
			c = DiskPartitionManagerService.SystemLetter();
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionSafetyGuard.Catch", ex);
		}
		bool flag = char.ToUpperInvariant(letter) == char.ToUpperInvariant(c);
		(int, string, string) tuple = DiskPartitionManagerService.RunPs("Suspend-BitLocker -MountPoint '" + letter + ":' -RebootCount " + (flag ? Math.Max(1, rebootCount) : 0) + " | Out-Null", 120000);
		if (tuple.Item1 != 0)
		{
			if (tuple.Item3.Length <= 0)
			{
				return "mã " + tuple.Item1;
			}
			return tuple.Item3;
		}
		if (!flag)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(ResumeListPath));
				File.AppendAllText(ResumeListPath, char.ToUpperInvariant(letter) + "\r\n");
			}
			catch (Exception ex2)
			{
				Diag.Silent("DiskPartitionSafetyGuard.Catch", ex2);
			}
		}
		PartitionLog.Line("BitLocker: đã tạm dừng bảo vệ " + letter + ":" + (flag ? (" (tự bật lại sau " + Math.Max(1, rebootCount) + " lần khởi động)") : " (CA05 bật lại khi xong)"));
		return "";
	}

	public static void ResumePendingBitLocker(Action<string> log)
	{
		try
		{
			if (!File.Exists(ResumeListPath))
			{
				return;
			}
			List<string> list = new List<string>();
			foreach (string item in (from x in File.ReadAllLines(ResumeListPath)
				select x.Trim() into x
				where x.Length == 1
				select x).Distinct())
			{
				(int, string, string) tuple = DiskPartitionManagerService.RunPs("Resume-BitLocker -MountPoint '" + item + ":' | Out-Null", 120000);
				if (tuple.Item1 == 0)
				{
					log?.Invoke("✓ Đã bật lại bảo vệ BitLocker trên " + item + ":");
					continue;
				}
				list.Add(char.ToUpperInvariant(item[0]).ToString());
				log?.Invoke("⚠ Chưa bật lại được BitLocker trên " + item + ": - mở Quản lý BitLocker → Tiếp tục bảo vệ (" + tuple.Item3 + ")");
			}
			if (list.Count == 0)
			{
				File.Delete(ResumeListPath);
			}
			else
			{
				File.WriteAllText(ResumeListPath, string.Join("\r\n", list) + "\r\n");
			}
		}
		catch (Exception ex)
		{
			log?.Invoke("⚠ Bật lại BitLocker lỗi: " + ex.Message);
		}
	}

	public static List<GateResult> Evaluate(IEnumerable<DiskLayout> disks)
	{
		List<GateResult> list = new List<GateResult> { PowerGate() };
		IReadOnlyList<DiskDriveInfo> fresh = null;
		try
		{
			fresh = Collector.CollectStorage().Drives;
		}
		catch (Exception ex)
		{
			Diag.Silent("Partition.FreshSmart", ex);
		}
		foreach (DiskLayout disk in disks)
		{
			try
			{
				list.AddRange(HealthAndThermal(disk, fresh));
			}
			catch (Exception ex2)
			{
				Diag.Silent("Partition.Gate.Health", ex2);
			}
			try
			{
				list.AddRange(BitLockerGates(disk));
			}
			catch (Exception ex3)
			{
				Diag.Silent("Partition.Gate.BitLocker", ex3);
			}
			try
			{
				list.AddRange(DirtyGates(disk));
			}
			catch (Exception ex4)
			{
				Diag.Silent("Partition.Gate.Dirty", ex4);
			}
			if (disk.IsReadOnly || disk.IsOffline)
			{
				list.Add(new GateResult
				{
					Level = GateLevel.Block,
					Gate = "disk",
					Title = "Ổ " + disk.Number + " đang chỉ đọc / offline",
					Detail = "Windows không cho ghi lên ổ này."
				});
			}
		}
		return list;
	}
}
