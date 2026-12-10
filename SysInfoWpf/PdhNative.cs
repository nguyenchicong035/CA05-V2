using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SysInfoWpf;

internal static class PdhNative
{
	public const uint ERROR_SUCCESS = 0u;

	public const uint PDH_MORE_DATA = 2147485650u;

	public const uint PDH_NO_DATA = 2147485653u;

	public const uint PDH_CALC_NEGATIVE_DENOMINATOR = 2147485654u;

	public const uint PDH_CSTATUS_VALID_DATA = 0u;

	public const uint PDH_CSTATUS_NEW_DATA = 1u;

	public const uint PDH_FMT_DOUBLE = 512u;

	public const uint PDH_FMT_LARGE = 1024u;

	public const uint PDH_FMT_NOCAP100 = 32768u;

	private const int ItemStride = 24;

	private const int OffsetStatus = 8;

	private const int OffsetValue = 16;

	[DllImport("pdh.dll", CharSet = CharSet.Unicode)]
	public static extern uint PdhOpenQueryW(string dataSource, nint userData, out nint query);

	[DllImport("pdh.dll", CharSet = CharSet.Unicode)]
	public static extern uint PdhAddEnglishCounterW(nint query, string fullCounterPath, nint userData, out nint counter);

	[DllImport("pdh.dll")]
	public static extern uint PdhCollectQueryData(nint query);

	[DllImport("pdh.dll")]
	public static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, ref uint itemCount, nint itemBuffer);

	[DllImport("pdh.dll")]
	public static extern uint PdhCloseQuery(nint query);

	public static List<PdhItem> ReadCounterArray(nint counter, uint format, out uint pdhStatus)
	{
		uint bufferSize = 0u;
		uint itemCount = 0u;
		nint num = IntPtr.Zero;
		try
		{
			pdhStatus = PdhGetFormattedCounterArrayW(counter, format, ref bufferSize, ref itemCount, IntPtr.Zero);
			int num2 = 0;
			while (pdhStatus == 2147485650u && num2 < 6)
			{
				if (num != IntPtr.Zero)
				{
					Marshal.FreeHGlobal(num);
					num = IntPtr.Zero;
				}
				uint num3 = bufferSize + bufferSize / 4 + 256;
				num = Marshal.AllocHGlobal((int)num3);
				bufferSize = num3;
				itemCount = 0u;
				pdhStatus = PdhGetFormattedCounterArrayW(counter, format, ref bufferSize, ref itemCount, num);
				num2++;
			}
			if (pdhStatus != 0 || num == IntPtr.Zero || itemCount == 0)
			{
				return null;
			}
			List<PdhItem> list = new List<PdhItem>((int)itemCount);
			for (int i = 0; i < itemCount; i++)
			{
				nint ptr = IntPtr.Add(num, i * 24);
				nint num4 = Marshal.ReadIntPtr(ptr);
				string text = ((num4 == IntPtr.Zero) ? string.Empty : Marshal.PtrToStringUni(num4));
				uint status = (uint)Marshal.ReadInt32(ptr, 8);
				long num5 = Marshal.ReadInt64(ptr, 16);
				list.Add(new PdhItem
				{
					Name = (text ?? string.Empty),
					Status = status,
					Large = num5,
					Double = BitConverter.Int64BitsToDouble(num5)
				});
			}
			return list;
		}
		catch
		{
			pdhStatus = uint.MaxValue;
			return null;
		}
		finally
		{
			if (num != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(num);
			}
		}
	}
}
