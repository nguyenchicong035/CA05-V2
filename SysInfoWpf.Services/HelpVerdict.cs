namespace SysInfoWpf.Services;

public sealed class HelpVerdict
{
	public HelpLevel Level { get; }

	public Bi Text { get; }

	public Bi Label { get; }

	public HelpVerdict(HelpLevel level, string vi, string en)
	{
		Level = level;
		Text = new Bi(vi, en);
	}

	public HelpVerdict(HelpLevel level, string labelVi, string labelEn, string vi, string en)
	{
		Level = level;
		Label = new Bi(labelVi, labelEn);
		Text = new Bi(vi, en);
	}
}
