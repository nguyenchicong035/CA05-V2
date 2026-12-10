namespace SysInfoWpf.Services;

public sealed class ThreatInput
{
	public string Program = "";

	public string ExePath = "";

	public string Ip = "";

	public string Domain = "";

	public string Org = "";

	public string Publisher = "";

	public string Country = "";

	public int Port;

	public bool Unsigned;

	public bool WindowsFile;

	public bool NewProgram;

	public bool SigKnown;

	public bool Inbound;

	public int LocalPort;

	public int FanOut;

	public NetScanDetector.Alert Scan;

	public bool BadIp;
}
