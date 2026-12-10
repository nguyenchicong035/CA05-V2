namespace SysInfoWpf.Services;

public sealed class VietHoliday
{
	public string Vi;

	public string En;

	public bool Lunar;

	public bool Major;

	public int Day;

	public int Month;

	public string Calendar(bool en)
	{
		if (!Lunar)
		{
			if (en)
			{
				return $"solar {Day}/{Month}";
			}
			return $"dương lịch {Day}/{Month}";
		}
		if (en)
		{
			return $"lunar {Day}/{Month}";
		}
		return $"âm lịch {Day}/{Month}";
	}

	public string Label(bool en)
	{
		return (en ? En : Vi) + " (" + Calendar(en) + ")";
	}
}
