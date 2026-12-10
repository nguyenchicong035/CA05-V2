using System.Globalization;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class SmartRowVm
{
	public string Id { get; }

	public string Name { get; }

	public string RawText { get; }

	public string ValueText { get; }

	public string CurrentText { get; }

	public string WorstText { get; }

	public string ThresholdText { get; }

	public string RowLevel { get; }

	public string HelpKey { get; }

	public bool HasHelp => HelpKey != null;

	public string JudgeValue { get; }

	public override string ToString()
	{
		string text = (LanguageManager.IsEnglish ? LanguageManager.Translate(Name ?? "", toEnglish: true) : (Name ?? ""));
		return Id + " " + text + ": " + ValueText;
	}

	public SmartRowVm(SmartAttribute a)
	{
		Id = a.Id ?? "";
		string text = a.Name ?? "";
		HelpKey = HelpCatalog.SmartKey(Id, text);
		bool isEnglish = LanguageManager.IsEnglish;
		Name = (isEnglish ? LanguageManager.Translate(text, toEnglish: true) : text);
		RawText = ((a.RawHex.Length > 0) ? a.RawHex : "—");
		ValueText = (isEnglish ? LanguageManager.Translate(a.Display ?? "", toEnglish: true) : (a.Display ?? ""));
		CurrentText = (a.Current.HasValue ? a.Current.Value.ToString(CultureInfo.InvariantCulture) : "");
		WorstText = (a.Worst.HasValue ? a.Worst.Value.ToString(CultureInfo.InvariantCulture) : "");
		ThresholdText = (a.Threshold.HasValue ? a.Threshold.Value.ToString(CultureInfo.InvariantCulture) : "");
		bool hasValue = a.Current.HasValue;
		JudgeValue = (hasValue ? $"Cur {CurrentText}   Worst {WorstText}   Thr {((ThresholdText.Length > 0) ? ThresholdText : "-")}   Raw {RawText}   ({ValueText})" : ValueText);
		if (hasValue && a.Threshold.HasValue && a.Threshold.Value > 0 && a.Current.Value <= a.Threshold.Value)
		{
			RowLevel = "Bad";
		}
		else if (!hasValue && a.Id == "01" && a.Raw.HasValue && a.Raw.Value != 0L)
		{
			RowLevel = "Bad";
		}
		else
		{
			RowLevel = "";
		}
	}
}
