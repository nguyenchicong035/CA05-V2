using System;

namespace SysInfoWpf.Services;

public sealed class HelpEntry
{
	public string Key { get; }

	public string Icon { get; }

	public Bi Title { get; }

	public string Abbr { get; }

	public Bi Tech { get; }

	public Bi Plain { get; }

	public string SourceCode { get; }

	public Bi Source { get; }

	public Func<string, HelpVerdict> Judge { get; }

	public Func<string, string, HelpVerdict> Strength { get; set; }

	public Bi Hint { get; set; }

	public HelpEntry(string key, string icon, Bi title, string abbr, Bi tech, Bi plain, string sourceCode, Bi source, Func<string, HelpVerdict> judge = null)
	{
		Key = key;
		Icon = icon ?? "";
		Title = title;
		Abbr = abbr ?? "";
		Tech = tech;
		Plain = plain;
		SourceCode = sourceCode ?? "";
		Source = source;
		Judge = judge;
	}
}
