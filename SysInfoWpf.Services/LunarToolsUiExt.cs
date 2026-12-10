using System;

namespace SysInfoWpf.Services;

internal static class LunarToolsUiExt
{
	public static T Also<T>(this T x, Action<T> a)
	{
		a(x);
		return x;
	}
}
