using System;

namespace SysInfoWpf.Services;

public sealed class TpmStatus
{
	public string Verdict;

	public string Detail;

	public bool ReadyForWindows11;

	public bool Unreadable;

	public static TpmStatus FromParts(bool present, string specVersion, bool? enabled, bool? activated, bool? owned, string manufacturerVersion)
	{
		TpmStatus tpmStatus = new TpmStatus();
		string text = ParseSpecVersionMajor(specVersion);
		string text2 = (string.IsNullOrWhiteSpace(specVersion) ? L("không rõ phiên bản", "unknown version") : ("SpecVersion " + specVersion.Trim()));
		string text3 = (string.IsNullOrWhiteSpace(manufacturerVersion) ? "" : (L(" · Hãng/phiên bản: ", " · Vendor/version: ") + manufacturerVersion.Trim()));
		string text4 = L("Bật: ", "Enabled: ") + BoolText(enabled) + L(" · Kích hoạt: ", " · Activated: ") + BoolText(activated) + L(" · Sở hữu: ", " · Owned: ") + BoolText(owned);
		if (!present)
		{
			tpmStatus.Verdict = "Không có TPM trên máy này";
			tpmStatus.Detail = "WMI Win32_Tpm không trả về thiết bị nào — máy không có chip TPM (hoặc TPM bị tắt sâu trong BIOS/UEFI tới mức hệ điều hành không thấy)." + text3;
			tpmStatus.ReadyForWindows11 = false;
			return tpmStatus;
		}
		if (text == "1")
		{
			tpmStatus.Verdict = "Có TPM 1.2 — KHÔNG đủ cho Windows 11 (cần TPM 2.0)";
			tpmStatus.Detail = text2 + text3 + " · " + text4;
			tpmStatus.ReadyForWindows11 = false;
			return tpmStatus;
		}
		if (text == "2")
		{
			if (enabled == false)
			{
				tpmStatus.Verdict = "Có TPM 2.0 nhưng CHƯA BẬT (cần bật trong BIOS/UEFI)";
				tpmStatus.Detail = text2 + text3 + " · " + text4;
				tpmStatus.ReadyForWindows11 = false;
				return tpmStatus;
			}
			if (activated == false)
			{
				tpmStatus.Verdict = "Có TPM 2.0 nhưng CHƯA KÍCH HOẠT";
				tpmStatus.Detail = text2 + text3 + " · " + text4;
				tpmStatus.ReadyForWindows11 = false;
				return tpmStatus;
			}
			tpmStatus.Verdict = "Sẵn sàng cho Windows 11 (TPM 2.0)";
			tpmStatus.Detail = text2 + text3 + " · " + text4;
			tpmStatus.ReadyForWindows11 = true;
			return tpmStatus;
		}
		tpmStatus.Verdict = "Có TPM nhưng không xác định được phiên bản";
		tpmStatus.Detail = text2 + text3 + " · " + text4;
		tpmStatus.ReadyForWindows11 = false;
		return tpmStatus;
	}

	public static TpmStatus FromUnavailable(string reason)
	{
		return new TpmStatus
		{
			Verdict = "Không đọc được trạng thái TPM",
			Detail = "không đọc được: " + (string.IsNullOrWhiteSpace(reason) ? "không rõ nguyên nhân" : reason.Trim()),
			ReadyForWindows11 = false,
			Unreadable = true
		};
	}

	public static string ParseSpecVersionMajor(string specVersion)
	{
		if (string.IsNullOrWhiteSpace(specVersion))
		{
			return "";
		}
		string text = specVersion.Trim().Split(',')[0].Trim();
		if (text.StartsWith("2.", StringComparison.Ordinal))
		{
			return "2";
		}
		if (text.StartsWith("1.", StringComparison.Ordinal))
		{
			return "1";
		}
		return "";
	}

	private static string BoolText(bool? v)
	{
		if (v != true)
		{
			if (v != false)
			{
				return L("Không rõ", "Unknown");
			}
			return L("Không", "No");
		}
		return L("Có", "Yes");
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}
}
