namespace SysInfoWpf.Services;

public sealed class ExpansionSlotInfo
{
	public string Designation = "";

	public string Tag = "";

	public string Kind = "";

	public int Usage;

	public bool IsAvailable => Usage == 3;

	public bool IsInUse => Usage == 4;

	public string UsageText => Usage switch
	{
		3 => "Khe cắm còn trống", 
		4 => "Đang sử dụng", 
		5 => "Không khả dụng", 
		1 => "Khác", 
		_ => "Không rõ trạng thái", 
	};
}
