using System.Collections.Generic;

namespace SysInfoWpf.Models;

public sealed class RamModuleInfo
{
	public int Index;

	public string Locator = "";

	public string CapacityText = "";

	public string Type = "RAM";

	public long SpeedMts;

	public long RunMts;

	public string Vendor = "";

	public string PartNumber = "";

	public string Form = "";

	public string Voltage = "";

	public int Rank;

	public bool Ecc;

	public bool Onboard;

	public string GoogleUrl = "";

	public string Section = "";

	public List<InfoRow> Rows = new List<InfoRow>();

	public string TypeSpeed
	{
		get
		{
			if (SpeedMts <= 0)
			{
				return Type;
			}
			return Type + "-" + SpeedMts;
		}
	}

	public string Title => (Vendor + " " + CapacityText + " " + TypeSpeed).Trim();
}
