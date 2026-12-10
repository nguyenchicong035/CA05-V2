namespace SysInfoWpf.Services.AutoUpdate;

public sealed class WingetPin
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public PinKind Kind { get; set; }

	public string Range { get; set; } = "";
}
