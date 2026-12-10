namespace SysInfoWpf.Services;

public sealed class VpState
{
	public string DocB64 = "";

	public string SigB64 = "";

	public long Seq = -1L;

	public long LastOk;

	public long HighWater;

	public long FirstRun;

	public VpDoc Doc;

	public string KeyFp = "";

	public bool DroppedForeignKey;

	public string VerifyError = "";
}
