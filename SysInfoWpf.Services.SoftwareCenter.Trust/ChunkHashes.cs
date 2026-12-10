using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class ChunkHashes
{
	public const int ChunkSize = 4194304;

	public static int ExpectedCount(long size)
	{
		if (size > 0)
		{
			return (int)((size + 4194304 - 1) / 4194304);
		}
		return 0;
	}

	public static bool Usable(IReadOnlyList<string> chunks, long size)
	{
		if (chunks == null || size <= 0 || chunks.Count != ExpectedCount(size))
		{
			return false;
		}
		foreach (string chunk in chunks)
		{
			if (chunk == null || chunk.Length != 64 || !IsLowerHex(chunk))
			{
				return false;
			}
		}
		return true;
	}

	public static List<string> Compute(Stream s)
	{
		List<string> list = new List<string>();
		byte[] array = new byte[4194304];
		s.Position = 0L;
		int num;
		do
		{
			num = s.ReadAtLeast(array, 4194304, throwOnEndOfStream: false);
			if (num <= 0)
			{
				break;
			}
			list.Add(Convert.ToHexString(SHA256.HashData(array.AsSpan(0, num))).ToLowerInvariant());
		}
		while (num >= 4194304);
		return list;
	}

	public static List<int> BadChunks(string file, long upto, IReadOnlyList<string> chunks)
	{
		List<int> list = new List<int>();
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
		byte[] array = new byte[4194304];
		int num = (int)Math.Min(upto / 4194304, chunks.Count);
		for (int i = 0; i < num; i++)
		{
			fileStream.Position = (long)i * 4194304L;
			int num2 = fileStream.ReadAtLeast(array, 4194304, throwOnEndOfStream: false);
			if (num2 != 4194304 || !string.Equals(Convert.ToHexString(SHA256.HashData(array.AsSpan(0, num2))).ToLowerInvariant(), chunks[i], StringComparison.Ordinal))
			{
				list.Add(i);
			}
		}
		return list;
	}

	public static string Hash(ReadOnlySpan<byte> data)
	{
		return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
	}

	private static bool IsLowerHex(string s)
	{
		foreach (char c in s)
		{
			if ((c < '0' || c > '9') && (c < 'a' || c > 'f'))
			{
				return false;
			}
		}
		return true;
	}
}
