using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class GuessNotice
{
	private static readonly Regex RxModelConf = new Regex("\\(\\s*([^,()]+?)\\s*,\\s*(?:độ chắc|confidence)\\s*:\\s*([^)]+?)\\s*\\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxGemini = new Regex("gemini[\\w\\.\\-]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxGuessPrefix = new Regex("^\\s*(?:phỏng đoán|estimated guess)\\s*[:\\-–]?\\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxGuessTail = new Regex("\\s+-\\s+(?:biến thể|variant)\\b|\\s+·\\s+(?:Độ tin cậy|Confidence)\\b|\\s+\\(tra theo\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static bool En => LanguageManager.IsEnglish;

	public static string BadgeText
	{
		get
		{
			if (!En)
			{
				return "Phỏng đoán AI  ›";
			}
			return "AI estimate  ›";
		}
	}

	public static string TagText
	{
		get
		{
			if (!En)
			{
				return "Phỏng đoán AI";
			}
			return "AI estimate";
		}
	}

	public static string EstimateBadgeText
	{
		get
		{
			if (!En)
			{
				return "Ước lượng  ›";
			}
			return "Approx.  ›";
		}
	}

	public static string BadgeTip
	{
		get
		{
			if (!En)
			{
				return "Số này KHÔNG đo trên máy. Bấm để xem lý do, mô hình AI, độ tin cậy và nút tra Google đối chiếu.";
			}
			return "This value is NOT measured on this machine. Click to see why, the AI model, confidence and a Google cross-check.";
		}
	}

	public static string PillTip
	{
		get
		{
			if (!En)
			{
				return "Giá trị phỏng đoán, không đo trên máy này. Bấm (hoặc nhấn Enter) để xem nguồn và cách kiểm lại.";
			}
			return "Estimated value, not measured on this machine. Click (or press Enter) to see the source and how to verify it.";
		}
	}

	public static GuessContext Infer(string page)
	{
		return (page ?? "").Trim().ToLowerInvariant() switch
		{
			"disp" => GuessContext.Panel, 
			"ram" => GuessContext.Ram, 
			"gpu" => GuessContext.Gpu, 
			"disk" => GuessContext.Disk, 
			_ => GuessContext.Generic, 
		};
	}

	public static string Summary(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Panel:
			if (!En)
			{
				return "Giá trị phỏng đoán - có thể không chuẩn. Đây là dữ liệu suy ra từ CSDL tấm nền CA05 / AI (Gemini) theo mã tấm nền, không đo trực tiếp trên máy này. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Estimated value - may be inaccurate. It is inferred from the CA05 panel database / AI (Gemini) by panel code, not measured on this machine. Verify it on the manufacturer's spec page.";
		case GuessContext.Disk:
			if (!En)
			{
				return "Giá trị phỏng đoán - có thể không chuẩn. Đây là dữ liệu suy ra từ dữ liệu web CA05 theo model ổ, không đo trực tiếp trên máy này. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Estimated value - may be inaccurate. It is inferred from CA05 web data by drive model, not measured on this machine. Verify it on the manufacturer's spec page.";
		case GuessContext.Ram:
			if (!En)
			{
				return "Giá trị phỏng đoán - có thể không chuẩn. Đây là dữ liệu suy ra từ dữ liệu web CA05 theo Part Number, không đọc trực tiếp từ thanh RAM. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Estimated value - may be inaccurate. It is inferred from CA05 web data by Part Number, not read from the module. Verify it on the manufacturer's spec page.";
		case GuessContext.Gpu:
			if (!En)
			{
				return "Giá trị phỏng đoán - có thể không chuẩn. Đây là dữ liệu lấy từ CSDL tham chiếu GPU theo Device ID, không đọc trực tiếp từ card. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Estimated value - may be inaccurate. It comes from the GPU reference database by Device ID, not read from the card. Verify it on the manufacturer's spec page.";
		case GuessContext.Estimate:
			if (!En)
			{
				return "Giá trị ước lượng - có thể không chuẩn. Đây là số CA05 tự tính từ các số đo liên quan, không đo trực tiếp. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Approximate value - may be inaccurate. CA05 calculates it from related readings; it is not measured directly. Verify it on the manufacturer's spec page.";
		default:
			if (!En)
			{
				return "Giá trị phỏng đoán - có thể không chuẩn. Đây là dữ liệu suy ra từ dữ liệu web / AI theo mã linh kiện, không đo trực tiếp trên máy này. Nên kiểm lại trên trang thông số của hãng.";
			}
			return "Estimated value - may be inaccurate. It is inferred from web data / AI by part code, not measured on this machine. Verify it on the manufacturer's spec page.";
		}
	}

	public static string Title(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Disk:
			if (!En)
			{
				return "✨ Số liệu phỏng đoán (AI) - không phải đo trên máy";
			}
			return "✨ Estimated spec (AI) - not measured on this machine";
		case GuessContext.Panel:
			if (!En)
			{
				return "✨ Thông số tấm nền phỏng đoán - không phải đo trên máy";
			}
			return "✨ Estimated panel spec - not measured on this machine";
		case GuessContext.Ram:
			if (!En)
			{
				return "✨ Thông số RAM phỏng đoán theo Part Number - không đọc từ thanh RAM";
			}
			return "✨ Estimated RAM spec (by part number) - not read from the module";
		case GuessContext.Gpu:
			if (!En)
			{
				return "✨ Một số thông số GPU là số tham chiếu (phỏng đoán) - không đọc từ card";
			}
			return "✨ Some GPU specs are reference estimates - not read from the card";
		default:
			if (!En)
			{
				return "✨ Số liệu phỏng đoán - không phải đo trên máy";
			}
			return "✨ Estimated value - not measured on this machine";
		}
	}

	public static string Note(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Disk:
			if (!En)
			{
				return "Có thể không chính xác. Bấm vào badge để xem chi tiết nguồn & độ chắc.";
			}
			return "May be inaccurate. Click the badge for the source & confidence.";
		case GuessContext.Panel:
			if (!En)
			{
				return "Windows / EDID không khai báo độ sáng, loại tấm nền, tương phản, dải màu. Số này tra từ dữ liệu web / AI theo mã tấm nền (biến thể thật có thể khác) nên có thể sai. Muốn chắc: hỏi người bán, xem datasheet hoặc bấm nút Google để đối chiếu.";
			}
			return "Windows / EDID do not report brightness, panel type, contrast or gamut. These values come from web data / AI by panel code (the real variant may differ) and may be wrong. To be sure: ask the seller, check the datasheet, or press the Google button.";
		case GuessContext.Ram:
			if (!En)
			{
				return "Bus, timing, điện áp, rank tra từ dữ liệu web / AI theo Part Number chứ không đọc từ SPD của thanh RAM, có thể khác thực tế. Bấm nút Google để đối chiếu.";
			}
			return "Bus, timings, voltage and rank come from web data / AI by the Part Number, not from the module's SPD, so they may differ from the real module. Press the Google button to verify.";
		case GuessContext.Gpu:
			if (!En)
			{
				return "Các dòng ghi \"Phỏng đoán\" lấy từ cơ sở dữ liệu tham chiếu theo Device ID. Card dùng chung ID có thể khác nhau (bus, bộ nhớ...). Cần chắc chắn thì đối chiếu thông tin trên card / người bán.";
			}
			return "Rows marked \"estimated\" come from a reference database by Device ID. Cards sharing the same ID can differ (bus width, memory...). Check the card / seller's listing if it matters.";
		default:
			if (!En)
			{
				return "Tra từ dữ liệu web / AI theo mã linh kiện nên có thể sai. Vui lòng kiểm tra lại (hỏi người bán hoặc bấm nút tra cứu Google) trước khi dùng làm căn cứ.";
			}
			return "Looked up from web data / AI by part code, so it can be wrong. Please double-check (ask the seller, or use the lookup button) before relying on it.";
		}
	}

	public static bool IsWebGuessText(string value)
	{
		if (!string.IsNullOrEmpty(value))
		{
			if (value.IndexOf("phỏng đoán", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return value.IndexOf("estimated guess", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}
		return false;
	}

	public static string DisplayValue(string value)
	{
		if (!IsWebGuessText(value))
		{
			return value;
		}
		return "≈ " + ShortValue(value);
	}

	public static string ShortValue(string value)
	{
		string text = StripGuessWord(value);
		Match match = RxGuessTail.Match(text);
		if (match.Success && match.Index > 0)
		{
			text = text.Substring(0, match.Index);
		}
		return text.Trim().TrimEnd(new char[3] { '·', '-', ' ' });
	}

	public static string StripGuessWord(string value)
	{
		string input = (value ?? "").Trim();
		return RxGuessPrefix.Replace(input, "").Trim();
	}

	public static GuessDetail Build(GuessContext ctx, string attribute, string value, string source, string googleUrl, string lookupSubject)
	{
		string text = (source ?? "").Trim();
		string text2 = StripGuessWord(value);
		GuessDetail guessDetail = new GuessDetail
		{
			Icon = IconFor(ctx),
			Title = CleanAttribute(attribute, ctx),
			Subtitle = SubtitleFor(ctx, lookupSubject),
			Summary = Summary(ctx),
			BadgeText = ((ctx != GuessContext.Estimate) ? (En ? "AI / WEB DATA ESTIMATE - VERIFY BEFORE USE" : "AI / DỮ LIỆU WEB PHỎNG ĐOÁN - CẦN ĐỐI CHIẾU") : (En ? "APPROXIMATE - NOT MEASURED DIRECTLY, VERIFY" : "ƯỚC LƯỢNG - KHÔNG ĐO TRỰC TIẾP, CẦN ĐỐI CHIẾU")),
			ResultHeader = ((ctx != GuessContext.Estimate) ? (En ? "\ud83c\udfaf 1 · ESTIMATED RESULT" : "\ud83c\udfaf 1 · KẾT QUẢ PHỎNG ĐOÁN") : (En ? "\ud83c\udfaf 1 · APPROXIMATE VALUE" : "\ud83c\udfaf 1 · GIÁ TRỊ ƯỚC LƯỢNG")),
			ValueText = ((text2.Length > 0) ? text2 : "—"),
			ModelLabel = ((ctx != GuessContext.Estimate) ? (En ? "\ud83e\udd16 Model / basis:" : "\ud83e\udd16 Mô hình / cơ sở:") : (En ? "\ud83e\uddee Method:" : "\ud83e\uddee Cách tính:")),
			ConfidenceLabel = (En ? "● Confidence:" : "● Độ tin cậy:"),
			NoteHeader = (En ? "⚠ 2 · IMPORTANT NOTE" : "⚠ 2 · LƯU Ý QUAN TRỌNG"),
			Reason = ReasonFor(ctx),
			Caution = CautionFor(ctx),
			SourceHeader = (En ? "\ud83d\udd0e 3 · DATA SOURCE & LOOKUP" : "\ud83d\udd0e 3 · NGUỒN DỮ LIỆU & TRA CỨU"),
			GoogleButtonText = (En ? "Search Google to cross-check" : "Tra cứu trên Google để đối chiếu")
		};
		string text3 = text + " " + value;
		Match match = RxModelConf.Match(text3);
		if (match.Success)
		{
			guessDetail.ModelText = PrettyModel(match.Groups[1].Value.Trim());
			SetConfidence(guessDetail, match.Groups[2].Value.Trim());
		}
		else
		{
			Match match2 = RxGemini.Match(text3);
			guessDetail.ModelText = (match2.Success ? PrettyModel(match2.Value) : DefaultBasis(ctx));
			SetConfidence(guessDetail, DefaultConfidence(ctx, text3));
		}
		if (text.IndexOf("thông tin thật", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("machine info", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			guessDetail.MachineInfoText = (En ? "\ud83d\udda5 Combined with real data read from this machine" : "\ud83d\udda5 Kèm thông tin thật đọc từ máy này");
		}
		guessDetail.SourceText = SourceTextFor(ctx, text);
		guessDetail.GoogleUrl = ((!string.IsNullOrWhiteSpace(googleUrl)) ? googleUrl.Trim() : BuildGoogleUrl(lookupSubject, guessDetail.Title));
		return guessDetail;
	}

	public static string BuildGoogleUrl(string subject, string attribute)
	{
		string input = (subject + " " + attribute + (En ? " specifications" : " thông số kỹ thuật")).Trim();
		input = Regex.Replace(input, "\\((?:R|TM)\\)|®|™", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		input = Regex.Replace(input, "\\s+", " ").Trim();
		if (input.Length == 0)
		{
			return null;
		}
		List<string> list = new List<string>();
		string[] array = input.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string stringToEscape in array)
		{
			list.Add(Uri.EscapeDataString(stringToEscape));
		}
		return "https://www.google.com/search?q=" + string.Join("+", list);
	}

	private static void SetConfidence(GuessDetail d, string raw)
	{
		switch ((raw ?? "").Trim().ToLowerInvariant())
		{
		case "high":
		case "cao":
			d.ConfidenceLevel = "High";
			d.ConfidenceText = (En ? "High" : "Cao");
			break;
		case "med":
		case "trung binh":
		case "trung bình":
		case "medium":
			d.ConfidenceLevel = "Medium";
			d.ConfidenceText = (En ? "Medium" : "Trung bình");
			break;
		case "thap":
		case "thấp":
		case "low":
			d.ConfidenceLevel = "Low";
			d.ConfidenceText = (En ? "Low" : "Thấp");
			break;
		case "":
			d.ConfidenceLevel = "";
			d.ConfidenceText = "";
			break;
		default:
			d.ConfidenceLevel = "";
			d.ConfidenceText = raw.Trim();
			break;
		}
	}

	private static string PrettyModel(string raw)
	{
		string text = (raw ?? "").Trim();
		if (text.Length == 0)
		{
			return "";
		}
		if (!text.StartsWith("gemini", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		string[] array = text.Split(new char[2] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].Length > 0 && char.IsLetter(array[i][0]))
			{
				array[i] = char.ToUpperInvariant(array[i][0]) + array[i].Substring(1);
			}
		}
		string text2 = string.Join(" ", array);
		if (string.Equals(text2, "Gemini", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Gemini Flash";
		}
		if (!string.Equals(text2, text, StringComparison.Ordinal))
		{
			return text2 + " (" + text + ")";
		}
		return text2;
	}

	private static string DefaultBasis(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Panel:
			if (!En)
			{
				return "Gemini Flash (Google AI Studio) + CSDL tấm nền CA05";
			}
			return "Gemini Flash (Google AI Studio) + CA05 panel database";
		case GuessContext.Gpu:
			if (!En)
			{
				return "CSDL tham chiếu GPU CA05 (theo Device ID)";
			}
			return "CA05 GPU reference database (by Device ID)";
		case GuessContext.Ram:
			if (!En)
			{
				return "Dữ liệu web CA05 (bộ rampart, theo Part Number)";
			}
			return "CA05 web data (rampart set, by Part Number)";
		case GuessContext.Disk:
			if (!En)
			{
				return "Dữ liệu web CA05 (theo model ổ)";
			}
			return "CA05 web data (by drive model)";
		case GuessContext.Estimate:
			if (!En)
			{
				return "CA05 tự tính trên máy này";
			}
			return "Computed by CA05 on this machine";
		default:
			if (!En)
			{
				return "Dữ liệu web CA05";
			}
			return "CA05 web data";
		}
	}

	private static string DefaultConfidence(GuessContext c, string text)
	{
		string text2 = text ?? "";
		if (c == GuessContext.Panel && (text2.IndexOf("biến thể", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("mã EDID", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			return "high";
		}
		return "medium";
	}

	private static string IconFor(GuessContext c)
	{
		return c switch
		{
			GuessContext.Panel => "\ud83d\udda5", 
			GuessContext.Disk => "\ud83d\udcbd", 
			GuessContext.Ram => "\ud83e\udde9", 
			GuessContext.Gpu => "\ud83c\udfae", 
			GuessContext.Estimate => "\ud83d\udcd0", 
			_ => "✨", 
		};
	}

	private static string CleanAttribute(string attribute, GuessContext c)
	{
		string text = Regex.Replace(attribute ?? "", "\\s*\\((?:phỏng đoán|estimated)\\)\\s*", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
		if (text.Length > 0)
		{
			if (!En)
			{
				return text;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}
		switch (c)
		{
		case GuessContext.Panel:
			if (!En)
			{
				return "Thông số tấm nền màn hình";
			}
			return "Display panel spec";
		case GuessContext.Disk:
			if (!En)
			{
				return "Kích thước & Form factor ổ cứng";
			}
			return "Drive size & form factor";
		case GuessContext.Ram:
			if (!En)
			{
				return "Thông số thanh RAM";
			}
			return "RAM module spec";
		case GuessContext.Gpu:
			if (!En)
			{
				return "Thông số GPU tham chiếu";
			}
			return "GPU reference spec";
		case GuessContext.Estimate:
			if (!En)
			{
				return "Số liệu ước lượng";
			}
			return "Approximate value";
		default:
			if (!En)
			{
				return "Số liệu phỏng đoán";
			}
			return "Estimated value";
		}
	}

	private static string SubtitleFor(GuessContext c, string subject)
	{
		string text = Regex.Replace(subject ?? "", "\\s+", " ").Trim();
		string text2 = c switch
		{
			GuessContext.Panel => En ? "Display" : "Màn hình", 
			GuessContext.Disk => En ? "Storage" : "Ổ cứng", 
			GuessContext.Ram => "RAM", 
			GuessContext.Gpu => "GPU", 
			GuessContext.Estimate => En ? "Estimate" : "Ước lượng", 
			_ => En ? "Hardware" : "Phần cứng", 
		};
		if (text.Length <= 0)
		{
			return text2;
		}
		return text2 + "  ·  " + text;
	}

	private static string ReasonFor(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Panel:
			if (!En)
			{
				return "Windows (DXGI) và EDID của tấm nền chỉ khai báo độ phân giải, tần số quét, kích thước, độ sâu màu. Chúng KHÔNG khai báo độ sáng tối đa (nits), loại tấm nền (IPS / OLED / VA / TN), độ tương phản hay dải màu, và không có lệnh nào đo được các thông số này trên máy - nên số được tra theo mã tấm nền.";
			}
			return "Windows (DXGI) and the panel's EDID only declare resolution, refresh rate, size and colour depth. They do NOT report peak brightness (nits), panel type (IPS / OLED / VA / TN), contrast or colour gamut, and no command can measure these on the machine - so the value is looked up by panel code.";
		case GuessContext.Disk:
			if (!En)
			{
				return "Windows chỉ cho biết dung lượng, giao tiếp và tên model. Không có API nào đọc được kích thước vật lý của ổ (M.2 2230 / 2242 / 2280, 2.5\"...), nên form factor được suy ra từ mã model.";
			}
			return "Windows only exposes capacity, interface and model name. There is no API that reads a drive's physical size (M.2 2230 / 2242 / 2280, 2.5\"...), so the form factor is inferred from the model code.";
		case GuessContext.Ram:
			if (!En)
			{
				return "Windows (SMBIOS) không công bố đầy đủ timing, rank, điện áp định mức của thanh RAM từ chip SPD. Các số này được tra theo Part Number chứ không đọc trực tiếp từ SPD.";
			}
			return "Windows (SMBIOS) does not publish the module's SPD timings, rank or rated voltage reliably. These values are looked up by Part Number instead of being read from the SPD chip.";
		case GuessContext.Gpu:
			if (!En)
			{
				return "Driver không công bố mọi thông số kiến trúc (số nhân Shader / RT / Tensor, độ rộng bus, loại bộ nhớ...) cho mọi card. Các dòng ghi \"Phỏng đoán\" lấy từ CSDL tham chiếu theo Device ID, không đọc từ chính card.";
			}
			return "The driver does not expose every architecture figure (shader / RT / Tensor cores, bus width, memory type...) for every card. Rows marked \"estimated\" come from a reference database by Device ID, not from the card itself.";
		case GuessContext.Estimate:
			if (!En)
			{
				return "Máy này (cảm biến, firmware hay Windows) không báo trực tiếp thông số này, nên CA05 suy ra từ các số đo liên quan (tải, công suất, thông số định mức...). Đây là số ước lượng, không phải số đo.";
			}
			return "This machine (its sensors, firmware or Windows) does not report this value directly, so CA05 derives it from related readings (load, power, rated specs...). It is an approximation, not a measurement.";
		default:
			if (!En)
			{
				return "Không có lệnh trực tiếp nào đọc được thông số này từ phần cứng, nên số được tra từ dữ liệu web / AI theo mã linh kiện.";
			}
			return "This value cannot be read from the hardware by a direct command, so it is looked up from web data / AI by part code.";
		}
	}

	private static string CautionFor(GuessContext c)
	{
		switch (c)
		{
		case GuessContext.Panel:
			if (!En)
			{
				return "Cùng một model laptop có thể lắp nhiều tấm nền khác nhau (BOE, AUO, LG, Sharp...), một mã tấm nền cũng có thể có nhiều biến thể - tấm nền thật có thể khác. Muốn chắc: xem datasheet / hỏi người bán, hoặc bấm nút Google.";
			}
			return "The same laptop model can ship with different panels (BOE, AUO, LG, Sharp...), and one panel code can have several variants - the real panel may differ. To be sure: check the datasheet / seller, or use the Google button.";
		case GuessContext.Disk:
			if (!En)
			{
				return "Nhà sản xuất có thể có nhiều phiên bản phần cứng dưới cùng một tên model. Muốn chắc chắn: xem nhãn dán trên ổ.";
			}
			return "Manufacturers may ship several hardware revisions under one model name. Check the label on the drive to be sure.";
		case GuessContext.Ram:
			if (!En)
			{
				return "Hãng đôi khi đổi chip nhớ trong cùng một Part Number, nên timing / rank có thể khác giữa các lô sản xuất.";
			}
			return "Vendors sometimes change memory chips under the same Part Number, so timings / rank can differ between batches.";
		case GuessContext.Gpu:
			if (!En)
			{
				return "Các biến thể laptop dùng chung Device ID có thể khác nhau (TGP, Max-Q, cắt giảm SM, bus bộ nhớ). Cần chắc chắn thì đối chiếu thông tin trên card / người bán.";
			}
			return "Laptop variants sharing a Device ID can differ (TGP, Max-Q, cut-down SMs, memory bus). Compare with the card / seller's listing if it matters.";
		case GuessContext.Estimate:
			if (!En)
			{
				return "Kết quả thay đổi theo tải, nhiệt độ và chế độ nguồn; chỉ nên dùng để tham khảo. Muốn số chính xác: dùng công cụ đo chuyên dụng (VD HWiNFO) hoặc thông số của hãng.";
			}
			return "The result changes with load, temperature and power plan; use it as a reference. For exact figures use a dedicated tool (e.g. HWiNFO) or the manufacturer's specification.";
		default:
			if (!En)
			{
				return "Các biến thể của cùng một model có thể khác nhau, chỉ nên xem đây là số tham khảo.";
			}
			return "Variants of the same model can differ, so treat this as a reference only.";
		}
	}

	private static string SourceTextFor(GuessContext c, string src)
	{
		string text = Regex.Replace(src ?? "", "\\s*[-–]\\s*phỏng đoán\\s*$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
		string text2 = c switch
		{
			GuessContext.Gpu => En ? "[REF] CA05 reference database (compiled from public web data such as TechPowerUp)." : "[REF] CSDL tham chiếu CA05 (tổng hợp từ dữ liệu web công khai như TechPowerUp).", 
			GuessContext.Estimate => En ? "[EST] Calculated by CA05 on this machine from related sensor / Windows readings." : "[EST] CA05 tự tính trên máy này từ các số đo cảm biến / Windows liên quan.", 
			GuessContext.Panel => En ? "[AI] CA05 web data - the server looks panels up with Gemini (Google AI Studio) and public datasheets." : "[AI] Dữ liệu web CA05 - máy chủ tra tấm nền bằng Gemini (Google AI Studio) và datasheet công khai.", 
			_ => En ? "[WEB] CA05 web data (looked up on the CA05 server by part code)." : "[WEB] Dữ liệu web CA05 (máy chủ CA05 tra theo mã linh kiện).", 
		};
		if (text.Length <= 0)
		{
			return text2;
		}
		return text2 + "\n" + text;
	}
}
