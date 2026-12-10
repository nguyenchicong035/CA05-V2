namespace SysInfoWpf.Services.Uninstall;

internal sealed class RegVal
{
	public string Name { get; set; } = "";

	public string Kind { get; set; } = "String";

	public string Text { get; set; }

	public string[] Multi { get; set; }

	public long Num { get; set; }

	public string B64 { get; set; }
}
