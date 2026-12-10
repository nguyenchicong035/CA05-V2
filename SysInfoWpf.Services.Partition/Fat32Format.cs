using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class Fat32Format
{
	public sealed class Plan
	{
		public int BytesPerSector;

		public int SectorsPerCluster;

		public int ReservedSectors;

		public uint TotalSectors;

		public uint FatSectors;

		public uint Clusters;

		public long ClusterBytes => (long)BytesPerSector * (long)SectorsPerCluster;

		public long DataStartSector => ReservedSectors + 2L * (long)FatSectors;

		public string Summary => "FAT32 · cluster " + ClusterBytes / 1024 + " KB · " + Clusters.ToString("N0", CultureInfo.InvariantCulture) + " cluster · FAT " + PartFmt.Size(FatSectors * BytesPerSector);
	}

	public const uint MinClusters = 65525u;

	public const uint MaxClusters = 268435445u;

	public static int DefaultClusterBytes(long size)
	{
		if (size <= 272629760)
		{
			return 512;
		}
		if (size <= 8589934592L)
		{
			return 4096;
		}
		if (size <= 17179869184L)
		{
			return 8192;
		}
		if (size <= 34359738368L)
		{
			return 16384;
		}
		return 32768;
	}

	public static Plan Compute(long partSize, int bytesPerSector, int clusterBytes = 0)
	{
		if (bytesPerSector != 512 && bytesPerSector != 1024 && bytesPerSector != 2048 && bytesPerSector != 4096)
		{
			throw new ArgumentException("Cỡ sector không hỗ trợ: " + bytesPerSector);
		}
		long num = partSize / bytesPerSector;
		if (num > uint.MaxValue)
		{
			throw new InvalidOperationException("Phân vùng quá lớn cho FAT32 (tối đa " + PartFmt.Size(uint.MaxValue * bytesPerSector) + " với sector " + bytesPerSector + " byte).");
		}
		int val = ((clusterBytes > 0) ? clusterBytes : DefaultClusterBytes(partSize));
		val = Math.Max(val, bytesPerSector);
		if (val > 65536 || (val & (val - 1)) != 0)
		{
			throw new ArgumentException("Cỡ cluster không hợp lệ: " + val);
		}
		int num2 = val / bytesPerSector;
		Plan plan;
		while (true)
		{
			plan = Try((uint)num, bytesPerSector, num2);
			if (plan.Clusters > 268435445)
			{
				if (clusterBytes > 0 || num2 * bytesPerSector >= 65536)
				{
					throw new InvalidOperationException("Phân vùng quá lớn cho cỡ cluster này.");
				}
				num2 *= 2;
				continue;
			}
			if (plan.Clusters >= 65525)
			{
				break;
			}
			if (clusterBytes > 0 || num2 == 1)
			{
				throw new InvalidOperationException("Phân vùng quá nhỏ cho FAT32 (cần ít nhất ~" + PartFmt.Size(65725L * (long)bytesPerSector) + ").");
			}
			num2 /= 2;
		}
		return plan;
	}

	private static Plan Try(uint tot, int bps, int spc)
	{
		int num = 32;
		uint num2 = 0u;
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				long num3 = (tot - num - 2L * (long)num2) / spc;
				if (num3 < 0)
				{
					num3 = 0L;
				}
				uint num4 = (uint)(((num3 + 2) * 4 + bps - 1) / bps);
				Math.Min(num3, 4294967295L);
				if (num4 <= num2)
				{
					break;
				}
				num2 = num4;
			}
			long num5 = num + 2L * (long)num2;
			int num6 = (int)((spc - num5 % spc) % spc);
			if (num6 == 0)
			{
				break;
			}
			num += num6;
			if (num > 32 + spc)
			{
				num -= num6;
				break;
			}
		}
		long val = (tot - num - 2L * (long)num2) / spc;
		return new Plan
		{
			BytesPerSector = bps,
			SectorsPerCluster = spc,
			ReservedSectors = num,
			TotalSectors = tot,
			FatSectors = num2,
			Clusters = (uint)Math.Max(0L, Math.Min(val, 4294967295L))
		};
	}

	public static string Label(string s)
	{
		s = (s ?? "").Replace('đ', 'd').Replace('Đ', 'D');
		string text = s.Normalize(NormalizationForm.FormD);
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = text;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				char c2 = char.ToUpperInvariant(c);
				if ((c2 >= 'A' && c2 <= 'Z') || (c2 >= '0' && c2 <= '9') || c2 == ' ' || c2 == '_' || c2 == '-')
				{
					stringBuilder.Append(c2);
				}
			}
		}
		string text3 = stringBuilder.ToString().Trim();
		if (text3.Length <= 11)
		{
			return text3;
		}
		return text3.Substring(0, 11).TrimEnd();
	}

	public static Plan Format(IBlockDevice dev, long partOffset, long partSize, int bytesPerSector, string label, uint serial, int clusterBytes = 0, Action<double> progress = null)
	{
		Plan plan = Compute(partSize, bytesPerSector, clusterBytes);
		int bytesPerSector2 = plan.BytesPerSector;
		if (partOffset % bytesPerSector2 != 0L)
		{
			throw new ArgumentException("Vị trí phân vùng không căn sector.");
		}
		string text = Label(label);
		byte[] buf = new byte[bytesPerSector2];
		byte[] array = new byte[bytesPerSector2];
		long num = -1L;
		try
		{
			dev.Read(partOffset, array, bytesPerSector2);
			BootFsKind bootFsKind = BootGeometry.Detect(array);
			if (bootFsKind == BootFsKind.Ntfs)
			{
				long num2 = BootGeometry.BackupOffset(array, bootFsKind);
				if (num2 > 0 && num2 % bytesPerSector2 == 0L && num2 + bytesPerSector2 <= partSize)
				{
					num = partOffset + num2;
				}
			}
		}
		catch (IOException)
		{
		}
		dev.Write(partOffset, buf, bytesPerSector2);
		if (num > partOffset)
		{
			dev.Write(num, buf, bytesPerSector2);
		}
		long num3 = partOffset + (partSize / bytesPerSector2 - 1) * bytesPerSector2;
		if (num3 > partOffset && num3 != num)
		{
			dev.Write(num3, buf, bytesPerSector2);
		}
		dev.Flush();
		long num4 = partOffset + bytesPerSector2;
		long num5 = partOffset + (plan.DataStartSector + plan.SectorsPerCluster) * bytesPerSector2;
		byte[] buf2 = new byte[1048576];
		long val = num5 - num4;
		long num6 = 0L;
		for (long num7 = num4; num7 < num5; num7 += 1048576)
		{
			int num8 = (int)Math.Min(1048576L, num5 - num7);
			dev.Write(num7, buf2, num8);
			num6 += num8;
			progress?.Invoke(0.9 * (double)num6 / (double)Math.Max(1L, val));
		}
		byte[] array2 = new byte[bytesPerSector2];
		BitConverter.GetBytes(268435448u).CopyTo(array2, 0);
		BitConverter.GetBytes(268435455u).CopyTo(array2, 4);
		BitConverter.GetBytes(268435455u).CopyTo(array2, 8);
		for (int i = 0; i < 2; i++)
		{
			dev.Write(partOffset + (plan.ReservedSectors + i * plan.FatSectors) * bytesPerSector2, array2, bytesPerSector2);
		}
		if (text.Length > 0)
		{
			byte[] array3 = new byte[bytesPerSector2];
			Encoding.ASCII.GetBytes(text.PadRight(11)).CopyTo(array3, 0);
			array3[11] = 8;
			DateTime now = DateTime.Now;
			ushort value = (ushort)((now.Hour << 11) | (now.Minute << 5) | (now.Second / 2));
			ushort value2 = (ushort)((Math.Max(1980, now.Year) - 1980 << 9) | (now.Month << 5) | now.Day);
			BitConverter.GetBytes(value).CopyTo(array3, 22);
			BitConverter.GetBytes(value2).CopyTo(array3, 24);
			dev.Write(partOffset + plan.DataStartSector * bytesPerSector2, array3, bytesPerSector2);
		}
		byte[] buf3 = BootSector(plan, partOffset / bytesPerSector2, serial, text);
		byte[] buf4 = FsInfo(plan);
		byte[] array4 = new byte[bytesPerSector2];
		array4[510] = 85;
		array4[511] = 170;
		dev.Write(partOffset + 6L * (long)bytesPerSector2, buf3, bytesPerSector2);
		dev.Write(partOffset + 7L * (long)bytesPerSector2, buf4, bytesPerSector2);
		dev.Write(partOffset + 8L * (long)bytesPerSector2, array4, bytesPerSector2);
		dev.Write(partOffset + bytesPerSector2, buf4, bytesPerSector2);
		dev.Write(partOffset + 2L * (long)bytesPerSector2, array4, bytesPerSector2);
		dev.Flush();
		dev.Write(partOffset, buf3, bytesPerSector2);
		dev.Flush();
		progress?.Invoke(1.0);
		return plan;
	}

	public static byte[] BootSector(Plan p, long hiddenSectors, uint serial, string label)
	{
		int bytesPerSector = p.BytesPerSector;
		byte[] array = new byte[bytesPerSector];
		array[0] = 235;
		array[1] = 88;
		array[2] = 144;
		Encoding.ASCII.GetBytes("MSDOS5.0").CopyTo(array, 3);
		BitConverter.GetBytes((ushort)bytesPerSector).CopyTo(array, 11);
		array[13] = (byte)p.SectorsPerCluster;
		BitConverter.GetBytes((ushort)p.ReservedSectors).CopyTo(array, 14);
		array[16] = 2;
		array[21] = 248;
		BitConverter.GetBytes((ushort)63).CopyTo(array, 24);
		BitConverter.GetBytes((ushort)255).CopyTo(array, 26);
		BitConverter.GetBytes((uint)Math.Min(hiddenSectors, 4294967295L)).CopyTo(array, 28);
		BitConverter.GetBytes(p.TotalSectors).CopyTo(array, 32);
		BitConverter.GetBytes(p.FatSectors).CopyTo(array, 36);
		BitConverter.GetBytes(2u).CopyTo(array, 44);
		BitConverter.GetBytes((ushort)1).CopyTo(array, 48);
		BitConverter.GetBytes((ushort)6).CopyTo(array, 50);
		array[64] = 128;
		array[66] = 41;
		BitConverter.GetBytes(serial).CopyTo(array, 67);
		Encoding.ASCII.GetBytes(((label.Length > 0) ? label : "NO NAME").PadRight(11)).CopyTo(array, 71);
		Encoding.ASCII.GetBytes("FAT32   ").CopyTo(array, 82);
		byte[] bytes = Encoding.ASCII.GetBytes("Khong phai o khoi dong.\r\n\0");
		byte[] array2 = new byte[26]
		{
			250, 49, 192, 142, 216, 142, 192, 251, 190, 119,
			124, 172, 8, 192, 116, 6, 180, 14, 205, 16,
			235, 245, 205, 24, 235, 254
		};
		Array.Copy(array2, 0, array, 90, array2.Length);
		Array.Copy(bytes, 0, array, 119, Math.Min(bytes.Length, 391));
		array[510] = 85;
		array[511] = 170;
		return array;
	}

	public static byte[] FsInfo(Plan p)
	{
		byte[] array = new byte[p.BytesPerSector];
		BitConverter.GetBytes(1096897106u).CopyTo(array, 0);
		BitConverter.GetBytes(1631679090u).CopyTo(array, 484);
		BitConverter.GetBytes(p.Clusters - 1).CopyTo(array, 488);
		BitConverter.GetBytes(3u).CopyTo(array, 492);
		BitConverter.GetBytes(2857697280u).CopyTo(array, 508);
		return array;
	}

	public static uint NewSerial()
	{
		DateTime now = DateTime.Now;
		uint num = (uint)(now.Day + (now.Month << 8) + (now.Millisecond / 10 + (now.Second << 8)));
		return (uint)(now.Minute + (now.Hour << 8) + now.Year << 16) | (num & 0xFFFF);
	}
}
