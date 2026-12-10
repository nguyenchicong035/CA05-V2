using System.Collections.Generic;

namespace SysInfoWpf.Services.Printers;

public sealed class PrinterModel
{
	public string Brand = "";

	public string Model = "";

	public List<string> Names = new List<string>();

	public List<string> Hwids = new List<string>();

	public List<string> Mdl = new List<string>();

	public List<string> Drivers = new List<string>();

	public bool Scanner;

	public string Display => (Brand + " " + Model).Trim();
}
