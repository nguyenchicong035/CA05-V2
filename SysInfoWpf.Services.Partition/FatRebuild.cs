using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services.Partition;

public static class FatRebuild
{
	public sealed class Result
	{
		public long ClusterSize;

		public long HeapOffset;

		public int DirsFound;

		public int Votes;

		public int LostDirs;

		public List<DeletedFile> Files = new List<DeletedFile>();

		public string Note = "";
	}

	public const string RebuiltLabel = "Dựng lại FAT32 (mất boot / FAT) - giả định tệp liền khối";

	private static bool IsDot(byte[] b, int i, bool two)
	{
		if (b[i] == 46 && b[i + 1] == (two ? 46 : 32) && b[i + 2] == 32 && b[i + 10] == 32 && (b[i + 11] & 0x10) != 0)
		{
			return (b[i + 11] & 8) == 0;
		}
		return false;
	}

	private static long Clu(byte[] b, int i)
	{
		return (long)(((ulong)BitConverter.ToUInt16(b, i + 20) << 16) | BitConverter.ToUInt16(b, i + 26));
	}

	public static Result Scan(IBlockDevice dev, long maxBytes, Action<double> progress, CancellationToken ct)
	{
		Result res = new Result();
		long num = Math.Min(dev.Length, (maxBytes > 0) ? maxBytes : dev.Length);
		List<(long, long)> list = new List<(long, long)>();
		byte[] array = new byte[8388608];
		for (long num2 = 0L; num2 < num; num2 += 8388608)
		{
			ct.ThrowIfCancellationRequested();
			int num3 = (int)Math.Min(8388608L, num - num2) / 512 * 512;
			if (num3 <= 0)
			{
				break;
			}
			try
			{
				dev.Read(num2, array, num3);
			}
			catch (Exception)
			{
				continue;
			}
			for (int i = 0; i + 64 <= num3; i += 512)
			{
				if (IsDot(array, i, two: false) && IsDot(array, i + 32, two: true))
				{
					long num4 = Clu(array, i);
					if (num4 >= 3)
					{
						list.Add((num2 + i, num4));
					}
				}
			}
			progress?.Invoke(0.8 * (double)(num2 + num3) / (double)num);
		}
		res.DirsFound = list.Count;
		if (list.Count < 2)
		{
			res.Note = "không đủ thư mục để suy ra cỡ cluster";
			return res;
		}
		List<(long, long)> list2 = list.OrderBy(((long Pos, long Clus) d) => d.Clus).ToList();
		Dictionary<long, int> dictionary = new Dictionary<long, int>();
		for (int num5 = 0; num5 + 1 < list2.Count; num5++)
		{
			long num6 = list2[num5 + 1].Item2 - list2[num5].Item2;
			long num7 = list2[num5 + 1].Item1 - list2[num5].Item1;
			if (num6 > 0 && num7 > 0 && num7 % num6 == 0L)
			{
				long num8 = num7 / num6;
				if (num8 >= 512 && num8 <= 65536 && (num8 & (num8 - 1)) == 0L)
				{
					dictionary[num8] = ((!dictionary.TryGetValue(num8, out var value)) ? 1 : (value + 1));
				}
			}
		}
		if (dictionary.Count == 0)
		{
			res.Note = "không suy ra được cỡ cluster";
			return res;
		}
		res.ClusterSize = dictionary.OrderByDescending((KeyValuePair<long, int> x) => x.Value).First().Key;
		IGrouping<long, long> grouping = (from h in list.Select(((long Pos, long Clus) d) => d.Pos - (d.Clus - 2) * res.ClusterSize)
			group h by h into g
			orderby g.Count() descending
			select g).First();
		res.HeapOffset = grouping.Key;
		res.Votes = grouping.Count();
		if (res.HeapOffset < 0)
		{
			res.Note = "vùng dữ liệu suy ra không hợp lệ";
			return res;
		}
		HashSet<long> hashSet = new HashSet<long>();
		Queue<(long, string)> queue = new Queue<(long, string)>();
		queue.Enqueue((2L, "\\"));
		int num9 = 1;
		HashSet<long> found = new HashSet<long>(list.Select(((long Pos, long Clus) d) => d.Clus));
		Dictionary<long, long> parentOf = new Dictionary<long, long>();
		foreach (var item in list)
		{
			try
			{
				byte[] array2 = new byte[512];
				dev.Read(item.Item1, array2, 512);
				parentOf[item.Item2] = Clu(array2, 32);
			}
			catch (Exception)
			{
			}
		}
		Queue<long> queue2 = new Queue<long>(from result in (from key2 in list.Select(((long Pos, long Clus) d) => d.Clus)
				where !parentOf.TryGetValue(key2, out var value2) || value2 == 0L || value2 == 2 || !found.Contains(value2)
				select key2).Distinct()
			orderby result
			select result);
		while ((queue.Count > 0 || queue2.Count > 0) && res.Files.Count < 1000000)
		{
			if (queue.Count == 0)
			{
				long num10 = queue2.Dequeue();
				if (hashSet.Contains(num10))
				{
					continue;
				}
				queue.Enqueue((num10, "\\_LOST_DIR_" + num10));
				res.LostDirs++;
			}
			ct.ThrowIfCancellationRequested();
			var (num11, text) = queue.Dequeue();
			if (!hashSet.Add(num11))
			{
				continue;
			}
			SortedDictionary<int, string> sortedDictionary = new SortedDictionary<int, string>();
			bool flag = false;
			for (long num12 = 0L; num12 < 4096; num12++)
			{
				if (flag)
				{
					break;
				}
				long num13 = Off(num11 + num12);
				if (num13 < 0 || num13 + res.ClusterSize > dev.Length)
				{
					break;
				}
				byte[] array3 = new byte[res.ClusterSize];
				try
				{
					dev.Read(num13, array3, array3.Length);
				}
				catch (Exception)
				{
					break;
				}
				if (num12 > 0 && array3[0] == 46 && IsDot(array3, 0, two: false))
				{
					break;
				}
				for (int num14 = 0; num14 + 32 <= array3.Length; num14 += 32)
				{
					byte b = array3[num14];
					switch (b)
					{
					case 0:
						break;
					case 229:
						sortedDictionary.Clear();
						continue;
					default:
					{
						byte b2 = array3[num14 + 11];
						if (b2 == 15)
						{
							int key = b & 0x1F;
							StringBuilder stringBuilder = new StringBuilder();
							int[] array4 = new int[13]
							{
								1, 3, 5, 7, 9, 14, 16, 18, 20, 22,
								24, 28, 30
							};
							foreach (int num16 in array4)
							{
								char c = (char)BitConverter.ToUInt16(array3, num14 + num16);
								if (c == '\0' || c == '\uffff')
								{
									break;
								}
								stringBuilder.Append(c);
							}
							sortedDictionary[key] = stringBuilder.ToString();
							continue;
						}
						if ((b2 & 8) != 0 || b == 46)
						{
							sortedDictionary.Clear();
							continue;
						}
						string text2 = Encoding.ASCII.GetString(array3, num14, 8).TrimEnd();
						string text3 = Encoding.ASCII.GetString(array3, num14 + 8, 3).TrimEnd();
						if ((array3[num14 + 12] & 8) != 0)
						{
							text2 = text2.ToLowerInvariant();
						}
						if ((array3[num14 + 12] & 0x10) != 0)
						{
							text3 = text3.ToLowerInvariant();
						}
						string text4;
						if (sortedDictionary.Count > 0)
						{
							text4 = string.Concat(sortedDictionary.Values);
						}
						else
						{
							text4 = ((text3.Length > 0) ? (text2 + "." + text3) : text2);
						}
						sortedDictionary.Clear();
						if (text4.Length == 0 || text4.Any((char ch) => ch < ' '))
						{
							continue;
						}
						long num17 = Clu(array3, num14);
						long num18 = BitConverter.ToUInt32(array3, num14 + 28);
						if ((b2 & 0x10) != 0)
						{
							if (num17 >= 3)
							{
								queue.Enqueue((num17, text.TrimEnd('\\') + "\\" + text4));
							}
						}
						else if (num17 >= 2 && num18 != 0L)
						{
							res.Files.Add(new DeletedFile
							{
								Record = 3000000 + num9++,
								Name = text4,
								FolderPath = text,
								Size = num18,
								Deleted = false,
								IsRawCarved = true,
								RawOffset = Off(num17),
								Category = "Khác",
								Integrity = "Dựng lại FAT32 (mất boot / FAT) - giả định tệp liền khối"
							});
						}
						continue;
					}
					}
					flag = true;
					break;
				}
			}
		}
		progress?.Invoke(1.0);
		return res;
		long Off(long num19)
		{
			return res.HeapOffset + (num19 - 2) * res.ClusterSize;
		}
	}
}
