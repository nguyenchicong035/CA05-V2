using System;

namespace SysInfoWpf.Services;

public sealed class FirewallBlockerException : Exception
{
	public FirewallBlockerException(string message, Exception inner = null)
		: base(message, inner)
	{
	}
}
