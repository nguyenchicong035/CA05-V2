using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class BitLockerProtectors
{
	public enum Kind
	{
		Unknown = 0,
		Tpm = 1,
		ExternalKey = 2,
		RecoveryPassword = 3,
		TpmPin = 4,
		TpmStartupKey = 5,
		TpmPinStartupKey = 6,
		PublicKey = 7,
		Password = 8,
		TpmCertificate = 9,
		Sid = 10,
		AutoUnlockKey = 100
	}

	public enum Protection
	{
		Unknown,
		None,
		AutoOnly,
		UserSet
	}

	private static readonly Regex GuidRx = new Regex("\\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\\}", RegexOptions.Compiled);

	public static Kind FromWmiType(int t)
	{
		if (t < 1 || t > 10)
		{
			return Kind.Unknown;
		}
		return (Kind)t;
	}

	public static bool IsUserSet(Kind k)
	{
		switch (k)
		{
		case Kind.Tpm:
		case Kind.RecoveryPassword:
		case Kind.TpmCertificate:
		case Kind.AutoUnlockKey:
			return false;
		default:
			return true;
		}
	}

	public static Protection Classify(IEnumerable<Kind> kinds)
	{
		if (kinds == null)
		{
			return Protection.Unknown;
		}
		List<Kind> list = kinds.ToList();
		if (list.Count == 0)
		{
			return Protection.None;
		}
		if (!list.Any(IsUserSet))
		{
			return Protection.AutoOnly;
		}
		return Protection.UserSet;
	}

	public static bool HasUserSet(IEnumerable<Kind> kinds)
	{
		return Classify(kinds) == Protection.UserSet;
	}

	public static List<Kind> ParseManageBde(string output)
	{
		if (string.IsNullOrWhiteSpace(output))
		{
			return null;
		}
		string text = Plain(output);
		List<string> list = (from s in output.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select s.Trim() into s
			where s.Length > 0
			select s).ToList();
		List<Kind> list2 = new List<Kind>();
		for (int num = 0; num + 1 < list.Count; num++)
		{
			string text2 = list[num];
			if (text2.EndsWith(":") && !GuidRx.IsMatch(text2) && GuidRx.IsMatch(list[num + 1]))
			{
				list2.Add(KindOfHeader(text2));
			}
		}
		if (list2.Count > 0)
		{
			return list2;
		}
		if (text.Contains("no key protectors") || text.Contains("none found") || text.Contains("khong tim thay") || text.Contains("khong co bo bao ve"))
		{
			return list2;
		}
		return null;
	}

	public static Kind KindOfHeader(string header)
	{
		string text = Plain(header ?? "");
		bool flag = text.Contains("automatic unlock") || text.Contains("auto-unlock") || text.Contains("tu dong mo khoa") || text.Contains("tu mo khoa");
		bool flag2 = text.Contains("startup key") || text.Contains("khoa khoi dong");
		if (text.Contains("tpm"))
		{
			if (text.Contains("certificate") || text.Contains("chung chi"))
			{
				return Kind.TpmCertificate;
			}
			bool flag3 = Regex.IsMatch(text, "\\bpin\\b");
			if (!(flag3 & flag2))
			{
				if (!flag3)
				{
					if (!flag2)
					{
						return Kind.Tpm;
					}
					return Kind.TpmStartupKey;
				}
				return Kind.TpmPin;
			}
			return Kind.TpmPinStartupKey;
		}
		if (text.Contains("numerical password") || text.Contains("recovery password") || text.Contains("mat khau so") || text.Contains("mat khau khoi phuc") || text.Contains("ma khoi phuc"))
		{
			return Kind.RecoveryPassword;
		}
		if ((text.Contains("external key") || text.Contains("khoa ngoai")) | flag2)
		{
			if (!flag)
			{
				return Kind.ExternalKey;
			}
			return Kind.AutoUnlockKey;
		}
		if (text.Contains("public key") || text.Contains("certificate") || text.Contains("chung chi") || text.Contains("khoa cong khai"))
		{
			return Kind.PublicKey;
		}
		if (Regex.IsMatch(text, "\\bsid\\b") || text.Contains("active directory"))
		{
			return Kind.Sid;
		}
		if (text.Contains("password") || text.Contains("passphrase") || text.Contains("mat khau"))
		{
			return Kind.Password;
		}
		return Kind.Unknown;
	}

	private static string Plain(string s)
	{
		string text = s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		string text2 = text;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static (string Vi, string En) Name(Kind k)
	{
		return k switch
		{
			Kind.Tpm => (Vi: "TPM", En: "TPM"), 
			Kind.TpmPin => (Vi: "TPM + mã PIN", En: "TPM + PIN"), 
			Kind.TpmStartupKey => (Vi: "TPM + khóa khởi động USB", En: "TPM + startup key"), 
			Kind.TpmPinStartupKey => (Vi: "TPM + mã PIN + khóa khởi động USB", En: "TPM + PIN + startup key"), 
			Kind.RecoveryPassword => (Vi: "mã khôi phục 48 số", En: "48-digit recovery key"), 
			Kind.ExternalKey => (Vi: "khóa ngoài (USB)", En: "external key (USB)"), 
			Kind.AutoUnlockKey => (Vi: "khóa tự mở khóa", En: "auto-unlock key"), 
			Kind.Password => (Vi: "mật khẩu", En: "password"), 
			Kind.PublicKey => (Vi: "chứng chỉ", En: "certificate"), 
			Kind.TpmCertificate => (Vi: "chứng chỉ TPM", En: "TPM certificate"), 
			Kind.Sid => (Vi: "tài khoản AD (SID)", En: "AD account (SID)"), 
			_ => (Vi: "bộ bảo vệ không rõ", En: "unknown protector"), 
		};
	}

	public static (string Vi, string En) Describe(IEnumerable<Kind> kinds)
	{
		if (kinds == null)
		{
			return (Vi: "không đọc được", En: "unreadable");
		}
		List<Kind> list = (from k in kinds.Distinct()
			orderby (k == Kind.RecoveryPassword) ? 1 : 0, (int)k
			select k).ToList();
		if (list.Count == 0)
		{
			return (Vi: "chưa có", En: "none");
		}
		return (Vi: string.Join(" + ", list.Select((Kind k) => Name(k).Vi)), En: string.Join(" + ", list.Select((Kind k) => Name(k).En)));
	}

	public static (string Vi, string En) StateText(BitLockerStatus s, IEnumerable<Kind> kinds)
	{
		if (s == null)
		{
			return (Vi: "không rõ trạng thái", En: "unknown state");
		}
		if (s.IsLocked == true)
		{
			return (Vi: "đang khóa", En: "locked");
		}
		switch (s.Conversion)
		{
		case BitLockerStatus.ConversionState.EncryptionInProgress:
			return (Vi: "đang mã hóa", En: "encryption in progress");
		case BitLockerStatus.ConversionState.DecryptionInProgress:
			return (Vi: "đang giải mã", En: "decryption in progress");
		case BitLockerStatus.ConversionState.EncryptionPaused:
			return (Vi: "mã hóa tạm dừng", En: "encryption paused");
		case BitLockerStatus.ConversionState.DecryptionPaused:
			return (Vi: "giải mã tạm dừng", En: "decryption paused");
		case BitLockerStatus.ConversionState.FullyDecrypted:
			if (s.ProtectionOn != true)
			{
				return (Vi: "chưa mã hóa", En: "not encrypted");
			}
			break;
		}
		if (s.ProtectionOn == false)
		{
			if (kinds == null || !kinds.Any())
			{
				return (Vi: "đã mã hóa, chờ kích hoạt (khóa rõ)", En: "encrypted, waiting for activation (clear key)");
			}
			return (Vi: "đã mã hóa, bảo vệ đang tạm dừng", En: "encrypted, protection suspended");
		}
		if (s.Conversion == BitLockerStatus.ConversionState.FullyEncrypted)
		{
			return (Vi: "đã mã hóa hoàn toàn", En: "fully encrypted");
		}
		if (s.ProtectionOn != true)
		{
			return (Vi: "không rõ trạng thái", En: "unknown state");
		}
		return (Vi: "bảo vệ đang bật", En: "protection on");
	}

	public static (string Vi, string En)? TurnOnGuard(string drive, BitLockerStatus s, IList<Kind> kinds)
	{
		if ((s == null || (!s.IsEncrypted && s.ProtectionOn != true && s.IsLocked != true)) && (kinds == null || kinds.Count <= 0))
		{
			return null;
		}
		(string, string) tuple = StateText(s, kinds);
		(string, string) tuple2 = Describe(kinds);
		return ($"Ổ {drive} đã có BitLocker ({tuple.Item1}; bảo vệ: {tuple2.Item1}). CA05 không ghi đè, không thêm hay xoá bộ bảo vệ.", $"Drive {drive} already has BitLocker ({tuple.Item2}; protectors: {tuple2.Item2}). CA05 will not overwrite, add or remove protectors.");
	}

	public static (string Vi, string En)? TurnOffGuard(string drive, IList<Kind> kinds)
	{
		if (!HasUserSet(kinds))
		{
			return null;
		}
		(string, string) tuple = Describe(kinds);
		return ($"Ổ {drive} có bộ bảo vệ BitLocker do người dùng đặt ({tuple.Item1}). CA05 không tắt BitLocker, không thêm hay xoá bộ bảo vệ. Muốn tắt: tự tắt trong Control Panel › BitLocker Drive Encryption.", $"Drive {drive} has user-set BitLocker protectors ({tuple.Item2}). CA05 will not turn BitLocker off, add or remove protectors. To turn it off, do it yourself in Control Panel › BitLocker Drive Encryption.");
	}

	public static (string Vi, string En)? NewPcKeepReason(string drive, IList<Kind> kinds)
	{
		if (!HasUserSet(kinds))
		{
			return null;
		}
		(string, string) tuple = Describe(kinds);
		return ($"Đã có sẵn: ổ {drive} có bộ bảo vệ do người dùng đặt ({tuple.Item1}) — CA05 không tắt BitLocker, không đổi bộ bảo vệ", $"Already present: drive {drive} has user-set protectors ({tuple.Item2}) — CA05 leaves BitLocker on and keeps the protectors");
	}
}
