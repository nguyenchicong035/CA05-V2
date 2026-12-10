using System;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services;

public sealed class WmiObj
{
	private readonly Dictionary<string, object> _p;

	public WmiObj(Dictionary<string, object> p)
	{
		_p = p;
	}

	public object Raw(string n)
	{
		if (!_p.TryGetValue(n, out var value))
		{
			return null;
		}
		return value;
	}

	public bool Has(string n)
	{
		return Raw(n) != null;
	}

	public string S(string n)
	{
		return (Raw(n)?.ToString() ?? "").Trim();
	}

	public long L(string n)
	{
		object obj = Raw(n);
		if (obj == null)
		{
			return 0L;
		}
		try
		{
			return Convert.ToInt64(obj);
		}
		catch (Exception ex)
		{
			Diag.Silent("Wmi.Catch", ex);
			return 0L;
		}
	}

	public double D(string n)
	{
		object obj = Raw(n);
		if (obj == null)
		{
			return 0.0;
		}
		try
		{
			return Convert.ToDouble(obj);
		}
		catch (Exception ex)
		{
			Diag.Silent("Wmi.Catch", ex);
			return 0.0;
		}
	}

	public bool B(string n)
	{
		object obj = Raw(n);
		if (obj == null)
		{
			return false;
		}
		try
		{
			return Convert.ToBoolean(obj);
		}
		catch (Exception ex)
		{
			Diag.Silent("Wmi.Catch", ex);
			return false;
		}
	}

	public DateTime? Dt(string n)
	{
		object obj = Raw(n);
		if (!(obj is DateTime))
		{
			return null;
		}
		return (DateTime)obj;
	}

	public string[] Strs(string n)
	{
		return (Raw(n) as string[]) ?? new string[0];
	}

	public byte[] Bytes(string n)
	{
		return Raw(n) as byte[];
	}

	public string Decode(string n)
	{
		if (!(Raw(n) is ushort[] array))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		ushort[] array2 = array;
		foreach (ushort num in array2)
		{
			if (num != 0)
			{
				stringBuilder.Append((char)num);
			}
		}
		return stringBuilder.ToString().Trim();
	}
}
