using SysInfoWpf.Models.RamDeepTest;

namespace SysInfoWpf.Services.RamDeepTest;

public sealed class RamDeepPreflightItem
{
	public string Key = "";

	public string Title = "";

	public RamDeepPreflightStatus Status;

	public string Detail = "";

	public string FixAction = "";

	public string StatusText => Status switch
	{
		RamDeepPreflightStatus.Pass => "Đạt", 
		RamDeepPreflightStatus.Warn => "Cảnh báo", 
		RamDeepPreflightStatus.Fail => "Chưa đạt", 
		_ => "Không rõ", 
	};
}
