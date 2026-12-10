using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Phien5;

internal sealed class WingetProgressParser
{
	private static readonly Regex Ansi = new Regex("\\x1B(\\[[0-9;?]*[ -/]*[@-~]|\\][^\\x07\\x1B]*(\\x07|\\x1B\\\\)|[@-Z\\\\-_])", RegexOptions.Compiled);

	private static readonly Regex Bytes = new Regex("(\\d+(?:[.,]\\d+)?)\\s*(B|KB|MB|GB)\\s*/\\s*(\\d+(?:[.,]\\d+)?)\\s*(B|KB|MB|GB)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex Percent = new Regex("(?<![\\d.,])(\\d{1,3})\\s?%", RegexOptions.Compiled);

	private static readonly Regex Url = new Regex("https://\\S+", RegexOptions.Compiled);

	private bool _downloadSeen;

	private bool _downloadDone;

	public WingetProgress Current { get; private set; } = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);

	public static string StripAnsi(string s)
	{
		return Ansi.Replace(s ?? "", "");
	}

	public bool Feed(string chunk)
	{
		string text = StripAnsi(chunk);
		if (text.Length == 0)
		{
			return false;
		}
		WingetProgress current = Current;
		MatchCollection matchCollection = Bytes.Matches(text);
		if (matchCollection.Count > 0)
		{
			Match match = matchCollection[matchCollection.Count - 1];
			long num = ToBytes(match.Groups[1].Value, match.Groups[2].Value);
			long num2 = ToBytes(match.Groups[3].Value, match.Groups[4].Value);
			if (num2 > 0)
			{
				_downloadSeen = true;
				double num3 = Math.Min(100.0, (double)num * 100.0 / (double)num2);
				if (num3 >= 100.0)
				{
					_downloadDone = true;
				}
				Current = new WingetProgress(WingetPhase.Downloading, num3, num, num2);
				return Current != current;
			}
		}
		if (!_downloadSeen && Url.IsMatch(text))
		{
			_downloadSeen = true;
			Current = new WingetProgress(WingetPhase.Downloading, null, 0L, 0L);
		}
		MatchCollection matchCollection2 = Percent.Matches(text);
		if (matchCollection2.Count > 0 && int.TryParse(matchCollection2[matchCollection2.Count - 1].Groups[1].Value, out var result) && result <= 100)
		{
			if (_downloadDone || !_downloadSeen || Current.Phase == WingetPhase.Installing)
			{
				Current = new WingetProgress(WingetPhase.Installing, result, 0L, 0L);
			}
			else
			{
				Current = Current with
				{
					Percent = result
				};
			}
			return Current != current;
		}
		if (_downloadDone && Current.Phase == WingetPhase.Downloading)
		{
			Current = new WingetProgress(WingetPhase.Installing, null, 0L, 0L);
		}
		return Current != current;
	}

	public void MarkInstalling()
	{
		_downloadDone = true;
		if (Current.Phase != WingetPhase.Installing)
		{
			Current = new WingetProgress(WingetPhase.Installing, null, 0L, 0L);
		}
	}

	private static long ToBytes(string num, string unit)
	{
		if (!double.TryParse(num.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0L;
		}
		double num2 = unit.ToUpperInvariant() switch
		{
			"KB" => 1024.0, 
			"MB" => 1048576.0, 
			"GB" => 1073741824.0, 
			_ => 1.0, 
		};
		return (long)(result * num2);
	}
}
