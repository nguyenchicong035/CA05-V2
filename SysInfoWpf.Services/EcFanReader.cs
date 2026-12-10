using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

public static class EcFanReader
{
	private const uint DeviceType = 2712797184u;

	private const uint IoctlLoadBinary = 2712805508u;

	private const uint IoctlExecute = 2712805636u;

	private const string ModuleResource = "LibreHardwareMonitor.Resources.PawnIo.LpcACPIEC.bin";

	private const byte EcData = 98;

	private const byte EcCmd = 102;

	private const byte EcRead = 128;

	private const byte ObfBit = 1;

	private const byte IbfBit = 2;

	private static readonly object Gate = new object();

	private static bool _planDone;

	private static bool _gone;

	private static EcFanLogic.Plan _plan;

	private static SafeFileHandle _h;

	public static string SourceLabel => L("EC (PawnIO) - chưa kiểm trên máy thật", "EC (PawnIO) - not verified on real hardware");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sec, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int ret, nint ov);

	public static List<SensorReading> Read()
	{
		List<SensorReading> list = new List<SensorReading>();
		lock (Gate)
		{
			try
			{
				if (_gone)
				{
					return list;
				}
				if (!_planDone)
				{
					_planDone = true;
					WmiObj wmiObj = Wmi.First("Win32_ComputerSystem", "root\\cimv2", null, "Fan", "Manufacturer,Model,SystemFamily");
					_plan = EcFanLogic.PlanFor(wmiObj?.S("Manufacturer"), wmiObj?.S("Model"), wmiObj?.S("SystemFamily"));
					if (_plan == null)
					{
						_gone = true;
						return list;
					}
					if (!Native.IsPawnIoInstalled())
					{
						_gone = true;
						return list;
					}
				}
				if (_plan == null)
				{
					return list;
				}
				if (_h == null && !Open())
				{
					_gone = true;
					return list;
				}
				using Mutex mutex = new Mutex(initiallyOwned: false, "Global\\Access_EC");
				bool flag;
				try
				{
					flag = mutex.WaitOne(200);
				}
				catch (AbandonedMutexException)
				{
					flag = true;
				}
				if (!flag)
				{
					return list;
				}
				try
				{
					int num = 0;
					foreach (EcFanLogic.FanReg fan in _plan.Fans)
					{
						num++;
						if (!TryReadEc(fan.Lo, out var value))
						{
							continue;
						}
						byte? hi = null;
						if (fan.Hi.HasValue)
						{
							if (!TryReadEc(fan.Hi.Value, out var value2))
							{
								continue;
							}
							hi = value2;
						}
						double? num2 = EcFanLogic.Decode(fan, value, hi);
						if (num2.HasValue)
						{
							list.Add(new SensorReading
							{
								Kind = SensorKind.Fan,
								Hardware = SourceLabel,
								HardwareType = "Fan",
								Name = fan.Name,
								Value = num2.Value,
								Key = "F|ec|" + _plan.Family + "|" + num
							});
						}
					}
				}
				finally
				{
					mutex.ReleaseMutex();
				}
			}
			catch (Exception ex2)
			{
				_gone = true;
				Diag.Silent("EcFanReader.Read", ex2);
			}
		}
		return list;
	}

	private static bool Open()
	{
		try
		{
			SafeFileHandle safeFileHandle = CreateFile("\\\\?\\GLOBALROOT\\Device\\PawnIO", 3221225472u, 3u, IntPtr.Zero, 3u, 128u, IntPtr.Zero);
			if (safeFileHandle == null || safeFileHandle.IsInvalid)
			{
				return false;
			}
			byte[] array;
			using (Stream stream = typeof(Computer).Assembly.GetManifestResourceStream("LibreHardwareMonitor.Resources.PawnIo.LpcACPIEC.bin"))
			{
				if (stream == null)
				{
					safeFileHandle.Dispose();
					return false;
				}
				using MemoryStream memoryStream = new MemoryStream();
				stream.CopyTo(memoryStream);
				array = memoryStream.ToArray();
			}
			if (!DeviceIoControl(safeFileHandle, 2712805508u, array, array.Length, null, 0, out var _, IntPtr.Zero))
			{
				safeFileHandle.Dispose();
				return false;
			}
			_h = safeFileHandle;
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("EcFanReader.Open", ex);
			return false;
		}
	}

	private static long[] Execute(string name, long[] args, int outCount)
	{
		byte[] array = new byte[32 + args.Length * 8];
		byte[] bytes = Encoding.ASCII.GetBytes(name);
		Array.Copy(bytes, array, Math.Min(31, bytes.Length));
		for (int i = 0; i < args.Length; i++)
		{
			BitConverter.GetBytes(args[i]).CopyTo(array, 32 + i * 8);
		}
		byte[] array2 = new byte[Math.Max(8, outCount * 8)];
		if (!DeviceIoControl(_h, 2712805636u, array, array.Length, array2, outCount * 8, out var ret, IntPtr.Zero))
		{
			return null;
		}
		long[] array3 = new long[ret / 8];
		for (int j = 0; j < array3.Length; j++)
		{
			array3[j] = BitConverter.ToInt64(array2, j * 8);
		}
		return array3;
	}

	private static bool InB(byte port, out byte v)
	{
		v = 0;
		long[] array = Execute("ioctl_pio_read", new long[1] { port }, 1);
		if (array == null || array.Length < 1)
		{
			return false;
		}
		v = (byte)array[0];
		return true;
	}

	private static bool OutB(byte port, byte value)
	{
		return Execute("ioctl_pio_write", new long[2] { port, value }, 0) != null;
	}

	private static bool WaitStatus(byte mask, bool set)
	{
		for (int i = 0; i < 2000; i++)
		{
			if (!InB(102, out var v))
			{
				return false;
			}
			if ((v & mask) != 0 == set)
			{
				return true;
			}
			if (i > 50)
			{
				Thread.SpinWait(200);
			}
		}
		return false;
	}

	private static bool TryReadEc(byte register, out byte value)
	{
		value = 0;
		if (!WaitStatus(2, set: false))
		{
			return false;
		}
		if (!OutB(102, 128))
		{
			return false;
		}
		if (!WaitStatus(2, set: false))
		{
			return false;
		}
		if (!OutB(98, register))
		{
			return false;
		}
		if (!WaitStatus(1, set: true))
		{
			return false;
		}
		return InB(98, out value);
	}
}
