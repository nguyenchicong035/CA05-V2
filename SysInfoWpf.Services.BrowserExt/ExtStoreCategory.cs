namespace SysInfoWpf.Services.BrowserExt;

public sealed record ExtStoreCategory(string Slug, string NameVi, string NameEn)
{
	public string Name(bool english)
	{
		if (!english)
		{
			return NameVi;
		}
		return NameEn;
	}
}
