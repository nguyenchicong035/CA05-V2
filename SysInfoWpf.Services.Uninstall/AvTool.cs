using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class AvTool
{
	public string Slug = "";

	public string NameVi = "";

	public string NameEn = "";

	public string Publisher = "";

	public string ToolUrl = "";

	public string Sha256 = "";

	public string Signer = "";

	public List<string> Match = new List<string>();

	public long Size;

	public AvToolMode Mode;

	public List<string> Args = new List<string>();

	public bool SelfProtect;

	public bool NeedsReboot;

	public string HintVi = "";

	public string HintEn = "";

	public string StepsVi = "";

	public string StepsEn = "";
}
