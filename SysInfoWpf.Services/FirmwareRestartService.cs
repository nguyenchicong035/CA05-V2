using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class FirmwareRestartService
{
	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFirmwareType(out uint firmwareType);

	public static FirmwareRestartLogic.Mode DetectMode()
	{
		try
		{
			if (!GetFirmwareType(out var firmwareType))
			{
				return FirmwareRestartLogic.Mode.Unknown;
			}
			return firmwareType switch
			{
				1u => FirmwareRestartLogic.Mode.Bios, 
				2u => FirmwareRestartLogic.Mode.Uefi, 
				_ => FirmwareRestartLogic.Mode.Unknown, 
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("Firmware.Type", ex);
			return FirmwareRestartLogic.Mode.Unknown;
		}
	}

	public static Task<int> RequestRestartAsync()
	{
		return Task.Run(() =>
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /fw /t 5")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			ProcUtil.Read(process, 15000, out var _);
			return process.HasExited ? process.ExitCode : (-1);
		});
	}
}
