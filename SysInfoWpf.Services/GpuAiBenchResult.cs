using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public sealed class GpuAiBenchResult
{
	public GpuAiAdapterInfo Adapter;

	public GpuAiSupportTier SupportTier;

	public bool HasDedicatedAiCores;

	public bool HasD3D12Compute;

	public bool HasDirectMl;

	public bool HasNativeFp16;

	public bool HasDp4aInt8;

	public bool HasWaveOps;

	public bool HasWaveMma;

	public uint TotalSimdLanes;

	public string ShaderModelText = "";

	public string SupportHeadline = "";

	public string SupportDetail = "";

	public double Int8Gops;

	public double Int8Tops;

	public double Fp16Gflops;

	public double Fp16Tflops;

	public bool Fp16Unreliable;

	public double Fp32Gflops;

	public double Fp32Tflops;

	public double MemoryBandwidthGbs;

	public double DispatchLatencyUs;

	public string DmlFeatureLevel = "";

	public string SupportedTensorTypes = "";

	public int D3DFeatureLevel;

	public List<NpuCheck> Checks = new List<NpuCheck>();

	public DateTime At = DateTime.Now;

	public double Seconds;

	public bool HasValidMeasurement
	{
		get
		{
			if (!(Int8Gops > 0.0) && !(Fp16Gflops > 0.0))
			{
				return Fp32Gflops > 0.0;
			}
			return true;
		}
	}

	public string Summary
	{
		get
		{
			if (!HasValidMeasurement)
			{
				return "Chưa đo được thông lượng Compute Shader trên GPU này";
			}
			return string.Format(CultureInfo.InvariantCulture, "INT8: {0:N0} GOPS ({1:0.##} TOPS) · ", Int8Gops, Int8Tops) + (Fp16Unreliable ? "FP16: không công bố (driver rút gọn kernel min16float, số đo > 2 × FP32 là không thực) · " : string.Format(CultureInfo.InvariantCulture, "FP16: {0:N0} GFLOPS ({1:0.##} TFLOPS) · ", Fp16Gflops, Fp16Tflops)) + string.Format(CultureInfo.InvariantCulture, "FP32: {0:N0} GFLOPS ({1:0.##} TFLOPS)", Fp32Gflops, Fp32Tflops);
		}
	}

	public string ToText()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("KIỂM TRA & ĐO HIỆU NĂNG AI CỦA GPU - " + At.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
		if (Adapter != null)
		{
			stringBuilder.AppendLine("Card đồ họa: " + Adapter.Name + " (" + Adapter.RoleText + ")");
			stringBuilder.AppendLine("Hỗ trợ AI phần cứng: " + ((SupportHeadline.Length > 0) ? SupportHeadline : Adapter.AiSupportSummary));
			stringBuilder.AppendLine("Kiến trúc tính toán: " + Adapter.AiEngineName);
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "Bộ nhớ GPU: VRAM riêng {0:0.#} GB · RAM chia sẻ tối đa {1:0.#} GB", Adapter.VramGb, Adapter.SharedGb));
		}
		stringBuilder.AppendLine("Hiệu năng đo thực tế: " + Summary);
		if (MemoryBandwidthGbs > 0.0)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "Băng thông bộ đệm Tensor: {0:0.0} GB/s", MemoryBandwidthGbs) + ((DispatchLatencyUs > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Độ trễ lệnh D3D12: {0:0.0} µs", DispatchLatencyUs) : ""));
		}
		if (SupportedTensorTypes.Length > 0)
		{
			stringBuilder.AppendLine("Kiểu dữ liệu Tensor phần cứng (DirectML): " + SupportedTensorTypes);
		}
		int num = Enumerable.Count(Checks, (NpuCheck c) => c.State != NpuCheckState.Info);
		int num2 = Enumerable.Count(Checks, (NpuCheck c) => c.State == NpuCheckState.Pass);
		bool flag = Checks.Any((NpuCheck c) => c.State == NpuCheckState.Fail);
		bool flag2 = Checks.Any((NpuCheck c) => c.State == NpuCheckState.Warn);
		string text;
		if (flag)
		{
			text = "GPU CÓ BƯỚC KIỂM TRA LỖI";
		}
		else
		{
			text = (flag2 ? "GPU chạy AI được, có mục cần xem" : "GPU hoạt động AI tốt");
		}
		stringBuilder.AppendLine("Kết luận: " + text + " - " + num2 + "/" + num + " bước đạt" + ((SupportHeadline.Length > 0) ? (" · " + SupportHeadline) : ""));
		foreach (NpuCheck check in Checks)
		{
			stringBuilder.AppendLine("  [" + NpuTestResult.StateText(check.State) + "] " + check.Title + ((check.Detail.Length > 0) ? (": " + check.Detail) : ""));
			Remediation remediation = NpuRemediation.For(check);
			if (remediation != null)
			{
				stringBuilder.AppendLine("      Nguyên nhân: " + remediation.Cause);
				for (int num3 = 0; num3 < remediation.Steps.Length; num3++)
				{
					stringBuilder.AppendLine("      " + (num3 + 1) + ". " + remediation.Steps[num3]);
				}
				if (remediation.UpdateHint.Length > 0)
				{
					stringBuilder.AppendLine("      Gợi ý: " + remediation.UpdateHint);
				}
			}
		}
		return stringBuilder.ToString();
	}
}
