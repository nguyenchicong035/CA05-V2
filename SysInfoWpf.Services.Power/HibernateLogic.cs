using System;

namespace SysInfoWpf.Services.Power;

public static class HibernateLogic
{
	public static bool Set(bool on, Func<bool> powercfg, Func<bool> api, Func<bool> isOn)
	{
		if (Try(isOn) == on)
		{
			return true;
		}
		if (Try(powercfg) && Try(isOn) == on)
		{
			return true;
		}
		if (Try(api))
		{
			return Try(isOn) == on;
		}
		return false;
	}

	private static bool Try(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch (Exception)
		{
			return false;
		}
	}
}
