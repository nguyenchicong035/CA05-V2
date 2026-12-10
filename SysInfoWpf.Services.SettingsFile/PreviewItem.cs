using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class PreviewItem
{
	public string Key;

	public string Label;

	public JsonNode Current;

	public JsonNode New;

	public PreviewItemState State;

	public string BlockVi = "";

	public string BlockEn = "";

	public string BlockReason
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return BlockVi;
			}
			return BlockEn;
		}
	}
}
