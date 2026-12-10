using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class StressSession
{
	public const double HotTempC = 95.0;

	public const double WarmTempC = 85.0;

	public const double HotThrottlePct = 10.0;

	public const double WarmThrottlePct = 2.0;

	public const double HotDropPct = 25.0;

	public const double WarmDropPct = 12.0;

	public const double GpuHotC = 90.0;

	public const double MinMeaningfulSeconds = 60.0;

	private const double LoadForClock = 70.0;

	private readonly RunningStat _cpu = new RunningStat();

	private readonly RunningStat _gpu = new RunningStat();

	private readonly RunningStat _pwr = new RunningStat();

	private readonly RunningStat _load = new RunningStat();

	private readonly List<(double T, double Clk)> _clk = new List<(double, double)>();

	private int _ticks;

	private int _thrTicks;

	public bool Running { get; private set; }

	public RunningStat CpuTemp => _cpu;

	public RunningStat GpuTemp => _gpu;

	public double ThrottlePct
	{
		get
		{
			if (_ticks <= 0)
			{
				return 0.0;
			}
			return (double)_thrTicks * 100.0 / (double)_ticks;
		}
	}

	public void Start()
	{
		Running = true;
		_cpu.Reset();
		_gpu.Reset();
		_pwr.Reset();
		_load.Reset();
		_clk.Clear();
		_ticks = 0;
		_thrTicks = 0;
	}

	public void Sample(double t, double? cpuTempC, double? gpuTempC, double? cpuPowerW, double? maxClockMhz, double cpuLoad, bool throttling)
	{
		if (Running)
		{
			_ticks++;
			if (throttling)
			{
				_thrTicks++;
			}
			if (cpuTempC.HasValue && cpuTempC.Value > 0.0 && cpuTempC.Value < 150.0)
			{
				_cpu.Add(cpuTempC.Value);
			}
			if (gpuTempC.HasValue && gpuTempC.Value > 0.0 && gpuTempC.Value < 150.0)
			{
				_gpu.Add(gpuTempC.Value);
			}
			if (cpuPowerW.HasValue && cpuPowerW.Value > 0.05)
			{
				_pwr.Add(cpuPowerW.Value);
			}
			_load.Add(cpuLoad);
			if (maxClockMhz.HasValue && maxClockMhz.Value > 200.0 && cpuLoad >= 70.0)
			{
				_clk.Add((t, maxClockMhz.Value));
			}
		}
	}

	public void Stop()
	{
		Running = false;
	}

	public StressResult Finish(TimeSpan duration, bool chargerProblem, bool onBattery, string powerDetail)
	{
		Running = false;
		StressResult stressResult = new StressResult
		{
			Duration = duration,
			CpuTemp = _cpu,
			GpuTemp = _gpu,
			CpuPower = _pwr,
			CpuLoad = _load,
			ThrottlePct = ThrottlePct
		};
		List<double> list = (from x in _clk
			where x.T >= 3.0 && x.T <= 25.0
			select x.Clk).ToList();
		double endT = ((_clk.Count > 0) ? _clk[_clk.Count - 1].T : 0.0);
		List<double> list2 = (from x in _clk
			where x.T >= Math.Max(30.0, endT - 60.0)
			select x.Clk).ToList();
		if (list.Count >= 5 && list2.Count >= 5)
		{
			stressResult.ClockStartMhz = list.Average();
			stressResult.ClockEndMhz = list2.Average();
			stressResult.ClockDropPct = (stressResult.ClockStartMhz - stressResult.ClockEndMhz) / stressResult.ClockStartMhz * 100.0;
		}
		if (!_cpu.Has)
		{
			stressResult.Verdict = StressVerdict.Unknown;
			stressResult.VerdictTitle = "Chưa đủ dữ liệu";
			stressResult.VerdictDetail = "Không đọc được nhiệt độ CPU thật trong phiên này nên không đánh giá được tản nhiệt (xem dòng \"Nhiệt độ CPU\" để biết lý do).";
		}
		else
		{
			double num = (double.IsNaN(stressResult.ClockDropPct) ? 0.0 : stressResult.ClockDropPct);
			bool num2 = _cpu.Max >= 95.0 || stressResult.ThrottlePct >= 10.0 || num >= 25.0;
			bool flag = _cpu.Max >= 85.0 || stressResult.ThrottlePct >= 2.0 || num >= 12.0;
			if (num2)
			{
				stressResult.Verdict = StressVerdict.Hot;
				stressResult.VerdictTitle = "Nóng - nên vệ sinh, thay keo tản nhiệt";
				stressResult.VerdictDetail = "CPU lên " + _cpu.Max.ToString("F0", CultureInfo.InvariantCulture) + " °C" + Reasons(stressResult, num) + ". Máy quá nhiệt / tụt xung rõ rệt khi chạy nặng: nên vệ sinh quạt, thay keo tản nhiệt" + (chargerProblem ? " và kiểm tra lại sạc (xem lưu ý nguồn bên dưới)." : ".");
			}
			else if (flag)
			{
				stressResult.Verdict = StressVerdict.Warm;
				stressResult.VerdictTitle = "Khá - nóng nhưng vẫn giữ được hiệu năng";
				stressResult.VerdictDetail = "CPU lên " + _cpu.Max.ToString("F0", CultureInfo.InvariantCulture) + " °C" + Reasons(stressResult, num) + ". Dùng bình thường ổn; nếu hay chạy nặng lâu nên vệ sinh quạt / thay keo.";
			}
			else
			{
				stressResult.Verdict = StressVerdict.Good;
				stressResult.VerdictTitle = "Tản nhiệt tốt";
				stressResult.VerdictDetail = "CPU cao nhất " + _cpu.Max.ToString("F0", CultureInfo.InvariantCulture) + " °C, xung nhịp giữ ổn định khi chạy nặng.";
			}
		}
		if (duration.TotalSeconds < 60.0)
		{
			stressResult.Notes.Add("Thời gian test ngắn (dưới 1 phút) - nên chạy 10 - 15 phút để kết quả đáng tin.");
		}
		if (_gpu.Has && _gpu.Max >= 90.0)
		{
			stressResult.Notes.Add("GPU lên " + _gpu.Max.ToString("F0", CultureInfo.InvariantCulture) + " °C - card đồ họa khá nóng.");
		}
		if (chargerProblem | onBattery)
		{
			List<string> notes = stressResult.Notes;
			string text;
			if (string.IsNullOrWhiteSpace(powerDetail))
			{
				text = (onBattery ? "chạy pin" : "sạc không ổn định");
			}
			else
			{
				text = powerDetail;
			}
			notes.Add("Nguồn điện: " + text + " - laptop tự hạ xung khi thiếu nguồn, kết quả có thể thấp hơn thực tế.");
		}
		if (_load.Has && _load.Avg < 50.0)
		{
			stressResult.Notes.Add("Tải CPU trung bình chỉ " + _load.Avg.ToString("F0", CultureInfo.InvariantCulture) + " % - hãy chọn CPU trong \"Đối tượng tải\" để test đúng.");
		}
		return stressResult;
	}

	private static string Reasons(StressResult r, double drop)
	{
		List<string> list = new List<string>();
		if (r.ThrottlePct >= 2.0)
		{
			list.Add("tụt xung " + r.ThrottlePct.ToString("F0", CultureInfo.InvariantCulture) + " % thời gian");
		}
		if (drop >= 12.0)
		{
			list.Add("xung giảm " + drop.ToString("F0", CultureInfo.InvariantCulture) + " % so với lúc đầu");
		}
		if (list.Count <= 0)
		{
			return "";
		}
		return ", " + string.Join(", ", list);
	}
}
