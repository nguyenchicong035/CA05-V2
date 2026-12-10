using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class QuickSpecInfo
{
	public string ModelName = "";

	public string ServiceTag = "";

	public string Cpu = "";

	public int Cores;

	public int Threads;

	public double? TurboGhz;

	public double RamGB;

	public string RamType = "";

	public int RamMts;

	public List<long> RamStickBytes = new List<long>();

	public bool RamOnboard;

	public List<QuickGpu> Gpus = new List<QuickGpu>();

	public double PanelInches;

	public int ResW;

	public int ResH;

	public int RefreshHz;

	public string PanelType = "";

	public bool Touch;

	public bool PanelTypeGuess { get; set; }

	public string PanelKeyword { get; set; } = "";

	public string PanelLookupId { get; set; } = "";
}
