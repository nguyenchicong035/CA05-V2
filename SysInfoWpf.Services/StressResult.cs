using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SysInfoWpf.Services;

public sealed class StressResult
{
	public TimeSpan Duration;

	public RunningStat CpuTemp = new RunningStat();

	public RunningStat GpuTemp = new RunningStat();

	public RunningStat CpuPower = new RunningStat();

	public RunningStat CpuLoad = new RunningStat();

	public double ThrottlePct;

	public double ClockStartMhz = double.NaN;

	public double ClockEndMhz = double.NaN;

	public double ClockDropPct = double.NaN;

	public StressVerdict Verdict;

	public string VerdictTitle = "";

	public string VerdictDetail = "";

	public List<string> Notes = new List<string>();

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static string C(RunningStat s, Func<RunningStat, double> f)
	{
		if (!s.Has)
		{
			return "N/A";
		}
		return f(s).ToString("F0", Inv) + " °C";
	}

	public string ToStatsText()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("Số liệu phiên " + Duration.ToString("hh\\:mm\\:ss", Inv) + ":");
		stringBuilder.AppendLine("Nhiệt CPU: cao nhất " + C(CpuTemp, (RunningStat s) => s.Max) + ", trung bình " + C(CpuTemp, (RunningStat s) => s.Avg) + " | Nhiệt GPU: cao nhất " + C(GpuTemp, (RunningStat s) => s.Max) + ", trung bình " + C(GpuTemp, (RunningStat s) => s.Avg));
		stringBuilder.Append("Tụt xung: " + ThrottlePct.ToString("F0", Inv) + " % thời gian");
		if (!double.IsNaN(ClockDropPct))
		{
			stringBuilder.Append(" | Xung CPU " + ClockStartMhz.ToString("F0", Inv) + " -> " + ClockEndMhz.ToString("F0", Inv) + " MHz");
		}
		if (CpuPower.Has)
		{
			stringBuilder.Append(" | Công suất CPU TB " + CpuPower.Avg.ToString("F1", Inv) + " W");
		}
		return stringBuilder.ToString();
	}

	public string ToText()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("KẾT QUẢ STRESS TEST - " + VerdictTitle);
		stringBuilder.AppendLine(VerdictDetail);
		stringBuilder.AppendLine("Thời gian chạy: " + Duration.ToString("hh\\:mm\\:ss", Inv));
		stringBuilder.AppendLine("Nhiệt CPU: cao nhất " + C(CpuTemp, (RunningStat s) => s.Max) + ", trung bình " + C(CpuTemp, (RunningStat s) => s.Avg));
		stringBuilder.AppendLine("Nhiệt GPU: cao nhất " + C(GpuTemp, (RunningStat s) => s.Max) + ", trung bình " + C(GpuTemp, (RunningStat s) => s.Avg));
		stringBuilder.AppendLine("Thời gian tụt xung (Throttling): " + ThrottlePct.ToString("F0", Inv) + " %");
		if (!double.IsNaN(ClockDropPct))
		{
			stringBuilder.AppendLine("Xung CPU: " + ClockStartMhz.ToString("F0", Inv) + " MHz lúc đầu -> " + ClockEndMhz.ToString("F0", Inv) + " MHz cuối phiên (" + ((ClockDropPct >= 0.0) ? "giảm " : "tăng ") + Math.Abs(ClockDropPct).ToString("F0", Inv) + " %)");
		}
		if (CpuPower.Has)
		{
			stringBuilder.AppendLine("Công suất CPU trung bình: " + CpuPower.Avg.ToString("F1", Inv) + " W (cao nhất " + CpuPower.Max.ToString("F1", Inv) + " W)");
		}
		foreach (string note in Notes)
		{
			stringBuilder.AppendLine("- " + note);
		}
		return stringBuilder.ToString().TrimEnd();
	}
}
