using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using SysInfoWpf.Models;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class HnqaTip : INotifyPropertyChanged
{
	private struct PtN
	{
		public int X;

		public int Y;
	}

	private struct RectN
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct MonitorInfoN
	{
		public int cbSize;

		public RectN rcMonitor;

		public RectN rcWork;

		public int dwFlags;
	}

	private double _bodyMaxHeight = 420.0;

	private static readonly Regex SentenceSplit = new Regex("(?<=[.!?])\\s+(?=[\\p{Lu}\\(\\[])|\\s*\\n+\\s*", RegexOptions.Compiled);

	public string Icon { get; private set; }

	public double BodyMaxHeight => _bodyMaxHeight;

	public string Title { get; private set; }

	public string Abbr { get; private set; }

	public string Tier1Label { get; private set; }

	public string Tier1 { get; private set; }

	public string ValueLabel { get; private set; }

	public string Value { get; private set; }

	public string MeaningLabel { get; private set; }

	public string Meaning { get; private set; }

	public string Tier2Label { get; private set; }

	public string Tier2 { get; private set; }

	public string SourceLabel { get; private set; }

	public string SourceTag { get; private set; }

	public string SourceText { get; private set; }

	public Visibility AbbrVisibility => Vis(Abbr);

	public Visibility Tier1Visibility => Vis(Tier1);

	public Visibility ValueVisibility => Vis(Value);

	public Visibility MeaningVisibility => Vis(Meaning);

	public Visibility Tier2Visibility => Vis(Tier2);

	public Visibility TagVisibility => Vis(SourceTag);

	public Visibility SourceVisibility
	{
		get
		{
			if (!string.IsNullOrEmpty(SourceTag) || !string.IsNullOrEmpty(SourceText))
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public string ValueCardLabel { get; private set; } = string.Empty;

	public string VerdictText { get; private set; } = string.Empty;

	public string VerdictLabel { get; private set; } = string.Empty;

	public string VerdictLevel { get; private set; } = string.Empty;

	public Visibility VerdictVisibility => Vis(VerdictLabel);

	public Visibility ValueCardVisibility
	{
		get
		{
			if (!string.IsNullOrEmpty(Value) || !string.IsNullOrEmpty(Meaning) || !string.IsNullOrEmpty(VerdictLabel))
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public string StateHeader { get; private set; } = string.Empty;

	public string StateCurrent { get; private set; } = string.Empty;

	public string StateOnTitle { get; private set; } = string.Empty;

	public string StateOnText { get; private set; } = string.Empty;

	public string StateOffTitle { get; private set; } = string.Empty;

	public string StateOffText { get; private set; } = string.Empty;

	public Visibility StateCardVisibility
	{
		get
		{
			if (!string.IsNullOrEmpty(StateHeader))
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public GuessDetail Guess { get; private set; }

	public string GuessLabel { get; private set; } = string.Empty;

	public Visibility GuessVisibility
	{
		get
		{
			if (Guess == null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public string LookupUrl { get; private set; }

	public string LookupText { get; private set; }

	public Visibility LookupVisibility => Vis(LookupUrl);

	public event PropertyChangedEventHandler PropertyChanged;

	public void FitToScreen(DependencyObject anchor)
	{
		double num = ScreenBodyMaxHeight(anchor);
		if (!(Math.Abs(num - _bodyMaxHeight) < 0.5))
		{
			_bodyMaxHeight = num;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("BodyMaxHeight"));
		}
	}

	public static double ScreenBodyMaxHeight(DependencyObject anchor)
	{
		try
		{
			double num = 1.0;
			if (anchor is Visual visual)
			{
				num = VisualTreeHelper.GetDpi(visual).DpiScaleY;
			}
			if (num <= 0.0)
			{
				num = 1.0;
			}
			double num2 = NativeWorkAreaHeightPx();
			double num3 = ((num2 > 0.0) ? (num2 / num) : SystemParameters.WorkArea.Height);
			return Math.Max(200.0, Math.Min(420.0, num3 - 230.0));
		}
		catch (Exception)
		{
			return Math.Max(200.0, Math.Min(420.0, SystemParameters.WorkArea.Height - 230.0));
		}
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out PtN pt);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromPoint(PtN pt, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MonitorInfoN info);

	private static double NativeWorkAreaHeightPx()
	{
		if (!GetCursorPos(out var pt))
		{
			return 0.0;
		}
		nint num = MonitorFromPoint(pt, 2u);
		if (num == IntPtr.Zero)
		{
			return 0.0;
		}
		MonitorInfoN info = new MonitorInfoN
		{
			cbSize = Marshal.SizeOf(typeof(MonitorInfoN))
		};
		if (!GetMonitorInfo(num, ref info))
		{
			return 0.0;
		}
		return info.rcWork.Bottom - info.rcWork.Top;
	}

	private static Visibility Vis(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return Visibility.Visible;
		}
		return Visibility.Collapsed;
	}

	public void SetStateToggle(StateToggleInfo info)
	{
		if (info == null)
		{
			string text = (StateOffText = string.Empty);
			string text2 = (StateOffTitle = text);
			string text4 = (StateOnText = text2);
			string text6 = (StateOnTitle = text4);
			string stateHeader = (StateCurrent = text6);
			StateHeader = stateHeader;
		}
		else
		{
			StateHeader = info.Header ?? string.Empty;
			StateCurrent = info.CurrentState ?? string.Empty;
			StateOnTitle = info.WhenOnTitle ?? string.Empty;
			StateOnText = info.WhenOnText ?? string.Empty;
			StateOffTitle = info.WhenOffTitle ?? string.Empty;
			StateOffText = info.WhenOffText ?? string.Empty;
		}
		RaiseAll();
	}

	public void SetVerdict(string valueCardLabel, HelpVerdict verdict, bool en)
	{
		ValueCardLabel = valueCardLabel ?? string.Empty;
		if (verdict == null || verdict.Level == HelpLevel.None)
		{
			string text = (VerdictLevel = string.Empty);
			string verdictText = (VerdictLabel = text);
			VerdictText = verdictText;
		}
		else
		{
			HnqaTip hnqaTip = this;
			string verdictLevel;
			if (verdict.Level == HelpLevel.Ok)
			{
				verdictLevel = "Ok";
			}
			else
			{
				verdictLevel = ((verdict.Level == HelpLevel.Warn) ? "Warn" : "Bad");
			}
			hnqaTip.VerdictLevel = verdictLevel;
			VerdictLabel = (verdict.Label.IsEmpty ? HelpCatalog.LevelText(verdict.Level, en) : verdict.Label.Get(en));
			VerdictText = verdict.Text.Get(en);
		}
		RaiseAll();
	}

	public void SetGuess(GuessDetail guess, string label)
	{
		Guess = guess;
		GuessLabel = label ?? string.Empty;
		RaiseAll();
	}

	private void RaiseAll()
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
	}

	public void SetLookup(string url, string text)
	{
		url = ((!string.IsNullOrEmpty(url) && InfoRow.IsSafeWebUrl(url)) ? url : string.Empty);
		text = text ?? string.Empty;
		if (!string.Equals(LookupUrl, url, StringComparison.Ordinal) || !string.Equals(LookupText, text, StringComparison.Ordinal))
		{
			LookupUrl = url;
			LookupText = text;
			PropertyChangedEventHandler propertyChangedEventHandler = PropertyChanged;
			if (propertyChangedEventHandler != null)
			{
				propertyChangedEventHandler(this, new PropertyChangedEventArgs("LookupUrl"));
				propertyChangedEventHandler(this, new PropertyChangedEventArgs("LookupText"));
				propertyChangedEventHandler(this, new PropertyChangedEventArgs("LookupVisibility"));
			}
		}
	}

	public void Set(string title, string abbr, string tier1Label, string tier1, string valueLabel, string value, string meaningLabel, string meaning, string tier2Label, string tier2, string sourceLabel, string sourceTag, string sourceText)
	{
		if ((0u | (Upd(Title, title, (string v) =>
		{
			Title = v;
		}) ? 1u : 0u) | (Upd(Abbr, abbr, (string v) =>
		{
			Abbr = v;
		}) ? 1u : 0u) | (Upd(Tier1Label, tier1Label, (string v) =>
		{
			Tier1Label = v;
		}) ? 1u : 0u) | (Upd(Tier1, tier1, (string v) =>
		{
			Tier1 = v;
		}) ? 1u : 0u) | (Upd(ValueLabel, valueLabel, (string v) =>
		{
			ValueLabel = v;
		}) ? 1u : 0u) | (Upd(Value, value, (string v) =>
		{
			Value = v;
		}) ? 1u : 0u) | (Upd(MeaningLabel, meaningLabel, (string v) =>
		{
			MeaningLabel = v;
		}) ? 1u : 0u) | (Upd(Meaning, meaning, (string v) =>
		{
			Meaning = v;
		}) ? 1u : 0u) | (Upd(Tier2Label, tier2Label, (string v) =>
		{
			Tier2Label = v;
		}) ? 1u : 0u) | (Upd(Tier2, tier2, (string v) =>
		{
			Tier2 = v;
		}) ? 1u : 0u) | (Upd(SourceLabel, sourceLabel, (string v) =>
		{
			SourceLabel = v;
		}) ? 1u : 0u) | (Upd(SourceTag, sourceTag, (string v) =>
		{
			SourceTag = v;
		}) ? 1u : 0u) | (Upd(SourceText, sourceText, (string v) =>
		{
			SourceText = v;
		}) ? 1u : 0u)) != 0)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
		}
	}

	public void SetIcon(string icon)
	{
		icon = icon ?? string.Empty;
		if (!string.Equals(Icon, icon, StringComparison.Ordinal))
		{
			Icon = icon;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Icon"));
		}
	}

	internal static string Brief(string text, int maxSentences, int maxChars)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return string.Empty;
		}
		string[] array = SentenceSplit.Split(text.Trim());
		int count = Math.Min(array.Length, maxSentences);
		string text2 = string.Join(" ", array, 0, count).Trim();
		if (text2.Length > maxChars)
		{
			int num = text2.LastIndexOf(' ', maxChars);
			if (num < maxChars / 2)
			{
				num = maxChars;
			}
			text2 = text2.Substring(0, num).TrimEnd(new char[4] { ',', ';', ':', ' ' }) + "…";
		}
		return text2;
	}

	private static bool Upd(string old, string val, Action<string> set)
	{
		val = val ?? string.Empty;
		if (string.Equals(old, val, StringComparison.Ordinal))
		{
			return false;
		}
		set(val);
		return true;
	}
}
