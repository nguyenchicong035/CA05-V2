using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfo.Services;

public static class BatteryKpi
{
	public static BatteryKpiSummary Compute(IEnumerable<(bool IsCharge, bool IsPartial, int Delta, double DurSec, bool RateKnown, long RateMW)> steps, bool charging)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		double num = 0.0;
		double num2 = 0.0;
		int num3 = 0;
		int num4 = 0;
		foreach (var step in steps)
		{
			if (step.IsCharge == charging)
			{
				if (step.RateKnown && step.RateMW != 0L)
				{
					num2 += Math.Abs((double)step.RateMW);
					num4++;
				}
				if (!step.IsPartial && step.Delta > 0 && !(step.DurSec <= 0.0))
				{
					num += step.DurSec;
					num3 += step.Delta;
				}
			}
		}
		bool flag = num3 > 0 && num > 0.0;
		double num5 = (flag ? (num / (double)num3) : 0.0);
		BatteryKpiSummary batteryKpiSummary = new BatteryKpiSummary();
		batteryKpiSummary.SpeedLabel = (charging ? "TỐC ĐỘ SẠC TRUNG BÌNH" : "TỐC ĐỘ XẢ TRUNG BÌNH");
		batteryKpiSummary.SpeedValue = (flag ? ("~" + (num5 / 60.0).ToString("0.0", invariantCulture) + (charging ? " phút / +1%" : " phút / 1%")) : "Đang tính...");
		batteryKpiSummary.SpeedSub = (flag ? ("Tính trên " + num3 + "% đo trọn nấc") : "Chưa có nấc trọn vẹn nào");
		string text = (flag ? ((charging ? "Dự tính 0% → 100%: " : "Dự tính 100% → 0%: ") + FormatHm(num5 * 100.0)) : null);
		batteryKpiSummary.PowerLabel = "CÔNG SUẤT TRUNG BÌNH";
		if (num4 > 0)
		{
			batteryKpiSummary.PowerValue = "~" + (num2 / (double)num4 / 1000.0).ToString("0.0", invariantCulture) + " W";
			batteryKpiSummary.PowerSub = "Trung bình " + num4 + " nấc có số liệu" + ((text != null) ? (" · " + text) : "");
		}
		else
		{
			batteryKpiSummary.PowerValue = "Đang tính...";
			batteryKpiSummary.PowerSub = text ?? "Pin/BIOS chưa báo công suất";
		}
		return batteryKpiSummary;
	}

	private static string FormatHm(double totalSec)
	{
		int num = (int)Math.Round(totalSec / 60.0);
		int num2 = num / 60;
		int val = num % 60;
		if (num2 <= 0)
		{
			return "~" + Math.Max(1, val) + " phút";
		}
		return "~" + num2 + " giờ " + val + " phút";
	}
}
