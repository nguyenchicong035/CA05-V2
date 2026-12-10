using System;
using System.Collections.Generic;

namespace SysInfoWpf;

public sealed class GpuAdaptersChangedEventArgs : EventArgs
{
	public IReadOnlyList<GpuInfo> Added { get; private set; }

	public IReadOnlyList<GpuInfo> Removed { get; private set; }

	public IReadOnlyList<GpuInfo> Current { get; private set; }

	public GpuAdaptersChangedEventArgs(IReadOnlyList<GpuInfo> added, IReadOnlyList<GpuInfo> removed, IReadOnlyList<GpuInfo> current)
	{
		Added = added;
		Removed = removed;
		Current = current;
	}
}
