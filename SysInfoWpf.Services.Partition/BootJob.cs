using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class BootJob
{
	public sealed class Item
	{
		public string Id = "";

		public string Kind = "move";

		public string Label = "";

		public string Desc = "";

		public int Disk;

		public int Part;

		public int Sector = 512;

		public long DiskSize;

		public long OldOff;

		public long Len;

		public long NewOff;

		public long NewLen;

		public long Chunk;

		public bool Bitmap = true;

		public bool Hide = true;

		public byte[] DiskId = new byte[16];

		public byte[] OrigType = new byte[16];

		public byte[] HideType = new byte[16];
	}

	public static readonly Guid HideGptGuid = new Guid("7d9f6c4a-2b1e-4e6b-9a51-51a98a0e0798");

	public const byte HideMbrType = 127;

	public static byte[] HideType(bool gpt)
	{
		byte[] array = new byte[16];
		if (gpt)
		{
			HideGptGuid.ToByteArray().CopyTo(array, 0);
		}
		else
		{
			array[0] = 127;
		}
		return array;
	}

	public static string Hex(byte[] b)
	{
		if (b != null)
		{
			return Convert.ToHexString(b);
		}
		return "";
	}

	public static byte[] FromHex(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return Convert.FromHexString(s);
		}
		return new byte[16];
	}

	public static string Format(IEnumerable<Item> items)
	{
		StringBuilder stringBuilder = new StringBuilder("CA05JOB 1\r\n");
		foreach (Item item in items)
		{
			if (item.Id.Length == 0 || item.Id.Length > 32 || item.Id.Any((char c) => !char.IsLetterOrDigit(c)))
			{
				throw new ArgumentException("Mã job không hợp lệ: " + item.Id);
			}
			if (item.Kind != "move" && item.Kind != "shrink")
			{
				throw new ArgumentException("Loại job không hợp lệ: " + item.Kind);
			}
			stringBuilder.Append("[job]\r\n").Append("id=").Append(item.Id)
				.Append("\r\n")
				.Append("kind=")
				.Append(item.Kind)
				.Append("\r\n")
				.Append("label=")
				.Append(Ascii(item.Label, 60))
				.Append("\r\n")
				.Append("desc=")
				.Append(Ascii(item.Desc, 95))
				.Append("\r\n")
				.Append("disk=")
				.Append(I(item.Disk))
				.Append("\r\n")
				.Append("sector=")
				.Append(I(item.Sector))
				.Append("\r\n")
				.Append("disksize=")
				.Append(I(item.DiskSize))
				.Append("\r\n")
				.Append("diskid=")
				.Append(Hex(item.DiskId))
				.Append("\r\n")
				.Append("part=")
				.Append(I(item.Part))
				.Append("\r\n")
				.Append("oldoff=")
				.Append(I(item.OldOff))
				.Append("\r\n")
				.Append("len=")
				.Append(I(item.Len))
				.Append("\r\n")
				.Append("newoff=")
				.Append(I(item.NewOff))
				.Append("\r\n")
				.Append("newlen=")
				.Append(I(item.NewLen))
				.Append("\r\n")
				.Append("chunk=")
				.Append(I(item.Chunk))
				.Append("\r\n")
				.Append("bitmap=")
				.Append(item.Bitmap ? "1" : "0")
				.Append("\r\n")
				.Append("hide=")
				.Append(item.Hide ? "1" : "0")
				.Append("\r\n")
				.Append("origtype=")
				.Append(Hex(item.OrigType))
				.Append("\r\n")
				.Append("hidetype=")
				.Append(Hex(item.HideType))
				.Append("\r\n");
		}
		return stringBuilder.ToString();
		static string I(long v)
		{
			return v.ToString(CultureInfo.InvariantCulture);
		}
	}

	public static string Ascii(string s, int max)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = (s ?? "").Normalize(NormalizationForm.FormD);
		foreach (char c in text)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				char c2 = c switch
				{
					'→' => '>', 
					'Đ' => 'D', 
					'đ' => 'd', 
					_ => c, 
				};
				if (c2 == '\r' || c2 == '\n' || c2 == '\t')
				{
					c2 = ' ';
				}
				stringBuilder.Append((c2 >= ' ' && c2 < '\u007f') ? c2 : '?');
				if (stringBuilder.Length >= max)
				{
					break;
				}
			}
		}
		return stringBuilder.ToString().Trim();
	}

	public static List<(bool Ok, string Id, string Error)> ParseResult(string text)
	{
		List<(bool, string, string)> list = new List<(bool, string, string)>();
		string[] array = (text ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length != 0)
			{
				bool flag = text2.StartsWith("OK ", StringComparison.Ordinal);
				if (flag || text2.StartsWith("FAIL ", StringComparison.Ordinal))
				{
					string text3 = text2.Substring(flag ? 3 : 5);
					int num = text3.IndexOf(' ');
					list.Add((flag, (num < 0) ? text3 : text3.Substring(0, num), (num < 0) ? "" : text3.Substring(num + 1)));
				}
			}
		}
		return list;
	}

	public static ulong Fnv64(byte[] p, int n)
	{
		ulong num = 14695981039346656037uL;
		for (int i = 0; i < n; i++)
		{
			num ^= p[i];
			num *= 1099511628211L;
		}
		return num;
	}

	public static void WriteSnapshot(string path, byte[] bits, long clusters, int clusterSize)
	{
		int num = (int)((clusters + 7) / 8);
		if (bits.Length < num)
		{
			throw new ArgumentException("bitmap ngắn hơn số cluster");
		}
		byte[] array = new byte[32];
		Encoding.ASCII.GetBytes("CA05BM1").CopyTo(array, 0);
		BitConverter.GetBytes(clusters).CopyTo(array, 8);
		BitConverter.GetBytes(clusterSize).CopyTo(array, 16);
		BitConverter.GetBytes(Fnv64(bits, num)).CopyTo(array, 24);
		using FileStream fileStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
		fileStream.Write(array, 0, 32);
		fileStream.Write(bits, 0, num);
		fileStream.Flush(flushToDisk: true);
	}

	public static (byte[] Bits, long Clusters, int ClusterSize)? ReadSnapshot(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path);
			if (array.Length < 32 || Encoding.ASCII.GetString(array, 0, 7) != "CA05BM1")
			{
				return null;
			}
			long num = BitConverter.ToInt64(array, 8);
			int num2 = BitConverter.ToInt32(array, 16);
			ulong num3 = BitConverter.ToUInt64(array, 24);
			long num4 = (num + 7) / 8;
			if (num <= 0 || num2 <= 0 || array.Length - 32 != num4)
			{
				return null;
			}
			byte[] array2 = new byte[num4];
			Array.Copy(array, 32L, array2, 0L, num4);
			return (Fnv64(array2, array2.Length) == num3) ? new (byte[], long, int)?((array2, num, num2)) : (((byte[], long, int)?)null);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string[] WithNative(IEnumerable<string> current, bool add)
	{
		List<string> list = (current ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x) && !x.TrimStart().StartsWith("qa98native", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			list.Add("autocheck autochk *");
		}
		if (add)
		{
			list.Add("qa98native");
		}
		return list.ToArray();
	}
}
