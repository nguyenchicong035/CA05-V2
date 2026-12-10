namespace SysInfoWpf.Services.NewPc;

public readonly record struct NewPcResult(NewPcState State, string ReasonVi = "", string ReasonEn = "")
{
	public static NewPcResult Ok()
	{
		return new NewPcResult(NewPcState.Success);
	}
}
