namespace SysInfoWpf.Services.NewPc;

public sealed class NewPcRule
{
	public string After { get; set; } = "";

	public NewPcRuleWhen When { get; set; }

	public NewPcRuleAction Action { get; set; }

	public string Target { get; set; } = "";
}
