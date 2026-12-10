using System;

namespace SysInfoWpf.Services;

public sealed class DiskBenchException : Exception
{
	public DiskBenchException(string message)
		: base(message)
	{
	}

	public DiskBenchException(string message, Exception inner)
		: base(message, inner)
	{
	}
}
