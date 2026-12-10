namespace SysInfoWpf.Services;

public sealed class CustomColors
{
	public bool Dark { get; set; }

	public string Accent { get; set; } = "#2563EB";

	public string Background { get; set; } = "#F3F5F9";

	public string Surface { get; set; } = "#FFFFFF";

	public string Text { get; set; } = "#0F172A";

	public static CustomColors Defaults(bool dark)
	{
		if (!dark)
		{
			return new CustomColors();
		}
		return new CustomColors
		{
			Dark = true,
			Accent = "#38BDF8",
			Background = "#0F172A",
			Surface = "#1E293B",
			Text = "#E2E8F0"
		};
	}
}
