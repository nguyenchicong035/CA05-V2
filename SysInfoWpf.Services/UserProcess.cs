using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

internal static class UserProcess
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct STARTUPINFO
	{
		public int cb;

		public string lpReserved;

		public string lpDesktop;

		public string lpTitle;

		public int dwX;

		public int dwY;

		public int dwXSize;

		public int dwYSize;

		public int dwXCountChars;

		public int dwYCountChars;

		public int dwFillAttribute;

		public int dwFlags;

		public short wShowWindow;

		public short cbReserved2;

		public nint lpReserved2;

		public nint hStdInput;

		public nint hStdOutput;

		public nint hStdError;
	}

	private struct PROCESS_INFORMATION
	{
		public nint hProcess;

		public nint hThread;

		public int dwProcessId;

		public int dwThreadId;
	}

	private const uint PROCESS_QUERY_LIMITED_INFORMATION = 4096u;

	private const uint TOKEN_DUPLICATE = 2u;

	private const uint TOKEN_ALL_NEEDED = 395u;

	public static Process Start(string exe, string args, string workDir, out int error)
	{
		error = 0;
		nint num = IntPtr.Zero;
		nint token = IntPtr.Zero;
		nint newTok = IntPtr.Zero;
		try
		{
			nint shellWindow = GetShellWindow();
			if (shellWindow == IntPtr.Zero)
			{
				error = 1158;
				return null;
			}
			GetWindowThreadProcessId(shellWindow, out var pid);
			if (pid == 0)
			{
				error = Marshal.GetLastWin32Error();
				return null;
			}
			num = OpenProcess(4096u, inherit: false, pid);
			if (num == IntPtr.Zero || !OpenProcessToken(num, 2u, out token))
			{
				error = Marshal.GetLastWin32Error();
				return null;
			}
			if (!DuplicateTokenEx(token, 395u, IntPtr.Zero, 2, 1, out newTok))
			{
				error = Marshal.GetLastWin32Error();
				return null;
			}
			STARTUPINFO si = new STARTUPINFO
			{
				cb = Marshal.SizeOf<STARTUPINFO>()
			};
			string cmd = "\"" + exe.Trim('"') + "\"" + (string.IsNullOrEmpty(args) ? "" : (" " + args));
			if (!CreateProcessWithTokenW(newTok, 0, null, cmd, 0, IntPtr.Zero, string.IsNullOrEmpty(workDir) ? null : workDir, ref si, out var pi))
			{
				error = Marshal.GetLastWin32Error();
				return null;
			}
			try
			{
				Process processById = Process.GetProcessById(pi.dwProcessId);
				_ = processById.Handle;
				return processById;
			}
			catch (Exception ex)
			{
				Diag.Silent("UserProcess.GetProcessById", ex);
				return null;
			}
			finally
			{
				CloseHandle(pi.hProcess);
				CloseHandle(pi.hThread);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("UserProcess.Start", ex2);
			if (error == 0)
			{
				error = -1;
			}
			return null;
		}
		finally
		{
			if (newTok != IntPtr.Zero)
			{
				CloseHandle(newTok);
			}
			if (token != IntPtr.Zero)
			{
				CloseHandle(token);
			}
			if (num != IntPtr.Zero)
			{
				CloseHandle(num);
			}
		}
	}

	public static string Reason(int error, Func<string, string, string> l)
	{
		return error switch
		{
			740 => l("trình gỡ của phần mềm cài riêng cho tài khoản này đòi quyền quản trị — gỡ trong Cài đặt Windows › Ứng dụng", "this per-user app's uninstaller asks for admin rights — remove it in Windows Settings › Apps"), 
			1158 => l("không có shell desktop để chạy bằng quyền người dùng", "no desktop shell to run it with user rights"), 
			_ => l($"không chạy được bằng quyền người dùng (mã {error})", $"could not run it with user rights (code {error})"), 
		};
	}

	[DllImport("user32.dll")]
	private static extern nint GetShellWindow();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint pid);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint proc, uint access, out nint token);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool DuplicateTokenEx(nint tok, uint access, nint attrs, int level, int type, out nint newTok);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateProcessWithTokenW(nint tok, int logonFlags, string app, string cmd, int flags, nint env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
}
