namespace SysInfoWpf.Services;

public sealed class NetSnapItem
{
	public string Program = "";

	public string ExePath = "";

	public string Ip = "";

	public int Port;

	public int Count;

	public string Domain = "";

	public bool Inbound;

	public string Key => NetRecordBook.MakeKey(Program, Ip, Port);
}
