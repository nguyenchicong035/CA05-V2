using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

public static class LaptopFanService
{
	public sealed class FanStatus
	{
		public bool Available;

		public string Display = "";

		public string All = "";

		public string Source = "";

		public bool IsGpu;

		public double Rpm = double.NaN;

		public double Percent = double.NaN;

		public bool EcAuto => !Available;

		public string Sub
		{
			get
			{
				if (!Available)
				{
					return "Điều tốc phần cứng";
				}
				if (Source.Length <= 0)
				{
					return "Quạt";
				}
				return Source;
			}
		}

		public string Tip
		{
			get
			{
				if (!Available)
				{
					return "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.";
				}
				return null;
			}
		}
	}

	private const string NsWmi = "root\\wmi";

	private static readonly object L = new object();

	private static readonly Dictionary<string, ManagementScope> _scopes = new Dictionary<string, ManagementScope>(StringComparer.OrdinalIgnoreCase);

	private static bool _initDone;

	private static string _vendor = "";

	private static readonly HashSet<string> _absent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly List<string> _tried = new List<string>();

	private static List<string> _discovered;

	private static bool _discStarted;

	private static string _activeProbe;

	private static int _activeMiss;

	private static readonly Regex FanProp = new Regex("(fan.*(speed|rpm|tach|reading|current))|^(current)?(speed|rpm|tach|reading)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex BadProp = new Regex("max|min|target|desired|limit|thresh|level|mode|table|step|count|control|set|flag|status|type|id$|index", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static volatile string _manufacturer = "";

	public static double CpuLoadHint;

	private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2L);

	private static long _gpuTick = -1000000L;

	private static long _gpuFirstAsk = -1L;

	private static NvGpuFan _gpuFan;

	private static bool _gpuNoFan;

	private static bool _smiTried;

	private const int SmiProbeDelayMs = 20000;

	public const string EcAutoText = "Tự động (EC)";

	public const string EcAutoSub = "Điều tốc phần cứng";

	public const string EcAutoTip = "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.";

	public static string Vendor
	{
		get
		{
			lock (L)
			{
				return _vendor;
			}
		}
	}

	public static string TriedSummary
	{
		get
		{
			lock (L)
			{
				return (_tried.Count == 0) ? "" : string.Join(", ", _tried);
			}
		}
	}

	public static string Manufacturer => _manufacturer;

	public static string GigabyteNoticeText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "Quạt: cần Gigabyte Control Center của hãng để đọc tốc độ quạt.";
			}
			return "Fan: Gigabyte's Control Center is needed to read fan speed.";
		}
	}

	public static bool IsGpuFan(SensorReading r)
	{
		if (r != null)
		{
			if ((r.HardwareType == null || !r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)) && (r.Name == null || r.Name.IndexOf("gpu", StringComparison.OrdinalIgnoreCase) < 0))
			{
				if (r.Hardware != null)
				{
					return r.Hardware.IndexOf("nvidia", StringComparison.OrdinalIgnoreCase) >= 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static SensorReading PickCpuFan(IEnumerable<SensorReading> all)
	{
		SensorReading sensorReading = null;
		foreach (SensorReading item in all)
		{
			if (item.Kind == SensorKind.Fan && !(item.Value <= 0.0) && !IsGpuFan(item) && (sensorReading == null || item.Value > sensorReading.Value))
			{
				sensorReading = item;
			}
		}
		return sensorReading;
	}

	public static List<SensorReading> ReadAll()
	{
		List<SensorReading> list = new List<SensorReading>();
		lock (L)
		{
			try
			{
				EnsureInit();
				if (_activeProbe != null)
				{
					RunProbe(_activeProbe, list);
					if (list.Count > 0)
					{
						_activeMiss = 0;
						return list;
					}
					if (++_activeMiss < 3)
					{
						return list;
					}
					_activeProbe = null;
					_activeMiss = 0;
				}
				foreach (string item in ProbeOrder())
				{
					RunProbe(item, list);
					if (list.Count > 0)
					{
						_activeProbe = item;
						return list;
					}
				}
				if (!_discStarted)
				{
					_discStarted = true;
					Task.Run(() =>
					{
						List<string> discovered2 = DiscoverFanClasses();
						lock (L)
						{
							_discovered = discovered2;
						}
					});
				}
				List<string> discovered = _discovered;
				if (discovered != null)
				{
					foreach (string item2 in discovered)
					{
						ScanClass(item2, "WMI " + item2, list);
						if (list.Count > 0)
						{
							_activeProbe = "class:" + item2;
							return list;
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Đọc quạt qua WMI hãng", ex);
			}
		}
		return list;
	}

	private static void EnsureInit()
	{
		if (_initDone)
		{
			return;
		}
		_initDone = true;
		try
		{
			_manufacturer = Wmi.First("Win32_ComputerSystem", "root\\cimv2", null, "Fan", "Manufacturer")?.S("Manufacturer") ?? "";
			_vendor = FanVendorLogic.Vendor(_manufacturer);
		}
		catch (Exception ex)
		{
			Diag.Silent("Không đọc được hãng sản xuất", ex);
		}
		try
		{
			GetScope("root\\wmi");
		}
		catch (Exception ex2)
		{
			Diag.Silent("Không kết nối được WMI root\\wmi", ex2);
		}
	}

	private static ManagementScope GetScope(string ns)
	{
		if (_scopes.TryGetValue(ns, out var value))
		{
			return value;
		}
		value = new ManagementScope(ns);
		value.Connect();
		_scopes[ns] = value;
		return value;
	}

	public static void ResetDellProbe()
	{
		lock (L)
		{
			_absent.RemoveWhere((string k) => k.StartsWith("root\\dcim\\sysman", StringComparison.OrdinalIgnoreCase));
			_scopes.Remove("root\\dcim\\sysman");
			_activeProbe = null;
			_activeMiss = 0;
		}
	}

	public static bool GigabyteNoticeNeeded(SensorReading[] snap)
	{
		return FanVendorLogic.GigabyteNoticeNeeded(Manufacturer, snap != null && PickCpuFan(snap) != null);
	}

	private static IEnumerable<string> ProbeOrder()
	{
		return FanVendorLogic.ProbesFor(_manufacturer);
	}

	private static void RunProbe(string name, List<SensorReading> res)
	{
		try
		{
			switch (name)
			{
			case "asus":
				ProbeAsus(res);
				break;
			case "lenovo":
				ProbeLenovo(res);
				break;
			case "hp-bios":
				ProbeHpBios(res);
				break;
			case "lenovo-legion":
				ProbeLenovoLegion(res);
				break;
			case "msi":
				ProbeMsi(res);
				break;
			case "asus-acpi":
				ProbeAsusAcpi(res);
				break;
			case "hp":
				ScanClass("HP_Bio_Fan", "HP WMI", res);
				break;
			case "dell":
				ProbeDell(res);
				if (res.Count == 0)
				{
					ScanClass("DellSMBIOS", "Dell WMI", res);
				}
				if (res.Count == 0)
				{
					ScanClass("Dell_Sensor", "Dell WMI", res);
				}
				break;
			default:
				if (name.StartsWith("class:", StringComparison.Ordinal))
				{
					ScanClass(name.Substring(6), "WMI " + name.Substring(6), res);
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Probe quạt '" + name + "'", ex);
		}
	}

	private static void ProbeAsus(List<SensorReading> res)
	{
		List<ManagementObject> list = Instances("AsusAtkWmi_WMNB");
		try
		{
			if (list.Count != 0)
			{
				ManagementObject inst = list[0];
				AsusFan(inst, 1114131u, "CPU Fan", res);
				AsusFan(inst, 1114132u, "GPU Fan", res);
			}
		}
		finally
		{
			DisposeAll(list);
		}
	}

	private static void AsusFan(ManagementObject inst, uint deviceId, string label, List<SensorReading> res)
	{
		string text = "AsusAtkWmi_WMNB.DSTS(0x" + deviceId.ToString("X8") + ")";
		if (_absent.Contains(text))
		{
			return;
		}
		try
		{
			ManagementBaseObject methodParameters = inst.GetMethodParameters("DSTS");
			if (methodParameters == null)
			{
				return;
			}
			PropertyDataCollection.PropertyDataEnumerator propertyDataEnumerator = methodParameters.Properties.GetEnumerator();
			try
			{
				if (propertyDataEnumerator.MoveNext())
				{
					propertyDataEnumerator.Current.Value = deviceId;
				}
			}
			finally
			{
				IDisposable disposable = propertyDataEnumerator as IDisposable;
				if (disposable != null)
				{
					disposable.Dispose();
				}
			}
			using ManagementBaseObject managementBaseObject = inst.InvokeMethod("DSTS", methodParameters, null);
			if (managementBaseObject == null)
			{
				return;
			}
			double? num = FirstNumeric(managementBaseObject);
			if (!num.HasValue)
			{
				return;
			}
			uint num2 = (uint)Math.Max(0.0, Math.Min(4294967295.0, num.Value));
			if (num2 != 4294967294u && num2 != uint.MaxValue)
			{
				uint num3 = num2 & 0xFFFF;
				if (num3 != 0)
				{
					double rpm = ((num3 < 200) ? ((double)num3 * 100.0) : ((double)num3));
					Add(res, "ASUS ATK WMI", label, rpm, "asus|" + deviceId.ToString("X"));
				}
			}
		}
		catch (Exception ex)
		{
			MarkAbsent(text, ex);
		}
	}

	private static void ProbeLenovo(List<SensorReading> res)
	{
		List<ManagementObject> list = Instances("LENOVO_FAN_METHOD");
		try
		{
			if (list.Count > 0)
			{
				ManagementObject managementObject = list[0];
				for (uint num = 1u; num <= 2 && !_absent.Contains("LENOVO_FAN_METHOD.Fan_Get_CurrentFanSpeed(" + num + ")"); num++)
				{
					try
					{
						ManagementBaseObject methodParameters = managementObject.GetMethodParameters("Fan_Get_CurrentFanSpeed");
						if (methodParameters == null)
						{
							break;
						}
						PropertyDataCollection.PropertyDataEnumerator propertyDataEnumerator = methodParameters.Properties.GetEnumerator();
						try
						{
							if (propertyDataEnumerator.MoveNext())
							{
								propertyDataEnumerator.Current.Value = num;
							}
						}
						finally
						{
							IDisposable disposable = propertyDataEnumerator as IDisposable;
							if (disposable != null)
							{
								disposable.Dispose();
							}
						}
						using (ManagementBaseObject managementBaseObject = managementObject.InvokeMethod("Fan_Get_CurrentFanSpeed", methodParameters, null))
						{
							double? num2 = ((managementBaseObject == null) ? ((double?)null) : FirstNumeric(managementBaseObject));
							if (num2.HasValue && num2.Value >= 100.0 && num2.Value <= 30000.0)
							{
								Add(res, "Lenovo WMI", (num == 1) ? "CPU Fan" : "GPU Fan", num2.Value, "lenovo|" + num);
							}
						}
						continue;
					}
					catch (Exception ex)
					{
						MarkAbsent("LENOVO_FAN_METHOD.Fan_Get_CurrentFanSpeed(" + num + ")", ex);
					}
					break;
				}
			}
		}
		finally
		{
			DisposeAll(list);
		}
		if (res.Count == 0)
		{
			ScanClass("Lenovo_Fan", "Lenovo WMI", res);
		}
		if (res.Count == 0)
		{
			ScanClass("Lenovo_VPC_Fan", "Lenovo WMI", res);
		}
	}

	private static void AddChecked(List<SensorReading> res, string hardware, string name, double rpm, string key)
	{
		if (FanVendorLogic.Plausible(rpm, CpuLoadHint))
		{
			res.Add(new SensorReading
			{
				Kind = SensorKind.Fan,
				Hardware = hardware,
				HardwareType = "Fan",
				Name = name,
				Value = rpm,
				Key = "F|" + key
			});
		}
	}

	private static List<ManagementObject> InstancesTimed(string cls, string ns)
	{
		List<ManagementObject> list = new List<ManagementObject>();
		string text = ns + ":" + cls;
		if (_absent.Contains(text))
		{
			return list;
		}
		try
		{
			EnumerationOptions options = new EnumerationOptions
			{
				Timeout = ProbeTimeout,
				ReturnImmediately = false,
				Rewindable = false
			};
			using ManagementClass managementClass = new ManagementClass(GetScope(ns), new ManagementPath(cls), new ObjectGetOptions(null, ProbeTimeout, useAmendedQualifiers: false));
			using ManagementObjectCollection managementObjectCollection = managementClass.GetInstances(options);
			foreach (ManagementObject item in managementObjectCollection)
			{
				list.Add(item);
			}
		}
		catch (Exception ex)
		{
			MarkAbsent(text, ex);
		}
		if (list.Count == 0)
		{
			_absent.Add(text);
			if (!_tried.Contains(text))
			{
				_tried.Add(text);
			}
		}
		return list;
	}

	private static void ProbeHpBios(List<SensorReading> res)
	{
		string[] array = new string[2] { "HP_BIOSNumericSensor", "HPBIOS_BIOSNumericSensor" };
		for (int i = 0; i < array.Length; i++)
		{
			List<ManagementObject> list = InstancesTimed(array[i], "root\\HP\\InstrumentedBIOS");
			try
			{
				int num = 0;
				foreach (ManagementObject item in list)
				{
					string text = Str(item, "Name");
					if (FanVendorLogic.IsHpFanRow((long)Num(item, "BaseUnits"), text))
					{
						num++;
						AddChecked(res, "HP BIOS WMI", (text.Length > 0) ? text : ("Fan " + num), FanVendorLogic.HpRpm(Num(item, "CurrentReading"), Num(item, "UnitModifier")), "hpbios|" + num);
					}
				}
			}
			finally
			{
				DisposeAll(list);
			}
			if (res.Count > 0)
			{
				break;
			}
		}
	}

	private static void ProbeLenovoLegion(List<SensorReading> res)
	{
		if (_absent.Contains("LENOVO_FAN_METHOD.Fan_GetCurrentFanSpeed"))
		{
			return;
		}
		List<ManagementObject> list = InstancesTimed("LENOVO_FAN_METHOD", "root\\wmi");
		try
		{
			if (list.Count == 0)
			{
				return;
			}
			ManagementObject managementObject = list[0];
			for (int i = 1; i <= 4; i++)
			{
				try
				{
					ManagementBaseObject methodParameters = managementObject.GetMethodParameters("Fan_GetCurrentFanSpeed");
					if (methodParameters == null)
					{
						_absent.Add("LENOVO_FAN_METHOD.Fan_GetCurrentFanSpeed");
						break;
					}
					methodParameters["FanID"] = i;
					using ManagementBaseObject managementBaseObject = managementObject.InvokeMethod("Fan_GetCurrentFanSpeed", methodParameters, new InvokeMethodOptions(null, ProbeTimeout));
					if (managementBaseObject == null || !TryNum(managementBaseObject["CurrentFanSpeed"], out var d) || d <= 0.0)
					{
						break;
					}
					AddChecked(res, "Lenovo BIOS WMI", i switch
					{
						2 => "GPU Fan", 
						1 => "CPU Fan", 
						_ => "Fan " + i, 
					}, d, "legion|" + i);
				}
				catch (Exception ex)
				{
					if (i == 1)
					{
						MarkAbsent("LENOVO_FAN_METHOD.Fan_GetCurrentFanSpeed", ex);
					}
					break;
				}
			}
		}
		finally
		{
			DisposeAll(list);
		}
	}

	private static void ProbeMsi(List<SensorReading> res)
	{
		if (_absent.Contains("MSI_ACPI.Get_Fan"))
		{
			return;
		}
		List<ManagementObject> list = InstancesTimed("MSI_ACPI", "root\\wmi");
		try
		{
			if (list.Count == 0)
			{
				return;
			}
			ManagementObject managementObject = list[0];
			try
			{
				ManagementBaseObject methodParameters = managementObject.GetMethodParameters("Get_Fan");
				if (methodParameters == null)
				{
					_absent.Add("MSI_ACPI.Get_Fan");
					return;
				}
				using ManagementClass managementClass = new ManagementClass(GetScope("root\\wmi"), new ManagementPath("Package_32"), null);
				using ManagementObject managementObject2 = managementClass.CreateInstance();
				managementObject2["Bytes"] = FanVendorLogic.MsiGetFanInput();
				methodParameters["Data"] = managementObject2;
				using ManagementBaseObject managementBaseObject = managementObject.InvokeMethod("Get_Fan", methodParameters, new InvokeMethodOptions(null, ProbeTimeout));
				List<double?> list2 = FanVendorLogic.MsiParseFans((managementBaseObject?["Data"] as ManagementBaseObject)?["Bytes"] as byte[]);
				for (int i = 0; i < list2.Count; i++)
				{
					if (list2[i].HasValue)
					{
						AddChecked(res, "MSI WMI", i switch
						{
							1 => "GPU Fan", 
							0 => "CPU Fan", 
							_ => "Fan " + (i + 1), 
						}, list2[i].Value, "msi|" + i);
					}
				}
			}
			catch (Exception ex)
			{
				MarkAbsent("MSI_ACPI.Get_Fan", ex);
			}
		}
		finally
		{
			DisposeAll(list);
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sec, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int ret, nint ov);

	private static void ProbeAsusAcpi(List<SensorReading> res)
	{
		if (_absent.Contains("\\\\.\\ATKACPI"))
		{
			return;
		}
		try
		{
			using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\ATKACPI", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (safeFileHandle == null || safeFileHandle.IsInvalid)
			{
				_absent.Add("\\\\.\\ATKACPI");
				return;
			}
			(uint, string)[] array = new (uint, string)[3]
			{
				(1114131u, "CPU Fan"),
				(1114132u, "GPU Fan"),
				(1114161u, "Mid Fan")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(uint, string) tuple = array[i];
				uint item = tuple.Item1;
				string item2 = tuple.Item2;
				byte[] array2 = FanVendorLogic.AsusDstsInput(item);
				byte[] array3 = new byte[16];
				if (DeviceIoControl(safeFileHandle, 2237452u, array2, array2.Length, array3, array3.Length, out var ret, IntPtr.Zero) && ret >= 4)
				{
					double? num = FanVendorLogic.AsusDecodeRpm(BitConverter.ToInt32(array3, 0));
					if (num.HasValue)
					{
						AddChecked(res, "ASUS ACPI (ATKACPI)", item2, num.Value, "atkacpi|" + item.ToString("X"));
					}
				}
			}
		}
		catch (Exception ex)
		{
			MarkAbsent("\\\\.\\ATKACPI", ex);
		}
	}

	private static void ProbeDell(List<SensorReading> res)
	{
		List<ManagementObject> list = Instances("DCIM_NumericSensor", "root\\dcim\\sysman");
		try
		{
			List<(string, double)> list2 = new List<(string, double)>();
			foreach (ManagementObject item in list)
			{
				string text = Str(item, "ElementName");
				if (text.Length == 0)
				{
					text = Str(item, "Name");
				}
				double num = Num(item, "SensorType");
				if (num == 5.0 || num == 19.0 || text.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					list2.Add((text, Num(item, "CurrentReading") * Math.Pow(10.0, Num(item, "UnitModifier"))));
				}
			}
			List<string> list3 = SensorSanity.FanDisplayNames(list2.Select(((string Name, double Rpm) f) => f.Name).ToList());
			for (int num2 = 0; num2 < list2.Count; num2++)
			{
				Add(res, "Dell Command | Monitor", list3[num2], list2[num2].Item2, "dcim|" + (num2 + 1));
			}
		}
		finally
		{
			DisposeAll(list);
		}
	}

	private static double Num(ManagementBaseObject o, string prop)
	{
		try
		{
			double d;
			return TryNum(o[prop], out d) ? d : 0.0;
		}
		catch (Exception ex)
		{
			Diag.Silent("LaptopFanService.Catch", ex);
			return 0.0;
		}
	}

	private static void ScanClass(string cls, string hardware, List<SensorReading> res)
	{
		List<ManagementObject> list = Instances(cls);
		try
		{
			int num = 0;
			foreach (ManagementObject item in list)
			{
				string text = Str(item, "InstanceName");
				if (text.Length == 0)
				{
					text = Str(item, "Name");
				}
				if (text.Length == 0)
				{
					text = Str(item, "ElementName");
				}
				foreach (PropertyData property in item.Properties)
				{
					if (property.Value != null && FanProp.IsMatch(property.Name) && !BadProp.IsMatch(property.Name) && !property.IsArray && TryNum(property.Value, out var d) && !(d < 100.0) && !(d > 30000.0))
					{
						num++;
						string name = LabelFor(property.Name + " " + text, num);
						Add(res, hardware, name, d, cls + "|" + text + "|" + property.Name);
					}
				}
			}
		}
		finally
		{
			DisposeAll(list);
		}
	}

	private static string LabelFor(string hint, int n)
	{
		if (hint.IndexOf("gpu", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "GPU Fan";
		}
		if (hint.IndexOf("cpu", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "CPU Fan";
		}
		return "Fan " + n;
	}

	private static List<string> DiscoverFanClasses()
	{
		List<string> list = new List<string>();
		try
		{
			ManagementScope managementScope = new ManagementScope("root\\wmi");
			managementScope.Connect();
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(managementScope, new ObjectQuery("SELECT * FROM meta_class"));
			managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(10L);
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementBaseObject item in managementObjectCollection)
			{
				using (item)
				{
					if (item["__CLASS"] is string text && text.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0 && !text.StartsWith("__", StringComparison.Ordinal) && !string.Equals(text, "HP_Bio_Fan", StringComparison.OrdinalIgnoreCase) && !string.Equals(text, "Lenovo_VPC_Fan", StringComparison.OrdinalIgnoreCase) && !string.Equals(text, "LENOVO_FAN_METHOD", StringComparison.OrdinalIgnoreCase))
					{
						list.Add(text);
						if (list.Count >= 12)
						{
							break;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Không dò được danh sách lớp quạt trong root\\wmi", ex);
		}
		return list;
	}

	private static List<ManagementObject> Instances(string cls, string ns = "root\\wmi")
	{
		List<ManagementObject> list = new List<ManagementObject>();
		string text = (string.Equals(ns, "root\\wmi", StringComparison.OrdinalIgnoreCase) ? cls : (ns + ":" + cls));
		if (_absent.Contains(text))
		{
			return list;
		}
		try
		{
			using ManagementClass managementClass = new ManagementClass(GetScope(ns), new ManagementPath(cls), null);
			using ManagementObjectCollection managementObjectCollection = managementClass.GetInstances();
			foreach (ManagementObject item in managementObjectCollection)
			{
				list.Add(item);
			}
		}
		catch (Exception ex)
		{
			MarkAbsent(text, ex);
		}
		if (list.Count == 0)
		{
			_absent.Add(text);
			if (!_tried.Contains(text))
			{
				_tried.Add(text);
			}
		}
		return list;
	}

	private static void MarkAbsent(string what, Exception ex)
	{
		_absent.Add(what);
		if (!_tried.Contains(what))
		{
			_tried.Add(what);
		}
		Diag.Silent("Không có / không dùng được: " + what, ex);
	}

	private static void DisposeAll(List<ManagementObject> l)
	{
		foreach (ManagementObject item in l)
		{
			try
			{
				item.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("LaptopFanService.Catch", ex);
			}
		}
	}

	private static string Str(ManagementBaseObject o, string prop)
	{
		try
		{
			return (o[prop]?.ToString() ?? "").Trim();
		}
		catch (Exception ex)
		{
			Diag.Silent("LaptopFanService.Catch", ex);
			return "";
		}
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
			Diag.Silent("LaptopFanService.Catch", ex);
			return false;
		}
	}

	private static double? FirstNumeric(ManagementBaseObject o)
	{
		double? result = null;
		foreach (PropertyData property in o.Properties)
		{
			if (property.Value != null && !property.IsArray && TryNum(property.Value, out var d))
			{
				if (!string.Equals(property.Name, "ReturnValue", StringComparison.OrdinalIgnoreCase))
				{
					return d;
				}
				result = d;
			}
		}
		return result;
	}

	private static void Add(List<SensorReading> res, string hardware, string name, double rpm, string key)
	{
		if (!(rpm < 100.0) && !(rpm > 30000.0))
		{
			res.Add(new SensorReading
			{
				Kind = SensorKind.Fan,
				Hardware = hardware,
				HardwareType = "Fan",
				Name = name,
				Value = rpm,
				Key = "F|" + key
			});
		}
	}

	public static NvGpuFan ReadGpuFanFallback()
	{
		long tickCount = Environment.TickCount64;
		bool flag = false;
		lock (L)
		{
			if (_gpuNoFan)
			{
				return null;
			}
			if (_gpuFirstAsk < 0)
			{
				_gpuFirstAsk = tickCount;
			}
			if (tickCount - _gpuTick < 3000)
			{
				return _gpuFan;
			}
			_gpuTick = tickCount;
		}
		NvGpuFan nvGpuFan = null;
		bool flag2 = false;
		try
		{
			double percent;
			string name;
			switch (NvmlTelemetryService.TryReadActiveFan(out percent, out name))
			{
			case NvmlTelemetryService.FanReadResult.Ok:
				nvGpuFan = new NvGpuFan
				{
					Name = (name ?? "NVIDIA GPU"),
					Percent = percent
				};
				break;
			case NvmlTelemetryService.FanReadResult.NoFan:
				flag2 = true;
				break;
			case NvmlTelemetryService.FanReadResult.Unavailable:
				lock (L)
				{
					if (!_smiTried && tickCount - _gpuFirstAsk >= 20000)
					{
						_smiTried = true;
						flag = true;
					}
				}
				break;
			}
			if (flag)
			{
				nvGpuFan = (from f in NvidiaSmi.QueryFan()
					orderby f.Percent descending
					select f).FirstOrDefault();
				flag2 = nvGpuFan == null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Đọc quạt GPU (NVML / nvidia-smi)", ex);
		}
		lock (L)
		{
			_gpuFan = nvGpuFan;
			if (flag2)
			{
				_gpuNoFan = true;
				Diag.Log("Fan", "Info", "GPU NVIDIA không công bố tốc độ quạt cho driver (thường gặp trên laptop) - không hỏi lại trong phiên này.");
			}
		}
		return nvGpuFan;
	}

	private static bool IsGpuHardware(SensorReading r)
	{
		if (r.HardwareType != null)
		{
			return r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static FanStatus Resolve(SensorReading[] snap, AuxSensor[] aux, NvGpuFan smi)
	{
		FanStatus fanStatus = new FanStatus();
		List<string> list = new List<string>();
		snap = snap ?? new SensorReading[0];
		aux = aux ?? new AuxSensor[0];
		List<SensorReading> list2 = (from r in snap
			where r.Kind == SensorKind.Fan && r.Value > 0.0 && !IsGpuFan(r)
			orderby r.Value descending
			select r).ToList();
		foreach (SensorReading item in list2)
		{
			list.Add(item.Name + " " + item.Value.ToString("F0", CultureInfo.InvariantCulture) + " RPM");
		}
		List<SensorReading> list3 = (from r in snap
			where r.Kind == SensorKind.Fan && IsGpuFan(r) && (r.Value > 0.0 || IsGpuHardware(r))
			orderby r.Value descending
			select r).ToList();
		List<AuxSensor> list4 = (from a in aux
			where a.Type == "Control" && a.HardwareType != null && a.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && a.Name != null && a.Name.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0 && a.Value >= 0.0 && a.Value <= 100.0
			orderby a.Value descending
			select a).ToList();
		foreach (SensorReading item2 in list3)
		{
			list.Add(item2.Name + " " + item2.Value.ToString("F0", CultureInfo.InvariantCulture) + " RPM (GPU)");
		}
		foreach (AuxSensor item3 in list4)
		{
			list.Add(item3.Value.ToString("F0", CultureInfo.InvariantCulture) + " % (GPU Fan)");
		}
		if (list3.Count == 0 && list4.Count == 0 && smi != null)
		{
			list.Add(smi.Percent.ToString("F0", CultureInfo.InvariantCulture) + " % (GPU Fan)");
		}
		if (list2.Count > 0)
		{
			SensorReading sensorReading = list2[0];
			fanStatus.Available = true;
			fanStatus.Rpm = sensorReading.Value;
			fanStatus.Source = sensorReading.Hardware ?? "";
			fanStatus.Display = sensorReading.Value.ToString("F0", CultureInfo.InvariantCulture) + " RPM";
		}
		else if (list3.Count > 0)
		{
			SensorReading sensorReading2 = list3[0];
			fanStatus.Available = true;
			fanStatus.IsGpu = true;
			fanStatus.Rpm = sensorReading2.Value;
			fanStatus.Source = sensorReading2.Hardware ?? "GPU";
			fanStatus.Display = sensorReading2.Value.ToString("F0", CultureInfo.InvariantCulture) + " RPM (GPU)";
		}
		else if (list4.Count > 0)
		{
			AuxSensor auxSensor = list4[0];
			fanStatus.Available = true;
			fanStatus.IsGpu = true;
			fanStatus.Percent = auxSensor.Value;
			fanStatus.Source = auxSensor.Hardware ?? "GPU";
			fanStatus.Display = auxSensor.Value.ToString("F0", CultureInfo.InvariantCulture) + " % (GPU Fan)";
		}
		else if (smi != null)
		{
			fanStatus.Available = true;
			fanStatus.IsGpu = true;
			fanStatus.Percent = smi.Percent;
			fanStatus.Source = "nvidia-smi";
			fanStatus.Display = smi.Percent.ToString("F0", CultureInfo.InvariantCulture) + " % (GPU Fan)";
		}
		fanStatus.All = string.Join(" | ", list);
		if (!fanStatus.Available)
		{
			fanStatus.Display = "Tự động (EC)";
		}
		return fanStatus;
	}
}
