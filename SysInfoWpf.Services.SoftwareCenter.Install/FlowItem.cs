namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class FlowItem
{
	public string Id = "";

	public string Name = "";

	public FlowKind Kind;

	public FlowStatus Status;

	public string ReasonVi = "";

	public string ReasonEn = "";

	public bool Stopped;

	public bool Finished
	{
		get
		{
			FlowStatus status = Status;
			if (status == FlowStatus.DownloadFailed || (uint)(status - 5) <= 3u)
			{
				return true;
			}
			return false;
		}
	}
}
