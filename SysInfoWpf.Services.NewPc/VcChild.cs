using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.NewPc;

public sealed record VcChild(string Line, int Year, string LabelVi, string LabelEn, CpuArch Arch, string WingetId, int Order)
{
	public bool Legacy => Year < 2015;

	public string ArchName => Arch switch
	{
		CpuArch.X64 => "x64", 
		CpuArch.Arm64 => "arm64", 
		_ => "x86", 
	};

	public string TaskId => "vc:" + Line + ":" + ArchName;
}
