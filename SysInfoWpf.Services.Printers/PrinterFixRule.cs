namespace SysInfoWpf.Services.Printers;

public sealed class PrinterFixRule
{
	public int Code;

	public PrinterDriverCatalog.RetryKind Action;

	public string Vi = "";

	public string En = "";

	public string HintVi = "";

	public string HintEn = "";
}
