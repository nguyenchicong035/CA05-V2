namespace SysInfoWpf.Controls.Wizard;

public sealed class ChipItem
{
	public string Key = "";

	public string Vi = "";

	public string En = "";

	public int Count = -1;

	public string Text => WizardText.L(Vi, En) + ((Count >= 0) ? $" · {Count}" : "");

	public ChipItem()
	{
	}

	public ChipItem(string key, string vi, string en, int count = -1)
	{
		Key = key ?? "";
		Vi = vi ?? "";
		En = en ?? vi ?? "";
		Count = count;
	}
}
