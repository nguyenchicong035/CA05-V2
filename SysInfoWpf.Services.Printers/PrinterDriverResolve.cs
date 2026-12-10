using System.Collections.Generic;

namespace SysInfoWpf.Services.Printers;

public sealed class PrinterDriverResolve
{
	public string Type = "";

	public string Page = "";

	public List<string> FileHosts = new List<string>();

	public string Want = "";
}
