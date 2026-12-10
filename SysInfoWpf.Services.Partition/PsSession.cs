using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

internal static class PsSession
{
	private static readonly object Gate = new object();

	private static Process _p;

	private static bool _broken;

	private static bool Ensure()
	{
		if (_p != null && !_p.HasExited)
		{
			return true;
		}
		if (_broken)
		{
			return false;
		}
		try
		{
			_p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -NoLogo -ExecutionPolicy Bypass -Command -")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			_p.ErrorDataReceived += (object s, DataReceivedEventArgs e) =>
			{
			};
			_p.BeginErrorReadLine();
			_p.StandardInput.WriteLine("[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'");
			return true;
		}
		catch (Exception)
		{
			_broken = true;
			_p = null;
			return false;
		}
	}

	private static void Kill()
	{
		try
		{
			_p?.Kill();
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		try
		{
			_p?.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex2);
		}
		_p = null;
	}

	public static (int Code, string Out, string Err)? TryRun(string script, int timeoutMs)
	{
		lock (Gate)
		{
			for (int i = 0; i < 2; i++)
			{
				if (!Ensure())
				{
					return null;
				}
				string text = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
				string value = "& { $ErrorActionPreference='Stop'; $__c=0; $__e=''; $__o=''; try { $__o = ((iex ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + text + "')))) | ForEach-Object { [string]$_ }) -join [char]10 } catch { $__c=3; $__e=$_.Exception.Message }; [Console]::Out.WriteLine('__CA05__' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$__o)) + '|' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$__e)) + '|' + $__c); [Console]::Out.Flush() }";
				try
				{
					_p.StandardInput.WriteLine(value);
					_p.StandardInput.Flush();
				}
				catch (Exception)
				{
					Kill();
					continue;
				}
				Process proc = _p;
				Task<string> task = Task.Run(() =>
				{
					string text2;
					while ((text2 = proc.StandardOutput.ReadLine()) != null)
					{
						if (text2.StartsWith("__CA05__", StringComparison.Ordinal))
						{
							return text2;
						}
					}
					return (string)null;
				});
				if (!((timeoutMs < 0) ? task.Wait(-1) : task.Wait(timeoutMs)))
				{
					Kill();
					return (-1, "", "Quá thời gian chờ Windows trả lời");
				}
				string result = task.Result;
				if (result == null)
				{
					Kill();
					continue;
				}
				string[] array = result.Substring(8).Split('|');
				if (array.Length < 3)
				{
					Kill();
					return null;
				}
				string item = Encoding.UTF8.GetString(Convert.FromBase64String(array[0])).Trim();
				string item2 = Encoding.UTF8.GetString(Convert.FromBase64String(array[1])).Trim();
				int.TryParse(array[2].Trim(), out var result2);
				return (result2, item, item2);
			}
			return null;
		}
	}
}
