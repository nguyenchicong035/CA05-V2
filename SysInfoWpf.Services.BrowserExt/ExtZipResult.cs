namespace SysInfoWpf.Services.BrowserExt;

public readonly record struct ExtZipResult(bool Ok, string Folder, string Vi, string En)
{
	public static ExtZipResult Fail(string vi, string en)
	{
		return new ExtZipResult(Ok: false, "", vi, en);
	}
}
