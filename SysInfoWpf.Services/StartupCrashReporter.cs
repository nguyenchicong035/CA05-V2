using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

public static class StartupCrashReporter
{
	private const uint MB_OK_ICONERROR_TOPMOST = 262160u;

	private static int _shown;

	public static string CrashFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SysInfo", "logs", "startup_crash.txt");

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int MessageBoxW(nint hWnd, string text, string caption, uint type);

	public static void Install()
	{
		try
		{
			AppDomain.CurrentDomain.UnhandledException += (object s, UnhandledExceptionEventArgs e) =>
			{
				Report(e.ExceptionObject as Exception, e.IsTerminating);
			};
		}
		catch
		{
		}
	}

	private static bool En()
	{
		try
		{
			return LanguageManager.IsEnglish;
		}
		catch
		{
			return false;
		}
	}

	private static string L(string vi, string en)
	{
		if (!En())
		{
			return vi;
		}
		return en;
	}

	public static string Hint(Exception ex, bool english)
	{
		Exception ex2 = ex;
		while (ex2?.InnerException != null && (ex2 is TypeInitializationException || ex2 is TargetInvocationException))
		{
			ex2 = ex2.InnerException;
		}
		if (!(ex2 is FileNotFoundException) && !(ex2 is FileLoadException) && !(ex2 is BadImageFormatException))
		{
			if (!(ex2 is UnauthorizedAccessException))
			{
				if (!(ex2 is OutOfMemoryException))
				{
					if (ex2 is Win32Exception || ex2 is COMException)
					{
						return Pick("Lỗi thành phần Windows (đồ họa / dịch vụ hệ thống). Cập nhật Windows và driver card màn hình rồi thử lại.", "A Windows component failed (graphics / system service). Update Windows and the graphics driver, then try again.");
					}
					return Pick("Hãy cập nhật Windows (Windows Update) và driver card màn hình rồi mở lại. Nếu vẫn lỗi, gửi tệp chi tiết bên dưới cho người hỗ trợ.", "Update Windows (Windows Update) and the graphics driver, then open CA05 again. If it still fails, send the detail file below to support.");
				}
				return Pick("Máy hết bộ nhớ. Đóng bớt ứng dụng rồi mở lại CA05.", "The PC ran out of memory. Close some apps and open CA05 again.");
			}
			return Pick("Windows chặn quyền đọc / ghi tệp. Chuột phải CA05 > Run as administrator, hoặc tạm tắt phần mềm diệt virus rồi thử lại.", "Windows blocked file access. Right-click CA05 > Run as administrator, or temporarily disable your antivirus and try again.");
		}
		return Pick("Tệp CA05 bị thiếu hoặc hỏng thành phần (thường do chép thiếu / tải lỗi / phần mềm diệt virus xóa bớt). Hãy tải lại bản CA05 đầy đủ và chạy lại.", "CA05 is missing or has a damaged component (usually an incomplete copy, a broken download or antivirus removing part of it). Download the full CA05 again and rerun.");
		string Pick(string vi, string en)
		{
			if (!english)
			{
				return vi;
			}
			return en;
		}
	}

	public static void Report(Exception ex, bool terminating)
	{
		if (ex == null || !terminating || Interlocked.Exchange(ref _shown, 1) != 0)
		{
			return;
		}
		string text = CrashFile;
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("CA05 startup crash " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
			stringBuilder.AppendLine("Exe: " + Environment.ProcessPath);
			stringBuilder.AppendLine("Version: " + Assembly.GetExecutingAssembly().GetName().Version);
			stringBuilder.AppendLine("Windows: " + Environment.OSVersion.VersionString + " | 64-bit OS: " + Environment.Is64BitOperatingSystem + " | .NET " + Environment.Version);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine(ex.ToString());
			File.WriteAllText(text, stringBuilder.ToString(), Encoding.UTF8);
		}
		catch
		{
			text = "";
		}
		try
		{
			Diag.Log("App", "Error", "Không mở được CA05: " + ex.GetType().Name + ": " + ex.Message, ex);
		}
		catch
		{
		}
		try
		{
			string[] commandLineArgs = Environment.GetCommandLineArgs();
			if (HeadlessReport.IsRequested(commandLineArgs) || Array.Exists(commandLineArgs, (string x) => string.Equals(x, "--guard-update", StringComparison.OrdinalIgnoreCase)))
			{
				return;
			}
		}
		catch
		{
		}
		bool flag = En();
		string text2 = ex.GetType().Name + ": " + ex.Message;
		if (ex is FileNotFoundException ex2 && !string.IsNullOrEmpty(ex2.FileName))
		{
			text2 = text2 + " (" + ex2.FileName + ")";
		}
		string text3 = (flag ? "CA05 could not start on this PC.\n\nReason: " : "CA05 không mở được trên máy này.\n\nLý do: ") + text2 + "\n\n" + Hint(ex, flag) + ((text.Length > 0) ? ((flag ? "\n\nDetails saved to:\n" : "\n\nChi tiết đã lưu tại:\n") + text) : "");
		try
		{
			MessageBoxW(IntPtr.Zero, text3, flag ? "CA05 - startup error" : "CA05 - lỗi khởi động", 262160u);
		}
		catch
		{
		}
	}
}
