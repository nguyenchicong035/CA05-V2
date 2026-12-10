using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class DiskInfoService
{
	private sealed class LhmVals
	{
		public double? HealthPct;

		public double? TempC;

		public double? SparePct;

		public double? SpareThr;

		public double? UsedPct;

		public double? ReadGB;

		public double? WrittenGB;

		public double? PowerOnHours;

		public double? PowerCycles;

		public double? Unsafe;

		public double? WriteAmp;

		public string HealthSrc = "";
	}

	private enum UsbNvmeBridge
	{
		AsMedia,
		Realtek,
		JMicron
	}

	private static class DiskIo
	{
		private struct DEVPROPKEY
		{
			public Guid fmtid;

			public uint pid;
		}

		private const uint IOCTL_STORAGE_QUERY_PROPERTY = 2954240u;

		private const uint IOCTL_ATA_PASS_THROUGH = 315436u;

		private const uint StorageAdapterProtocolSpecificProperty = 49u;

		private const uint StorageDeviceProtocolSpecificPropertyId = 50u;

		private const uint StorageDeviceTemperatureProperty = 52u;

		private const uint IOCTL_SCSI_GET_ADDRESS = 266264u;

		private const uint IOCTL_SCSI_MINIPORT = 315400u;

		private const uint IOCTL_INTEL_NVME_PASS_THROUGH = 4026542088u;

		private const uint SMART_RCV_DRIVE_DATA = 508040u;

		private const uint GENERIC_READ = 2147483648u;

		private const uint GENERIC_WRITE = 1073741824u;

		private const uint FILE_SHARE_RW = 3u;

		private const uint OPEN_EXISTING = 3u;

		private const uint IOCTL_SCSI_PASS_THROUGH = 315396u;

		private const int SptHdr = 56;

		private const int SptSense = 32;

		private const int SptData = 96;

		private static readonly Guid PciFmt = new Guid("3AB22E31-8264-4b4e-9AF5-A8D2D8E33E62");

		private const uint PidCurSpeed = 9u;

		private const uint PidCurWidth = 10u;

		private const uint PidMaxSpeed = 11u;

		private const uint PidMaxWidth = 12u;

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint sec, uint disp, uint flags, nint tmpl);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, nint ov);

		private static SafeFileHandle Open(int index, uint access)
		{
			SafeFileHandle safeFileHandle = CreateFileW("\\\\.\\PhysicalDrive" + index, access, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (safeFileHandle.IsInvalid)
			{
				safeFileHandle.Dispose();
				return null;
			}
			return safeFileHandle;
		}

		public static SafeFileHandle OpenNvme(int index)
		{
			return Open(index, 0u) ?? Open(index, 3221225472u);
		}

		public static SafeFileHandle OpenRw(int index)
		{
			return Open(index, 3221225472u);
		}

		private static void P32(byte[] b, int off, uint v)
		{
			BitConverter.GetBytes(v).CopyTo(b, off);
		}

		private static byte[] Scsi(SafeFileHandle h, byte[] cdb, int dataLen, bool dataIn, byte[] payload)
		{
			if (IntPtr.Size != 8 || h == null || cdb == null || cdb.Length > 16)
			{
				return null;
			}
			byte[] array = new byte[96 + dataLen];
			BitConverter.GetBytes((ushort)56).CopyTo(array, 0);
			array[6] = (byte)cdb.Length;
			array[7] = 32;
			array[8] = (dataIn ? ((byte)1) : ((byte)0));
			P32(array, 12, (uint)dataLen);
			P32(array, 16, 5u);
			BitConverter.GetBytes(96L).CopyTo(array, 24);
			P32(array, 32, 56u);
			Buffer.BlockCopy(cdb, 0, array, 36, cdb.Length);
			if (!dataIn && payload != null)
			{
				Buffer.BlockCopy(payload, 0, array, 96, Math.Min(payload.Length, dataLen));
			}
			if (!DeviceIoControl(h, 315396u, array, array.Length, array, array.Length, out var _, IntPtr.Zero))
			{
				return null;
			}
			if (array[2] != 0)
			{
				return null;
			}
			if (!dataIn)
			{
				return new byte[0];
			}
			byte[] array2 = new byte[dataLen];
			Buffer.BlockCopy(array, 96, array2, 0, dataLen);
			return array2;
		}

		public static byte[] SatRead(SafeFileHandle h, byte feature, byte count, byte lbaLow, byte lbaMid, byte lbaHigh, byte command)
		{
			return Scsi(h, new byte[16]
			{
				133, 8, 14, 0, feature, 0, count, 0, lbaLow, 0,
				lbaMid, 0, lbaHigh, 160, command, 0
			}, 512, dataIn: true, null);
		}

		public static byte[] UsbNvme(SafeFileHandle h, UsbNvmeBridge br, byte opcode, byte cdw10, int len)
		{
			try
			{
				switch (br)
				{
				case UsbNvmeBridge.AsMedia:
					return Scsi(h, new byte[16]
					{
						230, opcode, 0, cdw10, 0, 0, 0, 0, 0, 0,
						0, 0, 0, 0, 0, 0
					}, len, dataIn: true, null);
				case UsbNvmeBridge.Realtek:
					return Scsi(h, new byte[16]
					{
						228,
						(byte)(len & 0xFF),
						(byte)((len >> 8) & 0xFF),
						opcode,
						cdw10,
						0,
						0,
						0,
						0,
						0,
						0,
						0,
						0,
						0,
						0,
						0
					}, len, dataIn: true, null);
				default:
				{
					byte[] array = new byte[512];
					array[0] = 78;
					array[1] = 86;
					array[2] = 77;
					array[3] = 69;
					array[8] = opcode;
					array[48] = cdw10;
					if (Scsi(h, new byte[12]
					{
						161, 128, 0, 2, 0, 0, 0, 0, 0, 0,
						0, 0
					}, 512, dataIn: false, array) == null)
					{
						return null;
					}
					return Scsi(h, new byte[12]
					{
						161,
						130,
						0,
						(byte)((len >> 8) & 0xFF),
						(byte)(len & 0xFF),
						0,
						0,
						0,
						0,
						0,
						0,
						0
					}, len, dataIn: true, null);
				}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskIo.UsbNvme", ex);
				return null;
			}
		}

		public static byte[] NvmeQuery(SafeFileHandle h, uint dataType, uint requestValue, uint subValue, int dataLen)
		{
			return NvmeQuery(h, 49u, dataType, requestValue, subValue, dataLen) ?? NvmeQuery(h, 50u, dataType, requestValue, subValue, dataLen);
		}

		private static byte[] NvmeQuery(SafeFileHandle h, uint propertyId, uint dataType, uint requestValue, uint subValue, int dataLen)
		{
			byte[] array = new byte[48 + dataLen];
			P32(array, 0, propertyId);
			P32(array, 4, 0u);
			P32(array, 8, 3u);
			P32(array, 12, dataType);
			P32(array, 16, requestValue);
			P32(array, 20, subValue);
			P32(array, 24, 40u);
			P32(array, 28, (uint)dataLen);
			if (!DeviceIoControl(h, 2954240u, array, array.Length, array, array.Length, out var returned, IntPtr.Zero))
			{
				return null;
			}
			if (returned < 48)
			{
				return null;
			}
			int num = (int)(8 + BitConverter.ToUInt32(array, 24));
			int num2 = (int)BitConverter.ToUInt32(array, 28);
			if (num < 0 || num2 <= 0 || num + Math.Min(num2, dataLen) > array.Length)
			{
				return null;
			}
			byte[] array2 = new byte[Math.Min(num2, dataLen)];
			Buffer.BlockCopy(array, num, array2, 0, array2.Length);
			return array2;
		}

		public static byte[] AtaIdentify(int index)
		{
			if (IntPtr.Size != 8)
			{
				return null;
			}
			using SafeFileHandle safeFileHandle = Open(index, 3221225472u);
			if (safeFileHandle == null)
			{
				return null;
			}
			byte[] array = new byte[560];
			BitConverter.GetBytes((ushort)48).CopyTo(array, 0);
			BitConverter.GetBytes((ushort)3).CopyTo(array, 2);
			P32(array, 8, 512u);
			P32(array, 12, 5u);
			BitConverter.GetBytes(48L).CopyTo(array, 24);
			array[46] = 236;
			if (!DeviceIoControl(safeFileHandle, 315436u, array, array.Length, array, array.Length, out var _, IntPtr.Zero))
			{
				return null;
			}
			if ((array[46] & 1) != 0)
			{
				return null;
			}
			byte[] array2 = new byte[512];
			Buffer.BlockCopy(array, 48, array2, 0, 512);
			return array2;
		}

		public static bool TryScsiAddress(int index, out byte port, out byte path, out byte target, out byte lun)
		{
			port = (path = (target = (lun = 0)));
			try
			{
				using SafeFileHandle safeFileHandle = Open(index, 0u) ?? Open(index, 3221225472u);
				if (safeFileHandle == null)
				{
					return false;
				}
				byte[] array = new byte[8];
				P32(array, 0, 8u);
				if (!DeviceIoControl(safeFileHandle, 266264u, array, array.Length, array, array.Length, out var returned, IntPtr.Zero) || returned < 8)
				{
					return false;
				}
				port = array[4];
				path = array[5];
				target = array[6];
				lun = array[7];
				return true;
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskIo.TryScsiAddress", ex);
				return false;
			}
		}

		public static byte[] IntelNvm(byte port, byte path, byte target, byte lun, byte opcode, uint nsid, uint cdw10, int dataLen)
		{
			if (IntPtr.Size != 8 || dataLen <= 0 || dataLen > 4096)
			{
				return null;
			}
			SafeFileHandle safeFileHandle = null;
			try
			{
				safeFileHandle = CreateFileW("\\\\.\\Scsi" + port.ToString(Inv) + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
				if (safeFileHandle.IsInvalid)
				{
					return null;
				}
				byte[] array = new byte[4260];
				P32(array, 0, 28u);
				Encoding.ASCII.GetBytes("IntelNvm").CopyTo(array, 4);
				P32(array, 12, 10u);
				P32(array, 16, 4026542088u);
				P32(array, 24, 4232u);
				array[28] = 1;
				array[29] = path;
				array[30] = target;
				array[31] = lun;
				array[32] = opcode;
				P32(array, 36, nsid);
				P32(array, 72, cdw10);
				P32(array, 116, 164u);
				P32(array, 120, 4096u);
				if (!DeviceIoControl(safeFileHandle, 315400u, array, array.Length, array, array.Length, out var _, IntPtr.Zero))
				{
					return null;
				}
				if (BitConverter.ToUInt32(array, 20) != 0)
				{
					return null;
				}
				if (((BitConverter.ToUInt32(array, 108) >> 17) & 0x7FF) != 0)
				{
					return null;
				}
				byte[] array2 = new byte[dataLen];
				Buffer.BlockCopy(array, 164, array2, 0, dataLen);
				bool flag = true;
				for (int i = 0; (i < array2.Length) & flag; i++)
				{
					if (array2[i] != 0)
					{
						flag = false;
					}
				}
				return flag ? null : array2;
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskIo.IntelNvm", ex);
				return null;
			}
			finally
			{
				safeFileHandle?.Dispose();
			}
		}

		public static byte[] SmartRead(int index, byte feature)
		{
			return SmartCmd(index, feature, 1, 1, 79, 194, 176);
		}

		public static byte[] SmartIdentify(int index)
		{
			return SmartCmd(index, 0, 1, 0, 0, 0, 236);
		}

		public static (int Cur, int Max)? SctStatus(int index)
		{
			byte[] array = SmartCmd(index, 213, 1, 224, 79, 194, 176);
			if (array == null || array.Length < 205)
			{
				return null;
			}
			int num = array[0] | (array[1] << 8);
			if (num < 2 || num > 3)
			{
				return null;
			}
			int num2 = (sbyte)array[200];
			if (array[200] == 128 || num2 <= 0 || num2 >= 120)
			{
				return null;
			}
			int num3 = ((array[204] != 128) ? ((sbyte)array[204]) : 0);
			return (num2, (num3 > 0 && num3 < 150) ? num3 : 0);
		}

		private static byte[] SmartCmd(int index, byte feature, byte count, byte number, byte cylLow, byte cylHigh, byte command)
		{
			if (IntPtr.Size != 8)
			{
				return null;
			}
			try
			{
				using SafeFileHandle safeFileHandle = Open(index, 3221225472u);
				if (safeFileHandle == null)
				{
					return null;
				}
				byte[] array = new byte[32];
				P32(array, 0, 512u);
				array[4] = feature;
				array[5] = count;
				array[6] = number;
				array[7] = cylLow;
				array[8] = cylHigh;
				array[9] = 160;
				array[10] = command;
				array[12] = 0;
				byte[] array2 = new byte[528];
				if (!DeviceIoControl(safeFileHandle, 508040u, array, array.Length, array2, array2.Length, out var returned, IntPtr.Zero))
				{
					return null;
				}
				if (returned < 378 || array2[4] != 0)
				{
					return null;
				}
				byte[] array3 = new byte[512];
				Buffer.BlockCopy(array2, 16, array3, 0, Math.Min(512, returned - 16));
				bool flag = true;
				for (int i = 0; (i < 64) & flag; i++)
				{
					if (array3[i] != 0)
					{
						flag = false;
					}
				}
				return flag ? null : array3;
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskIo.SmartCmd", ex);
				return null;
			}
		}

		public static double? DeviceTemperature(int index)
		{
			try
			{
				using SafeFileHandle safeFileHandle = Open(index, 0u) ?? Open(index, 2147483648u);
				if (safeFileHandle == null)
				{
					return null;
				}
				byte[] array = new byte[12];
				P32(array, 0, 52u);
				P32(array, 4, 0u);
				byte[] array2 = new byte[1024];
				if (!DeviceIoControl(safeFileHandle, 2954240u, array, array.Length, array2, array2.Length, out var returned, IntPtr.Zero) || returned < 24)
				{
					return null;
				}
				int num = BitConverter.ToUInt16(array2, 12);
				double num2 = double.NaN;
				for (int i = 0; i < num && 24 + i * 16 + 4 <= returned; i++)
				{
					short num3 = BitConverter.ToInt16(array2, 24 + i * 16 + 2);
					if (num3 > 0 && num3 < 120 && (double.IsNaN(num2) || (double)num3 > num2))
					{
						num2 = num3;
					}
				}
				return double.IsNaN(num2) ? ((double?)null) : new double?(num2);
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskIo.DeviceTemperature", ex);
				return null;
			}
		}

		[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
		private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

		[DllImport("cfgmgr32.dll")]
		private static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

		[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
		private static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buf, int len, uint flags);

		[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
		private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint propType, byte[] buf, ref uint size, uint flags);

		private static bool ReadU32(uint dn, uint pid, out uint val)
		{
			val = 0u;
			DEVPROPKEY key = new DEVPROPKEY
			{
				fmtid = PciFmt,
				pid = pid
			};
			byte[] array = new byte[8];
			uint size = (uint)array.Length;
			if (CM_Get_DevNode_PropertyW(dn, ref key, out var _, array, ref size, 0u) != 0 || size == 0)
			{
				return false;
			}
			val = ((size >= 4) ? BitConverter.ToUInt32(array, 0) : array[0]);
			return true;
		}

		private static int Gen(uint v)
		{
			if (v >= 1 && v <= 6)
			{
				return (int)v;
			}
			return v switch
			{
				2500u => 1, 
				5000u => 2, 
				8000u => 3, 
				16000u => 4, 
				32000u => 5, 
				64000u => 6, 
				_ => 0, 
			};
		}

		public static bool TryReadPcieLink(string pnpId, out int curGen, out int curW, out int maxGen, out int maxW)
		{
			curGen = (curW = (maxGen = (maxW = 0)));
			if (string.IsNullOrEmpty(pnpId))
			{
				return false;
			}
			try
			{
				if (CM_Locate_DevNodeW(out var devInst, pnpId, 0u) != 0)
				{
					return false;
				}
				for (int i = 0; i < 8; i++)
				{
					if (CM_Get_Parent(out var parent, devInst, 0u) != 0)
					{
						return false;
					}
					devInst = parent;
					StringBuilder stringBuilder = new StringBuilder(512);
					if (CM_Get_Device_IDW(devInst, stringBuilder, stringBuilder.Capacity, 0u) != 0)
					{
						return false;
					}
					if (stringBuilder.ToString().StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
					{
						if (ReadU32(devInst, 9u, out var val))
						{
							curGen = Gen(val);
						}
						if (ReadU32(devInst, 10u, out var val2))
						{
							curW = (int)val2;
						}
						if (ReadU32(devInst, 11u, out var val3))
						{
							maxGen = Gen(val3);
						}
						if (ReadU32(devInst, 12u, out var val4))
						{
							maxW = (int)val4;
						}
						return curGen > 0 && curW > 0;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("Storage", "Warn", "Đọc PCIe link lỗi: " + Diag.Reason(ex), ex);
			}
			return false;
		}
	}

	public const double HealthCautionAtOrBelow = 30.0;

	public const double HealthBadAtOrBelow = 10.0;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private const RegexOptions Ro = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly Regex RxSlotM2 = new Regex("(?<![A-Za-z0-9])M\\.?2(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxSlotNvme = new Regex("NVMe", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxSlotStorage = new Regex("Storage", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxSlotPcie = new Regex("PCI[\\s_-]*E|PCI\\s*Express", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private const double TbDivisor = 1000000000000.0;

	private const double MaxPlausibleTb = 100000.0;

	private const ulong MaxPlausibleCounter = 10000000000uL;

	private static readonly Regex RxSpaces = new Regex("\\s{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Dictionary<int, string> AtaNames = new Dictionary<int, string>
	{
		[1] = "Read Error Rate",
		[2] = "Throughput Performance",
		[3] = "Spin-Up Time",
		[4] = "Start/Stop Count",
		[5] = "Reallocated Sectors Count",
		[7] = "Seek Error Rate",
		[8] = "Seek Time Performance",
		[9] = "Power-On Hours",
		[10] = "Spin Retry Count",
		[11] = "Recalibration Retries",
		[12] = "Power Cycle Count",
		[169] = "Remaining Lifetime Percentage",
		[170] = "Available Reserved Space",
		[171] = "Program Fail Count",
		[172] = "Erase Fail Count",
		[173] = "Wear Leveling Count",
		[174] = "Unexpected Power Loss Count",
		[177] = "Wear Range Delta",
		[180] = "Unused Reserved Block Count",
		[181] = "Program Fail Count",
		[182] = "Erase Fail Count",
		[183] = "SATA Downshift Error Count",
		[184] = "End-to-End Error",
		[187] = "Reported Uncorrectable Errors",
		[188] = "Command Timeout",
		[189] = "High Fly Writes",
		[190] = "Airflow Temperature",
		[191] = "G-Sense Error Rate",
		[192] = "Power-Off Retract Count",
		[193] = "Load/Unload Cycle Count",
		[194] = "Temperature",
		[195] = "Hardware ECC Recovered",
		[196] = "Reallocation Event Count",
		[197] = "Current Pending Sector Count",
		[198] = "Uncorrectable Sector Count",
		[199] = "UltraDMA CRC Error Count",
		[200] = "Write Error Rate",
		[202] = "Percent Lifetime Remaining",
		[231] = "SSD Life Left",
		[232] = "Available Reserved Space",
		[233] = "Media Wearout Indicator",
		[241] = "Total LBAs Written",
		[242] = "Total LBAs Read",
		[249] = "Total NAND Writes",
		[250] = "NAND Reads / Writes"
	};

	private static readonly Regex RxLife = new Regex("remaining life|life left|ssd life|^life$|health|media wearout", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxUsed = new Regex("percentage used|percent used|endurance used|used endurance|life used", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxWritten = new Regex("written|host writes?|total (host )?writes|nand writes", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxRead = new Regex("data read|bytes read|lbas read|host reads?|total (host )?reads", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxCycles = new Regex("power[\\s_-]*cycle|power[\\s_-]*on[\\s_-]*count|start.?stop", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxPowerOn = new Regex("power[\\s_-]*on", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxUnsafe = new Regex("unsafe|unexpected power|power[\\s_-]*loss", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxM2Size = new Regex("(?<![0-9])(2230|2242|2260|2280|22110)(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxInch25 = new Regex("(?<![0-9])2[.,]5\\s*(-|\\s)?\\s*(inch|in\\b|\")", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxUsbBridge = new Regex("USB|SCSI|UASP|ASMT|ASM2[0-9]{2}|RTL92|RTL93|JMS5|JMicron|NVME|SAT\\b|Thunderbolt|USB4", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const double DiskTempMinC = 10.0;

	public const double DiskTempMaxC = 95.0;

	private static readonly Regex RxAsm246 = new Regex("ASM246[0-9X]", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static DiskInfoContext CreateContext(StorageSmart[] lhm, int diskCount)
	{
		DiskInfoContext diskInfoContext = new DiskInfoContext
		{
			Lhm = (lhm ?? new StorageSmart[0]),
			DiskCount = diskCount
		};
		try
		{
			foreach (WmiObj item in Wmi.Query("MSStorageDriver_FailurePredictData", "root\\wmi", null, "Storage"))
			{
				byte[] array = item.Bytes("VendorSpecific");
				if (array != null && item.S("InstanceName").Length > 0)
				{
					diskInfoContext.AtaData[item.S("InstanceName")] = array;
				}
			}
			foreach (WmiObj item2 in Wmi.Query("MSStorageDriver_FailurePredictThresholds", "root\\wmi", null, "Storage"))
			{
				byte[] array2 = item2.Bytes("VendorSpecific");
				if (array2 != null && item2.S("InstanceName").Length > 0)
				{
					diskInfoContext.AtaThresholds[item2.S("InstanceName")] = array2;
				}
			}
			foreach (WmiObj item3 in Wmi.Query("MSStorageDriver_ATAPISmartData", "root\\wmi", null, "Storage", "*", quiet: true))
			{
				byte[] array3 = item3.Bytes("VendorSpecific");
				string text = item3.S("InstanceName");
				if (array3 != null && array3.Length >= 362 && text.Length > 0 && !diskInfoContext.AtaData.ContainsKey(text))
				{
					diskInfoContext.AtaData[text] = array3;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Warn", "Đọc bảng SMART ATA (root\\wmi) lỗi: " + Diag.Reason(ex), ex);
		}
		return diskInfoContext;
	}

	public static DiskDriveInfo Read(DiskInfoContext ctx, WmiObj disk, WmiObj pd, WmiObj rc, string busName, string mediaName)
	{
		DiskDriveInfo diskDriveInfo = new DiskDriveInfo
		{
			Index = (int)disk.L("Index"),
			Model = disk.S("Model"),
			CapacityBytes = disk.L("Size"),
			MediaType = (mediaName ?? ""),
			BusType = (busName ?? ""),
			Firmware = disk.S("FirmwareRevision"),
			SerialNumber = disk.S("SerialNumber")
		};
		string pnp = disk.S("PNPDeviceID");
		List<string> list = new List<string>();
		diskDriveInfo.InterfaceKind = DetectKind(busName, pnp, diskDriveInfo.Model);
		if (pd != null && pd.L("SpindleSpeed") > 0 && pd.L("SpindleSpeed") < uint.MaxValue)
		{
			diskDriveInfo.SpindleSpeedRpm = pd.L("SpindleSpeed");
		}
		bool flag = IsRaidPath(busName, pnp);
		try
		{
			if (diskDriveInfo.InterfaceKind == DiskInterfaceKind.NVMe)
			{
				ReadNvme(diskDriveInfo, pnp, list);
			}
			else if (diskDriveInfo.InterfaceKind == DiskInterfaceKind.SATA)
			{
				ReadSata(ctx, diskDriveInfo, pnp, list);
			}
			else
			{
				diskDriveInfo.InterfaceName = (string.IsNullOrEmpty(busName) ? "" : busName);
				if (!flag && LooksUsbBridge(busName, pnp, diskDriveInfo.Model))
				{
					ReadUsbBridge(diskDriveInfo, pnp, list);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Warn", $"Đọc trực tiếp ổ #{diskDriveInfo.Index} '{diskDriveInfo.Model}' lỗi: " + Diag.Reason(ex), ex);
		}
		try
		{
			ReadBehindRaid(ctx, diskDriveInfo, pnp, flag, list);
		}
		catch (Exception ex2)
		{
			Diag.Log("Storage", "Warn", $"Đọc ổ #{diskDriveInfo.Index} qua RAID/miniport lỗi: " + Diag.Reason(ex2), ex2);
		}
		try
		{
			MergeLhmAndWindows(ctx, diskDriveInfo, pd, rc, list);
		}
		catch (Exception ex3)
		{
			Diag.Log("Storage", "Warn", $"Gộp LHM/Windows cho ổ #{diskDriveInfo.Index} lỗi: " + Diag.Reason(ex3), ex3);
		}
		try
		{
			if (!diskDriveInfo.TemperatureC.HasValue)
			{
				double? temperatureC = DiskIo.DeviceTemperature(diskDriveInfo.Index);
				if (temperatureC.HasValue)
				{
					diskDriveInfo.TemperatureC = temperatureC;
					list.Add("Windows StorageDeviceTemperatureProperty");
				}
			}
		}
		catch (Exception ex4)
		{
			Diag.Log("Storage", "Warn", $"Đọc nhiệt độ ổ #{diskDriveInfo.Index} (StorageDeviceTemperatureProperty) lỗi: " + Diag.Reason(ex4), ex4);
		}
		try
		{
			if (!diskDriveInfo.TemperatureC.HasValue && diskDriveInfo.InterfaceKind != DiskInterfaceKind.NVMe && (diskDriveInfo.InterfaceKind == DiskInterfaceKind.SATA || diskDriveInfo.AtaAttributes.Count > 0))
			{
				(int, int)? tuple = DiskIo.SctStatus(diskDriveInfo.Index);
				if (tuple.HasValue)
				{
					diskDriveInfo.TemperatureC = tuple.Value.Item1;
					list.Add("ATA SCT Status (SMART READ LOG E0h)");
					if (tuple.Value.Item2 > 0)
					{
						diskDriveInfo.AtaAttributes.Add(new SmartAttribute
						{
							Id = "SCT",
							Name = "Nhiệt độ cao nhất từng ghi nhận (SCT Status)",
							Raw = (ulong)tuple.Value.Item2,
							Display = tuple.Value.Item2 + " °C"
						});
					}
				}
			}
		}
		catch (Exception ex5)
		{
			Diag.Log("Storage", "Warn", $"Đọc nhiệt độ SCT ổ #{diskDriveInfo.Index} lỗi: " + Diag.Reason(ex5), ex5);
		}
		try
		{
			if (diskDriveInfo.NvmeAttributes.Count == 0 && diskDriveInfo.AtaAttributes.Count == 0 && TryWmiAtaSmart(ctx, diskDriveInfo, pnp))
			{
				list.Add("ATA SMART (WMI)");
				if (diskDriveInfo.InterfaceKind == DiskInterfaceKind.Other)
				{
					diskDriveInfo.InterfaceKind = DiskInterfaceKind.SATA;
					if ((diskDriveInfo.InterfaceName.Length == 0) | flag)
					{
						diskDriveInfo.InterfaceName = "SATA";
					}
				}
			}
		}
		catch (Exception ex6)
		{
			Diag.Log("Storage", "Warn", $"Đọc ATA SMART (WMI) ổ #{diskDriveInfo.Index} lỗi: " + Diag.Reason(ex6), ex6);
		}
		try
		{
			AddWindowsCounterRows(diskDriveInfo, rc);
		}
		catch (Exception ex7)
		{
			Diag.Silent("DiskInfoService.AddWindowsCounterRows", ex7);
		}
		try
		{
			SanitizeSmart(diskDriveInfo, pnp, list);
		}
		catch (Exception ex8)
		{
			Diag.Log("Storage", "Warn", $"Kiểm tra SMART ổ #{diskDriveInfo.Index} lỗi: " + Diag.Reason(ex8), ex8);
		}
		DetectFormFactor(diskDriveInfo);
		ReportDiskMissing(diskDriveInfo);
		diskDriveInfo.HealthStatus = ((!diskDriveInfo.IsVirtual) ? EvaluateHealth(diskDriveInfo, pd) : DiskHealthStatus.Unknown);
		diskDriveInfo.SmartSource = string.Join("; ", list.Where((string x) => x.Length > 0).Distinct());
		if (diskDriveInfo.IsVirtual)
		{
			return diskDriveInfo;
		}
		if (!diskDriveInfo.HasSmart)
		{
			DiskDriveInfo diskDriveInfo2 = diskDriveInfo;
			string smartUnavailableReason;
			if (Native.IsAdmin())
			{
				if (flag)
				{
					smartUnavailableReason = "driver RAID (Intel RST / VMD) không cho đọc SMART (đã thử NVMe chuẩn, Intel NVMe pass-through, SMART IOCTL, Windows Storage, WMI)";
				}
				else
				{
					smartUnavailableReason = ((diskDriveInfo.InterfaceKind == DiskInterfaceKind.Other) ? "cầu nối USB/RAID/ảo hóa không cho đọc SMART (đã thử SAT-16 và lệnh NVMe ASMedia/Realtek/JMicron)" : "ổ hoặc driver không công bố dữ liệu SMART");
				}
			}
			else
			{
				smartUnavailableReason = "không có quyền Administrator";
			}
			diskDriveInfo2.SmartUnavailableReason = smartUnavailableReason;
		}
		return diskDriveInfo;
	}

	public static List<ExpansionSlotInfo> ReadExpansionSlots()
	{
		List<ExpansionSlotInfo> list = new List<ExpansionSlotInfo>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (WmiObj item in Wmi.Query("Win32_SystemSlot", "root\\cimv2", null, "Storage"))
		{
			string text = item.S("SlotDesignation");
			string text2 = item.S("Tag");
			string input = text + " " + item.S("Name") + " " + item.S("Description");
			string text3;
			if (RxSlotM2.IsMatch(input))
			{
				text3 = "M.2";
			}
			else if (RxSlotNvme.IsMatch(input))
			{
				text3 = "NVMe";
			}
			else if (RxSlotStorage.IsMatch(input))
			{
				text3 = "Storage";
			}
			else
			{
				text3 = (RxSlotPcie.IsMatch(input) ? "PCIe" : "");
			}
			if (text3.Length != 0 && hashSet.Add(text2 + "|" + text))
			{
				list.Add(new ExpansionSlotInfo
				{
					Designation = ((text.Length > 0) ? text : text2),
					Tag = text2,
					Kind = text3,
					Usage = (int)item.L("CurrentUsage")
				});
			}
		}
		return list;
	}

	public static string DescribeFreeStorageSlots(IEnumerable<ExpansionSlotInfo> slots)
	{
		List<string> list = (from x in slots ?? new List<ExpansionSlotInfo>()
			where x.IsAvailable && (x.Kind == "M.2" || x.Kind == "NVMe" || x.Kind == "Storage")
			select x.Designation into x
			where !string.IsNullOrWhiteSpace(x)
			select x).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		return $"Còn trống {list.Count} khe: " + string.Join(", ", list);
	}

	public static string BuildStorageUpgradeUrl(string laptopModel, string serviceTag)
	{
		laptopModel = (Regex.IsMatch(laptopModel ?? "", "(?i)O\\.E\\.M|Default|None|Not\\s*Specified|To be filled|System Product Name|System Serial") ? "" : (laptopModel ?? "").Trim());
		serviceTag = (Regex.IsMatch(serviceTag ?? "", "(?i)O\\.E\\.M|Default|None|Not\\s*Specified|To be filled|System Product Name|System Serial") ? "" : (serviceTag ?? "").Trim());
		if (laptopModel.Length == 0 && serviceTag.Length == 0)
		{
			return null;
		}
		return SpecSearch.Url((laptopModel + " " + serviceTag + " storage ssd m2 slots form factor 2280 2230 pcie gen4 upgrade manual specs").Trim());
	}

	public static string DescribeInterface(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "";
		}
		switch (d.InterfaceKind)
		{
		case DiskInterfaceKind.NVMe:
		{
			List<string> list2 = new List<string> { "NVMe (PCI Express)" };
			if (d.PcieCurrentGen.HasValue && d.PcieCurrentLanes.HasValue)
			{
				string text2 = $"PCIe {d.PcieCurrentGen.Value}.0 x{d.PcieCurrentLanes.Value} (Gen {d.PcieCurrentGen.Value} x{d.PcieCurrentLanes.Value})";
				if (d.PcieMaxGen.HasValue && d.PcieMaxLanes.HasValue && (d.PcieMaxGen != d.PcieCurrentGen || d.PcieMaxLanes != d.PcieCurrentLanes))
				{
					text2 += $", tối đa PCIe {d.PcieMaxGen.Value}.0 x{d.PcieMaxLanes.Value}";
				}
				list2.Add(text2);
			}
			else
			{
				list2.Add(string.IsNullOrEmpty(d.TransferModeText) ? "không đọc được tốc độ / số lane PCIe" : d.TransferModeText);
			}
			list2.Add("giao thức điều khiển: NVM Express" + (string.IsNullOrEmpty(d.InterfaceVersion) ? "" : (" " + d.InterfaceVersion)));
			return string.Join("   |   ", list2);
		}
		case DiskInterfaceKind.SATA:
		{
			List<string> list = new List<string> { string.IsNullOrEmpty(d.InterfaceVersion) ? "SATA" : ("SATA (" + d.InterfaceVersion + ")") };
			string text = BuildSataText(d.SataCurrentGen);
			if (text.Length > 0)
			{
				list.Add(text);
			}
			return string.Join("   |   ", list);
		}
		default:
			if (!string.IsNullOrEmpty(d.BusType))
			{
				return d.BusType;
			}
			return "";
		}
	}

	private static DiskInterfaceKind DetectKind(string bus, string pnp, string model)
	{
		if (string.Equals(bus, "NVMe", StringComparison.OrdinalIgnoreCase))
		{
			return DiskInterfaceKind.NVMe;
		}
		if ((pnp ?? "").IndexOf("NVME", StringComparison.OrdinalIgnoreCase) >= 0 && !string.Equals(bus, "USB", StringComparison.OrdinalIgnoreCase))
		{
			return DiskInterfaceKind.NVMe;
		}
		if (string.Equals(bus, "SATA", StringComparison.OrdinalIgnoreCase) || string.Equals(bus, "ATA", StringComparison.OrdinalIgnoreCase))
		{
			return DiskInterfaceKind.SATA;
		}
		return DiskInterfaceKind.Other;
	}

	private static void ReadNvme(DiskDriveInfo d, string pnp, List<string> src)
	{
		d.InterfaceName = "NVM Express";
		if (DiskIo.TryReadPcieLink(pnp, out var curGen, out var curW, out var maxGen, out var maxW))
		{
			d.PcieCurrentGen = ((curGen > 0) ? new int?(curGen) : ((int?)null));
			d.PcieCurrentLanes = ((curW > 0) ? new int?(curW) : ((int?)null));
			d.PcieMaxGen = ((maxGen > 0) ? new int?(maxGen) : ((int?)null));
			d.PcieMaxLanes = ((maxW > 0) ? new int?(maxW) : ((int?)null));
			d.TransferModeText = BuildPcieText(d);
			if (d.TransferModeText.Length > 0)
			{
				src.Add("PCIe link (CfgMgr32)");
			}
		}
		using SafeFileHandle safeFileHandle = DiskIo.OpenNvme(d.Index);
		if (safeFileHandle == null)
		{
			return;
		}
		byte[] array = DiskIo.NvmeQuery(safeFileHandle, 1u, 1u, 0u, 4096);
		if (array != null && array.Length >= 84)
		{
			string text = AsciiTrim(array, 4, 20);
			string text2 = AsciiTrim(array, 64, 8);
			if (text.Length > 0)
			{
				d.SerialNumber = text;
			}
			if (text2.Length > 0)
			{
				d.Firmware = text2;
			}
			uint num = BitConverter.ToUInt32(array, 80);
			if (num != 0)
			{
				uint num2 = num >> 16;
				uint num3 = (num >> 8) & 0xFF;
				uint num4 = num & 0xFF;
				d.InterfaceVersion = num2 + "." + num3 + ((num4 != 0) ? ("." + num4) : "");
			}
			ApplyIdentifyModel(d, array, viaBridge: false);
			src.Add("NVMe Identify Controller");
		}
		byte[] array2 = DiskIo.NvmeQuery(safeFileHandle, 2u, 2u, 0u, 512);
		if (array2 != null && array2.Length >= 216)
		{
			ParseNvmeHealth(d, array2);
			src.Add("NVMe Health Log (02h)");
		}
	}

	private static bool IsRaidPath(string bus, string pnp)
	{
		if (string.Equals(bus, "RAID", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string text = pnp ?? "";
		if (text.IndexOf("RAID", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("IASTOR", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text.IndexOf("VMD", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	private static void ReadBehindRaid(DiskInfoContext ctx, DiskDriveInfo d, string pnp, bool raid, List<string> src)
	{
		if (IntPtr.Size != 8)
		{
			return;
		}
		bool flag = d.InterfaceKind == DiskInterfaceKind.NVMe && d.NvmeAttributes.Count == 0;
		bool flag2 = d.InterfaceKind == DiskInterfaceKind.SATA && d.AtaAttributes.Count == 0;
		bool flag3 = (d.InterfaceKind == DiskInterfaceKind.Other) & raid;
		if (!flag && !flag2 && !flag3)
		{
			return;
		}
		if ((flag | flag3) && TryIntelRstNvme(d, src))
		{
			if (d.InterfaceKind != DiskInterfaceKind.NVMe)
			{
				d.InterfaceKind = DiskInterfaceKind.NVMe;
				d.InterfaceName = "NVM Express";
			}
			if (string.IsNullOrEmpty(d.TransferModeText) && DiskIo.TryReadPcieLink(pnp, out var curGen, out var curW, out var maxGen, out var maxW))
			{
				d.PcieCurrentGen = ((curGen > 0) ? new int?(curGen) : ((int?)null));
				d.PcieCurrentLanes = ((curW > 0) ? new int?(curW) : ((int?)null));
				d.PcieMaxGen = ((maxGen > 0) ? new int?(maxGen) : ((int?)null));
				d.PcieMaxLanes = ((maxW > 0) ? new int?(maxW) : ((int?)null));
				d.TransferModeText = BuildPcieText(d);
			}
			if (string.IsNullOrEmpty(d.TransferModeText))
			{
				d.TransferModeText = "NVMe sau Intel RST / VMD (link PCIe do driver RAID quản lý)";
			}
		}
		else
		{
			if (!(flag2 | flag3))
			{
				return;
			}
			byte[] array = ((d.InterfaceKind == DiskInterfaceKind.SATA) ? null : DiskIo.SmartIdentify(d.Index));
			byte[] array2 = DiskIo.SmartRead(d.Index, 208);
			if (array2 == null || array2.Length < 362)
			{
				return;
			}
			byte[] th = DiskIo.SmartRead(d.Index, 209);
			if (flag3)
			{
				d.InterfaceKind = DiskInterfaceKind.SATA;
				d.InterfaceName = "SATA";
			}
			if (array != null && array.Length >= 512 && W(array, 0) != 65535)
			{
				string text = AtaString(array, 10, 10);
				string text2 = AtaString(array, 23, 4);
				if (text.Length > 0)
				{
					d.SerialNumber = text;
				}
				if (text2.Length > 0)
				{
					d.Firmware = text2;
				}
				int num = W(array, 76);
				int num2 = W(array, 77);
				if (num != 0 && num != 65535)
				{
					for (int num3 = 3; num3 >= 1; num3--)
					{
						if ((num & (1 << num3)) != 0)
						{
							d.SataMaxGen = num3;
							break;
						}
					}
				}
				int num4 = (num2 >> 1) & 7;
				if (num4 >= 1 && num4 <= 3)
				{
					d.SataCurrentGen = num4;
				}
				if (string.IsNullOrEmpty(d.TransferModeText))
				{
					d.TransferModeText = BuildSataText(d.SataCurrentGen);
				}
				src.Add("ATA IDENTIFY (SMART IOCTL)");
			}
			ParseAtaSmart(d, array2, th, "ATA SMART (SMART IOCTL" + (raid ? " qua RAID" : "") + ")");
			if (d.AtaAttributes.Count > 0)
			{
				src.Add("ATA SMART (IOCTL_SMART_RCV_DRIVE_DATA)");
			}
		}
	}

	private static bool TryIntelRstNvme(DiskDriveInfo d, List<string> src)
	{
		if (!DiskIo.TryScsiAddress(d.Index, out var port, out var path, out var target, out var lun))
		{
			return false;
		}
		byte[] array = DiskIo.IntelNvm(port, path, target, lun, 6, 0u, 1u, 4096);
		bool flag = array != null && array.Length >= 84 && AsciiTrim(array, 4, 20).Length > 0 && IsPrintable(array, 4, 20) && IsPrintable(array, 24, 40);
		byte[] array2 = DiskIo.IntelNvm(port, path, target, lun, 2, uint.MaxValue, 8323074u, 512);
		bool flag2 = array2 != null && array2.Length >= 216 && PlausibleNvmeLog(array2);
		if (!flag && !flag2)
		{
			return false;
		}
		if (flag)
		{
			string text = AsciiTrim(array, 4, 20);
			string text2 = AsciiTrim(array, 64, 8);
			if (text.Length > 0)
			{
				d.SerialNumber = text;
			}
			if (text2.Length > 0)
			{
				d.Firmware = text2;
			}
			uint num = BitConverter.ToUInt32(array, 80);
			if (num != 0)
			{
				uint num2 = num >> 16;
				uint num3 = (num >> 8) & 0xFF;
				uint num4 = num & 0xFF;
				d.InterfaceVersion = num2 + "." + num3 + ((num4 != 0) ? ("." + num4) : "");
			}
			ApplyIdentifyModel(d, array, viaBridge: false);
			src.Add("Intel RST NVMe pass-through (IOCTL_SCSI_MINIPORT) - Identify");
		}
		if (flag2)
		{
			ParseNvmeHealth(d, array2, "Intel RST NVMe pass-through (IOCTL_SCSI_MINIPORT)");
			src.Add("Intel RST NVMe pass-through (IOCTL_SCSI_MINIPORT) - Health Log 02h");
		}
		return flag2 | flag;
	}

	private static bool TryWmiAtaSmart(DiskInfoContext ctx, DiskDriveInfo d, string pnp)
	{
		if (string.IsNullOrEmpty(pnp) || ctx == null)
		{
			return false;
		}
		string text = ctx.AtaData.Keys.FirstOrDefault((string k) => k.StartsWith(pnp, StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			return false;
		}
		byte[] th = (ctx.AtaThresholds.TryGetValue(text, out var value) ? value : null);
		ParseAtaSmart(d, ctx.AtaData[text], th);
		return d.AtaAttributes.Count > 0;
	}

	private static void AddWindowsCounterRows(DiskDriveInfo d, WmiObj rc)
	{
		List<SmartAttribute> rows;
		if (rc != null && d.NvmeAttributes.Count <= 0 && d.AtaAttributes.Count <= 0)
		{
			rows = ((d.InterfaceKind == DiskInterfaceKind.SATA) ? d.AtaAttributes : d.NvmeAttributes);
			if (rc.Has("Temperature") && rc.D("Temperature") > 0.0 && rc.D("Temperature") < 150.0)
			{
				Add("W1", "Nhiệt độ hiện tại (Windows)", N(rc.D("Temperature")) + " °C");
			}
			if (rc.Has("TemperatureMax") && rc.D("TemperatureMax") > 0.0 && rc.D("TemperatureMax") < 150.0)
			{
				Add("W2", "Nhiệt độ cao nhất từng ghi nhận (Windows)", N(rc.D("TemperatureMax")) + " °C");
			}
			if (rc.Has("Wear"))
			{
				Add("W3", "Độ mòn - Wear (Windows)", N(rc.D("Wear")) + " %");
			}
			if (rc.Has("PowerOnHours") && rc.D("PowerOnHours") > 0.0)
			{
				Add("W4", "Thời gian hoạt động - Power On Hours (Windows)", N(rc.D("PowerOnHours")) + " giờ");
			}
			if (rc.Has("StartStopCycleCount"))
			{
				Add("W5", "Số lần bật nguồn - Start/Stop Cycles (Windows)", N(rc.D("StartStopCycleCount")) + " lần");
			}
			if (rc.Has("ReadErrorsTotal"))
			{
				Add("W6", "Lỗi đọc (tổng)", N(rc.D("ReadErrorsTotal")));
			}
			if (rc.Has("ReadErrorsUncorrected"))
			{
				Add("W7", "Lỗi đọc không sửa được", N(rc.D("ReadErrorsUncorrected")));
			}
			if (rc.Has("WriteErrorsTotal"))
			{
				Add("W8", "Lỗi ghi (tổng)", N(rc.D("WriteErrorsTotal")));
			}
			if (rc.Has("WriteErrorsUncorrected"))
			{
				Add("W9", "Lỗi ghi không sửa được", N(rc.D("WriteErrorsUncorrected")));
			}
		}
		void Add(string id, string name, string disp)
		{
			if (!string.IsNullOrEmpty(disp))
			{
				rows.Add(new SmartAttribute
				{
					Id = id,
					Name = name,
					Display = disp,
					Source = "Windows (MSFT_StorageReliabilityCounter)"
				});
			}
		}
		static string N(double v)
		{
			return v.ToString("N0", Inv);
		}
	}

	private static string BuildPcieText(DiskDriveInfo d)
	{
		if (!d.PcieCurrentGen.HasValue || !d.PcieCurrentLanes.HasValue)
		{
			return "";
		}
		string text = $"PCIe {d.PcieCurrentGen.Value}.0 x{d.PcieCurrentLanes.Value}";
		string value = ((d.PcieMaxGen.HasValue && d.PcieMaxLanes.HasValue) ? $"PCIe {d.PcieMaxGen.Value}.0 x{d.PcieMaxLanes.Value}" : text);
		return $"{text} | {value} (Gen {d.PcieCurrentGen.Value})";
	}

	private static ulong U64(byte[] b, int off)
	{
		return BitConverter.ToUInt64(b, off);
	}

	private static ulong C128(byte[] b, int off)
	{
		return U64(b, off);
	}

	private static double? TbFromUnits(ulong lo)
	{
		double num = (double)lo * 512000.0 / 1000000000000.0;
		if (!(num >= 0.0) || !(num < 100000.0))
		{
			return null;
		}
		return num;
	}

	private static double? GbFromUnits(ulong lo)
	{
		double? num = TbFromUnits(lo);
		if (!num.HasValue)
		{
			return null;
		}
		return num.Value * 1000.0;
	}

	private static void ApplyIdentifyModel(DiskDriveInfo d, byte[] idc, bool viaBridge)
	{
		if (idc == null || idc.Length < 64 || !IsPrintable(idc, 24, 40))
		{
			return;
		}
		string text = RxSpaces.Replace(AsciiTrim(idc, 24, 40), " ").Trim();
		if (!string.IsNullOrWhiteSpace(text))
		{
			if (string.IsNullOrEmpty(d.BridgeName))
			{
				d.BridgeName = d.Model ?? "";
			}
			d.Model = text;
			d.DisplayName = (viaBridge ? (text + " (qua " + (string.IsNullOrEmpty(d.BusType) ? "USB" : d.BusType) + ")") : text);
		}
	}

	private static string CriticalWarningText(byte cw)
	{
		if (cw == 0)
		{
			return "None";
		}
		List<string> list = new List<string>();
		if ((cw & 1) != 0)
		{
			list.Add("Available spare below threshold");
		}
		if ((cw & 2) != 0)
		{
			list.Add("Temperature above/below threshold");
		}
		if ((cw & 4) != 0)
		{
			list.Add("NVM subsystem reliability degraded");
		}
		if ((cw & 8) != 0)
		{
			list.Add("Media in read-only mode");
		}
		if ((cw & 0x10) != 0)
		{
			list.Add("Volatile memory backup failed");
		}
		if ((cw & 0x20) != 0)
		{
			list.Add("Persistent memory region unreliable");
		}
		return string.Join(", ", list);
	}

	private static void ParseNvmeHealth(DiskDriveInfo d, byte[] b)
	{
		ParseNvmeHealth(d, b, "NVMe Health Log (02h)");
	}

	private static void ParseNvmeHealth(DiskDriveInfo d, byte[] b, string S)
	{
		byte b2 = b[0];
		int num = BitConverter.ToUInt16(b, 1);
		int num2 = b[3];
		int num3 = b[4];
		int num4 = b[5];
		ulong num5 = C128(b, 32);
		ulong num6 = C128(b, 48);
		ulong num7 = C128(b, 64);
		ulong num8 = C128(b, 80);
		ulong num9 = C128(b, 96);
		ulong num10 = C128(b, 112);
		ulong num11 = C128(b, 128);
		ulong num12 = C128(b, 144);
		ulong num13 = C128(b, 160);
		ulong num14 = C128(b, 176);
		d.CriticalWarning = b2;
		d.AvailableSparePercent = num2;
		d.AvailableSpareThreshold = num3;
		d.PercentageUsed = num4;
		if (num > 0)
		{
			double num15 = num - 273;
			if (num15 > -50.0 && num15 < 200.0)
			{
				d.TemperatureC = num15;
			}
		}
		if (num4 <= 255)
		{
			d.HealthPercent = Math.Max(0, 100 - num4);
			d.HealthSource = S + " (Percentage Used)";
		}
		d.TotalHostReadsGB = GbFromUnits(num5);
		d.TotalHostWritesGB = GbFromUnits(num6);
		double? num16 = TbFromUnits(num5);
		double? num17 = TbFromUnits(num6);
		d.TotalReadsTb = (num16.HasValue ? new double?(Math.Round(num16.Value, 2)) : ((double?)null));
		d.TotalWritesTb = (num17.HasValue ? new double?(Math.Round(num17.Value, 2)) : ((double?)null));
		bool flag = (num10 != 0L || num11 != 0L) && num10 < 10000000000L && num11 < 10000000000L;
		bool flag2 = flag && num12 < 10000000000L;
		if (flag)
		{
			d.PowerOnCount = num10;
			d.PowerOnHours = num11;
		}
		if (flag2)
		{
			d.UnsafeShutdowns = num12;
		}
		d.MediaAndDataIntegrityErrors = num13;
		d.ErrorInfoLogEntries = num14;
		d.NvmeAttributes.Clear();
		d.NvmeAttributes.AddRange(new SmartAttribute[15]
		{
			A("01", "Critical Warning", b2, CriticalWarningText(b2)),
			A("02", "Composite Temperature", (ulong)num, (num > 0) ? ((num - 273).ToString(Inv) + " °C") : ""),
			A("03", "Available Spare", (ulong)num2, num2 + " %"),
			A("04", "Available Spare Threshold", (ulong)num3, num3 + " %"),
			A("05", "Percentage Used", (ulong)num4, num4 + " %"),
			A("06", "Data Units Read", num5, DiskDriveInfo.FormatDataSize(GbFromUnits(num5))),
			A("07", "Tổng dung lượng đã ghi (TBW) - Data Units Written", num6, DiskDriveInfo.FormatDataSize(GbFromUnits(num6))),
			A("08", "Host Read Commands", num7, N(num7)),
			A("09", "Host Write Commands", num8, N(num8)),
			A("0A", "Controller Busy Time", num9, N(num9) + " phút"),
			AV("0B", "Số lần bật nguồn - Power Cycles", num10, N(num10) + " lần", flag),
			AV("0C", "Thời gian hoạt động - Power On Hours", num11, N(num11) + " giờ", flag),
			AV("0D", "Unsafe Shutdowns", num12, N(num12), flag2),
			A("0E", "Media and Data Integrity Errors", num13, N(num13)),
			A("0F", "Number of Error Information Log Entries", num14, N(num14))
		});
		SmartAttribute A(string id, string name, ulong raw, string disp)
		{
			return new SmartAttribute
			{
				Id = id,
				Name = name,
				Raw = raw,
				Display = disp,
				Source = S
			};
		}
		SmartAttribute AV(string id, string name, ulong raw, string disp, bool ok)
		{
			if (!ok)
			{
				return new SmartAttribute
				{
					Id = id,
					Name = name,
					Raw = null,
					Display = "",
					Source = S
				};
			}
			return A(id, name, raw, disp);
		}
		static string N(ulong v)
		{
			return v.ToString("N0", Inv);
		}
	}

	private static void ReadSata(DiskInfoContext ctx, DiskDriveInfo d, string pnp, List<string> src)
	{
		d.InterfaceName = "SATA";
		byte[] array = DiskIo.AtaIdentify(d.Index);
		if (array != null)
		{
			string text = AtaString(array, 10, 10);
			string text2 = AtaString(array, 23, 4);
			if (text.Length > 0)
			{
				d.SerialNumber = text;
			}
			if (text2.Length > 0)
			{
				d.Firmware = text2;
			}
			int num = W(array, 76);
			int num2 = W(array, 77);
			int num3 = W(array, 80);
			if (num != 0 && num != 65535)
			{
				for (int num4 = 3; num4 >= 1; num4--)
				{
					if ((num & (1 << num4)) != 0)
					{
						d.SataMaxGen = num4;
						break;
					}
				}
			}
			int num5 = (num2 >> 1) & 7;
			if (num5 >= 1 && num5 <= 3)
			{
				d.SataCurrentGen = num5;
			}
			if (num3 != 0 && num3 != 65535)
			{
				string[] array2 = new string[4] { "ATA8-ACS", "ACS-2", "ACS-3", "ACS-4" };
				for (int num6 = 11; num6 >= 8; num6--)
				{
					if ((num3 & (1 << num6)) != 0)
					{
						d.InterfaceVersion = array2[num6 - 8];
						break;
					}
				}
			}
			d.TransferModeText = BuildSataText(d.SataCurrentGen);
			src.Add("ATA IDENTIFY");
		}
		string text3 = ((pnp.Length == 0) ? null : ctx.AtaData.Keys.FirstOrDefault((string k) => k.StartsWith(pnp, StringComparison.OrdinalIgnoreCase)));
		if (text3 != null)
		{
			byte[] vs = ctx.AtaData[text3];
			byte[] th = (ctx.AtaThresholds.TryGetValue(text3, out var value) ? value : null);
			ParseAtaSmart(d, vs, th);
			if (d.AtaAttributes.Count > 0)
			{
				src.Add("ATA SMART (WMI)");
			}
		}
	}

	private static string BuildSataText(int? gen)
	{
		return gen switch
		{
			1 => "SATA/150 (SATA I 1.5 Gb/s)", 
			2 => "SATA/300 (SATA II 3.0 Gb/s)", 
			3 => "SATA/600 (SATA III 6.0 Gb/s)", 
			_ => "", 
		};
	}

	private static int W(byte[] b, int word)
	{
		if (b.Length < word * 2 + 2)
		{
			return 0;
		}
		return b[word * 2] | (b[word * 2 + 1] << 8);
	}

	private static string AtaString(byte[] b, int firstWord, int words)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < words; i++)
		{
			int num = (firstWord + i) * 2;
			if (num + 1 >= b.Length)
			{
				break;
			}
			stringBuilder.Append((char)b[num + 1]).Append((char)b[num]);
		}
		return Regex.Replace(stringBuilder.ToString(), "[^\\u0020-\\u007E]", "").Trim();
	}

	private static string AsciiTrim(byte[] b, int off, int len)
	{
		return Encoding.ASCII.GetString(b, off, Math.Min(len, b.Length - off)).Replace('\0', ' ').Trim();
	}

	private static void ParseAtaSmart(DiskDriveInfo d, byte[] vs, byte[] th)
	{
		ParseAtaSmart(d, vs, th, "ATA SMART (WMI)");
	}

	private static void ParseAtaSmart(DiskDriveInfo d, byte[] vs, byte[] th, string source)
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		if (th != null)
		{
			for (int i = 2; i + 12 <= th.Length && i < 362; i += 12)
			{
				if (th[i] != 0)
				{
					dictionary[th[i]] = th[i + 1];
				}
			}
		}
		d.AtaAttributes.Clear();
		for (int j = 2; j + 12 <= vs.Length && j < 362; j += 12)
		{
			int num = vs[j];
			if (num != 0)
			{
				ulong num2 = 0uL;
				for (int num3 = 5; num3 >= 0; num3--)
				{
					num2 = (num2 << 8) | vs[j + 5 + num3];
				}
				string name;
				if (num == 231 && d.MediaType == "HDD")
				{
					name = "Temperature";
				}
				else
				{
					name = (AtaNames.TryGetValue(num, out var value) ? value : "Vendor Specific");
				}
				string display;
				if (num == 9)
				{
					display = (num2 & 0xFFFFFFFFu).ToString("N0", Inv) + " giờ";
				}
				else
				{
					display = ((num == 194 || num == 190 || (num == 231 && d.MediaType == "HDD")) ? ((num2 & 0xFF).ToString(Inv) + " °C") : num2.ToString("N0", Inv));
				}
				d.AtaAttributes.Add(new SmartAttribute
				{
					Id = num.ToString("X2"),
					Name = name,
					Raw = num2,
					Display = display,
					Source = source,
					Current = vs[j + 3],
					Worst = vs[j + 4],
					Threshold = (dictionary.TryGetValue(num, out var value2) ? new int?(value2) : ((int?)null))
				});
			}
		}
		SmartAttribute smartAttribute = Get(9);
		if (smartAttribute != null && Lo(smartAttribute) != 0 && Lo(smartAttribute) < 600000)
		{
			d.PowerOnHours = Lo(smartAttribute);
		}
		SmartAttribute smartAttribute2 = Get(12);
		if (smartAttribute2 != null)
		{
			d.PowerOnCount = Lo(smartAttribute2);
		}
		SmartAttribute smartAttribute3 = Get(194) ?? Get(190) ?? ((d.MediaType == "HDD") ? Get(231) : null);
		if (smartAttribute3 != null)
		{
			ulong num4 = smartAttribute3.Raw.Value & 0xFF;
			if (num4 != 0 && num4 < 120)
			{
				d.TemperatureC = num4;
			}
		}
		if (!(d.MediaType == "SSD"))
		{
			return;
		}
		SmartAttribute smartAttribute4 = Get(174) ?? Get(192);
		if (smartAttribute4 != null)
		{
			d.UnsafeShutdowns = Lo(smartAttribute4);
		}
		int[] array = new int[5] { 231, 233, 173, 202, 169 };
		for (int k = 0; k < array.Length; k++)
		{
			SmartAttribute smartAttribute5 = Get(array[k]);
			if (smartAttribute5 != null && smartAttribute5.Current >= 1 && smartAttribute5.Current <= 100)
			{
				d.HealthPercent = smartAttribute5.Current;
				d.HealthSource = "ATA SMART 0x" + smartAttribute5.Id + " (" + smartAttribute5.Name + ")";
				break;
			}
		}
		SmartAttribute Get(int id)
		{
			return d.AtaAttributes.FirstOrDefault((SmartAttribute a) => a.Id == id.ToString("X2"));
		}
		static ulong Lo(SmartAttribute a)
		{
			return a.Raw.Value & 0xFFFFFFFFu;
		}
	}

	private static string NormName(string s)
	{
		return Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
	}

	private static StorageSmart MatchLhm(DiskInfoContext ctx, string model)
	{
		StorageSmart[] lhm = ctx.Lhm;
		if (lhm == null || lhm.Length == 0)
		{
			return null;
		}
		string m = NormName(model);
		List<StorageSmart> source = lhm.Where((StorageSmart x) => !ctx.LhmUsed.Contains(x)).ToList();
		StorageSmart storageSmart = source.FirstOrDefault((StorageSmart x) => NormName(x.Name) == m) ?? source.FirstOrDefault((StorageSmart x) =>
		{
			string text = NormName(x.Name);
			return text.Length > 3 && m.Length > 3 && (text.Contains(m) || m.Contains(text));
		});
		if (storageSmart == null && ctx.DiskCount == 1 && lhm.Length == 1)
		{
			storageSmart = lhm[0];
		}
		if (storageSmart != null)
		{
			ctx.LhmUsed.Add(storageSmart);
		}
		return storageSmart;
	}

	private static LhmVals ParseLhm(StorageSmart sm)
	{
		LhmVals lhmVals = new LhmVals();
		if (sm == null)
		{
			return lhmVals;
		}
		double num = -1.0;
		double? num2 = null;
		double? num3 = null;
		foreach (StorageSensor sensor in sm.Sensors)
		{
			string text = sensor.Name ?? "";
			string text2 = sensor.Type ?? "";
			switch (text2)
			{
			case "Temperature":
				if (sensor.Value > 0.0 && sensor.Value < 150.0)
				{
					if (!num2.HasValue)
					{
						num2 = sensor.Value;
					}
					if (!num3.HasValue && text.Equals("Temperature", StringComparison.OrdinalIgnoreCase))
					{
						num3 = sensor.Value;
					}
				}
				break;
			case "Data":
			case "SmallData":
			{
				double num4 = ((text2 == "SmallData") ? (sensor.Value / 1024.0) : sensor.Value);
				if (sensor.Value <= 0.0)
				{
					break;
				}
				if (RxWritten.IsMatch(text))
				{
					if (!lhmVals.WrittenGB.HasValue || num4 > lhmVals.WrittenGB.Value)
					{
						lhmVals.WrittenGB = num4;
					}
				}
				else if (RxRead.IsMatch(text) && (!lhmVals.ReadGB.HasValue || num4 > lhmVals.ReadGB.Value))
				{
					lhmVals.ReadGB = num4;
				}
				break;
			}
			case "Factor":
				if (Regex.IsMatch(text, "write amplification", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant) && sensor.Value > 0.0)
				{
					lhmVals.WriteAmp = sensor.Value;
				}
				else if (RxCycles.IsMatch(text) && sensor.Value > 0.0)
				{
					lhmVals.PowerCycles = sensor.Value;
				}
				break;
			case "Level":
				if (RxUsed.IsMatch(text))
				{
					if (sensor.Value >= 0.0 && sensor.Value <= 100.0)
					{
						lhmVals.UsedPct = sensor.Value;
						if (num < 0.0)
						{
							lhmVals.HealthPct = 100.0 - sensor.Value;
							lhmVals.HealthSrc = "LibreHardwareMonitor (" + text + ")";
						}
					}
				}
				else if (RxLife.IsMatch(text))
				{
					if (sensor.Value >= 0.0 && sensor.Value <= 100.0)
					{
						num = sensor.Value;
						lhmVals.HealthPct = sensor.Value;
						lhmVals.HealthSrc = "LibreHardwareMonitor (" + text + ")";
					}
				}
				else if (Regex.IsMatch(text, "available spare threshold", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
				{
					lhmVals.SpareThr = sensor.Value;
				}
				else if (Regex.IsMatch(text, "available spare", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
				{
					lhmVals.SparePct = sensor.Value;
				}
				else if (RxCycles.IsMatch(text) && sensor.Value > 0.0)
				{
					lhmVals.PowerCycles = sensor.Value;
				}
				break;
			}
			if (!(text2 != "Data") || !(text2 != "SmallData") || !(text2 != "Temperature"))
			{
				continue;
			}
			if (RxCycles.IsMatch(text))
			{
				if (sensor.Value > 0.0)
				{
					lhmVals.PowerCycles = sensor.Value;
				}
			}
			else if (RxPowerOn.IsMatch(text) && text2 != "Level")
			{
				double num5 = ((text2 == "TimeSpan") ? (sensor.Value / 3600.0) : sensor.Value);
				if (num5 > 0.0 && num5 < 600000.0)
				{
					lhmVals.PowerOnHours = num5;
				}
			}
			else if (RxUnsafe.IsMatch(text) && sensor.Value >= 0.0)
			{
				lhmVals.Unsafe = sensor.Value;
			}
		}
		lhmVals.TempC = num3 ?? num2;
		return lhmVals;
	}

	private static void MergeLhmAndWindows(DiskInfoContext ctx, DiskDriveInfo d, WmiObj pd, WmiObj rc, List<string> src)
	{
		StorageSmart storageSmart = MatchLhm(ctx, d.Model);
		LhmVals lhmVals = ParseLhm(storageSmart);
		if (lhmVals.HealthPct.HasValue)
		{
			d.HealthPercent = lhmVals.HealthPct;
			d.HealthSource = lhmVals.HealthSrc;
			src.Add("LibreHardwareMonitor");
		}
		if (lhmVals.TempC.HasValue)
		{
			d.TemperatureC = lhmVals.TempC;
			src.Add("LibreHardwareMonitor");
		}
		if (!d.AvailableSparePercent.HasValue && lhmVals.SparePct.HasValue)
		{
			d.AvailableSparePercent = (int)Math.Round(lhmVals.SparePct.Value);
			src.Add("LibreHardwareMonitor");
		}
		if (!d.AvailableSpareThreshold.HasValue && lhmVals.SpareThr.HasValue)
		{
			d.AvailableSpareThreshold = (int)Math.Round(lhmVals.SpareThr.Value);
		}
		if (!d.PercentageUsed.HasValue && lhmVals.UsedPct.HasValue)
		{
			d.PercentageUsed = (int)Math.Round(lhmVals.UsedPct.Value);
		}
		if (!d.TotalHostReadsGB.HasValue && lhmVals.ReadGB.HasValue)
		{
			d.TotalHostReadsGB = lhmVals.ReadGB;
			src.Add("LibreHardwareMonitor");
		}
		if (!d.TotalHostWritesGB.HasValue && lhmVals.WrittenGB.HasValue)
		{
			d.TotalHostWritesGB = lhmVals.WrittenGB;
			src.Add("LibreHardwareMonitor");
		}
		if (!d.PowerOnHours.HasValue && lhmVals.PowerOnHours.HasValue)
		{
			d.PowerOnHours = (ulong)Math.Round(lhmVals.PowerOnHours.Value);
			src.Add("LibreHardwareMonitor");
		}
		if (!d.PowerOnCount.HasValue && lhmVals.PowerCycles.HasValue)
		{
			d.PowerOnCount = (ulong)Math.Round(lhmVals.PowerCycles.Value);
			src.Add("LibreHardwareMonitor");
		}
		if (!d.UnsafeShutdowns.HasValue && lhmVals.Unsafe.HasValue)
		{
			d.UnsafeShutdowns = (ulong)Math.Round(lhmVals.Unsafe.Value);
			src.Add("LibreHardwareMonitor");
		}
		if (lhmVals.WriteAmp.HasValue)
		{
			d.WriteAmplification = lhmVals.WriteAmp;
		}
		if (rc != null)
		{
			double num = (rc.Has("Wear") ? rc.D("Wear") : 0.0);
			if (!d.HealthPercent.HasValue && d.MediaType != "HDD" && num > 0.0 && num <= 100.0)
			{
				d.HealthPercent = Math.Max(0.0, 100.0 - num);
				d.HealthSource = "Windows (MSFT_StorageReliabilityCounter) (Wear)";
				src.Add("Windows (MSFT_StorageReliabilityCounter)");
			}
			if (!d.TemperatureC.HasValue && rc.Has("Temperature") && rc.L("Temperature") > 0 && rc.L("Temperature") < 150)
			{
				d.TemperatureC = rc.L("Temperature");
				src.Add("Windows (MSFT_StorageReliabilityCounter)");
			}
			if (!d.PowerOnHours.HasValue && rc.Has("PowerOnHours") && rc.D("PowerOnHours") > 0.0)
			{
				d.PowerOnHours = (ulong)rc.D("PowerOnHours");
				src.Add("Windows (MSFT_StorageReliabilityCounter)");
			}
			if (!d.PowerOnCount.HasValue && rc.Has("StartStopCycleCount"))
			{
				d.PowerOnCount = (ulong)rc.D("StartStopCycleCount");
				src.Add("Windows (MSFT_StorageReliabilityCounter)");
			}
		}
		if (pd != null)
		{
			if (pd.Has("HealthStatus"))
			{
				long num2 = pd.L("HealthStatus");
				d.WindowsHealth = num2 switch
				{
					2L => "Unhealthy", 
					1L => "Warning", 
					0L => "Healthy", 
					_ => "Unknown", 
				};
			}
			if (pd.Raw("OperationalStatus") is ushort[] array && array.Length != 0)
			{
				Dictionary<int, string> m = new Dictionary<int, string>
				{
					[2] = "OK",
					[3] = "Degraded",
					[5] = "Predictive Failure",
					[6] = "Error",
					[10] = "Stopped",
					[13] = "Lost Communication",
					[53264] = "Transient Error",
					[53261] = "Not Ready"
				};
				d.WindowsOperationalStatus = string.Join(", ", array.Select((ushort x) => (!m.TryGetValue(x, out var value)) ? ("Mã " + x) : value));
			}
		}
		if (d.InterfaceKind == DiskInterfaceKind.NVMe && d.NvmeAttributes.Count == 0 && storageSmart != null)
		{
			Add("02", "Composite Temperature", lhmVals.TempC.HasValue ? (Math.Round(lhmVals.TempC.Value).ToString(Inv) + " °C") : "");
			Add("03", "Available Spare", lhmVals.SparePct.HasValue ? (Math.Round(lhmVals.SparePct.Value) + " %") : "");
			Add("04", "Available Spare Threshold", lhmVals.SpareThr.HasValue ? (Math.Round(lhmVals.SpareThr.Value) + " %") : "");
			Add("05", "Percentage Used", lhmVals.UsedPct.HasValue ? (Math.Round(lhmVals.UsedPct.Value) + " %") : "");
			Add("06", "Data Units Read", DiskDriveInfo.FormatDataSize(lhmVals.ReadGB));
			Add("07", "Tổng dung lượng đã ghi (TBW) - Data Units Written", DiskDriveInfo.FormatDataSize(lhmVals.WrittenGB));
			Add("0B", "Số lần bật nguồn - Power Cycles", lhmVals.PowerCycles.HasValue ? (lhmVals.PowerCycles.Value.ToString("N0", Inv) + " lần") : "");
			Add("0C", "Thời gian hoạt động - Power On Hours", lhmVals.PowerOnHours.HasValue ? (lhmVals.PowerOnHours.Value.ToString("N0", Inv) + " giờ") : "");
			Add("0D", "Unsafe Shutdowns", lhmVals.Unsafe.HasValue ? lhmVals.Unsafe.Value.ToString("N0", Inv) : "");
		}
		void Add(string id, string name, string disp)
		{
			if (!string.IsNullOrEmpty(disp))
			{
				d.NvmeAttributes.Add(new SmartAttribute
				{
					Id = id,
					Name = name,
					Display = disp,
					Source = "LibreHardwareMonitor"
				});
			}
		}
	}

	private static void ReportDiskMissing(DiskDriveInfo d)
	{
		try
		{
			if (d == null || d.FormFactorBasis != FormFactorBasis.Unknown)
			{
				return;
			}
			string text = (d.Model ?? "").Trim();
			if (GuessDb.NormKey(text).Length >= 4 && GuessDb.Find("disk", text) == null)
			{
				string text2 = ((d.CapacityBytes > 0) ? (((long)Math.Round((double)d.CapacityBytes / 1000000000.0)).ToString(CultureInfo.InvariantCulture) + "GB") : "");
				string hint = string.Join("|", from x in new string[4] { d.MediaType, d.BusType, d.InterfaceName, text2 }
					where !string.IsNullOrWhiteSpace(x)
					select x.Trim());
				AppTelemetryService.ReportMissing("disk", text, hint);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskInfoService.ReportDiskMissing", ex);
		}
	}

	private static void DetectFormFactor(DiskDriveInfo d)
	{
		string input = d.Model ?? "";
		Match match = RxM2Size.Match(input);
		if (match.Success)
		{
			d.FormFactor = "M.2 " + match.Value;
			d.FormFactorBasis = FormFactorBasis.Explicit;
		}
		else if (Regex.IsMatch(input, "\\bmSATA\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
		{
			d.FormFactor = "mSATA";
			d.FormFactorBasis = FormFactorBasis.Explicit;
		}
		else if (RxInch25.IsMatch(input))
		{
			d.FormFactor = "2.5-inch";
			d.FormFactorBasis = FormFactorBasis.Explicit;
		}
		else if (Regex.IsMatch(input, "\\bM\\.2\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
		{
			d.FormFactor = "M.2 (tên model không ghi chiều dài)";
			d.FormFactorBasis = FormFactorBasis.Explicit;
		}
		else if ((d.BusType ?? "").IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0 || (d.TransferModeText ?? "").IndexOf("qua USB", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			d.FormFactor = "Thiết bị lưu trữ USB gắn ngoài (không phải ổ lắp trong máy)";
			d.FormFactorBasis = FormFactorBasis.Explicit;
		}
		else
		{
			d.FormFactor = "";
			d.FormFactorBasis = FormFactorBasis.Unknown;
		}
	}

	private static DiskHealthStatus EvaluateHealth(DiskDriveInfo d, WmiObj pd)
	{
		DiskHealthStatus st = DiskHealthStatus.Unknown;
		if (d.HealthPercent.HasValue)
		{
			Raise((d.HealthPercent.Value <= 10.0) ? DiskHealthStatus.Bad : ((!(d.HealthPercent.Value <= 30.0)) ? DiskHealthStatus.Good : DiskHealthStatus.Caution));
		}
		if (d.CriticalWarning.HasValue)
		{
			Raise((d.CriticalWarning.Value == 0) ? DiskHealthStatus.Good : DiskHealthStatus.Bad);
		}
		if (d.AvailableSparePercent.HasValue && d.AvailableSpareThreshold.HasValue)
		{
			Raise((d.AvailableSparePercent.Value >= d.AvailableSpareThreshold.Value) ? DiskHealthStatus.Good : DiskHealthStatus.Bad);
		}
		if (pd != null && pd.Has("HealthStatus"))
		{
			switch (pd.L("HealthStatus"))
			{
			case 0L:
				Raise(DiskHealthStatus.Good);
				break;
			case 1L:
				Raise(DiskHealthStatus.Caution);
				break;
			case 2L:
				Raise(DiskHealthStatus.Bad);
				break;
			}
		}
		foreach (SmartAttribute ataAttribute in d.AtaAttributes)
		{
			Raise(DiskHealthStatus.Good);
			if (ataAttribute.Threshold > 0 && ataAttribute.Current > 0 && ataAttribute.Current <= ataAttribute.Threshold)
			{
				Raise(DiskHealthStatus.Bad);
			}
			if ((ataAttribute.Id == "05" || ataAttribute.Id == "C5" || ataAttribute.Id == "C6") && ataAttribute.Raw.HasValue && (ataAttribute.Raw.Value & 0xFFFFFFFFu) != 0)
			{
				Raise(DiskHealthStatus.Caution);
			}
		}
		return st;
		void Raise(DiskHealthStatus s)
		{
			if (s > st)
			{
				st = s;
			}
		}
	}

	private static bool LooksUsbBridge(string bus, string pnp, string model)
	{
		if (string.Equals(bus, "USB", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (string.Equals(bus, "SCSI", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return RxUsbBridge.IsMatch(pnp + " " + model);
	}

	private static void ReadUsbBridge(DiskDriveInfo d, string pnp, List<string> src)
	{
		if (IntPtr.Size != 8)
		{
			return;
		}
		if (string.IsNullOrEmpty(d.BridgeName))
		{
			d.BridgeName = d.Model ?? "";
		}
		using SafeFileHandle safeFileHandle = DiskIo.OpenRw(d.Index);
		if (safeFileHandle == null)
		{
			d.SmartUnavailableReason = "không mở được ổ (cần quyền Administrator)";
			return;
		}
		string text = (d.Model + " " + pnp).ToUpperInvariant();
		bool flag = !text.Contains("NVME") && !text.Contains("ASM2") && !text.Contains("RTL9") && !text.Contains("JMS5");
		if (flag && TryUsbSat(safeFileHandle, d, src))
		{
			return;
		}
		List<UsbNvmeBridge> list = new List<UsbNvmeBridge>();
		if (text.Contains("RTL") || text.Contains("REALTEK"))
		{
			list.Add(UsbNvmeBridge.Realtek);
		}
		if (text.Contains("JMS") || text.Contains("JMICRON"))
		{
			list.Add(UsbNvmeBridge.JMicron);
		}
		UsbNvmeBridge[] array = new UsbNvmeBridge[3]
		{
			UsbNvmeBridge.AsMedia,
			UsbNvmeBridge.Realtek,
			UsbNvmeBridge.JMicron
		};
		foreach (UsbNvmeBridge item in array)
		{
			if (!list.Contains(item))
			{
				list.Add(item);
			}
		}
		if (text.Contains("ASM") && list[0] != UsbNvmeBridge.AsMedia)
		{
			list.Remove(UsbNvmeBridge.AsMedia);
			list.Insert(0, UsbNvmeBridge.AsMedia);
		}
		foreach (UsbNvmeBridge item2 in list)
		{
			if (TryUsbNvme(safeFileHandle, d, item2, src, text))
			{
				return;
			}
		}
		if (!flag)
		{
			TryUsbSat(safeFileHandle, d, src);
		}
	}

	private static bool AtaSmartPlausible(DiskDriveInfo d, out string why)
	{
		why = "";
		List<SmartAttribute> list = d.AtaAttributes.Where((SmartAttribute a) => a.Id != "SCT").ToList();
		if (list.Count == 0)
		{
			return true;
		}
		int num = Enumerable.Count(list, (SmartAttribute a) => int.TryParse(a.Id, NumberStyles.HexNumber, Inv, out var result) && AtaNames.ContainsKey(result));
		if (num < 3)
		{
			why = "bảng S.M.A.R.T chỉ có " + num + " thuộc tính chuẩn";
			return false;
		}
		SmartAttribute smartAttribute = list.FirstOrDefault((SmartAttribute a) => a.Id == "09");
		SmartAttribute smartAttribute2 = list.FirstOrDefault((SmartAttribute a) => a.Id == "0C");
		ulong num2 = ((smartAttribute != null && smartAttribute.Raw.HasValue) ? (smartAttribute.Raw.Value & 0xFFFFFFFFu) : 0);
		ulong num3 = ((smartAttribute2 != null && smartAttribute2.Raw.HasValue) ? (smartAttribute2.Raw.Value & 0xFFFFFFFFu) : 0);
		if (num2 == 0L && num3 == 0L)
		{
			why = "không có số giờ hoạt động và số lần bật (ổ đang chạy thì không thể bằng 0)";
			return false;
		}
		if (num2 > 600000 || num3 > 10000000)
		{
			why = "số giờ hoạt động / số lần bật vượt giới hạn vật lý";
			return false;
		}
		if (list.All((SmartAttribute a) => a.Current.GetValueOrDefault() == 0))
		{
			why = "mọi giá trị chuẩn hóa đều bằng 0";
			return false;
		}
		return true;
	}

	private static void SanitizeSmart(DiskDriveInfo d, string pnp, List<string> src)
	{
		if (DiskDriveInfo.LooksVirtual(d.Model, d.BusType, pnp) || DiskDriveInfo.LooksVirtual(d.DisplayName, null, null))
		{
			d.IsVirtual = true;
			d.HealthPercent = null;
			d.HealthSource = "";
			d.TemperatureC = null;
			d.HealthStatus = DiskHealthStatus.Unknown;
			d.AtaAttributes.Clear();
			d.NvmeAttributes.Clear();
			d.PowerOnHours = null;
			d.PowerOnCount = null;
			d.UnsafeShutdowns = null;
			d.TotalHostReadsGB = null;
			d.TotalHostWritesGB = null;
			d.TotalReadsTb = null;
			d.TotalWritesTb = null;
			d.CriticalWarning = null;
			d.AvailableSparePercent = null;
			d.AvailableSpareThreshold = null;
			d.PercentageUsed = null;
			d.MediaAndDataIntegrityErrors = null;
			d.ErrorInfoLogEntries = null;
			src.Clear();
			d.SmartSource = "";
			d.SmartUnavailableReason = "ổ ảo (máy ảo / VHDX) - không có cảm biến S.M.A.R.T thật, sức khỏe và nhiệt độ không đo được";
			Diag.Log("Storage", "Info", $"Ổ #{d.Index} '{d.Model}': ổ ảo - bỏ số liệu S.M.A.R.T / nhiệt độ do phần mềm ảo hóa tạo.");
			return;
		}
		bool flag = (d.BusType ?? "").IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0 || (pnp ?? "").StartsWith("USBSTOR", StringComparison.OrdinalIgnoreCase) || (d.TransferModeText ?? "").IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0;
		if (d.AtaAttributes.Count > 0 && d.NvmeAttributes.Count == 0 && !AtaSmartPlausible(d, out var why))
		{
			bool flag2 = d.AtaAttributes.Any((SmartAttribute a) => a.Id == "C2" || a.Id == "BE" || a.Id == "E7" || a.Id == "SCT");
			d.AtaAttributes.Clear();
			d.PowerOnHours = null;
			d.PowerOnCount = null;
			d.UnsafeShutdowns = null;
			if ((d.HealthSource ?? "").StartsWith("ATA SMART", StringComparison.Ordinal))
			{
				d.HealthPercent = null;
				d.HealthSource = "";
			}
			if (flag2)
			{
				d.TemperatureC = null;
			}
			src.RemoveAll((string x) => x.StartsWith("ATA SMART", StringComparison.Ordinal) || x.StartsWith("ATA SCT", StringComparison.Ordinal));
			d.SmartUnavailableReason = (flag ? "thiết bị USB (USB flash / cầu nối USB) " : "ổ ") + "trả bảng S.M.A.R.T không hợp lệ (" + why + ") - không hiển thị để tránh số liệu sai";
			Diag.Log("Storage", "Info", $"Ổ #{d.Index} '{d.Model}': bỏ bảng SMART không hợp lệ ({why}).");
		}
		if (d.TemperatureC.HasValue && (d.TemperatureC.Value < 10.0 || d.TemperatureC.Value > 95.0))
		{
			Diag.Log("Storage", "Info", $"Ổ #{d.Index} '{d.Model}': bỏ nhiệt độ vô lý {d.TemperatureC.Value:0} °C.");
			d.TemperatureC = null;
		}
		if (d.HealthPercent.HasValue && (d.HealthPercent.Value < 0.0 || d.HealthPercent.Value > 100.0))
		{
			d.HealthPercent = null;
			d.HealthSource = "";
		}
	}

	private static bool TryUsbSat(SafeFileHandle h, DiskDriveInfo d, List<string> src)
	{
		byte[] array = DiskIo.SatRead(h, 0, 1, 0, 0, 0, 236);
		if (array == null || array.Length < 512 || W(array, 0) == 65535)
		{
			return false;
		}
		if (AtaString(array, 27, 20).Length == 0 && AtaString(array, 10, 10).Length == 0)
		{
			return false;
		}
		d.InterfaceKind = DiskInterfaceKind.SATA;
		d.InterfaceName = "SATA";
		string text = AtaString(array, 10, 10);
		string text2 = AtaString(array, 23, 4);
		if (text.Length > 0)
		{
			d.SerialNumber = text;
		}
		if (text2.Length > 0)
		{
			d.Firmware = text2;
		}
		int num = W(array, 76);
		int num2 = W(array, 77);
		int num3 = W(array, 80);
		if (num != 0 && num != 65535)
		{
			for (int num4 = 3; num4 >= 1; num4--)
			{
				if ((num & (1 << num4)) != 0)
				{
					d.SataMaxGen = num4;
					break;
				}
			}
		}
		int num5 = (num2 >> 1) & 7;
		if (num5 >= 1 && num5 <= 3)
		{
			d.SataCurrentGen = num5;
		}
		if (num3 != 0 && num3 != 65535)
		{
			string[] array2 = new string[4] { "ATA8-ACS", "ACS-2", "ACS-3", "ACS-4" };
			for (int num6 = 11; num6 >= 8; num6--)
			{
				if ((num3 & (1 << num6)) != 0)
				{
					d.InterfaceVersion = array2[num6 - 8];
					break;
				}
			}
		}
		string text3 = BuildSataText(d.SataCurrentGen);
		d.TransferModeText = ((text3.Length > 0) ? (text3 + " qua USB (SAT-16)") : "SATA qua USB (SAT-16)");
		src.Add("ATA IDENTIFY (SAT-16/USB)");
		byte[] array3 = DiskIo.SatRead(h, 208, 1, 0, 79, 194, 176);
		byte[] th = DiskIo.SatRead(h, 209, 1, 0, 79, 194, 176);
		if (array3 != null && array3.Length >= 362)
		{
			ParseAtaSmart(d, array3, th);
			if (d.AtaAttributes.Count > 0)
			{
				src.Add("ATA SMART (SAT-16/USB)");
			}
		}
		return true;
	}

	private static bool TryUsbNvme(SafeFileHandle h, DiskDriveInfo d, UsbNvmeBridge br, List<string> src, string hint)
	{
		string text = br switch
		{
			UsbNvmeBridge.Realtek => "Realtek (0xE4)", 
			UsbNvmeBridge.AsMedia => "ASMedia (0xE6)", 
			_ => "JMicron (0xA1)", 
		};
		byte[] array = DiskIo.UsbNvme(h, br, 6, 1, 4096);
		bool flag = array != null && array.Length >= 84 && AsciiTrim(array, 4, 20).Length > 0 && IsPrintable(array, 4, 20);
		byte[] array2 = DiskIo.UsbNvme(h, br, 2, 2, 512);
		bool flag2 = array2 != null && array2.Length >= 216 && PlausibleNvmeLog(array2);
		if (!flag && !flag2)
		{
			return false;
		}
		d.InterfaceKind = DiskInterfaceKind.NVMe;
		d.InterfaceName = "NVM Express";
		if (flag)
		{
			string text2 = AsciiTrim(array, 4, 20);
			string text3 = AsciiTrim(array, 64, 8);
			if (text2.Length > 0)
			{
				d.SerialNumber = text2;
			}
			if (text3.Length > 0)
			{
				d.Firmware = text3;
			}
			uint num = BitConverter.ToUInt32(array, 80);
			if (num != 0)
			{
				uint num2 = num >> 16;
				uint num3 = (num >> 8) & 0xFF;
				uint num4 = num & 0xFF;
				d.InterfaceVersion = num2 + "." + num3 + ((num4 != 0) ? ("." + num4) : "");
			}
			ApplyIdentifyModel(d, array, viaBridge: true);
			src.Add("NVMe Identify Controller (USB " + text + ")");
		}
		if (flag2)
		{
			ParseNvmeHealth(d, array2);
			src.Add("NVMe Health Log 02h (USB " + text + ")");
		}
		if (br == UsbNvmeBridge.AsMedia && RxAsm246.IsMatch(hint + " " + (d.BridgeName ?? "").ToUpperInvariant()))
		{
			d.TransferModeText = "PCIe 4.0 x4 qua USB4 / Thunderbolt (Cầu nối ASMedia ASM246X)";
		}
		else
		{
			d.TransferModeText = "NVMe qua cầu nối USB " + text + " (link PCIe phía sau bridge không đọc được)";
		}
		return true;
	}

	private static bool IsPrintable(byte[] b, int off, int len)
	{
		for (int i = off; i < off + len && i < b.Length; i++)
		{
			if (b[i] != 0 && (b[i] < 32 || b[i] > 126))
			{
				return false;
			}
		}
		return true;
	}

	private static bool PlausibleNvmeLog(byte[] b)
	{
		int num = BitConverter.ToUInt16(b, 1);
		bool flag = true;
		for (int i = 1; (i < 64) & flag; i++)
		{
			if (b[i] != b[0])
			{
				flag = false;
			}
		}
		if (flag)
		{
			return false;
		}
		if (num == 0 || (num >= 250 && num <= 450))
		{
			return b[5] != byte.MaxValue;
		}
		return false;
	}
}
