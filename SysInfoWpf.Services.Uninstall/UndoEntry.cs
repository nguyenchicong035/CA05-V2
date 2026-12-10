using System;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class UndoEntry
{
	public string Dir { get; set; } = "";

	public string App { get; set; } = "";

	public DateTime WhenUtc { get; set; }
}
