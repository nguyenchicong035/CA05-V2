using System;
using System.Diagnostics;
using System.Windows;
using SysInfoWpf.Services.LunarClock;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services;

public static class LanguageSwitch
{
	public const string RestartArg = "--lang-restart";

	public static bool Request(string lang)
	{
		string text = (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi");
		if (text == LanguageManager.CurrentLanguage)
		{
			return false;
		}
		bool flag = text == "en";
		bool isEnglish = LanguageManager.IsEnglish;
		if (AppDialog.Show(isEnglish ? ((flag ? "CA05 will restart to switch the whole interface to English." : "CA05 will restart to switch the whole interface to Vietnamese.") + "\n\nYour choice is remembered for next time. Restart now?") : ((flag ? "CA05 sẽ khởi động lại để chuyển toàn bộ giao diện sang tiếng Anh." : "CA05 sẽ khởi động lại để chuyển toàn bộ giao diện sang tiếng Việt.") + "\n\nLựa chọn được ghi nhớ cho các lần mở sau. Khởi động lại ngay?"), isEnglish ? "Language" : "Ngôn ngữ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return false;
		}
		if (!InstallHubWindow.ConfirmAppRestart())
		{
			return false;
		}
		if (!LanguageManager.SaveForNextStart(text))
		{
			return false;
		}
		LunarClockHost.RestartIfRunning();
		Restart();
		return true;
	}

	private static void Restart()
	{
		try
		{
			string processPath = Environment.ProcessPath;
			if (string.IsNullOrEmpty(processPath))
			{
				return;
			}
			Process.Start(new ProcessStartInfo(processPath, "--lang-restart")
			{
				UseShellExecute = false,
				WorkingDirectory = AppContext.BaseDirectory
			});
		}
		catch (Exception ex)
		{
			Diag.Log("Language", "Warn", "Không mở lại được CA05: " + Diag.Reason(ex), ex);
			return;
		}
		SystemTrayService.ExitRequested = true;
		try
		{
			Application.Current.MainWindow?.Close();
		}
		catch (Exception ex2)
		{
			Diag.Silent("LanguageSwitch.Close", ex2);
		}
		try
		{
			Application.Current.Shutdown();
		}
		catch (Exception ex3)
		{
			Diag.Silent("LanguageSwitch.Shutdown", ex3);
		}
	}
}
