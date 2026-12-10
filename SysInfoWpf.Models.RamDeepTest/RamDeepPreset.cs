using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepPreset
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name_vi")]
	public string NameVi { get; set; } = "";

	[JsonPropertyName("description_vi")]
	public string DescriptionVi { get; set; } = "";

	[JsonPropertyName("phases")]
	public List<RamDeepPhaseSpec> Phases { get; set; } = new List<RamDeepPhaseSpec>();

	[JsonPropertyName("pass_budget")]
	public int PassBudget { get; set; } = 1;

	[JsonPropertyName("time_budget_minutes")]
	public int? TimeBudgetMinutes { get; set; }

	[JsonPropertyName("stop_mode")]
	public RamDeepStopMode StopMode { get; set; }

	[JsonPropertyName("sampling_note")]
	public string SamplingNote { get; set; } = "";

	[JsonPropertyName("completion_criteria")]
	public string CompletionCriteria { get; set; } = "";

	[JsonPropertyName("dwell_minutes")]
	public int DwellMinutes { get; set; }

	[JsonPropertyName("seed")]
	public ulong Seed { get; set; } = 305419896uL;

	public static List<RamDeepPreset> BuiltIns()
	{
		RamDeepPhaseSpec item = new RamDeepPhaseSpec
		{
			AlgorithmId = "address-derived",
			NameVi = "Baseline — theo địa chỉ",
			FaultModel = "Alias địa chỉ, stuck-at",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item2 = new RamDeepPhaseSpec
		{
			AlgorithmId = "walking",
			NameVi = "Transition — walking 1/0",
			FaultModel = "Lỗi bit lane, coupling",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item3 = new RamDeepPhaseSpec
		{
			AlgorithmId = "march-c",
			NameVi = "March C-",
			FaultModel = "Stuck-at, transition, coupling (word-oriented software adaptation)",
			Ordering = "up-down",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item4 = new RamDeepPhaseSpec
		{
			AlgorithmId = "random",
			NameVi = "Random tái tạo (PRNG)",
			FaultModel = "Lỗi phụ thuộc mẫu dữ liệu",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item5 = new RamDeepPhaseSpec
		{
			AlgorithmId = "block-move",
			NameVi = "Transfer — block move",
			FaultModel = "Lỗi copy/di chuyển khối, overlap",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item6 = new RamDeepPhaseSpec
		{
			AlgorithmId = "stride",
			NameVi = "Access geometry — stride",
			FaultModel = "Lỗi theo stride/địa chỉ, đuôi vùng",
			Ordering = "permuted",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item7 = new RamDeepPhaseSpec
		{
			AlgorithmId = "mixed",
			NameVi = "Sustained traffic — hỗn hợp",
			FaultModel = "Lỗi dưới tải cao, nhiễu truy cập",
			Ordering = "random",
			SweepKind = RamDeepSweepKind.StressOnly,
			ThreadPartition = "multi"
		};
		RamDeepPhaseSpec item8 = new RamDeepPhaseSpec
		{
			AlgorithmId = "handoff",
			NameVi = "Cross-worker handoff",
			FaultModel = "Lỗi ordering/barrier, data race của phần mềm (không phải lỗi RAM)",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep,
			ThreadPartition = "multi"
		};
		RamDeepPhaseSpec item9 = new RamDeepPhaseSpec
		{
			AlgorithmId = "dwell",
			NameVi = "Dwell — giữ mẫu rồi verify",
			FaultModel = "Mất dữ liệu theo thời gian trong điều kiện refresh bình thường (KHÔNG phải raw retention)",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep,
			DwellMinutes = 5
		};
		RamDeepPhaseSpec item10 = new RamDeepPhaseSpec
		{
			AlgorithmId = "confirm",
			NameVi = "Confirmation — kiểm tra lại vùng lỗi",
			FaultModel = "Phân biệt lỗi tái hiện / thoáng qua",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item11 = new RamDeepPhaseSpec
		{
			AlgorithmId = "march-b",
			NameVi = "March B",
			FaultModel = "Stuck-at, transition, coupling (17N — mạnh hơn March C- 10N: M1 6 thao tác)",
			Ordering = "up-down",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item12 = new RamDeepPhaseSpec
		{
			AlgorithmId = "address-line",
			NameVi = "Address-line — đường địa chỉ",
			FaultModel = "Đường địa chỉ kẹt / lỗi decoder (word 0 vs word 2^k + cặp kề)",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item13 = new RamDeepPhaseSpec
		{
			AlgorithmId = "checkerboard",
			NameVi = "Checkerboard — bàn cờ 00/FF/AA/55",
			FaultModel = "Stuck-at, coupling",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item14 = new RamDeepPhaseSpec
		{
			AlgorithmId = "moving-inversions-random",
			NameVi = "Random + inverse — đảo mẫu ngẫu nhiên",
			FaultModel = "Lỗi phụ thuộc mẫu dữ liệu + transition (ghi mẫu ngẫu nhiên, verify, đảo, verify)",
			Ordering = "up-down",
			SweepKind = RamDeepSweepKind.FullSweep
		};
		RamDeepPhaseSpec item15 = new RamDeepPhaseSpec
		{
			AlgorithmId = "dwell",
			NameVi = "Retention pause — giữ mẫu 30 giây rồi verify",
			FaultModel = "Mất dữ liệu theo thời gian trong điều kiện refresh bình thường (KHÔNG phải raw retention)",
			Ordering = "sequential",
			SweepKind = RamDeepSweepKind.FullSweep,
			DwellMinutes = 1
		};
		return new List<RamDeepPreset>
		{
			new RamDeepPreset
			{
				Id = "quick",
				NameVi = "Nhanh — Kiểm tra nhanh",
				DescriptionVi = "Kiểm tra nhanh toàn vùng: baseline theo địa chỉ, checkerboard, random. Dùng khi cần kết quả sớm; không thay thế mức Chuẩn/Sâu.",
				Phases = new List<RamDeepPhaseSpec> { item, item13, item4 },
				PassBudget = 1,
				TimeBudgetMinutes = 30,
				CompletionCriteria = "Hoàn tất cả 3 pha trong time budget, hoặc hết time budget → INCOMPLETE."
			},
			new RamDeepPreset
			{
				Id = "extreme",
				NameVi = "Cực sâu — Kiểm tra cực sâu",
				DescriptionVi = "Mọi mẫu + mọi thuật toán: baseline, walking, March C-, March B, address-line, checkerboard, random, random+inverse, block-move, stride, retention pause 30 giây, sustained, handoff, dwell, confirm — × 2 seed. Rất lâu trên RAM lớn: UI hiện ước tính thời gian thật (hiệu chuẩn 256 MB) và hỏi xác nhận trước khi chạy.",
				Phases = new List<RamDeepPhaseSpec>
				{
					item, item2, item3, item11, item12, item13, item4, item14, item5, item6,
					item15, item7, item8, item9, item10
				},
				PassBudget = 2,
				TimeBudgetMinutes = 1440,
				CompletionCriteria = "Hoàn tất tất cả 15 pha × 2 seed trong time budget. Dwell, pause, logging KHÔNG tính vào stress-active time."
			},
			new RamDeepPreset
			{
				Id = "standard",
				NameVi = "Standard — Kiểm tra chuẩn",
				DescriptionVi = "Một suite đầy đủ: baseline, transition, random, transfer. Ước tính 1–2 giờ tùy dung lượng/tốc độ (time budget, không bảo đảm hoàn tất mọi thuật toán).",
				Phases = new List<RamDeepPhaseSpec> { item, item2, item4, item5 },
				PassBudget = 1,
				TimeBudgetMinutes = 120,
				CompletionCriteria = "Hoàn tất cả 4 pha trong time budget, hoặc hết time budget → INCOMPLETE."
			},
			new RamDeepPreset
			{
				Id = "deep",
				NameVi = "Deep — Kiểm tra sâu",
				DescriptionVi = "Toàn bộ pattern suite, tăng/giảm địa chỉ, ít nhất hai seed độc lập (seed + seed^0x9E37), single-worker và multi-worker, dwell theo ngân sách.",
				Phases = new List<RamDeepPhaseSpec> { item, item2, item3, item4, item6, item5, item7, item8, item9, item10 },
				PassBudget = 2,
				TimeBudgetMinutes = 480,
				CompletionCriteria = "Hoàn tất cả 10 pha × 2 seed trong time budget. Dwell, pause, logging KHÔNG tính vào stress-active time."
			},
			new RamDeepPreset
			{
				Id = "overnight",
				NameVi = "Overnight — Qua đêm",
				DescriptionVi = "Lịch nhiều suite/seed, mục tiêu 8–12 giờ do người dùng chọn. Nếu hết giờ giữa pha thì báo phần còn thiếu (INCOMPLETE).",
				Phases = new List<RamDeepPhaseSpec> { item, item2, item3, item4, item6, item5, item7, item8, item9, item10 },
				PassBudget = 3,
				TimeBudgetMinutes = 600,
				CompletionCriteria = "Hoàn tất lịch 3 pass trong time budget đã chọn; hết giờ giữa pha → INCOMPLETE kèm phần còn thiếu."
			},
			new RamDeepPreset
			{
				Id = "fault-reproduction",
				NameVi = "Fault Reproduction — Tái hiện lỗi",
				DescriptionVi = "Tập trung vùng từng lỗi (khi backend còn sở hữu và mapping còn hợp lệ). Sau reboot phải kiểm tra lại ownership, không ghi trực tiếp địa chỉ lịch sử.",
				Phases = new List<RamDeepPhaseSpec> { item10, item4 },
				PassBudget = 3,
				TimeBudgetMinutes = 60,
				CompletionCriteria = "Hoàn tất pha confirmation × 3 (cùng seed, seed khác, complement). Lỗi không tái hiện vẫn tồn tại trong báo cáo."
			},
			new RamDeepPreset
			{
				Id = "custom",
				NameVi = "Custom — Tùy chỉnh",
				DescriptionVi = "Tự chọn thuật toán và ngân sách. Cảnh báo ngay các phạm vi bị giảm (ví dụ walking sampled chỉ quét 32 MB đầu, không phải toàn vùng).",
				Phases = new List<RamDeepPhaseSpec> { item, item3 },
				PassBudget = 1,
				TimeBudgetMinutes = 60,
				CompletionCriteria = "Theo cấu hình người dùng đã chọn; UI hiện rõ phạm vi bị giảm trước khi chạy."
			}
		};
	}
}
