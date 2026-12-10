using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class BitLockerTpmPrecheck
{
	public enum WinReState
	{
		Unknown,
		Enabled,
		Disabled
	}

	public enum Diagnosis
	{
		Unknown,
		TpmNotReady,
		EnableWinRe,
		WinReImageMissing
	}

	private static readonly Regex StatusLine = new Regex("^\\s*(?:Windows\\s*RE\\s*status|Trạng\\s*thái\\s*(?:của\\s*)?Windows\\s*RE)\\s*:\\s*(?<v>.*?)\\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);

	private static readonly Regex LocationLine = new Regex("^[ \\t]*(?:Windows[ \\t]*RE[ \\t]*location|Vị[ \\t]*trí[ \\t]*(?:của[ \\t]*)?Windows[ \\t]*RE)[ \\t]*:[ \\t]*(?<v>[^\\r\\n]*?)[ \\t]*\\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static WinReState ParseReagentcStatus(string output)
	{
		if (string.IsNullOrWhiteSpace(output))
		{
			return WinReState.Unknown;
		}
		Match match = StatusLine.Match(output);
		if (!match.Success)
		{
			return WinReState.Unknown;
		}
		string text = match.Groups["v"].Value.Trim().ToLowerInvariant();
		if (text.Length == 0)
		{
			return WinReState.Unknown;
		}
		if (text.StartsWith("disabled") || text.Contains("đã tắt") || text.Contains("vô hiệu") || text == "tắt")
		{
			return WinReState.Disabled;
		}
		if (text.StartsWith("enabled") || text.Contains("đã bật") || text.Contains("đã kích hoạt") || text == "bật")
		{
			return WinReState.Enabled;
		}
		return WinReState.Unknown;
	}

	public static string ParseReagentcLocation(string output)
	{
		if (string.IsNullOrWhiteSpace(output))
		{
			return "";
		}
		Match match = LocationLine.Match(output);
		if (!match.Success)
		{
			return "";
		}
		return match.Groups["v"].Value.Trim();
	}

	public static bool IsFileNotFound(int exitCode, string output)
	{
		if (exitCode == -2147024894)
		{
			return true;
		}
		if (string.IsNullOrEmpty(output))
		{
			return false;
		}
		return output.IndexOf("0x80070002", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	public static bool? TpmReady(bool present, bool? enabled, bool? activated)
	{
		if (!present)
		{
			return false;
		}
		if (enabled == false || activated == false)
		{
			return false;
		}
		if (enabled == true && activated == true)
		{
			return true;
		}
		return null;
	}

	public static Diagnosis Diagnose(bool? tpmReady, WinReState winRe, bool imagePresent)
	{
		if (tpmReady == false)
		{
			return Diagnosis.TpmNotReady;
		}
		if (winRe == WinReState.Disabled)
		{
			if (!imagePresent)
			{
				return Diagnosis.WinReImageMissing;
			}
			return Diagnosis.EnableWinRe;
		}
		return Diagnosis.Unknown;
	}

	public static string Explain(Diagnosis d)
	{
		return d switch
		{
			Diagnosis.TpmNotReady => L("Nguyên nhân: TPM chưa sẵn sàng (không có / chưa bật / chưa kích hoạt).\nHướng xử lý: bật TPM / Intel PTT / AMD fTPM trong BIOS rồi thử lại. CA05 KHÔNG mã hóa khi không có TPM để tránh khóa máy.", "Cause: the TPM is not ready (missing, disabled or not activated).\nFix: enable TPM / Intel PTT / AMD fTPM in BIOS and try again. CA05 does NOT encrypt without a TPM to avoid locking the PC."), 
			Diagnosis.EnableWinRe => L("Nguyên nhân: TPM vẫn bình thường, nhưng Windows RE (môi trường khôi phục) đang TẮT. BitLocker cần Windows RE để thêm khóa TPM.\nẢnh Winre.wim vẫn còn — bấm “Bật WinRE” (chạy reagentc /enable) rồi CA05 thử lại.", "Cause: the TPM is fine, but Windows RE (recovery environment) is DISABLED. BitLocker needs Windows RE to add the TPM protector.\nThe Winre.wim image is still present — click “Enable WinRE” (runs reagentc /enable) and CA05 will try again."), 
			Diagnosis.WinReImageMissing => L("Nguyên nhân: TPM vẫn bình thường, nhưng Windows RE đang TẮT và MẤT ảnh Winre.wim (không có trong C:\\Windows\\System32\\Recovery, máy cũng không có phân vùng Recovery) — thường do phần mềm chia ổ / dọn ổ xóa mất. BitLocker dùng TPM cần Windows RE.\nHướng xử lý:\n• Chép Winre.wim từ bộ cài Windows cùng phiên bản (mở install.wim/install.esd bằng DISM /Mount-Image, lấy Windows\\System32\\Recovery\\Winre.wim) vào C:\\Windows\\System32\\Recovery, rồi chạy reagentc /enable.\n• Hoặc tạo lại phân vùng Recovery / cài đè Windows (giữ dữ liệu) để khôi phục WinRE.\nSau đó bấm lại “Bật BitLocker”.", "Cause: the TPM is fine, but Windows RE is DISABLED and the Winre.wim image is MISSING (not in C:\\Windows\\System32\\Recovery, and there is no Recovery partition) — usually removed by partition or disk-cleanup tools. BitLocker with TPM needs Windows RE.\nFix:\n• Copy Winre.wim from Windows installation media of the same version (mount install.wim/install.esd with DISM /Mount-Image, take Windows\\System32\\Recovery\\Winre.wim) to C:\\Windows\\System32\\Recovery, then run reagentc /enable.\n• Or recreate the Recovery partition / do an in-place repair install of Windows (keeps data) to restore WinRE.\nThen click “Turn on BitLocker” again."), 
			_ => L("Không xác định được nguyên nhân. Kiểm tra TPM trong BIOS, Windows RE (reagentc /info) và chính sách nhóm BitLocker.", "Could not determine the cause. Check the TPM in BIOS, Windows RE (reagentc /info) and BitLocker group policy."), 
		};
	}
}
