using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using SysInfoWpf.Models.RamDeepTest;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Services.RamDeepTest;

public static class RamDeepPreflightService
{
	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFirmwareType(ref uint firmwareType);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetFirmwareEnvironmentVariable(string lpName, string lpGuid, nint pBuffer, uint nSize);

	private static RamDeepPreflightItem Item(string key, string title, RamDeepPreflightStatus st, string detail, string fix = "")
	{
		return new RamDeepPreflightItem
		{
			Key = key,
			Title = title,
			Status = st,
			Detail = detail,
			FixAction = fix
		};
	}

	public static List<RamDeepPreflightItem> RunAll()
	{
		return new List<RamDeepPreflightItem>
		{
			CheckFirmware(),
			CheckCpuArch(),
			CheckSecureBoot(),
			CheckBitLocker(),
			CheckAdmin(),
			CheckArtifact(),
			CheckReportWritable(),
			CheckPartitionConflict(),
			CheckBootNextConflict(),
			CheckUsbTarget()
		};
	}

	public static bool AllPass(IList<RamDeepPreflightItem> items)
	{
		return items.All((RamDeepPreflightItem i) => i.Status == RamDeepPreflightStatus.Pass);
	}

	private static RamDeepPreflightItem CheckFirmware()
	{
		try
		{
			uint firmwareType = 0u;
			if (GetFirmwareType(ref firmwareType))
			{
				return firmwareType switch
				{
					3u => Item("firmware", "Kiểu firmware: UEFI", RamDeepPreflightStatus.Pass, "Máy đang chạy UEFI — hỗ trợ đường boot UEFI."), 
					2u => Item("firmware", "Kiểu firmware: BIOS Legacy", RamDeepPreflightStatus.Fail, "Máy đang chạy BIOS Legacy. Đường UEFI chưa hỗ trợ — chỉ dùng USB boot thủ công nếu firmware cho phép.", "Dùng đường USB boot (boot menu) thay cho one-time boot từ Windows."), 
					_ => Item("firmware", "Kiểu firmware: không xác định", RamDeepPreflightStatus.Unknown, "GetFirmwareType trả về " + firmwareType + "."), 
				};
			}
			return Item("firmware", "Kiểu firmware", RamDeepPreflightStatus.Unknown, "Không đọc được kiểu firmware.");
		}
		catch (Exception ex)
		{
			return Item("firmware", "Kiểu firmware", RamDeepPreflightStatus.Unknown, "Lỗi đọc firmware: " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckCpuArch()
	{
		if (Environment.Is64BitOperatingSystem)
		{
			return Item("cpu", "Kiến trúc CPU: x64", RamDeepPreflightStatus.Pass, "Hệ thống 64-bit, phù hợp engine UEFI x64.");
		}
		return Item("cpu", "Kiến trúc CPU", RamDeepPreflightStatus.Fail, "Hệ thống không phải 64-bit. Engine UEFI x64 chưa hỗ trợ.", "Dùng test trong Windows (RAM Lab) thay cho đường UEFI.");
	}

	private static RamDeepPreflightItem CheckSecureBoot()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\SecureBoot\\State");
			if (registryKey == null)
			{
				return Item("secureboot", "Secure Boot", RamDeepPreflightStatus.Unknown, "Không đọc được trạng thái Secure Boot (không có khóa registry).");
			}
			if (registryKey.GetValue("UEFISecureBootEnabled") is int num && num == 1)
			{
				return Item("secureboot", "Secure Boot: ĐANG BẬT", RamDeepPreflightStatus.Warn, "EFI chưa ký sẽ KHÔNG chạy được trên đường Secure Boot mặc định. Cần EFI đã ký hoặc tắt Secure Boot (không tự tắt).", "Dùng EFI đã ký khi có, hoặc tắt Secure Boot thủ công trong firmware rồi thử lại. CA05 không tự tắt Secure Boot.");
			}
			return Item("secureboot", "Secure Boot: TẮT", RamDeepPreflightStatus.Pass, "Secure Boot đang tắt — EFI chưa ký có thể boot (tùy firmware).");
		}
		catch (Exception ex)
		{
			return Item("secureboot", "Secure Boot", RamDeepPreflightStatus.Unknown, "Lỗi đọc Secure Boot: " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckBitLocker()
	{
		try
		{
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2\\Security\\MicrosoftVolumeEncryption", "SELECT ProtectionStatus FROM Win32_EncryptableVolume"))
			{
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					using (item)
					{
						if (item["ProtectionStatus"] is uint num && num == 1)
						{
							return Item("bitlocker", "BitLocker: ĐANG BẬT trên ít nhất một ổ", RamDeepPreflightStatus.Warn, "Thay đổi boot có thể dẫn đến yêu cầu recovery key trên một số cấu hình. Hãy kiểm tra khả năng lấy recovery key TRƯỚC khi restart. CA05 không đọc/upload recovery key và không tự suspend BitLocker.", "Xác nhận bạn có recovery key (tài khoản Microsoft / bản in / USB), rồi mới tiếp tục.");
						}
					}
				}
			}
			return Item("bitlocker", "BitLocker: không phát hiện ổ đang mã hóa", RamDeepPreflightStatus.Pass, "Không thấy volume nào có ProtectionStatus = On (hoặc không có provider).");
		}
		catch (Exception ex)
		{
			return Item("bitlocker", "BitLocker", RamDeepPreflightStatus.Unknown, "Không kiểm tra được BitLocker (thiếu quyền/provider): " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckAdmin()
	{
		try
		{
			if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
			{
				return Item("admin", "Quyền quản trị", RamDeepPreflightStatus.Pass, "Đang chạy với quyền quản trị.");
			}
			return Item("admin", "Quyền quản trị", RamDeepPreflightStatus.Warn, "Chưa chạy quyền quản trị. Một số thao tác boot cần quyền cao.", "Chạy CA05 bằng 'Run as administrator' rồi kiểm tra lại.");
		}
		catch (Exception ex)
		{
			return Item("admin", "Quyền quản trị", RamDeepPreflightStatus.Unknown, "Lỗi kiểm tra quyền: " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckArtifact()
	{
		RamDeepArtifactService.ArtifactStatus artifactStatus = RamDeepArtifactService.Status();
		if (!artifactStatus.Available)
		{
			return Item("artifact", "Engine UEFI", RamDeepPreflightStatus.Fail, artifactStatus.Reason, "Engine UEFI chưa được build/phát hành. Dùng test trong Windows (RAM Lab) hoặc USB MemTest86.");
		}
		return Item("artifact", "Engine UEFI", RamDeepPreflightStatus.Pass, "Artifact " + artifactStatus.Version + " (SHA-256: " + artifactStatus.Hash + ").");
	}

	private static RamDeepPreflightItem CheckReportWritable()
	{
		try
		{
			string defaultRoot = RamDeepSessionStore.DefaultRoot;
			Directory.CreateDirectory(defaultRoot);
			string path = Path.Combine(defaultRoot, ".write-test.tmp");
			File.WriteAllText(path, "ok");
			string text = File.ReadAllText(path);
			File.Delete(path);
			if (text == "ok")
			{
				return Item("report", "Khả năng ghi báo cáo", RamDeepPreflightStatus.Pass, "Ghi/flush/readback file nhỏ thành công tại " + defaultRoot + ".");
			}
			return Item("report", "Khả năng ghi báo cáo", RamDeepPreflightStatus.Fail, "Readback không khớp — nơi lưu kết quả không đáng tin.");
		}
		catch (Exception ex)
		{
			return Item("report", "Khả năng ghi báo cáo", RamDeepPreflightStatus.Fail, "Không ghi được báo cáo: " + ex.Message, "Kiểm tra quyền ghi thư mục app-data.");
		}
	}

	private static RamDeepPreflightItem CheckPartitionConflict()
	{
		try
		{
			if (NativeBootService.IsScheduled)
			{
				return Item("partition-conflict", "Xung đột: thao tác phân vùng đang chờ reboot", RamDeepPreflightStatus.Fail, "Đang có thao tác phân vùng chờ reboot (BootExecute). Không arm RAM reboot khi còn job này.", "Chạy/hủy xong thao tác phân vùng trong mục Chia ổ trước, rồi kiểm tra lại. CA05 không tự xóa/chạy job phân vùng.");
			}
			return Item("partition-conflict", "Xung đột phân vùng", RamDeepPreflightStatus.Pass, "Không có thao tác phân vùng nào đang chờ reboot.");
		}
		catch (Exception ex)
		{
			return Item("partition-conflict", "Xung đột phân vùng", RamDeepPreflightStatus.Unknown, "Không kiểm tra được: " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckBootNextConflict()
	{
		try
		{
			nint num = Marshal.AllocHGlobal(4096);
			try
			{
				if (GetFirmwareEnvironmentVariable("BootNext", "{8BE4DF61-93CA-11D2-AA0D-00E0CFC3D5F3}", num, 4096u) != 0)
				{
					return Item("bootnext", "BootNext đã tồn tại", RamDeepPreflightStatus.Warn, "Đã có BootNext từ phần mềm khác. CA05 không tự ghi đè.", "Dùng boot menu thủ công (phím boot menu của máy) để chọn thiết bị test, hoặc xóa BootNext của phần mềm kia rồi kiểm tra lại.");
				}
				return Item("bootnext", "BootNext", RamDeepPreflightStatus.Pass, "Chưa có BootNext — không xung đột.");
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (Exception ex)
		{
			return Item("bootnext", "BootNext", RamDeepPreflightStatus.Unknown, "Không đọc được BootNext: " + ex.Message);
		}
	}

	private static RamDeepPreflightItem CheckUsbTarget()
	{
		try
		{
			List<string> list = new List<string>();
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				if (driveInfo.DriveType == DriveType.Removable && driveInfo.IsReady)
				{
					list.Add(driveInfo.Name + " (" + driveInfo.DriveFormat + ", trống " + driveInfo.AvailableFreeSpace / 1048576 + " MB)");
				}
			}
			if (list.Count == 0)
			{
				return Item("usb", "USB boot", RamDeepPreflightStatus.Warn, "Chưa thấy USB nào đang cắm. Cắm USB FAT32 để dùng đường USB boot.", "Cắm USB FAT32 (không cần format — CA05 không tự format USB).");
			}
			return Item("usb", "USB boot", RamDeepPreflightStatus.Pass, "USB đang cắm: " + string.Join("; ", list) + ". CA05 không tự format USB.");
		}
		catch (Exception ex)
		{
			return Item("usb", "USB boot", RamDeepPreflightStatus.Unknown, "Lỗi liệt kê USB: " + ex.Message);
		}
	}
}
