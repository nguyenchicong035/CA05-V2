namespace SysInfoWpf.Services.Wizard;

public sealed class WizardItemState
{
	public string Id = "";

	public WizardItemKind Kind;

	public string Text = "";

	public string Detail = "";

	public double? Percent;

	public WizardItemState()
	{
	}

	public WizardItemState(string id, WizardItemKind kind, string text = "", string detail = "", double? percent = null)
	{
		Id = id ?? "";
		Kind = kind;
		Text = text ?? "";
		Detail = detail ?? "";
		Percent = percent;
	}
}
