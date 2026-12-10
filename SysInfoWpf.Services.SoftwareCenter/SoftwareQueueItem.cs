using System.Threading;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareQueueItem
{
	public PackageView View;

	public QueueState State;

	public SoftwareInstallStage Stage;

	public long? BytesDone;

	public long? BytesTotal;

	public string DetailVi = "";

	public string DetailEn = "";

	public SoftwareInstallResult Result;

	public SoftwareInstallError LocalError;

	internal CancellationTokenSource Cts = new CancellationTokenSource();

	public string Slug => View.Package.Slug;

	public SoftwareInstallError Error => Result?.Error ?? LocalError;

	public bool CanRetry
	{
		get
		{
			QueueState state = State;
			if ((uint)(state - 3) <= 2u)
			{
				return true;
			}
			return false;
		}
	}

	public bool CanCancel
	{
		get
		{
			QueueState state = State;
			if ((uint)state <= 1u)
			{
				return true;
			}
			return false;
		}
	}
}
