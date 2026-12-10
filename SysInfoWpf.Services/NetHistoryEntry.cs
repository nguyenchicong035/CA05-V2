using System;

namespace SysInfoWpf.Services;

public sealed class NetHistoryEntry
{
	public string Program { get; set; } = "";

	public string ExePath { get; set; } = "";

	public string Ip { get; set; } = "";

	public int Port { get; set; }

	public int Count { get; set; }

	public string Domain { get; set; } = "";

	public DateTime First { get; set; }

	public DateTime Last { get; set; }

	public string Desc { get; set; } = "";

	public bool Inbound { get; set; }
}
