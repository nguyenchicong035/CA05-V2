namespace SysInfoWpf.Services.NewPc;

public sealed record NewPcCartLine(NewPcTask Task, NewPcCartGroup Group)
{
	public string Id => Task.Id;
}
