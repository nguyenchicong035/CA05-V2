using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class GpuPnpDiffResult<TRuntime, TPnp>
{
	public List<TRuntime> Kept { get; } = new List<TRuntime>();

	public List<TPnp> AddedDevices { get; } = new List<TPnp>();

	public List<TRuntime> Removed { get; } = new List<TRuntime>();
}
