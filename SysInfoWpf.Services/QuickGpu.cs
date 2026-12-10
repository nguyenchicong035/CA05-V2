namespace SysInfoWpf.Services;

public sealed class QuickGpu
{
	public string Name = "";

	public bool Discrete;

	public QuickGpu()
	{
	}

	public QuickGpu(string name, bool discrete)
	{
		Name = name ?? "";
		Discrete = discrete;
	}
}
