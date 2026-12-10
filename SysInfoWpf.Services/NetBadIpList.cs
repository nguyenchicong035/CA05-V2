using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public sealed class NetBadIpList
{
	private readonly uint[] _start;

	private readonly uint[] _end;

	public static readonly NetBadIpList Empty = new NetBadIpList(Array.Empty<uint>(), Array.Empty<uint>());

	public int RangeCount => _start.Length;

	private NetBadIpList(uint[] s, uint[] e)
	{
		_start = s;
		_end = e;
	}

	public static NetBadIpList Parse(params string[] texts)
	{
		List<(uint, uint)> list = new List<(uint, uint)>();
		string[] array = texts ?? Array.Empty<string>();
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = (array[i] ?? "").Split('\n');
			for (int j = 0; j < array2.Length; j++)
			{
				string text = array2[j];
				int num = text.IndexOfAny(new char[2] { '#', ';' });
				if (num >= 0)
				{
					text = text.Substring(0, num);
				}
				text = text.Trim();
				if (text.Length > 0 && TryCidr(text, out (uint, uint) r))
				{
					list.Add(r);
				}
			}
		}
		list.Sort(((uint s, uint e) a, (uint s, uint e) b) => a.s.CompareTo(b.s));
		List<uint> list2 = new List<uint>();
		List<uint> list3 = new List<uint>();
		foreach (var (num2, num3) in list)
		{
			if (list2.Count > 0)
			{
				if ((ulong)num2 <= (ulong)((long)list3[list3.Count - 1] + 1L))
				{
					if (num3 > list3[list3.Count - 1])
					{
						list3[list3.Count - 1] = num3;
					}
					continue;
				}
			}
			list2.Add(num2);
			list3.Add(num3);
		}
		return new NetBadIpList(list2.ToArray(), list3.ToArray());
	}

	private static bool TryV4(string t, out uint n)
	{
		n = 0u;
		string[] array = t.Split('.');
		if (array.Length != 4)
		{
			return false;
		}
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (!byte.TryParse(array2[i], NumberStyles.None, CultureInfo.InvariantCulture, out var result))
			{
				return false;
			}
			n = (n << 8) | result;
		}
		return true;
	}

	private static bool TryCidr(string t, out (uint s, uint e) r)
	{
		r = default;
		int num = t.IndexOf('/');
		int result = 32;
		if (num >= 0 && !int.TryParse(t.Substring(num + 1), NumberStyles.None, CultureInfo.InvariantCulture, out result))
		{
			return false;
		}
		if (result < 8 || result > 32 || !TryV4((num >= 0) ? t.Substring(0, num) : t, out var n))
		{
			return false;
		}
		uint num2 = ((result != 0) ? ((uint)(-1 << 32 - result)) : 0u);
		r = (s: n & num2, e: (n & num2) | ~num2);
		return true;
	}

	private static bool Reserved(uint n)
	{
		uint num = n >> 24;
		uint num2 = (n >> 16) & 0xFF;
		if (num != 0 && num != 10 && num != 127 && num < 224 && (num != 100 || num2 < 64 || num2 >= 128) && (num != 169 || num2 != 254) && (num != 172 || num2 < 16 || num2 >= 32))
		{
			if (num == 192)
			{
				return num2 == 168;
			}
			return false;
		}
		return true;
	}

	public bool Contains(string ip)
	{
		if (_start.Length == 0 || !TryV4((NetMonitorLogic.Unmap(ip) ?? "").Trim(), out var n) || Reserved(n))
		{
			return false;
		}
		int num = Array.BinarySearch(_start, n);
		if (num < 0)
		{
			num = ~num - 1;
		}
		if (num >= 0)
		{
			return n <= _end[num];
		}
		return false;
	}
}
