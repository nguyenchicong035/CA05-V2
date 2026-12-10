using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

internal sealed class TrayMetricReader : IDisposable
{
	private BatterySnapshot _bat;

	private long _batTick = -1L;

	private readonly object _gate = new object();

	private long _netRx = -1L;

	private long _netTx = -1L;

	private long _netTick;

	private double _rxRate;

	private double _txRate;

	private long _netRateTick = -1L;

	private PerformanceCounter _diskRead;

	private PerformanceCounter _diskWrite;

	private bool _diskFailed;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static readonly TrayIconKind[] KindOrder = new TrayIconKind[9]
	{
		TrayIconKind.Tile,
		TrayIconKind.Bar,
		TrayIconKind.Graph,
		TrayIconKind.Gauge,
		TrayIconKind.Alternate,
		TrayIconKind.Text1,
		TrayIconKind.Text2,
		TrayIconKind.Custom,
		TrayIconKind.Battery
	};

	public static readonly TrayMetric[] MetricOrder = new TrayMetric[21]
	{
		TrayMetric.CpuLoad,
		TrayMetric.CpuTemp,
		TrayMetric.CpuClock,
		TrayMetric.CpuPower,
		TrayMetric.GpuLoad,
		TrayMetric.GpuTemp,
		TrayMetric.NpuLoad,
		TrayMetric.RamUsage,
		TrayMetric.RamUsedGb,
		TrayMetric.RamFree,
		TrayMetric.NetDown,
		TrayMetric.NetUp,
		TrayMetric.NetTotal,
		TrayMetric.DiskRead,
		TrayMetric.DiskWrite,
		TrayMetric.DiskTemp,
		TrayMetric.BatteryPercent,
		TrayMetric.BatteryPower,
		TrayMetric.BatteryTime,
		TrayMetric.FanRpm,
		TrayMetric.Clock
	};

	private static readonly string[] VirtualNic = new string[14]
	{
		"virtual", "hyper-v", "vmware", "virtualbox", "loopback", "pseudo", "wan miniport", "tap-windows", "wintun", "npcap",
		"teredo", "isatap", "filter-0", "scheduler-0"
	};

	private static bool Units => AppSettings.TrayShowUnits;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string U(string unit)
	{
		if (!Units)
		{
			return "";
		}
		return unit;
	}

	public static string Arrow(string a)
	{
		if (!Units || TrayIconRenderer.IconPx < 24)
		{
			return "";
		}
		return a;
	}

	public void InvalidateBattery()
	{
		lock (_gate)
		{
			_batTick = -1L;
		}
	}

	public void Dispose()
	{
		try
		{
			_diskRead?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		try
		{
			_diskWrite?.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Silent("SystemTrayService.Catch", ex2);
		}
	}

	public static string Label(TrayMetric m)
	{
		return m switch
		{
			TrayMetric.CpuLoad => L("CPU - Tải (%)", "CPU - Load (%)"), 
			TrayMetric.CpuTemp => L("CPU - Nhiệt độ (°C)", "CPU - Temperature (°C)"), 
			TrayMetric.DiskTemp => L("Ổ cứng - Nhiệt độ (°C)", "Drive - Temperature (°C)"), 
			TrayMetric.CpuClock => L("CPU - Xung nhịp (GHz)", "CPU - Clock (GHz)"), 
			TrayMetric.CpuPower => L("CPU - Công suất (W)", "CPU - Power (W)"), 
			TrayMetric.RamUsage => L("RAM - Đang dùng (%)", "RAM - Usage (%)"), 
			TrayMetric.RamUsedGb => L("RAM - Đang dùng (GB)", "RAM - Used (GB)"), 
			TrayMetric.RamFree => L("RAM - Còn trống (GB)", "RAM - Free (GB)"), 
			TrayMetric.GpuLoad => L("GPU - Tải (%)", "GPU - Load (%)"), 
			TrayMetric.GpuTemp => L("GPU - Nhiệt độ (°C)", "GPU - Temperature (°C)"), 
			TrayMetric.NpuLoad => L("NPU (AI) - Tải (%)", "NPU (AI) - Load (%)"), 
			TrayMetric.BatteryPercent => L("Pin - Mức pin (%)", "Battery - Level (%)"), 
			TrayMetric.BatteryPower => L("Pin - Công suất (W)", "Battery - Power (W)"), 
			TrayMetric.BatteryTime => L("Pin - Thời gian còn lại", "Battery - Time left"), 
			TrayMetric.NetDown => L("Mạng - Tốc độ Download ↓", "Network - Download speed ↓"), 
			TrayMetric.NetUp => L("Mạng - Tốc độ Upload ↑", "Network - Upload speed ↑"), 
			TrayMetric.NetTotal => L("Mạng - Tổng Download + Upload ⇅", "Network - Total down + up ⇅"), 
			TrayMetric.DiskRead => L("Ổ đĩa - Tốc độ đọc", "Disk - Read speed"), 
			TrayMetric.DiskWrite => L("Ổ đĩa - Tốc độ ghi", "Disk - Write speed"), 
			TrayMetric.FanRpm => L("Quạt - Tốc độ (RPM)", "Fan - Speed (RPM)"), 
			TrayMetric.Clock => L("Đồng hồ (giờ:phút)", "Clock (hh:mm)"), 
			_ => L("Không hiển thị", "None"), 
		};
	}

	public static string Describe(TrayIconSlot s)
	{
		if (s == null)
		{
			return "";
		}
		if (s.Kind == TrayIconKind.Battery)
		{
			return L("% Pin", "Battery %");
		}
		if (s.HasMetric2 && s.Metric2 != TrayMetric.None)
		{
			return Label(s.Metric1) + "  /  " + Label(s.Metric2);
		}
		return Label(s.Metric1);
	}

	public static string KindLabel(TrayIconKind k)
	{
		return k switch
		{
			TrayIconKind.Tile => L("Ô màu + số to", "Color tile (big)"), 
			TrayIconKind.Bar => L("Số + thanh mức", "Number + level bar"), 
			TrayIconKind.Graph => L("Biểu đồ (như Task Manager)", "Live graph (Task Manager style)"), 
			TrayIconKind.Gauge => L("Vòng tròn", "Ring gauge"), 
			TrayIconKind.Alternate => L("Luân phiên 2 số to", "Alternate 2 big values"), 
			TrayIconKind.Text1 => L("Chữ 1 dòng", "Text, 1 line"), 
			TrayIconKind.Text2 => L("Chữ 2 dòng (nhỏ)", "Text, 2 lines (small)"), 
			TrayIconKind.Custom => L("Ảnh của bạn", "Your own image"), 
			_ => L("Pin (màu + số)", "Battery (color + number)"), 
		};
	}

	public static string PresetLabel(TrayPreset p)
	{
		return p switch
		{
			TrayPreset.Network => L("Mạng thời gian thực: + biểu đồ ↓ Download / ↑ Upload", "Live network: + ↓ download / ↑ upload graphs"), 
			TrayPreset.Performance => L("Hiệu năng: + CPU %, RAM %, nhiệt độ GPU", "Performance: + CPU %, RAM %, GPU temperature"), 
			TrayPreset.Compact => L("Gọn: + 2 icon luân phiên (mạng ↓↑, CPU / RAM)", "Compact: + 2 alternating icons (net ↓↑, CPU / RAM)"), 
			TrayPreset.Gauges => L("Vòng tròn: kiểu đồng hồ đo", "Gauges: ring meters"), 
			TrayPreset.Full => L("Đầy đủ: 6 icon", "Everything: 6 icons"), 
			_ => L("Mặc định: nhiệt độ ổ cứng + % pin", "Default: drive temperature + battery %"), 
		};
	}

	public static TrayMetric DefaultPartner(TrayMetric m)
	{
		return m switch
		{
			TrayMetric.NetDown => TrayMetric.NetUp, 
			TrayMetric.NetUp => TrayMetric.NetDown, 
			TrayMetric.DiskRead => TrayMetric.DiskWrite, 
			TrayMetric.DiskWrite => TrayMetric.DiskRead, 
			TrayMetric.CpuLoad => TrayMetric.RamUsage, 
			TrayMetric.GpuLoad => TrayMetric.GpuTemp, 
			TrayMetric.GpuTemp => TrayMetric.GpuLoad, 
			TrayMetric.CpuTemp => TrayMetric.CpuLoad, 
			_ => TrayMetric.CpuLoad, 
		};
	}

	internal static bool NeedsSensors(TrayMetric m)
	{
		if (m != TrayMetric.CpuTemp && m != TrayMetric.DiskTemp && m != TrayMetric.CpuPower && m != TrayMetric.FanRpm && m != TrayMetric.GpuTemp)
		{
			return m == TrayMetric.GpuLoad;
		}
		return true;
	}

	public TrayMetricValue Read(TrayMetric m)
	{
		if (NeedsSensors(m))
		{
			App.Sensors.Start();
		}
		TrayMetricValue trayMetricValue = ReadCore(m) ?? TrayMetricValue.Missing(m);
		trayMetricValue.Metric = m;
		return trayMetricValue;
	}

	private TrayMetricValue ReadCore(TrayMetric m)
	{
		try
		{
			switch (m)
			{
			case TrayMetric.CpuLoad:
			{
				SystemMetricsSnapshot snapshot2 = SystemMetricService.GetSnapshot();
				double num13;
				if (snapshot2.CpuReady)
				{
					num13 = snapshot2.CpuLoadPercent;
				}
				else
				{
					num13 = (App.Sensors.EngineReady ? App.Sensors.CpuLoad : double.NaN);
				}
				if (double.IsNaN(num13) || num13 < 0.0)
				{
					return TrayMetricValue.Missing(m);
				}
				return Pct(m, num13, 60.0, 85.0);
			}
			case TrayMetric.DiskTemp:
			{
				double num5 = double.NaN;
				string text2 = "";
				SensorReading[] array = App.Sensors.Latest ?? new SensorReading[0];
				foreach (SensorReading sensorReading in array)
				{
					if (sensorReading != null && sensorReading.Kind == SensorKind.Temperature && string.Equals(sensorReading.HardwareType, "Storage", StringComparison.OrdinalIgnoreCase))
					{
						string text3 = sensorReading.Name ?? "";
						if (text3.IndexOf("Limit", StringComparison.OrdinalIgnoreCase) < 0 && text3.IndexOf("Warning", StringComparison.OrdinalIgnoreCase) < 0 && text3.IndexOf("Critical", StringComparison.OrdinalIgnoreCase) < 0 && !(sensorReading.Value <= 0.0) && !(sensorReading.Value >= 120.0) && (double.IsNaN(num5) || sensorReading.Value > num5))
						{
							num5 = sensorReading.Value;
							text2 = sensorReading.Hardware ?? "";
						}
					}
				}
				if (double.IsNaN(num5))
				{
					return TrayMetricValue.Missing(m);
				}
				TrayMetricValue trayMetricValue4 = Temp(m, num5, 55.0, 70.0);
				if (text2.Length > 0)
				{
					trayMetricValue4.Tip = trayMetricValue4.Tip + "  (" + text2 + ")";
				}
				return trayMetricValue4;
			}
			case TrayMetric.CpuTemp:
			{
				CpuTempResult temperature = CpuThermal.GetTemperature();
				if (temperature == null || !temperature.Available || double.IsNaN(temperature.Celsius))
				{
					return TrayMetricValue.Missing(m);
				}
				int num4 = Math.Max(50, AppSettings.CpuTempRed);
				TrayMetricValue trayMetricValue3 = Temp(m, temperature.Celsius, num4, num4);
				if (temperature.Tier >= 3 && !string.IsNullOrEmpty(temperature.Source))
				{
					trayMetricValue3.Tip = trayMetricValue3.Tip + "  (" + temperature.Source + ")";
				}
				return trayMetricValue3;
			}
			case TrayMetric.CpuClock:
			{
				SystemMetricsSnapshot snapshot = SystemMetricService.GetSnapshot();
				if (!snapshot.CpuReady || snapshot.CpuClockGhz <= 0.0)
				{
					return TrayMetricValue.Missing(m);
				}
				double cpuClockGhz = snapshot.CpuClockGhz;
				return new TrayMetricValue
				{
					Short = cpuClockGhz.ToString((cpuClockGhz >= 10.0) ? "0" : "0.0", Inv) + U("G"),
					Tip = Label(m) + ": " + cpuClockGhz.ToString("0.00", Inv) + " GHz",
					Level = -1,
					Raw = cpuClockGhz
				};
			}
			case TrayMetric.CpuPower:
			{
				if (!CpuThermal.TryGetCpuPackagePower(App.Sensors.Latest ?? new SensorReading[0], out var watts) || watts <= 0.0)
				{
					return TrayMetricValue.Missing(m);
				}
				return new TrayMetricValue
				{
					Short = watts.ToString((watts >= 10.0) ? "0" : "0.0", Inv) + U("W"),
					Tip = Label(m) + ": " + watts.ToString("0.0", Inv) + " W",
					Level = ((watts >= 60.0) ? 2 : ((watts >= 35.0) ? 1 : 0)),
					Raw = watts
				};
			}
			case TrayMetric.RamUsage:
			case TrayMetric.RamFree:
			case TrayMetric.RamUsedGb:
			{
				Native.MEMORYSTATUSEX m2 = new Native.MEMORYSTATUSEX
				{
					dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>()
				};
				if (!Native.GlobalMemoryStatusEx(ref m2) || m2.ullTotalPhys == 0L)
				{
					return TrayMetricValue.Missing(m);
				}
				if (m == TrayMetric.RamUsage)
				{
					return Pct(m, m2.dwMemoryLoad, 70.0, 90.0);
				}
				double num7 = (double)m2.ullTotalPhys / 1073741824.0;
				double num8 = (double)m2.ullAvailPhys / 1073741824.0;
				double num9 = num7 - num8;
				double num10 = ((m == TrayMetric.RamFree) ? num8 : num9);
				TrayMetricValue trayMetricValue = new TrayMetricValue();
				trayMetricValue.Short = num10.ToString((num10 >= 10.0) ? "0" : "0.0", Inv) + U("G");
				trayMetricValue.Tip = Label(m) + ": " + num10.ToString("0.0", Inv) + " / " + num7.ToString("0.0", Inv) + " GB";
				ref int level = ref trayMetricValue.Level;
				int num11;
				if (m != TrayMetric.RamFree)
				{
					num11 = ((m2.dwMemoryLoad >= 90) ? 2 : ((m2.dwMemoryLoad >= 70) ? 1 : 0));
				}
				else
				{
					num11 = ((num8 < 1.0) ? 2 : ((num8 < 2.0) ? 1 : 0));
				}
				level = num11;
				trayMetricValue.Raw = num10;
				return trayMetricValue;
			}
			case TrayMetric.NpuLoad:
			{
				double? num14 = AiHardware.NpuLoad(AiHardware.PrimaryNpuLuid());
				if (!num14.HasValue)
				{
					return TrayMetricValue.Missing(m);
				}
				return Pct(m, num14.Value, 60.0, 85.0);
			}
			case TrayMetric.GpuLoad:
			{
				SystemMetricsSnapshot snapshot3 = SystemMetricService.GetSnapshot();
				if (!snapshot3.GpuReady || snapshot3.Gpus == null || snapshot3.Gpus.Length == 0)
				{
					return TrayMetricValue.Missing(m);
				}
				return Pct(m, SystemMetricService.GetGpuUtilization(), 60.0, 85.0);
			}
			case TrayMetric.BatteryPercent:
			{
				BatterySnapshot batterySnapshot2 = BatterySnap();
				if (batterySnapshot2 == null || !batterySnapshot2.HasBattery || batterySnapshot2.Percent < 0)
				{
					return new TrayMetricValue
					{
						Short = "AC",
						Tip = Label(m) + ": " + LanguageManager.T("tray.nobat"),
						Level = -1
					};
				}
				int num3 = Math.Max(0, Math.Min(100, batterySnapshot2.Percent));
				TrayMetricValue trayMetricValue = new TrayMetricValue();
				trayMetricValue.Short = ((num3 >= 100) ? "100" : (num3.ToString(Inv) + U("%")));
				trayMetricValue.Tip = Label(m) + ": " + num3.ToString(Inv) + " %" + (batterySnapshot2.Charging ? (" (" + LanguageManager.T("tray.st.charging") + ")") : "");
				trayMetricValue.Level = ((num3 < 15) ? 2 : ((num3 < 30) ? 1 : 0));
				trayMetricValue.Raw = num3;
				TrayMetricValue trayMetricValue2 = trayMetricValue;
				if (batterySnapshot2.Charging && trayMetricValue2.Level > 0)
				{
					trayMetricValue2.Level = 0;
				}
				return trayMetricValue2;
			}
			case TrayMetric.BatteryPower:
			{
				BatterySnapshot batterySnapshot = BatterySnap();
				if (batterySnapshot == null || !batterySnapshot.HasBattery)
				{
					return new TrayMetricValue
					{
						Short = "AC",
						Tip = Label(m) + ": " + LanguageManager.T("tray.nobat"),
						Level = -1
					};
				}
				if (!batterySnapshot.RateKnown)
				{
					return TrayMetricValue.Missing(m);
				}
				double num2 = (double)batterySnapshot.RateMW / 1000.0;
				string text;
				if (batterySnapshot.Charging)
				{
					text = LanguageManager.T("tray.st.charging");
				}
				else
				{
					text = (batterySnapshot.Discharging ? LanguageManager.T("tray.st.discharging") : "");
				}
				TrayMetricValue trayMetricValue = new TrayMetricValue();
				trayMetricValue.Short = num2.ToString((num2 >= 10.0 || num2 == 0.0) ? "0" : "0.0", Inv) + U("W");
				trayMetricValue.Tip = Label(m) + ": " + num2.ToString("0.0", Inv) + " W" + ((text.Length > 0) ? (" (" + text + ")") : "");
				trayMetricValue.Level = (batterySnapshot.Discharging ? ((num2 >= 45.0) ? 2 : ((num2 >= 25.0) ? 1 : 0)) : 0);
				trayMetricValue.Raw = num2;
				return trayMetricValue;
			}
			case TrayMetric.BatteryTime:
			{
				BatterySnapshot batterySnapshot3 = BatterySnap();
				if (batterySnapshot3 == null || !batterySnapshot3.HasBattery)
				{
					return new TrayMetricValue
					{
						Short = "AC",
						Tip = Label(m) + ": " + LanguageManager.T("tray.nobat"),
						Level = -1
					};
				}
				if (batterySnapshot3.Charging || batterySnapshot3.OnAc)
				{
					return new TrayMetricValue
					{
						Short = "AC",
						Tip = Label(m) + ": " + (batterySnapshot3.Charging ? LanguageManager.T("tray.st.charging") : LanguageManager.T("tray.st.ac")),
						Level = -1
					};
				}
				if (batterySnapshot3.LifeSeconds <= 0)
				{
					return TrayMetricValue.Missing(m);
				}
				TimeSpan timeSpan = TimeSpan.FromSeconds(batterySnapshot3.LifeSeconds);
				int num12 = (int)timeSpan.TotalHours;
				TrayMetricValue trayMetricValue = new TrayMetricValue();
				trayMetricValue.Short = num12.ToString(Inv) + ":" + timeSpan.Minutes.ToString("00", Inv);
				trayMetricValue.Tip = Label(m) + ": " + num12.ToString(Inv) + L(" giờ ", " h ") + timeSpan.Minutes.ToString(Inv) + L(" phút", " min");
				trayMetricValue.Level = ((timeSpan.TotalMinutes < 15.0) ? 2 : ((timeSpan.TotalMinutes < 45.0) ? 1 : 0));
				trayMetricValue.Raw = timeSpan.TotalMinutes;
				return trayMetricValue;
			}
			case TrayMetric.NetDown:
			case TrayMetric.NetUp:
			case TrayMetric.NetTotal:
			{
				if (!SampleNet(out var rxPerSec, out var txPerSec))
				{
					return TrayMetricValue.Missing(m);
				}
				double bytesPerSec = m switch
				{
					TrayMetric.NetUp => txPerSec, 
					TrayMetric.NetDown => rxPerSec, 
					_ => rxPerSec + txPerSec, 
				};
				string a = m switch
				{
					TrayMetric.NetUp => "↑", 
					TrayMetric.NetDown => "↓", 
					_ => "⇅", 
				};
				return new TrayMetricValue
				{
					Short = SpeedShort(bytesPerSec),
					Prefix = Arrow(a),
					Tip = Label(m) + ": " + SpeedLong(bytesPerSec),
					Level = -1,
					Metric = m,
					Raw = SpeedValue(bytesPerSec)
				};
			}
			case TrayMetric.DiskRead:
			case TrayMetric.DiskWrite:
			{
				if (!SampleDisk(m == TrayMetric.DiskRead, out var bytesPerSec2))
				{
					return TrayMetricValue.Missing(m);
				}
				return new TrayMetricValue
				{
					Short = SpeedShort(bytesPerSec2, allowBits: false),
					Prefix = Arrow((m == TrayMetric.DiskRead) ? "R" : "W"),
					Tip = Label(m) + ": " + SpeedLong(bytesPerSec2, allowBits: false),
					Level = -1,
					Metric = m,
					Raw = SpeedValue(bytesPerSec2, allowBits: false)
				};
			}
			case TrayMetric.FanRpm:
			{
				double num = (from x in App.Sensors.Latest ?? new SensorReading[0]
					where x.Kind == SensorKind.Fan && x.Value > 0.0 && x.Value < 20000.0
					select x.Value).DefaultIfEmpty(0.0).Max();
				if (num <= 0.0)
				{
					return TrayMetricValue.Missing(m);
				}
				return new TrayMetricValue
				{
					Short = ((num >= 1000.0) ? ((num / 1000.0).ToString("0.0", Inv) + U("k")) : num.ToString("0", Inv)),
					Tip = Label(m) + ": " + num.ToString("N0", Inv) + " RPM",
					Level = -1,
					Raw = num
				};
			}
			case TrayMetric.Clock:
			{
				DateTime now = DateTime.Now;
				return new TrayMetricValue
				{
					Short = now.ToString("HH:mm", Inv),
					Tip = now.ToString("HH:mm  ·  dd/MM/yyyy", Inv),
					Level = -1
				};
			}
			default:
				return TrayMetricValue.Missing(m);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TrayMetricReader.Read", ex);
			return TrayMetricValue.Missing(m);
		}
	}

	public static TrayMetricValue ReadGpuTemp()
	{
		try
		{
			App.Sensors.Start();
			GpuTileResult gpuTileTemperature = App.Sensors.GetGpuTileTemperature();
			if (gpuTileTemperature == null)
			{
				return TrayMetricValue.Missing(TrayMetric.GpuTemp);
			}
			if (gpuTileTemperature.Asleep)
			{
				return new TrayMetricValue
				{
					Short = "zz",
					Tip = Label(TrayMetric.GpuTemp) + ": " + LanguageManager.T("tray.gpu.sleep"),
					Level = -1,
					Metric = TrayMetric.GpuTemp
				};
			}
			if (!gpuTileTemperature.Available || double.IsNaN(gpuTileTemperature.Celsius) || gpuTileTemperature.Celsius <= 0.0)
			{
				return TrayMetricValue.Missing(TrayMetric.GpuTemp);
			}
			TrayMetricValue trayMetricValue = Temp(TrayMetric.GpuTemp, gpuTileTemperature.Celsius, 75.0, 87.0);
			trayMetricValue.Metric = TrayMetric.GpuTemp;
			return trayMetricValue;
		}
		catch (Exception ex)
		{
			Diag.Silent("TrayMetricReader.GpuTemp", ex);
			return TrayMetricValue.Missing(TrayMetric.GpuTemp);
		}
	}

	public BatterySnapshot BatterySnap()
	{
		lock (_gate)
		{
			long tickCount = Environment.TickCount64;
			if (_batTick >= 0 && tickCount - _batTick < 2000)
			{
				return _bat;
			}
			_bat = BatteryService.Read();
			_batTick = tickCount;
			return _bat;
		}
	}

	private bool SampleNet(out double rxPerSec, out double txPerSec)
	{
		lock (_gate)
		{
			long tickCount = Environment.TickCount64;
			if (_netRateTick >= 0 && tickCount - _netRateTick < 250)
			{
				rxPerSec = _rxRate;
				txPerSec = _txRate;
				return true;
			}
			long num = 0L;
			long num2 = 0L;
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				try
				{
					if (networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
					{
						string d = (networkInterface.Description + " " + networkInterface.Name).ToLowerInvariant();
						if (!VirtualNic.Any((string v) => d.Contains(v)))
						{
							IPInterfaceStatistics iPStatistics = networkInterface.GetIPStatistics();
							num += iPStatistics.BytesReceived;
							num2 += iPStatistics.BytesSent;
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemTrayService.Catch", ex);
				}
			}
			bool flag = _netRx >= 0;
			double num3 = (double)(tickCount - _netTick) / 1000.0;
			if (flag && num3 > 0.2)
			{
				_rxRate = Math.Max(0.0, (double)(num - _netRx) / num3);
				_txRate = Math.Max(0.0, (double)(num2 - _netTx) / num3);
			}
			_netRx = num;
			_netTx = num2;
			_netTick = tickCount;
			_netRateTick = tickCount;
			rxPerSec = _rxRate;
			txPerSec = _txRate;
			return flag;
		}
	}

	private bool SampleDisk(bool read, out double bytesPerSec)
	{
		bytesPerSec = 0.0;
		lock (_gate)
		{
			if (_diskFailed)
			{
				return false;
			}
			try
			{
				if (_diskRead == null)
				{
					_diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total", readOnly: true);
					_diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total", readOnly: true);
					_diskRead.NextValue();
					_diskWrite.NextValue();
					return false;
				}
				bytesPerSec = Math.Max(0f, (read ? _diskRead : _diskWrite).NextValue());
				return true;
			}
			catch (Exception ex)
			{
				_diskFailed = true;
				Diag.Silent("TrayMetricReader.Disk", ex);
				return false;
			}
		}
	}

	public static double SpeedValue(double bytesPerSec, bool allowBits = true)
	{
		if (!allowBits || !AppSettings.TraySpeedBits)
		{
			return bytesPerSec / 1048576.0;
		}
		return bytesPerSec * 8.0 / 1000000.0;
	}

	private static string SpeedShort(double bytesPerSec, bool allowBits = true)
	{
		double num = SpeedValue(bytesPerSec, allowBits);
		if (num >= 999.5)
		{
			double num2 = num / ((allowBits && AppSettings.TraySpeedBits) ? 1000.0 : 1024.0);
			return num2.ToString((num2 < 9.95) ? "0.0" : "0", Inv) + "G";
		}
		if (num >= 9.95)
		{
			return num.ToString("0", Inv);
		}
		if (num >= 0.05)
		{
			return num.ToString("0.0", Inv);
		}
		return "0";
	}

	private static string SpeedLong(double bytesPerSec, bool allowBits = true)
	{
		if (allowBits && AppSettings.TraySpeedBits)
		{
			double num = bytesPerSec * 8.0 / 1000000.0;
			if (num >= 1000.0)
			{
				return (num / 1000.0).ToString("0.00", Inv) + " Gbps";
			}
			return num.ToString((num < 10.0) ? "0.00" : "0.0", Inv) + " Mbps";
		}
		string[] array = new string[4] { "B/s", "KB/s", "MB/s", "GB/s" };
		double num2 = bytesPerSec;
		int num3 = 0;
		while (num2 >= 1024.0 && num3 < array.Length - 1)
		{
			num2 /= 1024.0;
			num3++;
		}
		return num2.ToString((num3 == 0) ? "0" : "0.0", Inv) + " " + array[num3];
	}

	private static TrayMetricValue Pct(TrayMetric m, double v, double warn, double crit)
	{
		v = Math.Max(0.0, Math.Min(100.0, v));
		int num = (int)Math.Round(v);
		return new TrayMetricValue
		{
			Short = ((num >= 100) ? "100" : (num.ToString(Inv) + U("%"))),
			Tip = Label(m) + ": " + num.ToString(Inv) + " %",
			Level = ((v >= crit) ? 2 : ((v >= warn) ? 1 : 0)),
			Raw = v
		};
	}

	private static TrayMetricValue Temp(TrayMetric m, double c, double warn, double crit)
	{
		int num = (int)Math.Round(c);
		return new TrayMetricValue
		{
			Short = ((num >= 100) ? num.ToString(Inv) : (num.ToString(Inv) + U("°"))),
			Tip = Label(m) + ": " + num.ToString(Inv) + " °C",
			Level = ((c >= crit) ? 2 : ((c >= warn) ? 1 : 0)),
			Raw = c
		};
	}
}
