using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Printers;

public sealed class PrinterDriverCatalogData
{
	public long Revision;

	public long IssuedAt;

	public long ExpiresAt;

	public List<PrinterDriver> Drivers = new List<PrinterDriver>();

	public List<PrinterModel> Models = new List<PrinterModel>();

	public List<PrinterFixRule> Fixes = new List<PrinterFixRule>();

	public List<string> Warnings = new List<string>();

	public PrinterDriver Driver(string id)
	{
		return Drivers.FirstOrDefault((PrinterDriver d) => d.Id == id);
	}
}
