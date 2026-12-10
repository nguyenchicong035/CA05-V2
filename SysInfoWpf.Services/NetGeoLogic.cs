using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace SysInfoWpf.Services;

public static class NetGeoLogic
{
	public const string Attribution = "IP geolocation by DB-IP";

	public const string AttributionUrl = "https://db-ip.com";

	private const string Magic = "CA05GEO1";

	public const int SparkPoints = 60;

	public static ushort Pack(string cc)
	{
		cc = (cc ?? "").Trim().ToUpperInvariant();
		if (cc.Length != 2 || cc[0] < 'A' || cc[0] > 'Z' || cc[1] < 'A' || cc[1] > 'Z' || cc == "ZZ")
		{
			return 0;
		}
		return (ushort)(((uint)cc[0] << 8) | cc[1]);
	}

	public static string Unpack(ushort c)
	{
		if (c != 0)
		{
			return new string(new char[2]
			{
				(char)(c >> 8),
				(char)(c & 0xFF)
			});
		}
		return "";
	}

	public static uint V4Num(IPAddress a)
	{
		byte[] addressBytes = a.GetAddressBytes();
		return (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
	}

	public static UInt128 V6Num(IPAddress a)
	{
		UInt128 uInt = (byte)0;
		byte[] addressBytes = a.GetAddressBytes();
		foreach (byte b in addressBytes)
		{
			uInt = (uInt << 8) | b;
		}
		return uInt;
	}

	public static bool TryParseLine(string line, out bool v6, out UInt128 start, out UInt128 end, out ushort cc)
	{
		v6 = false;
		start = (end = (byte)0);
		cc = 0;
		string[] array = (line ?? "").Split(',');
		if (array.Length < 3)
		{
			return false;
		}
		if (!IPAddress.TryParse(array[0].Trim().Trim('"'), out IPAddress address) || !IPAddress.TryParse(array[1].Trim().Trim('"'), out IPAddress address2))
		{
			return false;
		}
		if (address.AddressFamily != address2.AddressFamily)
		{
			return false;
		}
		cc = Pack(array[2].Trim().Trim('"'));
		v6 = address.AddressFamily == AddressFamily.InterNetworkV6;
		start = (v6 ? V6Num(address) : ((UInt128)V4Num(address)));
		end = (v6 ? V6Num(address2) : ((UInt128)V4Num(address2)));
		return start <= end;
	}

	public static GeoDb Build(IEnumerable<string> lines, string month)
	{
		List<(UInt128, UInt128, ushort)> list = new List<(UInt128, UInt128, ushort)>();
		List<(UInt128, UInt128, ushort)> list2 = new List<(UInt128, UInt128, ushort)>();
		bool flag = false;
		bool flag2 = false;
		foreach (string line in lines)
		{
			if (TryParseLine(line, out var v, out var start, out var end, out var cc))
			{
				if (v)
				{
					flag2 |= end == UInt128.MaxValue;
				}
				else
				{
					flag |= end == uint.MaxValue;
				}
				if (cc != 0)
				{
					(v ? list2 : list).Add((start, end, cc));
				}
			}
		}
		GeoDb geoDb = new GeoDb
		{
			Month = (month ?? ""),
			Complete = (flag & flag2)
		};
		(UInt128[] starts, ushort[] cc) tuple = Compact(list, uint.MaxValue);
		UInt128[] item = tuple.starts;
		ushort[] item2 = tuple.cc;
		geoDb.V4 = item.Select((UInt128 x) => (uint)x).ToArray();
		geoDb.V4Cc = item2;
		(geoDb.V6, geoDb.V6Cc) = Compact(list2, UInt128.MaxValue);
		return geoDb;
	}

	private static (UInt128[] starts, ushort[] cc) Compact(List<(UInt128 s, UInt128 e, ushort c)> list, UInt128 max)
	{
		list.Sort(((UInt128 s, UInt128 e, ushort c) x, (UInt128 s, UInt128 e, ushort c) y) => x.s.CompareTo(y.s));
		List<UInt128> st = new List<UInt128>(list.Count);
		List<ushort> cc = new List<ushort>(list.Count);
		UInt128 uInt = (byte)0;
		bool flag = false;
		foreach (var item4 in list)
		{
			UInt128 item = item4.s;
			UInt128 item2 = item4.e;
			ushort item3 = item4.c;
			UInt128 uInt2 = item;
			if (flag && uInt2 < uInt)
			{
				if (item2 < uInt)
				{
					continue;
				}
				uInt2 = uInt;
			}
			if (flag && uInt2 > uInt)
			{
				Add(uInt, 0);
			}
			Add(uInt2, item3);
			flag = true;
			if (item2 == max)
			{
				return (starts: st.ToArray(), cc: cc.ToArray());
			}
			uInt = item2 + (byte)1;
		}
		if (flag)
		{
			Add(uInt, 0);
		}
		return (starts: st.ToArray(), cc: cc.ToArray());
		void Add(UInt128 start, ushort c)
		{
			if (cc.Count > 0)
			{
				List<ushort> list2 = cc;
				if (list2[list2.Count - 1] == c)
				{
					return;
				}
			}
			if (st.Count > 0)
			{
				List<UInt128> list3 = st;
				if (list3[list3.Count - 1] == start)
				{
					List<ushort> list4 = cc;
					list4[list4.Count - 1] = c;
					return;
				}
			}
			st.Add(start);
			cc.Add(c);
		}
	}

	public static GeoDb FromGz(Stream gz, string month, int minRows = 1000)
	{
		try
		{
			using GZipStream stream = new GZipStream(gz, CompressionMode.Decompress, leaveOpen: true);
			using StreamReader r = new StreamReader(stream);
			GeoDb geoDb = Build(Lines(r), month);
			return (geoDb.Complete && geoDb.V4.Length >= minRows && geoDb.V6.Length >= minRows) ? geoDb : null;
		}
		catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is EndOfStreamException)
		{
			return null;
		}
	}

	private static IEnumerable<string> Lines(StreamReader r)
	{
		string text;
		while ((text = r.ReadLine()) != null)
		{
			yield return text;
		}
	}

	public static GeoDb Fetch(Func<string, Stream> open, IEnumerable<string> months, string haveMonth, Action<string, Exception> onError = null, int minRows = 1000, CancellationToken ct = default(CancellationToken))
	{
		foreach (string month in months)
		{
			if (ct.IsCancellationRequested)
			{
				return null;
			}
			if (!string.IsNullOrEmpty(haveMonth) && string.CompareOrdinal(haveMonth, month) >= 0)
			{
				return null;
			}
			try
			{
				Stream s = open(month);
				try
				{
					if (s == null)
					{
						continue;
					}
					using (ct.Register(() =>
					{
						try
						{
							s.Dispose();
						}
						catch (Exception)
						{
						}
					}))
					{
						GeoDb geoDb = FromGz(s, month, minRows);
						if (geoDb != null)
						{
							return geoDb;
						}
						onError?.Invoke(month, new InvalidDataException("bad or truncated file"));
					}
				}
				finally
				{
					if (s != null)
					{
						((IDisposable)s).Dispose();
					}
				}
			}
			catch (Exception arg)
			{
				onError?.Invoke(month, arg);
			}
		}
		return null;
	}

	public static void Write(GeoDb db, Stream s)
	{
		using GZipStream output = new GZipStream(s, CompressionLevel.Optimal, leaveOpen: true);
		using BinaryWriter binaryWriter = new BinaryWriter(output);
		binaryWriter.Write("CA05GEO1");
		binaryWriter.Write(db.Month ?? "");
		binaryWriter.Write(db.V4.Length);
		for (int i = 0; i < db.V4.Length; i++)
		{
			binaryWriter.Write(db.V4[i]);
			binaryWriter.Write(db.V4Cc[i]);
		}
		binaryWriter.Write(db.V6.Length);
		for (int j = 0; j < db.V6.Length; j++)
		{
			binaryWriter.Write((ulong)(db.V6[j] >> 64));
			binaryWriter.Write((ulong)db.V6[j]);
			binaryWriter.Write(db.V6Cc[j]);
		}
	}

	public static GeoDb Read(Stream s)
	{
		try
		{
			using GZipStream input = new GZipStream(s, CompressionMode.Decompress, leaveOpen: true);
			using BinaryReader binaryReader = new BinaryReader(input);
			if (binaryReader.ReadString() != "CA05GEO1")
			{
				return null;
			}
			GeoDb geoDb = new GeoDb
			{
				Month = binaryReader.ReadString(),
				Complete = true
			};
			int num = binaryReader.ReadInt32();
			if (num < 0 || num > 5000000)
			{
				return null;
			}
			geoDb.V4 = new uint[num];
			geoDb.V4Cc = new ushort[num];
			for (int i = 0; i < num; i++)
			{
				geoDb.V4[i] = binaryReader.ReadUInt32();
				geoDb.V4Cc[i] = binaryReader.ReadUInt16();
			}
			num = binaryReader.ReadInt32();
			if (num < 0 || num > 5000000)
			{
				return null;
			}
			geoDb.V6 = new UInt128[num];
			geoDb.V6Cc = new ushort[num];
			for (int j = 0; j < num; j++)
			{
				geoDb.V6[j] = new UInt128(binaryReader.ReadUInt64(), binaryReader.ReadUInt64());
				geoDb.V6Cc[j] = binaryReader.ReadUInt16();
			}
			return geoDb;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string[] MonthsToTry(DateTime now)
	{
		return new string[2]
		{
			now.ToString("yyyy-MM", CultureInfo.InvariantCulture),
			now.AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture)
		};
	}

	public static string DownloadUrl(string month)
	{
		return "https://download.db-ip.com/free/dbip-country-lite-" + month + ".csv.gz";
	}

	public static bool NeedUpdate(string haveMonth, DateTime lastTry, DateTime now)
	{
		if (string.IsNullOrEmpty(haveMonth))
		{
			return (now - lastTry).TotalMinutes >= 30.0;
		}
		if (string.CompareOrdinal(haveMonth, MonthsToTry(now)[0]) >= 0)
		{
			return false;
		}
		return (now - lastTry).TotalHours >= 24.0;
	}

	public static string ShortRate(double down, double up)
	{
		return "↓" + Short(down) + " ↑" + Short(up);
	}

	private static string Short(double b)
	{
		if (b >= 0.0)
		{
			if (!(b < 1024.0))
			{
				if (!(b < 1048576.0))
				{
					if (b < 10485760.0)
					{
						return $"{b / 1024.0 / 1024.0:0.0}M";
					}
					return $"{b / 1024.0 / 1024.0:0}M";
				}
				return $"{b / 1024.0:0}K";
			}
			return $"{b:0}B";
		}
		return "0B";
	}

	public static (List<(double x, double y)> down, List<(double x, double y)> up) Spark(IReadOnlyList<(double down, double up)> hist, double w, double h)
	{
		List<(double, double)> list = new List<(double, double)>();
		List<(double, double)> list2 = new List<(double, double)>();
		if (hist == null || hist.Count == 0 || !(w > 0.0) || !(h > 2.0))
		{
			return (down: list, up: list2);
		}
		int num = Math.Max(0, hist.Count - 60);
		int num2 = hist.Count - num;
		double num3 = 1024.0;
		for (int i = num; i < hist.Count; i++)
		{
			num3 = Math.Max(num3, Math.Max(Clean(hist[i].down), Clean(hist[i].up)));
		}
		for (int j = 0; j < num2; j++)
		{
			(double down, double up) tuple = hist[num + j];
			double item = tuple.down;
			double item2 = tuple.up;
			double item3 = w * (double)(60 - num2 + j) / 59.0;
			list.Add((item3, h - 1.0 - (h - 2.0) * Clean(item) / num3));
			list2.Add((item3, h - 1.0 - (h - 2.0) * Clean(item2) / num3));
		}
		return (down: list, up: list2);
		static double Clean(double v)
		{
			if (!double.IsFinite(v) || !(v > 0.0))
			{
				return 0.0;
			}
			return v;
		}
	}
}
