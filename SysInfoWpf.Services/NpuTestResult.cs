using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace SysInfoWpf.Services;

public sealed class NpuTestResult
{
	public NpuDevice Device;

	public NpuArch Arch;

	public DxAdapter Adapter;

	public List<NpuCheck> Checks = new List<NpuCheck>();

	public DateTime At = DateTime.Now;

	public double Seconds;

	public double DeviceInitMs;

	public double DispatchLatencyUs;

	public double LatencyMedianUs;

	public double LatencyP50Us;

	public double LatencyP95Us;

	public double LatencyMinUs;

	public double LatencyMaxUs;

	public int LatencyFailedRounds;

	public double CommandRateOps;

	public double MemoryAllocMb;

	public double MemoryBandwidthGbs;

	public double TimestampFreqMhz;

	public string SupportedDataTypes = "";

	public string DmlFeatureLevel = "";

	public double? PeakLoadPercent;

	public bool MatMulRan;

	public double MatMulGflops;

	public double MatMulMaxAbsError;

	public bool D3D12Opened;

	public int D3D12OpenHr;

	public LevelZeroNpuResult LevelZero;

	public bool MeasuredViaLevelZero
	{
		get
		{
			if (LevelZero != null && LevelZero.Ok)
			{
				return !D3D12Opened;
			}
			return false;
		}
	}

	public string ToText()
	{
		(HelpLevel Level, string Title, string Text) tuple = LevelZeroLogic.Summarize(Checks);
		string item = tuple.Title;
		string item2 = tuple.Text;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("KIỂM TRA TỔNG THỂ & ĐO HIỆU NĂNG NPU - " + At.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
		if (Device != null)
		{
			stringBuilder.AppendLine("Thiết bị: " + Device.Name);
		}
		if (Arch != null)
		{
			stringBuilder.AppendLine("Kiến trúc: " + Arch.Display + ((Arch.TopsText.Length > 0) ? (" · " + Arch.TopsText + " (theo dòng chip)") : ""));
			if (Arch.Engines.Length > 0)
			{
				stringBuilder.AppendLine("Nhân xử lý AI: " + Arch.Engines + " · Hỗ trợ chuẩn: " + Arch.Precision);
			}
		}
		if (DispatchLatencyUs > 0.0)
		{
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			InlineArray6<object> buffer = default;
			buffer[0] = DispatchLatencyUs;
			buffer[1] = LatencyMedianUs;
			buffer[2] = LatencyP95Us;
			buffer[3] = LatencyMinUs;
			buffer[4] = LatencyMaxUs;
			buffer[5] = CommandRateOps;
			stringBuilder.AppendLine(string.Format((IFormatProvider?)invariantCulture, "Độ trễ điều phối lệnh NPU: {0:0.0} µs trung bình · trung vị {1:0.0} µs · p95 {2:0.0} µs · min {3:0.0}–max {4:0.0} µs ({5:N0} lệnh/giây)", (ReadOnlySpan<object?>)buffer) + ((LatencyFailedRounds > 0) ? (" · " + LatencyFailedRounds + " vòng timeout (>100ms, không tính)") : ""));
		}
		if (MemoryAllocMb > 0.0)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "Cấp phát bộ nhớ AI " + (MeasuredViaLevelZero ? "Level Zero" : "D3D12") + ": {0:0} MB thành công", MemoryAllocMb) + ((MemoryBandwidthGbs > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Băng thông DMA: {0:0.0} GB/s", MemoryBandwidthGbs) : ""));
		}
		if (MeasuredViaLevelZero)
		{
			stringBuilder.AppendLine("Đo qua Intel Level Zero: " + LevelZero.DeviceName + " · ze_loader " + LevelZero.LoaderVersion + " (" + LevelZero.LoaderPath + ") · API " + LevelZero.ApiVersion);
		}
		if (MatMulRan)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "Nhân ma trận DirectML (GEMM 128×128×128): {0:0.0} GFLOPS · sai số tuyệt đối tối đa {1:E2}", MatMulGflops, MatMulMaxAbsError));
		}
		if (SupportedDataTypes.Length > 0)
		{
			stringBuilder.AppendLine("Kiểu dữ liệu Tensor phần cứng (DirectML): " + SupportedDataTypes);
		}
		stringBuilder.AppendLine("Kết luận: " + item + " - " + item2);
		foreach (NpuCheck check in Checks)
		{
			stringBuilder.AppendLine("  [" + StateText(check.State) + "] " + check.Title + ((check.Detail.Length > 0) ? (": " + check.Detail) : ""));
			Remediation remediation = NpuRemediation.For(check);
			if (remediation != null)
			{
				stringBuilder.AppendLine("      Nguyên nhân: " + remediation.Cause);
				for (int i = 0; i < remediation.Steps.Length; i++)
				{
					stringBuilder.AppendLine("      " + (i + 1) + ". " + remediation.Steps[i]);
				}
				if (remediation.UpdateHint.Length > 0)
				{
					stringBuilder.AppendLine("      Gợi ý: " + remediation.UpdateHint);
				}
			}
		}
		return stringBuilder.ToString();
	}

	public static string StateText(NpuCheckState s)
	{
		return s switch
		{
			NpuCheckState.Skip => "BỎ QUA", 
			NpuCheckState.Fail => "LỖI", 
			NpuCheckState.Warn => "CẦN XEM", 
			NpuCheckState.Pass => "ĐẠT", 
			_ => "THÔNG TIN", 
		};
	}
}
