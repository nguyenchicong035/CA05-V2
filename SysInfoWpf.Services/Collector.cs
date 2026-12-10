using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Xml.Linq;
using Microsoft.Win32;
using SysInfoWpf.Models;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services;

public sealed class Collector
{
	private sealed class CpuSpecLink
	{
		public string Url;

		public string Site;

		public string Term;

		public string Domain;

		public bool Direct;

		public string LinkText
		{
			get
			{
				if (!Direct)
				{
					return "Tìm trên " + Site + " (qua Google): " + Term;
				}
				return "Mở " + Site + ": " + Term;
			}
		}
	}

	private sealed class RamGroup
	{
		public List<WmiObj> Items = new List<WmiObj>();

		public WmiObj First => Items[0];

		public int Count => Items.Count;
	}

	private static class Smbios
	{
		public struct Rec
		{
			public int Type;

			public int Offset;

			public int Length;

			public int StrStart;

			public int StrEnd;
		}

		private const uint SigRsmb = 1381190978u;

		private const int MaxTableBytes = 4194304;

		private static readonly object L = new object();

		private static bool _loaded;

		private static byte[] _table;

		[DllImport("kernel32.dll")]
		private static extern uint GetSystemFirmwareTable(uint providerSignature, uint tableId, nint buffer, uint bufferSize);

		public static byte[] Table()
		{
			lock (L)
			{
				if (_loaded)
				{
					return _table;
				}
				_loaded = true;
				try
				{
					_table = FromApi();
				}
				catch (Exception ex)
				{
					Diag.Silent("GetSystemFirmwareTable", ex);
				}
				if (_table == null)
				{
					try
					{
						_table = FromWmi();
					}
					catch (Exception ex2)
					{
						Diag.Silent("MSSmBios_RawSMBiosTables", ex2);
					}
				}
				return _table;
			}
		}

		private static byte[] FromApi()
		{
			uint systemFirmwareTable = GetSystemFirmwareTable(1381190978u, 0u, IntPtr.Zero, 0u);
			if (systemFirmwareTable < 8 || systemFirmwareTable > 4194304)
			{
				return null;
			}
			nint num = Marshal.AllocHGlobal((int)systemFirmwareTable);
			try
			{
				uint systemFirmwareTable2 = GetSystemFirmwareTable(1381190978u, 0u, num, systemFirmwareTable);
				if (systemFirmwareTable2 < 8 || systemFirmwareTable2 > systemFirmwareTable)
				{
					return null;
				}
				byte[] array = new byte[systemFirmwareTable2];
				Marshal.Copy(num, array, 0, (int)systemFirmwareTable2);
				int num2 = BitConverter.ToInt32(array, 4);
				int num3 = array.Length - 8;
				if (num2 <= 0 || num2 > num3)
				{
					num2 = num3;
				}
				if (num2 < 4)
				{
					return null;
				}
				byte[] array2 = new byte[num2];
				Buffer.BlockCopy(array, 8, array2, 0, num2);
				return array2;
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}

		private static byte[] FromWmi()
		{
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(new ManagementScope("root\\wmi"), new ObjectQuery("SELECT SMBiosData FROM MSSmBios_RawSMBiosTables")))
			{
				managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(10L);
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementBaseObject item in managementObjectCollection)
				{
					using (item)
					{
						if (item["SMBiosData"] is byte[] array && array.Length >= 4)
						{
							return array;
						}
					}
				}
			}
			return null;
		}

		public static List<Rec> Parse(byte[] t)
		{
			List<Rec> list = new List<Rec>();
			if (t == null)
			{
				return list;
			}
			int num = 0;
			while (num + 4 <= t.Length)
			{
				int num2 = t[num];
				int num3 = t[num + 1];
				if (num3 < 4 || num + num3 > t.Length)
				{
					break;
				}
				int num4 = num + num3;
				int i;
				for (i = num4; i + 1 < t.Length && (t[i] != 0 || t[i + 1] != 0); i++)
				{
				}
				list.Add(new Rec
				{
					Type = num2,
					Offset = num,
					Length = num3,
					StrStart = num4,
					StrEnd = Math.Min(i, t.Length)
				});
				if (num2 == 127)
				{
					break;
				}
				int num5 = i + 2;
				if (num5 <= num)
				{
					break;
				}
				num = num5;
			}
			return list;
		}

		public static List<string> Strings(byte[] t, Rec r)
		{
			List<string> list = new List<string>();
			int num = r.StrStart;
			while (num < r.StrEnd && num < t.Length)
			{
				int i;
				for (i = num; i < r.StrEnd && t[i] != 0; i++)
				{
				}
				list.Add(Encoding.ASCII.GetString(t, num, i - num).Trim());
				num = i + 1;
			}
			return list;
		}

		public static List<ushort> Type39MaxPowerRaw(byte[] t)
		{
			List<ushort> list = new List<ushort>();
			foreach (Rec item in Parse(t))
			{
				if (item.Type == 39 && item.Length >= 14)
				{
					list.Add(BitConverter.ToUInt16(t, item.Offset + 12));
				}
			}
			return list;
		}
	}

	private static class WmiWatt
	{
		private const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

		private const int MaxClasses = 24;

		private static readonly Regex NumProp = new Regex("watt|rated|rating|maxpower|outputpower|adapterpower|poweroutput|powercapacity|acpower", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly Regex BadProp = new Regex("battery|design|full|remain|charge|voltage|current|cycle|temperature|status|state|time", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly Regex StrProp = new Regex("adapter|type|description|caption|rating|info|name|model|power", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly Regex WattStr = new Regex("(?<![\\d.])(\\d{2,3})\\s?W(?:att)?s?\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly object L = new object();

		private static readonly Dictionary<string, string[]> _names = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

		public static string[] ClassNames(string ns)
		{
			lock (L)
			{
				if (_names.TryGetValue(ns, out var value))
				{
					return value;
				}
				string[] array = null;
				try
				{
					ManagementScope managementScope = new ManagementScope(ns);
					managementScope.Connect();
					List<string> list = new List<string>();
					try
					{
						using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(managementScope, new ObjectQuery("SELECT * FROM meta_class"));
						managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(15L);
						using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
						foreach (ManagementBaseObject item2 in managementObjectCollection)
						{
							using (item2)
							{
								if (item2["__CLASS"] is string item)
								{
									list.Add(item);
								}
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("meta_class " + ns, ex);
					}
					array = list.ToArray();
				}
				catch (Exception ex2)
				{
					Diag.Silent("connect " + ns, ex2);
				}
				_names[ns] = array;
				return array;
			}
		}

		public static AcAdapter.Hit? Scan(string[] namespaces, string[] seeds, Regex classRx, Regex skipRx)
		{
			foreach (string ns in namespaces)
			{
				int num = 0;
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				string[] array;
				if (seeds != null)
				{
					array = seeds;
					foreach (string text in array)
					{
						if (!string.IsNullOrWhiteSpace(text) && hashSet.Add(text))
						{
							if (++num > 24)
							{
								break;
							}
							AcAdapter.Hit? result = ScanClass(ns, text);
							if (result.HasValue)
							{
								return result;
							}
						}
					}
				}
				string[] array2 = ClassNames(ns);
				if (array2 == null)
				{
					continue;
				}
				array = array2;
				foreach (string text2 in array)
				{
					if (!hashSet.Contains(text2) && classRx.IsMatch(text2) && (skipRx == null || !skipRx.IsMatch(text2)))
					{
						if (++num > 24)
						{
							break;
						}
						AcAdapter.Hit? result2 = ScanClass(ns, text2);
						if (result2.HasValue)
						{
							return result2;
						}
					}
				}
			}
			return null;
		}

		private static bool TryNum(object v, out double d)
		{
			d = 0.0;
			try
			{
				if (v is string s)
				{
					return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
				}
				d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
				return !double.IsNaN(d) && !double.IsInfinity(d);
			}
			catch (Exception ex)
			{
				Diag.Silent("Collector.Catch", ex);
				return false;
			}
		}

		private static AcAdapter.Hit? ScanClass(string ns, string cls)
		{
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(new ManagementScope(ns), new ObjectQuery("SELECT * FROM " + cls));
				managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(10L);
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementBaseObject item in managementObjectCollection)
				{
					using (item)
					{
						foreach (PropertyData property in item.Properties)
						{
							if (property.Value == null || property.IsArray)
							{
								continue;
							}
							string name = property.Name;
							string source = $"WMI {ns}:{cls}.{name}";
							double d;
							if (property.Value is string input)
							{
								if (!StrProp.IsMatch(name))
								{
									continue;
								}
								Match match = WattStr.Match(input);
								if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
								{
									double? num = AcAdapter.ToWatts(result);
									if (num.HasValue)
									{
										return new AcAdapter.Hit
										{
											Watts = num.Value,
											Source = source
										};
									}
								}
							}
							else if (NumProp.IsMatch(name) && !BadProp.IsMatch(name) && TryNum(property.Value, out d))
							{
								double? num2 = AcAdapter.ToWatts((name.EndsWith("mw", StringComparison.OrdinalIgnoreCase) || name.IndexOf("milliwatt", StringComparison.OrdinalIgnoreCase) >= 0) ? (d / 1000.0) : d);
								if (num2.HasValue)
								{
									return new AcAdapter.Hit
									{
										Watts = num2.Value,
										Source = source
									};
								}
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("scan " + ns + ":" + cls, ex);
			}
			return null;
		}
	}

	private static class DellProbe
	{
		private const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

		private static readonly Regex AdapterRx = new Regex("ac[\\s_-]*adapt|adapter|charger", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly Regex WattStr = new Regex("(?<![\\d.])(\\d{2,3})\\s?W(?:att)?s?\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly string[] RatedProps = new string[8] { "RatedMaxCapacity", "RatedPower", "MaxPower", "TotalOutputPower", "OutputPower", "PowerRating", "Wattage", "MaxConsumption" };

		private const string DcimNs = "root\\dcim\\sysman";

		private static Dictionary<string, object> PropsOf(ManagementBaseObject mo)
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
			foreach (PropertyData property in mo.Properties)
			{
				if (property.Value != null && !property.IsArray)
				{
					dictionary[property.Name] = property.Value;
				}
			}
			return dictionary;
		}

		private static bool Num(Dictionary<string, object> d, string key, out double v)
		{
			v = 0.0;
			if (!d.TryGetValue(key, out var value))
			{
				return false;
			}
			try
			{
				v = ((value is string s) ? double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture) : Convert.ToDouble(value, CultureInfo.InvariantCulture));
				return !double.IsNaN(v) && !double.IsInfinity(v);
			}
			catch (Exception ex)
			{
				Diag.Silent("Collector.Catch", ex);
				return false;
			}
		}

		private static double? DcimWatts(Dictionary<string, object> d, double v)
		{
			if (Num(d, "BaseUnits", out var v2) && (int)v2 == 7 && Num(d, "UnitModifier", out var v3) && v3 >= -6.0 && v3 <= 6.0)
			{
				v *= Math.Pow(10.0, v3);
			}
			return AcAdapter.ToWatts(v);
		}

		private static string TextOf(Dictionary<string, object> d)
		{
			StringBuilder stringBuilder = new StringBuilder();
			string[] array = new string[7] { "Name", "ElementName", "Description", "Caption", "DeviceID", "InstanceID", "SensorType" };
			foreach (string key in array)
			{
				if (d.TryGetValue(key, out var value) && value is string value2)
				{
					stringBuilder.Append(value2).Append(' ');
				}
			}
			return stringBuilder.ToString();
		}

		public static AcAdapter.Hit? ReadDcim()
		{
			foreach (string item in new List<string> { "DCIM_NumericSensor", "DCIM_PowerSupply" })
			{
				try
				{
					using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(new ManagementScope("root\\dcim\\sysman"), new ObjectQuery("SELECT * FROM " + item));
					managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(10L);
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					foreach (ManagementBaseObject item2 in managementObjectCollection)
					{
						using (item2)
						{
							Dictionary<string, object> d = PropsOf(item2);
							string input = TextOf(d);
							bool flag = AdapterRx.IsMatch(input) || AdapterRx.IsMatch(item);
							bool flag2 = item.IndexOf("PowerSupply", StringComparison.OrdinalIgnoreCase) >= 0 || Regex.IsMatch(input, "power[\\s_-]*suppl", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
							if (!flag && !flag2)
							{
								continue;
							}
							string[] ratedProps = RatedProps;
							foreach (string text in ratedProps)
							{
								if (Num(d, text, out var v))
								{
									double? num = DcimWatts(d, v);
									if (num.HasValue)
									{
										return new AcAdapter.Hit
										{
											Watts = num.Value,
											Source = $"WMI {"root\\dcim\\sysman"}:{item}.{text}"
										};
									}
								}
							}
							if (!flag)
							{
								continue;
							}
							Match match = WattStr.Match(input);
							if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
							{
								double? num2 = AcAdapter.ToWatts(result);
								if (num2.HasValue)
								{
									return new AcAdapter.Hit
									{
										Watts = num2.Value,
										Source = $"WMI {"root\\dcim\\sysman"}:{item}.Description"
									};
								}
							}
							if (Num(d, "BaseUnits", out var v2) && (int)v2 == 7 && Num(d, "CurrentReading", out var v3))
							{
								double? num3 = DcimWatts(d, v3);
								if (num3.HasValue)
								{
									return new AcAdapter.Hit
									{
										Watts = num3.Value,
										Source = $"WMI {"root\\dcim\\sysman"}:{item}.CurrentReading"
									};
								}
							}
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("DCIM " + item, ex);
				}
			}
			return null;
		}

		public static AcAdapter.Hit? ReadSmbiosStrings()
		{
			byte[] array = Smbios.Table();
			if (array == null)
			{
				return null;
			}
			foreach (Smbios.Rec item in Smbios.Parse(array))
			{
				if (item.Type != 11 && (item.Type < 128 || item.Type > 255))
				{
					continue;
				}
				foreach (string item2 in Smbios.Strings(array, item))
				{
					if (item2.Length == 0 || (!AdapterRx.IsMatch(item2) && !Regex.IsMatch(item2, "\\bAC\\b")))
					{
						continue;
					}
					Match match = WattStr.Match(item2);
					if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
					{
						double? num = AcAdapter.ToWatts(result);
						if (num.HasValue)
						{
							return new AcAdapter.Hit
							{
								Watts = num.Value,
								Source = $"SMBIOS Type {item.Type} (OEM string)"
							};
						}
					}
				}
			}
			return null;
		}
	}

	private static class AcAdapter
	{
		public struct Hit
		{
			public double Watts;

			public string Source;
		}

		private enum Vendor
		{
			Other,
			Dell,
			Lenovo,
			HP,
			Asus
		}

		private const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

		public const double MinW = 20.0;

		public const double MaxW = 330.0;

		private static readonly string[] GenericNs = new string[2] { "root\\wmi", "root\\dcim\\sysman" };

		private static readonly Regex GenericRx = new Regex("adapter|charger|ac_?power|acline|powersource|power_?supply", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		private static readonly Regex GenericSkip = new Regex("^(__|msndis|msft_|win32_|msstoragedriver|msacpi|wmimonitor|mspower_|msdeviceui|msnetwork|msvideo|batterystatic|batteryfull|batterystatus|batterycycle|batterytemp)|network|ndis|wlan|wifi|wireless|ethernet|display|video|graphics|bluetooth|scsi|storage|usb|hid|pnp|bus", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		public static double? ToWatts(double raw)
		{
			if (double.IsNaN(raw) || double.IsInfinity(raw) || raw <= 0.0)
			{
				return null;
			}
			double num = ((raw > 1000.0) ? (raw / 1000.0) : raw);
			if (!(num >= 20.0) || !(num <= 330.0))
			{
				return null;
			}
			return num;
		}

		public static Hit? Read(params string[] manufacturers)
		{
			try
			{
				Hit? result = ReadSmbiosType39();
				if (result.HasValue)
				{
					return result;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AC tier1", ex);
			}
			Vendor v = Vendor.Other;
			try
			{
				v = DetectVendor(manufacturers);
				Hit? result = ReadVendor(v);
				if (result.HasValue)
				{
					return result;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("AC tier2", ex2);
			}
			DebugDump(v);
			return null;
		}

		private static Hit? ReadSmbiosType39()
		{
			byte[] array = Smbios.Table();
			if (array == null)
			{
				return null;
			}
			double num = 0.0;
			foreach (ushort item in Smbios.Type39MaxPowerRaw(array))
			{
				if (item != 0 && item != 32768 && item != ushort.MaxValue)
				{
					double? num2 = ToWatts((int)item);
					if (num2.HasValue && num2.Value > num)
					{
						num = num2.Value;
					}
				}
			}
			if (!(num > 0.0))
			{
				return null;
			}
			return new Hit
			{
				Watts = num,
				Source = "SMBIOS Type 39 (Max Power Capacity)"
			};
		}

		private static Vendor DetectVendor(string[] names)
		{
			foreach (string text in names)
			{
				if (!string.IsNullOrWhiteSpace(text))
				{
					if (Regex.IsMatch(text, "dell|alienware", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
					{
						return Vendor.Dell;
					}
					if (Regex.IsMatch(text, "lenovo", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
					{
						return Vendor.Lenovo;
					}
					if (Regex.IsMatch(text, "(?<![a-z])hp(?![a-z])|hewlett", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
					{
						return Vendor.HP;
					}
					if (Regex.IsMatch(text, "asus", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant))
					{
						return Vendor.Asus;
					}
				}
			}
			return Vendor.Other;
		}

		private static Hit? ReadVendor(Vendor v)
		{
			switch (v)
			{
			case Vendor.Dell:
				try
				{
					Hit? result = DellProbe.ReadDcim();
					if (result.HasValue)
					{
						return result;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("Dell DCIM", ex);
				}
				try
				{
					Hit? result = DellProbe.ReadSmbiosStrings();
					if (result.HasValue)
					{
						return result;
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("Dell SMBIOS strings", ex2);
				}
				break;
			case Vendor.Lenovo:
			{
				Hit? result = WmiWatt.Scan(new string[1] { "root\\wmi" }, new string[2] { "Lenovo_PowerStatus", "Lenovo_Battery" }, new Regex("^lenovo_.*(power|batter|adapter|charg)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant), null);
				if (result.HasValue)
				{
					return result;
				}
				break;
			}
			case Vendor.HP:
			{
				Hit? result = WmiWatt.Scan(new string[2] { "root\\wmi", "root\\hp\\instrumentedbios" }, new string[2] { "HP_BiosSensor", "HP_Bio_Power" }, new Regex("^hp_.*(power|adapter|charg|sensor)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant), null);
				if (result.HasValue)
				{
					return result;
				}
				break;
			}
			case Vendor.Asus:
			{
				Hit? result = WmiWatt.Scan(new string[1] { "root\\wmi" }, new string[1] { "AsusAtkWmi" }, new Regex("^asusatkwmi", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant), null);
				if (result.HasValue)
				{
					return result;
				}
				break;
			}
			}
			return WmiWatt.Scan(GenericNs, new string[0], GenericRx, GenericSkip);
		}

		private static void DebugDump(Vendor v)
		{
			try
			{
				if (!(Environment.GetEnvironmentVariable("SYSINFO_AC_DEBUG") != "1"))
				{
					byte[] array = Smbios.Table();
					string value = ((array == null) ? "không có bảng SMBIOS" : string.Join(",", from x in Smbios.Type39MaxPowerRaw(array)
						select "0x" + x.ToString("X4")));
					string[] array2 = WmiWatt.ClassNames("root\\wmi");
					Diag.Log("AcProbe", "Info", $"Không đọc được công suất củ sạc. Hãng={v}; Type39 thô=[{value}]; root\\wmi: " + ((array2 == null) ? "không kết nối được" : string.Join(", ", array2.Where((string n) => GenericRx.IsMatch(n) && !GenericSkip.IsMatch(n)).Take(15))));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AC dump", ex);
			}
		}
	}

	private sealed class AdapterProbe
	{
		private readonly string _a;

		private readonly string _b;

		private int _state;

		private AcAdapter.Hit? _hit;

		public AdapterProbe(string a, string b)
		{
			_a = a;
			_b = b;
		}

		private void Run()
		{
			try
			{
				_hit = AcAdapter.Read(_a, _b);
			}
			catch (Exception ex)
			{
				Diag.Silent("Adapter probe", ex);
			}
			finally
			{
				Volatile.Write(ref _state, 2);
			}
		}

		public void RunNow()
		{
			if (Interlocked.CompareExchange(ref _state, 1, 0) == 0)
			{
				Run();
			}
		}

		public string Text(bool onAc)
		{
			if (!onAc)
			{
				return "Đang dùng pin";
			}
			if (Volatile.Read(in _state) == 2)
			{
				return AcAdapterText(onAc: true, _hit);
			}
			if (Interlocked.CompareExchange(ref _state, 1, 0) == 0)
			{
				Task.Run((Action)Run);
			}
			return "Đang cắm nguồn AC (đang dò công suất củ sạc...)";
		}

		public string Short(bool onAc)
		{
			if (!onAc || Volatile.Read(in _state) != 2 || !_hit.HasValue)
			{
				return "";
			}
			return " (" + N0(_hit.Value.Watts) + " W)";
		}
	}

	private const string AiSec = "1. Bộ xử lý AI chuyên dụng (NPU)";

	private const string GpuAiSec = "2. Tăng tốc AI trên Card đồ họa (GPU)";

	private const string CpuAiSec = "3. Tăng tốc AI trên CPU & Hệ sinh thái";

	private const string DeepSec = "Chi tiết kỹ thuật: CPUID, cache, xung từng nhân (dành cho người rành)";

	private const string SrcCpuid = "Phần cứng: CPUID (lệnh CPU) - đọc trực tiếp";

	private const string SrcGlpi = "Phần cứng: Windows GetLogicalProcessorInformationEx (bảng nhân / cache của CPU)";

	private const string SrcLhm = "Phần cứng: cảm biến CPU qua LibreHardwareMonitor (MSR / SMU) - thời gian thực";

	private static readonly (string[] main, string[] off, bool preferMain)[] CpuMergeGroups = new (string[], string[], bool)[10]
	{
		(new string[4] { "Tổng số lõi (nhân)", "Số P-core (lõi hiệu năng)", "Số E-core (lõi tiết kiệm điện)", "Kiểu nhân" }, new string[1] { "Số nhân (theo hãng)" }, true),
		(new string[1] { "Tổng số luồng" }, new string[1] { "Số luồng (theo hãng)" }, true),
		(new string[1] { "Xung nhịp cơ bản (Base)" }, new string[1] { "Xung cơ bản (Base)" }, true),
		(new string[1] { "Xung nhịp tối đa (Turbo Boost)" }, new string[2] { "Xung tối đa (Max Turbo Frequency)", "Xung tối đa (Max. Boost Clock)" }, true),
		(new string[4] { "Công suất mặc định (Default TDP)", "Giới hạn công suất tối đa (cTDP max)", "Công suất cơ bản (PL1 / Processor Base Power)", "Giới hạn công suất Turbo (PL2 / Max Turbo Power)" }, new string[4] { "Processor Base Power / TDP", "Maximum Turbo Power", "Default TDP", "AMD Configurable TDP (cTDP)" }, false),
		(new string[1] { "Nhiệt độ tối đa (TjMax)" }, new string[2] { "T junction (TjMax)", "Max. Operating Temperature (Tjmax)" }, true),
		(new string[3] { "Cache L1", "Cache L2", "Cache L3" }, new string[5] { "Cache", "Tổng cache L2", "Cache L1", "Cache L2", "Cache L3" }, true),
		(new string[1] { "Dòng / Thế hệ" }, new string[3] { "Dòng sản phẩm", "Tên mã (Code Name)", "Tên sản phẩm (theo hãng)" }, true),
		(new string[1] { "Phân khúc" }, new string[1] { "Phân khúc" }, true),
		(new string[1] { "Socket" }, new string[1] { "Socket (theo hãng)" }, true)
	};

	private static readonly HashSet<string> CpuIdentityFields = new HashSet<string> { "Tên đầy đủ", "Hãng sản xuất", "Dòng / Thế hệ", "Phân khúc", "Ngày ra mắt", "Tình trạng", "Tiến trình sản xuất (Lithography)", "Socket", "Socket (theo hãng)", "Thông số chính hãng" };

	internal const string NaOfficial = "N/A - hãng không công bố mục này trong dữ liệu chính thức";

	private const string SrcMsrTurbo = "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core)";

	private const string SrcMsrTurboAssumed = "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core) x BCLK 100 MHz (giả định)";

	private const string TipMmioLimit = "Số đọc từ MSR 0x610. Hãng máy có thể đặt thêm giới hạn qua MMIO (MCHBAR); CPU chạy theo số nhỏ hơn, nên mức thật có thể thấp hơn số này.";

	private const string SrcL0 = "Phần cứng: Intel Level Zero (driver đồ họa)";

	private const string SrcSmbiosMem = "Phần cứng: SMBIOS Type 16 (bo mạch máy này khai báo)";

	private const string SrcPl2Match = "Phần cứng: MSR 0x610 - PL2 máy này trùng số Intel công bố";

	private const string SrcIgpuMatch = "Phần cứng: Device ID PCI trùng mã Intel công bố cho CPU này";

	private const string SrcPciDev = "Phần cứng: mã PCI của GPU (PNPDeviceID)";

	private const string SrcMsrLimit = "Phần cứng: MSR 0x610 (PKG_POWER_LIMIT) - hãng máy đặt";

	private const string SrcMeasThreads = "Phần cứng: Windows (NumberOfLogicalProcessors) - hãng không công bố mục này";

	private const string SrcMeasCache = "Phần cứng: Windows (Win32_Processor / Win32_CacheMemory, cache L3) - hãng không công bố mục này";

	internal const string GoogleBtnVerify = "Tra cứu trên Google để đối chiếu thông số chuẩn";

	internal const string GoogleBtnLookup = "Tra cứu trên Google để đối chiếu thông số chuẩn";

	private static readonly Regex RxRamChannel = new Regex("(?:(?<![A-Z])(?:Controller|CTRL|MC|P)\\s*(\\d)\\s*[-_ ]?\\s*)?(?<![A-Z])CH(?:ANNEL)?\\s*[-_ ]?\\s*([A-H])(?![A-Z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly long SpdStartMs = Environment.TickCount64;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly List<InfoRow> _out = new List<InfoRow>();

	[ThreadStatic]
	private static List<InfoRow> _cur;

	private WmiObj _cs;

	private WmiObj _csp;

	private WmiObj _bios;

	private WmiObj _enc;

	private WmiObj _bb;

	private WmiObj _os;

	private WmiObj _arr;

	private List<WmiObj> _cpus;

	private List<WmiObj> _sticks;

	private List<WmiObj> _gpus;

	private List<WmiObj> _disks;

	private string _tag;

	private string _model;

	private string _cpuName;

	private string _firstType;

	private string _chassis;

	private long _totalRam;

	private readonly QuickSpecInfo _qs = new QuickSpecInfo();

	private readonly Dictionary<string, long> _vramReg = new Dictionary<string, long>();

	private static readonly Dictionary<int, string> MemType = new Dictionary<int, string>
	{
		[0] = "Unknown",
		[20] = "DDR",
		[21] = "DDR2",
		[22] = "DDR2 FB-DIMM",
		[24] = "DDR3",
		[26] = "DDR4",
		[27] = "LPDDR",
		[28] = "LPDDR2",
		[29] = "LPDDR3",
		[30] = "LPDDR4",
		[34] = "DDR5",
		[35] = "LPDDR5"
	};

	private static readonly Dictionary<int, string> FormMap = new Dictionary<int, string>
	{
		[8] = "DIMM",
		[12] = "SODIMM",
		[13] = "SRIMM",
		[14] = "SMD (hàn trên bo)",
		[21] = "BGA (hàn trên bo)",
		[22] = "FPBGA (hàn trên bo)",
		[23] = "LGA",
		[0] = "Không rõ"
	};

	private static readonly Dictionary<int, string> ChassisMap = new Dictionary<int, string>
	{
		[1] = "Khác",
		[2] = "Không rõ",
		[3] = "Desktop",
		[4] = "Desktop mỏng",
		[5] = "Pizza Box",
		[6] = "Mini Tower",
		[7] = "Tower",
		[8] = "Portable",
		[9] = "Laptop",
		[10] = "Notebook",
		[11] = "Handheld",
		[12] = "Docking Station",
		[13] = "All in One",
		[14] = "Sub Notebook",
		[15] = "Space-saving",
		[16] = "Lunch Box",
		[17] = "Main Server Chassis",
		[23] = "Rack Mount",
		[30] = "Tablet",
		[31] = "Convertible",
		[32] = "Detachable"
	};

	public static readonly string[] ForegroundSections = new string[6] { "Tổng quan", "CPU", "RAM", "Bo mạch/BIOS/GPU", "Chi tiết BIOS", "Pin" };

	private Action<int, int> _onProgress;

	private int _sectionsDone;

	private const bool ShowPanelKeyRow = false;

	private static readonly Dictionary<string, string> PanelMfg = new Dictionary<string, string>
	{
		["BOE"] = "BOE Technology",
		["LGD"] = "LG Display",
		["AUO"] = "AU Optronics",
		["SHP"] = "Sharp",
		["CMN"] = "Chi Mei / Innolux",
		["CMO"] = "Chi Mei / Innolux",
		["INX"] = "Innolux",
		["SDC"] = "Samsung Display",
		["CSO"] = "CSOT (TCL)",
		["IVO"] = "InfoVision",
		["HSD"] = "HannStar",
		["PAN"] = "Panasonic",
		["APP"] = "Apple",
		["DEL"] = "Dell",
		["SAM"] = "Samsung",
		["LEN"] = "Lenovo",
		["ACR"] = "Acer",
		["AUS"] = "ASUS",
		["HPN"] = "HP",
		["HWP"] = "HP",
		["GSM"] = "LG Electronics",
		["VSC"] = "ViewSonic",
		["BNQ"] = "BenQ",
		["MSI"] = "MSI",
		["AOC"] = "AOC",
		["PHL"] = "Philips",
		["NCP"] = "NEC"
	};

	private static readonly (string Code, double Inch)[] InchHints = new (string, double)[5]
	{
		("156", 15.6),
		("173", 17.3),
		("140", 14.0),
		("160", 16.0),
		("133", 13.3)
	};

	public const string NaDataset = "nafield";

	private static readonly HashSet<string> NaPages = new HashSet<string>(StringComparer.Ordinal) { "cpu", "gpu", "ram", "sto", "disp", "pwr", "mb", "ai" };

	private static readonly Regex RxPartOfDisk = new Regex("Disk\\s*#\\s*(\\d+)\\s*,\\s*Partition\\s*#\\s*\\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxLogicalLetter = new Regex("DeviceID=\"([A-Za-z]:)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private const string EstChargeBasis = "(ước tính theo tốc độ nạp hiện tại)";

	private const string EstDischargeBasis = "(ước tính theo mức xả hiện tại)";

	public static IReadOnlyList<RamModuleInfo> RamModules { get; private set; } = new RamModuleInfo[0];

	public static int RamSlotsTotal { get; private set; } = -1;

	public static bool RamSoldered { get; private set; }

	public static long RamOnboardBytes { get; private set; }

	public static string RamOnboardType { get; private set; } = "";

	public List<InfoRow> Rows => _out;

	public static QuickSpecInfo LastQuickSpecs { get; private set; } = new QuickSpecInfo();

	public static string[] BackgroundSectionNames => (from s in new Collector().Sections()
		where !ForegroundSections.Contains(s.Name)
		orderby s.Slow descending
		select s.Name).ToArray();

	public static IReadOnlyList<DiskDriveInfo> DiskDrives { get; private set; } = new DiskDriveInfo[0];

	private void CollectAi()
	{
		int? num = null;
		List<NpuDevice> list = AiHardware.FindNpus();
		List<DxAdapter> list2 = AiHardware.DxCoreAdapters();
		string text = AiHardware.CpuAiIsa();
		if (list.Count == 0)
		{
			string text2 = GuessWhyNoNpu();
			Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "NPU (Bộ xử lý AI chuyên dụng)", "Không có trên máy này   ·   " + text2);
			Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "Chuẩn Windows Copilot+ PC", "Không đạt (cần NPU chuyên dụng ≥ 40 TOPS)");
		}
		else
		{
			NpuDevice d = list.OrderByDescending((NpuDevice x) => x.Working).First();
			(int, int, int) tuple = NpuCatalog.ParsePci(d.DeviceId);
			DxAdapter dxAdapter = ((d.Luid != 0L) ? list2.FirstOrDefault((DxAdapter a) => a.Luid == d.Luid) : list2.FirstOrDefault((DxAdapter a) => NpuCatalog.IsNpuCandidate(a.Ml, a.Graphics, a.Compute, a.VendorId, a.DeviceId, a.Description)));
			int ven;
			if (tuple.Item1 != 0)
			{
				(ven, _, _) = tuple;
			}
			else
			{
				ven = dxAdapter?.VendorId ?? 0;
			}
			NpuArch npuArch = NpuCatalog.Identify(ven, (tuple.Item2 != 0) ? tuple.Item2 : (dxAdapter?.DeviceId ?? 0), d.Name);
			if (npuArch != null && npuArch.TopsMin > 0)
			{
				num = npuArch.TopsMin;
			}
			string text3 = (d.Working ? "Hoạt động tốt" : ("Đang lỗi: " + AiHardware.ErrorText(d.ErrorCode)));
			Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "NPU (Bộ xử lý AI chuyên dụng)", d.Name + "   —   " + text3, !d.Working, d.Working);
			if (npuArch != null)
			{
				Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "Kiến trúc & Sức tính toán AI", npuArch.Display + ((npuArch.TopsText.Length > 0) ? ("   ·   " + npuArch.TopsText + " (INT8)") : "") + (npuArch.CopilotPlus ? "   ·   Đạt chuẩn Copilot+ PC (≥ 40 TOPS)" : "   ·   Tăng tốc AI cục bộ (dưới ngưỡng 40 TOPS của Copilot+ PC)"));
				if (npuArch.Engines.Length > 0)
				{
					Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "Cấu trúc Nhân NPU & Khung AI", npuArch.Engines + "   ·   Chuẩn dữ liệu: " + npuArch.Precision + "   ·   Hỗ trợ: " + npuArch.Frameworks);
				}
			}
			List<string> list3 = new List<string>();
			if (d.DriverVersion.Length > 0)
			{
				list3.Add("Driver " + d.DriverVersion + ((d.DriverDate.Length > 0) ? (" (" + d.DriverDate + ")") : ""));
			}
			if (tuple.Item1 != 0)
			{
				list3.Add(string.Format(CultureInfo.InvariantCulture, "PCI VEN_{0:X4} · DEV_{1:X4}", tuple.Item1, tuple.Item2) + ((tuple.Item3 != 0) ? string.Format(CultureInfo.InvariantCulture, " · REV_{0:X2}", tuple.Item3) : ""));
			}
			if (dxAdapter != null && dxAdapter.SharedSystemMemory != 0)
			{
				list3.Add("Bộ nhớ chia sẻ tối đa " + NpuCatalog.Bytes(dxAdapter.SharedSystemMemory));
			}
			if (list3.Count > 0)
			{
				Put("ai", "1. Bộ xử lý AI chuyên dụng (NPU)", "cpu", "Driver & Thông số kỹ thuật NPU", string.Join("   ·   ", list3));
			}
			NpuDevice npuForClick = d;
			string value;
			if (AiHardware.LastNpuTest != null && AiHardware.LastNpuTest.Device?.DeviceId == d.DeviceId)
			{
				NpuTestResult lastNpuTest = AiHardware.LastNpuTest;
				value = NpuCatalog.Summarize(lastNpuTest.Checks).Title + ((lastNpuTest.DispatchLatencyUs > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Độ trễ lệnh: {0:0.0} µs ({1:N0} lệnh/s)", lastNpuTest.DispatchLatencyUs, lastNpuTest.CommandRateOps) : "") + ((lastNpuTest.SupportedDataTypes.Length > 0) ? (" · Tensor: " + lastNpuTest.SupportedDataTypes) : "") + "  ·  bấm để kiểm tra lại";
			}
			else
			{
				value = "\ud83d\udd0d Bấm để mở bảng kiểm tra 12 bước: PnP → Driver → DXCore → DirectX 12 → Đo độ trễ Fence (µs) & Bộ nhớ AI → DirectML Tensor";
			}
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "ai",
				Section = "1. Bộ xử lý AI chuyên dụng (NPU)",
				Icon = "cpu",
				Field = "Kiểm tra tổng thể & Đo hiệu năng NPU",
				Value = value,
				IsHighlight = true,
				ClickAction = () =>
				{
					Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
					{
						NpuTestWindow.ShowFor(Application.Current.MainWindow, npuForClick);
					}));
					return "Đã mở cửa sổ Kiểm tra tổng thể & Đo hiệu năng NPU";
				}
			});
			if (d.Working && d.Luid != 0L)
			{
				long luid = d.Luid;
				(_cur ?? _out).Add(new InfoRow
				{
					Page = "ai",
					Section = "1. Bộ xử lý AI chuyên dụng (NPU)",
					Icon = "cpu",
					Field = "Tải NPU (thời gian thực)",
					Value = "Đang đo...",
					Live = () =>
					{
						double? num2 = AiHardware.NpuLoad(luid);
						return (!num2.HasValue) ? "Windows chưa công bố tải NPU" : (Math.Round(num2.Value) + " %");
					}
				});
			}
		}
		List<GpuAiAdapterInfo> list4 = AiHardware.ListGpuAiAdapters();
		if (list4.Count == 0)
		{
			Put("ai", "2. Tăng tốc AI trên Card đồ họa (GPU)", "gpu", "Card đồ họa (GPU) cho AI", "Không tìm thấy GPU hỗ trợ DirectX Compute");
		}
		else
		{
			foreach (GpuAiAdapterInfo item in list4)
			{
				string text4 = ((list4.Count > 1) ? ("[" + (item.IsDiscrete ? "dGPU" : "iGPU") + "] ") : "");
				Put("ai", "2. Tăng tốc AI trên Card đồ họa (GPU)", item.IsDiscrete ? "dgpu" : "gpu", text4 + "Card đồ họa (GPU)", item.Name + "   (" + item.RoleText + ")", link: false, item.HasDedicatedAiCores);
				Put("ai", "2. Tăng tốc AI trên Card đồ họa (GPU)", item.IsDiscrete ? "dgpu" : "gpu", text4 + "Khả năng hỗ trợ AI của GPU", item.AiSupportSummary, item.InitialTier == GpuAiSupportTier.BasicShader, item.HasDedicatedAiCores);
				Put("ai", "2. Tăng tốc AI trên Card đồ họa (GPU)", item.IsDiscrete ? "dgpu" : "gpu", text4 + "Kiến trúc Nhân AI trên GPU", item.AiEngineName);
				Put("ai", "2. Tăng tốc AI trên Card đồ họa (GPU)", item.IsDiscrete ? "dgpu" : "gpu", text4 + "Bộ nhớ AI của GPU", item.IsDiscrete ? string.Format(CultureInfo.InvariantCulture, "VRAM riêng: {0:0.#} GB  ·  RAM chia sẻ thêm: {1:0.#} GB  (Tổng vùng nhớ AI: {2:0.#} GB)", item.VramGb, item.SharedGb, item.TotalAiMemGb) : string.Format(CultureInfo.InvariantCulture, "VRAM đặt trước: {0:0.#} GB  ·  RAM hệ thống chia sẻ tối đa: {1:0.#} GB (Unified Memory)", item.VramGb, item.SharedGb));
				string gName = item.Name;
				(_cur ?? _out).Add(new InfoRow
				{
					Page = "ai",
					Section = "2. Tăng tốc AI trên Card đồ họa (GPU)",
					Icon = (item.IsDiscrete ? "dgpu" : "gpu"),
					Field = text4 + "Kiểm tra & Đo hiệu năng AI của GPU",
					Value = ((AiHardware.LastGpuAiBench != null && string.Equals(AiHardware.LastGpuAiBench.Adapter?.Name, item.Name, StringComparison.OrdinalIgnoreCase)) ? (AiHardware.LastGpuAiBench.Summary + "  ·  bấm để xem / đo lại") : "⚡ Bấm để kiểm tra hỗ trợ AI phần cứng & đo thông lượng (~3 giây): INT8 (TOPS) + FP16 (TFLOPS) + FP32 + DirectML"),
					IsHighlight = true,
					ClickAction = () =>
					{
						Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
						{
							GpuAiBenchWindow.ShowFor(Application.Current.MainWindow, gName);
						}));
						return "Đã mở cửa sổ Kiểm tra & Đo hiệu năng AI của GPU";
					}
				});
			}
		}
		if (list2.Count > 0)
		{
			string value2 = string.Join("   ·   ", list2.Select((DxAdapter a) =>
			{
				string description = a.Description;
				string text7 = (NpuCatalog.IsNpuCandidate(a.Ml, a.Graphics, a.Compute, a.VendorId, a.DeviceId, a.Description) ? " [NPU]" : (a.Graphics ? " [GPU]" : " [ML]"));
				return description + text7;
			}));
			Put("ai", "3. Tăng tốc AI trên CPU & Hệ sinh thái", "cpu", "Windows ML / DirectML nhìn thấy", value2);
			string text5 = AiHardware.SystemDirectMlVersion();
			if (text5.Length > 0)
			{
				Put("ai", "3. Tăng tốc AI trên CPU & Hệ sinh thái", "cpu", "DirectML của Windows", text5 + "   (ứng dụng AI có thể kèm bản DirectML / ONNX Runtime mới hơn)", link: false, hi: false, "", "System32\\DirectML.dll");
			}
			if (list.Any((NpuDevice n) => n.Working) && !list2.Any((DxAdapter a) => NpuCatalog.IsNpuCandidate(a.Ml, a.Graphics, a.Compute, a.VendorId, a.DeviceId, a.Description)))
			{
				Put("ai", "3. Tăng tốc AI trên CPU & Hệ sinh thái", "cpu", "Phát hiện bất thường (DirectML)", "NPU có trong Device Manager nhưng DXCore không liệt kê adapter NPU nào — mở bài Kiểm tra tổng thể NPU để xem DXCore thực tế thấy gì", link: true);
			}
		}
		string text6 = AiHardware.DetectAiRuntimes();
		if (text6.Length > 0)
		{
			Put("ai", "3. Tăng tốc AI trên CPU & Hệ sinh thái", "cpu", "Thư viện Runtime AI sẵn có", text6);
		}
		Put("ai", "3. Tăng tốc AI trên CPU & Hệ sinh thái", "cpu", "Tập lệnh AI trên CPU", (text.Length > 0) ? text : "Chỉ tập lệnh cơ bản (không có VNNI / AMX)");
		string cpuNameForClick = _cpuName ?? "";
		int? npuTopsForClick = num;
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "ai",
			Section = "3. Tăng tốc AI trên CPU & Hệ sinh thái",
			Icon = "cpu",
			Field = "Đo tốc độ AI thực tế trên CPU",
			Value = ((AiHardware.LastBench != null) ? (AiHardware.LastBench.Summary + "  ·  bấm để đo lại") : "▶ Bấm để mở bảng đo (~3 giây): INT8 (mô hình lượng tử hóa) + FP32 (FMA) trên CPU của máy"),
			ClickAction = () =>
			{
				Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
				{
					AiBenchWindow.ShowFor(Application.Current.MainWindow, cpuNameForClick, npuTopsForClick);
				}));
				return "Đã mở cửa sổ đo tốc độ AI trên CPU";
			}
		});
	}

	private string GuessWhyNoNpu()
	{
		string text = (_cpuName ?? "").ToLowerInvariant();
		if (text.Contains("core ultra") || text.Contains("ryzen ai") || text.Contains("snapdragon x"))
		{
			return "CPU này VỐN CÓ NPU — kiểm tra BIOS (Intel VPU / AMD IPU = Enabled) và cài driver NPU từ trang hãng máy";
		}
		if (text.Contains("ryzen") && (text.Contains("7040") || text.Contains("7840") || text.Contains("7940") || text.Contains("8840") || text.Contains("8845") || text.Contains("8945")))
		{
			return "Dòng Ryzen 7040/8040 có Ryzen AI (XDNA) — kiểm tra BIOS (IPU) và cài driver AMD Ryzen AI";
		}
		if (text.Contains("i3-") || text.Contains("i5-") || text.Contains("i7-") || text.Contains("i9-"))
		{
			return "Dòng Intel Core i (thế hệ 14 trở về trước) chưa tích hợp NPU (Intel chỉ đưa NPU vào từ dòng Core Ultra)";
		}
		return "Dòng CPU này không tích hợp NPU; các tác vụ AI chạy trên GPU (DirectML / CUDA) hoặc CPU (AVX2 / VNNI)";
	}

	private void CpuDeepSection()
	{
		string text = CpuTopology.Signature();
		if (text.Length > 0)
		{
			PutSrc("Định danh CPUID", text, "Phần cứng: CPUID (lệnh CPU) - đọc trực tiếp");
		}
		List<CoreInfo> list = new List<CoreInfo>();
		List<CacheInstance> caches = new List<CacheInstance>();
		CpuTopology.Parse(CpuTopology.ReadRaw(), list, caches);
		if (list.Count > 0)
		{
			PutSrc("Cấu trúc nhân", CpuTopology.DescribeCores(list), "Phần cứng: Windows GetLogicalProcessorInformationEx (bảng nhân / cache của CPU)");
		}
		(int, int, string)[] array = new (int, int, string)[4]
		{
			(1, 2, "Cache L1 Data"),
			(1, 1, "Cache L1 Instruction"),
			(2, 0, "Cache L2"),
			(3, 0, "Cache L3")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(int, int, string) tuple = array[i];
			int item = tuple.Item1;
			int item2 = tuple.Item2;
			string item3 = tuple.Item3;
			string text2 = CpuTopology.Describe(caches, list, item, item2);
			if (text2.Length > 0)
			{
				PutSrc(item3 + " (chi tiết)", text2, "Phần cứng: Windows GetLogicalProcessorInformationEx (bảng nhân / cache của CPU)");
			}
		}
		string text3 = CpuTopology.InstructionSets();
		if (text3.Length > 0)
		{
			PutSrc("Tập lệnh (CPUID)", text3, "Phần cứng: CPUID (lệnh CPU) - đọc trực tiếp");
		}
		bool flag = App.Sensors?.IsStarted ?? false;
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "cpu",
			Section = "Chi tiết kỹ thuật: CPUID, cache, xung từng nhân (dành cho người rành)",
			Icon = "cpu",
			Field = "Xung từng loại nhân (thời gian thực)",
			Value = (flag ? "Đang đọc..." : LiveCoreClocks()),
			Source = "Phần cứng: cảm biến CPU qua LibreHardwareMonitor (MSR / SMU) - thời gian thực",
			Live = LiveCoreClocks
		});
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "cpu",
			Section = "Chi tiết kỹ thuật: CPUID, cache, xung từng nhân (dành cho người rành)",
			Icon = "cpu",
			Field = "Điện áp VID / Vcore (thời gian thực)",
			Value = (flag ? "Đang đọc..." : LiveCpuVolts()),
			Source = "Phần cứng: cảm biến CPU qua LibreHardwareMonitor (MSR / SMU) - thời gian thực",
			Live = LiveCpuVolts
		});
	}

	private void PutSrc(string field, string value, string src)
	{
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "cpu",
			Section = "Chi tiết kỹ thuật: CPUID, cache, xung từng nhân (dành cho người rành)",
			Icon = "cpu",
			Field = field,
			Value = value,
			Source = src
		});
	}

	private static SensorReading[] CpuSensors(SensorKind k)
	{
		try
		{
			return (App.Sensors?.Latest ?? new SensorReading[0]).Where((SensorReading r) => r != null && r.Kind == k && string.Equals(r.HardwareType, "Cpu", StringComparison.OrdinalIgnoreCase)).ToArray();
		}
		catch (Exception)
		{
			return new SensorReading[0];
		}
	}

	private static string Range(IEnumerable<double> v, string fmt, string unit)
	{
		double[] array = v.ToArray();
		if (array.Length == 0)
		{
			return "";
		}
		double num = array.Min();
		double num2 = array.Max();
		return ((Math.Abs(num2 - num) < 1E-09) ? num2.ToString(fmt, Inv) : (num.ToString(fmt, Inv) + " – " + num2.ToString(fmt, Inv))) + " " + unit;
	}

	private static string LiveCoreClocks()
	{
		SensorReading[] array = CpuSensors(SensorKind.Clock);
		if (array.Length == 0)
		{
			return "Chưa có số đo (bộ đọc cảm biến đang khởi động hoặc thiếu quyền Admin / driver PawnIO)";
		}
		List<double> list = (from r in array
			where IsCore(r) && (r.Name ?? "").IndexOf("P-Core", StringComparison.OrdinalIgnoreCase) >= 0
			select r.Value / 1000.0).ToList();
		List<double> list2 = (from r in array
			where IsCore(r) && (r.Name ?? "").IndexOf("E-Core", StringComparison.OrdinalIgnoreCase) >= 0
			select r.Value / 1000.0).ToList();
		List<string> list3 = new List<string>();
		if (list.Count > 0 || list2.Count > 0)
		{
			if (list.Count > 0)
			{
				list3.Add("P-core " + Range(list, "0.00", "GHz") + " (" + list.Count + " nhân)");
			}
			if (list2.Count > 0)
			{
				list3.Add("E-core " + Range(list2, "0.00", "GHz") + " (" + list2.Count + " nhân)");
			}
		}
		else
		{
			List<double> list4 = (from r in array.Where(IsCore)
				select r.Value / 1000.0).ToList();
			if (list4.Count > 0)
			{
				list3.Add(Range(list4, "0.00", "GHz") + " (" + list4.Count + " nhân)");
			}
		}
		SensorReading sensorReading = array.FirstOrDefault((SensorReading r) => (r.Name ?? "").IndexOf("Bus", StringComparison.OrdinalIgnoreCase) >= 0 && r.Value > 0.0);
		if (sensorReading != null)
		{
			list3.Add("BCLK " + sensorReading.Value.ToString("0.0", Inv) + " MHz");
		}
		if (list3.Count <= 0)
		{
			return "Chưa có số đo xung từng nhân";
		}
		return string.Join("   ·   ", list3);
		static bool IsCore(SensorReading r)
		{
			if ((r.Name ?? "").IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 && (r.Name ?? "").IndexOf("Max", StringComparison.OrdinalIgnoreCase) < 0 && (r.Name ?? "").IndexOf("Average", StringComparison.OrdinalIgnoreCase) < 0 && (r.Name ?? "").IndexOf("Effective", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return r.Value > 0.0;
			}
			return false;
		}
	}

	private static string LiveCpuVolts()
	{
		SensorReading[] source = CpuSensors(SensorKind.Voltage);
		List<double> list = (from r in source
			where (r.Name ?? "").IndexOf("VID", StringComparison.OrdinalIgnoreCase) >= 0 && r.Value > 0.2
			select r.Value).ToList();
		SensorReading sensorReading = source.FirstOrDefault((SensorReading r) => (r.Name ?? "").IndexOf("VID", StringComparison.OrdinalIgnoreCase) < 0 && (r.Name ?? "").IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 && r.Value > 0.2);
		List<string> list2 = new List<string>();
		if (list.Count > 0)
		{
			list2.Add("VID " + Range(list, "0.000", "V") + ((list.Count > 1) ? (" (" + list.Count + " nhân)") : ""));
		}
		if (sensorReading != null)
		{
			list2.Add("Vcore " + sensorReading.Value.ToString("0.000", Inv) + " V");
		}
		if (list2.Count <= 0)
		{
			return "CPU / bo mạch không công bố cảm biến điện áp (thường gặp trên laptop AMD và một số đời Intel)";
		}
		return string.Join("   ·   ", list2);
	}

	private static bool CpuRowIsNa(InfoRow r)
	{
		if (!string.IsNullOrWhiteSpace(r.Value))
		{
			return r.Value.StartsWith("N/A", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static int CpuRank(InfoRow r)
	{
		string text = r.Field ?? "";
		if (text.StartsWith("Kiến trúc", StringComparison.Ordinal) || text == "Processor ID" || text.Contains("giải mã CPUID") || text.StartsWith("Vi kiến trúc", StringComparison.Ordinal) || text == "Tập lệnh hỗ trợ" || text.StartsWith("Ảo hóa", StringComparison.Ordinal) || text.StartsWith("SLAT", StringComparison.Ordinal) || text.StartsWith("DEP", StringComparison.Ordinal))
		{
			return 9;
		}
		if (r.Icon == "gpu")
		{
			return 7;
		}
		if (CpuIdentityFields.Contains(text))
		{
			return 0;
		}
		if (text.Contains("nhân") || text.Contains("lõi") || text.Contains("luồng") || text.StartsWith("Siêu phân luồng", StringComparison.Ordinal))
		{
			return 1;
		}
		if (text.IndexOf("cache", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return 5;
		}
		switch (r.Icon)
		{
		case "clock":
			if (text.IndexOf("power", StringComparison.OrdinalIgnoreCase) < 0 && !text.Contains("TDP") && text.IndexOf("công suất", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return 2;
			}
			return 3;
		case "temp":
			return 4;
		case "ram":
			return 6;
		default:
			return 8;
		}
	}

	private void MergeCpuRows(int start, string sec)
	{
		List<InfoRow> list = _cur ?? _out;
		if (start < 0 || start >= list.Count)
		{
			return;
		}
		List<InfoRow> range = list.GetRange(start, list.Count - start);
		list.RemoveRange(start, list.Count - start);
		HashSet<InfoRow> drop = new HashSet<InfoRow>();
		foreach (InfoRow item2 in range)
		{
			if (item2.Icon == "search" && string.IsNullOrWhiteSpace(item2.Value))
			{
				drop.Add(item2);
			}
		}
		(string[], string[], bool)[] cpuMergeGroups = CpuMergeGroups;
		for (int i = 0; i < cpuMergeGroups.Length; i++)
		{
			(string[], string[], bool) tuple = cpuMergeGroups[i];
			string[] mainF = tuple.Item1;
			string[] offF = tuple.Item2;
			bool item = tuple.Item3;
			List<InfoRow> list2 = range.Where((InfoRow r) => !IsOff(r) && !drop.Contains(r) && mainF.Contains(r.Field)).ToList();
			List<InfoRow> list3 = range.Where((InfoRow r) => IsOff(r) && !drop.Contains(r) && offF.Contains(r.Field)).ToList();
			bool flag = list2.Any((InfoRow r) => !CpuRowIsNa(r));
			bool flag2 = list3.Any((InfoRow r) => !CpuRowIsNa(r));
			if (item ? (!flag & flag2) : flag2)
			{
				foreach (InfoRow item3 in list2)
				{
					drop.Add(item3);
				}
				continue;
			}
			foreach (InfoRow item4 in list3)
			{
				drop.Add(item4);
			}
		}
		foreach (InfoRow item5 in range)
		{
			if (IsOff(item5) && CpuRowIsNa(item5) && item5.Field != "Thông số chính hãng")
			{
				drop.Add(item5);
			}
		}
		List<InfoRow> list4 = new List<InfoRow>();
		foreach (InfoRow item6 in range)
		{
			if (!drop.Contains(item6))
			{
				if (IsOff(item6))
				{
					item6.Section = sec;
				}
				list4.Add(item6);
			}
		}
		list.AddRange(list4.OrderBy(CpuRank));
		bool IsOff(InfoRow r)
		{
			if (r.Section != sec && r.Section != null)
			{
				return r.Section.StartsWith("Thông số chính hãng", StringComparison.Ordinal);
			}
			return false;
		}
	}

	private static string GhzText(double? g)
	{
		if (!g.HasValue)
		{
			return "";
		}
		return g.Value.ToString("0.00", CultureInfo.InvariantCulture) + " GHz";
	}

	private void PutOfficial(string sec, string icon, string field, string value, CpuOfficialSpec off, string googleUrl, bool hi = false, string srcOverride = null, string aiCols = null)
	{
		value = (value ?? "").Trim();
		if (value.Length > 0)
		{
			bool flag = (aiCols != null && off.IsAi(aiCols.Split(','))) || (srcOverride == null && HwDbCache.IsEstimatedDataset("cpu"));
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "cpu",
				Section = sec,
				Icon = icon,
				Field = field,
				Value = (flag ? ("Phỏng đoán " + value) : value),
				IsHighlight = hi,
				State = "",
				Source = (flag ? "Web CA05 (Gemini AI) - hãng không công bố ô này, đã đối chiếu số đo từ máy" : (srcOverride ?? off.SourceLabel)),
				GoogleUrl = ((flag && InfoRow.IsSafeWebUrl(googleUrl)) ? googleUrl : null),
				GoogleButtonText = ((flag && InfoRow.IsSafeWebUrl(googleUrl)) ? "Tra cứu trên Google để đối chiếu thông số chuẩn" : null)
			});
		}
		else
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "cpu",
				Section = sec,
				Icon = icon,
				Field = field,
				Value = "N/A - hãng không công bố mục này trong dữ liệu chính thức",
				GoogleUrl = (InfoRow.IsSafeWebUrl(googleUrl) ? googleUrl : null),
				GoogleButtonText = (InfoRow.IsSafeWebUrl(googleUrl) ? "Tra cứu trên Google để đối chiếu thông số chuẩn" : null),
				State = "",
				Source = off.SourceLabel
			});
		}
	}

	private void ReportCpuGaps(string brand, CpuOfficialSpec off, CpuBaseByType meas, int maxMhz, int measThreads, string measL3, CpuMsrSpec msr)
	{
		try
		{
			List<string> list = new List<string>();
			bool flag = off.Int("PCores").GetValueOrDefault() > 0;
			if (flag)
			{
				if (!off.Dbl("PBaseGHz").HasValue && (meas == null || meas.PMhz <= 0))
				{
					list.Add("PBaseGHz");
				}
				if (off.Int("ECores").GetValueOrDefault() > 0 && !off.Dbl("EBaseGHz").HasValue && (meas == null || meas.EMhz <= 0))
				{
					list.Add("EBaseGHz");
				}
			}
			else if (!off.Dbl("BaseGHz").HasValue && !off.Dbl("PBaseGHz").HasValue && (meas == null || meas.PMhz <= 0))
			{
				list.Add("BaseGHz");
			}
			if (!off.Dbl("TurboGHz").HasValue && !off.Dbl("BurstGHz").HasValue && msr.PTurboMhz <= 0 && maxMhz < 400)
			{
				list.Add("TurboGHz");
			}
			if (!off.Int("BasePowerW").HasValue && msr.TdpW <= 0)
			{
				list.Add("BasePowerW");
			}
			if (!off.Int("Threads").HasValue && measThreads <= 0)
			{
				list.Add("Threads");
			}
			if (off["Cache"].Length == 0 && off["L3"].Length == 0 && string.IsNullOrWhiteSpace(measL3))
			{
				list.Add("Cache");
			}
			if (off["MemTypes"].Length == 0)
			{
				list.Add("MemTypes");
			}
			if (!off.Int("MaxMemGB").HasValue && (_arr?.L("MaxCapacityEx") ?? 0) <= 0)
			{
				list.Add("MaxMemGB");
			}
			if (list.Count == 0)
			{
				return;
			}
			List<string> list2 = new List<string> { "need " + string.Join(" ", list) };
			if (meas != null)
			{
				if (meas.PMhz > 0)
				{
					list2.Add((meas.Hybrid ? "pbase " : "base ") + meas.PMhz);
				}
				if (meas.EMhz > 0)
				{
					list2.Add("ebase " + meas.EMhz);
				}
			}
			if (maxMhz >= 400)
			{
				list2.Add("max " + maxMhz);
			}
			if (flag)
			{
				list2.Add(off["Cores"] + "c " + off["PCores"] + "P " + off["ECores"] + "E");
			}
			AppTelemetryService.ReportMissing("cpufield", CleanCpuName(brand), string.Join("|", list2));
		}
		catch (Exception ex)
		{
			Diag.Silent("CPU.ReportGaps", ex);
		}
	}

	private static string Join(params string[] parts)
	{
		return string.Join(", ", parts.Where((string p) => !string.IsNullOrWhiteSpace(p)));
	}

	private void PutCpuOfficialSpecs(int idx, string brand, CpuOfficialSpec off, CpuBaseByType meas = null, int biosBaseMhz = 0, int maxMhz = 0, int measThreads = 0, string measL3 = "", CpuMsrSpec msr = null)
	{
		string g = GoogleSpecUrl(brand);
		if (off == null)
		{
			string section = $"Thông số chính hãng (Intel ARK / AMD)  -  CPU #{idx}";
			string value = ((CpuOfficialDb.LoadError != null) ? ("N/A - không nạp được CSDL thông số chính hãng (" + CpuOfficialDb.LoadError + ")") : ("N/A - mẫu \"" + CleanCpuName(brand) + "\" không có trong dữ liệu Intel ARK / AMD Product Specs (" + CpuOfficialDb.Count.ToString("N0", CultureInfo.InvariantCulture) + " mẫu) - không suy đoán theo dòng tương tự"));
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "cpu",
				Section = section,
				Icon = "search",
				Field = "Thông số chính hãng",
				Value = value,
				GoogleUrl = g,
				GoogleButtonText = "Tra cứu trên Google để đối chiếu thông số chuẩn",
				State = "",
				Source = "CSDL CpuSpecs (Intel ARK + AMD)"
			});
			return;
		}
		string sec = $"Thông số chính hãng ({(off.IsAmd ? "AMD Product Specs" : "Intel ARK")})  -  CPU #{idx}";
		if (msr == null)
		{
			msr = new CpuMsrSpec();
		}
		ReportCpuGaps(brand, off, meas, maxMhz, measThreads, measL3, msr);
		bool isIntel = off.IsIntel;
		PutOfficial(sec, "cpu", "Tên sản phẩm (theo hãng)", off.Name, off, g, hi: true);
		PutOfficial(sec, "cpu", "Dòng sản phẩm", off.Family, off, g);
		PutOfficial(sec, "cpu", "Tên mã (Code Name)", off.Codename, off, g);
		PutOfficial(sec, "cpu", "Phân khúc", off.Segment, off, g);
		PutOfficial(sec, "cpu", "Ngày ra mắt", off.Launch, off, g);
		if (off.Status.Length > 0)
		{
			PutOfficial(sec, "cpu", "Tình trạng", off.Status, off, g);
		}
		PutOfficial(sec, "cpu", "Tiến trình sản xuất (Lithography)", off.Litho, off, g);
		int? num = off.Int("Cores");
		int? num2 = off.Int("PCores");
		int? num3 = off.Int("ECores");
		int? num4 = off.Int("LPECores");
		int? num5 = off.Int("Threads");
		string text;
		if (!num.HasValue)
		{
			text = "";
		}
		else
		{
			int? num6 = num;
			text = num6 + " nhân";
		}
		string text2 = text;
		if (num.HasValue && num2.HasValue && num3.GetValueOrDefault() + num4.GetValueOrDefault() > 0)
		{
			List<string> list = new List<string>();
			int? num6 = num2;
			list.Add(num6 + " P-core");
			List<string> list2 = list;
			if (num3.GetValueOrDefault() > 0)
			{
				num6 = num3;
				list2.Add(num6 + " E-core");
			}
			if (num4.GetValueOrDefault() > 0)
			{
				num6 = num4;
				list2.Add(num6 + " LP E-core");
			}
			text2 = text2 + "   (" + string.Join(" + ", list2) + ")";
		}
		PutOfficial(sec, "cpu", "Số nhân (theo hãng)", text2, off, g);
		string text3 = ((measThreads > 0) ? (measThreads + " luồng") : "");
		if (off.PreferMeasured(text3, "Threads"))
		{
			PutOfficial(sec, "cpu", "Số luồng (theo hãng)", text3, off, g, hi: false, "Phần cứng: Windows (NumberOfLogicalProcessors) - hãng không công bố mục này");
		}
		else
		{
			string sec2 = sec;
			string value2;
			if (!num5.HasValue)
			{
				value2 = "";
			}
			else
			{
				int? num6 = num5;
				value2 = num6 + " luồng";
			}
			PutOfficial(sec2, "cpu", "Số luồng (theo hãng)", value2, off, g, hi: false, null, "Threads");
		}
		double? g2 = off.Dbl("BaseGHz");
		double? num7 = off.Dbl("PBaseGHz");
		double? g3 = off.Dbl("EBaseGHz");
		double? g4 = off.Dbl("LPEBaseGHz");
		string text4 = ((!num7.HasValue && !g3.HasValue && !g4.HasValue) ? GhzText(g2) : Join(num7.HasValue ? ("P-core " + GhzText(num7)) : "", g3.HasValue ? ("E-core " + GhzText(g3)) : "", g4.HasValue ? ("LP E-core " + GhzText(g4)) : ""));
		string text5 = null;
		string text6 = null;
		if (text4.Length > 0 && meas != null && meas.PMhz > 0 && off.IsAi("BaseGHz", "PBaseGHz", "EBaseGHz") && (!g3.HasValue || meas.EMhz > 0))
		{
			double num8 = (num7 ?? g2.GetValueOrDefault()) * 1000.0;
			bool num9 = num8 > 0.0 && Math.Abs(num8 - (double)meas.PMhz) > 50.0;
			bool flag = g3.HasValue && meas.EMhz > 0 && Math.Abs(g3.Value * 1000.0 - (double)meas.EMhz) > 50.0;
			if (num9 | flag)
			{
				text6 = "Dữ liệu web ghi " + text4 + " - khác số đo thật trên máy này nên không dùng.";
			}
			text4 = "";
		}
		if (text4.Length == 0)
		{
			if (meas != null && meas.PMhz > 0)
			{
				text4 = (meas.Hybrid ? Join("P-core " + GhzText((double)meas.PMhz / 1000.0), (meas.EMhz > 0) ? ("E-core " + GhzText((double)meas.EMhz / 1000.0)) : "") : GhzText((double)meas.PMhz / 1000.0));
				text5 = (meas.FromAmdPstate ? "Đo từ CPU (MSR P-state P0) - hãng không công bố mục này" : "Đo từ CPU (CPUID 0x16) - hãng không công bố mục này");
			}
			else if (biosBaseMhz >= 300)
			{
				text4 = GhzText((double)biosBaseMhz / 1000.0);
				text5 = "Windows / BIOS khai báo (MaxClockSpeed) - hãng không công bố mục này";
			}
		}
		PutOfficial(sec, "clock", "Xung cơ bản (Base)", text4, off, g, hi: false, text5, (text5 != null) ? null : "BaseGHz,PBaseGHz,EBaseGHz,LPEBaseGHz");
		if (text6 != null)
		{
			InfoRow infoRow = (_cur ?? _out).LastOrDefault();
			if (infoRow != null && infoRow.Field == "Xung cơ bản (Base)")
			{
				infoRow.Tip = text6;
			}
		}
		double? g5 = off.Dbl("TurboGHz");
		double? g6 = off.Dbl("PTurboGHz");
		double? g7 = off.Dbl("ETurboGHz");
		double? g8 = off.Dbl("LPETurboGHz");
		double? g9 = off.Dbl("TBM3GHz");
		double? g10 = off.Dbl("AllCoreGHz");
		double? g11 = off.Dbl("BurstGHz");
		int num10 = ((msr.PTurboMhz > 0) ? msr.PTurboMhz : maxMhz);
		if (!off.IsAmd && num10 >= 400)
		{
			string value3 = GhzText((double)num10 / 1000.0);
			string src;
			if (msr.PTurboMhz <= 0)
			{
				src = "Phần cứng: CPUID 0x16";
			}
			else
			{
				src = (msr.BclkAssumed ? "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core) x BCLK 100 MHz (giả định)" : "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core)");
			}
			PutMeasured("clock", "Xung tối đa (Max Turbo Frequency)", value3, src, GhzText(g5));
		}
		else if (g5.HasValue || !g11.HasValue)
		{
			PutOfficial(sec, "clock", off.IsAmd ? "Xung tối đa (Max. Boost Clock)" : "Xung tối đa (Max Turbo Frequency)", GhzText(g5), off, g, hi: true, null, "TurboGHz");
		}
		if (g11.HasValue)
		{
			PutOfficial(sec, "clock", "Xung tối đa (Burst Frequency)", GhzText(g11), off, g, !g5.HasValue);
		}
		string official = Join(g6.HasValue ? ("P-core " + GhzText(g6)) : "", g7.HasValue ? ("E-core " + GhzText(g7)) : "", g8.HasValue ? ("LP E-core " + GhzText(g8)) : "");
		if (msr.PTurboMhz > 0 && msr.ETurboMhz > 0)
		{
			PutMeasured("clock", "Turbo theo loại nhân", Join("P-core " + GhzText((double)msr.PTurboMhz / 1000.0), "E-core " + GhzText((double)msr.ETurboMhz / 1000.0)), msr.BclkAssumed ? "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core) x BCLK 100 MHz (giả định)" : "Phần cứng: MSR 0x1AD (Turbo Ratio Limit, đọc riêng P-core / E-core)", official);
		}
		else if (g6.HasValue || g7.HasValue || g8.HasValue)
		{
			PutOfficial(sec, "clock", "Turbo theo loại nhân", Join(g6.HasValue ? ("P-core " + GhzText(g6)) : "", g7.HasValue ? ("E-core " + GhzText(g7)) : "", g8.HasValue ? ("LP E-core " + GhzText(g8)) : ""), off, g, hi: false, null, "PTurboGHz,ETurboGHz,LPETurboGHz");
		}
		if (g9.HasValue)
		{
			PutOfficial(sec, "clock", "Intel Turbo Boost Max 3.0", GhzText(g9), off, g);
		}
		if (g10.HasValue)
		{
			PutOfficial(sec, "clock", "All Core Boost", GhzText(g10), off, g);
		}
		if (isIntel)
		{
			if (off.PreferMeasured(measL3, "Cache"))
			{
				PutOfficial(sec, "cpu", "Cache", measL3, off, g, hi: false, "Phần cứng: Windows (Win32_Processor / Win32_CacheMemory, cache L3) - hãng không công bố mục này");
			}
			else
			{
				PutOfficial(sec, "cpu", "Cache", off["Cache"], off, g, hi: false, null, "Cache");
			}
			if (off["L2"].Length > 0)
			{
				PutOfficial(sec, "cpu", "Tổng cache L2", off["L2"], off, g);
			}
		}
		else
		{
			if (off["L1"].Length > 0)
			{
				PutOfficial(sec, "cpu", "Cache L1", off["L1"], off, g);
			}
			PutOfficial(sec, "cpu", "Cache L2", off["L2"], off, g);
			if (off.PreferMeasured(measL3, "L3"))
			{
				PutOfficial(sec, "cpu", "Cache L3", measL3, off, g, hi: false, "Phần cứng: Windows (Win32_Processor / Win32_CacheMemory, cache L3) - hãng không công bố mục này");
			}
			else
			{
				PutOfficial(sec, "cpu", "Cache L3", off["L3"], off, g, hi: false, null, "L3");
			}
		}
		int? num11 = off.Int("BasePowerW");
		int? num12 = off.Int("TurboPowerW");
		int? num13 = off.Int("MinAssuredW");
		if (isIntel)
		{
			if (msr.TdpW > 0)
			{
				string value4 = msr.TdpW + " W";
				string official2;
				if (!num11.HasValue)
				{
					official2 = "";
				}
				else
				{
					int? num6 = num11;
					official2 = num6 + " W";
				}
				PutMeasured("clock", "Processor Base Power / TDP", value4, "Phần cứng: MSR 0x614 (PKG_POWER_SKU)", official2);
			}
			else
			{
				string sec3 = sec;
				string value5;
				if (!num11.HasValue)
				{
					value5 = "";
				}
				else
				{
					int? num6 = num11;
					value5 = num6 + " W";
				}
				PutOfficial(sec3, "clock", "Processor Base Power / TDP", value5, off, g, hi: false, null, "BasePowerW");
			}
			if (num12.HasValue && msr.Pl2W > 0 && msr.Pl2W == num12.Value)
			{
				int? num6 = num12;
				PutMeasured("clock", "Maximum Turbo Power", num6 + " W", "Phần cứng: MSR 0x610 - PL2 máy này trùng số Intel công bố", "");
			}
			else if (num12.HasValue || num2.HasValue)
			{
				string sec4 = sec;
				string value6;
				if (!num12.HasValue)
				{
					value6 = "";
				}
				else
				{
					int? num6 = num12;
					value6 = num6 + " W";
				}
				PutOfficial(sec4, "clock", "Maximum Turbo Power", value6, off, g, hi: false, null, "TurboPowerW");
			}
			if (msr.Pl1W > 0)
			{
				PutLimit("PL1 máy này đang đặt", msr.Pl1W);
			}
			if (msr.Pl2W > 0)
			{
				PutLimit("PL2 máy này đang đặt", msr.Pl2W);
			}
			if (num13.HasValue)
			{
				string sec5 = sec;
				int? num6 = num13;
				PutOfficial(sec5, "clock", "Minimum Assured Power", num6 + " W", off, g);
			}
			if (off["cTDP"].Length > 0)
			{
				PutOfficial(sec, "clock", "Configurable TDP (cTDP)", off["cTDP"], off, g);
			}
		}
		else
		{
			string sec6 = sec;
			string value7;
			if (!num11.HasValue)
			{
				value7 = "";
			}
			else
			{
				int? num6 = num11;
				value7 = num6 + " W";
			}
			PutOfficial(sec6, "clock", "Default TDP", value7, off, g, hi: false, null, "BasePowerW");
			PutOfficial(sec, "clock", "AMD Configurable TDP (cTDP)", off["cTDP"], off, g);
		}
		int? num14 = off.Int("MaxOpC");
		int? num15 = off.Int("TCaseC");
		if (isIntel)
		{
			if (num14.HasValue)
			{
				string sec7 = sec;
				int? num6 = num14;
				PutOfficial(sec7, "temp", "Max Operating Temperature", num6 + " °C", off, g);
			}
			if (num15.HasValue)
			{
				string sec8 = sec;
				int? num6 = num15;
				PutOfficial(sec8, "temp", "T case", num6 + " °C", off, g);
			}
		}
		int? num16 = off.Int("MaxMemGB");
		int? num17 = off.Int("MemChannels");
		double? num18 = off.Dbl("MemBwGBs");
		PutOfficial(sec, "ram", "Loại RAM hỗ trợ", off["MemTypes"], off, g, hi: false, null, "MemTypes");
		long num19 = _arr?.L("MaxCapacityEx") ?? 0;
		if (num19 <= 0)
		{
			num19 = _arr?.L("MaxCapacity") ?? 0;
		}
		long num20 = _arr?.L("MemoryDevices") ?? 0;
		int num21 = ((num19 > 0) ? ((int)Math.Round((double)num19 / 1048576.0)) : 0);
		if (num21 >= 1 && num21 <= 16384)
		{
			string value8 = ((num20 > 0) ? $"{num21} GB ({num20} khe)" : (num21 + " GB"));
			string official3;
			if (!num16.HasValue)
			{
				official3 = "";
			}
			else
			{
				int? num6 = num16;
				official3 = num6 + " GB";
			}
			PutMeasured("ram", "Dung lượng RAM tối đa", value8, "Phần cứng: SMBIOS Type 16 (bo mạch máy này khai báo)", official3);
		}
		else
		{
			string sec9 = sec;
			string value9;
			if (!num16.HasValue)
			{
				value9 = "";
			}
			else
			{
				int? num6 = num16;
				value9 = num6 + " GB";
			}
			PutOfficial(sec9, "ram", "Dung lượng RAM tối đa", value9, off, g, hi: false, null, "MaxMemGB");
		}
		string sec10 = sec;
		string value10;
		if (!num17.HasValue)
		{
			value10 = "";
		}
		else
		{
			int? num6 = num17;
			value10 = num6 + " kênh";
		}
		PutOfficial(sec10, "ram", "Số kênh bộ nhớ tối đa", value10, off, g);
		if (num18.HasValue)
		{
			PutOfficial(sec, "ram", "Băng thông bộ nhớ tối đa", num18.Value.ToString("0.##", CultureInfo.InvariantCulture) + " GB/s", off, g);
		}
		int num22 = (int)(_arr?.L("MemoryErrorCorrection") ?? 0);
		if (num22 >= 3 && num22 <= 7)
		{
			PutMeasured("ram", "Hỗ trợ ECC", (num22 == 3) ? "Không - RAM đang chạy không có ECC" : "Có - RAM đang chạy có ECC", "Phần cứng: SMBIOS Type 16 (bo mạch máy này khai báo)", off["ECC"]);
		}
		else if (off["ECC"].Length > 0)
		{
			PutOfficial(sec, "ram", "Hỗ trợ ECC", off["ECC"], off, g);
		}
		if (off["IGpu"].Length > 0)
		{
			int? num23 = off.Int("IGpuBaseMHz");
			int? num24 = off.Int("IGpuMaxMHz");
			int? num25 = off.Int("IGpuEU");
			int? num26 = off.Int("IGpuXe");
			int? num27 = off.Int("IGpuCU");
			List<(int, int, int)> list3 = (isIntel ? (from x in _gpus ?? new List<WmiObj>()
				select NpuCatalog.ParsePci(x.S("PNPDeviceID")) into p
				where p.Ven == 32902 && p.Dev > 0
				select p).ToList() : null);
			int num28 = ((list3 != null && list3.Count == 1) ? list3[0].Item2 : 0);
			string text7 = ((off["IGpuDevId"].Length > 0) ? ("0x" + off["IGpuDevId"].Replace("0x", "").Replace("0X", "").ToUpperInvariant()) : "");
			if (num28 > 0 && text7 == $"0x{num28:X4}")
			{
				PutMeasured("gpu", "GPU tích hợp", off["IGpu"], "Phần cứng: Device ID PCI trùng mã Intel công bố cho CPU này", "");
			}
			else
			{
				PutOfficial(sec, "gpu", "GPU tích hợp", off["IGpu"], off, g);
			}
			IgpuL0Info igpuL0Info = null;
			if (num28 > 0)
			{
				try
				{
					igpuL0Info = LevelZeroNpu.ReadIntegratedGpu();
				}
				catch (Exception ex)
				{
					Diag.Silent("CpuOfficial.L0", ex);
				}
			}
			if (igpuL0Info != null && igpuL0Info.DeviceId != num28)
			{
				igpuL0Info = null;
			}
			if (num23.HasValue)
			{
				string sec11 = sec;
				int? num6 = num23;
				PutOfficial(sec11, "gpu", "Xung cơ bản GPU tích hợp", num6 + " MHz", off, g);
			}
			int? num29 = off.Int("IGpuBurstMHz");
			if (igpuL0Info != null && igpuL0Info.MaxClockMhz > 0)
			{
				string value11 = igpuL0Info.MaxClockMhz + " MHz";
				string official4;
				if (!num24.HasValue)
				{
					if (!num29.HasValue)
					{
						official4 = "";
					}
					else
					{
						int? num6 = num29;
						official4 = num6 + " MHz";
					}
				}
				else
				{
					int? num6 = num24;
					official4 = num6 + " MHz";
				}
				PutMeasured("gpu", "Xung tối đa GPU tích hợp", value11, "Phần cứng: Intel Level Zero (driver đồ họa)", official4);
			}
			else if (num24.HasValue || !num29.HasValue)
			{
				string sec12 = sec;
				string value12;
				if (!num24.HasValue)
				{
					value12 = "";
				}
				else
				{
					int? num6 = num24;
					value12 = num6 + " MHz";
				}
				PutOfficial(sec12, "gpu", "Xung tối đa GPU tích hợp", value12, off, g);
			}
			if (num29.HasValue)
			{
				string sec13 = sec;
				int? num6 = num29;
				PutOfficial(sec13, "gpu", "Graphics Burst Frequency", num6 + " MHz", off, g);
			}
			if (num25.HasValue && igpuL0Info != null && igpuL0Info.Eus > 0)
			{
				PutMeasured("gpu", "Execution Units (EU)", igpuL0Info.Eus.ToString(CultureInfo.InvariantCulture), "Phần cứng: Intel Level Zero (driver đồ họa)", num25.ToString());
			}
			else if (num25.HasValue)
			{
				PutOfficial(sec, "gpu", "Execution Units (EU)", num25.ToString(), off, g);
			}
			if (num26.HasValue && igpuL0Info != null && igpuL0Info.XeCores > 0)
			{
				PutMeasured("gpu", "Số Xe-core", igpuL0Info.XeCores.ToString(CultureInfo.InvariantCulture), "Phần cứng: Intel Level Zero (driver đồ họa)", num26.ToString());
			}
			else if (num26.HasValue)
			{
				PutOfficial(sec, "gpu", "Số Xe-core", num26.ToString(), off, g);
			}
			if (num27.HasValue)
			{
				PutOfficial(sec, "gpu", "Số nhân đồ họa (CU)", num27.ToString(), off, g);
			}
			if (num28 > 0)
			{
				PutMeasured("gpu", "Device ID GPU tích hợp", $"0x{num28:X4}", "Phần cứng: mã PCI của GPU (PNPDeviceID)", text7);
			}
			else if (off["IGpuDevId"].Length > 0)
			{
				PutOfficial(sec, "gpu", "Device ID GPU tích hợp", off["IGpuDevId"], off, g);
			}
		}
		int? num30 = off.Int("NpuTops");
		int? num31 = off.Int("GpuTops");
		int? num32 = off.Int("TotalTops");
		if (num30.HasValue || num31.HasValue || num32.HasValue)
		{
			string sec14 = sec;
			string value13;
			if (!num30.HasValue)
			{
				value13 = "";
			}
			else
			{
				int? num6 = num30;
				value13 = num6 + " TOPS";
			}
			PutOfficial(sec14, "cpu", "NPU (TOPS, Int8)", value13, off, g, hi: false, null, "NpuTops");
			if (num31.HasValue)
			{
				string sec15 = sec;
				int? num6 = num31;
				PutOfficial(sec15, "cpu", "GPU (TOPS, Int8)", num6 + " TOPS", off, g);
			}
			string sec16 = sec;
			string value14;
			if (!num32.HasValue)
			{
				value14 = "";
			}
			else
			{
				int? num6 = num32;
				value14 = num6 + " TOPS";
			}
			PutOfficial(sec16, "cpu", "Tổng hiệu năng AI (TOPS, Int8)", value14, off, g);
		}
		PutOfficial(sec, "cpu", "PCI Express", off["PcieRev"], off, g);
		int? num33 = off.Int("PcieLanes");
		string sec17 = sec;
		string value15;
		if (!num33.HasValue)
		{
			value15 = "";
		}
		else
		{
			int? num6 = num33;
			value15 = num6 + " lane";
		}
		PutOfficial(sec17, "cpu", "Số lane PCIe tối đa", value15, off, g);
		PutOfficial(sec, "cpu", "Socket (theo hãng)", off["Socket"], off, g);
		if (off["Unlocked"].Length > 0)
		{
			PutOfficial(sec, "cpu", "Mở khóa ép xung (Unlocked)", off["Unlocked"], off, g);
		}
		if (off["ISA"].Length > 0)
		{
			PutOfficial(sec, "cpu", "Tập lệnh mở rộng (theo hãng)", off["ISA"], off, g);
		}
		if (off.DirectUrl != null)
		{
			PutLink("cpu", sec, "Trang thông số chính hãng", "Mở " + (off.IsAmd ? "amd.com" : "Intel ARK") + ": " + off.Name, off.DirectUrl, off.IsAmd ? "amd.com" : "intel.com");
		}
		else if (off.IsAmd)
		{
			PutLink("cpu", sec, "Trang thông số chính hãng", "Mở bảng thông số AMD (amd.com/en/products/specifications/processors.html)", "https://www.amd.com/en/products/specifications/processors.html", "amd.com");
		}
		void PutLimit(string field, int w)
		{
			PutOfficial(sec, "clock", field, w + " W", off, g, hi: false, "Phần cứng: MSR 0x610 (PKG_POWER_LIMIT) - hãng máy đặt");
			InfoRow infoRow2 = (_cur ?? _out).LastOrDefault();
			if (infoRow2 != null && infoRow2.Field == field)
			{
				infoRow2.Tip = "Số đọc từ MSR 0x610. Hãng máy có thể đặt thêm giới hạn qua MMIO (MCHBAR); CPU chạy theo số nhỏ hơn, nên mức thật có thể thấp hơn số này.";
			}
		}
		void PutMeasured(string icon, string field, string text8, string srcOverride, string text9)
		{
			PutOfficial(sec, icon, field, text8, off, g, hi: false, srcOverride);
			InfoRow infoRow2 = (_cur ?? _out).LastOrDefault();
			if (infoRow2 != null && infoRow2.Field == field && text9.Length > 0 && text9 != text8)
			{
				infoRow2.Tip = $"Hãng công bố: {text9} - máy này đo được {text8}.";
			}
		}
	}

	private static string F0(double x)
	{
		return x.ToString("F0", Inv);
	}

	private static string FmtMhz(double mhz)
	{
		return F0(mhz) + " MHz   (" + (mhz / 1000.0).ToString("0.00", Inv) + " GHz)";
	}

	private static string FmtSpecTurbo(CpuSpecInfo s)
	{
		string text = g(s.MaxTurbo);
		if (s.PCoreTurbo.HasValue && s.ECoreTurbo.HasValue)
		{
			text = text + " (P-core: " + g(s.PCoreTurbo.Value) + ", E-core: " + g(s.ECoreTurbo.Value) + ")";
		}
		return text + " - Thông số công bố";
		static string g(double x)
		{
			return x.ToString("F2", Inv) + " GHz";
		}
	}

	private static string GoogleSpecUrl(string deviceName)
	{
		return SpecSearch.Cpu(deviceName);
	}

	private void PutGoogleButton(string page, string section, string icon, string field, string value, string url, string buttonText, string src)
	{
		if (InfoRow.IsSafeWebUrl(url))
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = section,
				Icon = icon,
				Field = field,
				Value = (value ?? "").Trim(),
				GoogleUrl = url,
				GoogleButtonText = buttonText,
				State = "",
				Source = src
			});
		}
	}

	private void AttachGoogleButton(string page, string field, string url, string buttonText)
	{
		if (InfoRow.IsSafeWebUrl(url))
		{
			InfoRow infoRow = (_cur ?? _out).FindLast((InfoRow x) => x.Page == page && x.Field == field);
			if (infoRow != null)
			{
				infoRow.GoogleUrl = url;
				infoRow.GoogleButtonText = buttonText;
			}
		}
	}

	private void PutLink(string page, string section, string field, string text, string url, string src)
	{
		if (InfoRow.IsSafeWebUrl(url))
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = section,
				Icon = "search",
				Field = field,
				Value = text,
				NavigateUrl = url,
				IsHyperlink = true,
				Source = src
			});
		}
	}

	private static string CleanCpuName(string name)
	{
		return Regex.Replace(Regex.Replace(name ?? "", "\\((?:R|TM)\\)|®|™|\\bCPU\\b|\\bProcessor\\b|@.*$|\\bwith\\s+Radeon.*$", "", RegexOptions.IgnoreCase), "\\s{2,}", " ").Trim();
	}

	internal static string IntelSearchTerm(string name)
	{
		string text = CleanCpuName(Regex.Replace(name ?? "", "\\b\\d+(?:st|nd|rd|th)\\s+Gen\\b", "", RegexOptions.IgnoreCase));
		Match match = Regex.Match(text, "\\bUltra\\s*[3579]\\s*(\\d{3}[A-Z]{0,2})\\b", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			return match.Groups[1].Value.ToUpperInvariant();
		}
		Match match2 = Regex.Match(text, "\\bi([3579])-(\\d{4,5}[A-Z]{0,2}\\d?)\\b", RegexOptions.IgnoreCase);
		if (match2.Success)
		{
			string text2 = match2.Groups[2].Value.ToUpperInvariant();
			if (text2.Length < 5 || !text2.StartsWith("14", StringComparison.Ordinal))
			{
				return "i" + match2.Groups[1].Value + "-" + text2;
			}
			return text2;
		}
		Match match3 = Regex.Match(text, "\\b(E\\d-\\d{4}\\s*v\\d|[EWX]-?\\d{4}[A-Z]?\\d?)\\b", RegexOptions.IgnoreCase);
		if (match3.Success)
		{
			return match3.Groups[1].Value.ToUpperInvariant();
		}
		Match match4 = Regex.Match(text, "\\b([NJG]\\d{3,4}[A-Z]?)\\b");
		if (match4.Success)
		{
			return match4.Groups[1].Value;
		}
		return text;
	}

	internal static string AmdSearchTerm(string name)
	{
		string input = CleanCpuName(name);
		Match match = Regex.Match(input, "(Ryzen\\s+Threadripper\\s+(?:PRO\\s+)?\\d{4}[A-Z]{0,2}|Ryzen(?:\\s+AI)?\\s+[3579]\\s+(?:PRO\\s+)?(?:HX\\s+)?[A-Z]?\\d{3,4}[A-Z0-9]{0,3}|Athlon(?:\\s+(?:Silver|Gold|PRO))?\\s+\\d{3,4}[A-Z]?|EPYC\\s+\\d{4}[A-Z]?\\d?)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return Regex.Replace(input, "^AMD\\s+", "", RegexOptions.IgnoreCase);
		}
		return Regex.Replace(match.Groups[1].Value, "\\s+", " ");
	}

	private static CpuSpecLink BuildSpecLink(string name, string manufacturer)
	{
		bool num = Regex.IsMatch(manufacturer ?? "", "(?i)intel") || Regex.IsMatch(name ?? "", "(?i)intel");
		bool flag = Regex.IsMatch(manufacturer ?? "", "(?i)amd") || Regex.IsMatch(name ?? "", "(?i)\\b(amd|ryzen|athlon|epyc)\\b");
		if (num)
		{
			string text = IntelSearchTerm(name);
			if (CpuSpecsDb.TryGetArkUrl(name, out var url))
			{
				return new CpuSpecLink
				{
					Site = "Intel ARK",
					Term = text,
					Domain = "ark.intel.com",
					Url = url,
					Direct = true
				};
			}
			return new CpuSpecLink
			{
				Site = "Intel ARK",
				Term = text,
				Domain = "ark.intel.com",
				Direct = false,
				Url = GoogleUrl("site:ark.intel.com \"" + text + "\"")
			};
		}
		if (flag)
		{
			string text2 = AmdSearchTerm(name);
			CpuOfficialSpec cpuOfficialSpec = CpuOfficialDb.Find(name);
			if (cpuOfficialSpec != null && cpuOfficialSpec.IsAmd && cpuOfficialSpec.DirectUrl != null)
			{
				return new CpuSpecLink
				{
					Site = "AMD Product Specs",
					Term = text2,
					Domain = "amd.com",
					Url = cpuOfficialSpec.DirectUrl,
					Direct = true
				};
			}
			return new CpuSpecLink
			{
				Site = "AMD Product Specs",
				Term = text2,
				Domain = "amd.com",
				Url = GoogleUrl("site:amd.com " + text2 + " specifications")
			};
		}
		string text3 = CleanCpuName(name);
		return new CpuSpecLink
		{
			Site = "Google",
			Term = text3,
			Domain = "google.com",
			Direct = true,
			Url = SpecSearch.Cpu(text3)
		};
	}

	private static string MicroArch(string vendor, int family, int model)
	{
		return HwLogic.MicroArch(vendor, family, model);
	}

	private static string CpuFeatures()
	{
		List<string> list = (from m in new (string, uint)[10]
			{
				("MMX", 3u),
				("SSE", 6u),
				("SSE2", 10u),
				("SSE3", 13u),
				("SSSE3", 36u),
				("SSE4.1", 37u),
				("SSE4.2", 38u),
				("AVX", 39u),
				("AVX2", 40u),
				("AVX-512F", 41u)
			}
			where Native.Feature(m.Item2)
			select m.Item1).ToList();
		if (System.Runtime.Intrinsics.X86.Aes.IsSupported)
		{
			list.Add("AES-NI");
		}
		if (Pclmulqdq.IsSupported)
		{
			list.Add("PCLMULQDQ");
		}
		if (Fma.IsSupported)
		{
			list.Add("FMA3");
		}
		if (Bmi1.IsSupported)
		{
			list.Add("BMI1");
		}
		if (Bmi2.IsSupported)
		{
			list.Add("BMI2");
		}
		if (Popcnt.IsSupported)
		{
			list.Add("POPCNT");
		}
		if (Lzcnt.IsSupported)
		{
			list.Add("LZCNT");
		}
		if (!X86Base.IsSupported && ArmBase.IsSupported)
		{
			list.Add("ARMv8");
			if (AdvSimd.IsSupported)
			{
				list.Add("NEON (AdvSIMD)");
			}
			if (System.Runtime.Intrinsics.Arm.Aes.IsSupported)
			{
				list.Add("AES");
			}
			if (Sha1.IsSupported)
			{
				list.Add("SHA1");
			}
			if (Sha256.IsSupported)
			{
				list.Add("SHA256");
			}
			if (Crc32.IsSupported)
			{
				list.Add("CRC32");
			}
			if (Dp.IsSupported)
			{
				list.Add("DotProd");
			}
		}
		return string.Join(", ", list);
	}

	private static string CpuGen(string name)
	{
		return HwLogic.CpuGen(name);
	}

	private static string FmtCache(long kb, int blocks)
	{
		if (kb <= 0)
		{
			return "";
		}
		string text = ((blocks > 0) ? (", " + blocks + " khối") : "");
		if (kb < 1024)
		{
			return N0(kb) + " KB" + ((blocks > 0) ? ("   (" + blocks + " khối)") : "");
		}
		double num = (double)kb / 1024.0;
		string text2 = ((Math.Abs(num - Math.Round(num)) < 0.005) ? N0(num) : num.ToString("0.##", Inv));
		return text2 + " MB   (" + N0(kb) + " KB" + text + ")";
	}

	private string CacheOf(List<WmiObj> caches, int lvl)
	{
		List<WmiObj> list = caches.Where((WmiObj x) => x.L("Level") == lvl).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		return FmtCache(list.Sum((WmiObj x) => x.L("InstalledSize")), list.Count);
	}

	private void PutBlankable(string page, string section, string icon, string field, string value, string src = null)
	{
		(_cur ?? _out).Add(new InfoRow
		{
			Page = page,
			Section = section,
			Icon = icon,
			Field = field,
			Value = (value ?? "").Trim(),
			State = "",
			Source = src
		});
	}

	private void Cpu()
	{
		List<WmiObj> caches = Wmi.Query("Win32_CacheMemory", "root\\cimv2", null, "CPU");
		CpuidFreq cpuidFreq = CpuFreq.ReadLeaf16();
		CpuBaseByType cpuBaseByType = CpuFreq.ReadBaseByCoreType();
		if (cpuBaseByType == null)
		{
			int num = CpuMsrSpecs.ReadAmdBaseMhz();
			if (num > 0)
			{
				cpuBaseByType = new CpuBaseByType
				{
					PMhz = num,
					FromAmdPstate = true
				};
			}
		}
		(int PCore, int ECore) tuple = CpuFreq.CoreTypeThreads();
		int item = tuple.PCore;
		int item2 = tuple.ECore;
		CpuMsrSpec msr = CpuMsrSpecs.Read(item, item2, cpuidFreq?.BusMhz ?? 0);
		int num2 = 0;
		foreach (WmiObj cpu in _cpus)
		{
			num2++;
			int count = (_cur ?? _out).Count;
			string text = cpu.S("Name");
			string text2 = $"CPU #{num2}  -  {text}";
			int num3 = (int)cpu.L("NumberOfCores");
			int num4 = (int)cpu.L("NumberOfLogicalProcessors");
			int num5 = (int)cpu.L("MaxClockSpeed");
			string text3 = CpuGen(text);
			int[] coreEfficiencyClasses = Native.GetCoreEfficiencyClasses(num4);
			bool flag = coreEfficiencyClasses != null && coreEfficiencyClasses.Max() > 0;
			CpuSpecLink cpuSpecLink = BuildSpecLink(text, cpu.S("Manufacturer"));
			string text4 = CleanCpuName(text);
			CpuOfficialSpec cpuOfficialSpec = CpuOfficialDb.Find(text);
			if (cpuOfficialSpec == null && !string.IsNullOrWhiteSpace(text))
			{
				AppTelemetryService.ReportMissing("cpu", text.Trim());
			}
			if (num2 == 1)
			{
				_qs.Cpu = QuickSpecs.ShortCpu(text);
				_qs.Cores = num3;
				_qs.Threads = num4;
			}
			Put("cpu", text2, "cpu", "Tên đầy đủ", text, link: true);
			Put("cpu", text2, "cpu", "Hãng sản xuất", cpu.S("Manufacturer"));
			if (cpuOfficialSpec != null && cpuOfficialSpec.Family.Length > 0)
			{
				Put("cpu", text2, "cpu", "Dòng / Thế hệ", cpuOfficialSpec.Family + ((cpuOfficialSpec.Codename.Length > 0) ? ("   (" + cpuOfficialSpec.Codename + ")") : ""), link: false, hi: false, "", "Phần cứng: CPUID / tên bộ xử lý");
			}
			else if (text3.Length > 0)
			{
				Put("cpu", text2, "cpu", "Dòng / Thế hệ", text3 + "   (giải mã theo quy tắc đặt tên của hãng)");
			}
			if (_enc?.Raw("ChassisTypes") is ushort[] array && array.Length != 0)
			{
				string text5;
				switch (array[0] & 0x7F)
				{
				default:
					text5 = "";
					break;
				case 3:
				case 4:
				case 5:
				case 6:
				case 7:
				case 13:
				case 15:
					text5 = "Desktop";
					break;
				case 8:
				case 9:
				case 10:
				case 11:
				case 14:
				case 30:
				case 31:
				case 32:
					text5 = "Mobile";
					break;
				}
				string text6 = text5;
				if (text6.Length > 0)
				{
					Put("cpu", text2, "cpu", "Phân khúc", text6, link: false, hi: false, "", "WMI Win32_SystemEnclosure");
				}
			}
			string text7 = cpu.S("SocketDesignation");
			if (Regex.IsMatch(text7, "^U\\dE\\d$", RegexOptions.IgnoreCase))
			{
				text7 += "   (mã BIOS khai báo - CPU laptop hàn trực tiếp lên main, không thay được)";
			}
			Put("cpu", text2, "cpu", "Socket", text7);
			Put("cpu", text2, "cpu", "Tổng số lõi (nhân)", num3 + " lõi");
			if (coreEfficiencyClasses != null)
			{
				if (flag)
				{
					int maxEf = coreEfficiencyClasses.Max();
					int num6 = coreEfficiencyClasses.Count((int x) => x < maxEf);
					Put("cpu", text2, "cpu", "Số P-core (lõi hiệu năng)", num3 - num6 + " lõi");
					Put("cpu", text2, "cpu", "Số E-core (lõi tiết kiệm điện)", num6 + " lõi");
				}
				else
				{
					Put("cpu", text2, "cpu", "Kiểu nhân", "Đồng nhất (không phải CPU lai P-core/E-core)");
				}
			}
			Put("cpu", text2, "cpu", "Tổng số luồng", num4 + " luồng");
			Put("cpu", text2, "cpu", "Siêu phân luồng (HT/SMT)", (num4 > num3) ? "Có - đang bật" : "Không / đang tắt");
			string text8;
			if (cpuBaseByType == null || cpuBaseByType.PMhz <= 0)
			{
				text8 = "";
			}
			else
			{
				text8 = (cpuBaseByType.Hybrid ? string.Join(", ", new string[2]
				{
					"P-core " + FmtMhz(cpuBaseByType.PMhz),
					(cpuBaseByType.EMhz > 0) ? ("E-core " + FmtMhz(cpuBaseByType.EMhz)) : ""
				}.Where((string x) => x.Length > 0)) : FmtMhz(cpuBaseByType.PMhz));
			}
			string text9;
			if (text8.Length <= 0)
			{
				text9 = ((num5 > 0) ? (FmtMhz(num5) + "   -   theo BIOS khai báo") : "");
			}
			else
			{
				text9 = (cpuBaseByType.FromAmdPstate ? (text8 + "   -   đo từ CPU (MSR P-state P0)") : (text8 + "   -   đo từ CPU (CPUID 0x16)"));
			}
			Collector collector = this;
			string section = text2;
			string value = text9;
			string src;
			if (cpuBaseByType == null || cpuBaseByType.PMhz <= 0)
			{
				src = "WMI Win32_Processor";
			}
			else
			{
				src = (cpuBaseByType.FromAmdPstate ? "MSR 0xC0010064 (AMD P-state P0)" : "CPUID leaf 0x16");
			}
			collector.Put("cpu", section, "clock", "Xung nhịp cơ bản (Base)", value, link: false, hi: false, "", src);
			bool isIntel = cpuSpecLink.Domain == "ark.intel.com";
			CpuSpecInfo cpuSpecs = CpuSpecsDb.GetCpuSpecs(text);
			string text10 = GoogleSpecUrl(text);
			bool flag2 = false;
			int mhz;
			string note;
			if (cpuidFreq != null && cpuidFreq.BaseMhz >= 400 && cpuidFreq.MaxMhz > cpuidFreq.BaseMhz && cpuidFreq.MaxMhz >= num5 && cpuidFreq.MaxMhz <= 7500)
			{
				if (num2 == 1)
				{
					_qs.TurboGhz = (double)cpuidFreq.MaxMhz / 1000.0;
				}
				Put("cpu", text2, "clock", "Xung nhịp tối đa (Turbo Boost)", FmtMhz(cpuidFreq.MaxMhz) + (flag ? "   (P-core)" : "") + "   -   đọc từ CPUID 0x16", link: false, hi: true, "", "CPUID leaf 0x16");
			}
			else if (TurboFallback.TryReadMsrMaxTurboMhz(isIntel, cpuidFreq?.BusMhz ?? 100, out mhz, out note) && mhz >= num5 && mhz <= 7500)
			{
				if (num2 == 1)
				{
					_qs.TurboGhz = (double)mhz / 1000.0;
				}
				Put("cpu", text2, "clock", "Xung nhịp tối đa (Turbo Boost)", FmtMhz(mhz) + (flag ? "   (P-core)" : "") + "   -   " + MeasuredText.MsrTurboSourceText(MeasuredText.BclkMeasured(cpuidFreq?.BusMhz)), link: false, hi: true, "", "MSR_TURBO_RATIO_LIMIT (0x1AD)");
			}
			else if (cpuSpecs != null && cpuSpecs.MaxTurbo * 1000.0 >= (double)num5)
			{
				string source = ((cpuOfficialSpec != null) ? cpuOfficialSpec.SourceLabel : (((cpuSpecs.Vendor == CpuVendor.Amd) ? "AMD Product Specs" : "Intel ARK") + " (danh mục nhập tay)"));
				flag2 = true;
				if (num2 == 1)
				{
					_qs.TurboGhz = cpuSpecs.MaxTurbo;
				}
				(_cur ?? _out).Add(new InfoRow
				{
					Page = "cpu",
					Section = text2,
					Icon = "clock",
					Field = "Xung nhịp tối đa (Turbo Boost)",
					Value = FmtSpecTurbo(cpuSpecs),
					GoogleUrl = text10,
					GoogleButtonText = "Tra cứu trên Google để đối chiếu thông số chuẩn",
					IsHighlight = true,
					State = "",
					Source = source
				});
			}
			else
			{
				int num7 = TurboFallback.ReadNtPowerMaxMhz(num5);
				if (num7 > 0)
				{
					if (num2 == 1)
					{
						_qs.TurboGhz = (double)num7 / 1000.0;
					}
					Put("cpu", text2, "clock", "Xung nhịp tối đa (Turbo Boost)", FmtMhz(num7) + "   -   Windows báo (CallNtPowerInformation), chưa đối chiếu được với hãng", link: false, hi: true, "", "powrprof!CallNtPowerInformation");
				}
				else
				{
					string text11 = (string.IsNullOrEmpty(note) ? "" : (" (MSR: " + note + ")"));
					Put("cpu", text2, "clock", "Xung nhịp tối đa (Turbo Boost)", "N/A - " + text4 + " chưa có trong cơ sở dữ liệu nội bộ và phần cứng không cho đọc" + text11);
				}
			}
			if (cpuSpecs != null && cpuSpecs.MaxTurbo * 1000.0 >= (double)num5)
			{
				string text12 = ((cpuOfficialSpec != null) ? cpuOfficialSpec.SourceLabel : (((cpuSpecs.Vendor == CpuVendor.Amd) ? "AMD Product Specs" : "Intel ARK") + " (danh mục nhập tay)"));
				if (cpuSpecs.Vendor == CpuVendor.Amd)
				{
					if (cpuSpecs.BasePower.HasValue)
					{
						Put("cpu", text2, "clock", "Công suất mặc định (Default TDP)", cpuSpecs.BasePower.Value + " W", link: false, hi: false, "", text12);
					}
					if (cpuSpecs.TurboPower.HasValue)
					{
						Put("cpu", text2, "clock", "Giới hạn công suất tối đa (cTDP max)", cpuSpecs.TurboPower.Value + " W", link: false, hi: false, "", text12 + " - hãng laptop có thể đặt khác");
					}
				}
				else
				{
					if (cpuSpecs.BasePower.HasValue)
					{
						Put("cpu", text2, "clock", "Công suất cơ bản (PL1 / Processor Base Power)", cpuSpecs.BasePower.Value + " W", link: false, hi: false, "", text12 + " - hãng laptop có thể đặt khác");
					}
					if (cpuSpecs.TurboPower.HasValue)
					{
						Put("cpu", text2, "clock", "Giới hạn công suất Turbo (PL2 / Max Turbo Power)", cpuSpecs.TurboPower.Value + " W", link: false, hi: false, "", text12 + " - hãng laptop có thể đặt khác");
					}
				}
			}
			if (cpuidFreq != null && cpuidFreq.BusMhz > 0)
			{
				Put("cpu", text2, "clock", "Bus tham chiếu (BCLK)", cpuidFreq.BusMhz + " MHz");
			}
			if (!flag2)
			{
				AttachGoogleButton("cpu", "Xung nhịp tối đa (Turbo Boost)", text10, "Tra cứu trên Google để đối chiếu thông số chuẩn");
			}
			Put("cpu", text2, "cpu", "Cache L1", CacheOf(caches, 3));
			Put("cpu", text2, "cpu", "Cache L2", (cpu.L("L2CacheSize") > 0) ? FmtCache(cpu.L("L2CacheSize"), 0) : CacheOf(caches, 4));
			string text13 = ((cpu.L("L3CacheSize") > 0) ? FmtCache(cpu.L("L3CacheSize"), 0) : CacheOf(caches, 5));
			Put("cpu", text2, "cpu", "Cache L3", text13);
			PutCpuOfficialSpecs(num2, text, cpuOfficialSpec, cpuBaseByType, num5, cpuidFreq?.MaxMhz ?? 0, num4, text13, msr);
			Dictionary<int, string> dictionary = new Dictionary<int, string>();
			dictionary[0] = "x86";
			dictionary[5] = "ARM";
			dictionary[9] = "x64";
			dictionary[12] = "ARM64";
			dictionary.TryGetValue((int)cpu.L("Architecture"), out var value2);
			Put("cpu", text2, "cpu", "Kiến trúc", value2);
			Put("cpu", text2, "cpu", "Processor ID", cpu.S("ProcessorId"));
			HwLogic.CpuSig cpuSig = HwLogic.DecodeSignature(cpu.S("ProcessorId"));
			if (cpuSig == null)
			{
				Diag.Log("CPU", "Info", "ProcessorId rỗng/ngắn - không giải mã được CPUID");
			}
			if (cpuSig != null)
			{
				Put("cpu", text2, "cpu", "CPUID signature (EAX, CPUID.1)", $"0x{cpuSig.Eax:X8}");
				Put("cpu", text2, "cpu", "Family (giải mã CPUID)", $"{cpuSig.Family}   (base={cpuSig.BaseFamily}, ext={cpuSig.ExtFamily})");
				Put("cpu", text2, "cpu", "Model (giải mã CPUID)", $"{cpuSig.Model}   (0x{cpuSig.Model:X}   -   base={cpuSig.BaseModel}, ext={cpuSig.ExtModel})");
				Put("cpu", text2, "cpu", "Stepping (giải mã CPUID)", cpuSig.Stepping.ToString());
				string text14 = MicroArch(cpu.S("Manufacturer"), cpuSig.Family, cpuSig.Model);
				if (text14.Length > 0)
				{
					Put("cpu", text2, "cpu", "Vi kiến trúc (tra theo Family/Model)", text14, link: false, hi: true);
				}
			}
			Put("cpu", text2, "cpu", "Tập lệnh hỗ trợ", CpuFeatures());
			bool flag3 = cpu.B("VirtualizationFirmwareEnabled") || Native.Feature(21u) || (_cs != null && _cs.B("HypervisorPresent"));
			Put("cpu", text2, "cpu", "Ảo hóa (VT-x / AMD-V)", flag3 ? "Đang bật" : "Tắt / không hỗ trợ");
			bool flag4 = _cs != null && _cs.B("HypervisorPresent");
			Collector collector2 = this;
			string section2 = text2;
			string value3;
			if (Native.Feature(20u))
			{
				value3 = "Có hỗ trợ";
			}
			else
			{
				value3 = (flag4 ? "Có hỗ trợ (đang dùng bởi Windows Hypervisor / VBS)" : "Không");
			}
			collector2.Put("cpu", section2, "cpu", "SLAT (EPT / NPT)", value3);
			Put("cpu", text2, "cpu", "DEP / NX", Native.Feature(12u) ? "Đang bật" : "Tắt");
			MergeCpuRows(count, text2);
			string section3 = text2 + "  ·  Thông số kỹ thuật thêm (dành cho người rành)";
			List<InfoRow> list = _cur ?? _out;
			for (int num8 = count; num8 < list.Count; num8++)
			{
				InfoRow infoRow = list[num8];
				if (infoRow.Page == "cpu" && infoRow.Section == text2 && Regex.IsMatch(infoRow.Field ?? "", "^(CPUID|Processor ID|Family|Model|Stepping|Revision|Kiến trúc|Vi kiến trúc|Tên mã|Tình trạng|Ngày ra mắt|Cache|Tổng cache|Tập lệnh|Bảo mật|DEP|SLAT|Ảo hóa|Configurable|cTDP|AMD Configurable|Minimum Assured|Intel Turbo Boost Max|Max\\.? Operating|T junction|Bus|Hệ số nhân|Xung nhịp hiện tại|Số khe|Loại socket|Bộ nhớ hỗ trợ|Loại RAM hỗ trợ|RAM tối đa|Kênh bộ nhớ|Băng thông|PCI Express|Số làn|NPU|GPU \\(TOPS|Tổng hiệu năng AI|Đồ họa tích hợp|Instruction|ISA)", RegexOptions.IgnoreCase))
				{
					infoRow.Section = section3;
				}
			}
			if (num2 == 1)
			{
				Safe("CPUID sâu", CpuDeepSection);
			}
		}
	}

	private static string RamVendor(WmiObj m)
	{
		return HwLogic.RamVendor(m.S("Manufacturer"), m.S("PartNumber"));
	}

	private static string RamTypeDetail(long td)
	{
		return HwLogic.RamTypeDetail(td);
	}

	private static string DimmDesc(WmiObj m)
	{
		MemType.TryGetValue((int)m.L("SMBIOSMemoryType"), out var value);
		if (string.IsNullOrEmpty(value))
		{
			value = "RAM";
		}
		long num = m.L("Speed");
		long num2 = ((m.L("ConfiguredClockSpeed") > 0) ? m.L("ConfiguredClockSpeed") : num);
		string text = $"{GB0(m.L("Capacity"))}  {value}-{num}";
		if (num2 > 0)
		{
			text += $"   |   đang chạy {num2} MT/s  (xung thật {N0((double)num2 / 2.0)} MHz)";
		}
		if (num > 0 && num2 > 0 && num2 < num)
		{
			text += $"   |   danh định {num} MT/s";
		}
		return text;
	}

	private static bool RamIsOnboard(WmiObj m)
	{
		return RamSlotMath.IsOnboardDevice((int)m.L("SMBIOSMemoryType"), (int)m.L("FormFactor"));
	}

	private static string RamKbToGb(double? kb)
	{
		if (!kb.HasValue || !(kb.Value > 0.0))
		{
			return "N/A";
		}
		return (kb.Value / 1048576.0).ToString("0.0", LanguageManager.Culture) + " GB";
	}

	private static string RamOnboardLine(long bytes, string type)
	{
		if (bytes > 0)
		{
			if (type.Length <= 0)
			{
				return GB0(bytes) + " hàn sẵn trên bo mạch";
			}
			return GB0(bytes) + " hàn sẵn trên bo mạch (" + type + ")";
		}
		return "";
	}

	private static bool RamIsSocket(WmiObj m)
	{
		int num = (int)m.L("FormFactor");
		if (!RamIsOnboard(m))
		{
			if (num != 8 && num != 12)
			{
				return num == 13;
			}
			return true;
		}
		return false;
	}

	private static string RamMountText(WmiObj m)
	{
		if (RamIsOnboard(m))
		{
			return "Onboard - hàn chết trên bo";
		}
		int num = (int)m.L("FormFactor");
		switch (num)
		{
		case 12:
			return "SODIMM - tháo rời";
		case 8:
			return "DIMM - tháo rời";
		case 13:
			return "SRIMM - tháo rời";
		default:
		{
			if (FormMap.TryGetValue(num, out var value))
			{
				return value;
			}
			goto case 0;
		}
		case 0:
			return "Không rõ dạng chân";
		}
	}

	private static string NatKey(string s)
	{
		return Regex.Replace(s ?? "", "\\d+", (Match x) => x.Value.PadLeft(8, '0'));
	}

	private void PutRamUpgradeLink(string page, string section)
	{
		string text = (Regex.IsMatch(_model ?? "", "(?i)O\\.E\\.M|Default|None|Not\\s*Specified|To be filled|System Product Name|System Serial") ? "" : (_model ?? "").Trim());
		string text2 = (Regex.IsMatch(_tag ?? "", "(?i)O\\.E\\.M|Default|None|Not\\s*Specified|To be filled|System Product Name|System Serial") ? "" : (_tag ?? "").Trim());
		if (text.Length != 0 || text2.Length != 0)
		{
			string url = SpecSearch.Url((text + " " + text2 + " ram memory upgrade slots max capacity form factor sodimm manual specs").Trim()) ?? "";
			PutLink(page, section, "Khả năng nâng cấp RAM", "Xem số khe, chuẩn RAM hỗ trợ & dung lượng tối đa", url, "google.com");
		}
	}

	private static string RamBrandShort(WmiObj m)
	{
		string text = RamVendor(m) ?? "";
		if (text.StartsWith("Không xác định", StringComparison.OrdinalIgnoreCase))
		{
			return "OEM";
		}
		text = Regex.Replace(text, "\\s*\\(.*$", "").Trim();
		if (text.Length != 0 && !text.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		return "OEM";
	}

	internal static List<string> RamChannelLabels(IEnumerable<WmiObj> sticks)
	{
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		int num = 0;
		foreach (WmiObj stick in sticks)
		{
			num++;
			string input = (stick.S("DeviceLocator") + " " + stick.S("BankLabel")).Trim();
			Match match = RxRamChannel.Match(input);
			if (!match.Success)
			{
				return null;
			}
			string text = match.Groups[2].Value.ToUpperInvariant();
			sortedSet.Add((match.Groups[1].Success && match.Groups[1].Value.Length > 0) ? (match.Groups[1].Value + "-" + text) : text);
		}
		if (num != 0)
		{
			return sortedSet.Select((string c) => "Channel " + c).ToList();
		}
		return null;
	}

	private static string RamSig(WmiObj m)
	{
		InlineArray14<object> buffer = default;
		buffer[0] = m.S("Manufacturer").Trim();
		buffer[1] = m.S("PartNumber").Trim();
		buffer[2] = m.L("Capacity");
		buffer[3] = m.L("Speed");
		buffer[4] = m.L("ConfiguredClockSpeed");
		buffer[5] = m.L("SMBIOSMemoryType");
		buffer[6] = m.L("FormFactor");
		buffer[7] = m.L("DataWidth");
		buffer[8] = m.L("TotalWidth");
		buffer[9] = m.L("Attributes") & 0xF;
		buffer[10] = m.L("ConfiguredVoltage");
		buffer[11] = m.L("MinVoltage");
		buffer[12] = m.L("MaxVoltage");
		buffer[13] = m.L("TypeDetail");
		return string.Join("|", (ReadOnlySpan<object?>)buffer);
	}

	private static List<RamGroup> RamGroups(IEnumerable<WmiObj> sticks)
	{
		Dictionary<string, RamGroup> dictionary = new Dictionary<string, RamGroup>();
		List<RamGroup> list = new List<RamGroup>();
		foreach (WmiObj item in from x in sticks
			where x.L("Capacity") > 0
			orderby NatKey(x.S("DeviceLocator"))
			select x)
		{
			string key = RamSig(item);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new RamGroup());
				list.Add(value);
			}
			value.Items.Add(item);
		}
		return list;
	}

	private static string RamLocator(WmiObj m)
	{
		string text = m.S("DeviceLocator");
		if (text.Length == 0)
		{
			text = m.S("BankLabel");
		}
		if (text.Length != 0)
		{
			return text;
		}
		return "không rõ vị trí";
	}

	private static string RamTypeName(WmiObj m)
	{
		MemType.TryGetValue((int)m.L("SMBIOSMemoryType"), out var value);
		if (!string.IsNullOrEmpty(value) && !(value == "Unknown"))
		{
			return value;
		}
		return "RAM";
	}

	private string RamGroupLine(RamGroup g)
	{
		WmiObj first = g.First;
		long num = ((first.L("ConfiguredClockSpeed") > 0) ? first.L("ConfiguredClockSpeed") : first.L("Speed"));
		return $"{g.Count} × {GB0(first.L("Capacity"))} {RamBrandShort(first)} {RamTypeName(first)}" + ((num > 0) ? $" - bus {num} MT/s" : "");
	}

	private static string RamLocatorList(RamGroup g, int max = 4)
	{
		List<string> list = g.Items.Select(RamLocator).ToList();
		if (list.Count > 1 && list.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
		{
			return $"{list[0]} ×{list.Count}";
		}
		if (list.Count > max)
		{
			return string.Join(", ", list.Take(max - 1)) + $" +{list.Count - (max - 1)} khe khác";
		}
		return string.Join(", ", list);
	}

	private void PutRamSlotSummary(string sec, long slots, int arrayCount, int used, bool soldered, int nOnboard = 0, string onboardText = "")
	{
		if (used > 0 && nOnboard >= used)
		{
			Put("ram", sec, "ram", "Tổng số khe RAM", "Không có khe rời" + ((onboardText.Length > 0) ? ("  -  " + onboardText) : "") + "  -  không nâng cấp được", link: false, hi: true, "", "SMBIOS Type 16 + Type 17 (Win32_PhysicalMemoryArray / Win32_PhysicalMemory)");
		}
		else if (nOnboard > 0 && arrayCount > 0 && slots >= used)
		{
			long num = slots - nOnboard;
			long num2 = used - nOnboard;
			long num3 = Math.Max(0L, num - num2);
			string value = ((num > 0 && num <= 16) ? (new string('■', (int)num2) + new string('□', (int)num3) + "   ") : "");
			string text = $"{value}{num} khe  -  đã cắm {num2}, trống {num3}";
			if (num3 > 0)
			{
				text += "  -  còn trống, có thể nâng cấp";
			}
			if (onboardText.Length > 0)
			{
				text = text + "  -  " + onboardText;
			}
			Put("ram", sec, "ram", "Tổng số khe RAM", text, link: false, hi: true, "", "SMBIOS Type 16 + Type 17 (Win32_PhysicalMemoryArray / Win32_PhysicalMemory)");
			if (num3 > 0)
			{
				SetLastState("Ok");
			}
		}
		else if (arrayCount == 0 || slots <= 0)
		{
			Put("ram", sec, "ram", "Tổng số khe RAM", "N/A - SMBIOS không công bố số khe vật lý (không suy đoán từ số thanh đang cắm)", link: false, hi: true, "", "SMBIOS Type 16 + Type 17 (Win32_PhysicalMemoryArray / Win32_PhysicalMemory)");
		}
		else if (slots < used)
		{
			Put("ram", sec, "ram", "Tổng số khe RAM", $"N/A - SMBIOS mâu thuẫn (khai báo {slots} khe nhưng có {used} thanh) - dữ liệu BIOS không đáng tin", link: false, hi: true, "", "SMBIOS Type 16 + Type 17 (Win32_PhysicalMemoryArray / Win32_PhysicalMemory)");
			SetLastState("Warn");
		}
		else
		{
			long num4 = slots - used;
			string value2 = ((slots <= 16) ? (new string('■', used) + new string('□', (int)num4) + "   ") : "");
			string text2 = $"{value2}{slots} khe  -  đã cắm {used}, trống {num4}";
			if (num4 > 0)
			{
				text2 += (soldered ? "  -  RAM hàn chết trên bo, không có khe rời để nâng cấp" : "  -  còn trống, có thể nâng cấp");
			}
			Put("ram", sec, "ram", "Tổng số khe RAM", text2, link: false, hi: true, "", "SMBIOS Type 16 + Type 17 (Win32_PhysicalMemoryArray / Win32_PhysicalMemory)");
			if (num4 > 0 && !soldered)
			{
				SetLastState("Ok");
			}
		}
	}

	private void Ram()
	{
		WmiObj os = _os;
		List<RamGroup> source = RamGroups(_sticks);
		List<WmiObj> list = source.SelectMany((RamGroup g) => g.Items).ToList();
		int count = list.Count;
		Put("ram", "Tổng quan bộ nhớ", "ram", "Tổng dung lượng", GB0(_totalRam), link: true);
		Put("ram", "Tổng quan bộ nhớ", "ram", "Windows dùng được", RamKbToGb(os?.D("TotalVisibleMemorySize")));
		bool flag = false;
		string text = "";
		if (count > 0)
		{
			try
			{
				RamSmBios.RamSystemInfo ramSystemInfo = RamSmBiosWindows.ReadSystemInfo();
				if (ramSystemInfo != null && ramSystemInfo.Source == "SMBIOS" && ramSystemInfo.Modules.Count > 0)
				{
					flag = ramSystemInfo.Modules.All((RamSmBios.RamModuleInfo x) => RamSlotMath.IsOnboardDevice(0, 0, x.FormFactor, x.Type));
					text = ramSystemInfo.MainType();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Collector.RamRawSmbios", ex);
			}
		}
		bool flag2 = RamSlotMath.AllNonRemovable(list.Select((WmiObj m) => (m.Has("Removable") ? new bool?(m.B("Removable")) : ((bool?)null), (int)m.L("FormFactor"))));
		bool allOnboard = count > 0 && (flag | flag2);
		List<WmiObj> list2 = list.Where(Ob).ToList();
		long num = list2.Sum((WmiObj m) => m.L("Capacity"));
		string text2 = "";
		if (list2.Count > 0)
		{
			text2 = RamTypeName(list2[0]);
			if (!text2.StartsWith("LPDDR", StringComparison.OrdinalIgnoreCase) && text.StartsWith("LPDDR", StringComparison.OrdinalIgnoreCase))
			{
				text2 = text;
			}
			if (text2 == "RAM")
			{
				text2 = text;
			}
		}
		string text3 = RamOnboardLine(num, text2);
		string value;
		if (count == 0)
		{
			value = "Không xác định";
		}
		else
		{
			List<string> list3 = new List<string>();
			if (list2.Count > 0)
			{
				WmiObj wmiObj = list2[0];
				long num2 = ((wmiObj.L("ConfiguredClockSpeed") > 0) ? wmiObj.L("ConfiguredClockSpeed") : wmiObj.L("Speed"));
				list3.Add(text3 + ((num2 > 0) ? $" - bus {num2} MT/s" : ""));
			}
			list3.AddRange(source.Where((RamGroup g) => !Ob(g.First)).Select(RamGroupLine));
			value = string.Join("   +   ", list3);
		}
		Put("ram", "Tổng quan bộ nhớ", "ram", "Cấu hình RAM", value, link: false, hi: true, "", "SMBIOS Type 17 (Win32_PhysicalMemory)");
		List<WmiObj> list4 = (from a in Wmi.Query("Win32_PhysicalMemoryArray", "root\\cimv2", null, "RAM")
			where a.L("Use") == 3
			select a).ToList();
		long num3 = list4.Sum((WmiObj a) => a.L("MemoryDevices"));
		int count2 = list2.Count;
		bool flag3 = count > 0 && count2 == count;
		PutRamSlotSummary("Tổng quan bộ nhớ", num3, list4.Count, count, flag3, count2, text3);
		int num4 = Enumerable.Count(list, (WmiObj m) => !Ob(m) && RamIsSocket(m));
		string value2;
		if (count > 0 && count2 == count)
		{
			value2 = "Hàn chết bo mạch (Onboard / LPDDR - Không nâng cấp được)";
		}
		else if (count > 0 && num4 == count)
		{
			value2 = (list.All((WmiObj m) => m.L("FormFactor") == 12) ? "Cắm rời (SODIMM - Nâng cấp được)" : "Cắm rời (DIMM - Nâng cấp được)");
		}
		else
		{
			value2 = ((count2 <= 0 || num4 <= 0) ? "Không xác định (BIOS không khai báo FormFactor)" : "Hỗn hợp (một phần Onboard hàn chết, một phần cắm rời SODIMM/DIMM)");
		}
		Put("ram", "Tổng quan bộ nhớ", "ram", "Kiểu cắm / Khả năng nâng cấp", value2, link: false, hi: true, "", "SMBIOS Type 17 (Win32_PhysicalMemory) FormFactor");
		PutRamUpgradeLink("ram", "Tổng quan bộ nhớ");
		List<string> list5 = RamChannelLabels(list);
		if (list5 != null && list5.Count > 0)
		{
			Put("ram", "Tổng quan bộ nhớ", "ram", "Kênh bộ nhớ (theo nhãn SMBIOS)", $"{list5.Count} kênh có RAM: {string.Join(", ", list5)}", link: false, hi: true, "", "SMBIOS Type 17 (Win32_PhysicalMemory) DeviceLocator / BankLabel");
		}
		else
		{
			Put("ram", "Tổng quan bộ nhớ", "ram", "Kênh bộ nhớ (theo nhãn SMBIOS)", "N/A - BIOS không ghi nhãn kênh (Channel) cho khe RAM; Windows không công bố chế độ Single/Dual-channel - xem CPU-Z (tab Memory) hoặc HWiNFO", link: false, hi: false, "", "SMBIOS Type 17 (Win32_PhysicalMemory)");
			AttachGoogleButton("ram", "Kênh bộ nhớ (theo nhãn SMBIOS)", GoogleUrl((_model + " memory channel dual channel specifications").Trim()), "Tra cứu trên Google để đối chiếu thông số chuẩn");
		}
		CpuOfficialSpec cpuOfficialSpec = ((_cpus.Count > 0) ? CpuOfficialDb.Find(_cpus[0].S("Name")) : null);
		string url = GoogleSpecUrl((_cpus.Count > 0) ? _cpus[0].S("Name") : "");
		List<string> list6 = new List<string>();
		if (cpuOfficialSpec != null)
		{
			int? num5 = (cpuOfficialSpec.IsAi("MaxMemGB") ? ((int?)null) : cpuOfficialSpec.Int("MaxMemGB"));
			int? num6 = cpuOfficialSpec.Int("MemChannels");
			double? num7 = cpuOfficialSpec.Dbl("MemBwGBs");
			if (!cpuOfficialSpec.IsAi("MemTypes") && !string.IsNullOrWhiteSpace(cpuOfficialSpec["MemTypes"]))
			{
				list6.Add(cpuOfficialSpec["MemTypes"].Trim());
			}
			if (num5.HasValue)
			{
				int? num8 = num5;
				list6.Add("tối đa " + num8 + " GB");
			}
			if (num6.HasValue)
			{
				int? num8 = num6;
				list6.Add(num8 + " kênh");
			}
			if (num7.HasValue)
			{
				list6.Add(num7.Value.ToString("0.##", Inv) + " GB/s");
			}
		}
		if (list6.Count > 0)
		{
			Put("ram", "Tổng quan bộ nhớ", "ram", "Giới hạn bộ nhớ của CPU (theo hãng)", string.Join("  ·  ", list6), link: false, hi: false, "", cpuOfficialSpec.SourceLabel);
		}
		else
		{
			Put("ram", "Tổng quan bộ nhớ", "ram", "Giới hạn bộ nhớ của CPU (theo hãng)", "N/A - CPU không có trong dữ liệu Intel ARK / AMD Product Specs", link: false, hi: false, "", (cpuOfficialSpec != null) ? cpuOfficialSpec.SourceLabel : "CSDL CpuSpecs (Intel ARK + AMD)");
		}
		AttachGoogleButton("ram", "Giới hạn bộ nhớ của CPU (theo hãng)", url, "Tra cứu trên Google để đối chiếu thông số chuẩn");
		Put("ram", "Tổng quan bộ nhớ", "ram", "Bộ nhớ ảo tối đa (RAM + Page file)", RamKbToGb(os?.D("TotalVirtualMemorySize")));
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "ram",
			Section = "Tổng quan bộ nhớ",
			Icon = "ram",
			Field = "Timing (CL-tRCD-tRP-tRAS) theo chip SPD",
			Value = SpdRowText(null, 0),
			Source = "Chip SPD trên thanh RAM (SMBus) - LibreHardwareMonitor / RAMSPDToolkit",
			Live = () => SpdRowText(null, 0)
		});
		List<InfoRow> list7 = _cur ?? _out;
		List<RamModuleInfo> list8 = new List<RamModuleInfo>();
		int num9 = 0;
		foreach (WmiObj item in list)
		{
			num9++;
			string text4 = RamVendor(item);
			if (text4.StartsWith("Không xác định (mã", StringComparison.Ordinal))
			{
				AppTelemetryService.ReportMissing("ram", item.S("Manufacturer").Trim());
			}
			string text5 = Regex.Replace(text4, "\\s{2,}.*", "");
			string text6 = item.S("PartNumber");
			string type = RamTypeName(item);
			long num10 = item.L("Speed");
			long num11 = item.L("ConfiguredClockSpeed");
			long b = item.L("Capacity");
			string text7 = RamLocator(item);
			string section = $"Thanh RAM #{num9}  -  {text5}  -  {text7}";
			int count3 = list7.Count;
			Put("ram", section, "ram", "Tên RAM", $"{text5} {GB0(b)} {MeasuredText.RamTypeSpeed(type, num10)}" + ((text6.Length > 0) ? ("   (" + text6 + ")") : ""), link: true, hi: true);
			string text8 = ((text6.Length > 0) ? SpecSearch.Ram(text6) : "");
			if (text6.Length > 0)
			{
				AttachGoogleButton("ram", "Tên RAM", text8, "Tra cứu trên Google để đối chiếu thông số chuẩn");
			}
			if (!string.Equals(text4.Trim(), text5.Trim(), StringComparison.Ordinal))
			{
				Put("ram", section, "ram", "Hãng sản xuất", text4, link: false, hi: true);
			}
			string pnc = text6;
			int ord = num9;
			list7.Add(new InfoRow
			{
				Page = "ram",
				Section = section,
				Icon = "ram",
				Field = "Timing đọc từ chip SPD",
				Value = SpdRowText(pnc, ord),
				Source = "Chip SPD trên thanh RAM (SMBus) - LibreHardwareMonitor / RAMSPDToolkit",
				Live = () => SpdRowText(pnc, ord)
			});
			list7.Add(new InfoRow
			{
				Page = "ram",
				Section = section,
				Icon = "ram",
				Field = "Hãng / Part Number theo chip SPD",
				Value = SpdIdText(pnc, ord),
				Source = "Chip SPD trên thanh RAM (SMBus) - LibreHardwareMonitor / RAMSPDToolkit",
				Live = () => SpdIdText(pnc, ord)
			});
			Put("ram", section, "ram", "Kiểu / dạng chân", Mount(item));
			long num12 = ((num11 > 0) ? num11 : num10);
			string text9 = $"{num12} MT/s   (xung thật {N0((double)num12 / 2.0)} MHz, DDR: MT/s = MHz x 2)";
			if (num10 > 0 && num11 > 0 && num11 != num10)
			{
				text9 = text9 + $"   -   danh định {num10} MT/s" + ((num11 < num10) ? " (đang chạy thấp hơn)" : "");
			}
			if (num12 > 0)
			{
				Put("ram", section, "ram", "Bus (tốc độ)", text9);
			}
			long num13 = item.L("DataWidth");
			long num14 = item.L("TotalWidth");
			if (num13 > 0)
			{
				Put("ram", section, "ram", "Độ rộng dữ liệu", $"{num13} bit (tổng {num14} bit)" + ((num14 > num13) ? " - có ECC" : ""));
			}
			long num15 = item.L("Attributes") & 0xF;
			if (num15 > 0)
			{
				Put("ram", section, "ram", "Số Rank", num15.ToString());
			}
			long num16 = item.L("ConfiguredVoltage");
			long num17 = item.L("MinVoltage");
			long num18 = item.L("MaxVoltage");
			string text10 = "";
			if (num16 > 0 || num17 > 0 || num18 > 0)
			{
				text10 = ((num16 > 0) ? (((double)num16 / 1000.0).ToString("0.0##", Inv) + " V") : "");
				string text11 = ((num16 > 0) ? $"{text10} ({num16} mV)" : "");
				if ((num17 > 0 || num18 > 0) && (num17 != num16 || num18 != num16))
				{
					text11 = text11 + ((text11.Length > 0) ? "   -   " : "") + $"min / max {num17} / {num18} mV";
				}
				Put("ram", section, "ram", "Điện áp", text11);
			}
			string text12 = RamTypeDetail(item.L("TypeDetail"));
			if (text12.Length > 0)
			{
				Put("ram", section, "ram", "Registered / Unbuffered (SMBIOS TypeDetail)", text12);
			}
			Put("ram", section, "ram", "Số Serial", item.S("SerialNumber"));
			Put("ram", section, "ram", "Khe cắm / Bank", string.Join("   /   ", new string[2]
			{
				item.S("DeviceLocator"),
				item.S("BankLabel")
			}.Where((string z) => !string.IsNullOrWhiteSpace(z))));
			list8.Add(new RamModuleInfo
			{
				Index = num9,
				Locator = text7,
				CapacityText = GB0(b),
				Type = type,
				SpeedMts = num10,
				RunMts = num12,
				Vendor = text5,
				PartNumber = text6,
				Form = Mount(item),
				Voltage = text10,
				Rank = (int)((num15 > 0) ? num15 : 0),
				Ecc = (num14 > num13 && num13 > 0),
				Onboard = Ob(item),
				GoogleUrl = text8,
				Section = section,
				Rows = list7.GetRange(count3, list7.Count - count3)
			});
		}
		RamModules = list8;
		RamSlotsTotal = (int)((list4.Count > 0 && num3 >= count) ? num3 : (-1));
		RamSoldered = flag3;
		RamOnboardBytes = num;
		RamOnboardType = text2 ?? "";
		string Mount(WmiObj m)
		{
			if (!Ob(m))
			{
				return RamMountText(m);
			}
			return "Onboard - hàn chết trên bo";
		}
		bool Ob(WmiObj m)
		{
			if (!allOnboard)
			{
				return RamIsOnboard(m);
			}
			return true;
		}
	}

	private static string SpdIdText(string pn, int ordinal)
	{
		SpdModule spdModule = null;
		try
		{
			spdModule = SpdTimings.Match(App.Sensors?.SpdModules ?? new SpdModule[0], pn, ordinal);
		}
		catch (Exception ex)
		{
			Diag.Silent("Collector.Catch", ex);
		}
		if (spdModule != null && (spdModule.Manufacturer.Length > 0 || spdModule.PartNumber.Length > 0))
		{
			return (spdModule.Manufacturer + "   " + spdModule.PartNumber).Trim() + "   (khe SPD #" + spdModule.Index + ")";
		}
		SensorService sensors = App.Sensors;
		if (sensors == null || !sensors.IsStarted || Environment.TickCount64 - SpdStartMs >= 20000)
		{
			return "N/A - không đọc được chip SPD";
		}
		return "Đang đọc chip SPD...";
	}

	private static string SpdRowText(string pn, int ordinal)
	{
		SpdModule[] array;
		try
		{
			array = App.Sensors?.SpdModules ?? new SpdModule[0];
		}
		catch (Exception)
		{
			array = new SpdModule[0];
		}
		if (pn == null && array.Length != 0)
		{
			List<string> list = (from x in array
				orderby x.Index
				select SpdTimings.Summary(x) into x
				where x.Length > 0
				select x).Distinct().ToList();
			if (list.Count > 0)
			{
				return string.Join("   |   ", list);
			}
		}
		else if (pn != null)
		{
			SpdModule spdModule = SpdTimings.Match(array, pn, ordinal);
			string text = SpdTimings.Summary(spdModule);
			if (text.Length > 0)
			{
				return text + (spdModule.TemperatureC.HasValue ? ("   ·   " + spdModule.TemperatureC.Value.ToString("0.0", Inv) + " °C") : "");
			}
		}
		SensorService sensors = App.Sensors;
		if (sensors != null && sensors.IsStarted && Environment.TickCount64 - SpdStartMs < 20000)
		{
			return "Đang đọc chip SPD...";
		}
		return "N/A - không đọc được chip SPD (RAM hàn trên bo LPDDR không có SPD qua SMBus, BIOS khóa SMBus, hoặc thiếu driver PawnIO / chưa chạy quyền Admin)";
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFirmwareType(ref uint firmwareType);

	private static string N0(double x)
	{
		return x.ToString("N0", Inv);
	}

	private static string N1(double x)
	{
		return x.ToString("N1", Inv);
	}

	private static string GB0(long b)
	{
		if (b <= 0)
		{
			return "";
		}
		return N0((double)b / 1073741824.0) + " GB";
	}

	private static string GB1(long b)
	{
		if (b <= 0)
		{
			return "";
		}
		return N1((double)b / 1073741824.0) + " GB";
	}

	private static string GoogleUrl(string q)
	{
		return SpecSearch.Url(q) ?? "";
	}

	private static string Sx(WmiObj o, string n)
	{
		return o?.S(n) ?? "";
	}

	private void Put(string page, string section, string icon, string field, string value, bool link = false, bool hi = false, string url = "", string src = null)
	{
		value = (value ?? "").Trim();
		if (value.Length != 0)
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = section,
				Icon = icon,
				Field = field,
				Value = value,
				IsLink = link,
				IsHighlight = hi,
				Url = (url ?? "").Trim(),
				Source = src
			});
		}
	}

	private void Put(string[] pages, string section, string icon, string field, string value, bool link = false, bool hi = false, string url = "", string src = null)
	{
		foreach (string page in pages)
		{
			Put(page, section, icon, field, value, link, hi, url, src);
		}
	}

	private void Safe(string name, Action a)
	{
		try
		{
			a();
		}
		catch (Exception ex)
		{
			Diag.Log("Collector", "Error", "Mục '" + name + "' lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private long VramOf(WmiObj v)
	{
		long result = v.L("AdapterRAM");
		if (_vramReg.TryGetValue(v.S("Name"), out var value) && value > 0)
		{
			result = value;
		}
		return result;
	}

	private static string GpuKind(string nm)
	{
		if (Regex.IsMatch(nm, "(?i)UHD|Iris|Vega\\s*\\d\\b|Radeon(\\(TM\\))?\\s*(\\d{3,4}M\\s+)?Graphics\\s*$|HD Graphics|Arc(\\(TM\\))?\\s*(Pro\\s*)?Graphics\\s*$"))
		{
			return "Đồ họa tích hợp (onboard)";
		}
		if (Regex.IsMatch(nm, "(?i)GeForce|Quadro|RTX|GTX|Radeon RX|Radeon Pro|Arc(\\(TM\\))?\\s*(Pro\\s*)?[AB]\\d{2,3}"))
		{
			return "Card đồ họa rời";
		}
		return "";
	}

	public static List<InfoRow> Collect(Action<int, int> onProgress = null)
	{
		Collector collector = new Collector
		{
			_onProgress = onProgress
		};
		try
		{
			collector.Run();
		}
		catch (Exception ex)
		{
			Diag.Log("Collector", "Error", "Lỗi tổng: " + Diag.Reason(ex), ex);
		}
		return collector._out;
	}

	public static List<InfoRow> CollectSections(params string[] names)
	{
		Collector collector = new Collector();
		try
		{
			collector.GatherBase();
			collector.RunSections((from s in collector.Sections()
				where names.Contains(s.Name)
				select s).ToArray());
		}
		catch (Exception ex)
		{
			Diag.Log("Collector", "Warn", "Thu thập một phần lỗi: " + Diag.Reason(ex), ex);
		}
		return collector._out;
	}

	public static Collector Begin(Action<int, int> onProgress = null)
	{
		Collector collector = new Collector();
		collector._onProgress = onProgress;
		collector.GatherBase();
		collector.RunSections((from s in collector.Sections()
			where ForegroundSections.Contains(s.Name)
			select s).ToArray());
		return collector;
	}

	public List<InfoRow> FinishRest(Action<string> onSection = null)
	{
		RunSections((from s in Sections()
			where !ForegroundSections.Contains(s.Name)
			select s).ToArray(), onSection);
		Safe("Ô N/A -> web", FillNaFromWeb);
		LastQuickSpecs = _qs;
		return _out;
	}

	private void Report(int done, int total)
	{
		try
		{
			_onProgress?.Invoke(done, total);
		}
		catch (Exception ex)
		{
			Diag.Log("Collector", "Warn", "Báo tiến trình lỗi: " + ex.Message, ex);
		}
	}

	private void Run()
	{
		GatherBase();
		RunSections(Sections());
		Safe("Ô N/A -> web", FillNaFromWeb);
		LastQuickSpecs = _qs;
	}

	private (string Name, Action Fn, bool Slow)[] Sections()
	{
		return new (string, Action, bool)[14]
		{
			("Tổng quan", Summary, false),
			("CPU", Cpu, false),
			("RAM", Ram, false),
			("Bo mạch/BIOS/GPU", Board, false),
			("Hệ điều hành", OsInfo, true),
			("Màn hình", Display, false),
			("Loa & Micro", Multimedia, false),
			("Ổ cứng", Storage, false),
			("Thiết bị nhập", InputDevices, false),
			("Mạng", Network, true),
			("Cổng cắm & Ngoại vi", Peripherals, true),
			("Pin", Battery, true),
			("Chi tiết BIOS", Dmi, false),
			("AI & NPU", CollectAi, false)
		};
	}

	private void RunSections((string Name, Action Fn, bool Slow)[] secs, Action<string> onSection = null)
	{
		if (secs.Length == 0)
		{
			return;
		}
		Report(0, secs.Length);
		List<InfoRow>[] bufs = new List<InfoRow>[secs.Length];
		Parallel.ForEach(Partitioner.Create((from i in Enumerable.Range(0, secs.Length)
			orderby secs[i].Slow descending
			select i).ToArray(), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions
		{
			MaxDegreeOfParallelism = 6
		}, (int i) =>
		{
			try
			{
				onSection?.Invoke(secs[i].Name);
			}
			catch (Exception ex)
			{
				Diag.Silent("Collector.onSection", ex);
			}
			List<InfoRow> list2 = (_cur = new List<InfoRow>());
			try
			{
				Safe(secs[i].Name, secs[i].Fn);
			}
			finally
			{
				_cur = null;
				bufs[i] = list2;
				Report(Interlocked.Increment(ref _sectionsDone), secs.Length);
			}
		});
		List<InfoRow>[] array = bufs;
		foreach (List<InfoRow> list in array)
		{
			if (list != null)
			{
				_out.AddRange(list);
			}
		}
	}

	private void GatherBase()
	{
		Task<WmiObj> task = Task.Run(() => Wmi.First("Win32_ComputerSystem", "root\\cimv2", null, "Hệ thống"));
		Task<WmiObj> task2 = Task.Run(() => Wmi.First("Win32_ComputerSystemProduct", "root\\cimv2", null, "Hệ thống"));
		Task<WmiObj> task3 = Task.Run(() => Wmi.First("Win32_BIOS", "root\\cimv2", null, "Hệ thống"));
		Task<WmiObj> task4 = Task.Run(() => Wmi.First("Win32_SystemEnclosure", "root\\cimv2", null, "Hệ thống"));
		Task<WmiObj> task5 = Task.Run(() => Wmi.First("Win32_BaseBoard", "root\\cimv2", null, "Hệ thống"));
		Task<WmiObj> task6 = Task.Run(() => Wmi.First("Win32_OperatingSystem", "root\\cimv2", null, "Hệ thống"));
		Task<List<WmiObj>> task7 = Task.Run(() => Wmi.Query("Win32_Processor", "root\\cimv2", null, "CPU"));
		Task<List<WmiObj>> task8 = Task.Run(() => Wmi.Query("Win32_PhysicalMemory", "root\\cimv2", null, "RAM"));
		Task<WmiObj> task9 = Task.Run(() => Wmi.First("Win32_PhysicalMemoryArray", "root\\cimv2", null, "RAM"));
		Task<List<WmiObj>> task10 = Task.Run(() => Wmi.Query("Win32_VideoController", "root\\cimv2", null, "GPU"));
		Task<List<WmiObj>> task11 = Task.Run(() => Wmi.Query("Win32_DiskDrive", "root\\cimv2", null, "Storage"));
		Task task12 = Task.Run(() =>
		{
			Safe("VRAM registry", LoadVramRegistry);
		});
		InlineArray12<Task> buffer = default;
		buffer[0] = task;
		buffer[1] = task2;
		buffer[2] = task3;
		buffer[3] = task4;
		buffer[4] = task5;
		buffer[5] = task6;
		buffer[6] = task7;
		buffer[7] = task8;
		buffer[8] = task9;
		buffer[9] = task10;
		buffer[10] = task11;
		buffer[11] = task12;
		Task.WaitAll(buffer);
		_cs = task.Result;
		_csp = task2.Result;
		_bios = task3.Result;
		_enc = task4.Result;
		_bb = task5.Result;
		_os = task6.Result;
		_cpus = task7.Result;
		_sticks = task8.Result;
		_arr = task9.Result;
		_gpus = task10.Result;
		_disks = task11.Result;
		_tag = Sx(_bios, "SerialNumber");
		if (_tag.Length == 0 || Regex.IsMatch(_tag, "O\\.E\\.M|Default|None"))
		{
			_tag = Sx(_enc, "SerialNumber");
		}
		_model = (Sx(_cs, "Manufacturer") + " " + Sx(_cs, "Model")).Trim();
		_totalRam = _sticks.Sum((WmiObj s) => s.L("Capacity"));
		if (_totalRam == 0L)
		{
			_totalRam = _cs?.L("TotalPhysicalMemory") ?? 0;
		}
		_firstType = ((_sticks.Count > 0 && MemType.TryGetValue((int)_sticks[0].L("SMBIOSMemoryType"), out var value)) ? value : "");
		_cpuName = ((_cpus.Count > 0) ? _cpus[0].S("Name") : "");
		_chassis = ((_enc == null) ? "" : string.Join(", ", from c in (_enc.Raw("ChassisTypes") as ushort[]) ?? new ushort[0]
			select c & 0x7F into c
			select (!ChassisMap.TryGetValue(c, out var value2)) ? c.ToString() : value2));
		Safe("Tóm tắt cấu hình", FillQuickSpecBase);
	}

	private void FillQuickSpecBase()
	{
		_qs.ModelName = QuickSpecs.ModelName(Sx(_cs, "Manufacturer"), Sx(_cs, "Model"), Sx(_csp, "Version"));
		if (!Regex.IsMatch(_tag ?? "", "(?i)O\\.E\\.M|Default|None|To be filled|System Serial|Not (Specified|Applicable)|^0+$|^N/A$|^\\s*$"))
		{
			_qs.ServiceTag = _tag;
		}
		if (_totalRam > 0)
		{
			_qs.RamGB = Math.Round((double)_totalRam / 1073741824.0);
		}
		_qs.RamType = ((_firstType == "Unknown") ? "" : _firstType);
		long num = _sticks.Select((WmiObj m) => (m.L("ConfiguredClockSpeed") <= 0) ? m.L("Speed") : m.L("ConfiguredClockSpeed")).DefaultIfEmpty(0L).Max();
		if (num > 0 && num < 20000)
		{
			_qs.RamMts = (int)num;
		}
		_qs.RamStickBytes = (from m in _sticks
			select m.L("Capacity") into c
			where c > 0
			select c).ToList();
		_qs.RamOnboard = _sticks.Count > 0 && _sticks.All(RamIsOnboard);
		_qs.Gpus = (from g in _gpus
			select g.S("Name") into n
			where n.Length > 0 && !QuickSpecs.IsVirtualGpu(n)
			select new QuickGpu(QuickSpecs.CleanGpu(n), QuickSpecs.IsDiscreteGpu(n)) into g
			orderby g.Discrete ? 1 : 0
			select g).ToList();
		_qs.Touch = QuickSpecs.DetectTouch();
	}

	private void LoadVramRegistry()
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\ControlSet001\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
		if (registryKey == null)
		{
			return;
		}
		foreach (string item in from n in registryKey.GetSubKeyNames()
			where Regex.IsMatch(n, "^\\d{4}$")
			select n)
		{
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(item);
				string text = registryKey2?.GetValue("DriverDesc") as string;
				object obj = registryKey2?.GetValue("HardwareInformation.qwMemorySize");
				if (text != null && obj != null)
				{
					long num = 0L;
					if (obj is long num2)
					{
						num = num2;
					}
					else if (obj is int num3)
					{
						num = (uint)num3;
					}
					else if (obj is byte[] array && array.Length >= 8)
					{
						num = BitConverter.ToInt64(array, 0);
					}
					if (num > 0)
					{
						_vramReg[text] = num;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("GPU", "Warn", "Đọc VRAM registry " + item + " lỗi: " + Diag.Reason(ex), ex);
			}
		}
	}

	private void Summary()
	{
		WmiObj o = _cpus.FirstOrDefault();
		Put("sum", "Máy tính", "pc", "Loại máy", "ACPI " + Sx(_cs, "SystemType"));
		Put("sum", "Máy tính", "os", "Hệ điều hành", $"{Sx(_os, "Caption")}  ({Sx(_os, "OSArchitecture")}, build {Sx(_os, "BuildNumber")})", link: true);
		Put("sum", "Máy tính", "pc", "Tên máy", Environment.MachineName);
		Put("sum", "Máy tính", "pc", "Tên người dùng", Environment.UserName);
		Put("sum", "Máy tính", "pc", "Domain / Workgroup", Sx(_cs, "Domain"));
		Put("sum", "Máy tính", "pc", "Ngày / Giờ", DateTime.Now.ToString("yyyy-MM-dd / HH:mm"));
		Put("sum", "Máy tính", "info", "Service Tag (Số Serial)", _tag, link: false, hi: true);
		if (!Regex.IsMatch(_tag ?? "", "(?i)O\\.E\\.M|Default|None|To be filled|System Serial|Not (Specified|Applicable)|^0+$|^N/A$"))
		{
			Put("_meta", "Meta", "info", "ServiceTag", _tag);
		}
		Put("sum", "Bo mạch chủ", "cpu", "Loại CPU", $"{_cpuName}   ({Sx(o, "NumberOfCores")} nhân / {Sx(o, "NumberOfLogicalProcessors")} luồng, cơ bản {Sx(o, "MaxClockSpeed")} MHz)", link: true);
		Put("sum", "Bo mạch chủ", "board", "Tên bo mạch", $"{Sx(_bb, "Manufacturer")} {Sx(_bb, "Product")}   [{_model}]", link: true);
		Put("sum", "Bo mạch chủ", "ram", "Bộ nhớ hệ thống", $"{GB0(_totalRam)}   ({_firstType} SDRAM)   -   {_sticks.Count} thanh / {Sx(_arr, "MemoryDevices")} khe");
		foreach (RamGroup item in RamGroups(_sticks))
		{
			Put("sum", "Bo mạch chủ", "ram", $"{RamLocatorList(item, 3)}: {Regex.Replace(RamVendor(item.First), "\\s{2,}.*", "")} {item.First.S("PartNumber")}", DimmDesc(item.First) + ((item.Count > 1) ? $"   ×{item.Count} thanh" : ""));
		}
		DateTime? dateTime = _bios?.Dt("ReleaseDate");
		Put("sum", "Bo mạch chủ", "board", "BIOS", $"{Sx(_bios, "Manufacturer")} {Sx(_bios, "SMBIOSBIOSVersion")}   ({dateTime?.ToString("dd/MM/yyyy")})");
		foreach (WmiObj gpu in _gpus)
		{
			string text = GpuKind(gpu.S("Name"));
			Put("sum", "Bo mạch chủ", "disp", "Card đồ họa", gpu.S("Name") + "   (" + GB0(VramOf(gpu)) + ")" + ((text.Length > 0) ? ("   -   " + text) : ""), link: true);
		}
	}

	private void Board()
	{
		WmiObj wmiObj = Wmi.First("Win32_PnPEntity", "root\\cimv2", "Name LIKE '%LPC%' OR Name LIKE '%eSPI%'", "Mainboard", "Name,DeviceID,PNPClass");
		Put("mb", "Hệ thống", "pc", "Hãng", Sx(_cs, "Manufacturer"));
		Put("mb", "Hệ thống", "pc", "Model", Sx(_cs, "Model"), link: true);
		Put("mb", "Hệ thống", "info", "Service Tag (Số Serial)", _tag, link: false, hi: true);
		Put("mb", "Hệ thống", "cpu", "CPU", _cpuName);
		Put("mb", "Hệ thống", "ram", "Bộ nhớ RAM", GB0(_totalRam) + "   (" + _firstType + ")");
		Put("mb", "Hệ thống", "disp", "Card đồ họa", string.Join("   +   ", _gpus.Select((WmiObj g) => g.S("Name") + " (" + GB0(VramOf(g)) + ")")), link: true);
		Put("mb", "Hệ thống", "pc", "UUID", Sx(_csp, "UUID"));
		Put("mb", "Hệ thống", "pc", "Loại vỏ máy", _chassis);
		Put("mb", "Bo mạch chủ", "board", "Hãng", Sx(_bb, "Manufacturer"));
		Put("mb", "Bo mạch chủ", "board", "Model", Sx(_bb, "Product"), link: true);
		Put("mb", "Bo mạch chủ", "board", "Phiên bản", Sx(_bb, "Version"));
		Put("mb", "Bo mạch chủ", "board", "Số Serial", Sx(_bb, "SerialNumber"));
		if (wmiObj != null)
		{
			Put("mb", "Bo mạch chủ", "board", "Chipset (LPC/eSPI)", wmiObj.S("Name"));
		}
		List<NvGpuInfo> source = (_gpus.Any((WmiObj g) => Regex.IsMatch(g.S("PNPDeviceID"), "VEN_10DE")) ? NvidiaSmi.Query() : new List<NvGpuInfo>());
		HashSet<NvGpuInfo> nvUsed = new HashSet<NvGpuInfo>();
		int num = 0;
		foreach (WmiObj gpu in _gpus)
		{
			num++;
			string section = $"Card đồ họa #{num}  -  {gpu.S("Name")}";
			Match match = Regex.Match(gpu.S("PNPDeviceID"), "VEN_([0-9A-F]{4}).*DEV_([0-9A-F]{4})");
			bool flag = match.Success && match.Groups[1].Value == "10DE";
			NvGpuInfo nvGpuInfo = null;
			if (flag)
			{
				string wn = gpu.S("Name");
				nvGpuInfo = source.FirstOrDefault((NvGpuInfo x) => !nvUsed.Contains(x) && string.Equals(x.Name, wn, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((NvGpuInfo x) => !nvUsed.Contains(x));
				if (nvGpuInfo != null)
				{
					nvUsed.Add(nvGpuInfo);
				}
			}
			Put("gpu", section, "gpu", "Tên card", gpu.S("Name"), link: true, hi: true);
			Put("gpu", section, "gpu", "Loại card", GpuKind(gpu.S("Name")));
			string value = GB0(VramOf(gpu));
			if (nvGpuInfo != null && !double.IsNaN(nvGpuInfo.VramMiB) && nvGpuInfo.VramMiB > 0.0)
			{
				double num2 = nvGpuInfo.VramMiB / 1024.0;
				value = ((Math.Abs(num2 - Math.Round(num2)) < 0.1) ? N0(num2) : N1(num2)) + " GB";
			}
			Put("gpu", section, "gpu", "Bộ nhớ video (VRAM)", value);
			Put("gpu", section, "gpu", "Bộ xử lý video", gpu.S("VideoProcessor"));
			Put("gpu", section, "gpu", "Phiên bản driver", gpu.S("DriverVersion"));
			Put("gpu", section, "gpu", "Ngày driver", gpu.Dt("DriverDate")?.ToString("dd/MM/yyyy"));
			if (nvGpuInfo != null)
			{
				if (!double.IsNaN(nvGpuInfo.MaxGraphicsMhz) && nvGpuInfo.MaxGraphicsMhz > 0.0)
				{
					Put("gpu", section, "clock", "Xung nhịp GPU tối đa (Boost)", FmtMhz(nvGpuInfo.MaxGraphicsMhz) + "   -   theo driver NVIDIA", link: false, hi: true);
				}
				if (!double.IsNaN(nvGpuInfo.MaxMemoryMhz) && nvGpuInfo.MaxMemoryMhz > 0.0)
				{
					Put("gpu", section, "clock", "Xung nhịp VRAM tối đa", FmtMhz(nvGpuInfo.MaxMemoryMhz) + "   -   theo driver NVIDIA");
				}
				if (nvGpuInfo.PcieGenMax != null && nvGpuInfo.PcieWidthMax != null)
				{
					Put("gpu", section, "gpu", "Chuẩn PCIe tối đa", "PCIe Gen " + nvGpuInfo.PcieGenMax + " x" + nvGpuInfo.PcieWidthMax);
				}
				Put("gpu", section, "gpu", "VBIOS", nvGpuInfo.Vbios);
			}
			else
			{
				Put("gpu", section, "clock", "Xung nhịp tối đa (Boost)", flag ? "Không đọc được (chưa cài driver NVIDIA hoặc thiếu nvidia-smi) - bấm nút Google bên dưới để đối chiếu" : "Windows không công bố - bấm nút Google bên dưới để đối chiếu thông số chuẩn");
			}
			if (match.Success)
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>();
				dictionary["8086"] = "Intel";
				dictionary["10DE"] = "NVIDIA";
				dictionary["1002"] = "AMD/ATI";
				dictionary["1414"] = "Microsoft";
				dictionary.TryGetValue(match.Groups[1].Value, out var value2);
				Put("gpu", section, "gpu", "Mã phần cứng (PCI ID)", $"VEN_{match.Groups[1].Value} ({value2})   DEV_{match.Groups[2].Value}");
			}
			string text = gpu.S("PNPDeviceID");
			Match match2 = Regex.Match(text, "SUBSYS_([0-9A-F]{8})", RegexOptions.IgnoreCase);
			uint chipVendorId = (match.Success ? uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0u);
			string text2 = (match2.Success ? GpuBoardInfo.BoardPartnerText(uint.Parse(match2.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture), chipVendorId) : "");
			if (text2.Length > 0)
			{
				Put("gpu", section, "gpu", "Hãng sản xuất card (Subsystem)", text2);
			}
			if (nvGpuInfo == null || string.IsNullOrWhiteSpace(nvGpuInfo.Vbios))
			{
				string text3 = GpuBoardInfo.ReadVbios(text);
				if (text3.Length > 0)
				{
					Put("gpu", section, "gpu", "VBIOS", text3);
				}
			}
			PutGoogleButton("gpu", section, "search", "Đối chiếu Boost Clock / TDP / VRAM", "", SpecSearch.Gpu(gpu.S("Name")), "Tra cứu trên Google để đối chiếu thông số chuẩn", "google.com");
		}
		string value3 = _bios?.Dt("ReleaseDate")?.ToString("dd/MM/yyyy");
		Put("mb", "BIOS", "board", "Hãng BIOS", Sx(_bios, "Manufacturer"));
		Put("mb", "BIOS", "board", "Phiên bản BIOS", Sx(_bios, "SMBIOSBIOSVersion"));
		Put("mb", "BIOS", "board", "Ngày phát hành", value3);
		Put("mb", "BIOS", "board", "Phiên bản SMBIOS", Sx(_bios, "SMBIOSMajorVersion") + "." + Sx(_bios, "SMBIOSMinorVersion"));
	}

	private void OsInfo()
	{
		string value = "";
		DateTime? dateTime = _os?.Dt("LastBootUpTime");
		if (dateTime.HasValue)
		{
			TimeSpan timeSpan = DateTime.Now - dateTime.Value;
			value = (LanguageManager.IsEnglish ? $"{timeSpan.Days} {((timeSpan.Days == 1) ? "day" : "days")} {timeSpan.Hours} h {timeSpan.Minutes} min" : $"{timeSpan.Days} ngày {timeSpan.Hours} giờ {timeSpan.Minutes} phút");
		}
		Put("os", "Windows", "os", "Tên", Sx(_os, "Caption"), link: true);
		Put("os", "Windows", "os", "Phiên bản", Sx(_os, "Version") + "  (build " + Sx(_os, "BuildNumber") + ")");
		Put("os", "Windows", "os", "Kiến trúc", Sx(_os, "OSArchitecture"));
		Put("os", "Windows", "os", "Ngày cài đặt", _os?.Dt("InstallDate")?.ToString("dd/MM/yyyy HH:mm"));
		Put("os", "Windows", "os", "Khởi động lần cuối", dateTime?.ToString("dd/MM/yyyy HH:mm"));
		Put("os", "Windows", "os", "Thời gian đã chạy", value);
		Put("os", "Windows", "os", "Tên máy", Environment.MachineName);
		Put("os", "Windows", "os", "Tài khoản", Environment.UserDomainName + "\\" + Environment.UserName);
		object obj = null;
		object obj2 = null;
		try
		{
			obj = Registry.GetValue("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control", "PEFirmwareType", null);
		}
		catch (Exception ex)
		{
			Diag.Log("OS", "Warn", "PEFirmwareType: " + Diag.Reason(ex), ex);
		}
		if (obj == null)
		{
			try
			{
				uint firmwareType = 0u;
				if (GetFirmwareType(ref firmwareType) && (firmwareType == 1 || firmwareType == 2))
				{
					obj = (int)firmwareType;
				}
			}
			catch (Exception ex2)
			{
				Diag.Log("OS", "Warn", "GetFirmwareType: " + Diag.Reason(ex2), ex2);
			}
		}
		try
		{
			obj2 = Registry.GetValue("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\SecureBoot\\State", "UEFISecureBootEnabled", null);
		}
		catch (Exception ex3)
		{
			Diag.Log("OS", "Warn", "Secure Boot registry: " + Diag.Reason(ex3), ex3);
		}
		string value2;
		if (obj2 == null)
		{
			value2 = "Không xác định (Legacy BIOS hoặc firmware không công bố)";
		}
		else
		{
			value2 = ((Convert.ToInt32(obj2) == 1) ? "Đang bật" : "Đang tắt");
		}
		WmiObj wmiObj = Wmi.First("Win32_Tpm", "root\\cimv2\\Security\\MicrosoftTpm", null, "OS");
		Collector collector = this;
		string value3;
		if (obj == null)
		{
			value3 = "Không rõ";
		}
		else
		{
			value3 = ((Convert.ToInt32(obj) == 2) ? "UEFI" : "Legacy BIOS");
		}
		collector.Put("os", "Bảo mật", "sec", "Chế độ boot", value3);
		Collector collector2 = this;
		string lastState;
		if (obj == null)
		{
			lastState = "NA";
		}
		else
		{
			lastState = ((Convert.ToInt32(obj) == 2) ? "Ok" : "Warn");
		}
		collector2.SetLastState(lastState);
		Put("os", "Bảo mật", "sec", "Secure Boot", value2);
		Collector collector3 = this;
		string lastState2;
		if (obj2 == null)
		{
			lastState2 = "NA";
		}
		else
		{
			lastState2 = ((Convert.ToInt32(obj2) == 1) ? "Ok" : "Warn");
		}
		collector3.SetLastState(lastState2);
		string text = ((wmiObj != null) ? wmiObj.S("SpecVersion") : "");
		Put("os", "Bảo mật", "sec", "TPM", (wmiObj != null) ? ("Có  (spec " + text + ")" + (text.TrimStart().StartsWith("2.0", StringComparison.Ordinal) ? "  ·  TPM 2.0 ✓" : "")) : "Không đọc được (cần quyền Admin) hoặc không có");
		Collector collector4 = this;
		string lastState3;
		if (wmiObj == null)
		{
			lastState3 = "NA";
		}
		else
		{
			lastState3 = (text.TrimStart().StartsWith("2.0", StringComparison.Ordinal) ? "Ok" : "Warn");
		}
		collector4.SetLastState(lastState3);
		Safe("BitLocker", BitLocker);
		WmiObj wmiObj2 = Wmi.First("Win32_DeviceGuard", "root\\Microsoft\\Windows\\DeviceGuard", null, "OS");
		if (wmiObj2 != null)
		{
			Put("os", "Bảo mật", "sec", "Bảo mật ảo hóa (VBS)", wmiObj2.L("VirtualizationBasedSecurityStatus") switch
			{
				1L => "Đã bật nhưng chưa chạy", 
				2L => "Đang chạy", 
				_ => "Tắt", 
			});
		}
		List<WmiObj> list = Wmi.Query("AntiVirusProduct", "root\\SecurityCenter2", null, "OS");
		if (list.Count > 0)
		{
			Put("os", "Bảo mật", "sec", "Phần mềm diệt virus", string.Join("   ,   ", list.Select((WmiObj a) => a.S("displayName"))));
		}
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
		{
			if (registryKey != null)
			{
				Put("os", "Windows", "os", "Phiên bản phát hành", $"{registryKey.GetValue("DisplayVersion")}   (build {registryKey.GetValue("CurrentBuild")}.{registryKey.GetValue("UBR")})");
				Put("os", "Windows", "os", "Mã phiên bản Windows", registryKey.GetValue("EditionID")?.ToString());
			}
		}
		List<WmiObj> list2 = Wmi.Query("SoftwareLicensingProduct", "root\\cimv2", "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL", "License");
		int num = RepairParsers.PickLicenseIndex(list2.Select((WmiObj o) => (uint)Math.Max(0L, Math.Min(4294967295L, o.L("LicenseStatus")))).ToList());
		WmiObj wmiObj3 = ((num >= 0) ? list2[num] : null);
		if (wmiObj3 != null)
		{
			Put("os", "Bản quyền", "sec", "Tình trạng kích hoạt", RepairParsers.LicenseStatusLabel((uint)Math.Max(0L, Math.Min(4294967295L, wmiObj3.L("LicenseStatus")))), link: false, hi: true);
			Put("os", "Bản quyền", "sec", "Loại bản quyền", wmiObj3.S("ProductKeyChannel"));
			Put("os", "Bản quyền", "sec", "Tên sản phẩm", wmiObj3.S("Name"));
			Put("os", "Bản quyền", "sec", "5 ký tự cuối của key", wmiObj3.S("PartialProductKey"));
		}
		string key = Wmi.First("SoftwareLicensingService", "root\\cimv2", null, "License")?.S("OA3xOriginalProductKey");
		Put("os", "Bản quyền", "sec", "Key OEM gắn trong BIOS", SecretRedactor.MaskProductKey(key), link: false, hi: true);
		Put("os", "Thành phần khác", "os", ".NET đang chạy", RuntimeInformation.FrameworkDescription);
		Put("os", "Thành phần khác", "os", "Ngôn ngữ / Vùng", CultureInfo.CurrentCulture.DisplayName + "   -   " + TimeZoneInfo.Local.DisplayName);
	}

	private void BitLocker()
	{
		ManagementScope managementScope = new ManagementScope("\\\\.\\root\\cimv2\\Security\\MicrosoftVolumeEncryption");
		try
		{
			managementScope.Connect();
		}
		catch (Exception ex)
		{
			Diag.Log("OS", "Warn", "BitLocker: " + Diag.Reason(ex), ex);
			return;
		}
		List<string> list = new List<string>();
		using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(managementScope, new ObjectQuery("SELECT DeviceID, DriveLetter FROM Win32_EncryptableVolume")))
		{
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				using (item)
				{
					string text = item["DriveLetter"] as string;
					if (string.IsNullOrEmpty(text))
					{
						continue;
					}
					string text2 = "?";
					string text3 = "";
					try
					{
						text2 = Convert.ToUInt32(item.InvokeMethod("GetProtectionStatus", null, null)["ProtectionStatus"]) switch
						{
							1u => "Đang bật", 
							0u => "Tắt", 
							_ => "Không rõ", 
						};
					}
					catch (Exception ex2)
					{
						Diag.Log("OS", "Warn", "BitLocker " + text + " GetProtectionStatus: " + Diag.Reason(ex2), ex2);
					}
					try
					{
						ManagementBaseObject methodParameters = item.GetMethodParameters("GetConversionStatus");
						methodParameters["PrecisionFactor"] = 0u;
						uint num = Convert.ToUInt32(item.InvokeMethod("GetConversionStatus", methodParameters, null)["ConversionStatus"]);
						string[] array = new string[6] { "đã giải mã hoàn toàn", "đã mã hóa hoàn toàn", "đang mã hóa", "đang giải mã", "mã hóa tạm dừng", "giải mã tạm dừng" };
						if (num < array.Length)
						{
							text3 = " - " + array[num];
						}
					}
					catch (Exception ex3)
					{
						Diag.Log("OS", "Warn", "BitLocker " + text + " GetConversionStatus: " + Diag.Reason(ex3), ex3);
					}
					list.Add(text + " " + text2 + text3);
				}
			}
		}
		if (list.Count > 0)
		{
			Put("os", "Bảo mật", "sec", "BitLocker", string.Join("   ,   ", list));
		}
	}

	private void Multimedia()
	{
		foreach (WmiObj item in Wmi.Query("Win32_SoundDevice", "root\\cimv2", null, "Audio"))
		{
			Put(new string[2] { "sum", "mm" }, "Loa & Micro", "audio", "Bộ điều hợp âm thanh", item.S("Name"), link: true);
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (WmiObj item2 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass='AudioEndpoint' AND Status='OK'", "Audio", "Name", quiet: true))
		{
			string text = item2.S("Name");
			if (text.Length != 0 && hashSet.Add(text))
			{
				string field;
				if (Regex.IsMatch(text, "(?i)micro|mic\\b|array"))
				{
					field = "Micro";
				}
				else
				{
					field = (Regex.IsMatch(text, "(?i)speaker|headphone|loa|tai nghe|headset") ? "Loa / Tai nghe" : "Thiết bị âm thanh");
				}
				Put("mm", "Loa & Micro", "audio", field, text);
			}
		}
		bool[] array = new bool[2] { false, true };
		foreach (bool flag in array)
		{
			if (AudioEndpointFormat.TryReadDefault(flag, out var name, out var format))
			{
				string value = ((format == null) ? name : $"{name}   ·   {format.Channels} kênh   ·   {format.SampleRate} Hz   ·   {format.Bits}-bit");
				Put("mm", "Loa & Micro", "audio", flag ? "Micro mặc định (Windows)" : "Loa mặc định (Windows)", value);
			}
		}
	}

	private void InputDevices()
	{
		foreach (WmiObj item in Wmi.Query("Win32_Keyboard", "root\\cimv2", null, "Input"))
		{
			Put(new string[2] { "sum", "per" }, "Thiết bị nhập", "key", "Bàn phím", item.S("Name"));
		}
		foreach (WmiObj item2 in Wmi.Query("Win32_PointingDevice", "root\\cimv2", null, "Input"))
		{
			Put(new string[2] { "sum", "per" }, "Thiết bị nhập", "key", "Chuột", item2.S("Name"));
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (WmiObj item3 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass='HIDClass' AND Status='OK'", "Input", "Name", quiet: true))
		{
			string text = item3.S("Name");
			string text2;
			if (Regex.IsMatch(text, "(?i)touch ?screen"))
			{
				text2 = "Màn hình cảm ứng";
			}
			else if (Regex.IsMatch(text, "(?i)touch ?pad"))
			{
				text2 = "Touchpad";
			}
			else
			{
				text2 = (Regex.IsMatch(text, "(?i)\\bpen\\b") ? "Bút cảm ứng" : null);
			}
			if (text2 != null && hashSet.Add(text2))
			{
				Put(new string[2] { "sum", "per" }, "Thiết bị nhập", "key", text2, text);
			}
		}
		int num = QuickSpecs.MaxTouchPoints();
		if (QuickSpecs.DetectTouch())
		{
			Put("disp", "Cảm ứng", "disp", "Màn hình cảm ứng", "Có" + ((num > 0) ? (" - tối đa " + num + " điểm chạm") : ""));
		}
	}

	private void Dmi()
	{
		string[] pages = new string[2] { "sum", "dmi" };
		Put(pages, "Chi tiết BIOS", "dmi", "Hãng BIOS", Sx(_bios, "Manufacturer"));
		Put(pages, "Chi tiết BIOS", "dmi", "Phiên bản BIOS", Sx(_bios, "SMBIOSBIOSVersion"));
		Put("dmi", "Chi tiết BIOS", "dmi", "Ngày BIOS", _bios?.Dt("ReleaseDate")?.ToString("dd/MM/yyyy"));
		Put(pages, "Chi tiết BIOS", "dmi", "Hãng hệ thống", Sx(_cs, "Manufacturer"));
		Put(pages, "Chi tiết BIOS", "dmi", "Sản phẩm hệ thống", Sx(_cs, "Model"));
		Put(pages, "Chi tiết BIOS", "dmi", "Phiên bản hệ thống", Sx(_csp, "Version"));
		Put(pages, "Chi tiết BIOS", "dmi", "Số Serial hệ thống (Service Tag)", _tag, link: false, hi: true);
		Put(pages, "Chi tiết BIOS", "dmi", "UUID hệ thống", Sx(_csp, "UUID"));
		Put(pages, "Chi tiết BIOS", "dmi", "Hãng bo mạch", Sx(_bb, "Manufacturer"));
		Put(pages, "Chi tiết BIOS", "dmi", "Sản phẩm bo mạch", Sx(_bb, "Product"));
		Put(pages, "Chi tiết BIOS", "dmi", "Phiên bản bo mạch", Sx(_bb, "Version"));
		string text = (Sx(_bb, "SerialNumber") ?? "").Trim();
		if (text.StartsWith("/") && text.EndsWith("/") && text.Length > 2)
		{
			text = string.Join(" / ", text.Trim('/').Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries));
		}
		Put(pages, "Chi tiết BIOS", "dmi", "Số Serial bo mạch", text);
		Put(pages, "Chi tiết BIOS", "dmi", "Hãng vỏ máy", Sx(_enc, "Manufacturer"));
		Put(pages, "Chi tiết BIOS", "dmi", "Phiên bản vỏ máy", Sx(_enc, "Version"));
		Put(pages, "Chi tiết BIOS", "dmi", "Số Serial vỏ máy", Sx(_enc, "SerialNumber"));
		Put(pages, "Chi tiết BIOS", "dmi", "Asset Tag vỏ máy", Sx(_enc, "SMBIOSAssetTag"));
		Put(pages, "Chi tiết BIOS", "dmi", "Loại vỏ máy", _chassis);
	}

	private static byte[] GetEdidBytes(string instName)
	{
		try
		{
			string text = Regex.Replace(instName ?? "", "_\\d+$", "");
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\" + text + "\\Device Parameters");
			return registryKey?.GetValue("EDID") as byte[];
		}
		catch (Exception ex)
		{
			Diag.Log("Display", "Warn", "Đọc EDID registry lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
	}

	private static void EdidDescriptorStrings(byte[] e, out string monName, out string partNo, out string serial)
	{
		monName = "";
		partNo = "";
		serial = "";
		if (e == null || e.Length < 128)
		{
			return;
		}
		List<string> list = new List<string>();
		int[] array = new int[4] { 54, 72, 90, 108 };
		foreach (int num in array)
		{
			if (num + 17 >= e.Length)
			{
				break;
			}
			if (e[num] != 0 || e[num + 1] != 0 || e[num + 2] != 0)
			{
				continue;
			}
			byte b = e[num + 3];
			if (b != 252 && b != 254 && b != byte.MaxValue)
			{
				continue;
			}
			StringBuilder stringBuilder = new StringBuilder();
			for (int j = num + 5; j <= num + 17; j++)
			{
				byte b2 = e[j];
				switch (b2)
				{
				case 32:
				case 33:
				case 34:
				case 35:
				case 36:
				case 37:
				case 38:
				case 39:
				case 40:
				case 41:
				case 42:
				case 43:
				case 44:
				case 45:
				case 46:
				case 47:
				case 48:
				case 49:
				case 50:
				case 51:
				case 52:
				case 53:
				case 54:
				case 55:
				case 56:
				case 57:
				case 58:
				case 59:
				case 60:
				case 61:
				case 62:
				case 63:
				case 64:
				case 65:
				case 66:
				case 67:
				case 68:
				case 69:
				case 70:
				case 71:
				case 72:
				case 73:
				case 74:
				case 75:
				case 76:
				case 77:
				case 78:
				case 79:
				case 80:
				case 81:
				case 82:
				case 83:
				case 84:
				case 85:
				case 86:
				case 87:
				case 88:
				case 89:
				case 90:
				case 91:
				case 92:
				case 93:
				case 94:
				case 95:
				case 96:
				case 97:
				case 98:
				case 99:
				case 100:
				case 101:
				case 102:
				case 103:
				case 104:
				case 105:
				case 106:
				case 107:
				case 108:
				case 109:
				case 110:
				case 111:
				case 112:
				case 113:
				case 114:
				case 115:
				case 116:
				case 117:
				case 118:
				case 119:
				case 120:
				case 121:
				case 122:
				case 123:
				case 124:
				case 125:
				case 126:
					stringBuilder.Append((char)b2);
					continue;
				default:
					continue;
				case 0:
				case 10:
					break;
				}
				break;
			}
			string text = stringBuilder.ToString().Trim();
			if (text.Length != 0)
			{
				switch (b)
				{
				case 252:
					monName = text;
					break;
				case 254:
					list.Add(text);
					break;
				default:
					serial = text;
					break;
				}
			}
		}
		partNo = string.Join(" / ", list.Distinct());
	}

	private static bool IsGenericMonitorName(string n)
	{
		if (string.IsNullOrWhiteSpace(n))
		{
			return true;
		}
		return Regex.IsMatch(n.Trim(), "^(generic\\s+(pnp\\s+)?monitor|default\\s+monitor|lcd(\\s+monitor)?|monitor|digital\\s+flat\\s+panel|internal\\s+display|built-?in\\s+display)$", RegexOptions.IgnoreCase);
	}

	private static string FmtBitDepth(int bits)
	{
		switch (bits)
		{
		case 6:
			return "6-bit (262 nghìn màu)";
		case 8:
			return "8-bit (16.7 triệu màu)";
		case 10:
			return "10-bit (1.07 tỷ màu)";
		case 12:
			return "12-bit (68.7 tỷ màu)";
		case 14:
			return "14-bit (4.4 nghìn tỷ màu)";
		case 16:
			return "16-bit (281 nghìn tỷ màu)";
		default:
			if (bits <= 0)
			{
				return "";
			}
			return bits + "-bit";
		}
	}

	internal static string SourceDomainLabel(string url)
	{
		if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out Uri result) || string.IsNullOrEmpty(result.Host))
		{
			return "";
		}
		string text = result.Host.ToLowerInvariant();
		if (!text.StartsWith("www.", StringComparison.Ordinal) || text.Length <= 4)
		{
			return text;
		}
		return text.Substring(4);
	}

	private static string ResLabel(int w, int h)
	{
		if (w <= 0 || h <= 0)
		{
			return "";
		}
		if (w == 1280 && h == 720)
		{
			return "HD";
		}
		if (w == 1366 && h == 768)
		{
			return "HD";
		}
		if (w == 1600 && h == 900)
		{
			return "HD+";
		}
		if (w == 1920 && h == 1080)
		{
			return "FHD";
		}
		if (w == 1920 && h == 1200)
		{
			return "WUXGA";
		}
		if (w == 2560 && (h == 1440 || h == 1600))
		{
			return "QHD";
		}
		if (w == 2880 && h == 1800)
		{
			return "2.8K";
		}
		if (w == 3200 && h == 1800)
		{
			return "QHD+";
		}
		if (w == 3000 && h == 2000)
		{
			return "3K";
		}
		if (w == 3440 && h == 1440)
		{
			return "UWQHD";
		}
		if (w == 3840 && h == 2160)
		{
			return "UHD";
		}
		if (w == 3840 && h == 2400)
		{
			return "WQUXGA";
		}
		return w + "x" + h;
	}

	private static double SnapInches(double rawDiag, string hint)
	{
		if (rawDiag >= 15.3 && rawDiag <= 15.8)
		{
			return 15.6;
		}
		if (rawDiag >= 17.0 && rawDiag <= 17.5)
		{
			return 17.3;
		}
		if (rawDiag >= 13.8 && rawDiag <= 14.2)
		{
			return 14.0;
		}
		if (rawDiag >= 15.9 && rawDiag <= 16.2)
		{
			return 16.0;
		}
		if (rawDiag >= 13.1 && rawDiag <= 13.5)
		{
			return 13.3;
		}
		string input = hint ?? "";
		(string, double)[] inchHints = InchHints;
		for (int i = 0; i < inchHints.Length; i++)
		{
			var (text, num) = inchHints[i];
			if (Regex.IsMatch(input, "(?<!\\d)" + text + "(?!\\d)") && (rawDiag <= 0.0 || Math.Abs(num - rawDiag) <= 1.0))
			{
				return num;
			}
		}
		if (!(rawDiag > 0.0))
		{
			return 0.0;
		}
		return Math.Round(rawDiag, 1);
	}

	private static string NotebookPrefix(string vendorCode)
	{
		switch ((vendorCode ?? "").ToUpperInvariant())
		{
		case "CMN":
		case "CMO":
		case "INX":
			return "N";
		case "BOE":
			return "NV";
		case "AUO":
			return "B";
		case "LGD":
			return "LP";
		default:
			return "";
		}
	}

	private static string DecodeKeepSeparators(ushort[] a)
	{
		if (a == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		foreach (ushort num in a)
		{
			if (num == 0)
			{
				if (stringBuilder.Length > 0)
				{
					list.Add(stringBuilder.ToString());
					stringBuilder.Clear();
				}
			}
			else
			{
				stringBuilder.Append((char)num);
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return string.Join("_", from x in list
			select x.Trim() into x
			where x.Length > 0
			select x);
	}

	private static string BuildMonitorName(string raw, string vendorCode, string vendorName, string monitorId, bool isDellMachine, out string panelModel, out string oemPart, out string normRaw)
	{
		panelModel = "";
		oemPart = "";
		normRaw = (raw ?? "").Trim();
		string text = (vendorCode ?? "").Trim();
		if (string.IsNullOrWhiteSpace(raw))
		{
			return (string.IsNullOrEmpty(vendorName) ? text : vendorName) + " " + monitorId;
		}
		raw = raw.Trim();
		if (isDellMachine && raw.IndexOf('_') < 0)
		{
			Match match = Regex.Match(raw, "^([A-Za-z0-9]{5})(\\d{3}[A-Za-z]{2,4}\\d?)$");
			if (match.Success)
			{
				raw = match.Groups[1].Value + "_" + match.Groups[2].Value;
			}
		}
		normRaw = raw;
		if (isDellMachine && raw.IndexOf('_') > 0)
		{
			string[] array = raw.Split('_');
			string text2 = array[0].Trim();
			string text3 = string.Join("_", array.Skip(1)).Trim();
			if (text2.Length == 5 && Regex.IsMatch(text2, "^[A-Za-z0-9]{5}$") && text3.Length > 0)
			{
				if (char.IsDigit(text3[0]))
				{
					text3 = NotebookPrefix(text) + text3;
				}
				panelModel = text3;
				oemPart = "Dell " + text2;
				return ((text.Length > 0) ? (text + " ") : "") + text3 + " (" + oemPart + ")";
			}
		}
		panelModel = raw;
		if (text.Length > 0 && raw.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return raw;
		}
		return ((text.Length > 0) ? (text + " ") : "") + raw;
	}

	private void AttachGoogleIn(string section, string field, string url, string buttonText)
	{
		if (InfoRow.IsSafeWebUrl(url))
		{
			InfoRow infoRow = (_cur ?? _out).FindLast((InfoRow x) => x.Page == "disp" && x.Section == section && x.Field == field);
			if (infoRow != null)
			{
				infoRow.GoogleUrl = url;
				infoRow.GoogleButtonText = buttonText;
			}
		}
	}

	private void Display()
	{
		Dictionary<string, WmiObj> dictionary = (from x in Wmi.Query("WmiMonitorBasicDisplayParams", "root\\wmi", null, "Display")
			group x by x.S("InstanceName")).ToDictionary((IGrouping<string, WmiObj> g) => g.Key, (IGrouping<string, WmiObj> g) => g.First());
		Dictionary<string, WmiObj> dictionary2 = (from x in Wmi.Query("WmiMonitorBrightness", "root\\wmi", null, "Display")
			group x by x.S("InstanceName")).ToDictionary((IGrouping<string, WmiObj> g) => g.Key, (IGrouping<string, WmiObj> g) => g.First());
		WmiObj wmiObj = _gpus.FirstOrDefault((WmiObj g) => g.L("CurrentHorizontalResolution") > 0 && g.L("CurrentRefreshRate") > 0) ?? _gpus.FirstOrDefault((WmiObj g) => g.L("CurrentHorizontalResolution") > 0) ?? _gpus.FirstOrDefault();
		List<WmiObj> list = Wmi.Query("WmiMonitorID", "root\\wmi", null, "Display").ToList();
		Dictionary<string, long> conn = (from x in Wmi.Query("WmiMonitorConnectionParams", "root\\wmi", null, "Display", "*", quiet: true)
			group x by x.S("InstanceName")).ToDictionary((IGrouping<string, WmiObj> g) => g.Key, (IGrouping<string, WmiObj> g) => g.First().L("VideoOutputTechnology"));
		string text = list.Select((WmiObj m) => m.S("InstanceName")).FirstOrDefault(IsInternal) ?? ((list.Count > 0) ? list[0].S("InstanceName") : "");
		List<DdcInfo> all = DdcCi.ReadAll();
		List<DxgiLuminance.OutInfo> list2 = DxgiLuminance.Read();
		bool flag = list2.Count > 0 && list2.Count == list.Count;
		int num = 0;
		List<string> list3 = new List<string>();
		foreach (WmiObj item in list)
		{
			num++;
			string text2 = item.S("InstanceName");
			string value = item.Decode("UserFriendlyName");
			string text3 = item.Decode("ManufacturerName");
			string text4 = item.Decode("ProductCodeID");
			dictionary.TryGetValue(text2, out var value2);
			byte[] edidBytes = GetEdidBytes(text2);
			Edid edid = Edid.Parse(edidBytes);
			bool flag2 = edidBytes != null && edidBytes.Length >= 128;
			EdidDescriptorStrings(edidBytes, out var monName, out var partNo, out var serial);
			string text5 = ((edid != null) ? edid.PnP : text3);
			string text6 = ((edid != null) ? edid.Product : text4);
			string text7 = (text5 + text6).Trim();
			string text8 = text5;
			string text9 = PnpIdDb.Lookup(text5);
			if (!string.IsNullOrEmpty(text5) && PanelMfg.TryGetValue(text5, out var value3))
			{
				text8 = value3;
			}
			else if (text9 != null)
			{
				text8 = text9;
			}
			else if (text5 != null && text5.Length == 3 && PnpIdDb.Count > 0)
			{
				AppTelemetryService.ReportMissing("pnp", text5);
			}
			List<string> list4 = (from x in partNo.Split(new string[1] { " / " }, StringSplitOptions.RemoveEmptyEntries)
				select x.Trim() into x
				where x.Length > 0
				select x).ToList();
			string text10 = DecodeKeepSeparators(item.Raw("UserFriendlyName") as ushort[]);
			string raw;
			if (list4.Count > 0)
			{
				raw = string.Join("_", list4);
			}
			else if (monName.Length > 0)
			{
				raw = monName;
			}
			else
			{
				raw = ((text10.Length > 0 && !IsGenericMonitorName(text10)) ? text10 : "");
			}
			InlineArray5<string> buffer = default;
			buffer[0] = Sx(_cs, "Manufacturer");
			buffer[1] = Sx(_cs, "Model");
			buffer[2] = Sx(_bb, "Manufacturer");
			buffer[3] = Sx(_bios, "Manufacturer");
			buffer[4] = Sx(_csp, "Vendor");
			bool isDellMachine = Regex.IsMatch(string.Join(" ", (ReadOnlySpan<string?>)buffer), "(?i)dell");
			string text11 = BuildMonitorName(raw, text5, text8, text7, isDellMachine, out var panelModel, out var oemPart, out var normRaw);
			raw = normRaw;
			string text12 = text11;
			string text13 = text7;
			string text14 = raw;
			int num2 = 0;
			int num3 = 0;
			if (edid != null && edid.Wmm > 0)
			{
				num2 = edid.Wmm;
				num3 = edid.Hmm;
			}
			else if (value2 != null && value2.L("MaxHorizontalImageSize") > 0)
			{
				num2 = (int)value2.L("MaxHorizontalImageSize") * 10;
				num3 = (int)value2.L("MaxVerticalImageSize") * 10;
			}
			double num4 = ((num2 > 0 && num3 > 0) ? (Math.Sqrt((double)num2 * (double)num2 + (double)num3 * (double)num3) / 25.4) : 0.0);
			double rawDiag = num4;
			InlineArray3<string> buffer2 = default;
			buffer2[0] = text12;
			buffer2[1] = panelModel;
			buffer2[2] = text14;
			double num5 = SnapInches(rawDiag, string.Join(" ", (ReadOnlySpan<string?>)buffer2));
			string text15 = ((num5 > 0.0) ? (num5.ToString("F1", Inv) + "\"") : "");
			DxgiLuminance.OutInfo outInfo = (flag ? list2[num - 1] : null);
			int num6 = (int)((outInfo != null && outInfo.CurW > 0) ? outInfo.CurW : ((wmiObj != null) ? wmiObj.L("CurrentHorizontalResolution") : 0));
			int num7 = (int)((outInfo != null && outInfo.CurH > 0) ? outInfo.CurH : ((wmiObj != null) ? wmiObj.L("CurrentVerticalResolution") : 0));
			int num8 = (int)((outInfo != null && outInfo.CurHz > 0) ? outInfo.CurHz : ((wmiObj != null) ? wmiObj.L("CurrentRefreshRate") : 0));
			if ((num6 <= 0 || num8 <= 0) && DxgiLuminance.TryGetDisplayMode(null, out var w, out var h, out var hz))
			{
				if (num6 <= 0)
				{
					num6 = w;
					num7 = h;
				}
				if (num8 <= 0)
				{
					num8 = hz;
				}
			}
			EdidMode nat = ((edid != null && edid.Modes.Count > 0) ? edid.Modes[0] : null);
			int num9 = ((nat != null) ? nat.W : num6);
			int num10 = ((nat != null) ? nat.H : num7);
			string text16 = ResLabel(num9, num10);
			string text17;
			if (num5 > 0.0)
			{
				text17 = num5.ToString("F1", Inv) + "\" LCD" + ((text16.Length > 0) ? (" (" + text16 + ")") : "");
			}
			else
			{
				text17 = ((text16.Length > 0) ? ("LCD (" + text16 + ")") : "");
			}
			Put("sum", "Màn hình", "disp", "Màn hình", (text15.Length > 0) ? (text12 + "   [" + text15 + "]") : text12, link: true);
			string sec = $"Màn hình #{num}  -  {text12}";
			Put("disp", sec, "disp", "Tên màn hình", text12, link: true, hi: true, "", "EDID 0xFC / 0xFE + WMI");
			Put("disp", sec, "disp", "Mã định danh màn hình", text13, link: false, hi: true, "", "EDID byte 8-11 (Vendor + Product ID)");
			Put("disp", sec, "disp", "Mã mô tả nhà sản xuất", text14, link: false, hi: true, "", (partNo.Length > 0) ? "EDID Descriptor 0xFE" : "EDID Descriptor 0xFC");
			Put("disp", sec, "disp", "Loại màn hình", text17, link: false, hi: true, "", "Kích thước + độ phân giải gốc");
			int maxW = 0;
			int maxH = 0;
			if (edid != null)
			{
				foreach (EdidMode mode in edid.Modes)
				{
					TakeRes(mode.W, mode.H);
				}
			}
			if (nat != null)
			{
				TakeRes(nat.W, nat.H);
			}
			TakeRes(num6, num7);
			if (maxW > 0)
			{
				Put("disp", sec, "disp", "Độ phân giải tối đa", $"{maxW} x {maxH}", link: false, hi: true);
			}
			int num11 = 0;
			if (edid != null)
			{
				foreach (EdidMode mode2 in edid.Modes)
				{
					num11 = Math.Max(num11, (int)Math.Round(mode2.Hz));
				}
			}
			if (nat != null)
			{
				num11 = Math.Max(num11, (int)Math.Round(nat.Hz));
			}
			if (num11 <= 0 && wmiObj != null)
			{
				num11 = (int)wmiObj.L("MaxRefreshRate");
			}
			num11 = Math.Max(num11, num8);
			if (num11 > 0)
			{
				Put("disp", sec, "disp", "Tần số quét tối đa", num11 + " Hz", link: false, hi: true);
			}
			int num12 = 0;
			string src = "";
			if (outInfo != null)
			{
				double num13 = ((outInfo.Max > 0.0) ? outInfo.Max : outInfo.MaxFull);
				if (num13 > 0.0 && Math.Abs(num13 - 270.0) > 0.5)
				{
					num12 = (int)Math.Round(num13);
					src = "Windows API (DXGI MaxLuminance)";
				}
			}
			if (num12 <= 0 && edid != null && edid.MaxLum > 0)
			{
				num12 = edid.MaxLum;
				src = "EDID (khối HDR Static Metadata)";
			}
			Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["name"] = text12,
				["monitor_id"] = text13,
				["descriptor"] = text14,
				["monitor_type"] = text17,
				["panel_code"] = panelModel,
				["oem_part"] = oemPart,
				["vendor"] = text8,
				["size_inch"] = ((num5 > 0.0) ? num5.ToString("F1", Inv) : ""),
				["resolution"] = ((num9 > 0 && num10 > 0) ? (num9 + "x" + num10) : "")
			};
			string text18 = SearchQueryService.PanelBase(fields);
			string baseQuery = SearchQueryService.PanelBase(fields, SearchQueryService.DefaultPanelKeyFields);
			string fieldsJson = SearchQueryService.PanelFieldsJson(fields);
			string text19 = SpecSearch.PanelSubject(baseQuery, _model, num5);
			string text20 = SpecSearch.PanelBrightness(text19) ?? "";
			string url = SpecSearch.PanelContrast(text19) ?? "";
			string url2 = SpecSearch.PanelGamut(text19) ?? "";
			string url3 = SpecSearch.PanelRefresh(text19) ?? "";
			string googleUrl = SpecSearch.PanelType(text19) ?? "";
			AttachGoogleIn(sec, "Tần số quét tối đa", url3, "Tra cứu trên Google để đối chiếu thông số chuẩn");
			string panelKeyword = PanelSpecDb.BuildKeyword(text12, text13, text14, text17, text8, panelModel);
			int num14 = ((nat != null) ? ((int)Math.Round((from m in edid.Modes
				where m.W == nat.W && m.H == nat.H
				select m.Hz).DefaultIfEmpty(nat.Hz).Max())) : 0);
			PanelMatch offline = null;
			PanelMatch offline2 = null;
			try
			{
				string text21 = PanelSpecDb.KeywordKey(text18);
				PanelMatch panelMatch = ((text21.Length > 0) ? PanelSpecDb.Find(text21) : null);
				if (panelMatch != null && panelMatch.Exact)
				{
					offline = panelMatch;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Display.PanelDb", ex);
			}
			string text22 = HwDbCache.PanelFingerprint(edidBytes, text18);
			list3.Add(text22);
			bool forceRefreshPending = AppTelemetryService.ForceRefreshPending;
			PanelCacheEntry live = null;
			if (text18.Length >= 8)
			{
				try
				{
					live = HwDbCache.PanelGetAny(text22, text18);
					string text23 = "";
					if (edid != null && edid.Rx > 0.1)
					{
						(double, double)[] tri = new (double, double)[3]
						{
							(edid.Rx, edid.Ry),
							(edid.Gx, edid.Gy),
							(edid.Bx, edid.By)
						};
						text23 = Gamut.Cover(tri, Gamut.Ntsc).ToString(Inv) + "/" + Gamut.Cover(tri, Gamut.SRgb).ToString(Inv);
					}
					InlineArray5<string> buffer3 = default;
					buffer3[0] = ((num5 > 0.0) ? num5.ToString("F1", Inv) : "");
					buffer3[1] = ((num9 > 0 && num10 > 0) ? (num9 + "x" + num10) : "");
					buffer3[2] = ((num14 > 0) ? num14.ToString(Inv) : "");
					buffer3[3] = _model ?? "";
					buffer3[4] = text23;
					string hint = string.Join("|", (ReadOnlySpan<string?>)buffer3);
					AppTelemetryService.RequestPanelLookup(text22, text18, hint, forceRefreshPending, fieldsJson);
				}
				catch (Exception ex2)
				{
					Diag.Silent("Display.PanelLive", ex2);
				}
			}
			PanelFacts facts = PanelFacts.Resolve(live, offline, offline2, PanelSpecDb.Source);
			if (num12 > 0)
			{
				Put("disp", sec, "disp", "Độ sáng tối đa", $"{num12} nits (cd/m²) (Bấm vào đây để đối soát Google ↗)", link: false, hi: true, text20, src);
			}
			else if (facts.Nits > 0)
			{
				string gamut = facts.Gamut;
				(_cur ?? _out).Add(new InfoRow
				{
					Page = "disp",
					Section = sec,
					Icon = "disp",
					Field = "Độ sáng tối đa",
					Value = facts.Label(facts.NitsText) + ((gamut.Length > 0 && !gamut.Contains(" / ")) ? ("  ·  " + gamut) : "") + ((facts.Variant.Length > 0) ? (" - biến thể " + facts.Variant) : "") + facts.CheckNote,
					IsHighlight = true,
					State = facts.State,
					Source = facts.SourceText,
					SourceKey = facts.SourceKey,
					GoogleUrl = text20,
					GoogleButtonText = "Tra cứu trên Google để đối chiếu thông số chuẩn"
				});
				if (facts.SourceUrl.Length > 0 && InfoRow.IsSafeWebUrl(facts.SourceUrl))
				{
					Put("disp", sec, "disp", "Trang nguồn tham khảo (tấm nền)", SourceDomainLabel(facts.SourceUrl), link: true, hi: false, facts.SourceUrl, facts.SourceText);
				}
			}
			else if (facts.HasRecord)
			{
				Put("disp", sec, "disp", "Độ sáng tối đa", "N/A - Windows (DXGI) / EDID không khai báo; CSDL màn hình có bản ghi nhưng nguồn không ghi độ sáng (Bấm vào đây để tra Google ↗)", link: false, hi: false, text20, facts.SourceText);
				SetLastState("NA");
			}
			else if (facts.KnownUnknown)
			{
				Put("disp", sec, "disp", "Độ sáng tối đa", "N/A - chưa có trong CSDL màn hình CA05 (đã hỏi máy chủ; máy chủ có thông số là tự tải về" + ((facts.RetryText.Length > 0) ? (", hỏi lại đầy đủ sau " + facts.RetryText) : "") + ") · bấm Google ↗ để tra theo khóa nhận dạng", link: false, hi: false, text20, "CSDL màn hình CA05 - chưa có mã này");
				SetLastState("NA");
			}
			else
			{
				Put("disp", sec, "disp", "Độ sáng tối đa", "N/A - Windows (DXGI) và EDID của tấm nền không khai báo độ sáng tối đa" + ((text18.Length >= 8) ? "; đang tra CSDL màn hình CA05 theo khóa nhận dạng (tự hỏi lại đến khi có kết quả, có là tự cập nhật)" : "") + " (Bấm vào đây để tra Google ↗)", link: false, hi: false, text20, "Không có nguồn khai báo");
				SetLastState("NA");
			}
			PanelSpecDb.PanelTypeResult panelTypeResult = ((facts.PanelType.Length <= 0) ? PanelSpecDb.PanelTypeOf(null, null) : new PanelSpecDb.PanelTypeResult
			{
				Text = facts.Label(facts.PanelType),
				State = facts.State,
				Source = facts.SourceText,
				SourceKey = facts.SourceKey
			});
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "disp",
				Section = sec,
				Icon = "disp",
				Field = "Loại tấm nền",
				Value = panelTypeResult.Text,
				State = panelTypeResult.State,
				IsHighlight = (panelTypeResult.State == ""),
				Source = panelTypeResult.Source,
				SourceKey = panelTypeResult.SourceKey,
				GoogleUrl = googleUrl,
				GoogleButtonText = (panelTypeResult.Known ? "Tra cứu trên Google để đối chiếu thông số chuẩn" : "Tra cứu trên Google để đối chiếu thông số chuẩn")
			});
			SpecRow("Độ tương phản", facts.Contrast, url);
			if (edid != null && edid.Rx > 0.1)
			{
				(double, double)[] tri2 = new (double, double)[3]
				{
					(edid.Rx, edid.Ry),
					(edid.Gx, edid.Gy),
					(edid.Bx, edid.By)
				};
				int num15 = Gamut.Cover(tri2, Gamut.SRgb);
				int num16 = Gamut.Cover(tri2, Gamut.Ntsc);
				Put("disp", sec, "disp", "Dải màu", $"{num15}% sRGB · {num16}% NTSC (tính từ tọa độ màu EDID)", link: false, hi: true, "", "EDID Chromaticity (byte 25-34) - tính toán");
				if (facts.Gamut.Length > 0 && Gamut.Conflicts(facts.Gamut, num15, num16))
				{
					InfoRow infoRow = (_cur ?? _out).LastOrDefault();
					if (infoRow != null && infoRow.Field == "Dải màu")
					{
						infoRow.Tip = "CSDL màn hình ghi " + facts.Gamut + " - lệch nhiều so với số tính từ EDID. Một số tấm nền ghi tọa độ màu mặc định trong EDID, nên hãy kiểm tra lại bằng nút Google.";
					}
				}
				AttachGoogleIn(sec, "Dải màu", url2, "Tra cứu trên Google để đối chiếu thông số chuẩn");
			}
			else
			{
				SpecRow("Dải màu", facts.Gamut, url2);
			}
			if (text2 == text)
			{
				_qs.PanelInches = ((num5 > 0.0) ? num5 : 0.0);
				if (nat != null)
				{
					_qs.ResW = nat.W;
					_qs.ResH = nat.H;
				}
				else if (num6 > 0 && num7 > 0)
				{
					_qs.ResW = num6;
					_qs.ResH = num7;
				}
				int num17 = ((edid != null && nat != null) ? ((int)Math.Round((from m in edid.Modes
					where m.W == nat.W && m.H == nat.H
					select m.Hz).DefaultIfEmpty(0.0).Max())) : 0);
				if (num17 <= 0 && num8 > 0)
				{
					num17 = num8;
				}
				_qs.RefreshHz = num17;
				if (panelTypeResult.Known)
				{
					_qs.PanelType = (panelTypeResult.Text.StartsWith("Phỏng đoán ", StringComparison.Ordinal) ? panelTypeResult.Text.Substring("Phỏng đoán ".Length) : panelTypeResult.Text);
					_qs.PanelTypeGuess = panelTypeResult.State == "Est";
				}
				_qs.PanelKeyword = panelKeyword;
				_qs.PanelLookupId = text19;
			}
			bool flag3 = edid != null && !string.IsNullOrEmpty(edid.Hdr) && edid.Hdr.IndexOf("HDR", StringComparison.OrdinalIgnoreCase) >= 0;
			bool flag4 = outInfo != null && (outInfo.ColorSpace == 12 || outInfo.ColorSpace == 14);
			bool flag5 = flag3 | flag4;
			Collector collector = this;
			string section = sec;
			string value4 = (flag5 ? "HDR" : "SDR");
			bool hi = flag5;
			string src2;
			if (flag3)
			{
				src2 = "EDID: " + edid.Hdr;
			}
			else
			{
				src2 = (flag4 ? "Windows API (DXGI ColorSpace)" : "EDID không khai báo HDR");
			}
			collector.Put("disp", section, "disp", "Công nghệ màn", value4, link: false, hi, "", src2);
			int result = 0;
			if (edid != null && !string.IsNullOrEmpty(edid.Depth))
			{
				Match match = Regex.Match(edid.Depth, "\\d+");
				if (match.Success)
				{
					int.TryParse(match.Value, out result);
				}
			}
			int num18 = (int)(outInfo?.Bits ?? 0);
			int num19 = Math.Max(result, num18);
			string src3;
			if (num19 != 0)
			{
				src3 = ((result >= num18) ? "EDID (Video Input Definition)" : "Windows API (DXGI BitsPerColor)");
			}
			else
			{
				src3 = "";
			}
			if (num19 > 0)
			{
				Put("disp", sec, "disp", "Độ sâu màu", FmtBitDepth(num19), link: false, hi: true, "", src3);
			}
			else
			{
				Put("disp", sec, "disp", "Độ sâu màu", "Không khai báo qua EDID / Windows", link: false, hi: false, "", "Chưa công bố");
				List<InfoRow> list5 = _cur ?? _out;
				if (list5.Count > 0)
				{
					list5[list5.Count - 1].State = "NA";
				}
			}
			DdcInfo ddcInfo = DdcCi.Match(all, text2);
			if (dictionary2.TryGetValue(text2, out var value5) && value5.L("CurrentBrightness") >= 0)
			{
				Put("disp", sec, "disp", "Độ sáng hiện tại", value5.L("CurrentBrightness") + "%", link: false, hi: true, "", "WMI");
			}
			else if (ddcInfo != null && ddcInfo.Brightness >= 0)
			{
				Put("disp", sec, "disp", "Độ sáng hiện tại", (int)Math.Round((double)ddcInfo.Brightness * 100.0 / (double)ddcInfo.BrightnessMax) + "%", link: false, hi: true, "", "Phần cứng: DDC/CI (VCP 0x10)");
			}
			if (ddcInfo != null && ddcInfo.Model.Length > 0)
			{
				Put("disp", sec, "disp", "Model trong firmware màn hình", ddcInfo.Model, link: false, hi: false, "", "Phần cứng: DDC/CI (chuỗi khả năng MCCS)");
			}
			if (ddcInfo != null && ddcInfo.MccsVersion.Length > 0)
			{
				Put("disp", sec, "disp", "Phiên bản MCCS (DDC/CI)", ddcInfo.MccsVersion, link: false, hi: false, "", "Phần cứng: DDC/CI (chuỗi khả năng MCCS)");
			}
			if (num5 > 0.0)
			{
				Put("disp", sec, "disp", "Kích thước hiển thị", (num2 > 0) ? $"{num5.ToString("F1", Inv)}\" (EDID: {num2} x {num3} mm = {num4.ToString("F2", Inv)}\" đo theo đường chéo; số inch danh nghĩa làm tròn theo cỡ chuẩn)" : (num5.ToString("F1", Inv) + "\""), link: false, hi: false, "", (edid != null && edid.Wmm > 0) ? "EDID Detailed Timing" : "WMI WmiMonitorBasicDisplayParams");
			}
			int num20 = (int)((nat != null) ? nat.W : ((wmiObj != null) ? wmiObj.L("CurrentHorizontalResolution") : 0));
			int num21 = (int)((nat != null) ? nat.H : ((wmiObj != null) ? wmiObj.L("CurrentVerticalResolution") : 0));
			if (num5 > 0.0 && num20 > 0 && num21 > 0)
			{
				Put("disp", sec, "disp", "Mật độ điểm ảnh (PPI)", Math.Round(Math.Sqrt((double)num20 * (double)num20 + (double)num21 * (double)num21) / num5) + " ppi");
			}
			if (num20 > 0 && num21 > 0)
			{
				double num22 = Math.Round((double)num20 / (double)num21, 2);
				string value6;
				if (num22 == 1.78)
				{
					value6 = "16:9";
				}
				else if (num22 == 1.6)
				{
					value6 = "16:10";
				}
				else if (num22 == 1.33)
				{
					value6 = "4:3";
				}
				else if (num22 == 2.33)
				{
					value6 = "21:9";
				}
				else
				{
					value6 = ((num22 == 1.5) ? "3:2" : (num22.ToString(Inv) + " : 1"));
				}
				Put("disp", sec, "disp", "Tỷ lệ khung hình", value6);
			}
			if (flag2 && edidBytes[23] != byte.MaxValue)
			{
				Put("disp", sec, "disp", "Hệ số Gamma", ((double)(edidBytes[23] + 100) / 100.0).ToString("F2", Inv));
			}
			Put("disp", sec, "disp", "Mã tấm nền (Panel Model)", panelModel, link: false, hi: false, "", "Bóc tách từ chuỗi EDID");
			if (oemPart.Length > 0)
			{
				Put("disp", sec, "disp", "Mã linh kiện OEM (Part Number)", oemPart, link: false, hi: false, "", "EDID 0xFE");
			}
			Collector collector2 = this;
			string section2 = sec;
			string value7;
			if (string.IsNullOrEmpty(text5))
			{
				value7 = text8;
			}
			else
			{
				value7 = ((text8 == text5) ? text5 : (text8 + " (" + text5 + ")"));
			}
			collector2.Put("disp", section2, "disp", "Nhà sản xuất", value7, link: false, hi: false, "", "EDID byte 8-9");
			if (text9 != null && !string.Equals(text9, text8, StringComparison.OrdinalIgnoreCase))
			{
				Put("disp", sec, "disp", "Tên đăng ký mã hãng (UEFI PNP ID)", text9 + " (" + text5 + ")", link: false, hi: false, "", PnpIdDb.Source);
			}
			if (monName.Length > 0)
			{
				Put("disp", sec, "disp", "Tên màn hình (EDID 0xFC)", monName, link: false, hi: false, "", "EDID Descriptor 0xFC");
			}
			if (partNo.Length > 0)
			{
				Put("disp", sec, "disp", "Chuỗi ký tự hãng (EDID 0xFE)", partNo, link: false, hi: false, "", "EDID Descriptor 0xFE");
			}
			if (!string.IsNullOrWhiteSpace(value))
			{
				Put("disp", sec, "disp", "Tên thân thiện (WMI UserFriendlyName)", value, link: false, hi: false, "", "WMI WmiMonitorID");
			}
			if (!string.IsNullOrWhiteSpace(text3))
			{
				Put("disp", sec, "disp", "Mã hãng (WMI ManufacturerName)", text3, link: false, hi: false, "", "WMI WmiMonitorID");
			}
			if (!string.IsNullOrWhiteSpace(text4))
			{
				Put("disp", sec, "disp", "Mã sản phẩm (WMI ProductCodeID)", text4, link: false, hi: false, "", "WMI WmiMonitorID");
			}
			if (serial.Length > 0)
			{
				Put("disp", sec, "disp", "Số Serial", serial);
			}
			if (edid != null && edid.Rx > 0.1)
			{
				(double, double)[] array = new (double, double)[3]
				{
					(edid.Rx, edid.Ry),
					(edid.Gx, edid.Gy),
					(edid.Bx, edid.By)
				};
				Put("disp", sec, "disp", "Tọa độ màu R / G / B (EDID, CIE 1931 xy)", $"R {xy(array[0])}   G {xy(array[1])}   B {xy(array[2])}", link: false, hi: false, "", "EDID Chromaticity (byte 25-34)");
				Put("disp", sec, "disp", "Độ phủ màu sRGB", Gamut.Cover(array, Gamut.SRgb) + "%   (tính theo tọa độ màu EDID khai báo, không gian xy - chưa phải số đo thực tế)", link: false, hi: false, "", "EDID Chromaticity (byte 25-34) - tính toán");
				AttachGoogleIn(sec, "Độ phủ màu sRGB", url2, "Tra cứu trên Google để đối chiếu thông số chuẩn");
				Put("disp", sec, "disp", "Độ phủ màu DCI-P3", Gamut.Cover(array, Gamut.P3) + "%   (tính theo tọa độ màu EDID khai báo, không gian xy - chưa phải số đo thực tế)", link: false, hi: false, "", "EDID Chromaticity (byte 25-34) - tính toán");
				Put("disp", sec, "disp", "Độ phủ màu Adobe RGB", Gamut.Cover(array, Gamut.AdobeRgb) + "%   (tính theo tọa độ màu EDID khai báo, không gian xy - chưa phải số đo thực tế)", link: false, hi: false, "", "EDID Chromaticity (byte 25-34) - tính toán");
			}
			void SpecRow(string field, string v, string googleUrl2)
			{
				if (v.Length != 0)
				{
					(_cur ?? _out).Add(new InfoRow
					{
						Page = "disp",
						Section = sec,
						Icon = "disp",
						Field = field,
						Value = facts.Label(v),
						State = facts.State,
						IsHighlight = facts.Verified,
						Source = facts.SourceText,
						SourceKey = facts.SourceKey,
						GoogleUrl = googleUrl2,
						GoogleButtonText = "Tra cứu trên Google để đối chiếu thông số chuẩn"
					});
				}
			}
			void TakeRes(int num23, int num24)
			{
				if (num23 > 0 && num24 > 0 && (long)num23 * (long)num24 > (long)maxW * (long)maxH)
				{
					maxW = num23;
					maxH = num24;
				}
			}
		}
		try
		{
			HwDbCache.PanelSyncHardware(list3);
		}
		catch (Exception ex3)
		{
			Diag.Silent("Display.PanelSyncHw", ex3);
		}
		bool IsInternal(string instance)
		{
			if (conn.TryGetValue(instance, out var value8))
			{
				if (value8 != 2147483648u && value8 != int.MinValue && value8 != 11 && value8 != 6 && value8 != 13)
				{
					return value8 == 16;
				}
				return true;
			}
			return false;
		}
		static string xy((double X, double Y) c)
		{
			return "(" + c.X.ToString("0.000", Inv) + ", " + c.Y.ToString("0.000", Inv) + ")";
		}
	}

	public static string NaSubject(InfoRow r)
	{
		string input = r.Section ?? "";
		input = Regex.Replace(input, "\\s*·\\s*Thông số kỹ thuật thêm.*$", "");
		input = Regex.Replace(input, "^[^:#]*#\\d+\\s*[-:]\\s*", "");
		string text;
		if (input.Trim().Length < 3)
		{
			text = r.Page;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = input.Trim();
		}
		return text;
	}

	public static string NaLookup(string subject, string field, out string basis)
	{
		basis = "";
		try
		{
			IReadOnlyDictionary<string, string> readOnlyDictionary = GuessDb.Find("nafield", subject + field);
			if (readOnlyDictionary == null || !NaFieldPolicy.RowMatches(GuessDb.Get(readOnlyDictionary, "Subject"), GuessDb.Get(readOnlyDictionary, "Field"), subject, field))
			{
				return null;
			}
			basis = GuessDb.Get(readOnlyDictionary, "Basis");
			string text = GuessDb.Get(readOnlyDictionary, "Value");
			return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static bool NaReport(string subject, string field, string facts)
	{
		try
		{
			return AppTelemetryService.ReportMissing("nafield", subject + " :: " + field, facts ?? "");
		}
		catch (Exception ex)
		{
			Diag.Silent("NaReport", ex);
			return false;
		}
	}

	private void FillNaFromWeb()
	{
		int num = 0;
		foreach (InfoRow item in _out)
		{
			if (item == null || item.Live != null || !NaPages.Contains(item.Page ?? ""))
			{
				continue;
			}
			string text = (item.Value ?? "").Trim();
			if (!(text == "N/A") && !text.StartsWith("N/A ", StringComparison.Ordinal) && !text.StartsWith("N/A -", StringComparison.Ordinal) && !text.StartsWith("N/A (", StringComparison.Ordinal))
			{
				continue;
			}
			string subject = NaSubject(item);
			string text2 = (item.Field ?? "").Trim();
			if (text2.Length != 0 && !NaFieldPolicy.Skip(item.Page, text2))
			{
				string text3 = NaLookup(subject, text2, out var basis);
				if (text3 != null)
				{
					item.Value = "Phỏng đoán " + GuessNotice.StripGuessWord(text3);
					item.State = "Est";
					item.Source = "Web CA05 (Gemini AI) - phỏng đoán, máy không đọc được ô này" + ((basis.Length > 0) ? (" · " + basis) : "");
				}
				else if (num < 20 && NaReport(subject, text2, "page " + item.Page))
				{
					num++;
				}
			}
		}
	}

	private void Storage()
	{
		Dictionary<string, WmiObj> dictionary = (from x in Wmi.Query("MSFT_PhysicalDisk", "root\\microsoft\\windows\\storage", null, "Storage")
			group x by x.S("DeviceId")).ToDictionary((IGrouping<string, WmiObj> g) => g.Key, (IGrouping<string, WmiObj> g) => g.First());
		Dictionary<string, WmiObj> dictionary2 = (from x in Wmi.Query("MSFT_StorageReliabilityCounter", "root\\microsoft\\windows\\storage", null, "Storage")
			group x by x.S("DeviceId")).ToDictionary((IGrouping<string, WmiObj> g) => g.Key, (IGrouping<string, WmiObj> g) => g.First());
		Dictionary<int, string> dictionary3 = new Dictionary<int, string>
		{
			[3] = "HDD",
			[4] = "SSD",
			[5] = "SCM"
		};
		Dictionary<int, string> dictionary4 = new Dictionary<int, string>
		{
			[1] = "SCSI",
			[2] = "ATAPI",
			[3] = "ATA",
			[4] = "1394",
			[6] = "Fibre",
			[7] = "USB",
			[8] = "RAID",
			[9] = "iSCSI",
			[10] = "SAS",
			[11] = "SATA",
			[12] = "SD",
			[13] = "MMC",
			[16] = "Storage Spaces",
			[17] = "NVMe"
		};
		StorageSmart[] lhm = new StorageSmart[0];
		try
		{
			App.Sensors.WaitForFirstSample(4000);
			lhm = App.Sensors.StorageSmartData;
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Warn", "Không lấy được SMART từ SensorService: " + Diag.Reason(ex), ex);
		}
		DiskInfoContext ctx = DiskInfoService.CreateContext(lhm, _disks.Count);
		List<DiskDriveInfo> list = new List<DiskDriveInfo>();
		int num = 0;
		foreach (WmiObj disk in _disks)
		{
			num++;
			dictionary.TryGetValue(disk.S("Index"), out var value);
			dictionary3.TryGetValue((int)((value != null) ? value.L("MediaType") : 0), out var value2);
			dictionary4.TryGetValue((int)((value != null) ? value.L("BusType") : 0), out var value3);
			WmiObj value4 = null;
			if (value != null)
			{
				dictionary2.TryGetValue(value.S("DeviceId"), out value4);
			}
			if (value4 == null && value != null && value.S("ObjectId").Length > 0)
			{
				List<WmiObj> list2 = Wmi.Wql("ASSOCIATORS OF {MSFT_PhysicalDisk.ObjectId=\"" + Wmi.EscapeKey(value.S("ObjectId")) + "\"} WHERE ResultClass = MSFT_StorageReliabilityCounter", "root\\microsoft\\windows\\storage", "Storage", quiet: true);
				if (list2.Count > 0)
				{
					value4 = list2[0];
				}
			}
			DiskDriveInfo diskDriveInfo;
			try
			{
				diskDriveInfo = DiskInfoService.Read(ctx, disk, value, value4, value3, value2);
			}
			catch (Exception ex2)
			{
				Diag.Log("Storage", "Error", $"Phân tích ổ #{num} '{disk.S("Model")}' lỗi: " + Diag.Reason(ex2), ex2);
				diskDriveInfo = new DiskDriveInfo
				{
					Index = (int)disk.L("Index"),
					Model = disk.S("Model"),
					CapacityBytes = disk.L("Size"),
					MediaType = (value2 ?? ""),
					BusType = (value3 ?? ""),
					Firmware = disk.S("FirmwareRevision"),
					SerialNumber = disk.S("SerialNumber")
				};
			}
			list.Add(diskDriveInfo);
			string value5 = string.Join(" / ", new string[2] { value2, value3 }.Where((string x) => !string.IsNullOrEmpty(x)));
			Put(new string[2] { "sum", "sto" }, "Ổ cứng", "disk", "Ổ đĩa", $"{diskDriveInfo.Model}   ({GB0(diskDriveInfo.CapacityBytes)})   [{value5}]", link: true);
			EmitDiskRows($"Ổ cứng #{num}  -  {diskDriveInfo.Model}", disk, diskDriveInfo, value4, value2, value3);
		}
		try
		{
			Dictionary<int, List<string>> dictionary5 = ReadDriveLetters();
			foreach (DiskDriveInfo item in list)
			{
				if (dictionary5.TryGetValue(item.Index, out var value6))
				{
					item.DriveLetters.AddRange(value6);
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Log("Storage", "Warn", "Ghép ký tự phân vùng cho ổ đĩa lỗi: " + Diag.Reason(ex3), ex3);
		}
		DiskDrives = list;
		long num2 = 0L;
		long num3 = 0L;
		string[] pages = new string[2] { "sum", "sto" };
		foreach (WmiObj item2 in from x in Wmi.Query("Win32_LogicalDisk", "root\\cimv2", null, "Storage")
			where (x.L("DriveType") == 2 || x.L("DriveType") == 3) && x.L("Size") > 0
			select x)
		{
			long num4 = item2.L("Size");
			long num5 = item2.L("FreeSpace");
			num2 += num4;
			num3 += num5;
			double num6 = UsedPercent(num4, num5);
			PutPartition(pages, item2.S("DeviceID") + " (" + item2.S("FileSystem") + ")", $"{UiGB1(num4)}   ({UiGB1(num5)} trống)   -   đã dùng {UiN1(num6)} %   {item2.S("VolumeName")}", num6);
		}
		if (num2 > 0)
		{
			double num7 = UsedPercent(num2, num3);
			PutPartition(pages, "Tổng dung lượng", $"{UiGB1(num2)}   ({UiGB1(num3)} trống)   -   đã dùng {UiN1(num7)} %", num7);
		}
		EmitExpansionSlots();
	}

	private void EmitExpansionSlots()
	{
		List<ExpansionSlotInfo> list = new List<ExpansionSlotInfo>();
		try
		{
			list = DiskInfoService.ReadExpansionSlots();
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Warn", "Quét khe cắm mở rộng (Win32_SystemSlot) lỗi: " + Diag.Reason(ex), ex);
		}
		if (list.Count == 0)
		{
			Put("sto", "Khe cắm mở rộng (SMBIOS System Slots)", "disk", "Khe M.2 / PCIe", "N/A - SMBIOS không công bố khe M.2 / PCIe / Storage / NVMe (không suy đoán)", link: false, hi: false, "", "SMBIOS Type 9 (Win32_SystemSlot)");
		}
		else
		{
			int value = Enumerable.Count(list, (ExpansionSlotInfo x) => x.IsAvailable);
			int value2 = Enumerable.Count(list, (ExpansionSlotInfo x) => x.IsInUse);
			Put("sto", "Khe cắm mở rộng (SMBIOS System Slots)", "disk", "Tổng số khe mở rộng", $"{list.Count} khe (Đang dùng {value2}, Còn trống {value} khe)", link: false, hi: true, "", "SMBIOS Type 9 (Win32_SystemSlot)");
			foreach (ExpansionSlotInfo item in list)
			{
				Put("sto", "Khe cắm mở rộng (SMBIOS System Slots)", "disk", item.Designation + "  [" + item.Kind + "]", item.UsageText, link: false, hi: false, "", "SMBIOS Type 9 (Win32_SystemSlot)");
				if (item.IsAvailable)
				{
					SetLastState("Ok");
				}
			}
		}
		string text = DiskInfoService.DescribeFreeStorageSlots(list);
		if (text.Length > 0)
		{
			Put("sto", "Khe cắm mở rộng (SMBIOS System Slots)", "disk", "Khe M.2 / Storage còn trống (Available)", text, link: false, hi: true, "", "SMBIOS Type 9 (Win32_SystemSlot)");
			SetLastState("Ok");
		}
		string text2 = DiskInfoService.BuildStorageUpgradeUrl(_model, _tag);
		if (text2 != null)
		{
			PutLink("sto", "Khe cắm mở rộng (SMBIOS System Slots)", "Khả năng nâng cấp ổ cứng", "Xem số khe M.2, kích thước 2230/2280 & chuẩn PCIe hỗ trợ", text2, "google.com");
		}
	}

	private static Dictionary<int, List<string>> ReadDriveLetters()
	{
		Dictionary<int, List<string>> dictionary = new Dictionary<int, List<string>>();
		foreach (WmiObj item2 in Wmi.Query("Win32_LogicalDiskToPartition", "root\\cimv2", null, "Storage"))
		{
			Match match = RxPartOfDisk.Match(item2.S("Antecedent"));
			Match match2 = RxLogicalLetter.Match(item2.S("Dependent"));
			if (match.Success && match2.Success)
			{
				int key = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<string>());
				}
				string item = match2.Groups[1].Value.ToUpperInvariant();
				if (!value.Contains(item))
				{
					value.Add(item);
				}
			}
		}
		foreach (List<string> value2 in dictionary.Values)
		{
			value2.Sort(StringComparer.Ordinal);
		}
		return dictionary;
	}

	private static string UiN1(double x)
	{
		return x.ToString("N1", LanguageManager.Culture);
	}

	private static string UiGB1(long b)
	{
		if (b <= 0)
		{
			return "";
		}
		return UiN1((double)b / 1073741824.0) + " GB";
	}

	private static double UsedPercent(long size, long free)
	{
		if (size > 0)
		{
			return Math.Max(0.0, Math.Min(100.0, (double)(size - free) * 100.0 / (double)size));
		}
		return 0.0;
	}

	private void PutPartition(string[] pages, string field, string value, double pct)
	{
		string state;
		if (pct > 90.0)
		{
			state = "Error";
		}
		else
		{
			state = ((pct >= 80.0) ? "Warn" : null);
		}
		foreach (string page in pages)
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = "Phân vùng",
				Icon = "disk",
				Field = field,
				Value = value,
				UsedPercentage = Math.Round(pct, 1),
				State = state
			});
		}
	}

	private static string FmtHours(double h)
	{
		double num = h / 24.0;
		return N0(h) + " giờ   (~" + N0(num) + " ngày" + ((num >= 365.0) ? (", ~" + N1(num / 365.25) + " năm") : "") + ")";
	}

	private void EmitDiskRows(string sec, WmiObj d, DiskDriveInfo i, WmiObj rc, string mediaName, string busName)
	{
		string smartSource = i.SmartSource;
		string value;
		if (!string.IsNullOrEmpty(mediaName) && !string.IsNullOrEmpty(busName))
		{
			value = mediaName + "   (chuẩn " + busName + ")";
		}
		else if (string.IsNullOrEmpty(mediaName))
		{
			value = ((!string.IsNullOrEmpty(busName)) ? busName : d.S("MediaType"));
		}
		else
		{
			value = mediaName;
		}
		Put("sto", sec, "disk", "Model", i.Model, link: true);
		Put("sto", sec, "disk", "Dung lượng", GB0(i.CapacityBytes), link: false, hi: true);
		Put("sto", sec, "disk", "Loại ổ", value, link: false, hi: true);
		Put("sto", sec, "disk", "Chuẩn giao tiếp (Interface)", (i.InterfaceText.Length > 0) ? i.InterfaceText : busName);
		if (i.InterfaceKind == DiskInterfaceKind.NVMe || i.InterfaceKind == DiskInterfaceKind.SATA)
		{
			Put("sto", sec, "disk", "Chế độ truyền (Transfer Mode)", (i.TransferModeText.Length > 0) ? i.TransferModeText : "N/A - không đọc được tốc độ link của ổ này", link: false, hi: true, "", (i.TransferModeText.Length > 0) ? smartSource : "Unsupported");
		}
		string text = DiskInfoService.DescribeInterface(i);
		if (text.Length > 0 && (i.InterfaceKind == DiskInterfaceKind.NVMe || i.InterfaceKind == DiskInterfaceKind.SATA))
		{
			Put("sto", sec, "disk", "Bus giao tiếp & số lane PCIe", text, link: false, hi: true, "", (i.TransferModeText.Length > 0) ? smartSource : "Unsupported");
		}
		Put("sto", sec, "disk", "Kích thước (Form factor)", i.FormFactorText);
		if (string.IsNullOrEmpty(i.FormFactor) && !string.IsNullOrWhiteSpace(i.Model))
		{
			AttachGoogleButton("sto", "Kích thước (Form factor)", SpecSearch.DiskFormFactor(i.Model), "Tra cứu trên Google để đối chiếu thông số chuẩn");
		}
		Put("sto", sec, "disk", "Firmware", i.Firmware);
		Put("sto", sec, "disk", "Số Serial", i.SerialNumber);
		Put("sto", sec, "disk", "Số phân vùng", d.S("Partitions"));
		if (i.SpindleSpeedRpm.HasValue)
		{
			Put("sto", sec, "disk", "Tốc độ quay", i.SpindleSpeedRpm.Value + " RPM");
		}
		if (i.HealthStatus != DiskHealthStatus.Unknown)
		{
			Put("sto", sec, "disk", "Tình trạng sức khỏe (Health Status)", i.HealthStatusText, link: false, hi: true, "", (i.HealthSource.Length > 0) ? i.HealthSource : smartSource);
		}
		else
		{
			Put("sto", sec, "disk", "Tình trạng sức khỏe (Health Status)", "N/A - " + ((i.SmartUnavailableReason.Length > 0) ? i.SmartUnavailableReason : "ổ không công bố"), link: false, hi: false, "", "Unsupported");
		}
		if (i.WindowsHealth.Length > 0)
		{
			Put("sto", sec, "disk", "Tình trạng (Windows)", i.WindowsHealth, link: false, hi: false, "", "WMI MSFT_PhysicalDisk");
		}
		Put("sto", sec, "disk", "Trạng thái hoạt động", i.WindowsOperationalStatus, link: false, hi: false, "", "WMI MSFT_PhysicalDisk");
		if (i.HealthPercent.HasValue)
		{
			double num = Math.Max(0.0, Math.Min(100.0, i.HealthPercent.Value));
			Put("sto", sec, "disk", "Độ mòn (Wear)", N0(100.0 - num) + " %   đã dùng   (còn " + N0(num) + " % tuổi thọ - theo SMART)", link: false, hi: false, "", i.HealthSource);
		}
		else
		{
			Put("sto", sec, "disk", "Độ mòn (Wear)", "N/A - ổ không công bố", link: false, hi: false, "", "Unsupported");
		}
		if (i.TemperatureC.HasValue)
		{
			Put("sto", sec, "disk", "Nhiệt độ", i.TemperatureText, link: false, hi: false, "", smartSource);
		}
		else
		{
			Put("sto", sec, "disk", "Nhiệt độ", "N/A - ổ không công bố nhiệt độ", link: false, hi: false, "", "Unsupported");
		}
		if (i.AvailableSparePercent.HasValue)
		{
			Put("sto", sec, "disk", "Dung lượng dự phòng (Available Spare)", i.AvailableSparePercent.Value + " %" + (i.AvailableSpareThreshold.HasValue ? $"   (ngưỡng {i.AvailableSpareThreshold.Value} %)" : ""), link: false, hi: false, "", smartSource);
		}
		if (i.CriticalWarning.HasValue)
		{
			Put("sto", sec, "disk", "Cảnh báo nghiêm trọng (Critical Warning)", "0x" + i.CriticalWarning.Value.ToString("X2") + ((i.CriticalWarning.Value == 0) ? "   (None)" : ""), link: false, hi: false, "", smartSource);
		}
		if (i.CriticalWarning.HasValue && i.CriticalWarning.Value > 0)
		{
			Diag.RecordEvent("smart-cw|" + i.Model + "|" + i.SerialNumber, "SMART", $"SMART Critical Warning = 0x{i.CriticalWarning.Value:X2} ({i.Model})");
		}
		Put("sto", sec, "disk", "Tổng dữ liệu đã đọc (Total host reads)", i.TotalHostReadsGB.HasValue ? i.TotalHostReadsText : "N/A - ổ/firmware không công bố", link: false, hi: false, "", i.TotalHostReadsGB.HasValue ? smartSource : "Unsupported");
		Put("sto", sec, "disk", "Tổng dữ liệu đã ghi (Total host writes)", i.TotalHostWritesGB.HasValue ? i.TotalHostWritesText : "N/A - ổ/firmware không công bố", link: false, hi: false, "", i.TotalHostWritesGB.HasValue ? smartSource : "Unsupported");
		if (i.WriteAmplification.HasValue)
		{
			Put("sto", sec, "disk", "Hệ số khuếch đại ghi (Write Amplification)", N1(i.WriteAmplification.Value) + " x", link: false, hi: false, "", "LibreHardwareMonitor");
		}
		Put("sto", sec, "disk", "Số lần khởi động (Power On Count)", i.PowerOnCount.HasValue ? (N0(i.PowerOnCount.Value) + " lần") : "N/A - ổ không công bố", link: false, hi: false, "", i.PowerOnCount.HasValue ? smartSource : "Unsupported");
		Put("sto", sec, "disk", "Thời gian bật (Power On Hours)", i.PowerOnHours.HasValue ? FmtHours(i.PowerOnHours.Value) : "N/A - ổ không công bố số giờ hoạt động", link: false, hi: false, "", i.PowerOnHours.HasValue ? smartSource : "Unsupported");
		if (i.UnsafeShutdowns.HasValue)
		{
			Put("sto", sec, "disk", "Tắt máy đột ngột (Unsafe Shutdowns)", N0(i.UnsafeShutdowns.Value), link: false, hi: false, "", smartSource);
		}
		if (i.MediaAndDataIntegrityErrors.HasValue)
		{
			Put("sto", sec, "disk", "Lỗi toàn vẹn dữ liệu (Media and Data Integrity Errors)", N0(i.MediaAndDataIntegrityErrors.Value), link: false, hi: false, "", smartSource);
		}
		if (rc != null)
		{
			if (rc.Has("ReadErrorsTotal"))
			{
				Put("sto", sec, "disk", "Lỗi đọc (tổng)", N0(rc.D("ReadErrorsTotal")), link: false, hi: false, "", "WMI MSFT_StorageReliabilityCounter");
			}
			if (rc.Has("ReadErrorsUncorrected"))
			{
				Put("sto", sec, "disk", "Lỗi đọc không sửa được", N0(rc.D("ReadErrorsUncorrected")), link: false, hi: false, "", "WMI MSFT_StorageReliabilityCounter");
			}
			if (rc.Has("WriteErrorsTotal"))
			{
				Put("sto", sec, "disk", "Lỗi ghi (tổng)", N0(rc.D("WriteErrorsTotal")), link: false, hi: false, "", "WMI MSFT_StorageReliabilityCounter");
			}
		}
		string section = sec + "  -  Bảng SMART";
		foreach (SmartAttribute nvmeAttribute in i.NvmeAttributes)
		{
			Put("sto", section, "disk", nvmeAttribute.Id + "  " + nvmeAttribute.Name, nvmeAttribute.Raw.HasValue ? (nvmeAttribute.RawHex + ((nvmeAttribute.Display.Length > 0 && nvmeAttribute.Display != nvmeAttribute.RawHex) ? ("   (" + nvmeAttribute.Display + ")") : "")) : nvmeAttribute.Display, link: false, hi: false, "", nvmeAttribute.Source);
		}
		foreach (SmartAttribute ataAttribute in i.AtaAttributes)
		{
			Put("sto", section, "disk", ataAttribute.Id + "  " + ataAttribute.Name, $"Cur {ataAttribute.Current}   Worst {ataAttribute.Worst}   Thr {(ataAttribute.Threshold.HasValue ? ataAttribute.Threshold.Value.ToString() : "-")}   Raw {ataAttribute.RawHex}   ({ataAttribute.Display})", link: false, hi: false, "", ataAttribute.Source);
		}
	}

	private void SetLastState(string state)
	{
		List<InfoRow> list = _cur ?? _out;
		if (list.Count > 0)
		{
			list[list.Count - 1].State = state;
		}
	}

	private static bool IsV4(string s)
	{
		return Regex.IsMatch(s ?? "", "^\\d+\\.\\d+\\.\\d+\\.\\d+$");
	}

	private void Network()
	{
		List<WmiObj> list = Wmi.Query("Win32_NetworkAdapterConfiguration", "root\\cimv2", "IPEnabled=True", "Network");
		List<WmiObj> list2 = list.Where((WmiObj c) => !NetAdapterFilter.IsVirtualOrFilter(c.S("Description"), c.S("Description"), isUp: true)).ToList();
		if (list2.Count == 0)
		{
			list2 = list;
		}
		WmiObj wmiObj = list2.FirstOrDefault((WmiObj c) => c.Strs("DefaultIPGateway").Length != 0) ?? list2.FirstOrDefault();
		Dictionary<string, string> ipOf = new Dictionary<string, string>();
		foreach (WmiObj item in list2)
		{
			ipOf[item.S("Index")] = item.Strs("IPAddress").FirstOrDefault(IsV4);
		}
		Put(new string[2] { "sum", "net" }, "Mạng", "net", "Địa chỉ IP chính", wmiObj?.Strs("IPAddress").FirstOrDefault(IsV4), link: false, hi: true);
		Put(new string[2] { "sum", "net" }, "Mạng", "net", "Địa chỉ MAC chính", Sx(wmiObj, "MACAddress"));
		foreach (WmiObj item2 in from x in Wmi.Query("Win32_NetworkAdapter", "root\\cimv2", null, "Network")
			where x.B("PhysicalAdapter") || ipOf.ContainsKey(x.S("DeviceID"))
			where !NetAdapterFilter.IsVirtualOrFilter(x.S("NetConnectionID"), x.S("Name"), x.S("NetConnectionStatus") == "2")
			select x)
		{
			ipOf.TryGetValue(item2.S("DeviceID"), out var value);
			Put(new string[2] { "sum", "net" }, "Mạng", "net", "Bộ điều hợp mạng", (value != null) ? (item2.S("Name") + "   (" + value + ")") : item2.S("Name"), value != null);
		}
		foreach (WmiObj item3 in list2)
		{
			string section = item3.S("Description");
			Put("net", section, "net", "Địa chỉ MAC", item3.S("MACAddress"));
			Put("net", section, "net", "IP (v4 / v6)", NetValueFormat.JoinList(item3.Strs("IPAddress")));
			Put("net", section, "net", "Mặt nạ mạng con", NetValueFormat.FormatSubnets(item3.Strs("IPSubnet")));
			Put("net", section, "net", "Cổng mặc định", NetValueFormat.JoinList(item3.Strs("DefaultIPGateway")));
			Put("net", section, "net", "DNS", NetValueFormat.JoinList(item3.Strs("DNSServerSearchOrder")));
			Put("net", section, "net", "DHCP", item3.B("DHCPEnabled") ? ("Bật   (server " + item3.S("DHCPServer") + ")") : "Tắt (IP tĩnh)");
		}
		try
		{
			List<NetworkInterface> nics = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
				where n.OperationalStatus != OperationalStatus.NotPresent
				where !NetAdapterFilter.IsVirtualOrFilter(n.Name, n.Description, n.OperationalStatus == OperationalStatus.Up, n.NetworkInterfaceType)
				select n).ToList();
			foreach (NetworkInterface item4 in nics.Where((NetworkInterface n) => !nics.Any((NetworkInterface o) => o != n && n.Name.StartsWith(o.Name + "-", StringComparison.OrdinalIgnoreCase))))
			{
				bool flag = item4.OperationalStatus == OperationalStatus.Up;
				string text;
				if (flag && item4.Speed > 0)
				{
					text = ((item4.Speed >= 1000000000) ? (N1((double)item4.Speed / 1000000000.0) + " Gbps") : (N0((double)item4.Speed / 1000000.0) + " Mbps"));
				}
				else
				{
					text = "";
				}
				string text2;
				if (flag)
				{
					text2 = "Đang kết nối";
				}
				else
				{
					text2 = ((item4.OperationalStatus == OperationalStatus.Down) ? "Chưa kết nối" : item4.OperationalStatus.ToString());
				}
				Put("net", "Tốc độ kết nối", "net", item4.Name, ((text.Length > 0) ? (text + "   -   ") : "") + text2 + "   -   " + item4.Description);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Network", "Warn", "NetworkInterface lỗi: " + Diag.Reason(ex), ex);
		}
		Safe("Wi-Fi", WiFi);
	}

	private static NetshWifi ReadNetsh()
	{
		string txt;
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("netsh.exe", "wlan show interfaces")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				CreateNoWindow = true,
				StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage)
			});
			txt = ProcUtil.Read(process, 8000, out var _);
			if (!process.HasExited)
			{
				return null;
			}
			if (process.ExitCode != 0)
			{
				return null;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Network", "Warn", "netsh wlan lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
		return NetshWlanParser.Parse(txt);
	}

	private void WiFi()
	{
		WlanInfo wlanInfo = WlanApi.Query();
		NetshWifi netshWifi = ReadNetsh();
		if (wlanInfo == null && netshWifi == null)
		{
			return;
		}
		string ssid;
		string value;
		string value2;
		string value3;
		string value4;
		if (wlanInfo != null)
		{
			ssid = wlanInfo.Ssid;
			value = wlanInfo.Phy;
			value2 = wlanInfo.SignalPct + "%";
			value3 = $"{wlanInfo.RxMbps} / {wlanInfo.TxMbps} Mbps";
			value4 = string.Join("  /  ", new string[2] { wlanInfo.Auth, wlanInfo.Cipher }.Where((string x) => !string.IsNullOrEmpty(x)));
		}
		else
		{
			value = netshWifi.Radio;
			if (Regex.IsMatch(netshWifi.Radio, "(?i)802\\.11be"))
			{
				value = "Wi-Fi 7   (" + netshWifi.Radio + ")";
			}
			else if (Regex.IsMatch(netshWifi.Radio, "(?i)802\\.11ax"))
			{
				value = "Wi-Fi 6 / 6E   (" + netshWifi.Radio + ")";
			}
			else if (Regex.IsMatch(netshWifi.Radio, "(?i)802\\.11ac"))
			{
				value = "Wi-Fi 5   (" + netshWifi.Radio + ")";
			}
			else if (Regex.IsMatch(netshWifi.Radio, "(?i)802\\.11n"))
			{
				value = "Wi-Fi 4   (" + netshWifi.Radio + ")";
			}
			ssid = netshWifi.Ssid;
			value2 = netshWifi.Sig;
			value3 = string.Join("   /   ", new string[2] { netshWifi.Rx, netshWifi.Tx }.Where((string x) => x.Length > 0));
			value4 = netshWifi.Auth;
		}
		Put(new string[2] { "sum", "net" }, "Wi-Fi", "net", "Mạng đang kết nối", ssid, link: false, hi: true);
		Put("net", "Wi-Fi", "net", "Chuẩn Wi-Fi", value);
		Put("net", "Wi-Fi", "net", "Băng tần", netshWifi?.Band);
		Put("net", "Wi-Fi", "net", "Kênh", netshWifi?.Chan);
		Put("net", "Wi-Fi", "net", "Cường độ sóng", value2);
		Put("net", "Wi-Fi", "net", "Tốc độ nhận / truyền", value3);
		Put("net", "Wi-Fi", "net", "Bảo mật", value4);
	}

	private void Peripherals()
	{
		foreach (WmiObj item in Wmi.Query("Win32_USBController", "root\\cimv2", null, "USB"))
		{
			Put("per", "USB", "usb", "Bộ điều khiển USB", item.S("Name"), link: true);
		}
		foreach (WmiObj item2 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "DeviceID LIKE 'USB\\\\VID%'", "USB", "Name,DeviceID,PNPClass"))
		{
			Put("per", "USB", "usb", "Thiết bị USB", item2.S("Name"));
		}
		foreach (WmiObj item3 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass='Camera' OR PNPClass='Image'", "Camera", "Name,DeviceID,PNPClass"))
		{
			Put(new string[2] { "sum", "per" }, "Camera", "usb", "Webcam", item3.S("Name"));
		}
		foreach (WmiObj item4 in from x in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass='Bluetooth'", "Bluetooth", "Name,DeviceID,PNPClass")
			where !Regex.IsMatch(x.S("Name"), "(?i)enumerator|profile|RFCOMM|LE Enum")
			select x)
		{
			Put(new string[2] { "sum", "per" }, "Bluetooth", "net", "Thiết bị Bluetooth", item4.S("Name"));
		}
		foreach (WmiObj item5 in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass='Biometric'", "Biometric", "Name,DeviceID,PNPClass"))
		{
			Put(new string[2] { "sum", "per" }, "Sinh trắc học", "sec", "Cảm biến vân tay / khuôn mặt", item5.S("Name"));
		}
		foreach (WmiObj item6 in from x in Wmi.Query("Win32_Printer", "root\\cimv2", "Local=True AND Network=False", "Printer", "Name,PortName,Default,Hidden", quiet: true, 3)
			where !x.B("Hidden")
			select x)
		{
			Put("per", "Máy in", "info", item6.S("Name"), item6.S("PortName") + (item6.B("Default") ? "   (mặc định)" : ""));
		}
		PutFan("sum");
		PutFan("per");
		int num = 0;
		foreach (WmiObj item7 in Wmi.Query("Win32_Fan", "root\\cimv2", null, "Fan"))
		{
			num++;
			Put("per", "Tản nhiệt", "info", $"Quạt #{num}", item7.S("Name") + ((item7.L("DesiredSpeed") > 0) ? $"   -   {item7.L("DesiredSpeed")} RPM" : ""));
		}
	}

	private static (string Text, string State, string Tip) FanRowData()
	{
		SensorService sensors = App.Sensors;
		LaptopFanService.FanStatus fanStatus = LaptopFanService.Resolve(sensors.Latest, sensors.AuxSensors, sensors.GpuFanFallback);
		if (fanStatus.Available)
		{
			return (Text: fanStatus.All.Contains(" | ") ? fanStatus.All : fanStatus.Display, State: "Ok", Tip: null);
		}
		if (!sensors.EngineReady)
		{
			if (!sensors.IsStarted)
			{
				return (Text: "Tự động (EC)   -   Điều tốc phần cứng", State: "", Tip: "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.");
			}
			return (Text: "Chờ bộ đọc cảm biến", State: "", Tip: null);
		}
		return (Text: "Tự động (EC)   -   Điều tốc phần cứng", State: "", Tip: "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.");
	}

	private void PutFan(string page)
	{
		(string, string, string) tuple = FanRowData();
		(_cur ?? _out).Add(new InfoRow
		{
			Page = page,
			Section = "Tản nhiệt",
			Icon = "fan",
			Field = "Quạt tản nhiệt",
			Value = tuple.Item1,
			State = tuple.Item2,
			Tip = tuple.Item3,
			IsHighlight = true,
			Live = () => FanRowData().Text,
			LiveState = () =>
			{
				(string, string, string) tuple2 = FanRowData();
				return (State: tuple2.Item2, Tip: tuple2.Item3);
			}
		});
	}

	private static string AcAdapterText(bool onAc, AcAdapter.Hit? hit)
	{
		if (!onAc)
		{
			return "Đang dùng pin";
		}
		if (!hit.HasValue)
		{
			return "Đang cắm nguồn AC (Không công bố công suất)";
		}
		return N0(hit.Value.Watts) + " W";
	}

	private void PutLive(string page, string section, string icon, string field, Func<BatterySnapshot, string> fmt, bool hi = false)
	{
		string value = read();
		if (!string.IsNullOrWhiteSpace(value))
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = section,
				Icon = icon,
				Field = field,
				Value = value,
				IsHighlight = hi,
				State = "",
				Live = read,
				LiveLight = true
			});
		}
		string read()
		{
			BatterySnapshot latest = BatteryService.Latest;
			if (latest == null)
			{
				return null;
			}
			try
			{
				return fmt(latest);
			}
			catch (Exception ex)
			{
				Diag.Silent("Battery live " + field, ex);
				return null;
			}
		}
	}

	private static string FmtEta(double minutes)
	{
		long num = Math.Max(1L, (long)Math.Round(minutes));
		if (num >= 60)
		{
			return $"~{num / 60} giờ {num % 60} phút";
		}
		return $"~{num} phút";
	}

	internal static (string Label, string Text) BatteryTimeEstimate(BatterySnapshot s, double fullFallbackMWh)
	{
		double num = ((s.FullChargedMWh > 0) ? ((double)s.FullChargedMWh) : fullFallbackMWh);
		bool flag = s.CapacityMWh >= 0 && !s.CapacityRelative;
		if (s.OnAc)
		{
			double num2 = ((flag && num > 0.0) ? Math.Max(0.0, num - (double)s.CapacityMWh) : (-1.0));
			if (s.Full || (s.Percent >= 100 && !s.Charging) || (s.Charging && num2 == 0.0))
			{
				return (Label: "Thời gian sạc đầy", Text: "Đã sạc đầy (100%) - Đang dùng điện AC trực tiếp");
			}
			if (s.Charging)
			{
				if (num2 >= 0.0 && s.RateKnown && s.RateMW > 0)
				{
					return (Label: "Thời gian sạc đầy (ước tính)", Text: FmtEta(num2 / (double)s.RateMW * 60.0) + " (ước tính theo tốc độ nạp hiện tại)");
				}
				return (Label: "Thời gian sạc đầy (ước tính)", Text: s.RateKnown ? "Không tính được (pin báo tốc độ nạp = 0 mW)" : "Không tính được (pin/BIOS không báo tốc độ nạp)");
			}
			return (Label: "Thời gian sạc đầy", Text: "Pin chưa đầy, không nạp (đang dùng điện AC)");
		}
		if (s.Discharging)
		{
			if (flag && s.RateKnown && s.RateMW > 0)
			{
				return (Label: "Thời lượng pin (ước tính)", Text: FmtEta((double)s.CapacityMWh / (double)s.RateMW * 60.0) + " (ước tính theo mức xả hiện tại)");
			}
			if (s.LifeSeconds > 0)
			{
				return (Label: "Thời lượng pin (ước tính)", Text: FmtEta((double)s.LifeSeconds / 60.0) + " (theo Windows - GetSystemPowerStatus)");
			}
			return (Label: "Thời lượng pin (ước tính)", Text: "Không xác định (pin/BIOS không báo tốc độ xả)");
		}
		return (Label: "Thời lượng pin (ước tính)", Text: "Không xác định");
	}

	private void PutLiveEstimate(string page, string section, string icon, Func<double> fullFallback)
	{
		(string, string) tuple = calc();
		if (!string.IsNullOrWhiteSpace(tuple.Item2))
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = page,
				Section = section,
				Icon = icon,
				Field = tuple.Item1,
				Value = tuple.Item2,
				State = "",
				LiveLight = true,
				Live = () => calc().Text,
				LiveField = () => calc().Label
			});
		}
		(string Label, string Text) calc()
		{
			BatterySnapshot latest = BatteryService.Latest;
			if (latest == null)
			{
				return (Label: null, Text: null);
			}
			try
			{
				return BatteryTimeEstimate(latest, fullFallback());
			}
			catch (Exception ex)
			{
				Diag.Silent("Battery ETA", ex);
				return (Label: null, Text: null);
			}
		}
	}

	private void Battery()
	{
		BatterySnapshot batterySnapshot = BatteryService.Read();
		double num = batterySnapshot.DesignedMWh;
		double full = batterySnapshot.FullChargedMWh;
		long num2 = batterySnapshot.CycleCount;
		string text = batterySnapshot.DeviceName;
		string text2 = batterySnapshot.Manufacturer;
		string text3 = batterySnapshot.Serial;
		string text4 = batterySnapshot.UniqueId;
		string chemistryText = batterySnapshot.ChemistryText;
		string value = "";
		List<WmiObj> list = null;
		if (num <= 0.0 || full <= 0.0 || text.Length == 0 || text2.Length == 0 || text3.Length == 0)
		{
			list = Wmi.Query("BatteryStaticData", "root\\wmi", null, "Battery");
			List<WmiObj> list2 = Wmi.Query("BatteryFullChargedCapacity", "root\\wmi", null, "Battery");
			WmiObj o = list.FirstOrDefault();
			if (num <= 0.0 || full <= 0.0)
			{
				double num3 = 0.0;
				double num4 = 0.0;
				for (int i = 0; i < list.Count; i++)
				{
					WmiObj wmiObj = list[i];
					string inst = wmiObj.S("InstanceName");
					WmiObj? obj = list2.FirstOrDefault((WmiObj x) => inst.Length > 0 && x.S("InstanceName") == inst) ?? ((i < list2.Count) ? list2[i] : null);
					double num5 = wmiObj.D("DesignedCapacity");
					double num6 = obj?.D("FullChargedCapacity") ?? 0.0;
					if (num5 > 0.0 && num6 > 0.0 && num5 <= 1000000.0 && num6 <= 1000000.0)
					{
						num3 += num5;
						num4 += num6;
					}
				}
				if (num3 > 0.0 && num4 > 0.0)
				{
					num = num3;
					full = num4;
				}
			}
			if (text.Length == 0)
			{
				text = Sx(o, "DeviceName");
			}
			if (text2.Length == 0)
			{
				text2 = Sx(o, "ManufactureName");
			}
			if (text3.Length == 0)
			{
				text3 = Sx(o, "SerialNumber");
			}
			if (text4.Length == 0)
			{
				text4 = Sx(o, "UniqueID");
			}
		}
		if (num2 <= 0)
		{
			num2 = (from x in Wmi.Query("BatteryCycleCount", "root\\wmi", null, "Battery")
				select x.L("CycleCount")).DefaultIfEmpty(0L).Max();
			if (num2 < 0 || num2 > 100000)
			{
				num2 = 0L;
			}
		}
		if (!batterySnapshot.HasBattery && (list == null || list.Count == 0))
		{
			Put("pwr", "Nguồn", "bat", "Nguồn điện hiện tại", batterySnapshot.OnAc ? "Điện lưới   -   máy không có pin" : "Không xác định (máy không có pin)", link: false, hi: true);
			Put("pwr", "Nguồn", "bat", "Pin", "Không phát hiện pin (máy để bàn)");
			return;
		}
		if (num <= 0.0 || full <= 0.0)
		{
			string text5 = Path.Combine(Path.GetTempPath(), $"sysinfo_bat_{Environment.ProcessId}.xml");
			try
			{
				using (Process process = Process.Start(new ProcessStartInfo("powercfg.exe", "/batteryreport /xml /output \"" + text5 + "\"")
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				}))
				{
					Task<string> task = process.StandardOutput.ReadToEndAsync();
					Task<string> task2 = process.StandardError.ReadToEndAsync();
					if (!process.WaitForExit(15000))
					{
						try
						{
							process.Kill(entireProcessTree: true);
						}
						catch (Exception)
						{
						}
						throw new TimeoutException("powercfg không phản hồi trong 15 giây");
					}
					Task.WaitAll(new Task[2] { task, task2 }, 3000);
				}
				XElement b0;
				if (File.Exists(text5))
				{
					b0 = XDocument.Load(text5).Descendants().FirstOrDefault((XElement x) => x.Name.LocalName == "Battery" && x.Parent?.Name.LocalName == "Batteries");
					if (b0 != null)
					{
						if (num <= 0.0 && double.TryParse(G("DesignCapacity"), NumberStyles.Any, Inv, out var result) && result > 0.0 && result <= 1000000.0)
						{
							num = result;
						}
						if (full <= 0.0 && double.TryParse(G("FullChargeCapacity"), NumberStyles.Any, Inv, out var result2) && result2 > 0.0 && result2 <= 1000000.0)
						{
							full = result2;
						}
						if (num2 == 0L && long.TryParse(G("CycleCount"), out var result3))
						{
							num2 = result3;
						}
						if (text.Length == 0)
						{
							text = G("Id");
						}
						if (text2.Length == 0)
						{
							text2 = G("Manufacturer");
						}
						if (text3.Length == 0)
						{
							text3 = G("SerialNumber");
						}
						value = "số liệu lấy từ dữ liệu pin của Windows (powercfg)";
					}
				}
				string G(string n)
				{
					return b0?.Elements().FirstOrDefault((XElement x) => x.Name.LocalName == n)?.Value?.Trim() ?? "";
				}
			}
			catch (Exception ex2)
			{
				Diag.Log("Battery", "Warn", "powercfg /batteryreport lỗi: " + Diag.Reason(ex2), ex2);
			}
			finally
			{
				try
				{
					if (File.Exists(text5))
					{
						File.Delete(text5);
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("Collector.Catch", ex3);
				}
			}
		}
		string wear = "Không đọc được (BIOS/pin không khai báo dung lượng thiết kế)";
		string remain = "";
		if (num > 0.0 && full > 0.0)
		{
			double num7 = Math.Max(0.0, Math.Round((1.0 - full / num) * 100.0, 1));
			wear = BN(num7) + " %";
			remain = BN(100.0 - num7) + " % so với lúc mới";
		}
		AdapterProbe probe = new AdapterProbe(Sx(_cs, "Manufacturer"), Sx(_bb, "Manufacturer"));
		if (batterySnapshot.OnAc)
		{
			probe.RunNow();
		}
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Nguồn điện hiện tại", (BatterySnapshot s) => s.PowerSourceText, hi: true);
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Trạng thái nguồn", (BatterySnapshot s) => s.PowerStateText);
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Mức pin", (BatterySnapshot s) => s.LevelText);
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Tốc độ sạc/xả pin", (BatterySnapshot s) => s.RateText);
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Điện áp pin", (BatterySnapshot s) => s.VoltageText);
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Dung lượng pin hiện tại", (BatterySnapshot s) => s.CapacityText);
		PutLiveEstimate("pwr", "Thuộc tính nguồn", "bat", () => full);
		Put("pwr", "Thuộc tính nguồn", "bat", "Tên thiết bị pin", (text.Length == 0) ? "" : (text + ((text2.Length > 0) ? ("   (Hãng: " + text2 + ")") : "")), link: true);
		string batteryModelOrLaptop;
		if (text.Length >= 4 && !Regex.IsMatch(text, "(?i)^(primary|battery|internal|default)$"))
		{
			batteryModelOrLaptop = ((text2.Length > 0 && text.IndexOf(text2, StringComparison.OrdinalIgnoreCase) < 0) ? (text2 + " " + text) : text);
		}
		else
		{
			batteryModelOrLaptop = _model ?? "";
		}
		AttachGoogleButton("pwr", "Tên thiết bị pin", SpecSearch.Battery(batteryModelOrLaptop), "Tra cứu trên Google để đối chiếu thông số chuẩn");
		Put("pwr", "Thuộc tính nguồn", "bat", "Số Serial pin", text3);
		Put("pwr", "Thuộc tính nguồn", "bat", "Mã định danh duy nhất", text4);
		Put("pwr", "Thuộc tính nguồn", "bat", "Loại pin", chemistryText);
		string text6 = batterySnapshot.PowerPlan;
		if (text6.Length == 0)
		{
			text6 = BatteryService.LocalizePlanName(Sx(Wmi.First("Win32_PowerPlan", "root\\cimv2\\power", "IsActive=True", "Power"), "ElementName"));
		}
		if (text6.Length > 0)
		{
			(_cur ?? _out).Add(new InfoRow
			{
				Page = "pwr",
				Section = "Thuộc tính nguồn",
				Icon = "bat",
				Field = "Gói nguồn đang dùng",
				Value = text6,
				State = "",
				LiveLight = true,
				Live = () =>
				{
					BatterySnapshot latest = BatteryService.Latest;
					return (latest == null || latest.PowerPlan.Length <= 0) ? null : latest.PowerPlan;
				}
			});
		}
		PutLive("pwr", "Thuộc tính nguồn", "bat", "Công suất củ sạc", (BatterySnapshot s) => probe.Text(s.OnAc));
		(_cur ?? _out).Add(new InfoRow
		{
			Page = "pwr",
			Section = "Thuộc tính nguồn",
			Icon = "bat",
			Field = "Tiết kiệm pin & Bảo vệ pin (1-Click)",
			Value = BatteryPowerService.FormatSummaryText(BatteryPowerService.GetState(), LanguageManager.IsEnglish) + (LanguageManager.IsEnglish ? "   [Click to configure]" : "   [Bấm để tùy chỉnh]"),
			State = "Ok",
			IsHighlight = true,
			IsHyperlink = true,
			LiveLight = true,
			Live = () => BatteryPowerService.FormatSummaryText(BatteryPowerService.GetState(), LanguageManager.IsEnglish) + (LanguageManager.IsEnglish ? "   [Click to configure]" : "   [Bấm để tùy chỉnh]"),
			ClickAction = () =>
			{
				Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
				{
					BatterySaverWindow.Open(Application.Current?.MainWindow);
				}));
				return (!LanguageManager.IsEnglish) ? "Đã mở cửa sổ Tiết kiệm pin & Bảo vệ pin" : "Opened Battery Saver & Protection";
			}
		});
		double desF = num;
		double fullF = full;
		long cycF = num2;
		PutLive("pwr", "Độ chai pin", "bat", "Độ chai pin", LWear, hi: true);
		PutLive("pwr", "Độ chai pin", "bat", "Dung lượng còn lại", (BatterySnapshot s) =>
		{
			double num8 = LDes(s);
			double num9 = LFull(s);
			return (!(num8 > 0.0) || !(num9 > 0.0)) ? remain : (BN(100.0 - Math.Max(0.0, Math.Round((1.0 - num9 / num8) * 100.0, 1))) + " % so với lúc mới");
		});
		if (num > 0.0 || (batterySnapshot.DesignedMWh > 0 && !batterySnapshot.CapacityRelative))
		{
			PutLive("pwr", "Độ chai pin", "bat", "Dung lượng thiết kế", (BatterySnapshot s) =>
			{
				double num8 = LDes(s);
				return (!(num8 > 0.0)) ? null : (BN2(num8) + " mWh   (" + BN(num8 / 1000.0) + " Wh)");
			});
		}
		if (full > 0.0 || (batterySnapshot.FullChargedMWh > 0 && !batterySnapshot.CapacityRelative))
		{
			PutLive("pwr", "Độ chai pin", "bat", "Dung lượng sạc đầy", (BatterySnapshot s) =>
			{
				double num8 = LFull(s);
				return (!(num8 > 0.0)) ? null : (BN2(num8) + " mWh   (" + BN(num8 / 1000.0) + " Wh)");
			});
		}
		if (num > 0.0 && full > 0.0)
		{
			PutLive("pwr", "Độ chai pin", "bat", "Đã mất so với lúc mới", (BatterySnapshot s) =>
			{
				double num8 = LDes(s);
				double num9 = LFull(s);
				return (!(num8 > 0.0) || !(num9 > 0.0)) ? null : (BN2(Math.Max(0.0, num8 - num9)) + " mWh");
			});
		}
		PutLive("pwr", "Độ chai pin", "bat", "Số chu kỳ sạc/xả", (BatterySnapshot s) =>
		{
			long num8 = LCyc(s);
			return (num8 <= 0) ? "Pin/BIOS không báo cáo số chu kỳ" : (num8 + " chu kỳ");
		});
		if (LCyc(batterySnapshot) <= 0)
		{
			SetLastState("NA");
		}
		Put("pwr", "Độ chai pin", "info", "Nguồn số liệu", value);
		PutLive("sum", "Nguồn & Pin", "bat", "Tình trạng pin", (BatterySnapshot s) =>
		{
			long num8 = LCyc(s);
			return $"{((s.Percent >= 0) ? s.Percent.ToString() : "?")} %   -   {(s.OnAc ? "Đang cắm sạc" : "Đang dùng pin")}{probe.Short(s.OnAc)}   -   độ chai {LWear(s)}   -   {((num8 > 0) ? (num8 + " chu kỳ") : "không rõ chu kỳ")}";
		});
		static string BN(double x)
		{
			return x.ToString("N1", LanguageManager.Culture);
		}
		static string BN2(double x)
		{
			return x.ToString("N0", LanguageManager.Culture);
		}
		long LCyc(BatterySnapshot s)
		{
			if (s == null || s.CycleCount <= 0 || s.CycleCount >= 100000)
			{
				return cycF;
			}
			return s.CycleCount;
		}
		double LDes(BatterySnapshot s)
		{
			if (s == null || s.CapacityRelative || s.DesignedMWh <= 0)
			{
				return desF;
			}
			return s.DesignedMWh;
		}
		double LFull(BatterySnapshot s)
		{
			if (s == null || s.CapacityRelative || s.FullChargedMWh <= 0)
			{
				return fullF;
			}
			return s.FullChargedMWh;
		}
		string LWear(BatterySnapshot s)
		{
			double num8 = LDes(s);
			double num9 = LFull(s);
			if (num8 <= 0.0 || num9 <= 0.0)
			{
				return wear;
			}
			return BN(Math.Max(0.0, Math.Round((1.0 - num9 / num8) * 100.0, 1))) + " %";
		}
	}

	public static bool IsStorageRow(InfoRow r)
	{
		if (r != null)
		{
			if (!(r.Page == "sto"))
			{
				if (r.Page == "sum")
				{
					if (!(r.Section == "Ổ cứng"))
					{
						return r.Section == "Phân vùng";
					}
					return true;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static (IReadOnlyList<DiskDriveInfo> Drives, List<InfoRow> Rows) CollectStorage()
	{
		Collector collector = new Collector();
		try
		{
			collector._disks = Wmi.Query("Win32_DiskDrive", "root\\cimv2", null, "Storage");
			WmiObj o = Wmi.First("Win32_ComputerSystem", "root\\cimv2", null, "Hệ thống");
			WmiObj o2 = Wmi.First("Win32_BIOS", "root\\cimv2", null, "Hệ thống");
			WmiObj o3 = Wmi.First("Win32_SystemEnclosure", "root\\cimv2", null, "Hệ thống");
			collector._model = (Sx(o, "Manufacturer") + " " + Sx(o, "Model")).Trim();
			collector._tag = Sx(o2, "SerialNumber");
			if (collector._tag.Length == 0 || Regex.IsMatch(collector._tag, "O\\.E\\.M|Default|None"))
			{
				collector._tag = Sx(o3, "SerialNumber");
			}
			collector.Safe("Ổ cứng", collector.Storage);
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Error", "Quét lại ổ đĩa lỗi: " + Diag.Reason(ex), ex);
		}
		return (Drives: DiskDrives, Rows: collector._out);
	}
}
