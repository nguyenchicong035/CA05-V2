using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Power;

public static class SleepS3Logic
{
	public const string Key = "SYSTEM\\CurrentControlSet\\Control\\Power";

	public const string Value = "PlatformAoAcOverride";

	public const string MenuKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FlyoutMenuSettings";

	public const string MenuPolicyKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer";

	public const string MenuValue = "ShowSleepOption";

	public const string CsValue = "CsEnabled";

	public static (string Key, string Name, int? Data) Op(bool on)
	{
		return (Key: "SYSTEM\\CurrentControlSet\\Control\\Power", Name: "PlatformAoAcOverride", Data: on ? new int?(0) : ((int?)null));
	}

	public static S3Support Classify(bool aoac, bool systemS3, bool? firmwareS3)
	{
		if (!aoac)
		{
			if (!systemS3)
			{
				return S3Support.NoSleep;
			}
			return S3Support.Native;
		}
		if (firmwareS3.HasValue)
		{
			if (firmwareS3 == true)
			{
				return S3Support.Unlockable;
			}
			return S3Support.NoFirmware;
		}
		return S3Support.Unknown;
	}

	public static bool? FirmwareS3(string powercfgA)
	{
		if (string.IsNullOrWhiteSpace(powercfgA))
		{
			return null;
		}
		List<string> list = (from l in powercfgA.Replace("\r", "").Split('\n')
			where l.Trim().Length > 0
			select l).ToList();
		int num = 0;
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			string text = list[num2];
			if (!char.IsWhiteSpace(text[0]))
			{
				num++;
			}
			else if (text[0] != '\t' && text.Contains("(S3)"))
			{
				if (num <= 1)
				{
					return true;
				}
				List<string> list2 = new List<string>();
				for (int num3 = num2 + 1; num3 < list.Count && list[num3][0] == '\t'; num3++)
				{
					list2.Add(list[num3]);
				}
				if (list2.Count == 0)
				{
					return null;
				}
				if (list2.Any((string w) => w.Contains("firmware", StringComparison.OrdinalIgnoreCase)))
				{
					return false;
				}
				if (list2.Any((string w) => w.Contains("S0 low power idle", StringComparison.OrdinalIgnoreCase)))
				{
					return true;
				}
				return list2.Count == 1;
			}
		}
		return null;
	}

	public static S3Verdict AfterReboot(bool overrideOn, DateTime? setUtc, DateTime bootUtc, bool systemS3)
	{
		if (!overrideOn || !setUtc.HasValue || bootUtc <= setUtc.Value)
		{
			return S3Verdict.None;
		}
		if (!systemS3)
		{
			return S3Verdict.Undo;
		}
		return S3Verdict.Ok;
	}

	public static bool MenuShown(int? policy, int? flyout)
	{
		if (policy != 0)
		{
			return flyout != 0;
		}
		return false;
	}

	public static bool Ready(S3Support s, bool menuShown)
	{
		if (menuShown)
		{
			return s != S3Support.NoSleep;
		}
		return false;
	}

	public static bool Fixable(S3Support s, bool overrideOn, bool csDisabled)
	{
		if (s == S3Support.NoSleep)
		{
			return overrideOn | csDisabled;
		}
		return false;
	}

	public static bool RestartPending(S3Support s)
	{
		return s == S3Support.NoSleep;
	}

	public static bool FixAwaitsReboot(bool fixableBefore, bool fixableAfter, bool restartPending)
	{
		return (fixableBefore && !fixableAfter) & restartPending;
	}

	public static (string Vi, string En)? BlockReason(S3Support s, bool fixable)
	{
		if (!fixable && s == S3Support.NoSleep)
		{
			return ("Không hỗ trợ: máy này chưa có chế độ ngủ và Windows không tự bật được — thường do chưa cài driver card màn hình (đang dùng Microsoft Basic Display Adapter), đang bật Hyper-V / máy ảo, hoặc BIOS tắt Sleep. Cài driver qua Windows Update rồi mở lại CA05; nếu vẫn chưa có, vào BIOS tìm mục Sleep State chọn \"S3\" / \"Linux\"", "Not supported: this PC has no sleep mode yet and Windows cannot turn it on by itself — usually the graphics driver is missing (Microsoft Basic Display Adapter is in use), Hyper-V / a virtual machine is on, or the BIOS disables Sleep. Install drivers through Windows Update, then reopen CA05; if it is still missing, open the BIOS, find Sleep State and pick \"S3\" / \"Linux\"");
		}
		return null;
	}
}
