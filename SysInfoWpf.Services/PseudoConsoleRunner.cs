using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

internal static class PseudoConsoleRunner
{
	private struct COORD
	{
		public short X;

		public short Y;
	}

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

	private struct STARTUPINFOEX
	{
		public STARTUPINFO StartupInfo;

		public nint lpAttributeList;
	}

	private struct PROCESS_INFORMATION
	{
		public nint hProcess;

		public nint hThread;

		public int dwProcessId;

		public int dwThreadId;
	}

	public const int CancelledExitCode = 1223;

	private const int PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = 131094;

	private const uint EXTENDED_STARTUPINFO_PRESENT = 524288u;

	private const uint CREATE_SUSPENDED = 4u;

	private const int STARTF_USESTDHANDLES = 256;

	public static ProcResult Run(string file, IReadOnlyList<string> args, int timeoutMs, Action<string> onOutput, CancellationToken ct = default(CancellationToken))
	{
		nint phPC = IntPtr.Zero;
		nint num = IntPtr.Zero;
		SafeFileHandle hReadPipe = null;
		SafeFileHandle hWritePipe = null;
		SafeFileHandle hReadPipe2 = null;
		SafeFileHandle hWritePipe2 = null;
		PROCESS_INFORMATION lpProcessInformation = default;
		StringBuilder all = new StringBuilder();
		Thread thread = null;
		InstallerProcessTree installerProcessTree = null;
		try
		{
			if (!CreatePipe(out hReadPipe, out hWritePipe, IntPtr.Zero, 0) || !CreatePipe(out hReadPipe2, out hWritePipe2, IntPtr.Zero, 0))
			{
				return ProcResult.NotStarted("CreatePipe " + Marshal.GetLastWin32Error());
			}
			int num2 = CreatePseudoConsole(new COORD
			{
				X = 160,
				Y = 40
			}, hReadPipe, hWritePipe2, 0u, out phPC);
			if (num2 != 0)
			{
				return ProcResult.NotStarted("CreatePseudoConsole 0x" + num2.ToString("X8"));
			}
			hReadPipe.Dispose();
			hWritePipe2.Dispose();
			nint lpSize = IntPtr.Zero;
			InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref lpSize);
			num = Marshal.AllocHGlobal(lpSize);
			if (!InitializeProcThreadAttributeList(num, 1, 0, ref lpSize) || !UpdateProcThreadAttribute(num, 0u, 131094, phPC, IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
			{
				return ProcResult.NotStarted("ProcThreadAttribute " + Marshal.GetLastWin32Error());
			}
			STARTUPINFOEX lpStartupInfo = new STARTUPINFOEX
			{
				StartupInfo = 
				{
					cb = Marshal.SizeOf<STARTUPINFOEX>(),
					dwFlags = 256
				},
				lpAttributeList = num
			};
			string value = string.Concat(Quote(file), string.Concat(args.Select((string a) => " " + Quote(a))));
			installerProcessTree = InstallerProcessTree.TryCreate();
			if (!CreateProcessW(null, new StringBuilder(value), IntPtr.Zero, IntPtr.Zero, bInheritHandles: false, 524292u, IntPtr.Zero, null, ref lpStartupInfo, out lpProcessInformation))
			{
				return ProcResult.NotStarted(new Win32Exception(Marshal.GetLastWin32Error()).Message);
			}
			if (installerProcessTree != null && !installerProcessTree.Assign(lpProcessInformation.hProcess))
			{
				installerProcessTree.Dispose();
				installerProcessTree = null;
			}
			ResumeThread(lpProcessInformation.hThread);
			FileStream stream = new FileStream(hReadPipe2, FileAccess.Read, 4096, isAsync: false);
			thread = new Thread(() =>
			{
				Decoder decoder = Encoding.UTF8.GetDecoder();
				byte[] array = new byte[4096];
				char[] array2 = new char[8192];
				try
				{
					int byteCount;
					while ((byteCount = stream.Read(array, 0, array.Length)) > 0)
					{
						int chars = decoder.GetChars(array, 0, byteCount, array2, 0);
						if (chars != 0)
						{
							string text2 = new string(array2, 0, chars);
							lock (all)
							{
								if (all.Length < 524288)
								{
									all.Append(text2);
								}
							}
							try
							{
								onOutput?.Invoke(text2);
							}
							catch (Exception ex2)
							{
								Diag.Silent("PseudoConsole.onOutput", ex2);
							}
						}
					}
				}
				catch (IOException)
				{
				}
				catch (ObjectDisposedException)
				{
				}
				finally
				{
					stream.Dispose();
				}
			})
			{
				IsBackground = true,
				Name = "CA05 ConPTY reader"
			};
			thread.Start();
			long num3 = Environment.TickCount64 + Math.Max(0, timeoutMs);
			bool flag = false;
			bool flag2 = false;
			long num4;
			do
			{
				num4 = num3 - Environment.TickCount64;
				if (WaitForSingleObject(lpProcessInformation.hProcess, (uint)Math.Clamp(num4, 0L, 250L)) == 0)
				{
					flag = true;
					break;
				}
				if (ct.IsCancellationRequested)
				{
					flag2 = true;
					break;
				}
			}
			while (num4 > 0);
			int exitCode = -1;
			if (flag && GetExitCodeProcess(lpProcessInformation.hProcess, out var lpExitCode))
			{
				exitCode = (int)lpExitCode;
			}
			if (!flag)
			{
				KillTree(lpProcessInformation.dwProcessId, lpProcessInformation.hProcess);
				if (flag2)
				{
					exitCode = 1223;
				}
			}
			ClosePseudoConsole(phPC);
			phPC = IntPtr.Zero;
			thread.Join(3000);
			string text;
			lock (all)
			{
				text = WingetProgressParser.StripAnsi(all.ToString());
			}
			InstallerProcessTree leftover = null;
			if (flag && installerProcessTree != null && installerProcessTree.AliveCount() > 0)
			{
				leftover = installerProcessTree;
				installerProcessTree = null;
			}
			return new ProcResult
			{
				Started = true,
				TimedOut = (!flag && !flag2),
				ExitCode = exitCode,
				Out = text,
				Err = (flag2 ? "cancelled" : ""),
				Leftover = leftover
			};
		}
		catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
		{
			return ProcResult.NotStarted(ex.Message);
		}
		finally
		{
			installerProcessTree?.Dispose();
			if (phPC != IntPtr.Zero)
			{
				ClosePseudoConsole(phPC);
			}
			if (num != IntPtr.Zero)
			{
				DeleteProcThreadAttributeList(num);
				Marshal.FreeHGlobal(num);
			}
			if (lpProcessInformation.hProcess != IntPtr.Zero)
			{
				CloseHandle(lpProcessInformation.hProcess);
			}
			if (lpProcessInformation.hThread != IntPtr.Zero)
			{
				CloseHandle(lpProcessInformation.hThread);
			}
			hWritePipe?.Dispose();
			hReadPipe?.Dispose();
			hWritePipe2?.Dispose();
			if (thread == null)
			{
				hReadPipe2?.Dispose();
			}
		}
	}

	private static void KillTree(int pid, nint hProcess)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			process.Kill(entireProcessTree: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("PseudoConsole.KillTree", ex);
		}
		TerminateProcess(hProcess, 1223u);
		bool flag = WaitForSingleObject(hProcess, 2000u) == 0;
		Diag.Log("PseudoConsole", "Warn", (flag ? "da diet" : "KHONG diet duoc") + " cay tien trinh pid " + pid + " (het gio / huy)");
	}

	internal static string Quote(string a)
	{
		if (a == null)
		{
			a = "";
		}
		if (a.Length > 0 && a.IndexOfAny(new char[3] { ' ', '\t', '"' }) < 0)
		{
			return a;
		}
		StringBuilder stringBuilder = new StringBuilder("\"");
		int num = 0;
		string text = a;
		foreach (char c in text)
		{
			switch (c)
			{
			case '\\':
				num++;
				break;
			case '"':
				stringBuilder.Append('\\', num * 2 + 1).Append('"');
				num = 0;
				break;
			default:
				stringBuilder.Append('\\', num).Append(c);
				num = 0;
				break;
			}
		}
		return stringBuilder.Append('\\', num * 2).Append('"').ToString();
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CreatePipe(out SafeFileHandle hReadPipe, out SafeFileHandle hWritePipe, nint lpPipeAttributes, int nSize);

	[DllImport("kernel32.dll")]
	private static extern int CreatePseudoConsole(COORD size, SafeFileHandle hInput, SafeFileHandle hOutput, uint dwFlags, out nint phPC);

	[DllImport("kernel32.dll")]
	private static extern void ClosePseudoConsole(nint hPC);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool InitializeProcThreadAttributeList(nint lpAttributeList, int dwAttributeCount, int dwFlags, ref nint lpSize);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool UpdateProcThreadAttribute(nint lpAttributeList, uint dwFlags, nint attribute, nint lpValue, nint cbSize, nint lpPreviousValue, nint lpReturnSize);

	[DllImport("kernel32.dll")]
	private static extern void DeleteProcThreadAttributeList(nint lpAttributeList);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateProcessW(string lpApplicationName, StringBuilder lpCommandLine, nint lpProcessAttributes, nint lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, nint lpEnvironment, string lpCurrentDirectory, ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

	[DllImport("kernel32.dll")]
	private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

	[DllImport("kernel32.dll")]
	private static extern bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("kernel32.dll")]
	private static extern bool TerminateProcess(nint hProcess, uint uExitCode);

	[DllImport("kernel32.dll")]
	private static extern uint ResumeThread(nint hThread);
}
