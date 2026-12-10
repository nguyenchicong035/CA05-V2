using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace SysInfoWpf.Services;

public static class ElevationService
{
	public interface IPrivilegeProbe
	{
		bool IsElevated();
	}

	private sealed class DefaultProbe : IPrivilegeProbe
	{
		public bool IsElevated()
		{
			try
			{
				using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
				if (new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator))
				{
					return true;
				}
			}
			catch (Exception)
			{
			}
			return IsElevatedToken();
		}
	}

	public const string ElevatedArg = "--elevated";

	public const string NeedsAdminMessage = "Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.";

	internal static IPrivilegeProbe Probe = new DefaultProbe();

	internal static Func<ProcessStartInfo, Process> Launcher = (ProcessStartInfo psi) => Process.Start(psi);

	public static bool IsElevated
	{
		get
		{
			try
			{
				return Probe.IsElevated();
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	public static bool ShouldShowElevationBanner => !IsElevated;

	public static string ExePath
	{
		get
		{
			try
			{
				return Environment.ProcessPath ?? "";
			}
			catch (Exception)
			{
				return "";
			}
		}
	}

	public static bool RequireAdmin()
	{
		return IsElevated;
	}

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, uint access, out nint token);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetTokenInformation(nint token, int infoClass, out int info, int length, out int returned);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	private static bool IsElevatedToken()
	{
		nint token = IntPtr.Zero;
		try
		{
			if (!OpenProcessToken(GetCurrentProcess(), 8u, out token))
			{
				return false;
			}
			int info;
			int returned;
			return GetTokenInformation(token, 20, out info, 4, out returned) && info != 0;
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			if (token != IntPtr.Zero)
			{
				CloseHandle(token);
			}
		}
	}

	public static bool HasElevatedFlag(string[] args)
	{
		return args?.Any((string a) => string.Equals(a, "--elevated", StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	public static string[] BuildRelaunchArgs(string[] args)
	{
		List<string> list = new List<string>();
		if (args != null)
		{
			foreach (string text in args)
			{
				if (!string.Equals(text, "--elevated", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(text);
				}
			}
		}
		list.Add("--elevated");
		return list.ToArray();
	}

	public static bool TryRelaunchElevated(string[] args, out string error)
	{
		error = "";
		try
		{
			string exePath = ExePath;
			if (string.IsNullOrEmpty(exePath))
			{
				error = (LanguageManager.IsEnglish ? "Could not determine the exe path." : "Không xác định được đường dẫn exe.");
				return false;
			}
			ProcessStartInfo arg = new ProcessStartInfo
			{
				FileName = exePath,
				Arguments = QuoteArgs(BuildRelaunchArgs(args)),
				Verb = "runas",
				UseShellExecute = true,
				WorkingDirectory = Environment.CurrentDirectory
			};
			if (Launcher(arg) == null)
			{
				error = (LanguageManager.IsEnglish ? "Could not start the new process." : "Không khởi động được tiến trình mới.");
				return false;
			}
			return true;
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			error = (LanguageManager.IsEnglish ? "You declined the UAC prompt." : "Bạn đã từ chối hộp thoại UAC.");
			return false;
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			return false;
		}
	}

	public static bool RestartElevated()
	{
		try
		{
			string[] commandLineArgs = Environment.GetCommandLineArgs();
			string error;
			return TryRelaunchElevated((commandLineArgs != null && commandLineArgs.Length > 1) ? commandLineArgs.Skip(1).ToArray() : new string[0], out error);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string QuoteArgs(string[] args)
	{
		if (args == null || args.Length == 0)
		{
			return "";
		}
		List<string> list = new List<string>(args.Length);
		for (int i = 0; i < args.Length; i++)
		{
			string text = args[i] ?? "";
			if (text.Length > 0 && text.IndexOfAny(new char[3] { ' ', '\t', '"' }) < 0)
			{
				list.Add(text);
				continue;
			}
			StringBuilder stringBuilder = new StringBuilder("\"");
			int num = 0;
			string text2 = text;
			foreach (char c in text2)
			{
				if (c == '\\')
				{
					num++;
					continue;
				}
				stringBuilder.Append('\\', (c == '"') ? (num * 2 + 1) : num);
				num = 0;
				stringBuilder.Append(c);
			}
			stringBuilder.Append('\\', num * 2).Append('"');
			list.Add(stringBuilder.ToString());
		}
		return string.Join(" ", list);
	}
}
