using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class HelpEvaluator
{
	private static readonly Regex FirstNum = new Regex("-?\\d+(?:[.,]\\d+)*", RegexOptions.Compiled);

	private static double? ParseNum(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		Match match = FirstNum.Match(s);
		if (!match.Success)
		{
			return null;
		}
		if (!LanguageManager.TryParseUiNumber(match.Value, out var value))
		{
			return null;
		}
		return value;
	}

	public static void Enrich(HnqaTip tip, string key, string field, string rawValue, bool en)
	{
		if (tip != null)
		{
			string k = (key ?? "").Trim().ToLowerInvariant();
			string text = (field ?? tip.Title ?? "").Trim();
			string fl = text.ToLowerInvariant();
			string val = (rawValue ?? tip.Value ?? "").Trim();
			EnhanceTexts(tip, k, text, fl, val, en);
			EnsureObjectiveVerdict(tip, k, text, fl, val, en);
			StateToggleInfo stateToggle = BuildStateToggle(k, text, fl, val, en);
			tip.SetStateToggle(stateToggle);
		}
	}

	private static void EnhanceTexts(HnqaTip tip, string k, string f, string fl, string val, bool en)
	{
		if (!en)
		{
			string text = null;
			string text2 = null;
			if (fl.Contains("nguồn điện hiện tại") || fl.Contains("current power source"))
			{
				text = "Xác định mạch nguồn chính (Power Rail) của bo mạch chủ đang lấy điện trực tiếp từ bộ chuyển đổi nguồn AC Adapter (cắm sạc) hay từ khối pin Lithium bên trong máy. Khi cắm AC đạt đủ công suất, mạch sạc (Charger IC) cấp nguồn trực tiếp cho toàn hệ thống (System Load) đồng thời nạp dòng bổ sung cho pin nếu pin chưa đầy; khi pin đạt 100%, mạch tự ngắt dòng nạp và duy trì chạy bằng nguồn AC.";
				text2 = "Cho biết máy đang chạy bằng điện cắm sạc trực tiếp hay đang dùng điện dự trữ từ pin.";
			}
			else if (fl.Contains("tốc độ nạp/xả") || fl.Contains("rate"))
			{
				text = "Công suất dòng điện tức thời (tính bằng mW hoặc W) đang đi vào (Charge Rate) hoặc đi ra khỏi (Discharge Rate) cell pin, đọc trực tiếp từ chip quản lý năng lượng (Smart Battery BMS / EC). Khi xả pin, con số này phản ánh tổng tiêu thụ điện thực tế của toàn bộ máy (CPU + GPU + màn hình + SSD + quạt). Khi pin đã đầy 100% và đang cắm sạc, tốc độ nạp/xả bằng 0 mW vì máy lấy điện trực tiếp từ bộ sạc AC.";
				text2 = "Giống như đồng hồ đo công suất điện: cho biết mỗi giây pin đang nạp vào hay tiêu thụ bao nhiêu Watt điện.";
			}
			else if (fl.Contains("điện áp pin") || fl.Contains("voltage"))
			{
				text = "Hiệu điện thế thực tế giữa hai cực của khối pin (tính bằng Volt - V). Pin laptop thường ghép nối tiếp 3 cell (điện áp danh định ~11.1V – 11.4V, khi sạc đầy đạt ~12.6V – 13.2V) hoặc 4 cell (danh định ~14.8V – 15.4V, khi đầy đạt ~16.8V – 17.6V). Điện áp thay đổi tự nhiên theo mức phần trăm pin và tải tiêu thụ hiện tại.";
				text2 = "Áp lực dòng điện của khối pin hiện tại, phụ thuộc vào số cell pin thiết kế của hãng và mức phần trăm pin đang có.";
			}
			else if (fl.Contains("dung lượng thiết kế") || fl.Contains("design capacity"))
			{
				text = "Tổng năng lượng định mức (tính bằng mWh - miliwatt-giờ) mà nhà sản xuất thiết kế cho khối pin khi xuất xưởng, được lưu cố định trong bộ nhớ EEPROM của mạch quản lý pin (BMS). Giá trị này là mốc chuẩn để đối chiếu với dung lượng sạc đầy thực tế.";
				text2 = "Thể tích bình chứa năng lượng nguyên bản của viên pin theo công bố kỹ thuật từ nhà sản xuất.";
			}
			else if (fl.Contains("dung lượng sạc đầy") || fl.Contains("full charge capacity") || fl.Contains("dung lượng pin hiện tại"))
			{
				text = "Tổng năng lượng thực tế (mWh) mà khối pin lưu trữ được ở mức nạp hiện tại hoặc khi nạp đầy 100% theo ghi nhận của chip đo nhiên liệu (Fuel Gauge IC). Chỉ số này biến thiên tự nhiên theo chu kỳ hóa học của cell Lithium-ion/Li-Po và cả khi bạn bật chế độ giới hạn mức sạc bảo vệ pin của hãng.";
				text2 = "Lượng điện năng thực tế đang có hoặc tích trữ được trong viên pin ở thời điểm hiện tại.";
			}
			else if (fl.Contains("độ chai") || fl.Contains("wear") || fl.Contains("sức khỏe pin"))
			{
				text = "Tỷ lệ chênh lệch phần trăm giữa Dung lượng sạc đầy thực tế (Full Charge Capacity) và Dung lượng thiết kế ban đầu (Design Capacity). Trong quá trình phản ứng điện hóa Lithium-ion, lớp màng SEI trên cực âm dày lên theo thời gian làm thay đổi dung lượng lưu trữ tối đa.";
				text2 = "Phản ánh tỷ lệ dung lượng lưu trữ hiện tại của viên pin so với thông số thiết kế ban đầu khi xuất xưởng.";
			}
			else if (fl.Contains("gói nguồn") || fl.Contains("power plan"))
			{
				text = "Cấu hình điều phối năng lượng của hệ điều hành Windows (Power Scheme GUID) quyết định cách bộ lập lịch CPU (SpeedShift / EPP), xung nhịp boost, thời gian nghỉ PCIe ASPM và độ sáng màn hình phản ứng trước tải công việc.";
				text2 = "Chế độ điều tiết năng lượng đang được chọn trong Windows (Cân bằng, Hiệu năng cao hoặc Tiết kiệm điện).";
			}
			else if (fl.Contains("windows dùng được") || fl.Contains("usable"))
			{
				text = "Dung lượng bộ nhớ vật lý thực tế mà nhân hệ điều hành Windows (NT Kernel) có thể cấp phát cho ứng dụng sau khi trừ đi phần bộ nhớ dành riêng cho phần cứng (Hardware Reserved: BIOS/UEFI, bộ đệm iGPU tích hợp, bảng ACPI và vùng nhớ MMIO).";
				text2 = "Phần dung lượng RAM thực tế sẵn sàng cho Windows và các phần mềm sử dụng.";
			}
			else if (fl.Contains("kiểu cắm") || fl.Contains("form factor") || fl.Contains("khả năng nâng cấp"))
			{
				text = "Kiểu đóng gói vật lý của mô-đun bộ nhớ theo chuẩn JEDEC: SODIMM (thanh RAM rời nhỏ gọn cho laptop, có khe cắm tháo lắp được), DIMM/UDIMM (thanh RAM rời cho máy bàn PC), hoặc Soldered/BGA (chip nhớ LPDDR hàn trực tiếp lên bo mạch chủ để tối ưu độ mỏng nhẹ và tốc độ truyền dẫn tín hiệu).";
				text2 = "Cho biết RAM trên máy thuộc dạng thanh cắm rời trên khe hay chip nhớ gắn cố định trên bo mạch.";
			}
			else if (fl.Contains("secure boot"))
			{
				text = "Cơ chế xác thực chữ ký số trong chuẩn firmware UEFI 2.3.1+: kiểm tra chữ ký mật mã của trình nạp khởi động (Bootloader), nhân hệ điều hành (OS Kernel) và các driver mức nhân trước khi cho phép thực thi, ngăn chặn mã độc tấn công tầng khởi động (Bootkit / Rootkit).";
				text2 = "Chốt kiểm soát an ninh ngay lúc bật máy: chỉ cho phép hệ điều hành và trình điều khiển có chữ ký hợp lệ được khởi chạy.";
			}
			else if (fl.Contains("tpm") || fl.Contains("trusted platform"))
			{
				text = "Vi xử lý mật mã chuyên dụng (Trusted Platform Module chuẩn ISO/IEC 11889, dạng chip rời dTPM hoặc tích hợp trong firmware CPU fTPM / Intel PTT). Lưu trữ an toàn khóa mã hóa BitLocker, chứng chỉ số, PIN Windows Hello và đo lường tính toàn vẹn chuỗi khởi động.";
				text2 = "Két sắt phần cứng bảo vệ các khóa mã hóa, mã PIN đăng nhập và dữ liệu bảo mật của hệ thống.";
			}
			else if (fl.Contains("memory integrity") || fl.Contains("hvci") || fl.Contains("vbs") || fl.Contains("cô lập nhân"))
			{
				text = "Bảo mật dựa trên ảo hóa (Virtualization-Based Security - VBS) và Toàn vẹn mã được bảo vệ bởi Hypervisor (HVCI): tạo một vùng bộ nhớ cô lập an toàn (Secure World) để kiểm tra mọi trang bộ nhớ nhân trước khi cấp quyền thực thi, ngăn chặn kỹ thuật tiêm mã độc vào Kernel.";
				text2 = "Lớp lá chắn ảo hóa bảo vệ bộ nhớ nhân Windows khỏi sự can thiệp trái phép từ phần mềm độc hại.";
			}
			else if (fl.Contains("bitlocker"))
			{
				text = "Công nghệ mã hóa toàn bộ phân vùng (Full Volume Encryption) của Microsoft sử dụng thuật toán AES-XTS 128/256-bit kết hợp với khóa phần cứng trong chip TPM để bảo vệ dữ liệu tĩnh trên ổ cứng khi thiết bị thất lạc.";
				text2 = "Khóa mã hóa bảo vệ dữ liệu trên ổ đĩa để người lạ không thể đọc trộm tệp khi tháo ổ cứng sang máy khác.";
			}
			if (text != null)
			{
				tip.Set(tip.Title, tip.Abbr, tip.Tier1Label, text, tip.ValueLabel, tip.Value, tip.MeaningLabel, tip.Meaning, tip.Tier2Label, text2 ?? tip.Tier2, tip.SourceLabel, tip.SourceTag, tip.SourceText);
			}
		}
	}

	private static void EnsureObjectiveVerdict(HnqaTip tip, string k, string f, string fl, string val, bool en)
	{
		if (string.IsNullOrWhiteSpace(val) || val == "N/A" || val.StartsWith("N/A ", StringComparison.OrdinalIgnoreCase) || en || !string.IsNullOrEmpty(tip.VerdictLabel))
		{
			return;
		}
		double? num = ParseNum(val);
		string text = (en ? "Recorded Spec" : "Thông số ghi nhận");
		string text2 = "";
		if (fl.Contains("mức pin") || fl.Contains("battery level"))
		{
			if (!num.HasValue)
			{
				return;
			}
			double value = num.Value;
			text = (en ? $"Battery Level: {value:0}%" : $"Mức năng lượng hiện tại: {value:0}%");
			if (value >= 80.0)
			{
				text2 = "Dung lượng điện dự trữ trong pin đang ở mức cao, sẵn sàng đáp ứng thời gian hoạt động dài hoặc các tác vụ di động.";
			}
			else
			{
				text2 = ((value >= 35.0) ? "Pin đang ở vùng năng lượng vận hành tiêu chuẩn, cân bằng tốt giữa khả năng cấp dòng và chu kỳ nạp xả." : "Pin đang ở vùng dung lượng thấp hơn trong chu kỳ sử dụng hiện tại; khi cắm bộ sạc AC, mạch quản lý nguồn sẽ tự động nạp bổ sung.");
			}
		}
		else if (fl.Contains("độ chai") || fl.Contains("wear") || fl.Contains("sức khỏe pin"))
		{
			text = (en ? "Battery Capacity State" : "Trạng thái dung lượng pin");
			text2 = "Chỉ số phản ánh tỷ lệ dung lượng lưu trữ thực tế hiện tại so với mức thiết kế xuất xưởng (" + val + "). Đây là đặc tính vật lý tự nhiên của pin hóa học Lithium qua các chu kỳ nạp xả.";
		}
		else if (fl.Contains("sức khỏe") || k == "sto.health" || fl.Contains("health"))
		{
			text = MeasuredText.SmartHealthLabel(num, en);
			text2 = "Chỉ số phần trăm tuổi thọ ghi nhận từ bộ đếm nội bộ của firmware ổ cứng dựa trên tổng lượng dữ liệu đã ghi (TBW) so với định mức thiết kế của nhà sản xuất.";
		}
		else if (fl.Contains("nhiệt độ") || k.Contains("temp"))
		{
			if (!num.HasValue)
			{
				return;
			}
			double value2 = num.Value;
			if (value2 < 55.0)
			{
				text = "Mức nhiệt mát mẻ";
			}
			else
			{
				text = ((value2 <= 78.0) ? "Mức nhiệt vận hành tiêu chuẩn" : "Mức nhiệt tải cao");
			}
			text2 = "Cảm biến ghi nhận " + val + ". Ở trạng thái làm việc thực tế, nhiệt độ linh kiện biến thiên linh hoạt theo mức tải xung nhịp và tốc độ điều tốc của hệ thống tản nhiệt.";
		}
		else if (fl.Contains("điện áp") || fl.Contains("voltage"))
		{
			text = "Điện áp hoạt động ổn định";
			text2 = "Giá trị điện áp hiện tại (" + val + ") nằm trong dải điều phối năng lượng của mạch quản lý nguồn (VRM / BMS) cho cấu hình phần cứng này.";
		}
		else if (fl.Contains("tốc độ nạp/xả") || fl.Contains("rate"))
		{
			text = ((val.Contains("Không sạc/xả") || num == 0.0) ? "Chế độ cấp nguồn trực tiếp (AC Bypass)" : "Đang luân chuyển dòng năng lượng");
			text2 = ((val.Contains("Không sạc/xả") || num == 0.0) ? "Pin đã nạp đầy và hệ thống đang lấy điện trực tiếp từ bộ sạc AC, giúp cell pin ở trạng thái nghỉ hoàn toàn." : ("Mạch đo dòng ghi nhận mức công suất trao đổi tức thời là " + val + " theo đúng tải hoạt động hiện tại của máy."));
		}
		else if (fl.Contains("tần số quét") || k == "disp.hz")
		{
			if (!num.HasValue)
			{
				return;
			}
			double value3 = num.Value;
			if (value3 >= 120.0)
			{
				text = $"Tần số quét cao ({value3:0} Hz)";
			}
			else
			{
				text = ((value3 >= 75.0) ? $"Tần số quét mượt ({value3:0} Hz)" : $"Tần số quét tiêu chuẩn ({value3:0} Hz)");
			}
			text2 = ((value3 >= 120.0) ? $"Màn hình làm tươi {value3:0} khung hình/giây, mang lại chuyển động cuộn trang, con trỏ chuột và hình ảnh cực kỳ mượt mà." : $"Màn hình vận hành ở tần số {value3:0} Hz, đảm bảo hiển thị ổn định và tiết kiệm năng lượng cho các tác vụ làm việc và giải trí.");
		}
		else if (fl.Contains("độ sáng") || k == "disp.nits")
		{
			text = MeasuredText.NitsVerdictLabel(val, num);
			text2 = "Độ chói tối đa " + val + " đáp ứng tốt nhu cầu hiển thị nội dung rõ ràng trong môi trường làm việc.";
		}
		else if (fl.Contains("số giờ đã chạy") || k == "sto.poh")
		{
			text = "Thống kê thời gian vận hành";
			text2 = "Bộ đếm S.M.A.R.T. ghi nhận tổng thời gian ổ đĩa được cấp nguồn tích lũy là " + val + ".";
		}
		else
		{
			if (!string.IsNullOrEmpty(tip.VerdictLabel))
			{
				return;
			}
			text = "Thông số hệ thống trên máy";
			text2 = "Hệ thống ghi nhận giá trị thực tế là " + val + ". Thông số này phản ánh đúng cấu hình phần cứng và trạng thái thiết lập hiện hành của thiết bị.";
		}
		HelpVerdict verdict = new HelpVerdict(HelpLevel.Ok, text, text, text2, text2);
		tip.SetVerdict(HelpCatalog.Ui("value", en), verdict, en);
	}

	private static StateToggleInfo BuildStateToggle(string k, string f, string fl, string val, bool en)
	{
		if (en)
		{
			return null;
		}
		string text = (val ?? "").ToLowerInvariant();
		if (fl.Contains("siêu phân luồng") || fl.Contains("hyper-threading") || fl.Contains("smt"))
		{
			bool flag = text.Contains("bật") || text.Contains("có") || text.Contains("enabled") || text.Contains("supported");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (SIÊU PHÂN LUỒNG - SMT / HT)",
				CurrentState = (flag ? "Trạng thái hiện tại: ĐANG BẬT (Enabled)" : "Trạng thái hiện tại: ĐANG TẮT / KHÔNG DÙNG (Disabled)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Mỗi nhân vật lý (P-core) được chia thành 2 luồng xử lý logic (Threads) chạy song song, tận dụng tối đa các đơn vị thực thi đang rảnh. Tăng 15% – 30% hiệu năng đa nhiệm, render video, giải nén và biên dịch mã nguồn.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Mỗi nhân vật lý chỉ chạy duy nhất 1 luồng trực tiếp (1:1). Giảm nhẹ nhiệt độ và điện năng tiêu thụ, đồng thời dồn toàn bộ bộ nhớ đệm L1/L2 cho luồng đơn nhân."
			};
		}
		if (fl.Contains("ảo hóa") || fl.Contains("virtualization") || fl.Contains("vt-x") || fl.Contains("amd-v") || fl.Contains("svm"))
		{
			bool flag2 = !text.Contains("tắt") && !text.Contains("không") && !text.Contains("disabled");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (ẢO HÓA PHẦN CỨNG VT-x / AMD-V)",
				CurrentState = (flag2 ? "Trạng thái hiện tại: ĐANG BẬT (Enabled trong BIOS)" : "Trạng thái hiện tại: ĐANG TẮT (Disabled trong BIOS)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "CPU mở tập lệnh ảo hóa phần cứng trực tiếp, cho phép chạy mượt máy ảo (VMware, VirtualBox, Hyper-V), WSL2 (Linux trên Windows), Docker, giả lập Android (BlueStacks, LDPlayer) và tính năng bảo mật Cô lập nhân (Core Isolation / VBS).",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Các phần mềm máy ảo 64-bit, WSL2, Docker và trình giả lập Android sẽ không thể khởi chạy hoặc chạy rất chậm bằng chế độ giả lập phần mềm. Các tác vụ văn phòng và duyệt web thông thường không bị ảnh hưởng."
			};
		}
		if (fl.Contains("slat") || fl.Contains("ept") || fl.Contains("npt") || fl.Contains("dịch địa chỉ"))
		{
			bool flag3 = !text.Contains("tắt") && !text.Contains("không");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (SLAT - EPT / RVI)",
				CurrentState = (flag3 ? "Trạng thái hiện tại: ĐANG BẬT (Có hỗ trợ)" : "Trạng thái hiện tại: ĐANG TẮT"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Phần cứng MMU của CPU tự động dịch địa chỉ bộ nhớ khách sang địa chỉ vật lý máy chủ, giảm tới 90% chi phí quản lý bộ nhớ của Hyper-V, WSL2 và máy ảo hiện đại.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Trình quản lý máy ảo phải dùng bảng trang bóng (Shadow Page Tables) bằng phần mềm, tốn nhiều CPU hơn và Hyper-V trên Windows 10/11 sẽ từ chối khởi tạo."
			};
		}
		if (fl.Contains("dep") || fl.Contains("data execution") || fl.Contains("nx") || fl.Contains("xd bit"))
		{
			bool flag4 = !text.Contains("tắt") && !text.Contains("disabled");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (BẢO VỆ BỘ NHỚ DEP / NX-BIT)",
				CurrentState = (flag4 ? "Trạng thái hiện tại: ĐANG BẬT (Đang bảo vệ)" : "Trạng thái hiện tại: ĐANG TẮT"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "CPU đánh dấu các vùng bộ nhớ chứa dữ liệu (Stack / Heap) là 'Không được phép chạy lệnh' (No-Execute), chặn đứng kỹ thuật tấn công tràn bộ đệm (Buffer Overflow) mà không làm giảm tốc độ máy.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Hệ thống bỏ kiểm tra cờ NX trên trang bộ nhớ, chỉ dùng khi cần chạy một số phần mềm kế thừa rất cũ viết từ thập niên 2000 không tương thích chuẩn DEP."
			};
		}
		if (fl.Contains("secure boot") || fl.Contains("khởi động an toàn"))
		{
			bool flag5 = text.Contains("bật") || text.Contains("enabled") || (text.Contains("có") && !text.Contains("tắt"));
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (UEFI SECURE BOOT)",
				CurrentState = (flag5 ? "Trạng thái hiện tại: ĐANG BẬT (Enabled)" : "Trạng thái hiện tại: ĐANG TẮT (Disabled)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "BIOS/UEFI kiểm tra chữ ký số của Bootloader và driver nhân ngay khi bật máy, bảo vệ hệ thống khỏi mã độc khởi động (Bootkit) và đáp ứng yêu cầu bắt buộc của Windows 11 cũng như các hệ thống chống gian lận game (Vanguard, FaceIt).",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Cho phép khởi động các bản Linux tùy chỉnh, USB cứu hộ đời cũ hoặc nạp driver tự ký (Unsigned Driver) phục vụ lập trình, nhưng một số tựa game yêu cầu Secure Boot sẽ báo nhắc bật lại."
			};
		}
		if (fl.Contains("tpm") || fl.Contains("trusted platform"))
		{
			bool flag6 = !text.Contains("không") && !text.Contains("tắt") && !text.Contains("n/a");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (CHIP BẢO MẬT TPM 2.0)",
				CurrentState = (flag6 ? "Trạng thái hiện tại: ĐANG BẬT (Sẵn sàng)" : "Trạng thái hiện tại: ĐANG TẮT / ẨN"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Kích hoạt kho lưu trữ khóa mật mã phần cứng cho Windows Hello (vân tay, khuôn mặt, mã PIN), tự động mở khóa BitLocker trong suốt khi khởi động đúng máy và đáp ứng chuẩn bảo mật Windows 11.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Các tính năng phụ thuộc vào chip mật mã phần cứng (như tự động mở khóa BitLocker hoặc tạo khóa bảo mật thiết bị) sẽ tạm ngưng; nếu ổ đang mã hóa BitLocker sẽ yêu cầu nhập Recovery Key 48 số."
			};
		}
		if (fl.Contains("cô lập nhân") || fl.Contains("memory integrity") || fl.Contains("hvci") || fl.Contains("vbs") || fl.Contains("ảo hóa bảo mật"))
		{
			bool flag7 = text.Contains("bật") || text.Contains("đang chạy") || text.Contains("enabled") || text.Contains("running");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (MEMORY INTEGRITY / VBS)",
				CurrentState = (flag7 ? "Trạng thái hiện tại: ĐANG BẬT (Đang kích hoạt)" : "Trạng thái hiện tại: ĐANG TẮT (Chưa kích hoạt)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Tăng cường bảo mật tối đa cho nhân Windows bằng lớp ảo hóa Hypervisor, cô lập thông tin đăng nhập (LSA) và chặn các driver có lỗ hổng can thiệp vào bộ nhớ hệ thống.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Bỏ qua lớp kiểm duyệt trang nhớ qua Hypervisor, giúp giảm khoảng 2% – 5% độ trễ bộ nhớ trong các tác vụ ép xung hoặc chơi game nặng và cho phép nạp các driver phần cứng cấp thấp đời cũ."
			};
		}
		if (fl.Contains("bitlocker") || fl.Contains("mã hóa ổ"))
		{
			bool flag8 = text.Contains("bật") || text.Contains("đã mã hóa") || text.Contains("on") || text.Contains("encrypted");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (MÃ HÓA Ổ ĐĨA BITLOCKER)",
				CurrentState = (flag8 ? "Trạng thái hiện tại: ĐANG BẬT (Đã mã hóa bảo vệ)" : "Trạng thái hiện tại: ĐANG TẮT (Không mã hóa)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Toàn bộ dữ liệu trên phân vùng được mã hóa AES tự động bằng tập lệnh AES-NI của CPU. Nếu tháo ổ cứng sang máy khác sẽ không thể đọc được tệp nếu không có mật khẩu hoặc mã khôi phục 48 chữ số.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Dữ liệu lưu ở dạng nguyên bản (Plaintext): dễ dàng tháo ổ sang máy khác hoặc dùng USB cứu hộ truy cập trực tiếp mà không cần nhập khóa khôi phục, đồng thời thuận tiện khi chia tách phân vùng."
			};
		}
		if (fl.Contains("trim") || fl.Contains("write cache") || fl.Contains("đệm ghi"))
		{
			bool flag9 = !text.Contains("tắt") && !text.Contains("không") && !text.Contains("disabled");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (TỐI ƯU HÓA Ổ CỨNG TRIM / CACHE)",
				CurrentState = (flag9 ? "Trạng thái hiện tại: ĐANG BẬT (Tối ưu tốc độ)" : "Trạng thái hiện tại: ĐANG TẮT"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT (Enabled):",
				WhenOnText = "Windows báo ngay các khối dữ liệu đã xóa cho bộ điều khiển SSD dọn dẹp sẵn (Garbage Collection) và tận dụng bộ nhớ đệm RAM/SLC để duy trì tốc độ ghi cao nhất và kéo dài độ bền cell NAND.",
				WhenOffTitle = "⚪ Khi TẮT (Disabled):",
				WhenOffText = "Mọi lệnh ghi được đẩy thẳng xuống chip nhớ mà không qua tầng đệm hoặc dọn trước: an toàn khi rút nóng thiết bị lưu trữ rời nhưng tốc độ ghi liên tục sẽ thấp hơn."
			};
		}
		if (fl.Contains("nguồn điện hiện tại") || fl.Contains("trạng thái nguồn") || fl.Contains("ac adapter"))
		{
			bool flag10 = text.Contains("ac") || text.Contains("cắm sạc") || text.Contains("điện lưới") || text.Contains("đầy");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA CHẾ ĐỘ NGUỒN (CẮM SẠC AC ↔ CHẠY PIN)",
				CurrentState = (flag10 ? "Chế độ hiện tại: ĐANG CẮM SẠC ĐIỆN LƯỚI (AC Mode)" : "Chế độ hiện tại: ĐANG DÙNG ĐIỆN PIN (Battery Mode)"),
				WhenOnTitle = "\ud83d\udd0c Khi CẮM SẠC (AC Power):",
				WhenOnText = "Hệ thống được cấp nguồn trực tiếp từ Adapter, cho phép CPU và GPU mở khóa giới hạn công suất PL1/PL2 và xung nhịp Boost tối đa. Khi pin đã đạt 100%, mạch sạc tự động chuyển sang chế độ Bypass (dùng điện AC trực tiếp, không nạp nhồi vào pin).",
				WhenOffTitle = "\ud83d\udd0b Khi RÚT SẠC DÙNG PIN (DC Battery):",
				WhenOffText = "Hệ thống tự động điều chỉnh xung nhịp, điện áp và độ sáng hợp lý để tối ưu hóa thời lượng sử dụng di động và giữ dòng xả ổn định cho cell pin."
			};
		}
		if (k == "ram.channel" || fl.Contains("kênh bộ nhớ") || fl.Contains("channel"))
		{
			bool flag11 = text.Contains("dual") || text.Contains("đôi") || text.Contains("quad") || text.Contains("4 kênh") || text.Contains("2 kênh");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA CHẾ ĐỘ KÊNH NHỚ (DUAL CHANNEL ↔ SINGLE CHANNEL)",
				CurrentState = (flag11 ? "Chế độ hiện tại: KÊNH ĐÔI / ĐA KÊNH (Dual / Multi-Channel)" : "Chế độ hiện tại: KÊNH ĐƠN (Single Channel)"),
				WhenOnTitle = "\ud83d\udfe2 Khi chạy KÊNH ĐÔI (Dual Channel):",
				WhenOnText = "Bộ điều khiển bộ nhớ trong CPU truy cập đồng thời 2 kênh truyền dữ liệu 64-bit (hoặc 4 kênh 32-bit trên DDR5), nhân đôi băng thông bộ nhớ lý thuyết, giúp tăng mạnh tốc độ xử lý đa nhiệm và hiệu năng đồ họa tích hợp (iGPU).",
				WhenOffTitle = "⚪ Khi chạy KÊNH ĐƠN (Single Channel):",
				WhenOffText = "Dữ liệu truyền qua 1 đường kênh đơn lẻ: đáp ứng đầy đủ các tác vụ văn phòng, học tập, lướt web và sẵn sàng nâng cấp lên Dual Channel bất cứ lúc nào khi cắm thêm thanh RAM thứ hai."
			};
		}
		if (fl.Contains("hdr") || k == "disp.hdr")
		{
			bool flag12 = text.Contains("bật") || (text.Contains("hỗ trợ") && !text.Contains("không"));
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (DẢI TƯƠNG PHẢN ĐỘNG RỘNG HDR)",
				CurrentState = (flag12 ? "Trạng thái hiện tại: HỖ TRỢ / ĐANG BẬT HDR" : "Trạng thái hiện tại: CHẾ ĐỘ TIÊU CHUẨN SDR"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT HDR (High Dynamic Range):",
				WhenOnText = "Mở rộng dải độ sáng và độ sâu màu (10-bit), tái hiện chi tiết vùng sáng rực và vùng tối sâu trong phim điện ảnh HDR10/Dolby Vision và các tựa game hiện đại.",
				WhenOffTitle = "⚪ Khi TẮT HDR (Chạy chế độ SDR tiêu chuẩn):",
				WhenOffText = "Hiển thị dải màu sRGB tiêu chuẩn ổn định, đồng nhất màu sắc cho công việc văn phòng, thiết kế đồ họa web và tiết kiệm điện năng đèn nền màn hình hơn."
			};
		}
		if (fl.Contains("dhcp"))
		{
			bool flag13 = text.Contains("bật") || text.Contains("có") || text.Contains("enabled") || text.Contains("yes");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (CẤP ĐỊA CHỈ MẠNG TỰ ĐỘNG DHCP)",
				CurrentState = (flag13 ? "Trạng thái hiện tại: ĐANG BẬT DHCP (IP Động tự động)" : "Trạng thái hiện tại: ĐANG TẮT DHCP (IP Tĩnh thủ công)"),
				WhenOnTitle = "\ud83d\udfe2 Khi BẬT DHCP (Dynamic IP):",
				WhenOnText = "Máy tự động nhận địa chỉ IP, Subnet Mask, Gateway và DNS từ Router ngay khi cắm dây mạng hoặc bắt Wi-Fi, kết nối tức thì ở mọi nơi mà không lo trùng IP.",
				WhenOffTitle = "⚪ Khi TẮT DHCP (Static IP):",
				WhenOffText = "Sử dụng địa chỉ IP cố định do người dùng tự đặt: hữu ích khi làm máy chủ nội bộ, chia sẻ máy in LAN hoặc mở cổng (Port Forwarding) cố định trên Router."
			};
		}
		if (Regex.IsMatch(text, "^(đang bật|bật|đang tắt|tắt|có|không|enabled|disabled|yes|no|on|off|hỗ trợ|không hỗ trợ)\\b"))
		{
			bool flag14 = text.StartsWith("đang bật") || text.StartsWith("bật") || text.StartsWith("có") || text.StartsWith("enabled") || text.StartsWith("yes") || text.StartsWith("on") || text.StartsWith("hỗ trợ");
			return new StateToggleInfo
			{
				Header = "\ud83d\udd00 Ý NGHĨA TRẠNG THÁI BẬT / TẮT (" + f.ToUpperInvariant() + ")",
				CurrentState = (flag14 ? ("Trạng thái trên máy: ĐANG BẬT / CÓ HIỆU LỰC (" + val + ")") : ("Trạng thái trên máy: ĐANG TẮT / KHÔNG KÍCH HOẠT (" + val + ")")),
				WhenOnTitle = "\ud83d\udfe2 Ý nghĩa khi BẬT (Có / Kích hoạt):",
				WhenOnText = "Tính năng hoặc cơ chế phần cứng '" + f + "' được kích hoạt và tham gia trực tiếp vào quá trình xử lý, cung cấp đầy đủ tập lệnh/chức năng tương ứng cho hệ điều hành và ứng dụng.",
				WhenOffTitle = "⚪ Ý nghĩa khi TẮT (Không / Ngắt):",
				WhenOffText = "Hệ thống bỏ qua hoặc không sử dụng cơ chế '" + f + "', vận hành theo nhánh tiêu chuẩn của Windows để giảm tải tài nguyên hoặc phù hợp với thiết kế phần cứng hiện tại."
			};
		}
		return null;
	}
}
