using System;
using System.Collections.Generic;

namespace SysInfoWpf.Controls;

public sealed class SpotlightOptions
{
	public string Placeholder = "Tìm công cụ, cài đặt…";

	public string[] Chips = new string[0];

	public Func<string, string, List<SpotlightItem>> Search;

	public Func<string, List<SpotlightItem>> Suggestions;

	public Func<string, List<string>> DidYouMean;

	public string AiSource;

	public Func<IReadOnlyList<string>, string, List<SpotlightItem>> AiItems;

	public Action RequestRefresh;

	public Action Closed;
}
