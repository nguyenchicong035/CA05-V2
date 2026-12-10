using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class PrinterFixCore
{
	public enum IssueKind
	{
		QueuePaused,
		WorkOffline,
		SnmpFalseOffline,
		OfflineUnreachable,
		SpoolerStopped,
		SpoolerDisabled,
		SpoolerCrashLoop,
		StuckJobs,
		PortWsd,
		PortUnreachable,
		DriverMissing,
		NoDefaultPrinter,
		DefaultIsVirtual,
		PaperJam,
		PaperOut,
		PaperProblem,
		NoToner,
		TonerLow,
		DoorOpen,
		OutputBinFull,
		OutOfMemory,
		UserIntervention,
		ManualFeed,
		NotAvailable,
		NetworkUnreachable,
		GenericError
	}

	public sealed class PrinterIssue
	{
		public IssueKind Kind;

		public string Title;

		public string Detail;

		public bool Fixable;

		public bool NeedsConsent;

		public bool IsHardwareFault;

		public bool IsWarning;

		public string ManualAction;
	}

	public sealed class QueueInput
	{
		public int PrinterState;

		public bool WorkOffline;

		public bool IsPaused;

		public int JobCount;

		public int StuckJobCount;

		public List<string> StuckJobNames = new List<string>();

		public bool SpoolerRunning;

		public string SpoolerStartType = "";

		public int SpoolerRestartFailures;

		public bool DriverInstalled;

		public string DriverName = "";

		public string PortName = "";

		public bool PortIsWsd;

		public bool PortSnmpEnabled;

		public bool? PrinterReachable;

		public bool IsDefault;

		public bool IsVirtual;

		public bool IsNetwork;

		public bool HasPhysicalPrinter;
	}

	public sealed class UsbPrintPort
	{
		public string PortName = "";

		public string DeviceId = "";

		public bool Present;

		public bool IsCanon => DeviceId.IndexOf("VID_04A9", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	public const int StPaused = 1;

	public const int StError = 2;

	public const int StPendingDeletion = 4;

	public const int StPaperJam = 8;

	public const int StPaperOut = 16;

	public const int StManualFeed = 32;

	public const int StPaperProblem = 64;

	public const int StOffline = 128;

	public const int StIoActive = 256;

	public const int StBusy = 512;

	public const int StPrinting = 1024;

	public const int StOutputBinFull = 2048;

	public const int StNotAvailable = 4096;

	public const int StWaiting = 8192;

	public const int StProcessing = 16384;

	public const int StInitializing = 32768;

	public const int StWarmingUp = 65536;

	public const int StTonerLow = 131072;

	public const int StNoToner = 262144;

	public const int StPagePunt = 524288;

	public const int StUserIntervention = 1048576;

	public const int StOutOfMemory = 2097152;

	public const int StDoorOpen = 4194304;

	public const int StServerUnknown = 8388608;

	public const int StPowerSave = 16777216;

	public const int StServerOffline = 33554432;

	public const int JobPaused = 1;

	public const int JobError = 2;

	public const int JobDeleting = 4;

	public const int JobSpooling = 8;

	public const int JobPrinting = 16;

	public const int JobOffline = 32;

	public const int JobPaperOut = 64;

	public const int JobPrinted = 128;

	public const int JobDeleted = 256;

	public const int JobBlocked = 512;

	public const int JobUserIntervention = 1024;

	public const int JobRestart = 2048;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<PrinterIssue> AnalyzeQueue(QueueInput q)
	{
		if (q == null)
		{
			return new List<PrinterIssue>();
		}
		List<PrinterIssue> list = new List<PrinterIssue>();
		int printerState = q.PrinterState;
		if ((printerState & 8) != 0)
		{
			list.Add(Hw(IssueKind.PaperJam, "Kẹt giấy (Paper Jam)", "Máy in báo kẹt giấy (PrinterState PAPER_JAM 0x8) — giấy mắc trong máy, job không in được.", "Mở nắp trước của máy in, lấy hết giấy kẹt ra (kéo nhẹ theo chiều giấy chạy, không giật ngược), đóng kín nắp, rồi bấm “Kiểm tra lại”. Xem màn hình máy in để biết vị trí kẹt chính xác (khay giấy / nắp trước / khay ra)."));
		}
		if ((printerState & 0x10) != 0)
		{
			list.Add(Hw(IssueKind.PaperOut, "Hết giấy (Paper Out)", "Máy in báo hết giấy (PrinterState PAPER_OUT 0x10).", "Nạp giấy đúng khổ vào khay giấy (xem màn hình máy in để biết khay nào hết), rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x40) != 0)
		{
			list.Add(Hw(IssueKind.PaperProblem, "Lỗi giấy (Paper Problem)", "Máy in báo lỗi giấy (PrinterState PAPER_PROBLEM 0x40) — sai khổ giấy / giấy lệch / khay sai.", "Kiểm tra khổ giấy + khay giấy đúng với lệnh in, rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x40000) != 0)
		{
			list.Add(Hw(IssueKind.NoToner, "Hết mực/toner (No Toner)", "Máy in báo hết mực/toner (PrinterState NO_TONER 0x40000).", "Thay hộp mực/toner mới (xem màn hình máy in để biết màu nào hết), rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x20000) != 0)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.TonerLow,
				Title = "Mực thấp (Toner Low)",
				Detail = "Máy in báo mực thấp (PrinterState TONER_LOW 0x20000) — cảnh báo, chưa chặn in.",
				Fixable = false,
				IsHardwareFault = true,
				IsWarning = true,
				ManualAction = "Chuẩn bị hộp mực mới (xem màn hình máy in để biết màu nào thấp); vẫn in tiếp được cho tới khi hết mực — sau khi thay mực, bấm “Kiểm tra lại”."
			});
		}
		if ((printerState & 0x400000) != 0)
		{
			list.Add(Hw(IssueKind.DoorOpen, "Cửa máy in đang mở (Door Open)", "Máy in báo cửa/nắp đang mở (PrinterState DOOR_OPEN 0x400000).", "Đóng kín tất cả cửa/nắp máy in (nắp trước + nắp trên), rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x800) != 0)
		{
			list.Add(Hw(IssueKind.OutputBinFull, "Khay giấy ra đã đầy (Output Bin Full)", "Máy in báo khay giấy ra đã đầy (PrinterState OUTPUT_BIN_FULL 0x800).", "Lấy hết giấy ở khay giấy ra, rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x200000) != 0)
		{
			list.Add(Hw(IssueKind.OutOfMemory, "Máy in hết bộ nhớ (Out of Memory)", "Máy in báo hết bộ nhớ (PrinterState OUT_OF_MEMORY 0x200000) — file in quá nặng.", "Chia nhỏ file in / giảm độ phân giải / in từng phần, rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x20) != 0)
		{
			list.Add(Hw(IssueKind.ManualFeed, "Đang chờ nạp giấy tay (Manual Feed)", "Máy in đang chờ nạp giấy tay (PrinterState MANUAL_FEED 0x20).", "Nạp 1 tờ giấy vào khe nạp tay theo hướng dẫn trên màn hình máy in, rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x100000) != 0)
		{
			list.Add(Hw(IssueKind.UserIntervention, "Máy in cần can thiệp (User Intervention)", "Máy in báo cần can thiệp người dùng (PrinterState USER_INTERVENTION 0x100000).", "Xem màn hình / đèn báo trên máy in và làm theo hướng dẫn của máy, rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x1000) != 0)
		{
			list.Add(Hw(IssueKind.NotAvailable, "Máy in không khả dụng (Not Available)", "Máy in báo không khả dụng (PrinterState NOT_AVAILABLE 0x1000) — có thể tắt nguồn / rút cáp / chưa nhận USB.", "Kiểm tra máy in đã bật nguồn, cáp USB/mạng cắm chặt (đèn mạng sáng), rồi bấm “Kiểm tra lại”."));
		}
		if ((printerState & 0x800000) != 0)
		{
			list.Add(Hw(IssueKind.NotAvailable, "Máy chủ in không xác định (Server Unknown)", "Máy in báo máy chủ in không xác định (PrinterState SERVER_UNKNOWN 0x800000).", "Kiểm tra máy chủ in / máy chia sẻ máy in có đang bật và cùng mạng không, rồi bấm “Kiểm tra lại”."));
		}
		if (q.IsPaused || (printerState & 1) != 0)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.QueuePaused,
				Title = "Hàng đợi đang tạm dừng (Paused)",
				Detail = "Hàng đợi bị tạm dừng — job xếp hàng nhưng không in.",
				Fixable = true,
				ManualAction = ""
			});
		}
		if (q.WorkOffline)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.WorkOffline,
				Title = "Máy in đang ở chế độ “Use Printer Offline”",
				Detail = "Cờ WorkOffline đang bật — Windows giữ job lại thay vì gửi tới máy in.",
				Fixable = true,
				ManualAction = ""
			});
		}
		if (!q.SpoolerRunning)
		{
			if (string.Equals(q.SpoolerStartType, "Disabled", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(new PrinterIssue
				{
					Kind = IssueKind.SpoolerDisabled,
					Title = "Print Spooler bị đặt Disabled",
					Detail = "Dịch vụ Print Spooler đang dừng VÀ bị đặt Disabled — không tự chạy lại được.",
					Fixable = true,
					ManualAction = ""
				});
			}
			else
			{
				list.Add(new PrinterIssue
				{
					Kind = IssueKind.SpoolerStopped,
					Title = "Print Spooler đang dừng",
					Detail = "Dịch vụ Print Spooler không chạy — không in được gì (lỗi 0x000006ba khi in).",
					Fixable = true,
					ManualAction = ""
				});
			}
		}
		else if (q.SpoolerRestartFailures >= 2)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.SpoolerCrashLoop,
				Title = "Spooler vừa chạy đã dừng lại (nghi driver/print processor hỏng)",
				Detail = "Spooler đã khởi động lại " + q.SpoolerRestartFailures + " lần nhưng vẫn dừng — CA05 DỪNG vòng lặp khởi động lại để không lặp vô hạn.",
				Fixable = false,
				ManualAction = "Gỡ driver máy in nghi hỏng (có đồng ý) / đặt lại print processor về winprint, rồi khởi động lại spooler. Nếu không rõ driver nào, dùng “Mở trình khắc phục sự cố Windows” để leo thang. Sau đó bấm “Kiểm tra lại”."
			});
		}
		if (q.StuckJobCount > 0)
		{
			string text = ((q.StuckJobNames != null && q.StuckJobNames.Count > 0) ? ("Tài liệu kẹt: " + string.Join(", ", q.StuckJobNames.Take(10)) + ((q.StuckJobNames.Count > 10) ? " …" : "")) : "");
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.StuckJobs,
				Title = "Hàng đợi kẹt: " + q.StuckJobCount + " job không in được (Error/Deleting/Spooling)",
				Detail = "Có job kẹt ở đầu hàng đợi, chặn các job sau. Xóa hàng đợi sẽ MẤT các tài liệu này — cần đồng ý trước. " + text,
				Fixable = true,
				NeedsConsent = true,
				ManualAction = ""
			});
		}
		if (q.PortIsWsd)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.PortWsd,
				Title = "Đang dùng cổng WSD (dễ mất kết nối)",
				Detail = "Cổng " + (string.IsNullOrWhiteSpace(q.PortName) ? "WSD" : q.PortName) + " dùng WSD — phụ thuộc multicast discovery, hay bị “mồ côi” sau khi router đổi IP/DHCP.",
				Fixable = false,
				ManualAction = "Tìm IP hiện tại của máy in (màn hình máy in / trang cấu hình mạng / router), rồi bấm “Chuyển sang cổng TCP/IP” với địa chỉ đó. Giữ cổng WSD cũ cho tới khi cổng mới in được. Sau đó bấm “Kiểm tra lại”."
			});
		}
		if (q.PrinterReachable == false)
		{
			if (q.PortSnmpEnabled && q.IsNetwork)
			{
				list.Add(new PrinterIssue
				{
					Kind = IssueKind.OfflineUnreachable,
					Title = "Máy in báo Offline và không tới được",
					Detail = "Ping/TCP tới máy in thất bại — kiểm tra nguồn/cáp/mạng trước, đừng chỉ gạt cờ Offline.",
					Fixable = false,
					ManualAction = "Kiểm tra máy in đã bật, cùng Wi-Fi/mạng với máy tính, cáp mạng cắm chặt; khởi động lại máy in + router, rồi bấm “Kiểm tra lại”."
				});
			}
			else if (q.IsNetwork)
			{
				list.Add(new PrinterIssue
				{
					Kind = IssueKind.NetworkUnreachable,
					Title = "Máy in mạng không tới được",
					Detail = "Ping/TCP tới máy in thất bại (router / Wi-Fi / DHCP / tường lửa).",
					Fixable = false,
					ManualAction = L("Khởi động lại máy in + router, kiểm tra cùng Wi-Fi/mạng con, kiểm tra tường lửa; rồi bấm “Kiểm tra lại”. Nếu là máy in chia sẻ và báo lỗi 0x0000011b: nên đồng bộ cập nhật 2 máy / dùng driver Type 4 / kết nối trực tiếp bằng IP. CA05 KHÔNG tự hạ RpcAuthnLevelPrivacyEnabled khi chưa hỏi — chỉ nút “Sửa lỗi máy in chia sẻ LAN” / bước chia sẻ của “Sửa tất cả” đặt về 0 sau khi bạn đồng ý (có hoàn tác).", "Restart the printer + router, check both are on the same Wi-Fi/subnet, check the firewall; then click “Check again”. For a shared printer with error 0x0000011b: update both PCs to the same level / use a Type 4 driver / connect directly by IP. CA05 never lowers RpcAuthnLevelPrivacyEnabled without asking — only the “LAN shared printer fix” button / the sharing step of “Fix all” sets it to 0 after you agree (undoable).")
				});
			}
		}
		else if (q.PrinterReachable == true && q.PortSnmpEnabled && (printerState & 0x80) != 0 && q.IsNetwork)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.SnmpFalseOffline,
				Title = "Báo Offline nhưng ping được (SNMP false-offline)",
				Detail = "Máy in tới được qua mạng nhưng vẫn báo Offline — có thể do SNMP trên cổng TCP/IP báo sai.",
				Fixable = true,
				ManualAction = ""
			});
		}
		if (!q.DriverInstalled)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.DriverMissing,
				Title = "Driver của máy in thiếu / không tải được (“Driver is unavailable”)",
				Detail = "Driver “" + (string.IsNullOrWhiteSpace(q.DriverName) ? "(không rõ tên)" : q.DriverName) + "” không có trong danh sách driver đã cài.",
				Fixable = false,
				ManualAction = "Chọn file INF của driver hãng (nút “Cài driver từ file INF…”) hoặc tải driver từ trang hãng, rồi cài lại. CA05 không tự bịa driver, không gỡ driver đang dùng nếu không có đồng ý. Sau đó bấm “Kiểm tra lại”."
			});
		}
		if (q.IsDefault && q.IsVirtual && q.HasPhysicalPrinter)
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.DefaultIsVirtual,
				Title = "Máy in mặc định đang là máy in ảo",
				Detail = "Mặc định hiện là máy in ảo (Print to PDF / XPS / Fax / OneNote) trong khi máy có máy in vật lý — job có thể đi nhầm chỗ.",
				Fixable = false,
				ManualAction = "Chọn máy in vật lý trong danh sách rồi bấm “Đặt làm máy in mặc định”. Sau đó bấm “Kiểm tra lại”."
			});
		}
		if ((printerState & 2) != 0 && !list.Any((PrinterIssue i) => i.IsHardwareFault))
		{
			list.Add(new PrinterIssue
			{
				Kind = IssueKind.GenericError,
				Title = "Máy in báo lỗi chung (ERROR)",
				Detail = "PrinterState có cờ ERROR 0x2 nhưng không có cờ lỗi cụ thể nào.",
				Fixable = false,
				ManualAction = "Xem màn hình / đèn báo trên máy in; nếu máy in tự báo lỗi, xử lý theo máy in. Bấm “Kiểm tra lại” sau khi xử lý."
			});
		}
		return list;
	}

	private static PrinterIssue Hw(IssueKind kind, string title, string detail, string manualAction)
	{
		return new PrinterIssue
		{
			Kind = kind,
			Title = title,
			Detail = detail,
			Fixable = false,
			IsHardwareFault = true,
			ManualAction = manualAction
		};
	}

	public static bool HasPrimaryHardwareFault(List<PrinterIssue> issues)
	{
		if (issues == null)
		{
			return false;
		}
		foreach (PrinterIssue issue in issues)
		{
			if (issue.IsHardwareFault && !issue.IsWarning)
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsStuckJob(int jobStatusMask, double ageMinutes)
	{
		if ((jobStatusMask & 6) != 0)
		{
			return true;
		}
		if ((jobStatusMask & 8) != 0 && ageMinutes >= 5.0)
		{
			return true;
		}
		return false;
	}

	public static bool IsCanonCaptPrinter(string queueName, string driverName)
	{
		string text = (queueName + " | " + driverName).ToUpperInvariant().Replace(" ", "");
		if (!text.Contains("CANON") && !text.Contains("LBP"))
		{
			return false;
		}
		if (text.Contains("CAPT"))
		{
			return true;
		}
		return Regex.IsMatch(text, "LBP(1120|2900|3000|3010|3018|3050|3100|3108|3150|3200|3250|3300|5000|5050|6000|6018|6020|6030|7010C|7018C|9100C)");
	}

	public static string PickCaptPort(string currentPort, IEnumerable<UsbPrintPort> ports)
	{
		List<UsbPrintPort> list = (ports ?? Enumerable.Empty<UsbPrintPort>()).Where((UsbPrintPort p) => p != null && p.Present && p.IsCanon && !string.IsNullOrWhiteSpace(p.PortName)).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		UsbPrintPort usbPrintPort = list.FirstOrDefault((UsbPrintPort p) => string.Equals(p.PortName, (currentPort ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
		if (usbPrintPort != null)
		{
			return usbPrintPort.PortName;
		}
		return list.OrderBy((UsbPrintPort p) => p.PortName, StringComparer.OrdinalIgnoreCase).First().PortName;
	}

	public static bool IsWsdPort(string portName)
	{
		if (!string.IsNullOrWhiteSpace(portName))
		{
			return portName.Trim().StartsWith("WSD-", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsVirtualPrinter(string queueName, string driverName, string portName)
	{
		string input = (queueName + " | " + driverName).ToLowerInvariant();
		string text = (portName ?? "").Trim().ToLowerInvariant();
		if (IsVirtualPrinter(queueName))
		{
			return true;
		}
		if (Regex.IsMatch(input, "\\bpdf\\b|xps|onenote|evernote|\\bfax\\b|document writer|image writer|snagit|cutepdf|bullzip|dopdf|novapdf|microsoft print to"))
		{
			return true;
		}
		if (text.Length == 0)
		{
			return false;
		}
		switch (text)
		{
		default:
			if (!text.StartsWith("xpsport") && !text.StartsWith("shrfax") && !text.StartsWith("onenote") && !text.Contains("pdf"))
			{
				if (!text.StartsWith("usb") && !text.StartsWith("lpt") && !text.StartsWith("com") && !text.StartsWith("dot4") && !text.StartsWith("wsd") && !text.StartsWith("ip_") && !text.StartsWith("tcp") && !text.StartsWith("\\\\") && !text.StartsWith("http") && !Regex.IsMatch(text, "^\\d{1,3}(\\.\\d{1,3}){3}") && text.EndsWith(":"))
				{
					return text.Contains("_");
				}
				return false;
			}
			goto case "nul:";
		case "nul:":
		case "file:":
		case "portprompt:":
			return true;
		}
	}

	public static bool IsVirtualPrinter(string queueName)
	{
		if (string.IsNullOrWhiteSpace(queueName))
		{
			return false;
		}
		string text = queueName.ToLowerInvariant();
		if (!text.Contains("print to pdf") && !text.Contains("xps") && !text.Contains("fax") && !text.Contains("onenote") && !text.Contains("microsoft print"))
		{
			return text.Contains("send to onenote");
		}
		return true;
	}

	public static string EventIdHint(int eventId, string logName)
	{
		string text = (logName ?? "").ToLowerInvariant();
		if (text.Contains("printservice"))
		{
			return eventId switch
			{
				808 => "Spooler không tải được file driver (thiếu DLL / driver hỏng) — cần cài lại driver.", 
				215 => "Cài đặt driver máy in thất bại.", 
				851 => "Chính sách Point-and-Print từ chối cài driver (cần IT/quyết định phía host).", 
				315 => "Chia sẻ máy in thất bại.", 
				372 => "Job in thất bại.", 
				373 => "Job in bị hủy.", 
				812 => "Spooler không tải được print processor.", 
				_ => "Lỗi máy in #" + eventId + " (xem chi tiết trong Event Viewer → Microsoft-Windows-PrintService/Admin).", 
			};
		}
		if (text.Contains("system"))
		{
			return eventId switch
			{
				7031 => "Dịch vụ Print Spooler bị crash (tự dừng bất ngờ).", 
				7032 => "Spooler crash và được khởi động lại.", 
				7000 => "Spooler không khởi động được.", 
				7009 => "Spooler khởi động quá chậm (timeout).", 
				_ => "Lỗi hệ thống #" + eventId + " (xem chi tiết trong Event Viewer → System).", 
			};
		}
		return "Lỗi #" + eventId + ".";
	}

	public static string ErrorCodeHint(string code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return "";
		}
		return code.Trim().ToLowerInvariant().Replace("0x", "")
			.Replace("0X", "") switch
		{
			"7e" => "0x0000007e ERROR_MOD_NOT_FOUND — thiếu file DLL của driver / driver sai kiến trúc (thường là phía host/máy chủ in). Sửa ở phía host: cài lại driver đúng kiến trúc. PrintService/Admin 808 với 0x7e là cùng lỗi này.", 
			"11b" => L("0x0000011b — máy khách/máy chủ bất đồng mức xác thực RPC (PrintNightmare, CVE-2021-1678). Cách an toàn (IT/phía host): đồng bộ cập nhật + khởi động lại 2 máy, dùng driver Type 4 / package-aware, hoặc kết nối trực tiếp bằng IP. CA05 KHÔNG tự hạ RpcAuthnLevelPrivacyEnabled khi chưa hỏi — bước sửa chia sẻ LAN chỉ đặt về 0 sau khi bạn đồng ý (có hoàn tác).", "0x0000011b — client/server disagree on the RPC authentication level (PrintNightmare, CVE-2021-1678). Safe fix (IT/host side): update + restart both PCs, use a Type 4 / package-aware driver, or connect directly by IP. CA05 never lowers RpcAuthnLevelPrivacyEnabled without asking — the LAN sharing fix sets it to 0 only after you agree (undoable)."), 
			"2" => "0x00000002 ERROR_FILE_NOT_FOUND — hàng đợi hỏng / thiếu file driver. Xóa hàng đợi (có đồng ý) + cài lại driver.", 
			"6ba" => "0x000006ba — Print Spooler không chạy. Khởi động lại spooler + đặt StartType = Automatic.", 
			"6" => "0x00000006 ERROR_INVALID_HANDLE — profile máy in hỏng / handle cũ. Dừng spooler, xóa hàng đợi, gỡ hàng đợi + driver (có đồng ý), thêm lại máy in.", 
			"3e3" => "0x000003e3 ERROR_OPERATION_ABORTED — spool hỏng / driver lệch / cổng lỗi (không có bài Microsoft riêng cho mã này). Khởi động lại spooler + xóa hàng đợi + cài lại driver + kiểm tra cổng.", 
			"709" => "0x00000709 ERROR_INVALID_PRINTER_NAME — kết nối máy in chia sẻ qua CNAME alias thay vì hostname thật, hoặc xung đột máy in mặc định. Kết nối lại bằng UNC \\\\HostnameThật\\\\ShareName; tắt “Let Windows manage my default printer” trước khi đặt mặc định.", 
			"bc4" => "0x00000bc4 — không tìm thấy máy in (thường sau Win11 22H2+, RPC-over-TCP). Sửa ở cấp IT policy: Configure RPC connection settings → RPC over named pipes — CA05 không tự đổi policy này.", 
			_ => "Mã Win32 chung “" + code + "” — cần đối chiếu ngữ cảnh (mã này không riêng cho máy in).", 
		};
	}
}
