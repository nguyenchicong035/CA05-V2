using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SysInfoWpf.Services;

public static class SnmpClient
{
	public sealed class SupplyLevel
	{
		public int Index;

		public string Description = "";

		public int? LevelPercent;

		public string RawDetail = "";
	}

	public sealed class VarBind
	{
		public string Oid = "";

		public int Tag;

		public int IntValue;

		public string StringValue = "";

		public bool IsMissing;
	}

	private sealed class Reader
	{
		private readonly byte[] _data;

		public int Pos;

		public bool Eof => Pos >= _data.Length;

		public Reader(byte[] data)
		{
			_data = data;
		}

		public int ReadByte()
		{
			return _data[Pos++];
		}

		public int ReadLength()
		{
			int num = ReadByte();
			if ((num & 0x80) == 0)
			{
				return num;
			}
			int num2 = num & 0x7F;
			int num3 = 0;
			for (int i = 0; i < num2; i++)
			{
				num3 = (num3 << 8) | ReadByte();
			}
			return num3;
		}

		public Tuple<int, byte[]> ReadTlv()
		{
			int item = ReadByte();
			int num = ReadLength();
			byte[] array = new byte[num];
			Array.Copy(_data, Pos, array, 0, num);
			Pos += num;
			return Tuple.Create(item, array);
		}

		public List<Tuple<int, byte[]>> ReadAllChildren()
		{
			List<Tuple<int, byte[]>> list = new List<Tuple<int, byte[]>>();
			while (!Eof)
			{
				list.Add(ReadTlv());
			}
			return list;
		}
	}

	private const string SuppliesBase = "1.3.6.1.2.1.43.11.1.1";

	private static byte[] EncodeLength(int len)
	{
		if (len < 128)
		{
			return new byte[1] { (byte)len };
		}
		List<byte> list = new List<byte>();
		for (int num = len; num > 0; num >>= 8)
		{
			list.Insert(0, (byte)(num & 0xFF));
		}
		List<byte> list2 = new List<byte>();
		list2.Add((byte)(0x80 | list.Count));
		list2.AddRange(list);
		return list2.ToArray();
	}

	private static byte[] Tlv(byte tag, byte[] content)
	{
		List<byte> list = new List<byte>();
		list.Add(tag);
		list.AddRange(EncodeLength(content.Length));
		list.AddRange(content);
		return list.ToArray();
	}

	private static byte[] EncodeInteger(int value)
	{
		if (value == 0)
		{
			return new byte[1];
		}
		List<byte> list = new List<byte>();
		int num = value;
		while (num != 0 && num != -1)
		{
			list.Insert(0, (byte)(num & 0xFF));
			num >>= 8;
		}
		if (value > 0 && list.Count > 0 && (list[0] & 0x80) != 0)
		{
			list.Insert(0, 0);
		}
		if (value < 0 && list.Count > 0 && (list[0] & 0x80) == 0)
		{
			list.Insert(0, byte.MaxValue);
		}
		return list.ToArray();
	}

	public static byte[] EncodeOid(string oid)
	{
		string[] array = (oid ?? "").Split('.');
		List<long> list = new List<long>();
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (long.TryParse(array2[i], out var result))
			{
				list.Add(result);
			}
		}
		List<byte> list2 = new List<byte>();
		if (list.Count >= 2)
		{
			list2.Add((byte)(list[0] * 40 + list[1]));
			for (int j = 2; j < list.Count; j++)
			{
				long num = list[j];
				List<byte> list3 = new List<byte> { (byte)(num & 0x7F) };
				for (num >>= 7; num > 0; num >>= 7)
				{
					list3.Insert(0, (byte)((num & 0x7F) | 0x80));
				}
				list2.AddRange(list3);
			}
		}
		return list2.ToArray();
	}

	private static byte[] EncodeOctetString(string s)
	{
		return Encoding.ASCII.GetBytes(s ?? "");
	}

	public static byte[] EncodeGetRequest(IList<string> oids, int requestId)
	{
		return EncodeGetRequest(oids, requestId, 1, "public");
	}

	public static byte[] EncodeGetRequest(IList<string> oids, int requestId, int version, string community)
	{
		List<byte> list = new List<byte>();
		foreach (string oid in oids)
		{
			List<byte> list2 = new List<byte>();
			list2.AddRange(Tlv(6, EncodeOid(oid)));
			list2.AddRange(Tlv(5, new byte[0]));
			list.AddRange(Tlv(48, list2.ToArray()));
		}
		List<byte> list3 = new List<byte>();
		list3.AddRange(Tlv(2, EncodeInteger(requestId)));
		list3.AddRange(Tlv(2, EncodeInteger(0)));
		list3.AddRange(Tlv(2, EncodeInteger(0)));
		list3.AddRange(Tlv(48, list.ToArray()));
		List<byte> list4 = new List<byte>();
		list4.AddRange(Tlv(2, EncodeInteger((version != 0) ? 1 : 0)));
		list4.AddRange(Tlv(4, EncodeOctetString(string.IsNullOrEmpty(community) ? "public" : community)));
		list4.AddRange(Tlv(160, list3.ToArray()));
		return Tlv(48, list4.ToArray());
	}

	private static int DecodeInteger(byte[] content)
	{
		int num = 0;
		foreach (byte b in content)
		{
			num = (num << 8) | b;
		}
		if (content.Length != 0 && (content[0] & 0x80) != 0)
		{
			num -= 1 << content.Length * 8;
		}
		return num;
	}

	private static string DecodeOid(byte[] content)
	{
		if (content.Length == 0)
		{
			return "";
		}
		List<long> list = new List<long>();
		int num = content[0];
		list.Add(num / 40);
		list.Add(num % 40);
		long num2 = 0L;
		for (int i = 1; i < content.Length; i++)
		{
			byte b = content[i];
			num2 = (num2 << 7) | (b & 0x7F);
			if ((b & 0x80) == 0)
			{
				list.Add(num2);
				num2 = 0L;
			}
		}
		return string.Join(".", list);
	}

	public static List<VarBind> DecodeResponse(byte[] data)
	{
		List<VarBind> list = new List<VarBind>();
		try
		{
			if (data == null || data.Length < 2)
			{
				return list;
			}
			Tuple<int, byte[]> tuple = new Reader(data).ReadTlv();
			if (tuple.Item1 != 48)
			{
				return list;
			}
			List<Tuple<int, byte[]>> list2 = new Reader(tuple.Item2).ReadAllChildren();
			if (list2.Count < 3)
			{
				return list;
			}
			Tuple<int, byte[]> tuple2 = list2[2];
			if (tuple2.Item1 != 162)
			{
				return list;
			}
			List<Tuple<int, byte[]>> list3 = new Reader(tuple2.Item2).ReadAllChildren();
			if (list3.Count < 4)
			{
				return list;
			}
			foreach (Tuple<int, byte[]> item in new Reader(list3[3].Item2).ReadAllChildren())
			{
				if (item.Item1 != 48)
				{
					continue;
				}
				List<Tuple<int, byte[]>> list4 = new Reader(item.Item2).ReadAllChildren();
				if (list4.Count >= 2)
				{
					VarBind varBind = new VarBind
					{
						Oid = DecodeOid(list4[0].Item2),
						Tag = list4[1].Item1
					};
					if (list4[1].Item1 == 2)
					{
						varBind.IntValue = DecodeInteger(list4[1].Item2);
					}
					else if (list4[1].Item1 == 4)
					{
						varBind.StringValue = Encoding.ASCII.GetString(list4[1].Item2);
					}
					else if (list4[1].Item1 == 6)
					{
						varBind.StringValue = DecodeOid(list4[1].Item2);
					}
					else if (list4[1].Item1 == 128 || list4[1].Item1 == 129 || list4[1].Item1 == 130)
					{
						varBind.IsMissing = true;
					}
					list.Add(varBind);
				}
			}
			return list;
		}
		catch
		{
			return list;
		}
	}

	public static bool TryGetValues(string host, IList<string> oids, int timeoutMs, out Dictionary<string, string> values, int version = 1, string community = "public")
	{
		values = new Dictionary<string, string>(StringComparer.Ordinal);
		try
		{
			int requestId = new Random().Next(1, 1000000);
			byte[] array = EncodeGetRequest(oids, requestId, version, community);
			using UdpClient udpClient = new UdpClient();
			udpClient.Client.ReceiveTimeout = Math.Max(200, timeoutMs);
			udpClient.Client.SendTimeout = Math.Max(200, timeoutMs);
			udpClient.Connect(host, 161);
			udpClient.Send(array, array.Length);
			IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
			foreach (VarBind item in DecodeResponse(udpClient.Receive(ref remoteEP)))
			{
				if (!item.IsMissing)
				{
					string text = ((item.Tag == 2) ? item.IntValue.ToString() : (item.StringValue ?? "").Replace("\0", "").Trim());
					if (item.Tag != 5 && text.Length != 0)
					{
						values[item.Oid] = text;
					}
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string SupplyOid(int field, int supplyIndex)
	{
		return "1.3.6.1.2.1.43.11.1.1." + field + ".1." + supplyIndex;
	}

	public static bool TryGetSupplyLevels(string host, int timeoutMs, out List<SupplyLevel> levels, out string error)
	{
		levels = new List<SupplyLevel>();
		error = "";
		try
		{
			List<string> list = new List<string>();
			for (int i = 1; i <= 4; i++)
			{
				list.Add(SupplyOid(9, i));
				list.Add(SupplyOid(8, i));
				list.Add(SupplyOid(6, i));
			}
			byte[] array = EncodeGetRequest(list, new Random().Next(1, 1000000));
			using UdpClient udpClient = new UdpClient();
			udpClient.Client.ReceiveTimeout = Math.Max(500, timeoutMs);
			udpClient.Client.SendTimeout = Math.Max(500, timeoutMs);
			udpClient.Connect(host, 161);
			udpClient.Send(array, array.Length);
			IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
			List<VarBind> list2 = DecodeResponse(udpClient.Receive(ref remoteEP));
			Dictionary<int, Tuple<int?, int?, string>> dictionary = new Dictionary<int, Tuple<int?, int?, string>>();
			foreach (VarBind item6 in list2)
			{
				if (item6.IsMissing)
				{
					continue;
				}
				string[] array2 = item6.Oid.Split('.');
				if (array2.Length >= 2 && int.TryParse(array2[^1], out var result) && int.TryParse(array2[^3], out var result2))
				{
					dictionary.TryGetValue(result, out var value);
					int? item = value?.Item1;
					int? item2 = value?.Item2;
					string item3 = value?.Item3 ?? "";
					switch (result2)
					{
					case 9:
						item = item6.IntValue;
						break;
					case 8:
						item2 = item6.IntValue;
						break;
					case 6:
						item3 = item6.StringValue;
						break;
					}
					dictionary[result] = Tuple.Create(item, item2, item3);
				}
			}
			foreach (KeyValuePair<int, Tuple<int?, int?, string>> item7 in dictionary)
			{
				int? item4 = item7.Value.Item1;
				int? item5 = item7.Value.Item2;
				string description = item7.Value.Item3 ?? "";
				if (item4.HasValue)
				{
					SupplyLevel supplyLevel = new SupplyLevel
					{
						Index = item7.Key,
						Description = description
					};
					if (item4.Value >= 0 && item5.HasValue && item5.Value > 0)
					{
						supplyLevel.LevelPercent = Math.Max(0, Math.Min(100, (int)Math.Round((double)item4.Value * 100.0 / (double)item5.Value)));
						supplyLevel.RawDetail = "level=" + item4.Value + " / max=" + item5.Value;
					}
					else
					{
						supplyLevel.LevelPercent = null;
						supplyLevel.RawDetail = "level=" + item4.Value + ((item5.HasValue && item5.Value > 0) ? (" / max=" + item5.Value) : "") + " (máy in báo không rõ)";
					}
					levels.Add(supplyLevel);
				}
			}
			levels.Sort((SupplyLevel a, SupplyLevel b) => a.Index.CompareTo(b.Index));
			if (levels.Count == 0)
			{
				error = "Máy in không báo mức mực qua SNMP (không hỗ trợ Printer MIB / SNMP tắt / sai community).";
				return false;
			}
			return true;
		}
		catch (SocketException ex)
		{
			error = "Không kết nối SNMP tới " + host + " (port 161): " + ex.Message;
			return false;
		}
		catch (Exception ex2)
		{
			error = "Lỗi SNMP: " + ex2.Message;
			return false;
		}
	}
}
