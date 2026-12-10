using System;
using System.Management;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

public static class RamSmBiosWindows
{
	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint GetSystemFirmwareTable(uint FirmwareTableProviderSignature, uint FirmwareTableID, nint pFirmwareTableBuffer, uint BufferSize);

	public static RamSmBios.RamSystemInfo ReadSystemInfo()
	{
		RamSmBios.RamSystemInfo ramSystemInfo = TryReadSmbiosRaw();
		if (ramSystemInfo != null && ramSystemInfo.Modules.Count > 0)
		{
			return ramSystemInfo;
		}
		RamSmBios.RamSystemInfo ramSystemInfo2 = TryReadWmi();
		if (ramSystemInfo2 != null && ramSystemInfo2.Modules.Count > 0)
		{
			return ramSystemInfo2;
		}
		return ramSystemInfo ?? ramSystemInfo2 ?? new RamSmBios.RamSystemInfo
		{
			Error = "Không đọc được thông tin RAM từ SMBIOS lẫn WMI."
		};
	}

	private static RamSmBios.RamSystemInfo TryReadSmbiosRaw()
	{
		try
		{
			uint systemFirmwareTable = GetSystemFirmwareTable(1381190978u, 0u, IntPtr.Zero, 0u);
			if (systemFirmwareTable == 0)
			{
				return new RamSmBios.RamSystemInfo
				{
					Error = "GetSystemFirmwareTable('RSMB') trả về 0 byte."
				};
			}
			nint num = Marshal.AllocHGlobal((int)systemFirmwareTable);
			try
			{
				uint systemFirmwareTable2 = GetSystemFirmwareTable(1381190978u, 0u, num, systemFirmwareTable);
				if (systemFirmwareTable2 == 0)
				{
					return new RamSmBios.RamSystemInfo
					{
						Error = "GetSystemFirmwareTable('RSMB') lần 2 thất bại."
					};
				}
				byte[] array = new byte[systemFirmwareTable2];
				Marshal.Copy(num, array, 0, (int)systemFirmwareTable2);
				byte[] array2 = array;
				if (systemFirmwareTable2 > 8)
				{
					long num2 = BitConverter.ToUInt32(array, 4);
					if (num2 <= 0 || num2 > systemFirmwareTable2 - 8)
					{
						num2 = systemFirmwareTable2 - 8;
					}
					array2 = new byte[num2];
					Array.Copy(array, 8L, array2, 0L, num2);
				}
				RamSmBios.RamSystemInfo ramSystemInfo = RamSmBios.ParseSmbiosTable(array2);
				if (ramSystemInfo.Modules.Count == 0)
				{
					ramSystemInfo.Error = "Bảng SMBIOS không có module RAM nào (có thể OEM không điền).";
				}
				return ramSystemInfo;
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (Exception ex)
		{
			return new RamSmBios.RamSystemInfo
			{
				Error = "Lỗi đọc SMBIOS: " + ex.Message
			};
		}
	}

	private static RamSmBios.RamSystemInfo TryReadWmi()
	{
		RamSmBios.RamSystemInfo ramSystemInfo = new RamSmBios.RamSystemInfo
		{
			Source = "WMI"
		};
		try
		{
			using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_PhysicalMemory"))
			{
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					try
					{
						RamSmBios.RamModuleInfo ramModuleInfo = new RamSmBios.RamModuleInfo
						{
							Source = "WMI"
						};
						try
						{
							ramModuleInfo.CapacityBytes = Convert.ToInt64(item["Capacity"] ?? ((object)0));
						}
						catch
						{
						}
						ramModuleInfo.Slot = (item["DeviceLocator"] as string) ?? "";
						ramModuleInfo.BankLocator = (item["BankLabel"] as string) ?? "";
						try
						{
							ramModuleInfo.SpeedMTs = Convert.ToInt32(item["Speed"] ?? ((object)0));
						}
						catch
						{
						}
						try
						{
							ramModuleInfo.Type = RamSmBios.MapCimMemoryType(Convert.ToInt64(item["MemoryType"] ?? ((object)0)));
						}
						catch
						{
						}
						if (ramModuleInfo.Type.Length == 0 || ramModuleInfo.Type == "Unknown" || ramModuleInfo.Type == "Other" || ramModuleInfo.Type.StartsWith("Không rõ"))
						{
							try
							{
								int num = Convert.ToInt32(item["SMBIOSMemoryType"] ?? ((object)0));
								if (num > 2)
								{
									string text = RamSmBios.MapSmbiosMemoryType(num);
									if (!text.StartsWith("Không rõ"))
									{
										ramModuleInfo.Type = text;
									}
								}
							}
							catch
							{
							}
						}
						try
						{
							ramModuleInfo.FormFactor = RamSmBios.MapCimFormFactor(Convert.ToInt64(item["FormFactor"] ?? ((object)0)));
						}
						catch
						{
						}
						ramModuleInfo.Manufacturer = Clean(item["Manufacturer"] as string);
						ramModuleInfo.PartNumber = Clean(item["PartNumber"] as string);
						if (ramModuleInfo.CapacityBytes > 0)
						{
							ramSystemInfo.Modules.Add(ramModuleInfo);
						}
					}
					catch
					{
					}
					finally
					{
						item.Dispose();
					}
				}
			}
			try
			{
				using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT MemoryErrorCorrection, TotalWidth, DataWidth FROM Win32_PhysicalMemoryArray");
				using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
				foreach (ManagementObject item2 in managementObjectCollection2)
				{
					try
					{
						string text2 = RamSmBios.MapEccKind(Convert.ToInt32(item2["MemoryErrorCorrection"] ?? ((object)0)), out var present);
						if (text2.Length > 0)
						{
							ramSystemInfo.EccKind = text2;
							ramSystemInfo.EccPresent = present;
							continue;
						}
						long num2 = Convert.ToInt64(item2["TotalWidth"] ?? ((object)0));
						long num3 = Convert.ToInt64(item2["DataWidth"] ?? ((object)0));
						if (num2 > num3 && num3 > 0)
						{
							ramSystemInfo.EccKind = "ECC (TotalWidth " + num2 + " > DataWidth " + num3 + ")";
							ramSystemInfo.EccPresent = true;
						}
					}
					catch
					{
					}
					finally
					{
						item2.Dispose();
					}
				}
			}
			catch
			{
			}
			foreach (RamSmBios.RamModuleInfo module in ramSystemInfo.Modules)
			{
				ramSystemInfo.TotalBytes += module.CapacityBytes;
			}
			if (ramSystemInfo.Modules.Count == 0)
			{
				ramSystemInfo.Error = "WMI Win32_PhysicalMemory không trả về module nào.";
			}
			return ramSystemInfo;
		}
		catch (Exception ex)
		{
			ramSystemInfo.Error = "Lỗi đọc WMI Win32_PhysicalMemory: " + ex.Message;
			return ramSystemInfo;
		}
	}

	private static string Clean(string s)
	{
		return (s ?? "").Trim();
	}
}
