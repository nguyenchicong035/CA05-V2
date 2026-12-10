using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public sealed class LegalDocument
{
	public string Title { get; set; }

	public string Content { get; set; }

	public string TitleEn { get; set; }

	public string ContentEn { get; set; }

	public int Revision { get; set; }

	private bool UseEn
	{
		get
		{
			if (LanguageManager.IsEnglish)
			{
				return !string.IsNullOrWhiteSpace(ContentEn);
			}
			return false;
		}
	}

	[JsonIgnore]
	public string DisplayTitle
	{
		get
		{
			if (!UseEn)
			{
				return Title;
			}
			if (!string.IsNullOrWhiteSpace(TitleEn))
			{
				return TitleEn;
			}
			return "";
		}
	}

	[JsonIgnore]
	public string DisplayContent
	{
		get
		{
			if (!UseEn)
			{
				return Content;
			}
			return ContentEn;
		}
	}
}
