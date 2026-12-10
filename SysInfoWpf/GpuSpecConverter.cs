using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuSpecConverter : IMultiValueConverter
{
	private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

	private static string Missing => L("Hãng chưa công bố cho SKU này - bấm \ud83d\udd0d Google để đối chiếu", "Not published for this SKU - use \ud83d\udd0d Google to verify");

	private static string L(string vi, string en)
	{
		return GpuHelpText.L(vi, en);
	}

	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string text = (parameter as string) ?? string.Empty;
		string text2 = text;
		string text3 = null;
		int num = text.IndexOf(':');
		if (num >= 0)
		{
			text2 = text.Substring(0, num);
			text3 = text.Substring(num + 1);
		}
		switch (text2)
		{
		case "Text":
		{
			string text46 = Str(values, 0);
			if (text46.Length != 0)
			{
				return With(text46, Src(values, 1));
			}
			return Fb(text3 ?? Missing);
		}
		case "Shaders":
		{
			double? num9 = Num(values, 0);
			string text18 = Str(values, 1);
			DataSource src = Src(values, 2);
			double? num10 = Num(values, 3);
			string text19 = Str(values, 6);
			if (!num9.HasValue || num9.Value <= 0.0)
			{
				num9 = num10;
				src = Src(values, 4);
				if (text19.Length > 0)
				{
					text18 = text19;
				}
			}
			if (text18.Length == 0)
			{
				text18 = ShaderUnitByVendor(Vendor(values, 5));
			}
			int num11 = text18.IndexOf(" (", StringComparison.Ordinal);
			if (num11 < 0)
			{
				num11 = text18.IndexOf(" / ", StringComparison.Ordinal);
			}
			string text20 = ((num11 > 0) ? text18.Substring(0, num11) : text18);
			if (!num9.HasValue || num9.Value <= 0.0)
			{
				return Fb(L("Số " + text20 + " tùy SKU - bấm \ud83d\udd0d Google để đối chiếu", "Number of " + text20 + " depends on SKU - use \ud83d\udd0d Google to verify"));
			}
			string text21 = num9.Value.ToString("N0", Ci) + " " + text20;
			if (num10.HasValue && num10.Value > 0.0 && Math.Abs(num10.Value - num9.Value) > 0.5 && text19.Length > 0)
			{
				text21 = text21 + " (" + num10.Value.ToString("N0", Ci) + " " + text19 + ")";
			}
			else if (Vendor(values, 5) == 4098 && num9.Value >= 64.0 && num9.Value % 64.0 == 0.0)
			{
				text21 = text21 + " (" + (num9.Value / 64.0).ToString("N0", Ci) + " CU)";
			}
			return With(text21, src);
		}
		case "ArchDie":
		{
			string text61 = Str(values, 0);
			string text62 = Str(values, 2);
			string text63 = Str(values, 3);
			double? num33 = Num(values, 4);
			if (text63.Length == 0 && num33.HasValue && num33.Value > 0.0)
			{
				text63 = num33.Value.ToString("0", Ci) + " nm";
			}
			if (text61.Length == 0 && text62.Length == 0 && text63.Length == 0)
			{
				return Fb(L("Kiến trúc chưa có hồ sơ - bấm \ud83d\udd0d Google để đối chiếu", "Architecture has no profile yet - use \ud83d\udd0d Google to verify"));
			}
			string text64 = ((text61.Length > 0) ? text61 : L("Kiến trúc chưa công bố", "Architecture not published"));
			if (text62.Length > 0 && text64.IndexOf(text62, StringComparison.OrdinalIgnoreCase) < 0)
			{
				text64 += ((text64.IndexOf('(') >= 0) ? (" · " + text62) : (" (" + text62 + ")"));
			}
			if (text63.Length > 0)
			{
				text64 = text64 + " • " + text63;
			}
			if (Flag(values, 6))
			{
				text64 += " • [N/A - Chưa có trong CSDL]";
			}
			return With(text64, (text61.Length > 0) ? Src(values, 1) : Src(values, 5));
		}
		case "TensorFull":
		{
			double? num17 = Num(values, 0);
			double? num18 = Num(values, 2);
			string text37 = TensorLabel(Vendor(values, 3));
			string text38 = ((num18.HasValue && num18.Value > 0.0) ? (" (Gen " + num18.Value.ToString("0", Ci) + ")") : string.Empty);
			if (!num17.HasValue)
			{
				if (!num18.HasValue || !(num18.Value > 0.0))
				{
					return Fb(L("Hãng chưa công bố nhân AI cho SKU này", "AI cores not published for this SKU"));
				}
				return Fb(L("Có " + text37 + text38 + " - số lượng tùy SKU", "Has " + text37 + text38 + " - count depends on SKU"));
			}
			if (num17.Value <= 0.0)
			{
				return With(L("Không trang bị nhân AI chuyên dụng", "No dedicated AI cores"), Src(values, 1));
			}
			return With(L(num17.Value.ToString("N0", Ci) + " nhân " + text37 + text38, num17.Value.ToString("N0", Ci) + " " + text37 + text38), Src(values, 1));
		}
		case "RtFull":
		{
			double? num12 = Num(values, 0);
			double? num13 = Num(values, 2);
			string text24 = RayTracingLabel(Vendor(values, 3));
			string text25 = ((num13.HasValue && num13.Value > 0.0) ? (" (Gen " + num13.Value.ToString("0", Ci) + ")") : string.Empty);
			if (!num12.HasValue)
			{
				if (!num13.HasValue || !(num13.Value > 0.0))
				{
					return Fb(L("Hãng chưa công bố nhân Ray Tracing cho SKU này", "Ray Tracing cores not published for this SKU"));
				}
				return Fb(L("Có " + text24 + text25 + " - số lượng tùy SKU", "Has " + text24 + text25 + " - count depends on SKU"));
			}
			if (num12.Value <= 0.0)
			{
				return With(L("Không có Ray Tracing phần cứng", "No hardware Ray Tracing"), Src(values, 1));
			}
			return With(L(num12.Value.ToString("N0", Ci) + " nhân " + text24 + text25, num12.Value.ToString("N0", Ci) + " " + text24 + text25), Src(values, 1));
		}
		case "TmuRop":
		{
			double? num36 = Num(values, 0);
			double? num37 = Num(values, 2);
			if ((!num36.HasValue || num36.Value <= 0.0) && (!num37.HasValue || num37.Value <= 0.0))
			{
				return Fb(Missing);
			}
			string obj2 = ((num36.HasValue && num36.Value > 0.0) ? (num36.Value.ToString("N0", Ci) + " TMUs") : "- TMUs");
			string text66 = ((num37.HasValue && num37.Value > 0.0) ? (num37.Value.ToString("N0", Ci) + " ROPs") : "- ROPs");
			return With(src: (num36.HasValue && num36.Value > 0.0) ? Src(values, 1) : Src(values, 3), text: obj2 + " | " + text66);
		}
		case "Fp32":
		{
			double? num27 = Num(values, 0);
			if (!num27.HasValue || num27.Value <= 0.0)
			{
				return Fb(L("Chưa công bố cho dòng này", "Not published for this model"));
			}
			return With("~" + num27.Value.ToString("0.0#", Ci) + " TFLOPS", Src(values, 1));
		}
		case "Clocks":
		{
			double? num22 = Num(values, 0);
			double? num23 = Num(values, 2);
			bool flag5 = num22.HasValue && num22.Value > 0.0;
			bool flag6 = num23.HasValue && num23.Value > 0.0;
			if (!flag5 && !flag6)
			{
				return Fb(Missing);
			}
			if (flag5 & flag6)
			{
				return With("Base " + num22.Value.ToString("N0", Ci) + " MHz | Boost " + num23.Value.ToString("N0", Ci) + " MHz", Src(values, 3));
			}
			if (flag5)
			{
				return With("Base " + num22.Value.ToString("N0", Ci) + " MHz", Src(values, 1));
			}
			return With("Boost " + num23.Value.ToString("N0", Ci) + L(" MHz (xung động, không có Base cố định)", " MHz (dynamic clock, no fixed Base)"), Src(values, 3));
		}
		case "Process":
		{
			double? num14 = Num(values, 0);
			if (!num14.HasValue || num14.Value <= 0.0)
			{
				return Fb(L("Chưa công bố", "Not published"));
			}
			return With(num14.Value.ToString("0", Ci) + " nm", Src(values, 1));
		}
		case "Transistors":
		{
			double? num34 = Num(values, 0);
			if (!num34.HasValue || num34.Value <= 0.0)
			{
				if (values == null || values.Length <= 2 || !(values[2] is bool) || (bool)values[2])
				{
					return Fb(L("Chưa công bố cho dòng này", "Not published for this model"));
				}
				return Fb(L("Nằm chung die với CPU (hãng không công bố riêng cho GPU)", "Shares the CPU die (not published separately for the GPU)"));
			}
			string text65 = num34.Value.ToString("N0", Ci) + L(" triệu bóng", " million transistors");
			if (num34.Value >= 1000.0)
			{
				text65 = text65 + " (~" + (num34.Value / 1000.0).ToString("0.##", Ci) + L(" tỷ)", " billion)");
			}
			return With(text65, Src(values, 1));
		}
		case "Tdp":
		{
			double? num5 = Num(values, 0);
			if (num5.HasValue && num5.Value > 0.0)
			{
				return With(num5.Value.ToString("0.#", Ci) + " W", Src(values, 1));
			}
			double? num6 = Num(values, 3);
			if (num6.HasValue && num6.Value > 0.0)
			{
				return With("~" + num6.Value.ToString("0.#", Ci) + L(" W (giới hạn công suất đang áp dụng)", " W (current power limit in effect)"), Src(values, 4));
			}
			if (!Flag(values, 2))
			{
				return Fb(L("Dùng chung ngân sách điện với CPU (SoC)", "Shares the power budget with the CPU (SoC)"));
			}
			return Fb(L("Chưa công bố cho dòng này", "Not published for this model"));
		}
		case "Pcie":
		{
			string text22 = Str(values, 0);
			string text23 = Str(values, 2);
			if (text22.Length == 0 && text23.Length == 0)
			{
				if (!Flag(values, 4))
				{
					return Fb(L("Kết nối nội bộ SoC (không qua khe PCIe)", "Internal SoC connection (no PCIe slot)"));
				}
				return Fb(L("Chưa đọc được liên kết PCIe", "PCIe link could not be read"));
			}
			if (text22.Length > 0 && text23.Length > 0 && !string.Equals(text22, text23, StringComparison.OrdinalIgnoreCase))
			{
				return With(text22 + L(" (tối đa ", " (max ") + text23 + ")", Src(values, 1));
			}
			if (text22.Length > 0)
			{
				return With(text22, Src(values, 1));
			}
			return With(L("Tối đa ", "Max ") + text23, Src(values, 3));
		}
		case "MemType":
		{
			string text7 = Str(values, 0);
			if (text7.Length == 0)
			{
				if (!Flag(values, 2))
				{
					return Fb(L("Bộ nhớ dùng chung (Shared System RAM)", "Shared memory (Shared System RAM)"));
				}
				return Fb(L("Loại VRAM tùy SKU - bấm \ud83d\udd0d Google để đối chiếu", "VRAM type depends on SKU - use \ud83d\udd0d Google to verify"));
			}
			return With(text7, Src(values, 1));
		}
		case "BusBw":
		{
			double? num20 = Num(values, 0);
			double? num21 = Num(values, 2);
			bool flag3 = num20.HasValue && num20.Value > 0.0;
			bool flag4 = num21.HasValue && num21.Value > 0.0;
			if (!flag3 && !flag4)
			{
				if (!Flag(values, 4))
				{
					return Fb(L("Dùng chung bus RAM hệ thống (băng thông = RAM đang chạy)", "Shares the system RAM bus (bandwidth = installed RAM)"));
				}
				return Fb(Missing);
			}
			string text47 = (flag3 ? (num20.Value.ToString("0", Ci) + "-bit") : null);
			string text48 = (flag4 ? (num21.Value.ToString("0.#", Ci) + " GB/s") : null);
			DataSource src2 = (flag3 ? Src(values, 1) : Src(values, 3));
			return With((text47 != null && text48 != null) ? (text47 + " • " + text48) : (text47 ?? text48), src2);
		}
		case "Shared":
		{
			DataSource dataSource3 = Src(values, 1);
			if (dataSource3 == DataSource.Unknown)
			{
				if (!Flag(values, 2))
				{
					return Fb(L("Dùng chung RAM hệ thống (cấp phát động)", "Shares system RAM (allocated dynamically)"));
				}
				return Fb(L("Không dùng - card có VRAM riêng", "Not used - the card has its own VRAM"));
			}
			double? num35 = Num(values, 0);
			ulong bytes = ((num35.HasValue && num35.Value > 0.0) ? ((ulong)num35.Value) : 0);
			return With(L("Đang dùng ", "In use: ") + GpuTabViewModel.FormatBytes(bytes), dataSource3);
		}
		case "Tensor":
		{
			double? num7 = Num(values, 0);
			if (!num7.HasValue)
			{
				return Fb(L("Không công bố", "Not published"));
			}
			if (num7.Value <= 0.0)
			{
				return With(L("Không trang bị", "Not equipped"), Src(values, 1));
			}
			string text15 = num7.Value.ToString("N0", Ci) + " " + TensorLabel(Vendor(values, 3));
			double? num8 = Num(values, 2);
			if (num8.HasValue && num8.Value > 0.0)
			{
				text15 = text15 + " (Gen " + num8.Value.ToString("0", Ci) + ")";
			}
			return With(text15, Src(values, 1));
		}
		case "RayTracing":
		{
			double? num28 = Num(values, 0);
			if (!num28.HasValue)
			{
				return Fb(L("Không công bố", "Not published"));
			}
			if (num28.Value <= 0.0)
			{
				return With(L("Không hỗ trợ bằng phần cứng", "No hardware support"), Src(values, 1));
			}
			return With(num28.Value.ToString("N0", Ci) + " " + RayTracingLabel(Vendor(values, 2)), Src(values, 1));
		}
		case "Tops":
		{
			double? num30 = Num(values, 0);
			if (!num30.HasValue || num30.Value <= 0.0)
			{
				return Fb(L("Không công bố cho dòng này", "Not published for this model"));
			}
			return With("~" + num30.Value.ToString("0.#", Ci) + L(" TOPS INT8 (dense, ước tính)", " TOPS INT8 (dense, estimated)"), Src(values, 1));
		}
		case "DxFl":
		{
			string text39 = Str(values, 0);
			string text40 = Str(values, 2);
			if (text39.Length == 0 && text40.Length == 0)
			{
				return Fb(L("Chưa dò được Feature Level", "Feature Level not detected"));
			}
			string text41 = ((text40.Length > 0) ? text40 : "DirectX");
			if (text39.Length > 0)
			{
				text41 = text41 + " (Feature Level " + text39 + ")";
			}
			return With(text41, (text40.Length > 0) ? Src(values, 3) : Src(values, 1));
		}
		case "ShaderModel":
		{
			string text59 = Str(values, 0);
			string text60 = ShaderModelFromFeatureLevel(text59);
			if (text60.Length == 0)
			{
				return Fb(L("Theo driver (chưa dò được Feature Level)", "Per driver (Feature Level not detected)"));
			}
			return With("Shader Model " + text60 + L(" (suy ra từ FL ", " (derived from FL ") + text59 + ")", Src(values, 1));
		}
		case "Cuda":
		{
			string text53 = Str(values, 0);
			if (text53.Length > 0)
			{
				string text54 = Str(values, 3);
				int num29 = text54.IndexOf(" (", StringComparison.Ordinal);
				if (num29 > 0)
				{
					text54 = text54.Substring(0, num29);
				}
				return With((text54.Length > 0 && text53.IndexOf(text54, StringComparison.OrdinalIgnoreCase) < 0) ? (text53 + " (" + text54 + ")") : text53, Src(values, 1));
			}
			if (Vendor(values, 2) != 4318)
			{
				return Fb(L("Không áp dụng (chỉ dành cho NVIDIA CUDA)", "Not applicable (NVIDIA CUDA only)"));
			}
			return Fb(L("Chưa đọc được từ driver", "Could not be read from the driver"));
		}
		case "DriverVer":
		{
			string text49 = Str(values, 0);
			if (text49.Length == 0)
			{
				return Fb(L("Chưa đọc được từ Windows", "Could not be read from Windows"));
			}
			string text50 = Str(values, 2);
			return With((text50.Length > 0) ? (text49 + " - " + text50) : text49, Src(values, 1));
		}
		case "DriverDate":
			if (((values != null && values.Length != 0) ? values[0] : null) is DateTime dateTime)
			{
				return With(dateTime.ToString("dd/MM/yyyy", Ci), Src(values, 1));
			}
			return Fb(L("Chưa đọc được từ Windows", "Could not be read from Windows"));
		case "ArchProcess":
		{
			string text42 = Str(values, 0);
			double? num19 = Num(values, 2);
			bool flag = num19.HasValue && num19.Value > 0.0;
			if (text42.Length == 0 && !flag)
			{
				return Fb(L("Chưa công bố kiến trúc / tiến trình", "Architecture / process not published"));
			}
			string text43 = ((text42.Length > 0) ? text42 : L("Kiến trúc chưa công bố", "Architecture not published"));
			if (flag)
			{
				text43 = text43 + " • " + num19.Value.ToString("0", Ci) + " nm";
			}
			return With(text43, (text42.Length > 0) ? Src(values, 1) : Src(values, 3));
		}
		case "MemBw":
		{
			string text51 = Str(values, 0);
			int num24 = text51.IndexOf('(');
			if (num24 > 0)
			{
				text51 = text51.Substring(0, num24).Trim();
			}
			double? num25 = Num(values, 3);
			double? num26 = Num(values, 5);
			bool flag7 = num25.HasValue && num25.Value > 0.0;
			bool flag8 = num26.HasValue && num26.Value > 0.0;
			if (text51.Length == 0 && !flag7)
			{
				if (!Flag(values, 2))
				{
					return Fb(L("Dùng chung RAM hệ thống", "Shares system RAM"));
				}
				return Fb(L("Loại VRAM tùy SKU - bấm \ud83d\udd0d Google để đối chiếu", "VRAM type depends on SKU - use \ud83d\udd0d Google to verify"));
			}
			string text52;
			if (text51.Length > 0)
			{
				text52 = text51;
			}
			else
			{
				text52 = (Flag(values, 2) ? "VRAM" : L("RAM hệ thống", "System RAM"));
			}
			if (flag8)
			{
				text52 = text52 + " " + num26.Value.ToString("0", Ci) + "-bit";
			}
			if (flag7)
			{
				text52 = text52 + " • " + num25.Value.ToString("0.#", Ci) + " GB/s";
			}
			return With(text52, (text51.Length > 0) ? Src(values, 1) : Src(values, 4));
		}
		case "Media":
		{
			string text44 = Str(values, 0);
			string text45 = Str(values, 1);
			if (text45.Length == 0)
			{
				if (text44.Length <= 0)
				{
					return Fb(L("Bộ giải mã video phần cứng theo driver", "Hardware video decoder per driver"));
				}
				return Fb(L("Phỏng đoán ", "Estimated ") + text44 + L(" (codec theo driver)", " (codecs per driver)"));
			}
			bool flag2 = text45.StartsWith("NVENC", StringComparison.Ordinal) || text45.StartsWith("NVDEC", StringComparison.Ordinal) || text45.StartsWith("Chỉ", StringComparison.Ordinal) || text45.StartsWith("Quick Sync", StringComparison.Ordinal) || text45.StartsWith("Intel Quick Sync", StringComparison.Ordinal) || text45.StartsWith("VCN", StringComparison.Ordinal) || text45.StartsWith("AMD VCN", StringComparison.Ordinal);
			return With((text44.Length > 0 && !flag2) ? (text44 + ": " + text45) : text45, Src(values, 2));
		}
		case "Ai":
		{
			List<string> list = new List<string>();
			list.Add(Flag(values, 0) ? "DirectML ✔ Available" : L("DirectML ✖ Chưa khả dụng", "DirectML ✖ Not available"));
			double? num2 = Num(values, 2);
			if (num2.HasValue && num2.Value > 0.0)
			{
				string text5 = num2.Value.ToString("N0", Ci) + " " + TensorLabel(Vendor(values, 4));
				double? num3 = Num(values, 3);
				if (num3.HasValue && num3.Value > 0.0)
				{
					text5 = text5 + " (Gen " + num3.Value.ToString("0", Ci) + ")";
				}
				list.Add(text5);
			}
			double? num4 = Num(values, 5);
			if (num4.HasValue && num4.Value > 0.0)
			{
				list.Add("~" + num4.Value.ToString("0.#", Ci) + " TOPS INT8");
			}
			return With(string.Join(" • ", list), Src(values, 1));
		}
		case "Driver":
		{
			string text57 = Str(values, 0);
			if (text57.Length == 0)
			{
				return Fb(L("Chưa đọc được từ Windows", "Could not be read from Windows"));
			}
			string text58 = text57;
			object obj = ((values != null && values.Length > 2) ? values[2] : null);
			if (obj is DateTime)
			{
				text58 = text58 + " • " + ((DateTime)obj).ToString("dd/MM/yyyy", Ci);
			}
			return With(text58, Src(values, 1));
		}
		case "DxSm":
		{
			string text29 = Str(values, 0);
			string text30 = Str(values, 2);
			string text31 = Str(values, 3);
			if (text29.Length == 0 && text30.Length == 0 && text31.Length == 0)
			{
				return Fb(L("Chưa dò được Feature Level", "Feature Level not detected"));
			}
			List<string> list4 = new List<string>();
			if (text29.Length > 0)
			{
				list4.Add(((text30.Length > 0) ? text30 : "DirectX") + " FL " + text29);
				string text32 = ShaderModelFromFeatureLevel(text29);
				if (text32.Length > 0)
				{
					list4.Add("SM " + text32);
				}
			}
			else if (text30.Length > 0)
			{
				list4.Add(text30);
			}
			if (text31.Length > 0)
			{
				list4.Add(text31);
			}
			return With(string.Join(" • ", list4), Src(values, 1));
		}
		case "VramTypeCap":
		{
			string text55 = Str(values, 0);
			bool flag9 = Flag(values, 2);
			double? num31 = Num(values, 3);
			double? num32 = Num(values, 4);
			if (text55.Length == 0)
			{
				text55 = (flag9 ? "VRAM" : L("RAM hệ thống dùng chung", "Shared system RAM"));
			}
			string text56 = text55;
			if (flag9 && num31.HasValue && num31.Value > 0.0)
			{
				text56 = text56 + " • " + GpuTabViewModel.FormatGb((ulong)num31.Value);
			}
			else if (!flag9 && num32.HasValue && num32.Value > 0.0)
			{
				text56 = text56 + L(" • cấp phát động tối đa ", " • dynamic up to ") + GpuTabViewModel.FormatGb((ulong)num32.Value);
			}
			return With(text56, Src(values, 1));
		}
		case "Tgp":
		{
			string text26 = Str(values, 0);
			double? num15 = Num(values, 2);
			DataSource dataSource2 = Src(values, 3);
			double? num16 = Num(values, 5);
			string text27 = text26;
			if (num15.HasValue && num15.Value > 0.0 && (dataSource2 == DataSource.HardwareDirect || text27.Length == 0))
			{
				string text28 = ((dataSource2 == DataSource.HardwareDirect) ? L("Máy này: ", "This PC: ") : L("Danh định: ", "Nominal: ")) + num15.Value.ToString("0", Ci) + " W";
				text27 = ((text27.Length > 0) ? (text27 + " • " + text28) : text28);
			}
			else if (num16.HasValue && num16.Value > 0.0 && text27.Length == 0)
			{
				text27 = L("Giới hạn đang áp dụng ~", "Current limit ~") + num16.Value.ToString("0", Ci) + " W";
			}
			if (text27.Length == 0)
			{
				if (!Flag(values, 4))
				{
					return Fb(L("Dùng chung ngân sách điện với CPU (SoC)", "Shares the power budget with the CPU (SoC)"));
				}
				return Fb(L("Theo thiết kế máy - bấm \ud83d\udd0d Google để đối chiếu", "Depends on the PC design - use \ud83d\udd0d Google to verify"));
			}
			return With(text27, (text26.Length > 0) ? Src(values, 1) : dataSource2);
		}
		case "PcieFull":
		{
			string text33 = Str(values, 0);
			string text34 = Str(values, 2);
			string text35 = Str(values, 4);
			if (text33.Length == 0 && text34.Length == 0 && text35.Length == 0)
			{
				if (!Flag(values, 5))
				{
					return Fb(L("SoC Bus nội bộ (không qua khe PCIe)", "Internal SoC bus (no PCIe slot)"));
				}
				return Fb(L("Chưa đọc được liên kết PCIe", "PCIe link could not be read"));
			}
			string text36;
			if (text33.Length > 0)
			{
				text36 = text33;
			}
			else
			{
				text36 = ((text35.Length > 0) ? (L("Tối đa ", "Max ") + text35) : string.Empty);
			}
			if (text34.Length > 0)
			{
				if (text33.Length > 0 && Src(values, 1) == DataSource.DatabaseRef)
				{
					text36 += L(" (phỏng đoán)", " (estimated)");
				}
				text36 = ((text36.Length > 0) ? (text36 + L(" • Đang chạy: ", " • Running: ") + text34) : text34);
			}
			return With(text36, (text34.Length > 0) ? Src(values, 3) : Src(values, 1));
		}
		case "AiTops":
		{
			string text16 = Str(values, 0);
			string text17 = (Flag(values, 2) ? "DirectML ✔" : L("DirectML ✖ chưa khả dụng", "DirectML ✖ not available"));
			if (text16.Length == 0)
			{
				return Fb(L("Hãng chưa công bố AI TOPS • ", "AI TOPS not published • ") + text17);
			}
			return With(text16 + " • " + text17, Src(values, 1));
		}
		case "AiFw":
		{
			string text6 = Str(values, 0);
			if (text6.Length == 0)
			{
				return Fb(L("DirectML • ONNX Runtime (theo driver)", "DirectML • ONNX Runtime (per driver)"));
			}
			if (!Flag(values, 2) && text6.StartsWith("DirectML Available", StringComparison.Ordinal))
			{
				text6 = L("DirectML chưa khả dụng trên máy này", "DirectML not available on this PC") + text6.Substring("DirectML Available".Length);
			}
			return With(text6, Src(values, 1));
		}
		case "Apis":
		{
			string text8 = Str(values, 0);
			string text9 = Str(values, 2);
			string text10 = Str(values, 4);
			string text11 = Str(values, 5);
			string text12 = Str(values, 6);
			string text13 = Str(values, 7);
			List<string> list2 = new List<string>();
			DataSource dataSource = Src(values, 1);
			if (text9.Length > 0)
			{
				list2.Add((text9 == "12_2") ? "DirectX 12 Ultimate (FL 12_2)" : ("DirectX 12 (FL " + text9 + ")"));
				dataSource = Src(values, 3);
			}
			else if (text8.Length > 0)
			{
				list2.Add(text8);
			}
			List<string> list3 = new List<string>();
			if (text10.Length > 0)
			{
				list3.Add(char.IsDigit(text10[0]) ? ("Vulkan " + text10) : text10);
			}
			if (text11.Length > 0)
			{
				list3.Add(char.IsDigit(text11[0]) ? ("OpenGL " + text11) : text11);
			}
			if (text12.Length > 0)
			{
				list3.Add(char.IsDigit(text12[0]) ? ("OpenCL " + text12) : text12);
			}
			if (text13.Length > 0)
			{
				list2.Add(text13);
			}
			if (list2.Count == 0 && list3.Count == 0)
			{
				return Fb(L("DirectX 12 / Vulkan / OpenGL theo driver", "DirectX 12 / Vulkan / OpenGL per driver"));
			}
			if (dataSource == DataSource.DatabaseRef || list2.Count == 0)
			{
				list2.AddRange(list3);
				return With(string.Join(" • ", list2), DataSource.DatabaseRef);
			}
			string text14 = With(string.Join(" • ", list2), dataSource);
			if (list3.Count != 0)
			{
				return text14 + " • " + string.Join(" / ", list3) + L(" (phỏng đoán)", " (estimated)");
			}
			return text14;
		}
		case "Isv":
		{
			string text4 = Str(values, 0);
			if (text4.Length == 0)
			{
				if (!Flag(values, 2))
				{
					return Fb(L("Không thuộc dòng Workstation (không có chứng nhận ISV)", "Not a Workstation card (no ISV certification)"));
				}
				return Fb("Đạt chuẩn tối ưu ISV cho AutoCAD, SolidWorks, Maya, Blender, Adobe Premiere");
			}
			return With(text4, Src(values, 1));
		}
		default:
			return Fb(Missing);
		}
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}

	private static string Fb(string text)
	{
		return "\u200b" + (LanguageManager.IsEnglish ? LanguageManager.Translate(text, toEnglish: true) : text);
	}

	private static string With(string text, DataSource src)
	{
		return GpuTabViewModel.WithBadge(LanguageManager.IsEnglish ? LanguageManager.Translate(text, toEnglish: true) : text, src);
	}

	private static string Str(object[] v, int i)
	{
		if (v == null || i >= v.Length || v[i] == null || v[i] == DependencyProperty.UnsetValue)
		{
			return string.Empty;
		}
		string text = System.Convert.ToString(v[i], Ci);
		if (!string.IsNullOrWhiteSpace(text))
		{
			return text.Trim();
		}
		return string.Empty;
	}

	private static double? Num(object[] v, int i)
	{
		if (v == null || i >= v.Length || v[i] == null || v[i] == DependencyProperty.UnsetValue)
		{
			return null;
		}
		try
		{
			if (v[i] is IConvertible)
			{
				return System.Convert.ToDouble(v[i], Ci);
			}
		}
		catch (FormatException ex)
		{
			Diag.Silent("GpuDashboardCard.Catch", ex);
		}
		catch (InvalidCastException ex2)
		{
			Diag.Silent("GpuDashboardCard.Catch", ex2);
		}
		catch (OverflowException ex3)
		{
			Diag.Silent("GpuDashboardCard.Catch", ex3);
		}
		return null;
	}

	private static bool Flag(object[] v, int i)
	{
		if (v != null && i < v.Length && v[i] is bool)
		{
			return (bool)v[i];
		}
		return false;
	}

	private static uint Vendor(object[] v, int i)
	{
		double? num = Num(v, i);
		if (!num.HasValue || !(num.Value >= 0.0))
		{
			return 0u;
		}
		return (uint)num.Value;
	}

	private static DataSource Src(object[] v, int i)
	{
		if (v != null && i < v.Length && v[i] is DataSource)
		{
			return (DataSource)v[i];
		}
		return DataSource.Unknown;
	}

	private static string ShaderUnitByVendor(uint vendor)
	{
		return vendor switch
		{
			4318u => "CUDA Cores", 
			4098u => "Stream Processors", 
			32902u => "EUs / Shaders", 
			_ => "Shader Units", 
		};
	}

	private static string TensorLabel(uint vendor)
	{
		return vendor switch
		{
			4098u => "AI Accelerators", 
			32902u => "XMX Engines", 
			_ => "Tensor Cores", 
		};
	}

	private static string RayTracingLabel(uint vendor)
	{
		return vendor switch
		{
			4098u => "Ray Accelerators", 
			32902u => "RT Units", 
			_ => "RT Cores", 
		};
	}

	private static string ShaderModelFromFeatureLevel(string fl)
	{
		if (string.IsNullOrEmpty(fl))
		{
			return string.Empty;
		}
		switch (fl.Trim().Replace('.', '_'))
		{
		case "12_2":
			return "6.6+";
		case "12_1":
		case "12_0":
			return "6.5+";
		case "11_1":
		case "11_0":
			return "5.1";
		case "10_1":
		case "10_0":
			return "4.x";
		default:
			return string.Empty;
		}
	}
}
