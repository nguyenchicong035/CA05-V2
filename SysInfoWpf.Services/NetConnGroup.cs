using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class NetConnGroup
{
	public string ProcessName = "";

	public string ExePath = "";

	public int Pid;

	public bool System;

	public string RemoteIp = "";

	public bool V6;

	public SortedSet<int> Ports = new SortedSet<int>();

	public int Count;

	public string Host = "";

	public string Key => (ProcessName ?? "").ToLowerInvariant() + "|" + RemoteIp;
}
