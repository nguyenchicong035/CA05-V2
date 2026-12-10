using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public sealed class BitLockerStatus
{
	public enum ConversionState
	{
		Unknown,
		FullyDecrypted,
		FullyEncrypted,
		EncryptionInProgress,
		DecryptionInProgress,
		EncryptionPaused,
		DecryptionPaused
	}

	public bool? ProtectionOn;

	public ConversionState Conversion;

	public double? PercentageEncrypted;

	public bool? IsLocked;

	public bool IsFullyDecrypted
	{
		get
		{
			if (Conversion == ConversionState.FullyDecrypted)
			{
				return ProtectionOn == false;
			}
			return false;
		}
	}

	public bool IsDecrypting => Conversion == ConversionState.DecryptionInProgress;

	public bool IsEncrypted
	{
		get
		{
			if (Conversion != ConversionState.FullyEncrypted && Conversion != ConversionState.EncryptionInProgress && Conversion != ConversionState.DecryptionInProgress && Conversion != ConversionState.EncryptionPaused && Conversion != ConversionState.DecryptionPaused)
			{
				return PercentageEncrypted.GetValueOrDefault() > 0.0;
			}
			return true;
		}
	}

	public static BitLockerStatus ParseManageBdeStatus(string output)
	{
		BitLockerStatus bitLockerStatus = new BitLockerStatus();
		if (string.IsNullOrWhiteSpace(output))
		{
			return bitLockerStatus;
		}
		output = NormalizeVi(output);
		string[] array = output.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			int num = text.IndexOf(':');
			if (num < 0)
			{
				continue;
			}
			string text2 = text.Substring(0, num).Trim();
			string text3 = text.Substring(num + 1).Trim();
			string text4 = text2.ToLowerInvariant();
			string text5 = text3.ToLowerInvariant();
			if (text4.Contains("protection status") || text4.Contains("trạng thái bảo vệ") || text4.Contains("trang thai bao ve"))
			{
				string text6 = text5.Replace("protection", "").Replace("bảo vệ", "").Replace("bao ve", "")
					.Trim();
				if (text6.Contains("unknown") || text6.Contains("không xác định") || text6.Contains("khong xac dinh"))
				{
					bitLockerStatus.ProtectionOn = null;
				}
				else if (text6.Contains("off") || text6.Contains("tắt") || text6.Contains("tat") || text6.Contains("disabled"))
				{
					bitLockerStatus.ProtectionOn = false;
				}
				else if (text6.Contains("on") || text6.Contains("bật") || text6.Contains("bat") || text6.Contains("enabled"))
				{
					bitLockerStatus.ProtectionOn = true;
				}
			}
			else if (text4.Contains("conversion status") || text4.Contains("trạng thái chuyển đổi") || text4.Contains("trang thai chuyen doi"))
			{
				bitLockerStatus.Conversion = ParseConversion(text5);
			}
			else if (text4.Contains("percentage encrypted") || text4.Contains("phần trăm") || text4.Contains("phan tram") || text4.Contains("tỷ lệ") || text4.Contains("ty le") || text4.Contains("percent"))
			{
				Match match = Regex.Match(text3, "(\\d+(?:[.,]\\d+)?)\\s*%");
				if (match.Success && double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					bitLockerStatus.PercentageEncrypted = result;
				}
			}
			else if (text4.Contains("lock status") || text4.Contains("trạng thái khóa") || text4.Contains("trang thai khoa"))
			{
				if (text5.Contains("unlocked") || text5.Contains("mở") || text5.Contains("mo"))
				{
					bitLockerStatus.IsLocked = false;
				}
				else if (text5.Contains("locked") || text5.Contains("khóa") || text5.Contains("khoa"))
				{
					bitLockerStatus.IsLocked = true;
				}
			}
		}
		if (bitLockerStatus.Conversion == ConversionState.Unknown)
		{
			string lower = output.ToLowerInvariant();
			bitLockerStatus.Conversion = ParseConversion(lower);
		}
		return bitLockerStatus;
	}

	private static string NormalizeVi(string s)
	{
		try
		{
			s = s.Normalize(NormalizationForm.FormC);
		}
		catch (ArgumentException)
		{
		}
		return Regex.Replace(s, "([hH]|[kK][hH])([oO])([áàảãạ])(?!\\p{L})", (Match m) =>
		{
			char c = "óòỏõọ"["áàảãạ".IndexOf(m.Groups[3].Value[0])];
			return m.Groups[1].Value + (char.IsUpper(m.Groups[2].Value[0]) ? char.ToUpperInvariant(c) : c) + "a";
		});
	}

	private static ConversionState ParseConversion(string lower)
	{
		if (string.IsNullOrEmpty(lower))
		{
			return ConversionState.Unknown;
		}
		if (lower.Contains("decryption paused") || lower.Contains("giải mã tạm dừng") || lower.Contains("tạm dừng giải mã"))
		{
			return ConversionState.DecryptionPaused;
		}
		if (lower.Contains("encryption paused") || lower.Contains("mã hóa tạm dừng") || lower.Contains("tạm dừng mã hóa"))
		{
			return ConversionState.EncryptionPaused;
		}
		if (lower.Contains("used space only encrypted") || lower.Contains("chỉ mã hóa dung lượng đã dùng") || lower.Contains("chỉ dung lượng đã dùng"))
		{
			return ConversionState.FullyEncrypted;
		}
		if (lower.Contains("decryption in progress") || lower.Contains("đang giải mã") || lower.Contains("dang giai ma"))
		{
			return ConversionState.DecryptionInProgress;
		}
		if (lower.Contains("encryption in progress") || lower.Contains("đang mã hóa") || lower.Contains("đang ma hoa") || lower.Contains("dang ma hoa"))
		{
			return ConversionState.EncryptionInProgress;
		}
		if (lower.Contains("fully decrypted") || lower.Contains("đã giải mã hoàn toàn") || lower.Contains("da giai ma hoan toan"))
		{
			return ConversionState.FullyDecrypted;
		}
		if (lower.Contains("fully encrypted") || lower.Contains("đã mã hóa hoàn toàn") || lower.Contains("da ma hoa hoan toan"))
		{
			return ConversionState.FullyEncrypted;
		}
		return ConversionState.Unknown;
	}
}
