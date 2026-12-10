using System;

namespace SysInfoWpf.Services.AiSearch;

public sealed class FeatureEntry
{
	public string Key = "";

	public FeatureKind Kind;

	public string TitleVi = "";

	public string TitleEn = "";

	public string DescVi = "";

	public string DescEn = "";

	public string[] SynVi = Array.Empty<string>();

	public string[] SynEn = Array.Empty<string>();

	public string[] Keywords = Array.Empty<string>();

	public string Target = "";

	public string IconKey = "";

	public ToolsSearchCore.SearchEntry Tool;

	public ToolsSearchCore.ToolsSearchGroup Group;

	public string Title(bool en)
	{
		if (!en || TitleEn.Length <= 0)
		{
			return TitleVi;
		}
		return TitleEn;
	}

	public string Desc(bool en)
	{
		if (!en || DescEn.Length <= 0)
		{
			return DescVi;
		}
		return DescEn;
	}
}
