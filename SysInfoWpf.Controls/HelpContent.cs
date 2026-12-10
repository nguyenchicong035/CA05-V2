using System;
using System.Text.RegularExpressions;
using SysInfoWpf.Models;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class HelpContent
{
	private static bool En => LanguageManager.IsEnglish;

	public static object For(HelpDot dot)
	{
		if (dot == null)
		{
			return null;
		}
		if (!string.IsNullOrEmpty(dot.Key))
		{
			return ForKey(dot.Key, dot.Value, dot.Subject);
		}
		object dataContext = dot.DataContext;
		if (!(dataContext is InfoRow r))
		{
			if (!(dataContext is SpecItem s))
			{
				if (dataContext is SmartRowVm m)
				{
					return ForSmart(m);
				}
				return null;
			}
			return ForSpec(s);
		}
		return ForRow(r);
	}

	public static object ForRow(InfoRow r)
	{
		if (r == null)
		{
			return null;
		}
		try
		{
			HnqaTip hnqaTip = null;
			string helpKey = r.HelpKey;
			if (helpKey != null && helpKey.StartsWith("cpu.", StringComparison.Ordinal) && string.Equals(r.Page, "cpu", StringComparison.Ordinal))
			{
				hnqaTip = CpuHelpText.Build(r);
			}
			else if (helpKey != null && helpKey.StartsWith("gen.", StringComparison.Ordinal))
			{
				hnqaTip = Build(helpKey, r.DisplayValue, r.Value, r.Tip, r.Source, r.HasGoogleLookup ? r.GoogleUrl : null, r.Field, r.Field);
			}
			else if (helpKey != null)
			{
				hnqaTip = Build(helpKey, r.DisplayValue, r.Value, null, r.Source, r.HasGoogleLookup ? r.GoogleUrl : null, null, r.Field);
			}
			else if (!r.IsGuess && (r.EffectiveState == "Warn" || r.EffectiveState == "Error"))
			{
				hnqaTip = Build("state.warn", r.DisplayValue, r.Value, r.Tip, r.Source, r.HasGoogleLookup ? r.GoogleUrl : null, r.Field);
			}
			GuessDetail guessDetail = (r.IsGuess ? r.BuildGuessDetail() : null);
			if (hnqaTip == null)
			{
				return guessDetail;
			}
			if (guessDetail != null)
			{
				hnqaTip.SetGuess(guessDetail, HelpCatalog.Ui("guess", En));
			}
			return hnqaTip;
		}
		catch (Exception ex)
		{
			Diag.Silent("HelpContent.Row", ex);
			return null;
		}
	}

	public static object ForSpec(SpecItem s)
	{
		if (s == null)
		{
			return null;
		}
		HnqaTip hnqaTip = ((s.HelpKey != null) ? Build(s.HelpKey, s.IsEmpty ? "" : s.Value, s.Value, null, null, s.CheckUrl, null, s.Label) : null);
		GuessDetail guessDetail = (s.IsGuess ? s.BuildGuessDetail() : null);
		if (hnqaTip == null)
		{
			return guessDetail;
		}
		if (guessDetail != null)
		{
			hnqaTip.SetGuess(guessDetail, HelpCatalog.Ui("guess", En));
		}
		return hnqaTip;
	}

	public static object ForSmart(SmartRowVm m)
	{
		if (m == null || m.HelpKey == null)
		{
			return null;
		}
		string shown = ((m.ValueText.Length > 0) ? (m.ValueText + ((m.RawText.Length > 1) ? ("   (Raw " + m.RawText + ")") : "")) : m.RawText);
		return Build(m.HelpKey, shown, m.JudgeValue, null, null, null);
	}

	public static object ForKey(string key, string value, string subject)
	{
		string lookupUrl = (string.IsNullOrWhiteSpace(subject) ? null : InfoRow.GoogleSpecSearchUrl(subject));
		return Build(key, value, value, null, null, lookupUrl);
	}

	public static HnqaTip Build(string key, string shown, string raw, string meaning, string rowSource, string lookupUrl, string titleOverride = null, string field = null)
	{
		HelpEntry helpEntry = HelpCatalog.Get(key);
		if (helpEntry == null)
		{
			return null;
		}
		bool en = En;
		string code = (string.IsNullOrEmpty(helpEntry.SourceCode) ? "OS" : helpEntry.SourceCode);
		string text = helpEntry.Source.Get(en);
		string text2 = (rowSource ?? "").Trim();
		if (text2.Length > 0 && text.IndexOf(text2, StringComparison.OrdinalIgnoreCase) < 0)
		{
			text = text + ((text.Length > 0) ? "\n" : "") + "(" + text2 + ")";
		}
		HnqaTip hnqaTip = new HnqaTip();
		string text3;
		if (string.IsNullOrWhiteSpace(titleOverride))
		{
			text3 = null;
		}
		else
		{
			text3 = (en ? LanguageManager.Translate(titleOverride.Trim(), toEnglish: true) : titleOverride.Trim());
		}
		string title = ((!string.IsNullOrWhiteSpace(text3)) ? (text3 + "  ·  " + helpEntry.Title.Get(en)) : helpEntry.Title.Get(en));
		string value = (en ? LanguageManager.Translate(Clean(shown), toEnglish: true) : Clean(shown));
		string meaning2;
		if (meaning == null)
		{
			meaning2 = (helpEntry.Hint.IsEmpty ? string.Empty : helpEntry.Hint.Get(en));
		}
		else
		{
			meaning2 = (en ? LanguageManager.Translate(meaning, toEnglish: true) : meaning);
		}
		string sourceText = (en ? LanguageManager.Translate(text, toEnglish: true) : text);
		hnqaTip.Set(title, helpEntry.Abbr, HelpCatalog.Ui("tier1", en), helpEntry.Tech.Get(en), string.Empty, value, HelpCatalog.Ui("meaning", en), meaning2, string.Empty, string.Empty, HelpCatalog.Ui("source", en), HnqaSource.Label(code), sourceText);
		hnqaTip.SetIcon(helpEntry.Icon);
		hnqaTip.SetVerdict(HelpCatalog.Ui("value", en), HelpCatalog.Judge(key, raw ?? shown, field ?? titleOverride), en);
		HelpEvaluator.Enrich(hnqaTip, key, field ?? titleOverride, raw ?? shown, en);
		if (!string.IsNullOrEmpty(lookupUrl))
		{
			hnqaTip.SetLookup(lookupUrl, HelpCatalog.Ui("lookup", en));
		}
		return hnqaTip;
	}

	private static string Clean(string v)
	{
		if (string.IsNullOrWhiteSpace(v))
		{
			return string.Empty;
		}
		string input = Regex.Replace(v.Trim(), "\\s{2,}", "  ");
		input = Regex.Replace(input, "\\s*\\((?:Bấm vào đây|Bấm để)[^)]*\\)\\s*$", "");
		if (input.Length <= 160)
		{
			return input;
		}
		return input.Substring(0, 157) + "...";
	}
}
