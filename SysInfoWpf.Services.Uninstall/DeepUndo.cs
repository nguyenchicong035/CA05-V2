namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepUndo
{
	public string Kind { get; set; } = "";

	public string Original { get; set; } = "";

	public string Backup { get; set; } = "";

	public bool Recycled { get; set; }

	public string Root { get; set; } = "";

	public string Path { get; set; } = "";

	public string Value { get; set; } = "";

	public string Name { get; set; } = "";

	public string Data { get; set; } = "";
}
