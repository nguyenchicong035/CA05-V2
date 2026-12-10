namespace SysInfoWpf.Services.BrowserExt;

public sealed class BrowserExtension
{
	public string Id = "";

	public string Name = "";

	public string Publisher = "";

	public string Group = "";

	public string NameEn = "";

	public string DescriptionVi = "";

	public string DescriptionEn = "";

	public bool NewPcDefault;

	public string ChromeId = "";

	public string ChromeUpdateUrl = "";

	public string ChromeStoreUrl = "";

	public string EdgeId = "";

	public string EdgeUpdateUrl = "";

	public string EdgeStoreUrl = "";

	public string IconUrl = "";

	public string ZipUrl = "";

	public string ZipSha256 = "";

	public string ZipVersion = "";

	public long ZipSize;

	public string DisplayName => NameFor(LanguageManager.IsEnglish);

	public bool HasZip => ZipUrl.Length > 0;

	public bool UsesZip
	{
		get
		{
			if (HasZip && ChromeId.Length == 0)
			{
				return EdgeId.Length == 0;
			}
			return false;
		}
	}

	public string NameFor(bool english)
	{
		if (!english || NameEn.Length <= 0)
		{
			return Name;
		}
		return NameEn;
	}

	public bool Supports(BrowserKind b)
	{
		return IdFor(b).Length > 0;
	}

	public string IdFor(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return EdgeId;
		}
		return ChromeId;
	}

	public string UpdateUrlFor(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return EdgeUpdateUrl;
		}
		return ChromeUpdateUrl;
	}

	public string StoreUrlFor(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return EdgeStoreUrl;
		}
		return ChromeStoreUrl;
	}
}
