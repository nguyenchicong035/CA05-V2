using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Controls;

namespace SysInfoWpf.Services;

internal static class CpuThermal
{
	private sealed class ZoneRead
	{
		public readonly string Name;

		public readonly double C;

		public ZoneRead(string n, double c)
		{
			Name = n;
			C = c;
		}
	}

	public const int DefaultTjMax = 95;

	private const uint IA32_THERM_STATUS = 412u;

	private const uint IA32_TEMPERATURE_TARGET = 418u;

	private const uint IA32_PACKAGE_THERM_STATUS = 433u;

	private static readonly bool _admin = Native.IsAdmin();

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static volatile int _tjMax;

	private static volatile bool _tjMeasured;

	private static volatile bool _tjMsrTried;

	private static Thread _poll;

	private static volatile bool _prochot;

	private static volatile bool _started;

	private static volatile bool _readable;

	private static readonly ZoneRead[] NoZones = new ZoneRead[0];

	private static readonly SensorReading[] NoSnap = new SensorReading[0];

	private static readonly Regex RxCore = new Regex("^(CPU\\s+)?([PE]-)?Core\\s*#\\s*\\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static volatile ZoneRead[] _zWin = NoZones;

	private static volatile ZoneRead[] _zAcpi = NoZones;

	private static volatile ZoneRead[] _zDell = NoZones;

	private static volatile ZoneRead[] _zDellWmi = NoZones;

	private static long _nextWin;

	private static long _nextAcpi;

	private static long _nextDell;

	private static long _nextDellWmi;

	private static int _tpStarted;

	private static long _startTick;

	private static readonly object _tl = new object();

	private static CpuTempResult _lastGood;

	private static long _lastGoodTick;

	private static readonly Regex RxNotCpuZone = new Regex("BAT|SKN|SKIN|CHG|CHRG|CHARG|AMB|AMBIENT|PCH|SSD|NVM|WIFI|WLAN|MEM|DIMM|VRM|CHASSIS|CASE|FAN", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] DellWmiClasses = new string[2] { "DellSmbios_Sensor", "Dell_TemperatureSensor" };

	private static readonly string[] DellWmiValueProps = new string[6] { "CurrentReading", "CurrentValue", "CurrentTemperature", "Temperature", "Reading", "Value" };

	private static readonly string[] DellWmiNameProps = new string[5] { "ElementName", "SensorName", "Name", "Description", "InstanceName" };

	private static readonly Dictionary<string, ThermalZoneGuard.Track> _track = new Dictionary<string, ThermalZoneGuard.Track>(StringComparer.OrdinalIgnoreCase);

	private static volatile string _frozenNote = "";

	private static readonly object _trackLock = new object();

	private static int _hvci = -1;

	public static ThrottleStatus Current
	{
		get
		{
			ThrottleStatus throttleStatus = new ThrottleStatus
			{
				Ready = _admin
			};
			if (!_admin)
			{
				return throttleStatus;
			}
			SensorService sensors = App.Sensors;
			SensorReading[] snap = sensors.Latest ?? new SensorReading[0];
			AuxSensor[] array = sensors.AuxSensors ?? new AuxSensor[0];
			EnsurePoll();
			throttleStatus.TjMax = ResolveTjMax(snap, out var measured);
			throttleStatus.TjMaxMeasured = measured;
			throttleStatus.CoreMax = CoreMaxOf(snap);
			List<string> list = new List<string>();
			AuxSensor[] array2 = array;
			foreach (AuxSensor auxSensor in array2)
			{
				if (!(auxSensor.HardwareType != "Cpu") && IsThrottleName(auxSensor.Name) && (!(auxSensor.Type != "Factor") || !(auxSensor.Type != "Level") || !(auxSensor.Type != "Control")) && auxSensor.Value > 0.0)
				{
					list.Add(auxSensor.Name + " = " + auxSensor.Value.ToString("F0", Inv));
					throttleStatus.HardwareFlag = true;
				}
			}
			if (_readable && _prochot)
			{
				list.Add("PROCHOT (MSR)");
				throttleStatus.HardwareFlag = true;
			}
			if (!double.IsNaN(throttleStatus.CoreMax) && throttleStatus.CoreMax >= (double)throttleStatus.TjMax)
			{
				list.Add("Core Max " + throttleStatus.CoreMax.ToString("F1", Inv) + " °C >= " + MeasuredText.TjMaxText(throttleStatus.TjMax, throttleStatus.TjMaxMeasured));
			}
			throttleStatus.Active = list.Count > 0;
			throttleStatus.Trigger = string.Join(" | ", list);
			return throttleStatus;
		}
	}

	public static bool ProchotActive => Current.Active;

	public static bool ProchotReadable => _admin;

	public static bool HasDellCpuTemperature
	{
		get
		{
			EnsureThermalPoll();
			if (!TryPickCpuZone(_zDell, out var pick))
			{
				return TryPickCpuZone(_zDellWmi, out pick);
			}
			return true;
		}
	}

	public static string FrozenNote => _frozenNote;

	public static bool IsVbsHvciActive
	{
		get
		{
			if (_hvci >= 0)
			{
				return _hvci == 1;
			}
			bool flag = false;
			try
			{
				using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity"))
				{
					object obj = registryKey?.GetValue("Enabled");
					if (obj != null && Convert.ToInt32(obj, Inv) == 1)
					{
						flag = true;
					}
				}
				if (!flag)
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard");
					object obj2 = registryKey2?.GetValue("EnableVirtualizationBasedSecurity");
					if (obj2 != null && Convert.ToInt32(obj2, Inv) == 1)
					{
						flag = true;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Kiểm tra VBS / HVCI", ex);
			}
			_hvci = (flag ? 1 : 0);
			return flag;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern nuint SetThreadAffinityMask(nint hThread, nuint mask);

	public static bool TryReadTjMax(bool isIntel, SensorReading[] snap, out int tjMax)
	{
		if (_tjMeasured && Valid(_tjMax))
		{
			tjMax = _tjMax;
			return true;
		}
		int num;
		if (!TjMaxFromNamedSensor(snap, out tjMax) && (!isIntel || !TjMaxFromMsr(out tjMax)))
		{
			num = (TjMaxFromDistance(snap, out tjMax) ? 1 : 0);
			if (num == 0)
			{
				goto IL_0055;
			}
		}
		else
		{
			num = 1;
		}
		_tjMax = tjMax;
		_tjMeasured = true;
		goto IL_0055;
		IL_0055:
		return (byte)num != 0;
	}

	private static bool TjMaxFromNamedSensor(SensorReading[] snap, out int tjMax)
	{
		tjMax = 0;
		if (snap == null)
		{
			return false;
		}
		SensorReading sensorReading = snap.FirstOrDefault((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Name.IndexOf("TjMax", StringComparison.OrdinalIgnoreCase) >= 0 && x.Name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) < 0);
		if (sensorReading != null && Valid(sensorReading.Value))
		{
			tjMax = (int)Math.Round(sensorReading.Value);
			return true;
		}
		return false;
	}

	private static bool TjMaxFromDistance(SensorReading[] snap, out int tjMax)
	{
		tjMax = 0;
		if (snap == null)
		{
			return false;
		}
		foreach (SensorReading d in snap.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Name.IndexOf("Distance to TjMax", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			string coreName = Regex.Replace(d.Name, "\\s*Distance to TjMax.*$", "", RegexOptions.IgnoreCase).Trim();
			SensorReading sensorReading = snap.FirstOrDefault((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Hardware == d.Hardware && string.Equals(x.Name, coreName, StringComparison.OrdinalIgnoreCase));
			if (sensorReading != null && Valid(sensorReading.Value + d.Value))
			{
				tjMax = (int)Math.Round(sensorReading.Value + d.Value);
				return true;
			}
		}
		return false;
	}

	private static bool TjMaxFromMsr(out int tjMax)
	{
		tjMax = 0;
		if (!_admin || !TurboFallback.WaitForLhm(4000))
		{
			return false;
		}
		TurboFallback.ReadMsrFn read = TurboFallback.FindReadMsr();
		if (read == null)
		{
			return false;
		}
		int val = 0;
		Thread thread = new Thread(() =>
		{
			try
			{
				SetThreadAffinityMask(GetCurrentThread(), 1u);
				if (read(418u, out var eax, out var _))
				{
					val = (int)((eax >> 16) & 0xFF);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Đọc MSR 0x1A2 (TjMax)", ex);
			}
		});
		thread.IsBackground = true;
		thread.Name = "TjMaxReader";
		thread.Start();
		if (thread.Join(3000) && Valid(val))
		{
			tjMax = val;
			return true;
		}
		return false;
	}

	private static bool Valid(double c)
	{
		if (c >= 70.0)
		{
			return c <= 125.0;
		}
		return false;
	}

	private static int ResolveTjMax(SensorReading[] snap, out bool measured)
	{
		if (_tjMeasured)
		{
			measured = true;
			return _tjMax;
		}
		if (TjMaxFromNamedSensor(snap, out var tjMax) || TjMaxFromDistance(snap, out tjMax))
		{
			_tjMax = tjMax;
			_tjMeasured = true;
			measured = true;
			return tjMax;
		}
		if (!_tjMsrTried && _admin && snap != null && snap.Any((SensorReading x) => x.HardwareType == "Cpu" && x.Hardware != null && x.Hardware.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			_tjMsrTried = true;
			Task.Run(() =>
			{
				try
				{
					if (TjMaxFromMsr(out var tjMax2))
					{
						_tjMax = tjMax2;
						_tjMeasured = true;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("TjMax qua MSR (nền)", ex);
				}
			});
		}
		measured = false;
		return 95;
	}

	private static bool IsThrottleName(string n)
	{
		if (!string.IsNullOrEmpty(n))
		{
			if (n.IndexOf("Throttl", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return n.IndexOf("PROCHOT", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}
		return false;
	}

	private static double CoreMaxOf(SensorReading[] snap)
	{
		if (snap == null)
		{
			return double.NaN;
		}
		List<SensorReading> list = snap.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && !TempScale.IsThresholdName(x.Name) && x.Value > 0.0 && x.Value <= 150.0).ToList();
		if (list.Count == 0)
		{
			list = snap.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Acpi" && x.Value > 0.0 && x.Value <= 150.0).ToList();
		}
		if (list.Count == 0)
		{
			return double.NaN;
		}
		List<SensorReading> list2 = list.Where((SensorReading x) => x.Name.EndsWith("Core Max", StringComparison.OrdinalIgnoreCase)).ToList();
		return ((list2.Count > 0) ? list2 : list).Max((SensorReading x) => x.Value);
	}

	private static void EnsurePoll()
	{
		if (!_started)
		{
			_started = true;
			_poll = new Thread(PollLoop)
			{
				IsBackground = true,
				Name = "ProchotPoll"
			};
			_poll.Start();
		}
	}

	private static void PollLoop()
	{
		try
		{
			if (!_admin || !TurboFallback.WaitForLhm(15000))
			{
				return;
			}
			TurboFallback.ReadMsrFn readMsrFn = TurboFallback.FindReadMsr();
			if (readMsrFn == null)
			{
				return;
			}
			SetThreadAffinityMask(GetCurrentThread(), 1u);
			bool flag = true;
			bool flag2 = true;
			while (flag | flag2)
			{
				bool flag3 = false;
				uint edx;
				if (flag)
				{
					if (readMsrFn(433u, out var eax, out edx))
					{
						flag3 |= (eax & 4) != 0;
					}
					else
					{
						flag = false;
					}
				}
				if (flag2)
				{
					if (readMsrFn(412u, out var eax2, out edx))
					{
						flag3 |= (eax2 & 4) != 0;
					}
					else
					{
						flag2 = false;
					}
				}
				_prochot = flag3;
				if (flag | flag2)
				{
					_readable = true;
				}
				Thread.Sleep(1000);
			}
			_prochot = false;
		}
		catch (Exception ex)
		{
			_prochot = false;
			Diag.Silent("Đọc cờ PROCHOT qua MSR", ex);
		}
	}

	private static bool Has(SensorReading r, string s)
	{
		if (r.Name != null)
		{
			return r.Name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static double EstimateFromLoad(double cpuUsagePercent, double currentFreqGhz)
	{
		double num = (double.IsNaN(cpuUsagePercent) ? 0.0 : Math.Max(0.0, Math.Min(100.0, cpuUsagePercent)));
		double val = 42.0 + num * 0.45 + (double)((currentFreqGhz > 3.5) ? 5 : 0);
		return Math.Max(30.0, Math.Min(100.0, val));
	}

	public static double EstimateFromPower(double cpuPackageWatts, double cpuUsagePercent)
	{
		double num = (double.IsNaN(cpuPackageWatts) ? 0.0 : Math.Max(0.0, Math.Min(400.0, cpuPackageWatts)));
		double num2 = (double.IsNaN(cpuUsagePercent) ? 0.0 : Math.Max(0.0, Math.Min(100.0, cpuUsagePercent)));
		double val = 40.0 + num * 0.4 + num2 * 0.25;
		return Math.Max(30.0, Math.Min(100.0, val));
	}

	public static bool TryGetCpuPackagePower(SensorReading[] snap, out double watts)
	{
		watts = 0.0;
		if (snap == null)
		{
			return false;
		}
		List<SensorReading> list = snap.Where((SensorReading x) => x.Kind == SensorKind.Power && x.HardwareType == "Cpu" && x.Value > 0.0 && x.Value < 1000.0 && !double.IsNaN(x.Value)).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		List<SensorReading> list2 = list.Where((SensorReading x) => Has(x, "Package")).ToList();
		if (list2.Count > 0)
		{
			watts = list2.Max((SensorReading x) => x.Value);
			return true;
		}
		List<SensorReading> list3 = list.Where((SensorReading x) => !Has(x, "Graphics") && !Has(x, "Memory") && !Has(x, "DRAM")).ToList();
		watts = ((list3.Count > 0) ? list3 : list).Max((SensorReading x) => x.Value);
		return watts > 0.0;
	}

	public static CpuTempResult GetTemperature()
	{
		EnsureThermalPoll();
		SensorReading[] snap = App.Sensors.Latest ?? NoSnap;
		CpuTempResult cpuTempResult = FromLhm(snap) ?? FromDell() ?? FromWindowsCounter() ?? FromAcpi() ?? FromSocIgpu(snap);
		long tickCount = Environment.TickCount64;
		lock (_tl)
		{
			if (cpuTempResult != null)
			{
				_lastGood = cpuTempResult;
				_lastGoodTick = tickCount;
				return cpuTempResult;
			}
			if (_lastGood != null && tickCount - _lastGoodTick < 10000)
			{
				return _lastGood;
			}
		}
		return new CpuTempResult
		{
			Probing = (tickCount - _startTick < 8000 || !App.Sensors.EngineReady)
		};
	}

	private static CpuTempResult FromLhm(SensorReading[] snap)
	{
		List<SensorReading> list = snap.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Hardware != "Windows" && !TempScale.IsThresholdName(x.Name) && x.Value > 0.0 && x.Value <= 150.0).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		SensorReading sensorReading = list.FirstOrDefault((SensorReading x) => Has(x, "Package"));
		double celsius;
		string detail;
		if (sensorReading != null)
		{
			celsius = sensorReading.Value;
			detail = "LHM Package";
		}
		else if ((sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.EndsWith("Core Max", StringComparison.OrdinalIgnoreCase))) != null)
		{
			celsius = sensorReading.Value;
			detail = "LHM Core Max";
		}
		else if ((sensorReading = list.FirstOrDefault((SensorReading x) => Has(x, "Tctl") || Has(x, "Tdie"))) != null)
		{
			celsius = sensorReading.Value;
			detail = "LHM " + sensorReading.Name;
		}
		else
		{
			List<SensorReading> list2 = list.Where((SensorReading x) => RxCore.IsMatch(x.Name ?? "")).ToList();
			if (list2.Count > 0)
			{
				celsius = list2.Average((SensorReading x) => x.Value);
				detail = "LHM trung bình " + list2.Count + " nhân";
			}
			else
			{
				sensorReading = list.OrderByDescending((SensorReading x) => x.Value).First();
				celsius = sensorReading.Value;
				detail = "LHM " + sensorReading.Name;
			}
		}
		return new CpuTempResult
		{
			Available = true,
			Celsius = celsius,
			Tier = 1,
			Source = "LHM",
			Detail = detail,
			SensorCount = list.Count
		};
	}

	private static CpuTempResult FromWindowsCounter()
	{
		ZoneRead[] zWin = _zWin;
		if (zWin.Length == 0)
		{
			return null;
		}
		ZoneRead zoneRead = zWin.OrderByDescending((ZoneRead x) => x.C).First();
		return new CpuTempResult
		{
			Available = true,
			Celsius = zoneRead.C,
			Tier = 2,
			Source = "Windows Thermal Counter",
			Detail = "Windows Native · Thermal Counter" + ((zoneRead.Name.Length > 0) ? (" (" + zoneRead.Name + ")") : "")
		};
	}

	private static CpuTempResult FromDell()
	{
		if (TryPickCpuZone(_zDell, out var pick))
		{
			return new CpuTempResult
			{
				Available = true,
				Celsius = pick.C,
				Tier = 3,
				Source = "Dell WMI",
				Detail = "Dell DCIM" + ((pick.Name.Length > 0) ? (" · " + pick.Name) : "")
			};
		}
		if (TryPickCpuZone(_zDellWmi, out pick))
		{
			return new CpuTempResult
			{
				Available = true,
				Celsius = pick.C,
				Tier = 3,
				Source = "Dell WMI",
				Detail = "Dell BIOS WMI" + ((pick.Name.Length > 0) ? (" · " + pick.Name) : "")
			};
		}
		return null;
	}

	private static CpuTempResult FromAcpi()
	{
		ZoneRead[] zAcpi = _zAcpi;
		if (zAcpi.Length == 0)
		{
			return null;
		}
		if (TryPickCpuZone(zAcpi, out var pick))
		{
			return new CpuTempResult
			{
				Available = true,
				Celsius = pick.C,
				Tier = 3,
				Source = "ACPI Zone",
				Detail = "ACPI Thermal Zone" + ((pick.Name.Length > 0) ? (" · " + pick.Name) : "")
			};
		}
		ZoneRead[] array = zAcpi.Where((ZoneRead x) => !RxNotCpuZone.IsMatch(x.Name ?? "")).ToArray();
		if (array.Length == 0)
		{
			return null;
		}
		ZoneRead zoneRead = array.OrderByDescending((ZoneRead x) => x.C).First();
		return new CpuTempResult
		{
			Available = true,
			Celsius = zoneRead.C,
			Tier = 3,
			Source = "ACPI Zone",
			Detail = "ACPI Thermal Zone" + ((zoneRead.Name.Length > 0) ? (" · " + zoneRead.Name) : "")
		};
	}

	private static ZoneRead[] CpuZonesOnly(ZoneRead[] zones)
	{
		if (zones == null || zones.Length == 0)
		{
			return NoZones;
		}
		ZoneRead[] array = zones.Where((ZoneRead x) => IsCpuZoneName(x.Name)).ToArray();
		if (array.Length != 0)
		{
			return array;
		}
		if (!zones.All((ZoneRead x) => string.IsNullOrEmpty(x.Name)))
		{
			return NoZones;
		}
		return zones;
	}

	private static bool IsCpuZoneName(string n)
	{
		if (!string.IsNullOrEmpty(n))
		{
			if (n.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("Processor", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("Proc", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return n.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}
		return false;
	}

	private static bool TryPickCpuZone(ZoneRead[] zones, out ZoneRead pick)
	{
		pick = null;
		if (zones == null || zones.Length == 0)
		{
			return false;
		}
		List<ZoneRead> list = zones.Where((ZoneRead x) => IsCpuZoneName(x.Name)).ToList();
		if (list.Count > 0)
		{
			pick = list.OrderByDescending((ZoneRead x) => x.C).First();
			return true;
		}
		if (zones.All((ZoneRead x) => string.IsNullOrEmpty(x.Name)))
		{
			pick = zones.OrderByDescending((ZoneRead x) => x.C).First();
			return true;
		}
		return false;
	}

	private static CpuTempResult FromSocIgpu(SensorReading[] snap)
	{
		List<SensorReading> list = snap.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.Value > 0.0 && x.Value <= 150.0 && !TempScale.IsThresholdName(x.Name) && (x.HardwareType == "GpuIntel" || (x.HardwareType == "GpuAmd" && x.Hardware != null && x.Hardware.IndexOf("Graphics", StringComparison.OrdinalIgnoreCase) >= 0))).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		SensorReading sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0) ?? list.OrderByDescending((SensorReading x) => x.Value).First();
		return new CpuTempResult
		{
			Available = true,
			Celsius = sensorReading.Value,
			Tier = 4,
			Source = "SoC / iGPU",
			Detail = "SoC / iGPU · " + sensorReading.Hardware
		};
	}

	private static void EnsureThermalPoll()
	{
		if (Interlocked.Exchange(ref _tpStarted, 1) == 0)
		{
			_startTick = Environment.TickCount64;
			Thread thread = new Thread(ThermalPollLoop);
			thread.IsBackground = true;
			thread.Name = "ThermalPoll";
			thread.Priority = ThreadPriority.BelowNormal;
			thread.Start();
		}
	}

	private static void ThermalPollLoop()
	{
		while (true)
		{
			try
			{
				if (FromLhm(App.Sensors.Latest ?? NoSnap) == null)
				{
					PollWmiOnce();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("ThermalPoll", ex);
			}
			Thread.Sleep(2000);
		}
	}

	private static void PollWmiOnce()
	{
		long tickCount = Environment.TickCount64;
		if (tickCount >= _nextWin)
		{
			List<WmiObj> list = Wmi.Query("Win32_PerfFormattedData_Counters_ThermalZoneInformation", "root\\cimv2", null, "Sensor", "*", quiet: true);
			List<ZoneRead> list2 = new List<ZoneRead>();
			foreach (WmiObj item in list)
			{
				double num = item.D("Temperature");
				if (num <= 0.0)
				{
					num = item.D("HighPrecisionTemperature") / 10.0;
				}
				double num2 = num - 273.15;
				if (num2 > 0.0 && num2 < 150.0)
				{
					list2.Add(new ZoneRead(item.S("Name"), num2));
				}
			}
			_zWin = FilterFrozen("WinTZ", list2);
			if (list2.Count == 0)
			{
				_nextWin = tickCount + 60000;
			}
		}
		if (tickCount >= _nextAcpi)
		{
			List<WmiObj> list3 = Wmi.Query("MSAcpi_ThermalZoneTemperature", "root\\wmi", null, "Sensor", "*", quiet: true);
			List<ZoneRead> list4 = new List<ZoneRead>();
			foreach (WmiObj item2 in list3)
			{
				double num3 = (item2.D("CurrentTemperature") - 2732.0) / 10.0;
				if (num3 > 0.0 && num3 < 150.0)
				{
					string text = item2.S("InstanceName");
					int num4 = text.LastIndexOf('\\');
					list4.Add(new ZoneRead((num4 >= 0) ? text.Substring(num4 + 1) : text, num3));
				}
			}
			_zAcpi = FilterFrozen("ACPI", list4);
			if (list4.Count == 0)
			{
				_nextAcpi = tickCount + 60000;
			}
		}
		if (tickCount >= _nextDell)
		{
			List<WmiObj> list5 = Wmi.Query("DCIM_NumericSensor", "root\\dcim\\sysman", "SensorType = 2", "Sensor", "*", quiet: true);
			if (list5.Count == 0)
			{
				list5 = Wmi.Query("DCIM_NumericSensor", "root\\cimv2", "SensorType = 2", "Sensor", "*", quiet: true);
			}
			List<ZoneRead> list6 = new List<ZoneRead>();
			foreach (WmiObj item3 in list5)
			{
				double num5 = item3.D("CurrentReading") * Math.Pow(10.0, item3.D("UnitModifier"));
				switch (item3.L("BaseUnits"))
				{
				case 3L:
					num5 = (num5 - 32.0) * 5.0 / 9.0;
					break;
				case 4L:
					num5 -= 273.15;
					break;
				}
				if (num5 > 0.0 && num5 < 150.0)
				{
					list6.Add(new ZoneRead((item3.S("ElementName").Length > 0) ? item3.S("ElementName") : item3.S("Name"), num5));
				}
			}
			_zDell = ((list6.Count > 0) ? list6.ToArray() : NoZones);
			if (list6.Count == 0)
			{
				_nextDell = tickCount + 60000;
			}
			else
			{
				_nextWin = Math.Max(_nextWin, tickCount + 30000);
				_nextAcpi = Math.Max(_nextAcpi, tickCount + 30000);
			}
		}
		if (tickCount < _nextDellWmi)
		{
			return;
		}
		List<ZoneRead> list7 = new List<ZoneRead>();
		int num6 = 0;
		string[] dellWmiClasses = DellWmiClasses;
		for (int i = 0; i < dellWmiClasses.Length; i++)
		{
			List<WmiObj> list8 = Wmi.Query(dellWmiClasses[i], "root\\wmi", null, "Sensor", "*", quiet: true);
			num6 += list8.Count;
			foreach (WmiObj item4 in list8)
			{
				double num7 = DellWmiCelsius(item4);
				if (num7 > 0.0 && num7 < 150.0)
				{
					list7.Add(new ZoneRead(DellWmiName(item4), num7));
				}
			}
		}
		_zDellWmi = ((list7.Count > 0) ? list7.ToArray() : NoZones);
		if (num6 == 0)
		{
			_nextDellWmi = tickCount + 300000;
		}
	}

	public static bool ForceUserModeProbe(out string source)
	{
		source = "";
		try
		{
			_nextWin = 0L;
			_nextAcpi = 0L;
			_nextDell = 0L;
			_nextDellWmi = 0L;
			PollWmiOnce();
			if (TryPickCpuZone(_zDell, out var pick))
			{
				source = "Dell WMI (DCIM)";
				return true;
			}
			if (TryPickCpuZone(_zDellWmi, out pick))
			{
				source = "Dell WMI (root\\wmi)";
				return true;
			}
			if (_zAcpi.Length != 0)
			{
				source = "ACPI Zone";
				return true;
			}
			if (_zWin.Length != 0)
			{
				source = "Windows Thermal Counter";
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuThermal.ForceUserModeProbe", ex);
		}
		return false;
	}

	private static double DellWmiCelsius(WmiObj r)
	{
		if (r.Has("SensorType") && r.L("SensorType") != 2 && DellWmiName(r).IndexOf("temp", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return 0.0;
		}
		string[] dellWmiValueProps = DellWmiValueProps;
		foreach (string n in dellWmiValueProps)
		{
			if (!r.Has(n))
			{
				continue;
			}
			double num = r.D(n);
			if (!(num <= 0.0))
			{
				if (r.Has("UnitModifier"))
				{
					num *= Math.Pow(10.0, r.D("UnitModifier"));
				}
				if (num > 1500.0)
				{
					return (num - 2732.0) / 10.0;
				}
				if (num > 200.0)
				{
					return num - 273.15;
				}
				return num;
			}
		}
		return 0.0;
	}

	private static string DellWmiName(WmiObj r)
	{
		string[] dellWmiNameProps = DellWmiNameProps;
		foreach (string n in dellWmiNameProps)
		{
			string text = r.S(n);
			if (text.Length != 0)
			{
				int num = text.LastIndexOf('\\');
				if (num < 0 || num >= text.Length - 1)
				{
					return text;
				}
				return text.Substring(num + 1);
			}
		}
		return "";
	}

	private static ZoneRead[] FilterFrozen(string prefix, List<ZoneRead> l)
	{
		if (l == null || l.Count == 0)
		{
			return NoZones;
		}
		double cpuLoad = 0.0;
		try
		{
			cpuLoad = App.Sensors?.CpuLoad ?? 0.0;
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuThermal.FilterFrozen.Load", ex);
		}
		List<ZoneRead> list = new List<ZoneRead>();
		lock (_trackLock)
		{
			foreach (ZoneRead item in l)
			{
				if (ThermalZoneGuard.Accept(_track, prefix + "|" + item.Name, item.C, cpuLoad))
				{
					list.Add(item);
				}
			}
			List<string> list2 = (from kv in _track
				where kv.Value.Frozen
				select (kv.Key.StartsWith("ACPI|", StringComparison.OrdinalIgnoreCase) ? "ACPI ThermalZone " : "Windows Thermal Counter ") + kv.Key.Substring(kv.Key.IndexOf('|') + 1) + " " + kv.Value.Why).Distinct().ToList();
			_frozenNote = ((list2.Count > 0) ? string.Join("; ", list2) : "");
		}
		if (list.Count <= 0)
		{
			return NoZones;
		}
		return list.ToArray();
	}

	internal static void AppendNativeReadings(List<SensorReading> list)
	{
		EnsureThermalPoll();
		int num = 0;
		ZoneRead[] zAcpi = _zAcpi;
		foreach (ZoneRead zoneRead in zAcpi)
		{
			num++;
			list.Add(new SensorReading
			{
				Kind = SensorKind.Temperature,
				Hardware = "ACPI",
				HardwareType = "Acpi",
				Name = "ACPI ThermalZone " + num,
				Value = zoneRead.C,
				Key = "T|ACPI|" + num
			});
		}
		num = 0;
		zAcpi = _zWin;
		foreach (ZoneRead zoneRead2 in zAcpi)
		{
			num++;
			list.Add(new SensorReading
			{
				Kind = SensorKind.Temperature,
				Hardware = "Windows Thermal Counter",
				HardwareType = "Acpi",
				Name = "Thermal Counter " + ((zoneRead2.Name.Length > 0) ? zoneRead2.Name : num.ToString(Inv)),
				Value = zoneRead2.C,
				Key = "T|WinTZ|" + num
			});
		}
		num = 0;
		zAcpi = CpuZonesOnly(_zDell);
		foreach (ZoneRead zoneRead3 in zAcpi)
		{
			num++;
			list.Add(new SensorReading
			{
				Kind = SensorKind.Temperature,
				Hardware = "Dell DCIM",
				HardwareType = "Acpi",
				Name = "Dell DCIM " + ((zoneRead3.Name.Length > 0) ? zoneRead3.Name : num.ToString(Inv)),
				Value = zoneRead3.C,
				Key = "T|DCIM|" + num
			});
		}
		num = 0;
		zAcpi = CpuZonesOnly(_zDellWmi);
		foreach (ZoneRead zoneRead4 in zAcpi)
		{
			num++;
			list.Add(new SensorReading
			{
				Kind = SensorKind.Temperature,
				Hardware = "Dell BIOS WMI",
				HardwareType = "Acpi",
				Name = "Dell WMI " + ((zoneRead4.Name.Length > 0) ? zoneRead4.Name : num.ToString(Inv)),
				Value = zoneRead4.C,
				Key = "T|DellWmi|" + num
			});
		}
	}
}
