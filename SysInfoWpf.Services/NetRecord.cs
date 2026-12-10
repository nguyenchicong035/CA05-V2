using System;

namespace SysInfoWpf.Services;

public sealed class NetRecord
{
	public string Key = "";

	public string Program = "";

	public string ExePath = "";

	public string Ip = "";

	public int Port;

	public int Count;

	public string Domain = "";

	public DateTime First;

	public DateTime Last;

	public bool Open;

	public bool NewProgram;

	public bool Inbound;

	public string Desc = "";

	public bool Dirty = true;
}
