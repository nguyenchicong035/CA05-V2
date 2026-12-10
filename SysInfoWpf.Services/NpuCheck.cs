namespace SysInfoWpf.Services;

public sealed class NpuCheck
{
	public string Title = "";

	public string Detail = "";

	public NpuCheckState State;

	public bool Critical;

	public double Ms;

	public Remediation Remediation;

	public NpuCheck()
	{
	}

	public NpuCheck(string title, NpuCheckState st, string detail, bool critical = false)
	{
		Title = title;
		State = st;
		Detail = detail ?? "";
		Critical = critical;
	}
}
