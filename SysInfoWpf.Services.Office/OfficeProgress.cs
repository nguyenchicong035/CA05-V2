namespace SysInfoWpf.Services.Office;

public sealed class OfficeProgress
{
	public OfficeStage Stage;

	public long? BytesDone;

	public long? BytesTotal;

	public double? BytesPerSecond;

	public string DetailVi = "";

	public string DetailEn = "";

	public string TechLine = "";
}
