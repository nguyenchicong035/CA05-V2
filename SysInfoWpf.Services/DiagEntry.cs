using System;

namespace SysInfoWpf.Services;

public sealed class DiagEntry
{
	public DateTime Time { get; set; }

	public string Area { get; set; }

	public string Level { get; set; }

	public string Message { get; set; }

	public string Detail { get; set; }
}
