namespace SysInfoWpf.Services.Phien5;

internal sealed class ProcResult
{
	public bool Started { get; init; }

	public bool TimedOut { get; init; }

	public int ExitCode { get; init; }

	public string Out { get; init; } = "";

	public string Err { get; init; } = "";

	public bool Ok
	{
		get
		{
			if (Started && !TimedOut)
			{
				return ExitCode == 0;
			}
			return false;
		}
	}

	public InstallerProcessTree Leftover { get; init; }

	public static ProcResult NotStarted(string err)
	{
		return new ProcResult
		{
			Started = false,
			ExitCode = -1,
			Err = (err ?? "")
		};
	}
}
