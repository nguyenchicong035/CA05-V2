using System;

namespace SysInfoWpf.Services.Partition;

public static class DiskIdentity
{
	public static void Require(string expected, string actual, int diskNumber)
	{
		if (string.IsNullOrWhiteSpace(expected))
		{
			throw new InvalidOperationException("Không có nhận dạng ổ " + diskNumber + " lúc lập kế hoạch - KHÔNG ghi (không xác minh được đúng ổ).");
		}
		if (string.IsNullOrWhiteSpace(actual))
		{
			throw new InvalidOperationException("Không đọc được nhận dạng ổ " + diskNumber + " ngay trước khi ghi - KHÔNG ghi.");
		}
		DiskFingerprint.MatchResult matchResult = DiskFingerprint.Match(expected, actual);
		if (!matchResult.Ok)
		{
			throw new InvalidOperationException("Ổ " + diskNumber + " không còn là ổ lúc lập kế hoạch (" + matchResult.Why + ") - KHÔNG ghi. Hãy Đọc lại.");
		}
	}

	public static bool Same(string expected, string actual)
	{
		if (!string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(actual))
		{
			return DiskFingerprint.Match(expected, actual).Ok;
		}
		return false;
	}
}
