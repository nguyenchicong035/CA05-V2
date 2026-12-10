namespace SysInfoWpf.Services;

public sealed class NetConnection
{
	public int Pid;

	public string ProcessName = "";

	public string Program = "";

	public string ExePath = "";

	public string RemoteIp = "";

	public int RemotePort;

	public string LocalIp = "";

	public int LocalPort;

	public bool Inbound;

	public bool V6;

	public string State = "";

	public long BytesIn = -1L;

	public long BytesOut = -1L;

	public long SegsIn = -1L;

	public long SegsOut = -1L;
}
