using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

internal static class ProcUtil
{
	[DllImport("kernel32.dll")]
	private static extern uint GetOEMCP();

	public static Encoding OemEncoding()
	{
		try
		{
			return Encoding.GetEncoding((int)GetOEMCP());
		}
		catch (Exception)
		{
			return Encoding.UTF8;
		}
	}

	public static string Read(Process p, int timeoutMs, out string stderr)
	{
		stderr = "";
		Task<string> task = (p.StartInfo.RedirectStandardOutput ? p.StandardOutput.ReadToEndAsync() : null);
		Task<string> task2 = (p.StartInfo.RedirectStandardError ? p.StandardError.ReadToEndAsync() : null);
		if (!p.WaitForExit(timeoutMs))
		{
			try
			{
				p.Kill(entireProcessTree: true);
			}
			catch
			{
			}
			try
			{
				p.WaitForExit(2000);
			}
			catch
			{
			}
		}
		string result = "";
		try
		{
			if (task != null && task.Wait(3000))
			{
				result = task.Result ?? "";
			}
		}
		catch
		{
		}
		try
		{
			if (task2 != null && task2.Wait(1000))
			{
				stderr = task2.Result ?? "";
			}
		}
		catch
		{
		}
		return result;
	}
}
