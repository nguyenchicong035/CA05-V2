namespace SysInfoWpf.Models;

public sealed class DiskSegment
{
	public string Name { get; set; } = "";

	public string Detail { get; set; } = "";

	public string ToolTip { get; set; } = "";

	public double Weight { get; set; }

	public double UsedPercent { get; set; }

	public string Color { get; set; } = "#94A3B8";

	public string SoftColor { get; set; } = "#4094A3B8";

	public bool IsOther { get; set; }

	public override string ToString()
	{
		if (!string.IsNullOrEmpty(Detail))
		{
			return Name + " · " + Detail;
		}
		return Name ?? "";
	}
}
