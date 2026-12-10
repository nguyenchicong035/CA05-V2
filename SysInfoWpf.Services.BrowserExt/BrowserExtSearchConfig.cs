using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class BrowserExtSearchConfig
{
	public ExtSearchMode Mode;

	public string StoreSearchUrl = "";

	public string ServerUrl = "";

	public int MinRatingX10;

	public long MinUsers;

	public HashSet<string> BlockIds = new HashSet<string>(StringComparer.Ordinal);

	public List<string> BlockWords = new List<string>();

	public static BrowserExtSearchConfig Off => new BrowserExtSearchConfig();
}
