using System.Collections.Generic;

namespace SysInfoWpf.Services.Printers;

public sealed class PrinterDriver
{
	public string Id = "";

	public string Brand = "";

	public string Title = "";

	public string Version = "";

	public List<string> Os = new List<string>();

	public string Arch = "";

	public string Kind = "";

	public string Url = "";

	public List<string> Hosts = new List<string>();

	public string Sha256 = "";

	public long Size;

	public string SignerCn = "";

	public string SilentArgs = "";

	public List<string> InfDriverNames = new List<string>();

	public PrinterDriverResolve Resolve;

	public bool Universal;

	public string SourcePage = "";

	public bool Tested;

	public string MirrorUrl = "";

	public List<string> MirrorHosts = new List<string>();

	public bool Scanner;

	public bool NeedsSigner
	{
		get
		{
			if (!(Kind == "exe") && !(Kind == "exe_sfx_inf"))
			{
				return Resolve != null;
			}
			return true;
		}
	}
}
