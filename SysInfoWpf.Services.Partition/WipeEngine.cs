using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace SysInfoWpf.Services.Partition;

public static class WipeEngine
{
	public const int Chunk = 4194304;

	public static int[] Passes(WipeMethod m)
	{
		return m switch
		{
			WipeMethod.Zero => new int[1], 
			WipeMethod.One => new int[1] { 255 }, 
			WipeMethod.ZeroOne => new int[2] { 0, 255 }, 
			WipeMethod.Dod3 => new int[3] { 0, 255, -1 }, 
			_ => new int[7] { 0, 255, -1, 0, 255, -1, -1 }, 
		};
	}

	public static string Name(WipeMethod m)
	{
		return m switch
		{
			WipeMethod.Zero => "Ghi số 0 lên mọi sector (nhanh)", 
			WipeMethod.One => "Ghi số 1 lên mọi sector (nhanh)", 
			WipeMethod.ZeroOne => "Ghi 0 rồi ghi 1 (chậm)", 
			WipeMethod.Dod3 => "DoD 5220.22-M - 3 lượt (rất chậm)", 
			_ => "DoD 5220.28-STD - 7 lượt (rất chậm)", 
		};
	}

	public static void Run(IBlockDevice dev, long offset, long length, WipeMethod m, Action<double> progress, CancellationToken ct)
	{
		if (length <= 0)
		{
			return;
		}
		if (offset < 0 || offset + length > dev.Length)
		{
			throw new InvalidOperationException("Vùng xóa vượt ngoài ổ.");
		}
		int[] array = Passes(m);
		byte[] array2 = new byte[4194304];
		byte[] array3 = new byte[4194304];
		long num = length * array.Length;
		long num2 = 0L;
		using RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create();
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i] >= 0)
			{
				for (int j = 0; j < array2.Length; j++)
				{
					array2[j] = (byte)array[i];
				}
			}
			for (long num3 = 0L; num3 < length; num3 += 4194304)
			{
				ct.ThrowIfCancellationRequested();
				int num4 = (int)Math.Min(4194304L, length - num3);
				if (array[i] < 0)
				{
					randomNumberGenerator.GetBytes(array2, 0, num4);
				}
				dev.Write(offset + num3, array2, num4);
				dev.Flush();
				dev.Read(offset + num3, array3, num4);
				for (int k = 0; k < num4; k++)
				{
					if (array3[k] != array2[k])
					{
						throw new IOException("Đọc lại không khớp khi xóa sạch tại byte " + (offset + num3 + k) + " - ổ có lỗi ghi.");
					}
				}
				num2 += num4;
				progress?.Invoke((double)num2 / (double)num);
			}
		}
	}
}
