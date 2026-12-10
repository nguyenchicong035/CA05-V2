using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class DiskChip
{
	public string Icon { get; }

	public string Text { get; }

	public string ToolTip { get; }

	public string Tone { get; }

	public DiskChip(string icon, string text, string tip, string tone)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		Icon = icon ?? "";
		Text = (isEnglish ? LanguageManager.Translate(text ?? "", toEnglish: true) : (text ?? ""));
		ToolTip = (string.IsNullOrEmpty(tip) ? null : (isEnglish ? LanguageManager.Translate(tip, toEnglish: true) : tip));
		Tone = tone ?? "Neutral";
	}

	public override string ToString()
	{
		return Text ?? "";
	}
}
