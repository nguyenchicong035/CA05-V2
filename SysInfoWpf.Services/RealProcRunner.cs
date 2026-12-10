using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

internal sealed class RealProcRunner : IProcRunner
{
	public ProcResult Run(string file, IReadOnlyList<string> args, int timeoutMs, bool hidden = true)
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = file,
				UseShellExecute = false,
				CreateNoWindow = hidden,
				RedirectStandardOutput = hidden,
				RedirectStandardError = hidden
			};
			if (hidden)
			{
				processStartInfo.StandardOutputEncoding = Encoding.UTF8;
				processStartInfo.StandardErrorEncoding = Encoding.UTF8;
			}
			foreach (string arg in args)
			{
				processStartInfo.ArgumentList.Add(arg);
			}
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return ProcResult.NotStarted("Process.Start = null");
			}
			string stderr = "";
			string text = "";
			if (hidden)
			{
				text = ProcUtil.Read(process, timeoutMs, out stderr);
			}
			else
			{
				process.WaitForExit(timeoutMs);
			}
			bool hasExited = process.HasExited;
			return new ProcResult
			{
				Started = true,
				TimedOut = !hasExited,
				ExitCode = (hasExited ? process.ExitCode : (-1)),
				Out = (text ?? ""),
				Err = (stderr ?? "")
			};
		}
		catch (Exception ex)
		{
			return ProcResult.NotStarted(ex.Message);
		}
	}
}
