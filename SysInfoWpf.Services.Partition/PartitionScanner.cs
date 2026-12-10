using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class PartitionScanner
{
	private sealed class Prefetch : IDisposable
	{
		private const long Window = 536870912L;

		private readonly IBlockDevice[] _devs;

		private readonly int _sec;

		private readonly long _cyl;

		private readonly Dictionary<long, bool> _known = new Dictionary<long, bool>();

		private Prefetch(IBlockDevice[] d, int sec)
		{
			_devs = d;
			_sec = sec;
			_cyl = 16065L * (long)sec;
		}

		public static Prefetch TryCreate(IBlockDevice dev, int sec)
		{
			if (!(dev is IParallelReadable parallelReadable))
			{
				return null;
			}
			List<IBlockDevice> list = new List<IBlockDevice>();
			for (int i = 0; i < 8; i++)
			{
				IBlockDevice blockDevice = parallelReadable.CloneReadOnly();
				if (blockDevice == null)
				{
					break;
				}
				list.Add(blockDevice);
			}
			if (list.Count < 2)
			{
				foreach (IBlockDevice item in list)
				{
					item.Dispose();
				}
				return null;
			}
			return new Prefetch(list.ToArray(), sec);
		}

		public bool MayHaveBoot(long at, long end)
		{
			if (_known.TryGetValue(at, out var value))
			{
				return value;
			}
			long num = Math.Min(end, at + 536870912);
			List<long> pos = new List<long> { at };
			for (long num2 = (at / 1048576 + 1) * 1048576; num2 < num; num2 += 1048576)
			{
				pos.Add(num2);
			}
			for (long num3 = (at / _cyl + 1) * _cyl; num3 < num; num3 += _cyl)
			{
				if (num3 % 1048576 != 0L)
				{
					pos.Add(num3);
				}
			}
			bool[] hit = new bool[pos.Count];
			int n = _devs.Length;
			Parallel.For(0, n, new ParallelOptions
			{
				MaxDegreeOfParallelism = n
			}, (int k) =>
			{
				byte[] array = new byte[Math.Max(512, _sec)];
				for (int i = k; i < pos.Count; i += n)
				{
					try
					{
						_devs[k].Read(pos[i], array, array.Length);
					}
					catch (Exception)
					{
						hit[i] = true;
						continue;
					}
					if (array[510] == 85 && array[511] == 170)
					{
						hit[i] = (array[3] == 78 && array[4] == 84 && array[5] == 70 && array[6] == 83) || (array[3] == 69 && array[4] == 88 && array[5] == 70 && array[6] == 65 && array[7] == 84) || (array[82] == 70 && array[83] == 65 && array[84] == 84 && array[85] == 51 && array[86] == 50);
					}
				}
			});
			if (_known.Count > 200000)
			{
				_known.Clear();
			}
			for (int num4 = 0; num4 < pos.Count; num4++)
			{
				_known[pos[num4]] = hit[num4];
			}
			return hit[0];
		}

		public void Dispose()
		{
			IBlockDevice[] devs = _devs;
			foreach (IBlockDevice blockDevice in devs)
			{
				try
				{
					blockDevice.Dispose();
				}
				catch (Exception)
				{
				}
			}
		}
	}

	public const long CylinderSectors = 16065L;

	public static LostPartition Probe(IBlockDevice dev, long off, int sector)
	{
		byte[] array = new byte[Math.Max(512, sector)];
		try
		{
			dev.Read(off, array, array.Length);
		}
		catch (Exception)
		{
			return null;
		}
		if (array[510] != 85 || array[511] != 170)
		{
			return null;
		}
		string text = Encoding.ASCII.GetString(array, 3, 8);
		int num = BitConverter.ToUInt16(array, 11);
		if (text == "NTFS    " && num >= 512 && num <= 4096)
		{
			long num2 = BitConverter.ToInt64(array, 40);
			long size = (num2 + 1) * num;
			LostPartition lostPartition = new LostPartition
			{
				Offset = off,
				Size = size,
				FileSystem = "NTFS",
				Strong = Same(dev, off + num2 * num, array)
			};
			lostPartition.Evidence = (lostPartition.Strong ? "boot sector NTFS + bản sao ở cuối vùng khớp" : "chỉ thấy boot sector NTFS (bản sao cuối vùng không khớp)");
			return lostPartition;
		}
		if (Encoding.ASCII.GetString(array, 82, 8) == "FAT32   " && num >= 512)
		{
			long num3 = BitConverter.ToUInt32(array, 32);
			LostPartition lostPartition2 = new LostPartition
			{
				Offset = off,
				Size = num3 * num,
				FileSystem = "FAT32",
				Strong = Same(dev, off + 6L * (long)num, array)
			};
			lostPartition2.Evidence = (lostPartition2.Strong ? "boot sector FAT32 + bản sao (sector 6) khớp" : "chỉ thấy boot sector FAT32");
			return lostPartition2;
		}
		if (text == "EXFAT   ")
		{
			int num4 = array[108];
			if (num4 < 9 || num4 > 12)
			{
				return null;
			}
			long size2 = BitConverter.ToInt64(array, 72) << num4;
			LostPartition lostPartition3 = new LostPartition
			{
				Offset = off,
				Size = size2,
				FileSystem = "exFAT",
				Strong = Same(dev, off + (12L << num4), array)
			};
			lostPartition3.Evidence = (lostPartition3.Strong ? "boot sector exFAT + bản sao (sector 12) khớp" : "chỉ thấy boot sector exFAT");
			return lostPartition3;
		}
		return null;
	}

	private static bool Same(IBlockDevice dev, long off, byte[] a)
	{
		if (off < 0 || off + a.Length > dev.Length)
		{
			return false;
		}
		byte[] array = new byte[a.Length];
		try
		{
			dev.Read(off, array, array.Length);
		}
		catch (Exception)
		{
			return false;
		}
		for (int i = 0; i < a.Length; i++)
		{
			if (i != 106 && i != 107 && i != 112 && a[i] != array[i])
			{
				return false;
			}
		}
		return true;
	}

	public static List<LostPartition> Scan(IBlockDevice dev, IEnumerable<(long Offset, long Length)> regions, int sector, Action<double> progress = null, CancellationToken ct = default(CancellationToken))
	{
		List<LostPartition> list = new List<LostPartition>();
		List<(long, long)> list2 = new List<(long, long)>(regions);
		long num = 0L;
		foreach (var item3 in list2)
		{
			num += item3.Item2;
		}
		long num2 = 0L;
		int sec = Math.Max(512, sector);
		long cyl = 16065L * (long)sec;
		long track = 63L * (long)sec;
		Prefetch pre = Prefetch.TryCreate(dev, sec);
		try
		{
			foreach (var item4 in list2)
			{
				long item = item4.Item1;
				long item2 = item4.Item2;
				long end = item + item2;
				SortedSet<long> extra = new SortedSet<long>();
				long num3 = 63L * (long)sec;
				if (item <= num3 && num3 < end)
				{
					extra.Add(num3);
				}
				long num4 = Math.Max(cyl, (item + cyl - 1) / cyl * cyl);
				long p = (item + 1048576 - 1) / 1048576 * 1048576;
				while (p < end || extra.Count > 0)
				{
					ct.ThrowIfCancellationRequested();
					for (; num4 < Math.Min(p + 1048576, end); num4 += cyl)
					{
						if (num4 % 1048576 != 0L)
						{
							extra.Add(num4);
						}
					}
					if (extra.Count > 0 && (extra.Min < p || p >= end))
					{
						long at = extra.Min;
						extra.Remove(at);
						LostPartition c;
						if (at >= end)
						{
							extra.Clear();
						}
						else if (!list.Any((LostPartition x) => at >= x.Offset && at < x.Offset + x.Size) && Found(at, out c))
						{
							list.Add(c);
							AddNext(c);
							if (p < c.Offset + c.Size)
							{
								p = PartFmt.AlignUp(c.Offset + c.Size);
							}
						}
						continue;
					}
					if (p >= end)
					{
						break;
					}
					if (Found(p, out var c2))
					{
						list.Add(c2);
						AddNext(c2);
						p = PartFmt.AlignUp(c2.Offset + c2.Size);
						extra.RemoveWhere((long x) => x < p && x >= c2.Offset);
					}
					else
					{
						p += 1048576;
						num2 += 1048576;
						if (progress != null && num2 % 268435456 == 0L)
						{
							progress(Math.Min(1.0, (double)num2 / (double)Math.Max(1L, num)));
						}
					}
				}
				void AddNext(LostPartition lostPartition)
				{
					long num5 = (lostPartition.Offset + lostPartition.Size + sec - 1) / sec * sec;
					long[] array = new long[4]
					{
						num5,
						(num5 + track - 1) / track * track,
						(num5 + cyl - 1) / cyl * cyl,
						(num5 + cyl - 1) / cyl * cyl + track
					};
					foreach (long num6 in array)
					{
						if (num6 < end && num6 % 1048576 != 0L)
						{
							extra.Add(num6);
						}
					}
				}
				bool Found(long num5, out LostPartition reference)
				{
					reference = null;
					if (pre != null && !pre.MayHaveBoot(num5, end))
					{
						return false;
					}
					reference = Probe(dev, num5, sector);
					if (reference != null && reference.Size > 0)
					{
						return reference.Offset + reference.Size <= end;
					}
					return false;
				}
			}
			return list;
		}
		finally
		{
			if (pre != null)
			{
				((IDisposable)pre).Dispose();
			}
		}
	}
}
