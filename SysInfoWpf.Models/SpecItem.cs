using System;
using System.Text.RegularExpressions;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class SpecItem : IGuessSource
{
	public const string Dash = "—";

	private readonly string _rawLabel;

	private static readonly Regex RxGuessModel = new Regex("\\(\\s*([^,()]+?)\\s*,\\s*độ chắc\\s*:\\s*([^)]+?)\\s*\\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public string Label { get; }

	public string Value { get; }

	public bool IsEmpty { get; }

	public string ToolTip { get; }

	public string CheckUrl { get; }

	public bool HasCheckUrl => CheckUrl != null;

	public bool IsGuess { get; }

	public string GuessTitleText => GuessNotice.Title(GuessContext.Disk);

	public string GuessNoteText => GuessNotice.Note(GuessContext.Disk);

	public string GuessBasis { get; }

	public string GuessModel { get; }

	public bool HasGuessModel => !string.IsNullOrEmpty(GuessModel);

	public string GuessConfidenceText { get; }

	public string GuessConfidenceLevel { get; }

	public bool HasGuessConfidence => GuessConfidenceText.Length > 0;

	public bool GuessUsesMachineInfo { get; }

	public string GuessSubject { get; set; }

	public bool IsEstimateOnly => false;

	public string HelpKey => HelpCatalog.SpecKey(_rawLabel ?? Label);

	public bool HasHelp
	{
		get
		{
			if (HelpKey == null)
			{
				return IsGuess;
			}
			return true;
		}
	}

	public string GuessTagText => GuessNotice.TagText;

	public bool IsPlainTip
	{
		get
		{
			if (ToolTip != null)
			{
				return !IsGuess;
			}
			return false;
		}
	}

	public bool HasTip
	{
		get
		{
			if (ToolTip == null)
			{
				return IsGuess;
			}
			return true;
		}
	}

	public override string ToString()
	{
		string text = Label ?? "";
		string text2 = Value ?? "";
		if (LanguageManager.IsEnglish)
		{
			text = LanguageManager.Translate(text, toEnglish: true);
			text2 = LanguageManager.Translate(text2, toEnglish: true);
		}
		return text + ": " + text2;
	}

	public GuessDetail BuildGuessDetail()
	{
		if (!IsGuess)
		{
			return null;
		}
		string attribute = ((Label ?? "").StartsWith("Kích thước ổ", StringComparison.OrdinalIgnoreCase) ? "" : Label);
		return GuessNotice.Build(GuessContext.Disk, attribute, Value, GuessBasis, CheckUrl, GuessSubject);
	}

	public SpecItem(string label, string value, string toolTip = null, string checkUrl = null, string guessBasis = null)
	{
		_rawLabel = label;
		bool isEnglish = LanguageManager.IsEnglish;
		Label = (isEnglish ? LanguageManager.Translate(label, toEnglish: true) : label);
		IsEmpty = string.IsNullOrWhiteSpace(value);
		string text = (IsEmpty ? "—" : value.Trim());
		Value = ((!IsEmpty & isEnglish) ? LanguageManager.Translate(text, toEnglish: true) : text);
		ToolTip = (string.IsNullOrWhiteSpace(toolTip) ? null : (isEnglish ? LanguageManager.Translate(toolTip, toEnglish: true) : toolTip));
		CheckUrl = ((Uri.TryCreate(checkUrl ?? "", UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps) ? result.AbsoluteUri : null);
		IsGuess = guessBasis != null;
		GuessBasis = (guessBasis ?? "").Trim();
		GuessModel = "";
		GuessConfidenceText = "";
		GuessConfidenceLevel = "";
		if (!IsGuess)
		{
			return;
		}
		Match match = RxGuessModel.Match(GuessBasis);
		if (match.Success)
		{
			GuessModel = match.Groups[1].Value.Trim();
			string text2 = match.Groups[2].Value.Trim();
			switch (text2.ToLowerInvariant())
			{
			case "high":
			case "cao":
				GuessConfidenceLevel = "High";
				GuessConfidenceText = (isEnglish ? "High" : "Cao");
				break;
			case "med":
			case "medium":
			case "trung bình":
				GuessConfidenceLevel = "Medium";
				GuessConfidenceText = (isEnglish ? "Medium" : "Trung bình");
				break;
			case "thấp":
			case "low":
				GuessConfidenceLevel = "Low";
				GuessConfidenceText = (isEnglish ? "Low" : "Thấp");
				break;
			default:
				GuessConfidenceText = text2;
				break;
			}
		}
		GuessUsesMachineInfo = GuessBasis.IndexOf("thông tin thật", StringComparison.OrdinalIgnoreCase) >= 0;
	}
}
