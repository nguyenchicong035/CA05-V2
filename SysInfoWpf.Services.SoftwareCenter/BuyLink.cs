namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class BuyLink
{
	public string Url = "";

	public string LabelVi = "";

	public string LabelEn = "";

	public string Label(bool english)
	{
		if (!english)
		{
			return LabelVi;
		}
		return LabelEn;
	}
}
