using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public static class PreflightRules
{
	public const int MinBattery = 50;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static GateResult PowerVerdict((bool HasBattery, bool Ac, int Percent) p)
	{
		string title = L("Nguồn điện", "Power");
		int item = p.Percent;
		int num = 50;
		if (!p.HasBattery)
		{
			return new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "power",
				Title = title,
				Detail = L("Máy không dùng pin", "No battery (desktop PC)")
			};
		}
		if (p.Ac)
		{
			return new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "power",
				Title = title,
				Detail = ((item >= 0) ? L($"Đang cắm sạc (pin {item}%)", $"Plugged in (battery {item}%)") : L("Đang cắm sạc", "Plugged in"))
			};
		}
		if (item < 0)
		{
			return new GateResult
			{
				Level = GateLevel.Warn,
				Gate = "power",
				Title = L("Pin", "Battery"),
				Detail = L("Không đọc được mức pin - hãy cắm sạc trước khi thay đổi phân vùng.", "Could not read the battery level - plug in the charger before changing partitions.")
			};
		}
		if (item > num)
		{
			return new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "power",
				Title = title,
				Detail = L($"Đang chạy pin {item}% (> {num}%) - nên cắm sạc.", $"On battery {item}% (> {num}%) - plugging in is recommended.")
			};
		}
		return new GateResult
		{
			Level = GateLevel.Block,
			Hard = true,
			Gate = "power",
			Action = "recheck",
			Title = ((item < 30) ? L($"⚠ PIN RẤT YẾU {item}% và CHƯA cắm sạc", $"⚠ BATTERY VERY LOW {item}% and NOT plugged in") : L($"Pin {item}% và CHƯA cắm sạc", $"Battery {item}% and NOT plugged in")),
			Detail = L($"Bắt buộc cắm sạc (hoặc pin trên {num}%) - mất điện giữa lúc ghi bảng phân vùng / dời dữ liệu có thể làm hỏng ổ. Cắm sạc rồi bấm Kiểm tra lại.", $"Plug in the charger (or have battery above {num}%) - losing power while writing the partition table / moving data can damage the drive. Plug in, then click Check again.")
		};
	}

	public static GateResult VssVerdict(IList<string> busy, bool vssService)
	{
		if (busy.Count > 0)
		{
			return new GateResult
			{
				Level = GateLevel.Block,
				Hard = true,
				Gate = "vss",
				Action = "recheck",
				Title = "Windows đang tạo điểm khôi phục / bản sao bóng / sao lưu (" + string.Join(", ", busy) + ")",
				Detail = "Đợi tác vụ này xong (thường vài phút) rồi bấm Kiểm tra lại - thay đổi phân vùng lúc đang chụp ổ có thể làm hỏng bản chụp hoặc làm thao tác thất bại."
			};
		}
		if (vssService)
		{
			return new GateResult
			{
				Level = GateLevel.Warn,
				Gate = "vss",
				Title = "Dịch vụ Volume Shadow Copy đang chạy",
				Detail = "Nếu bạn vừa tạo điểm khôi phục / sao lưu, hãy đợi xong rồi mới áp dụng."
			};
		}
		return new GateResult
		{
			Level = GateLevel.Ok,
			Gate = "vss",
			Title = "Bản sao bóng (VSS)",
			Detail = "Không có tác vụ tạo điểm khôi phục / sao lưu đang chạy"
		};
	}
}
