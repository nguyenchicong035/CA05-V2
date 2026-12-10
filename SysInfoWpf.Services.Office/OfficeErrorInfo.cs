namespace SysInfoWpf.Services.Office;

public sealed class OfficeErrorInfo
{
	public OfficeErrorCode Code;

	public string Id = "";

	public string TitleVi = "";

	public string TitleEn = "";

	public string CauseVi = "";

	public string CauseEn = "";

	public string FixVi = "";

	public string FixEn = "";

	public bool CanRetry;
}
