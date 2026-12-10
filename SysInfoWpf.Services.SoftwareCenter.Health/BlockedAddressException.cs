using System;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class BlockedAddressException : Exception
{
	public BlockedAddressException(string host)
		: base("blocked address for host " + host)
	{
	}
}
