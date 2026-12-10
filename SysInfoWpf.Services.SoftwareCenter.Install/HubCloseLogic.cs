namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class HubCloseLogic
{
	public static CloseAction Decide(bool busy, CloseChoice choice)
	{
		if (!busy)
		{
			return CloseAction.CloseNow;
		}
		return choice switch
		{
			CloseChoice.RunInBackground => CloseAction.Hide, 
			CloseChoice.StopAllAndClose => CloseAction.CloseNow, 
			_ => CloseAction.StayOpen, 
		};
	}

	public static bool CloseWhenDrained(bool hiddenInBackground, bool busy)
	{
		if (hiddenInBackground)
		{
			return !busy;
		}
		return false;
	}
}
