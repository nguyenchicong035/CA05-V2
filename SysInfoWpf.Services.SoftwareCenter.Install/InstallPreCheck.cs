using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallPreCheck
{
	public const long MarginBytes = 67108864L;

	public static List<PreCheckIssue> Run(PreCheckInput input)
	{
		List<PreCheckIssue> list = new List<PreCheckIssue>();
		IReadOnlyList<PreCheckItem> readOnlyList = input?.Items ?? Array.Empty<PreCheckItem>();
		if (readOnlyList.Count == 0)
		{
			return list;
		}
		long num = readOnlyList.Where((PreCheckItem i) => i.SizeBytes > 0).Sum((PreCheckItem i) => i.SizeBytes);
		if (num > 0)
		{
			long? freeBytes = input.FreeBytes;
			if (freeBytes.HasValue)
			{
				long valueOrDefault = freeBytes.GetValueOrDefault();
				if (valueOrDefault < num + 67108864)
				{
					string value = Mb(num + 67108864);
					string value2 = Mb(valueOrDefault);
					list.Add(new PreCheckIssue(PreCheckLevel.Block, "disk", $"Ổ đĩa không đủ chỗ: cần khoảng {value} MB cho các gói tải thẳng, còn trống {value2} MB. Dọn bớt ổ rồi cài lại.", $"Not enough disk space: about {value} MB needed for the direct packages, {value2} MB free. Free up space, then install again."));
				}
			}
		}
		if (!input.IsAdmin)
		{
			List<string> list2 = (from i in readOnlyList
				where i.MachineWide
				select i.Name).ToList();
			if (list2.Count > 0)
			{
				string text = string.Join(", ", list2);
				list.Add(new PreCheckIssue(PreCheckLevel.Info, "admin", "Cần quyền quản trị (Windows sẽ hỏi UAC): " + text, "Administrator rights needed (Windows will show a UAC prompt): " + text));
			}
		}
		List<string> list3 = (from i in readOnlyList
			where i.Installed && LooksRunning(i.Name, input.RunningProcesses)
			select i.Name).ToList();
		if (list3.Count > 0)
		{
			string text2 = string.Join(", ", list3);
			list.Add(new PreCheckIssue(PreCheckLevel.Warn, "running", "Ứng dụng đang mở: " + text2 + ". Nên lưu việc đang làm và đóng chúng trước — trình cài có thể lỗi hoặc đóng ngang ứng dụng.", "Apps currently open: " + text2 + ". Save your work and close them first — the installer may fail or close them abruptly."));
		}
		if (input.PendingReboot)
		{
			bool flag = readOnlyList.Any((PreCheckItem i) => i.Type == InstallerType.Msi);
			list.Add(flag ? new PreCheckIssue(PreCheckLevel.Warn, "reboot", "Windows đang chờ khởi động lại: gói MSI trong đợt này có thể lỗi. Nếu lỗi, khởi động lại máy rồi cài lại.", "Windows is waiting for a restart: the MSI packages in this batch may fail. If they do, restart the PC and install again.") : new PreCheckIssue(PreCheckLevel.Info, "reboot", "Windows đang chờ khởi động lại.", "Windows is waiting for a restart."));
		}
		return list;
	}

	public static bool LooksRunning(string appName, IEnumerable<string> processes)
	{
		string text = SoftwareDetectLogic.CoreName(appName);
		if (text.Length < 4 || processes == null)
		{
			return false;
		}
		string text2 = text.Replace(" ", "");
		string text3 = text.Substring(text.LastIndexOf(' ') + 1);
		foreach (string process in processes)
		{
			string text4 = (process ?? "").Trim().ToLowerInvariant();
			if (text4.EndsWith(".exe", StringComparison.Ordinal))
			{
				text4 = text4.Substring(0, text4.Length - 4);
			}
			if (text4.Length >= 4 && (text4 == text || text4 == text2 || (text3.Length >= 4 && text4 == text3)))
			{
				return true;
			}
		}
		return false;
	}

	private static string Mb(long b)
	{
		return (b / 1048576).ToString("N0", CultureInfo.InvariantCulture);
	}
}
