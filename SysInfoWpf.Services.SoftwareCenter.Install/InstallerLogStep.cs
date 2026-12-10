using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallerLogStep
{
	private static readonly Regex BurnApply = new Regex("Applying (?:execute|rollback) package: ([^,\\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex MsiAction = new Regex("Action start [\\d:]+: ([A-Za-z0-9_]+)\\.", RegexOptions.CultureInvariant);

	private static readonly Regex Busy = new Regex("another installation is (?:already )?in progress|0x80070652|error 1618|_MSIExecute", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static (string Vi, string En)? Parse(string tail)
	{
		if (string.IsNullOrEmpty(tail))
		{
			return null;
		}
		string[] array = tail.Split('\n');
		for (int num = array.Length - 1; num >= 0; num--)
		{
			string text = array[num];
			if (Busy.IsMatch(text))
			{
				return ("Đang chờ Windows Installer — có bản cài khác đang chạy", "Waiting for Windows Installer — another install is running");
			}
			Match match = BurnApply.Match(text);
			if (match.Success)
			{
				return ("Đang cài " + match.Groups[1].Value + "…", "Installing " + match.Groups[1].Value + "…");
			}
			match = MsiAction.Match(text);
			if (match.Success)
			{
				return ("Windows Installer đang chạy bước " + match.Groups[1].Value, "Windows Installer step: " + match.Groups[1].Value);
			}
			if (text.Contains("Apply complete", StringComparison.OrdinalIgnoreCase) || text.Contains("Installation process succeeded", StringComparison.Ordinal))
			{
				return ("Đang hoàn tất cài đặt…", "Finishing the installation…");
			}
			if (text.Contains("Starting the installation process", StringComparison.Ordinal) || text.Contains("Dest filename:", StringComparison.Ordinal))
			{
				return ("Đang chép tệp…", "Copying files…");
			}
			if (text.Contains("Apply begin", StringComparison.OrdinalIgnoreCase))
			{
				return ("Bắt đầu cài…", "Starting the install…");
			}
			if (text.Contains("Plan begin", StringComparison.OrdinalIgnoreCase))
			{
				return ("Đang lập kế hoạch cài…", "Planning the install…");
			}
			if (text.Contains("Detect begin", StringComparison.OrdinalIgnoreCase))
			{
				return ("Đang kiểm tra máy…", "Checking this PC…");
			}
		}
		return null;
	}
}
