using System;
using System.Globalization;
using System.Text;
using System.Windows;
using SysInfoWpf.Services;

namespace SysInfoWpf;

internal static class GpuMeaning
{
	private static CultureInfo Ci => LanguageManager.Culture;

	private static string L(string vi, string en)
	{
		return GpuHelpText.L(vi, en);
	}

	private static string N0(double v)
	{
		return v.ToString("N0", Ci);
	}

	private static string N1(double v)
	{
		return v.ToString("0.#", Ci);
	}

	public static string Build(string key, FrameworkElement target)
	{
		if (target == null)
		{
			return string.Empty;
		}
		switch (key)
		{
		case "temp":
		case "load":
		case "vramuse":
		case "clock":
			return string.Empty;
		default:
		{
			GpuInfo gpuInfo = ((target.DataContext is GpuTabViewModel gpuTabViewModel) ? gpuTabViewModel.Gpu : null);
			if (gpuInfo == null)
			{
				return string.Empty;
			}
			bool isDedicatedGpu = gpuInfo.IsDedicatedGpu;
			switch (key)
			{
			case "shaders":
			{
				int num2 = ((gpuInfo.ShadersCount.HasValue && gpuInfo.ShadersCount.Value > 0) ? gpuInfo.ShadersCount.Value : (gpuInfo.CudaCoresCount.HasValue ? gpuInfo.CudaCoresCount.Value : 0));
				if (num2 <= 0)
				{
					if (!isDedicatedGpu)
					{
						return L("Card tích hợp có số nhân vừa đủ cho nhu cầu hằng ngày: văn phòng, xem phim, học online.", "Integrated graphics have just enough cores for everyday needs: office work, movies and online classes.");
					}
					return L("Hãng chưa công bố số nhân của dòng này, nhưng là card rời nên thường mạnh hơn card tích hợp cùng đời.", "The maker has not published the core count for this model, but as a separate card it is usually stronger than integrated graphics of the same era.");
				}
				return string.Concat(str1: (num2 <= 384) ? L("đủ sức chạy mượt các tác vụ học tập, văn phòng, xem phim 4K và chơi game nhẹ (Liên Minh, Dota 2).", "handles study, office work and 4K movies smoothly, plus light games (League of Legends, Dota 2).") : ((num2 <= 1024) ? L("chơi tốt game Full HD mức thấp - trung bình, xem phim 4K mượt; dựng video và render còn chậm.", "plays Full HD games at low - medium settings and 4K movies smoothly; video editing and rendering are still slow.") : ((num2 <= 2560) ? L("chơi tốt game Full HD mức trung bình - cao; dựng video và làm đồ họa dự án nhỏ vẫn ổn.", "plays Full HD games at medium - high settings well; video editing and small graphics projects are fine.") : ((num2 > 5120) ? L("chơi game 2K tối đa, nhiều game 4K; render và AI rất nhanh.", "plays 2K games maxed out and many 4K games; rendering and AI are very fast.") : L("chơi game Full HD tối đa, nhiều game 2K; dựng video và render nhanh.", "plays Full HD games maxed out and many 2K games; video editing and rendering are fast.")))), str0: L("Với " + N0(num2) + " nhân, card ", "With " + N0(num2) + " cores, the card "));
			}
			case "tmurop":
			{
				int num4 = (gpuInfo.TmusCount.HasValue ? gpuInfo.TmusCount.Value : 0);
				int num5 = (gpuInfo.RopsCount.HasValue ? gpuInfo.RopsCount.Value : 0);
				if (num4 > 0 || num5 > 0)
				{
					return string.Concat(str1: (num5 <= 0) ? L("quyết định tốc độ \"phủ màu\" 3D của card.", "sets how fast the card can \"paint\" 3D surfaces.") : ((num5 <= 8) ? L("vừa đủ để bạn làm việc và xem phim Full HD mượt; nếu chơi game nặng trên màn hình 2K/4K sẽ bị đuối hình.", "is just enough for smooth work and Full HD movies; heavy games on a 2K/4K screen will struggle.") : ((num5 <= 16) ? L("tốt cho màn hình Full HD; lên 2K bắt đầu hụt hơi, 4K sẽ giật.", "is good for a Full HD screen; 2K starts to strain it and 4K will stutter.") : ((num5 <= 32) ? L("thoải mái ở Full HD và chơi tốt ở 2K; 4K cần giảm chất lượng hình.", "is comfortable at Full HD and good at 2K; 4K needs lower picture quality.") : ((num5 > 64) ? L("dư sức cho màn hình 4K.", "is more than enough for a 4K screen.") : L("đáp ứng tốt 2K và chơi được 4K ở mức trung bình - cao.", "handles 2K well and 4K at medium - high settings."))))), str0: (num4 > 0 && num5 > 0) ? L("Mức " + N0(num4) + " TMU / " + N0(num5) + " ROP ", "A level of " + N0(num4) + " TMUs / " + N0(num5) + " ROPs ") : ((num4 > 0) ? L("Mức " + N0(num4) + " TMU ", "A level of " + N0(num4) + " TMUs ") : L("Mức " + N0(num5) + " ROP ", "A level of " + N0(num5) + " ROPs ")));
				}
				return L("Hãng không công bố TMU / ROP cho dòng này, nên chưa đánh giá được máy hợp với độ phân giải nào.", "The maker does not publish TMU / ROP for this model, so the best screen resolution cannot be judged from them.");
			}
			case "fp32":
			{
				double num15 = (gpuInfo.Fp32Tflops.HasValue ? gpuInfo.Fp32Tflops.Value : 0.0);
				if (num15 <= 0.0)
				{
					return L("Hãng chưa công bố sức mạnh tính toán của dòng này nên chưa quy ra mức chơi game / làm đồ họa.", "The maker has not published the computing power of this model, so it cannot be translated into gaming / graphics level.");
				}
				string text17 = num15.ToString("0.##", Ci);
				return string.Concat(str1: (num15 < 2.0) ? L("là sức mạnh tiêu chuẩn của dòng laptop mỏng nhẹ, tối ưu để máy mát và tiết kiệm pin.", "is the standard power of thin-and-light laptops, tuned to keep the PC cool and save battery.") : ((num15 < 6.0) ? L("đủ chơi tốt game nhẹ ở Full HD và xem phim 4K rất mượt; làm đồ họa nặng sẽ chậm.", "is enough for light games at Full HD and very smooth 4K movies; heavy graphics work will be slow.") : ((num15 < 13.0) ? L("chơi được game Full HD mức cao; dựng video và làm đồ họa vừa phải vẫn ổn.", "plays Full HD games at high settings; moderate video editing and graphics work are fine.") : ((!(num15 < 25.0)) ? L("thuộc hạng cao: chơi game 4K, làm đồ họa nặng và chạy AI rất nhanh.", "is high-end: 4K gaming, heavy graphics work and very fast AI.") : L("chơi game 2K mức cao, dựng và xuất video nhanh, làm 3D thoải mái.", "plays 2K games at high settings, edits and exports video fast and handles 3D work comfortably.")))), str0: L("Mức " + text17 + " TFLOPS ", "A level of " + text17 + " TFLOPS "));
			}
			case "arch":
			{
				int num10 = (gpuInfo.ProcessNm.HasValue ? gpuInfo.ProcessNm.Value : 0);
				string text8 = (string.IsNullOrEmpty(gpuInfo.Architecture) ? string.Empty : gpuInfo.Architecture);
				if (num10 <= 0 && text8.Length == 0)
				{
					return string.Empty;
				}
				string text9 = ((text8.Length > 0) ? L("Kiến trúc " + text8 + ". ", text8 + " architecture. ") : string.Empty);
				if (num10 <= 0)
				{
					return text9;
				}
				string text10;
				if (num10 <= 5)
				{
					text10 = L("Tiến trình " + num10 + " nm thuộc hàng tiên tiến nhất: chip mát, tiết kiệm điện, pin laptop trụ lâu.", "The " + num10 + " nm node is among the most advanced: a cool, efficient chip that is kind to laptop battery.");
				}
				else if (num10 <= 8)
				{
					text10 = L("Tiến trình " + num10 + " nm khá hiện đại: cân bằng tốt giữa hiệu năng và điện năng.", "The " + num10 + " nm node is fairly modern: a good balance of performance and power.");
				}
				else
				{
					text10 = ((num10 > 14) ? L("Tiến trình " + num10 + " nm khá cũ: chip nóng và tốn điện hơn so với đời mới.", "The " + num10 + " nm node is quite old: the chip runs hotter and draws more power than modern ones.") : L("Tiến trình " + num10 + " nm thuộc thế hệ trước: chạy ổn nhưng nóng và tốn điện hơn chip mới.", "The " + num10 + " nm node is from an earlier generation: works fine but runs hotter and draws more power than newer chips."));
				}
				return text9 + text10;
			}
			case "clocks":
			{
				double num13 = (gpuInfo.BaseClockMhz.HasValue ? gpuInfo.BaseClockMhz.Value : 0.0);
				double num14 = (gpuInfo.BoostClockMhz.HasValue ? gpuInfo.BoostClockMhz.Value : 0.0);
				if (num13 <= 0.0 && num14 <= 0.0)
				{
					return string.Empty;
				}
				if (num13 > 0.0 && num14 > num13)
				{
					return L("Khi đọc báo, máy chạy chậm (" + N0(num13) + " MHz) để tiết kiệm pin; khi chạy tác vụ nặng máy tự động tăng tốc lên " + N0(num14) + " MHz để xử lý nhanh nhất. Nếu máy quá nóng hoặc thiếu điện, tốc độ sẽ thấp hơn mức này.", "When you read the news, the PC runs slowly (" + N0(num13) + " MHz) to save battery; under heavy work it speeds up by itself to " + N0(num14) + " MHz for the fastest processing. If the PC is too hot or short of power, the speed stays lower.");
				}
				double v = ((num14 > 0.0) ? num14 : num13);
				return L("Tốc độ tham chiếu khoảng " + N0(v) + " MHz. Card tự tăng giảm liên tục theo mức việc, độ nóng và nguồn điện.", "Reference speed is about " + N0(v) + " MHz. The card keeps raising and lowering it according to workload, heat and power.");
			}
			case "bus":
			{
				string text23 = gpuInfo.PcieLinkCurrent ?? string.Empty;
				string text24 = gpuInfo.PcieLinkMax ?? string.Empty;
				if (!isDedicatedGpu)
				{
					return L("Card tích hợp nằm ngay trong chip chính của máy nên không cần khe cắm, dữ liệu đi rất nhanh; bù lại card dùng chung RAM và điện với CPU.", "Integrated graphics sit inside the PC's main chip, so no slot is needed and data moves very fast; in return the card shares RAM and power with the CPU.");
				}
				if (text23.Length == 0 && text24.Length == 0)
				{
					return L("Chưa đọc được đường truyền của card rời này.", "The data connection of this separate card could not be read.");
				}
				if (text23.Length > 0 && text24.Length > 0 && !string.Equals(text23, text24, StringComparison.OrdinalIgnoreCase))
				{
					return L("Card đang chạy ở " + text23 + ", thấp hơn mức tối đa " + text24 + ". Thường là bình thường: lúc rảnh card tự thu hẹp đường truyền để tiết kiệm điện, khi chơi game sẽ tự mở rộng lại.", "The card currently runs at " + text23 + ", below its maximum " + text24 + ". This is usually normal: when idle the card narrows the road to save power and widens it again in games.");
				}
				return L("Card rời kết nối " + ((text23.Length > 0) ? text23 : text24) + " với CPU: đủ rộng cho game, render và AI.", "The separate card connects at " + ((text23.Length > 0) ? text23 : text24) + " to the CPU: wide enough for games, rendering and AI.");
			}
			case "tdp":
			{
				double num3;
				if (gpuInfo.TdpWatts.HasValue && gpuInfo.TdpWatts.Value > 0.0)
				{
					num3 = gpuInfo.TdpWatts.Value;
				}
				else
				{
					num3 = (gpuInfo.PowerManagementLimitWatts.HasValue ? gpuInfo.PowerManagementLimitWatts.Value : 0.0);
				}
				if (num3 <= 0.0)
				{
					if (!isDedicatedGpu)
					{
						return L("Card tích hợp dùng chung ngân sách điện với CPU nên không có TDP riêng.", "Integrated graphics share the CPU's power budget, so there is no separate TDP.");
					}
					return string.Empty;
				}
				return string.Concat(str1: (num3 <= 15.0) ? L("Mức rất tiết kiệm: kiểu máy mỏng nhẹ, pin trâu, ít nóng.", "Very frugal: typical of thin-and-light laptops with long battery life and little heat.") : ((num3 <= 50.0) ? L("Mức vừa phải: laptop văn phòng mạnh hoặc laptop gaming mỏng.", "Moderate: a strong office laptop or a slim gaming laptop.") : ((!(num3 <= 100.0)) ? L("Mức rất cao: card để bàn hiệu năng cao, cần nguồn và tản nhiệt mạnh.", "Very high: a high-performance desktop card needing a strong PSU and cooling.") : L("Mức cao: laptop gaming hoặc card để bàn tầm trung; cần tản nhiệt tốt và sạc công suất lớn.", "High: a gaming laptop or mid-range desktop card; needs good cooling and a high-wattage charger."))), str0: L(N1(num3) + " W. ", N1(num3) + " W. "));
			}
			case "transistors":
			{
				double num12 = (gpuInfo.TransistorsMillion.HasValue ? gpuInfo.TransistorsMillion.Value : 0.0);
				if (num12 <= 0.0)
				{
					return string.Empty;
				}
				string text12 = ((num12 >= 1000.0) ? (N1(num12 / 1000.0) + L(" tỷ", " billion")) : (N0(num12) + L(" triệu", " million")));
				string text13 = L("Chip có khoảng " + text12 + " bóng bán dẫn. ", "The chip holds about " + text12 + " transistors. ");
				string text14;
				if (num12 >= 20000.0)
				{
					text14 = L("Đây là chip lớn, dành cho card hiệu năng cao.", "This is a large chip built for high-performance cards.");
				}
				else
				{
					text14 = ((num12 >= 5000.0) ? L("Quy mô tầm trung, đủ cho game Full HD - 2K.", "Mid-range scale, enough for Full HD - 2K gaming.") : L("Quy mô nhỏ gọn, hợp card tiết kiệm điện hoặc tích hợp.", "Compact scale, suited to power-saving or integrated graphics."));
				}
				return text13 + text14;
			}
			case "memtype":
			{
				string text20 = gpuInfo.MemoryType ?? string.Empty;
				int num16 = text20.IndexOf('(');
				if (num16 > 0)
				{
					text20 = text20.Substring(0, num16).Trim();
				}
				string text21 = ((gpuInfo.BandwidthGbps.HasValue && gpuInfo.BandwidthGbps.Value > 0.0) ? L(" Tốc độ truyền khoảng " + N0(gpuInfo.BandwidthGbps.Value) + " GB/s: đường càng rộng thì card càng ít bị nghẽn.", " Transfer speed is about " + N0(gpuInfo.BandwidthGbps.Value) + " GB/s: the wider the road, the less the card gets jammed.") : string.Empty);
				if (isDedicatedGpu)
				{
					string text22 = ((text20.Length > 0) ? text20 : "VRAM");
					return L("Card có bộ nhớ riêng (" + text22 + "), không lấy bớt RAM của máy." + text21, "The card has its own memory (" + text22 + "), so it does not take RAM away from the PC." + text21);
				}
				return L("Card tích hợp \"mượn tạm\" RAM của máy nên RAM chạy 2 thanh song song sẽ giúp hình ảnh mượt hơn, nhưng RAM còn lại cho Windows sẽ ít đi." + text21, "Integrated graphics \"borrow\" the PC's RAM, so two RAM sticks working together make the picture smoother, but less RAM is left for Windows." + text21);
			}
			case "vramcap":
			{
				if (isDedicatedGpu)
				{
					double num7 = (double)gpuInfo.DedicatedMemoryTotalBytes / 1073741824.0;
					if (num7 <= 0.0)
					{
						return string.Empty;
					}
					return string.Concat(str1: (num7 <= 4.5) ? L("Đủ cho game Full HD mức thấp - trung bình và đồ họa nhẹ; game đời mới có thể bị thiếu bộ nhớ.", "Enough for Full HD games at low - medium and light graphics; newer games may run short.") : ((num7 <= 8.5) ? L("Đủ cho game Full HD mức cao và đa số game 2K; dựng video, AI ở mức vừa phải.", "Enough for Full HD games at high settings and most 2K games; moderate video editing and AI.") : ((!(num7 <= 12.5)) ? L("Dư dả cho 4K, hình siêu nét, dựng video nặng và AI lớn.", "Ample for 4K, ultra-sharp pictures, heavy video editing and big AI models.") : L("Thoải mái cho 2K mức cao, 4K mức vừa; dựng video ổn.", "Comfortable for 2K at high settings and 4K at medium; video editing is fine."))), str0: L("Card có " + N1(num7) + " GB bộ nhớ riêng. ", "The card has " + N1(num7) + " GB of its own memory. "));
				}
				double num8 = (double)gpuInfo.SharedMemoryTotalBytes / 1073741824.0;
				if (num8 <= 0.0)
				{
					return string.Empty;
				}
				double num9 = gpuInfo.DedicatedMemoryTotalBytes;
				string text7 = ((num9 >= 1073741824.0) ? (N1(num9 / 1073741824.0) + " GB") : (N0(num9 / 1048576.0) + " MB"));
				if (num9 > 0.0)
				{
					return L("Máy giữ sẵn " + text7 + " để màn hình luôn sáng rõ; khi bạn làm việc nặng, card được mượn thêm tới " + N1(num8) + " GB RAM để không bị tràn bộ nhớ.", "The PC keeps " + text7 + " ready so the screen always stays bright and clear; under heavy work the card can borrow up to " + N1(num8) + " GB more RAM so it does not run out of memory.");
				}
				return L("Khi cần, card được mượn tới " + N1(num8) + " GB RAM của máy để không bị tràn bộ nhớ.", "When needed, the card can borrow up to " + N1(num8) + " GB of the PC's RAM so it does not run out of memory.");
			}
			case "video":
			{
				string text2 = gpuInfo.VideoCodecsSupported ?? string.Empty;
				string text3 = gpuInfo.VideoEngineName ?? string.Empty;
				if (text2.Length == 0 && text3.Length == 0)
				{
					return string.Empty;
				}
				string text4 = text2.ToUpperInvariant();
				bool flag = text4.Contains("AV1");
				bool flag2 = text4.Contains("HEVC") || text4.Contains("H.265") || text4.Contains("H265");
				string text5 = ((text3.Length > 0) ? L("Bộ tăng tốc: " + text3 + ". ", "Booster: " + text3 + ". ") : string.Empty);
				if (flag | flag2)
				{
					return text5 + L("Giúp xem YouTube 4K/8K và dựng video mượt mà, máy chạy êm và quạt không kêu to.", "Helps you watch 4K/8K YouTube and edit video smoothly, with the PC running quietly and the fan staying calm.");
				}
				return text5 + L("Các định dạng video không nằm trong danh sách hỗ trợ sẽ do CPU xử lý, khiến máy nóng và tốn pin hơn.", "Video formats that are not on the supported list are handled by the CPU, making the PC hotter and draining the battery faster.");
			}
			case "ai":
			{
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.Append(gpuInfo.DirectMlAvailable ? L("Giúp máy tự động tách nền video, lọc tạp âm micro và làm nét ảnh cực nhanh mà không làm nóng CPU. ", "Lets the PC remove video backgrounds, filter microphone noise and sharpen photos extremely fast without heating up the CPU. ") : L("Chưa dùng được: các việc AI sẽ do CPU làm nên chậm và nóng hơn. ", "Not available yet: AI jobs fall back to the CPU and run slower and hotter. "));
				if (gpuInfo.TensorCoresCount.HasValue && gpuInfo.TensorCoresCount.Value > 0)
				{
					stringBuilder.Append(L("Card có " + N0(gpuInfo.TensorCoresCount.Value) + " nhân AI chuyên dụng nên các việc AI nhanh hơn rõ rệt. ", "The card has " + N0(gpuInfo.TensorCoresCount.Value) + " dedicated AI cores, so AI jobs run noticeably faster. "));
				}
				if (gpuInfo.EstimatedInt8DenseTops.HasValue && gpuInfo.EstimatedInt8DenseTops.Value > 0.0)
				{
					stringBuilder.Append(L("Sức mạnh AI ước tính khoảng " + N1(gpuInfo.EstimatedInt8DenseTops.Value) + " nghìn tỷ phép tính mỗi giây.", "Estimated AI power is about " + N1(gpuInfo.EstimatedInt8DenseTops.Value) + " trillion calculations per second."));
				}
				return stringBuilder.ToString().Trim();
			}
			case "driver":
			{
				if (string.IsNullOrEmpty(gpuInfo.DriverVersion))
				{
					return string.Empty;
				}
				string text = L("Phiên bản " + gpuInfo.DriverVersion + ". ", "Version " + gpuInfo.DriverVersion + ". ");
				if (gpuInfo.DriverDate.HasValue)
				{
					double num = (DateTime.Now - gpuInfo.DriverDate.Value).TotalDays / 30.4;
					if (num < 0.0)
					{
						num = 0.0;
					}
					if (num <= 6.0)
					{
						text += L("Driver còn mới (khoảng " + N0(num) + " tháng tuổi): đang ở trạng thái tốt.", "The driver is recent (about " + N0(num) + " months old): in good shape.");
					}
					else
					{
						text = ((!(num <= 18.0)) ? (text + L("Driver đã " + N0(num) + " tháng tuổi: nên cập nhật bản mới từ trang NVIDIA / AMD / Intel hoặc trang của hãng máy để có bản sửa lỗi và vá bảo mật.", "The driver is " + N0(num) + " months old: consider updating from the NVIDIA / AMD / Intel or PC maker's site for bug fixes and security patches.")) : (text + L("Driver khoảng " + N0(num) + " tháng tuổi: vẫn ổn, nhưng có thể có bản mới tối ưu hơn cho game mới.", "The driver is about " + N0(num) + " months old: still fine, but a newer one may be better optimized for new games.")));
					}
				}
				return text;
			}
			case "directx":
			{
				string text18 = (gpuInfo.DirectXFeatureLevel ?? string.Empty).Trim().Replace('.', '_');
				if (text18.Length == 0)
				{
					return string.Empty;
				}
				string text19;
				switch (text18)
				{
				case "12_2":
					text19 = L("Mức cao nhất hiện nay: chạy được mọi game mới, kể cả hiệu ứng ánh sáng chân thực.", "The highest level today: runs every new game, including lifelike lighting effects.");
					break;
				case "12_1":
				case "12_0":
					text19 = L("Chạy tốt hầu hết game hiện nay; vài hiệu ứng mới nhất có thể không có.", "Runs nearly all current games well; a few of the newest effects may be missing.");
					break;
				default:
					text19 = ((!text18.StartsWith("11", StringComparison.Ordinal)) ? L("Mức rất cũ, không hợp với game và phần mềm đồ họa hiện đại.", "Very old level, unsuited to modern games and graphics software.") : L("Mức cũ: nhiều game đời mới sẽ không chạy hoặc chạy kém.", "Old level: many newer games will not run or will run poorly."));
					break;
				}
				return L("Mức hỗ trợ " + text18 + ". ", "Support level " + text18 + ". ") + text19;
			}
			case "raytracing":
			{
				if (!gpuInfo.RayTracingCoresCount.HasValue)
				{
					return string.Empty;
				}
				int value = gpuInfo.RayTracingCoresCount.Value;
				if (value <= 0)
				{
					return L("Card không có nhân Ray Tracing riêng: bật Ray Tracing trong game sẽ rất giật. Cứ tắt tùy chọn này, game vẫn đẹp.", "This card has no dedicated Ray Tracing cores: switching Ray Tracing on in games will be very choppy. Leave it off - games still look good.");
				}
				return L("Có " + N0(value) + " nhân Ray Tracing: có thể bật hiệu ứng ánh sáng - phản chiếu thực tế trong game hỗ trợ; kết hợp DLSS / FSR để giữ khung hình cao.", "It has " + N0(value) + " Ray Tracing cores: realistic lighting and reflections can be switched on in supported games; combine with DLSS / FSR to keep frame rates high.");
			}
			case "cuda":
			{
				string text15 = gpuInfo.CudaComputeCapability ?? string.Empty;
				if (text15.Length == 0)
				{
					return string.Empty;
				}
				return L("Phiên bản " + text15 + ": phần mềm đồ họa, render (Blender, Premiere, DaVinci) và AI dùng CUDA sẽ tận dụng được card này. Số càng cao, hỗ trợ càng nhiều tính năng mới.", "Version " + text15 + ": rendering / graphics software (Blender, Premiere, DaVinci) and AI that use CUDA can take advantage of this card. The higher the number, the more new features are supported.");
			}
			case "load":
			{
				if (gpuInfo.GpuLoadPercentageSource == DataSource.Unknown)
				{
					return string.Empty;
				}
				double gpuLoadPercentage = gpuInfo.GpuLoadPercentage;
				return string.Concat(str1: (gpuLoadPercentage < 10.0) ? L("Card đang rảnh - máy ở trạng thái nghỉ hoặc làm việc văn phòng.", "The card is idle - the PC is resting or doing office work.") : ((gpuLoadPercentage < 60.0) ? L("Tải vừa phải - đang xem video, duyệt web nặng hoặc game nhẹ.", "Moderate load - watching video, heavy browsing or a light game.") : ((!(gpuLoadPercentage < 95.0)) ? L("Card đang chạy hết công suất.", "The card is running flat out.") : L("Tải cao - đang chơi game hoặc render; còn dư chút sức.", "High load - gaming or rendering, with a little headroom left."))), str0: L("Hiện tại " + N0(gpuLoadPercentage) + "%. ", "Right now " + N0(gpuLoadPercentage) + "%. "));
			}
			case "vramuse":
				if (isDedicatedGpu)
				{
					if (gpuInfo.DedicatedMemoryTotalBytes == 0L || gpuInfo.DedicatedMemoryUsedBytesSource == DataSource.Unknown)
					{
						return string.Empty;
					}
					double num11 = 100.0 * (double)gpuInfo.DedicatedMemoryUsedBytes / (double)gpuInfo.DedicatedMemoryTotalBytes;
					string text11;
					if (num11 >= 90.0)
					{
						text11 = L("Gần đầy: game dễ giật hoặc phải mượn RAM máy. Hạ chất lượng vân bề mặt hoặc độ phân giải.", "Nearly full: games may stutter or borrow system RAM. Lower texture quality or resolution.");
					}
					else
					{
						text11 = ((num11 >= 60.0) ? L("Mức dùng khá cao nhưng còn an toàn.", "Fairly high but still safe.") : L("Còn nhiều chỗ trống cho game và phần mềm đồ họa.", "Plenty of room left for games and graphics software."));
					}
					return L("Đang dùng " + N0(num11) + "% VRAM. ", N0(num11) + "% of VRAM in use. ") + text11;
				}
				return L("Card tích hợp lấy bộ nhớ từ RAM máy theo nhu cầu, nên số này thể hiện RAM đang được mượn - không có VRAM riêng để \"hết\".", "Integrated graphics take memory from system RAM on demand, so this shows borrowed RAM - there is no private VRAM to \"run out\" of.");
			case "temp":
			{
				if (!gpuInfo.GpuTemperatureC.HasValue)
				{
					return string.Empty;
				}
				double value2 = gpuInfo.GpuTemperatureC.Value;
				if (!gpuInfo.IsSocShared)
				{
					return string.Concat(str1: (value2 < 65.0) ? L("Mát - an toàn tuyệt đối, tản nhiệt đang làm việc tốt.", "Cool - perfectly safe, the cooling is doing its job.") : ((!(value2 <= 80.0)) ? L("Nóng - card có thể tự giảm xung gây tụt FPS. Hãy vệ sinh quạt, kê cao máy, kiểm tra keo tản nhiệt.", "Hot - the card may throttle and lose FPS. Clean the fans, raise the laptop, check the thermal paste.") : L("Ấm - bình thường khi chơi game / render.", "Warm - normal while gaming / rendering.")), str0: L("Hiện tại " + N0(value2) + " °C. ", "Right now " + N0(value2) + " °C. "));
				}
				return string.Concat(str1: (value2 < 70.0) ? L("Rất mát - cả khối chip đang chạy nhẹ nhàng.", "Very cool - the whole chip is running easy.") : ((value2 <= 85.0) ? L("Ấm bình thường khi xem video hoặc làm đồ họa nhẹ.", "A normal warm level for video or light graphics work.") : ((!(value2 <= 90.0)) ? L("Rất nóng - đã gần ngưỡng bảo vệ của chip, máy có thể hạ xung. Hãy vệ sinh quạt, kê cao máy, kiểm tra keo tản nhiệt.", "Very hot - close to the chip's protection threshold, so the PC may lower its clocks. Clean the fans, raise the laptop, check the thermal paste.") : L("Khá nóng - nên theo dõi quạt và độ thông thoáng của máy.", "Fairly hot - keep an eye on the fan and the PC's airflow."))), str0: L("Hiện tại " + N0(value2) + " °C (nhiệt độ chung CPU / SoC). ", "Right now " + N0(value2) + " °C (shared CPU / SoC temperature). "));
			}
			case "clock":
			{
				if (!gpuInfo.GraphicsClockMhz.HasValue || gpuInfo.GraphicsClockMhz.Value <= 0.0)
				{
					return string.Empty;
				}
				double value3 = gpuInfo.GraphicsClockMhz.Value;
				double num18 = (gpuInfo.BoostClockMhz.HasValue ? gpuInfo.BoostClockMhz.Value : 0.0);
				return string.Concat(str1: (num18 > 0.0 && value3 >= num18 * 0.9) ? L("Đang gần mức Boost tối đa - card đang được dùng hết sức.", "Near the maximum Boost - the card is being pushed hard.") : ((!(num18 > 0.0) || !(value3 < num18 * 0.4)) ? L("Card đang tự điều chỉnh nhịp theo tải.", "The card is adjusting its speed to the load.") : L("Đang ở nhịp thấp để tiết kiệm điện - máy rảnh việc.", "Running at a low rate to save power - the PC is not busy.")), str0: L("Hiện tại " + N0(value3) + " MHz. ", "Right now " + N0(value3) + " MHz. "));
			}
			case "type":
				if (!isDedicatedGpu)
				{
					return L("Máy bạn dùng card TÍCH HỢP: hợp văn phòng, xem phim 4K, học online, game nhẹ.", "Your PC uses INTEGRATED graphics: fine for office work, 4K movies, online classes and light games.");
				}
				return L("Máy bạn có card RỜI: dùng cho game, render, đồ họa nặng. Khi làm việc nhẹ, Windows có thể chuyển sang card tích hợp để tiết kiệm pin.", "Your PC has a DISCRETE card for gaming, rendering and heavy graphics. For light work Windows may switch to the integrated GPU to save battery.");
			case "tensor":
			{
				int num17 = (gpuInfo.TensorCoresCount.HasValue ? gpuInfo.TensorCoresCount.Value : (-1));
				if (num17 == 0 || (num17 < 0 && !gpuInfo.DirectMlAvailable))
				{
					return L("Card không có nhân AI riêng: các tính năng AI (làm nét ảnh, lọc ồn, xóa phông) sẽ chạy bằng nhân thường hoặc NPU của CPU, chậm hơn và tốn điện hơn.", "No dedicated AI cores: AI features (upscaling, noise removal, background blur) run on regular cores or the CPU's NPU, slower and more power-hungry.");
				}
				if (num17 < 0)
				{
					return L("Hãng chưa công bố số nhân AI cho dòng này; AI vẫn chạy qua DirectML trên nhân đồ họa thường.", "The maker has not published AI core counts for this model; AI still runs via DirectML on regular graphics cores.");
				}
				string text25 = ((gpuInfo.TensorCoreGen.HasValue && gpuInfo.TensorCoreGen.Value > 0) ? (" (Gen " + gpuInfo.TensorCoreGen.Value.ToString(CultureInfo.InvariantCulture) + ")") : string.Empty);
				return string.Concat(str1: (gpuInfo.TensorCoreGen.HasValue && gpuInfo.TensorCoreGen.Value >= 4) ? L("hỗ trợ DLSS 3 Frame Generation / FP8 - chạy AI tạo ảnh và mô hình ngôn ngữ nhỏ rất tốt.", "supports DLSS 3 Frame Generation / FP8 - great for image-generating AI and small language models.") : ((num17 < 100) ? L("đủ cho DLSS / XeSS, lọc ồn micro, xóa phông camera; AI tạo ảnh chạy được nhưng chậm.", "enough for DLSS / XeSS, mic noise removal and background blur; image-generating AI works but slowly.") : L("đủ mạnh cho DLSS / XeSS, AI tạo ảnh (Stable Diffusion) và dựng video có AI.", "strong enough for DLSS / XeSS, image-generating AI (Stable Diffusion) and AI-assisted video editing.")), str0: L(N0(num17) + " nhân AI" + text25 + ": ", N0(num17) + " AI cores" + text25 + ": "));
			}
			case "membw":
			{
				double num6 = (gpuInfo.BandwidthGbps.HasValue ? gpuInfo.BandwidthGbps.Value : 0.0);
				if (!isDedicatedGpu)
				{
					return L("Card tích hợp dùng chung đường truyền với RAM hệ thống - lắp RAM kênh đôi (2 thanh) sẽ giúp card mạnh hơn đáng kể.", "Integrated graphics share the system RAM bus - running dual-channel RAM (2 sticks) makes the GPU noticeably faster.");
				}
				if (num6 <= 0.0)
				{
					return string.Empty;
				}
				return string.Concat(str2: (num6 < 150.0) ? L("Mức cơ bản: đủ cho game eSports và đồ họa 2D; game nặng ở 2K sẽ bị nghẽn bộ nhớ.", "Basic: fine for eSports games and 2D work; heavy games at 2K will be memory-limited.") : ((num6 < 300.0) ? L("Mức khá: chơi tốt Full HD, dựng video 4K ổn.", "Decent: good for Full HD gaming and 4K video editing.") : ((!(num6 < 600.0)) ? L("Mức rất cao: 4K, mô hình AI lớn và cảnh 3D nặng đều thoải mái.", "Very high: 4K, large AI models and heavy 3D scenes are all comfortable.") : L("Mức cao: chơi 2K mượt, render 3D và AI nhanh.", "High: smooth 2K gaming, fast 3D rendering and AI."))), str0: N1(num6), str1: " GB/s. ");
			}
			case "ecc":
			{
				string text26 = gpuInfo.HasEccSupport ?? string.Empty;
				if (text26.Length <= 0 || text26.IndexOf("Non-ECC", StringComparison.OrdinalIgnoreCase) >= 0 || text26.IndexOf("ECC", StringComparison.OrdinalIgnoreCase) < 0)
				{
					return L("Card này không có ECC - hoàn toàn bình thường với game, học tập, văn phòng và dựng video thông thường.", "This card has no ECC - perfectly normal for gaming, study, office work and everyday video editing.");
				}
				return L("Card này có ECC: phù hợp render dài, mô phỏng kỹ thuật, tính toán khoa học - nơi một lỗi bit nhỏ có thể làm hỏng cả kết quả.", "This card has ECC: ideal for long renders, engineering simulation and scientific computing - where one tiny bit error could spoil the result.");
			}
			case "tgp":
			{
				string text16 = gpuInfo.TgpRange ?? string.Empty;
				if (!isDedicatedGpu)
				{
					return L("Card tích hợp chia điện với CPU: khi CPU chạy nặng, GPU sẽ được ít điện hơn và ngược lại.", "Integrated graphics share power with the CPU: when the CPU works hard, the GPU gets less and vice versa.");
				}
				if (text16.IndexOf('–') >= 0 || text16.IndexOf(" - ", StringComparison.Ordinal) >= 0)
				{
					return L("Đây là card laptop có dải điện rộng: cùng tên card nhưng máy mỏng nhẹ sẽ yếu hơn máy gaming dày. TGP thực của máy xem được trong NVIDIA Control Panel › System Information.", "This is a laptop card with a wide power range: the same card name is weaker in a thin laptop than in a thick gaming one. Check your PC's actual TGP in the OEM specs or NVIDIA Control Panel › System Information.");
				}
				if (text16.Length <= 0)
				{
					return string.Empty;
				}
				return L("Card dùng mức điện cố định " + text16 + " - cần bộ nguồn và tản nhiệt tương xứng.", "The card uses a fixed " + text16 + " - needs a matching PSU and cooling.");
			}
			case "display":
			{
				string text6 = gpuInfo.DisplayOutputs ?? string.Empty;
				if (text6.IndexOf("2.1", StringComparison.Ordinal) >= 0)
				{
					return L("Hỗ trợ chuẩn hình ảnh mới: xuất được màn hình 4K 240Hz hoặc 8K (nếu cổng của máy nối với card này).", "Supports modern display standards: drives 4K 240Hz or 8K screens (if the PC's ports are wired to this GPU).");
				}
				if (text6.Length <= 0)
				{
					return string.Empty;
				}
				return L("Đủ cho màn hình 4K 120-144Hz qua DisplayPort / HDMI (tùy cổng máy).", "Enough for 4K 120-144Hz screens via DisplayPort / HDMI (depending on the PC's ports).");
			}
			case "aifw":
				if ((gpuInfo.AiFrameworks ?? string.Empty).IndexOf("CUDA", StringComparison.Ordinal) >= 0)
				{
					return L("Card NVIDIA hỗ trợ CUDA / TensorRT - hệ sinh thái AI rộng nhất: Stable Diffusion, Ollama, PyTorch, DaVinci Resolve... đều chạy thẳng.", "NVIDIA card with CUDA / TensorRT - the widest AI ecosystem: Stable Diffusion, Ollama, PyTorch, DaVinci Resolve... all run directly.");
				}
				if (!gpuInfo.DirectMlAvailable)
				{
					return L("DirectML chưa khả dụng trên driver hiện tại.", "DirectML is not available on the current driver.");
				}
				return L("Máy chạy được AI qua DirectML / ONNX Runtime (Windows Copilot, Topaz, Adobe...). Một số công cụ chỉ hỗ trợ CUDA sẽ không dùng được card này.", "This PC runs AI via DirectML / ONNX Runtime (Windows Copilot, Topaz, Adobe...). Some CUDA-only tools cannot use this card.");
			case "isv":
			case "isvbadge":
				if (!gpuInfo.IsWorkstationGpu)
				{
					return L("Card phổ thông (game / văn phòng): phần mềm kỹ thuật vẫn chạy được nhưng không có cam kết kiểm định ISV.", "Consumer card (gaming / office): engineering software still runs but without ISV validation guarantees.");
				}
				return L("Card Workstation: các phần mềm AutoCAD, SolidWorks, Revit, Maya, Blender, Premiere được hãng kiểm định chạy ổn định; hãng có bản driver NVIDIA RTX Enterprise / Studio riêng cho nhóm phần mềm này.", "Workstation card: AutoCAD, SolidWorks, Revit, Maya, Blender and Premiere are vendor-validated to run stably; the vendor offers dedicated NVIDIA RTX Enterprise / Studio drivers for them.");
			case "tier":
				return gpuInfo.SpecMatchTier switch
				{
					1 => L("Nhận diện chính xác theo mã chip - thông số tham chiếu đúng với card của bạn.", "Identified exactly by chip ID - the reference specs match your card."), 
					2 => L("Nhận diện theo tên card - thông số khớp dòng sản phẩm; một số mục (TGP, xung) có thể khác nhẹ theo máy.", "Identified by card name - specs match the product line; some items (TGP, clocks) may differ slightly per PC."), 
					_ => L("Card chưa có trong cơ sở dữ liệu - đang hiển thị thông số danh định theo đời kiến trúc. Bấm \ud83d\udd0d Google để đối chiếu số chính xác.", "Card not in the database yet - showing nominal specs for its architecture generation. Use \ud83d\udd0d Google to verify exact numbers."), 
				};
			case "drvmissing":
				return L("Hãy tải driver từ trang của hãng (nvidia.com / amd.com / intel.com) hoặc của nhà sản xuất laptop, rồi khởi động lại máy.", "Download the driver from the vendor (nvidia.com / amd.com / intel.com) or the laptop maker's site, then restart.");
			default:
				return string.Empty;
			}
		}
		}
	}
}
