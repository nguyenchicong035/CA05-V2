using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class GpuDxgiDiffResult<T>
{
	public bool IsTransientEmpty { get; set; }

	public List<T> Kept { get; } = new List<T>();

	public List<RawAdapterCandidate> AddedCandidates { get; } = new List<RawAdapterCandidate>();

	public List<T> Removed { get; } = new List<T>();

	public bool HasPendingNewAdapter { get; set; }

	public bool ShouldScheduleRetry { get; set; }

	public int NextRetryCount { get; set; }
}
