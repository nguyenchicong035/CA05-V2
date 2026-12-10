using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public sealed class FullCheckStep
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	public string Category { get; set; } = "";

	public string Guidance { get; set; } = "";

	public string Notes { get; set; } = "";

	public CheckVerdict Verdict { get; set; }

	[JsonIgnore]
	public string StatusLabel
	{
		get
		{
			if (Verdict != CheckVerdict.Passed)
			{
				if (Verdict != CheckVerdict.Failed)
				{
					if (Verdict != CheckVerdict.Skipped)
					{
						return "○ Chưa kiểm tra";
					}
					return "— Bỏ qua";
				}
				return "✕ Cần xử lý";
			}
			return "✓ Đạt";
		}
	}

	[JsonIgnore]
	public string ShortName => Title;

	public override string ToString()
	{
		return LanguageManager.Translate(Title) + " · " + LanguageManager.Translate(StatusLabel);
	}
}
