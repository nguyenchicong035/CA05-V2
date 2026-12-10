using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class GpuBurnInCore
{
	public enum GpuVendor
	{
		Unknown,
		Nvidia,
		Amd,
		Intel
	}

	public enum GpuTier
	{
		Unknown,
		Integrated,
		EntryDiscrete,
		MidDiscrete,
		HighDiscrete
	}

	public sealed class GpuInfo
	{
		public string Name = "";

		public GpuVendor Vendor;

		public bool IsDiscrete;

		public GpuTier Tier;

		public long VramBytes = -1L;

		public string DriverVersion = "";

		public string PnpDeviceId = "";

		public long AdapterLuid;

		public string VramSource = "";

		public string KindText
		{
			get
			{
				if (!IsDiscrete)
				{
					return L("tích hợp", "integrated");
				}
				return L("rời", "discrete");
			}
		}

		public string VramText
		{
			get
			{
				if (VramBytes <= 0 || VramBytes >= 2199023255552L)
				{
					return "không đọc được";
				}
				return ((double)VramBytes / 1073741824.0).ToString("0.0") + " GB";
			}
		}
	}

	public sealed class LoadScale
	{
		public int TorusU;

		public int TorusV;

		public int FurCount;

		public bool UseBlur;

		public int RenderWidth = 1920;

		public int RenderHeight = 1080;

		public int Passes = 3;

		public int Iterations = 64;
	}

	public sealed class FpsStats
	{
		private TimeSpan _first;

		private TimeSpan _last;

		private TimeSpan _secondStart;

		private int _framesInSecond;

		private double _fpsSum;

		private int _counted;

		private int[] _hist;

		private const double HistStepMs = 0.01;

		private const int HistMaxMs = 1000;

		public int FrameCount { get; private set; }

		public TimeSpan Elapsed { get; private set; }

		public double AvgFps { get; private set; } = double.NaN;

		public double MinFps { get; private set; } = double.NaN;

		public double MaxFps { get; private set; } = double.NaN;

		public int SampleCount { get; private set; }

		public double WarmupSeconds { get; set; }

		public long FrameTimeCount { get; private set; }

		public double OnePercentLowFps
		{
			get
			{
				if (_hist == null || FrameTimeCount <= 0)
				{
					return double.NaN;
				}
				long num = Math.Max(1L, (long)Math.Ceiling((double)FrameTimeCount / 100.0));
				long num2 = 0L;
				double num3 = 0.0;
				int num4 = _hist.Length - 1;
				while (num4 >= 0 && num2 < num)
				{
					int num5 = _hist[num4];
					if (num5 != 0)
					{
						long num6 = Math.Min(num5, num - num2);
						num3 += (double)num6 * ((double)num4 * 0.01);
						num2 += num6;
					}
					num4--;
				}
				double num7 = ((num2 > 0) ? (num3 / (double)num2) : 0.0);
				if (!(num7 > 0.0))
				{
					return double.NaN;
				}
				return 1000.0 / num7;
			}
		}

		public void AddFrame(TimeSpan t, double frameMs)
		{
			AddFrame(t);
			if (frameMs > 0.0 && !double.IsNaN(frameMs) && !double.IsInfinity(frameMs) && (t - _first).TotalSeconds >= WarmupSeconds)
			{
				if (_hist == null)
				{
					_hist = new int[100001];
				}
				int num = (int)Math.Round(frameMs / 0.01);
				if (num < 0)
				{
					num = 0;
				}
				if (num >= _hist.Length)
				{
					num = _hist.Length - 1;
				}
				_hist[num]++;
				FrameTimeCount++;
			}
		}

		public void AddFrame(TimeSpan t)
		{
			if (FrameCount == 0)
			{
				_first = t;
				_secondStart = t;
			}
			_last = t;
			FrameCount++;
			_framesInSecond++;
			if ((t - _secondStart).TotalSeconds >= 1.0)
			{
				double num = (double)_framesInSecond / (t - _secondStart).TotalSeconds;
				SampleCount++;
				if (SampleCount > 1 && (_secondStart - _first).TotalSeconds >= WarmupSeconds - 1E-09)
				{
					if (_counted == 0)
					{
						MinFps = num;
						MaxFps = num;
					}
					else
					{
						if (num < MinFps)
						{
							MinFps = num;
						}
						if (num > MaxFps)
						{
							MaxFps = num;
						}
					}
					_fpsSum += num;
					_counted++;
					AvgFps = _fpsSum / (double)_counted;
				}
				_framesInSecond = 0;
				_secondStart = t;
			}
			Elapsed = _last - _first;
		}
	}

	[Flags]
	public enum ThrottleReason : ulong
	{
		None = 0uL,
		GpuIdle = 1uL,
		AppClocksSetting = 2uL,
		SwPowerCap = 4uL,
		HwSlowdown = 8uL,
		SyncBoost = 0x10uL,
		SwThermalSlowdown = 0x20uL,
		HwThermalSlowdown = 0x40uL,
		HwPowerBrakeSlowdown = 0x80uL
	}

	public struct BurnSample(double t, double tempC, double coreMhz, ulong? throttle)
	{
		public double T = t;

		public double TempC = tempC;

		public double CoreMhz = coreMhz;

		public ulong? Throttle = throttle;
	}

	public enum VerdictKind
	{
		Pass,
		Review,
		Fail
	}

	public sealed class VerdictInput
	{
		public IReadOnlyList<BurnSample> Samples = Array.Empty<BurnSample>();

		public bool Tdr;

		public bool LoadError;

		public double TempThresholdC = 90.0;

		public double RanSeconds;

		public double AvgLoadPercent = double.NaN;

		public bool NvmlCapable = true;
	}

	public sealed class Verdict
	{
		public VerdictKind Kind;

		public List<string> Reasons = new List<string>();

		public List<string> Method = new List<string>();

		public string Title
		{
			get
			{
				if (Kind != VerdictKind.Pass)
				{
					if (Kind != VerdictKind.Review)
					{
						return L("KHÔNG ĐẠT", "FAIL");
					}
					return L("CẦN XEM", "NEEDS REVIEW");
				}
				return L("ĐẠT", "PASS");
			}
		}
	}

	public const string HangReassurance = "\n\nLưu ý quan trọng: việc bài test phải dừng ở mức ÉP CỰC ĐẠI này KHÔNG có nghĩa là card màn hình bị lỗi. Đây là mức tải nặng nhất, chỉ dành cho kỹ thuật kiểm tra — người dùng thông thường không cần chạy. Nguyên nhân thường gặp nhất là do phần mềm CA05 hoặc driver chưa tương thích hoàn toàn, chứ không phải do card. Phần mềm không khẳng định card hỏng; muốn biết chắc, vui lòng hỏi thêm kỹ thuật viên của cửa hàng bán máy.";

	public const double MinAvgLoadForVerdict = 50.0;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly ThrottleReason[] ThrottleOrder = new ThrottleReason[8]
	{
		ThrottleReason.HwThermalSlowdown,
		ThrottleReason.SwThermalSlowdown,
		ThrottleReason.HwPowerBrakeSlowdown,
		ThrottleReason.HwSlowdown,
		ThrottleReason.SwPowerCap,
		ThrottleReason.SyncBoost,
		ThrottleReason.AppClocksSetting,
		ThrottleReason.GpuIdle
	};

	public const double MinSecondsForThermalVerdict = 120.0;

	public const double VerdictWindowSeconds = 60.0;

	public const double ThermalWindowSeconds = 120.0;

	public const double StableTempDeltaC = 2.0;

	public const double StableSlopeCPerMin = 0.5;

	public const double MinClockRatio = 0.85;

	public static bool GpuWasLoaded(double avgLoadPercent)
	{
		if (!double.IsNaN(avgLoadPercent))
		{
			return avgLoadPercent >= 50.0;
		}
		return false;
	}

	public static GpuVendor ParsePciVendor(string pnpDeviceId)
	{
		if (string.IsNullOrWhiteSpace(pnpDeviceId))
		{
			return GpuVendor.Unknown;
		}
		string text = pnpDeviceId.ToUpperInvariant();
		if (text.Contains("VEN_10DE"))
		{
			return GpuVendor.Nvidia;
		}
		if (text.Contains("VEN_1002"))
		{
			return GpuVendor.Amd;
		}
		if (text.Contains("VEN_8086"))
		{
			return GpuVendor.Intel;
		}
		return GpuVendor.Unknown;
	}

	public static string NvmlPciBusIdFromLocation(string location)
	{
		if (string.IsNullOrWhiteSpace(location))
		{
			return null;
		}
		Match match = Regex.Match(location, "\\((\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\)\\s*$");
		string value;
		string value2;
		string value3;
		if (match.Success)
		{
			value = match.Groups[1].Value;
			value2 = match.Groups[2].Value;
			value3 = match.Groups[3].Value;
		}
		else
		{
			if (location.StartsWith("@"))
			{
				return null;
			}
			MatchCollection matchCollection = Regex.Matches(location, "\\d+");
			if (matchCollection.Count < 3)
			{
				return null;
			}
			value = matchCollection[0].Value;
			value2 = matchCollection[1].Value;
			value3 = matchCollection[2].Value;
		}
		if (!uint.TryParse(value, out var result) || !uint.TryParse(value2, out var result2) || !uint.TryParse(value3, out var result3))
		{
			return null;
		}
		if (result > 255 || result2 > 31 || result3 > 7)
		{
			return null;
		}
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<object> buffer = default;
		buffer[0] = 0u;
		buffer[1] = result;
		buffer[2] = result2;
		buffer[3] = result3;
		return string.Format((IFormatProvider?)invariantCulture, "{0:X8}:{1:X2}:{2:X2}.{3}", (ReadOnlySpan<object?>)buffer);
	}

	public static bool IsVirtualPnp(string pnpDeviceId)
	{
		if (string.IsNullOrWhiteSpace(pnpDeviceId))
		{
			return false;
		}
		string text = pnpDeviceId.ToUpperInvariant();
		int num = text.IndexOf("VEN_", StringComparison.Ordinal);
		if (num < 0 || num + 8 > text.Length)
		{
			return false;
		}
		if (uint.TryParse(text.Substring(num + 4, 4), NumberStyles.HexNumber, null, out var result))
		{
			return GpuStress.IsVirtualGpuVendor(result);
		}
		return false;
	}

	private static GpuVendor VendorFromName(string name)
	{
		string text = (name ?? "").ToLowerInvariant();
		if (text.Contains("nvidia") || text.Contains("geforce") || text.Contains("quadro") || text.Contains("tesla"))
		{
			return GpuVendor.Nvidia;
		}
		if (text.Contains("amd") || text.Contains("radeon"))
		{
			return GpuVendor.Amd;
		}
		if (text.Contains("intel"))
		{
			return GpuVendor.Intel;
		}
		return GpuVendor.Unknown;
	}

	public static GpuInfo ClassifyGpu(string name, GpuVendor vendor, long vramBytes, string driverVersion, string pnpDeviceId, bool? discreteHint = null)
	{
		GpuInfo gpuInfo = new GpuInfo
		{
			Name = (name ?? ""),
			Vendor = ((vendor == GpuVendor.Unknown) ? VendorFromName(name) : vendor),
			VramBytes = vramBytes,
			DriverVersion = (driverVersion ?? ""),
			PnpDeviceId = (pnpDeviceId ?? "")
		};
		string text = (name ?? "").ToLowerInvariant();
		bool flag;
		if (gpuInfo.Vendor == GpuVendor.Nvidia)
		{
			flag = true;
		}
		else if (gpuInfo.Vendor == GpuVendor.Intel)
		{
			flag = text.Contains("arc") && Regex.IsMatch(text, "\\b[ab]\\d{2,3}[a-z]?\\b");
		}
		else if (gpuInfo.Vendor == GpuVendor.Amd)
		{
			flag = text.Contains("rx") || text.Contains("vega 56") || text.Contains("vega 64") || (!text.Contains("vega") && text.Contains("radeon") && !text.Contains("graphics"));
			if (text.Contains("radeon graphics"))
			{
				flag = false;
			}
		}
		else
		{
			flag = false;
		}
		if (discreteHint.HasValue && gpuInfo.Vendor != GpuVendor.Nvidia)
		{
			flag = discreteHint.Value;
		}
		if (gpuInfo.Vendor == GpuVendor.Amd && IsAmdApuName(text))
		{
			flag = false;
		}
		else if (gpuInfo.Vendor == GpuVendor.Intel && (!text.Contains("arc") || !Regex.IsMatch(text, "\\b[ab]\\d{2,3}[a-z]?\\b")))
		{
			flag = false;
		}
		gpuInfo.IsDiscrete = flag;
		if (!flag)
		{
			gpuInfo.Tier = ((gpuInfo.Vendor != GpuVendor.Unknown) ? GpuTier.Integrated : GpuTier.Unknown);
		}
		else if (vramBytes > 0 && vramBytes <= 4294967296L)
		{
			gpuInfo.Tier = GpuTier.EntryDiscrete;
		}
		else if (vramBytes > 0 && vramBytes <= 8589934592L)
		{
			gpuInfo.Tier = GpuTier.MidDiscrete;
		}
		else if (vramBytes > 8589934592L)
		{
			gpuInfo.Tier = GpuTier.HighDiscrete;
		}
		else
		{
			gpuInfo.Tier = GpuTier.MidDiscrete;
		}
		return gpuInfo;
	}

	private static bool IsAmdApuName(string lower)
	{
		string text = lower ?? "";
		if (Regex.IsMatch(text, "\\brx\\b|\\brx\\s?\\d"))
		{
			return false;
		}
		if (text.Contains("vega 56") || text.Contains("vega 64"))
		{
			return false;
		}
		if (text.Contains("vega"))
		{
			return true;
		}
		if (text.Contains("graphics"))
		{
			return true;
		}
		return Regex.IsMatch(text, "\\b\\d{3}m\\b");
	}

	public static LoadScale LoadScaleForTier(GpuTier tier)
	{
		return tier switch
		{
			GpuTier.Integrated => new LoadScale
			{
				TorusU = 64,
				TorusV = 32,
				FurCount = 1000,
				UseBlur = false,
				RenderWidth = 1280,
				RenderHeight = 720,
				Passes = 2,
				Iterations = 48
			}, 
			GpuTier.EntryDiscrete => new LoadScale
			{
				TorusU = 96,
				TorusV = 48,
				FurCount = 2000,
				UseBlur = false,
				RenderWidth = 1920,
				RenderHeight = 1080,
				Passes = 3,
				Iterations = 64
			}, 
			GpuTier.MidDiscrete => new LoadScale
			{
				TorusU = 128,
				TorusV = 64,
				FurCount = 3000,
				UseBlur = true,
				RenderWidth = 1920,
				RenderHeight = 1080,
				Passes = 4,
				Iterations = 64
			}, 
			GpuTier.HighDiscrete => new LoadScale
			{
				TorusU = 384,
				TorusV = 192,
				FurCount = 20000,
				UseBlur = true,
				RenderWidth = 7680,
				RenderHeight = 4320,
				Passes = 10,
				Iterations = 200
			}, 
			_ => new LoadScale
			{
				TorusU = 96,
				TorusV = 48,
				FurCount = 2000,
				UseBlur = false,
				RenderWidth = 1920,
				RenderHeight = 1080,
				Passes = 3,
				Iterations = 64
			}, 
		};
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<ThrottleReason> DecodeThrottle(ulong bits)
	{
		List<ThrottleReason> list = new List<ThrottleReason>();
		ThrottleReason[] throttleOrder = ThrottleOrder;
		foreach (ThrottleReason throttleReason in throttleOrder)
		{
			if ((bits & (ulong)throttleReason) != 0L)
			{
				list.Add(throttleReason);
			}
		}
		return list;
	}

	public static string ThrottleName(ThrottleReason r)
	{
		return ThrottleName(r, LanguageManager.IsEnglish);
	}

	public static string ThrottleName(ThrottleReason r, bool en)
	{
		switch (r)
		{
		case ThrottleReason.None:
		case ThrottleReason.GpuIdle:
		case ThrottleReason.AppClocksSetting:
		case ThrottleReason.GpuIdle | ThrottleReason.AppClocksSetting:
		case ThrottleReason.SwPowerCap:
		case ThrottleReason.GpuIdle | ThrottleReason.SwPowerCap:
		case ThrottleReason.AppClocksSetting | ThrottleReason.SwPowerCap:
		case ThrottleReason.GpuIdle | ThrottleReason.AppClocksSetting | ThrottleReason.SwPowerCap:
		case ThrottleReason.HwSlowdown:
		case ThrottleReason.GpuIdle | ThrottleReason.HwSlowdown:
		case ThrottleReason.AppClocksSetting | ThrottleReason.HwSlowdown:
		case ThrottleReason.GpuIdle | ThrottleReason.AppClocksSetting | ThrottleReason.HwSlowdown:
		case ThrottleReason.SwPowerCap | ThrottleReason.HwSlowdown:
		case ThrottleReason.GpuIdle | ThrottleReason.SwPowerCap | ThrottleReason.HwSlowdown:
		case ThrottleReason.AppClocksSetting | ThrottleReason.SwPowerCap | ThrottleReason.HwSlowdown:
		case ThrottleReason.GpuIdle | ThrottleReason.AppClocksSetting | ThrottleReason.SwPowerCap | ThrottleReason.HwSlowdown:
		case ThrottleReason.SyncBoost:
		{
			ThrottleReason num = r - 1;
			if (num <= (ThrottleReason.GpuIdle | ThrottleReason.AppClocksSetting))
			{
				switch ((uint)num)
				{
				case 0u:
					return P("GPU nghỉ (GPU idle)", "GPU idle");
				case 1u:
					return P("đặt xung ứng dụng (application clocks)", "application clocks setting");
				case 3u:
					return P("giới hạn điện (SW power cap)", "SW power cap");
				case 2u:
					goto end_IL_000c;
				}
			}
			switch (r)
			{
			case ThrottleReason.HwSlowdown:
				return P("phần cứng hạ xung (HW slowdown)", "HW slowdown");
			case ThrottleReason.SyncBoost:
				return P("đồng bộ xung (sync boost)", "sync boost");
			}
			break;
		}
		case ThrottleReason.SwThermalSlowdown:
			return P("nóng - driver hạ xung (SW thermal slowdown)", "SW thermal slowdown");
		case ThrottleReason.HwThermalSlowdown:
			return P("quá nhiệt - phần cứng hạ xung (HW thermal slowdown)", "HW thermal slowdown");
		case ThrottleReason.HwPowerBrakeSlowdown:
			{
				return P("nguồn ngoài phanh điện (HW power brake slowdown)", "HW power brake slowdown");
			}
			end_IL_000c:
			break;
		}
		return P("không rõ", "unknown");
		string P(string vi, string e)
		{
			if (!en)
			{
				return vi;
			}
			return e;
		}
	}

	public static string DescribeThrottle(ulong? bits)
	{
		return DescribeThrottle(bits, LanguageManager.IsEnglish);
	}

	public static string DescribeThrottle(ulong? bits, bool en)
	{
		if (!bits.HasValue)
		{
			if (!en)
			{
				return "không đọc được";
			}
			return "not available";
		}
		List<ThrottleReason> list = DecodeThrottle(bits.Value);
		if (list.Count == 0)
		{
			if (!en)
			{
				return "không giảm xung";
			}
			return "no clock reduction";
		}
		List<string> list2 = new List<string>();
		foreach (ThrottleReason item in list)
		{
			list2.Add(ThrottleName(item, en));
		}
		return string.Join(", ", list2);
	}

	public static List<(ThrottleReason Reason, double Percent)> ThrottleShares(IEnumerable<BurnSample> samples)
	{
		int num = 0;
		Dictionary<ThrottleReason, int> dictionary = new Dictionary<ThrottleReason, int>();
		foreach (BurnSample sample in samples)
		{
			if (!sample.Throttle.HasValue)
			{
				continue;
			}
			num++;
			foreach (ThrottleReason item in DecodeThrottle(sample.Throttle.Value))
			{
				dictionary.TryGetValue(item, out var value);
				dictionary[item] = value + 1;
			}
		}
		List<(ThrottleReason, double)> list = new List<(ThrottleReason, double)>();
		if (num == 0)
		{
			return list;
		}
		ThrottleReason[] throttleOrder = ThrottleOrder;
		foreach (ThrottleReason throttleReason in throttleOrder)
		{
			if (dictionary.TryGetValue(throttleReason, out var value2))
			{
				list.Add((throttleReason, 100.0 * (double)value2 / (double)num));
			}
		}
		list.Sort(((ThrottleReason, double) a, (ThrottleReason, double) b) => b.Item2.CompareTo(a.Item2));
		return list;
	}

	public static string ThrottleSummary(IReadOnlyList<BurnSample> samples)
	{
		bool flag = false;
		foreach (BurnSample sample in samples)
		{
			if (sample.Throttle.HasValue)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return L("không đọc được (card không có NVML)", "not available (no NVML on this card)");
		}
		List<(ThrottleReason, double)> list = ThrottleShares(samples);
		if (list.Count == 0)
		{
			return L("không giảm xung", "no clock reduction");
		}
		List<string> list2 = new List<string>();
		foreach (var (r, num) in list)
		{
			list2.Add(L(ThrottleName(r) + " " + num.ToString("0", Inv) + " % thời gian", ThrottleName(r) + " " + num.ToString("0", Inv) + " % of the time"));
		}
		return string.Join(", ", list2);
	}

	public static double TempSlopePerMinute(IList<(double T, double C)> pts)
	{
		int num = pts?.Count ?? 0;
		if (num < 2)
		{
			return double.NaN;
		}
		double num2 = 0.0;
		double num3 = 0.0;
		foreach (var pt in pts)
		{
			num2 += pt.T;
			num3 += pt.C;
		}
		num2 /= (double)num;
		num3 /= (double)num;
		double num4 = 0.0;
		double num5 = 0.0;
		foreach (var pt2 in pts)
		{
			num4 += (pt2.T - num2) * (pt2.C - num3);
			num5 += (pt2.T - num2) * (pt2.T - num2);
		}
		if (!(num5 <= 0.0))
		{
			return num4 / num5 * 60.0;
		}
		return double.NaN;
	}

	private static string F1(double v)
	{
		return v.ToString("0.0", Inv);
	}

	private static string F0(double v)
	{
		return v.ToString("0", Inv);
	}

	public static Verdict Evaluate(VerdictInput inp)
	{
		Verdict v = new Verdict
		{
			Kind = VerdictKind.Pass
		};
		IReadOnlyList<BurnSample> readOnlyList = inp.Samples ?? Array.Empty<BurnSample>();
		v.Method.Add(L("TDR / mất thiết bị: " + (inp.Tdr ? "CÓ" : "không") + " (phải: không)", "TDR / device lost: " + (inp.Tdr ? "YES" : "no") + " (required: no)"));
		if (inp.Tdr)
		{
			Fail(L("GPU / driver mất thiết bị (TDR) dưới tải", "GPU / driver lost the device (TDR) under load"));
		}
		v.Method.Add(L("Lỗi tải 3D: " + (inp.LoadError ? "CÓ" : "không") + " (phải: không)", "3D load error: " + (inp.LoadError ? "YES" : "no") + " (required: no)"));
		if (inp.LoadError)
		{
			Fail(L("tải 3D không chạy được hoặc dừng vì lỗi", "the 3D load could not run or stopped with an error"));
		}
		double num = double.NaN;
		foreach (BurnSample item in readOnlyList)
		{
			if (!double.IsNaN(item.TempC) && (double.IsNaN(num) || item.TempC > num))
			{
				num = item.TempC;
			}
		}
		if (double.IsNaN(num))
		{
			v.Method.Add(L("Nhiệt cao nhất: không đọc được", "Peak temperature: not available"));
			Review(L("không đọc được nhiệt GPU — không kết luận được về nhiệt", "GPU temperature not available — no thermal conclusion"));
		}
		else
		{
			bool flag = num >= inp.TempThresholdC;
			v.Method.Add(L($"Nhiệt cao nhất {F1(num)} °C (phải < ngưỡng tự dừng {F0(inp.TempThresholdC)} °C)", $"Peak temperature {F1(num)} °C (required: < auto-stop limit {F0(inp.TempThresholdC)} °C)"));
			if (flag)
			{
				Fail(L($"nhiệt chạm ngưỡng tự dừng ({F1(num)} °C ≥ {F0(inp.TempThresholdC)} °C)", $"temperature reached the auto-stop limit ({F1(num)} °C ≥ {F0(inp.TempThresholdC)} °C)"));
			}
		}
		double num2 = inp.RanSeconds;
		foreach (BurnSample item2 in readOnlyList)
		{
			if (item2.T > num2)
			{
				num2 = item2.T;
			}
		}
		if (num2 < 120.0)
		{
			v.Method.Add(L($"Ổn định nhiệt: chưa đủ thời gian để kết luận ổn định nhiệt (chạy {F0(num2)} s, cần ≥ {F0(120.0)} s)", $"Thermal stability: not enough time to conclude thermal stability (ran {F0(num2)} s, needs ≥ {F0(120.0)} s)"));
		}
		else
		{
			List<(double, double)> list = new List<(double, double)>();
			double num3 = double.NaN;
			double num4 = double.NaN;
			foreach (BurnSample item3 in readOnlyList)
			{
				if (!(item3.T < num2 - 120.0) && !double.IsNaN(item3.TempC))
				{
					list.Add((item3.T, item3.TempC));
					if (double.IsNaN(num3) || item3.TempC < num3)
					{
						num3 = item3.TempC;
					}
					if (double.IsNaN(num4) || item3.TempC > num4)
					{
						num4 = item3.TempC;
					}
				}
			}
			if (list.Count < 2)
			{
				v.Method.Add(L("Ổn định nhiệt 120 s cuối: không đọc được", "Thermal stability in the last 120 s: not available"));
				if (!double.IsNaN(num))
				{
					Review(L("không đọc được nhiệt trong 120 s cuối", "no temperature readings in the last 120 s"));
				}
			}
			else
			{
				double num5 = num4 - num3;
				double num6 = TempSlopePerMinute(list);
				v.Method.Add(L($"Ổn định nhiệt 120 s cuối: độ dốc {num6.ToString("0.00", Inv)} °C/phút (phải ≤ {0.5.ToString("0.0", Inv)}), biên độ {F1(num5)} °C ({F1(num3)}–{F1(num4)} °C, phải ≤ {F0(2.0)} °C)", $"Thermal stability in the last 120 s: slope {num6.ToString("0.00", Inv)} °C/min (required: ≤ {0.5.ToString("0.0", Inv)}), range {F1(num5)} °C ({F1(num3)}–{F1(num4)} °C, required: ≤ {F0(2.0)} °C)"));
				if (Math.Abs(num6) > 0.5)
				{
					Review(L($"nhiệt chưa ổn định: còn {((num6 > 0.0) ? "tăng" : "giảm")} {Math.Abs(num6).ToString("0.00", Inv)} °C/phút trong 120 s cuối", $"temperature not stable: still {((num6 > 0.0) ? "rising" : "falling")} {Math.Abs(num6).ToString("0.00", Inv)} °C/min in the last 120 s"));
				}
				else if (num5 > 2.0)
				{
					Review(L("nhiệt chưa ổn định: dao động " + F1(num5) + " °C trong 120 s cuối", "temperature not stable: " + F1(num5) + " °C swing in the last 120 s"));
				}
			}
		}
		double num7 = Math.Min(60.0, num2 / 2.0);
		double num8 = double.NaN;
		foreach (BurnSample item4 in readOnlyList)
		{
			if (double.IsNaN(num8) || item4.T < num8)
			{
				num8 = item4.T;
			}
		}
		if (double.IsNaN(num8))
		{
			num8 = 0.0;
		}
		double num9 = 0.0;
		double num10 = 0.0;
		int num11 = 0;
		int num12 = 0;
		int num13 = 0;
		Dictionary<ThrottleReason, int> dictionary = new Dictionary<ThrottleReason, int>();
		foreach (BurnSample item5 in readOnlyList)
		{
			bool flag2 = item5.T <= num8 + num7;
			bool flag3 = item5.T >= num2 - num7;
			if (!double.IsNaN(item5.CoreMhz) && item5.CoreMhz > 0.0)
			{
				if (flag2)
				{
					num9 += item5.CoreMhz;
					num11++;
				}
				if (flag3)
				{
					num10 += item5.CoreMhz;
					num12++;
				}
			}
			if (!flag3 || !item5.Throttle.HasValue)
			{
				continue;
			}
			num13++;
			foreach (ThrottleReason item6 in DecodeThrottle(item5.Throttle.Value))
			{
				dictionary.TryGetValue(item6, out var value);
				dictionary[item6] = value + 1;
			}
		}
		if (num7 < 10.0 || num11 == 0 || num12 == 0)
		{
			v.Method.Add(L("Xung nhân đầu / cuối: không đủ số đo — bỏ qua tiêu chí xung", "Core clock first / last: not enough readings — clock criterion skipped"));
		}
		else
		{
			double num14 = num9 / (double)num11;
			double num15 = num10 / (double)num12;
			double num16 = num15 / num14;
			v.Method.Add(L($"Xung nhân TB {F0(num7)} s cuối {F0(num15)} MHz = {F0(num16 * 100.0)} % so với {F0(num7)} s đầu {F0(num14)} MHz (phải ≥ {F0(85.0)} %)", $"Average core clock last {F0(num7)} s {F0(num15)} MHz = {F0(num16 * 100.0)} % of first {F0(num7)} s {F0(num14)} MHz (required: ≥ {F0(85.0)} %)"));
			if (num16 < 0.85)
			{
				double v2 = (1.0 - num16) * 100.0;
				List<ThrottleReason> list2 = new List<ThrottleReason>();
				ThrottleReason[] throttleOrder = ThrottleOrder;
				foreach (ThrottleReason throttleReason in throttleOrder)
				{
					if (throttleReason != ThrottleReason.GpuIdle && dictionary.TryGetValue(throttleReason, out var value2) && num13 > 0 && value2 * 10 >= num13)
					{
						list2.Add(throttleReason);
					}
				}
				if (list2.Count == 1 && list2[0] == ThrottleReason.SwPowerCap)
				{
					v.Method.Add(L("Xung tụt " + F0(v2) + " % chỉ do giới hạn điện (SW power cap) — giới hạn điện bình thường của laptop, bỏ qua", "Clock dropped " + F0(v2) + " % only because of SW power cap — normal laptop power limit, ignored"));
				}
				else
				{
					string text;
					if (num13 == 0)
					{
						text = (inp.NvmlCapable ? L("không rõ lý do (không đọc được NVML)", "reason unknown (NVML not available)") : L("không rõ lý do (chỉ card NVIDIA báo lý do giảm xung)", "reason unknown (only NVIDIA cards report clock reduction reasons)"));
					}
					else if (list2.Count == 0)
					{
						text = L("không rõ lý do", "reason unknown");
					}
					else
					{
						List<string> list3 = new List<string>();
						foreach (ThrottleReason item7 in list2)
						{
							list3.Add(ThrottleName(item7));
						}
						text = L("do ", "due to ") + string.Join(", ", list3);
					}
					Review(L("xung tụt " + F0(v2) + " % " + text, "clock dropped " + F0(v2) + " % " + text));
				}
			}
		}
		if (!double.IsNaN(inp.AvgLoadPercent))
		{
			v.Method.Add(L($"Tải GPU TB {F0(inp.AvgLoadPercent)} % (phải ≥ {F0(50.0)} %)", $"Average GPU load {F0(inp.AvgLoadPercent)} % (required: ≥ {F0(50.0)} %)"));
			if (!GpuWasLoaded(inp.AvgLoadPercent))
			{
				Review(L("GPU chưa được tải đầy (tải TB " + F0(inp.AvgLoadPercent) + " %)", "GPU was not fully loaded (average load " + F0(inp.AvgLoadPercent) + " %)"));
			}
		}
		return v;
		void Fail(string why)
		{
			v.Kind = VerdictKind.Fail;
			v.Reasons.Add(why);
		}
		void Review(string why)
		{
			if (v.Kind == VerdictKind.Pass)
			{
				v.Kind = VerdictKind.Review;
			}
			v.Reasons.Add(why);
		}
	}

	public static bool ShouldAutoStop(double tempC, double thresholdC)
	{
		if (double.IsNaN(tempC))
		{
			return false;
		}
		return tempC >= thresholdC;
	}

	public static string FormatDuration(TimeSpan t)
	{
		if (t.TotalHours >= 1.0)
		{
			return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
		}
		return t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
	}
}
