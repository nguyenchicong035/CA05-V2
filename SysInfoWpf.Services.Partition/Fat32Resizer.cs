using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class Fat32Resizer
{
	public sealed class Geo
	{
		public int Bps;

		public int Spc;

		public int Rsv;

		public int Nf;

		public int FsInfo;

		public int BkBoot;

		public long FatSz;

		public long Tot;

		public long Heap;

		public long Clusters;

		public long Root;

		public int Cs => Bps * Spc;
	}

	public sealed class Plan
	{
		public Geo Old;

		public long NewBytes;

		public long NewTot;

		public long NewFatSz;

		public long NewClusters;

		public long Shift;

		public List<(long From, long To)> Moves = new List<(long, long)>();

		public List<(long Off, byte[] Data)> Writes = new List<(long, byte[])>();

		public long UsedClusters;

		public string Summary = "";
	}

	private const uint Mask = 268435455u;

	private const uint Bad = 268435447u;

	private const uint Eoc = 268435448u;

	private const long MaxClusters = 67108864L;

	public static Geo ReadGeo(IBlockDevice dev)
	{
		byte[] array = new byte[512];
		Rd(dev, 0L, array, 512);
		if (array[510] != 85 || array[511] != 170 || Encoding.ASCII.GetString(array, 82, 8) != "FAT32   ")
		{
			throw new InvalidDataException("Không phải FAT32.");
		}
		Geo geo = new Geo
		{
			Bps = BitConverter.ToUInt16(array, 11),
			Spc = array[13],
			Rsv = BitConverter.ToUInt16(array, 14),
			Nf = array[16],
			FatSz = BitConverter.ToUInt32(array, 36),
			Root = BitConverter.ToUInt32(array, 44),
			FsInfo = BitConverter.ToUInt16(array, 48),
			BkBoot = BitConverter.ToUInt16(array, 50)
		};
		geo.Tot = BitConverter.ToUInt16(array, 19);
		if (geo.Tot == 0L)
		{
			geo.Tot = BitConverter.ToUInt32(array, 32);
		}
		if ((geo.Bps != 512 && geo.Bps != 1024 && geo.Bps != 2048 && geo.Bps != 4096) || geo.Spc == 0 || (geo.Spc & (geo.Spc - 1)) != 0 || geo.Rsv == 0 || geo.Nf < 1 || geo.Nf > 2 || geo.FatSz == 0L)
		{
			throw new InvalidDataException("Tham số FAT32 không hợp lệ.");
		}
		if (BitConverter.ToUInt16(array, 22) != 0)
		{
			throw new InvalidDataException("Không phải FAT32 (FATSz16 khác 0).");
		}
		if ((BitConverter.ToUInt16(array, 40) & 0x80) != 0)
		{
			throw new InvalidDataException("Bảng FAT không đồng bộ (mirroring tắt) - không hỗ trợ.");
		}
		geo.Heap = geo.Rsv + geo.Nf * geo.FatSz;
		geo.Clusters = (geo.Tot - geo.Heap) / geo.Spc;
		if (geo.Clusters < 65525 || geo.Clusters > 67108864 || (geo.Clusters + 2) * 4 > geo.FatSz * geo.Bps)
		{
			throw new InvalidDataException("Số cluster FAT32 không hợp lệ / quá lớn.");
		}
		if (geo.Root < 2 || geo.Root >= geo.Clusters + 2)
		{
			throw new InvalidDataException("Cluster thư mục gốc không hợp lệ.");
		}
		return geo;
	}

	public static Plan Prepare(IBlockDevice dev, long newBytes)
	{
		Geo geo = ReadGeo(dev);
		Plan plan = new Plan
		{
			Old = geo,
			NewBytes = newBytes
		};
		plan.NewTot = newBytes / geo.Bps;
		if (plan.NewTot > uint.MaxValue)
		{
			throw new InvalidOperationException("FAT32 tối đa 2 TB (512 B/sector) - không mở rộng hơn.");
		}
		long num = geo.Cs;
		long num2 = geo.FatSz * geo.Bps;
		byte[] array = new byte[num2];
		Rd(dev, (long)geo.Rsv * (long)geo.Bps, array, (int)Math.Min(num2, 2147483647L));
		for (int i = 1; i < geo.Nf; i++)
		{
			byte[] array2 = new byte[num2];
			Rd(dev, (geo.Rsv + i * geo.FatSz) * geo.Bps, array2, array2.Length);
			if (!((ReadOnlySpan<byte>)array2.AsSpan(0, (int)((geo.Clusters + 2) * 4))).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(0, (int)((geo.Clusters + 2) * 4))))
			{
				throw new InvalidDataException("Các bản FAT không giống nhau - chạy chkdsk trước.");
			}
		}
		long num3 = (plan.NewTot - geo.Heap) / geo.Spc;
		long num4 = 0L;
		long m = 0L;
		if (num3 > geo.Clusters && (num3 + 2) * 4 > num2)
		{
			long num5 = num / Gcd(num, (long)geo.Nf * (long)geo.Bps);
			for (num4 = num5; ((plan.NewTot - geo.Heap - geo.Nf * num4) / geo.Spc + 2) * 4 > (geo.FatSz + num4) * geo.Bps; num4 += num5)
			{
				if (num4 > 16777216)
				{
					throw new InvalidOperationException("Không tính được cỡ bảng FAT mới.");
				}
			}
			m = geo.Nf * num4 * geo.Bps / num;
		}
		plan.Shift = m;
		plan.NewFatSz = geo.FatSz + num4;
		plan.NewClusters = (plan.NewTot - geo.Heap - geo.Nf * num4) / geo.Spc;
		if (plan.NewClusters < 65525)
		{
			throw new InvalidOperationException("Quá nhỏ cho FAT32 (tối thiểu 65 525 cluster).");
		}
		if (plan.NewClusters > 67108864)
		{
			throw new InvalidOperationException("Quá nhiều cluster.");
		}
		long num6 = Math.Max(geo.Clusters, num3);
		uint[] fat = new uint[num6 + 2];
		for (long num7 = 0L; num7 < geo.Clusters + 2; num7++)
		{
			fat[num7] = BitConverter.ToUInt32(array, (int)(num7 * 4));
		}
		List<(long, int, long)> list = new List<(long, int, long)>();
		HashSet<long> hashSet = new HashSet<long>();
		HashSet<long> hashSet2 = new HashSet<long>();
		Queue<long> queue = new Queue<long>();
		queue.Enqueue(geo.Root);
		byte[] array3 = new byte[num];
		while (queue.Count > 0)
		{
			long num8 = queue.Dequeue();
			if (!hashSet2.Add(num8))
			{
				continue;
			}
			long num9 = num8;
			int num10 = 0;
			uint num12;
			for (bool flag = false; !flag && num9 >= 2 && num9 < geo.Clusters + 2; num9 = num12)
			{
				if (++num10 > 1048576 || !hashSet.Add(num9))
				{
					throw new InvalidDataException("Chuỗi thư mục vòng lặp - chạy chkdsk trước.");
				}
				Rd(dev, geo.Heap * geo.Bps + (num9 - 2) * num, array3, (int)num);
				for (int j = 0; j < num; j += 32)
				{
					byte b = array3[j];
					if (b == 0)
					{
						flag = true;
						break;
					}
					byte b2 = array3[j + 11];
					if (b == 229 || b2 == 15 || (b2 & 8) != 0)
					{
						continue;
					}
					long num11 = (long)(((ulong)BitConverter.ToUInt16(array3, j + 20) << 16) | BitConverter.ToUInt16(array3, j + 26));
					if (num11 != 0L)
					{
						if (num11 < 2 || num11 >= geo.Clusters + 2)
						{
							throw new InvalidDataException("Mục thư mục trỏ ra ngoài vùng dữ liệu - chạy chkdsk trước.");
						}
						list.Add((num9, j, num11));
						bool flag2 = array3[j] == 46 && (array3[j + 1] == 32 || (array3[j + 1] == 46 && array3[j + 2] == 32));
						if ((b2 & 0x10) != 0 && !flag2)
						{
							queue.Enqueue(num11);
						}
					}
				}
				num12 = fat[num9] & 0xFFFFFFF;
				if (num12 < 268435448)
				{
					switch (num12)
					{
					case 268435447u:
						throw new InvalidDataException("Chuỗi thư mục chạm cluster hỏng.");
					default:
						continue;
					case 0u:
						break;
					}
				}
				break;
			}
		}
		Dictionary<long, long> dictionary = new Dictionary<long, long>();
		for (long num13 = 2L; num13 < geo.Clusters + 2; num13++)
		{
			uint num14 = fat[num13] & 0xFFFFFFF;
			if (num14 == 268435447)
			{
				if (num13 >= plan.NewClusters + 2 + m || num13 < m + 2)
				{
					throw new InvalidOperationException("Có cluster hỏng trong vùng phải dời - chạy chkdsk /r trước.");
				}
			}
			else if (num14 >= 2 && num14 < 268435448)
			{
				if (num14 >= geo.Clusters + 2)
				{
					throw new InvalidDataException("Chuỗi FAT trỏ ra ngoài - chạy chkdsk trước.");
				}
				if (dictionary.ContainsKey(num14))
				{
					throw new InvalidDataException("Chuỗi FAT chéo nhau - chạy chkdsk trước.");
				}
				dictionary[num14] = num13;
			}
		}
		long num15 = m + 2;
		long num16 = plan.NewClusters + 2 + m;
		List<long> list2 = new List<long>();
		for (long num17 = 2L; num17 < geo.Clusters + 2; num17++)
		{
			if (Used(num17) && (fat[num17] & 0xFFFFFFF) != 268435447 && (num17 < num15 || num17 >= num16))
			{
				list2.Add(num17);
			}
		}
		long num18 = num15;
		Dictionary<long, long> moved = new Dictionary<long, long>();
		foreach (long item4 in list2)
		{
			for (; num18 < num16 && Used(num18); num18++)
			{
			}
			if (num18 >= num16)
			{
				throw new InvalidOperationException("Không đủ cluster trống để dời dữ liệu (cần " + list2.Count + ").");
			}
			moved[item4] = num18;
			plan.Moves.Add((item4, num18));
			num18++;
		}
		foreach (var (num19, num20) in plan.Moves)
		{
			fat[num20] = fat[num19];
			fat[num19] = 0u;
			if (dictionary.TryGetValue(num19, out var value))
			{
				fat[value] = (fat[value] & 0xF0000000u) | (uint)(int)num20;
				dictionary.Remove(num19);
				dictionary[num20] = value;
			}
			uint num21 = fat[num20] & 0xFFFFFFF;
			if (num21 >= 2 && num21 < 268435448 && dictionary.ContainsKey(num21))
			{
				dictionary[num21] = num20;
			}
		}
		long num22 = plan.NewFatSz * geo.Bps;
		byte[] array4 = new byte[num22];
		BitConverter.GetBytes(fat[0]).CopyTo(array4, 0);
		BitConverter.GetBytes(fat[1]).CopyTo(array4, 4);
		long num23 = 0L;
		for (long num24 = 2L; num24 < plan.NewClusters + 2; num24++)
		{
			long num25 = num24 + m;
			uint num26 = ((num25 < fat.Length) ? fat[num25] : 0);
			if ((num26 & 0xFFFFFFF) != 0)
			{
				num23++;
			}
			BitConverter.GetBytes(Ren(num26)).CopyTo(array4, num24 * 4);
		}
		plan.UsedClusters = num23;
		for (int k = 0; k < geo.Nf; k++)
		{
			for (long num27 = 0L; num27 < num22; num27 += 4194304)
			{
				int num28 = (int)Math.Min(4194304L, num22 - num27);
				byte[] array5 = new byte[num28];
				Array.Copy(array4, num27, array5, 0L, num28);
				plan.Writes.Add(((geo.Rsv + k * plan.NewFatSz) * geo.Bps + num27, array5));
			}
		}
		Dictionary<long, byte[]> dictionary2 = new Dictionary<long, byte[]>();
		foreach (var item5 in list)
		{
			long item = item5.Item1;
			int item2 = item5.Item2;
			long item3 = item5.Item3;
			long num29 = Map(item3) - m;
			if (num29 != item3)
			{
				if (!dictionary2.TryGetValue(item, out var value2))
				{
					value2 = new byte[num];
					Rd(dev, geo.Heap * geo.Bps + (item - 2) * num, value2, (int)num);
					dictionary2[item] = value2;
				}
				BitConverter.GetBytes((ushort)(num29 >> 16)).CopyTo(value2, item2 + 20);
				BitConverter.GetBytes((ushort)(num29 & 0xFFFF)).CopyTo(value2, item2 + 26);
			}
		}
		foreach (KeyValuePair<long, byte[]> item6 in dictionary2)
		{
			plan.Writes.Add((geo.Heap * geo.Bps + (Map(item6.Key) - 2) * num, item6.Value));
		}
		byte[] array6 = new byte[geo.Bps];
		Rd(dev, 0L, array6, geo.Bps);
		BitConverter.GetBytes((ushort)0).CopyTo(array6, 19);
		BitConverter.GetBytes((uint)plan.NewTot).CopyTo(array6, 32);
		BitConverter.GetBytes((uint)plan.NewFatSz).CopyTo(array6, 36);
		BitConverter.GetBytes((uint)(Map(geo.Root) - m)).CopyTo(array6, 44);
		plan.Writes.Add((0L, array6));
		if (geo.BkBoot > 0 && geo.BkBoot < geo.Rsv)
		{
			plan.Writes.Add(((long)geo.BkBoot * (long)geo.Bps, array6));
		}
		int[] array7 = new int[2]
		{
			geo.FsInfo,
			(geo.BkBoot > 0) ? (geo.BkBoot + geo.FsInfo) : 0
		};
		foreach (int num30 in array7)
		{
			if (num30 > 0 && num30 < geo.Rsv)
			{
				byte[] array8 = new byte[geo.Bps];
				Rd(dev, (long)num30 * (long)geo.Bps, array8, geo.Bps);
				if (BitConverter.ToUInt32(array8, 0) == 1096897106 && BitConverter.ToUInt32(array8, 484) == 1631679090)
				{
					BitConverter.GetBytes((uint)(plan.NewClusters - num23)).CopyTo(array8, 488);
					BitConverter.GetBytes(uint.MaxValue).CopyTo(array8, 492);
					plan.Writes.Add(((long)num30 * (long)geo.Bps, array8));
				}
			}
		}
		plan.Summary = "FAT32 " + PartFmt.Size(geo.Tot * geo.Bps) + " → " + PartFmt.Size(plan.NewTot * geo.Bps) + " · dời " + plan.Moves.Count + " cluster (" + PartFmt.Size(plan.Moves.Count * num) + ")" + ((m > 0) ? (" · nới bảng FAT +" + num4 + " sector/bản, đánh số lại cluster (−" + m + ")") : "") + " · ghi metadata " + plan.Writes.Count + " mục";
		return plan;
		long Map(long x)
		{
			if (!moved.TryGetValue(x, out var value3))
			{
				return x;
			}
			return value3;
		}
		uint Ren(uint v)
		{
			uint num31 = v & 0xFFFFFFF;
			if (num31 < 2 || num31 >= 268435447)
			{
				return v;
			}
			return (v & 0xF0000000u) | (uint)(int)(num31 - m);
		}
		bool Used(long num31)
		{
			return (fat[num31] & 0xFFFFFFF) != 0;
		}
	}

	public static void CopyMoved(IBlockDevice dev, Plan p, Action<double> progress = null)
	{
		Geo old = p.Old;
		int cs = old.Cs;
		int num = Math.Max(1, 8388608 / cs);
		byte[] array = new byte[num * cs];
		byte[] array2 = new byte[num * cs];
		int num2 = 0;
		int count = p.Moves.Count;
		while (num2 < count)
		{
			(long From, long To) tuple = p.Moves[num2];
			long item = tuple.From;
			long item2 = tuple.To;
			int i;
			for (i = 1; num2 + i < count && i < num && p.Moves[num2 + i].From == item + i && p.Moves[num2 + i].To == item2 + i; i++)
			{
			}
			int num3 = i * cs;
			long off = old.Heap * old.Bps + (item - 2) * cs;
			long num4 = old.Heap * old.Bps + (item2 - 2) * cs;
			Rd(dev, off, array, num3);
			dev.Write(num4, array, num3);
			Rd(dev, num4, array2, num3);
			if (!((ReadOnlySpan<byte>)array2.AsSpan(0, num3)).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(0, num3)))
			{
				throw new IOException("Đọc lại không khớp khi dời cluster " + item + " → " + item2 + " (" + i + " cluster). Chưa sửa metadata - ổ nguyên vẹn.");
			}
			num2 += i;
			progress?.Invoke((double)num2 / (double)Math.Max(1, count));
		}
		dev.Flush();
	}

	private static long Gcd(long a, long b)
	{
		while (b != 0L)
		{
			long num = a % b;
			a = b;
			b = num;
		}
		return a;
	}

	private static void Rd(IBlockDevice dev, long off, byte[] dst, int len)
	{
		int num3;
		for (int i = 0; i < len; i += num3)
		{
			long num = (off + i) / 4096 * 4096;
			int num2 = (int)(off + i - num);
			num3 = Math.Min(len - i, 8388608 - num2);
			int num4 = (num2 + num3 + 4096 - 1) / 4096 * 4096;
			byte[] array = new byte[num4];
			dev.Read(num, array, num4);
			Array.Copy(array, num2, dst, i, num3);
		}
	}
}
