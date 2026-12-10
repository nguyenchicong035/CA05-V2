using System;
using System.Net;
using System.Net.Sockets;

namespace SysInfoWpf.Services;

public sealed class GeoDb
{
	public string Month = "";

	public uint[] V4 = Array.Empty<uint>();

	public ushort[] V4Cc = Array.Empty<ushort>();

	public UInt128[] V6 = Array.Empty<UInt128>();

	public ushort[] V6Cc = Array.Empty<ushort>();

	public bool Complete;

	public string Lookup(string ip)
	{
		if (!IPAddress.TryParse(ip ?? "", out IPAddress address))
		{
			return "";
		}
		if (address.IsIPv4MappedToIPv6)
		{
			address = address.MapToIPv4();
		}
		if (address.AddressFamily == AddressFamily.InterNetwork)
		{
			return NetGeoLogic.Unpack(Find(V4, V4Cc, NetGeoLogic.V4Num(address)));
		}
		return NetGeoLogic.Unpack(Find(V6, V6Cc, NetGeoLogic.V6Num(address)));
	}

	private static ushort Find<T>(T[] starts, ushort[] cc, T v) where T : IComparable<T>
	{
		int num = 0;
		int num2 = starts.Length - 1;
		int num3 = -1;
		while (num <= num2)
		{
			int num4 = num + num2 >>> 1;
			if (starts[num4].CompareTo(v) <= 0)
			{
				num3 = num4;
				num = num4 + 1;
			}
			else
			{
				num2 = num4 - 1;
			}
		}
		if (num3 >= 0)
		{
			return cc[num3];
		}
		return 0;
	}
}
