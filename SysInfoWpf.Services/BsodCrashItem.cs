using System;

namespace SysInfoWpf.Services;

public sealed class BsodCrashItem
{
	public string FileName { get; set; } = "";

	public string FilePath { get; set; } = "";

	public DateTime CrashTime { get; set; }

	public string CrashTimeDisplay => CrashTime.ToString("dd/MM/yyyy HH:mm");

	public string BugCheckCode { get; set; } = "";

	public string CausedByDriver { get; set; } = "";

	public string Summary
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(CausedByDriver))
			{
				return "Mã lỗi: " + BugCheckCode + " · " + CausedByDriver;
			}
			return "Mã lỗi: " + BugCheckCode;
		}
	}
}
