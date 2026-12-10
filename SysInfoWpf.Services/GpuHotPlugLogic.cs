using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class GpuHotPlugLogic
{
	public const int DefaultMaxRetries = 3;

	public static string BuildDisplaySignature(IEnumerable<string> deviceTokens)
	{
		if (deviceTokens == null)
		{
			return string.Empty;
		}
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string deviceToken in deviceTokens)
		{
			if (!string.IsNullOrWhiteSpace(deviceToken))
			{
				sortedSet.Add(deviceToken.Trim().ToUpperInvariant());
			}
		}
		return string.Join(";", sortedSet);
	}

	public static bool HasSignatureChanged(string previousSignature, string currentSignature)
	{
		if (string.IsNullOrEmpty(previousSignature) || string.IsNullOrEmpty(currentSignature))
		{
			return true;
		}
		return !string.Equals(previousSignature, currentSignature, StringComparison.Ordinal);
	}

	public static bool ShouldScanWmiPnp(bool force, long lastScanTick, long nowTick, string previousSignature, string currentSignature, int minIntervalMs = 5000)
	{
		if (force)
		{
			return true;
		}
		if (!HasSignatureChanged(previousSignature, currentSignature))
		{
			return false;
		}
		if (lastScanTick != 0L)
		{
			return nowTick - lastScanTick >= minIntervalMs;
		}
		return true;
	}

	public static GpuDxgiDiffResult<T> DiffDxgiAdapters<T>(IReadOnlyList<T> existingRuntimes, IReadOnlyList<RawAdapterCandidate> rawAdapters, Func<T, long> getLuid, Func<T, bool> isPnpOnly, int currentRetryCount, int maxRetries = 3)
	{
		GpuDxgiDiffResult<T> gpuDxgiDiffResult = new GpuDxgiDiffResult<T>();
		IReadOnlyList<T> readOnlyList = existingRuntimes ?? Array.Empty<T>();
		IReadOnlyList<RawAdapterCandidate> readOnlyList2 = rawAdapters ?? Array.Empty<RawAdapterCandidate>();
		bool flag = false;
		for (int i = 0; i < readOnlyList.Count; i++)
		{
			if (!isPnpOnly(readOnlyList[i]))
			{
				flag = true;
				break;
			}
		}
		if ((readOnlyList2.Count == 0) & flag)
		{
			gpuDxgiDiffResult.IsTransientEmpty = true;
			if (currentRetryCount < maxRetries)
			{
				gpuDxgiDiffResult.ShouldScheduleRetry = true;
				gpuDxgiDiffResult.NextRetryCount = currentRetryCount + 1;
			}
			else
			{
				gpuDxgiDiffResult.ShouldScheduleRetry = false;
				gpuDxgiDiffResult.NextRetryCount = currentRetryCount;
			}
			return gpuDxgiDiffResult;
		}
		HashSet<long> hashSet = new HashSet<long>();
		bool flag2 = false;
		for (int j = 0; j < readOnlyList2.Count; j++)
		{
			RawAdapterCandidate item = readOnlyList2[j];
			if (!hashSet.Add(item.Luid))
			{
				continue;
			}
			T item2 = default;
			bool flag3 = false;
			for (int k = 0; k < readOnlyList.Count; k++)
			{
				if (getLuid(readOnlyList[k]) == item.Luid)
				{
					item2 = readOnlyList[k];
					flag3 = true;
					break;
				}
			}
			if (flag3)
			{
				gpuDxgiDiffResult.Kept.Add(item2);
			}
			else if (!item.Dx12Ready && currentRetryCount < maxRetries)
			{
				flag2 = true;
			}
			else
			{
				gpuDxgiDiffResult.AddedCandidates.Add(item);
			}
		}
		for (int l = 0; l < readOnlyList.Count; l++)
		{
			T val = readOnlyList[l];
			if (!isPnpOnly(val) && !hashSet.Contains(getLuid(val)))
			{
				gpuDxgiDiffResult.Removed.Add(val);
			}
		}
		gpuDxgiDiffResult.HasPendingNewAdapter = flag2;
		if (flag2)
		{
			gpuDxgiDiffResult.ShouldScheduleRetry = true;
			gpuDxgiDiffResult.NextRetryCount = currentRetryCount + 1;
		}
		else
		{
			gpuDxgiDiffResult.ShouldScheduleRetry = false;
			gpuDxgiDiffResult.NextRetryCount = 0;
		}
		return gpuDxgiDiffResult;
	}

	public static GpuPnpDiffResult<TRuntime, TPnp> DiffPnpOnly<TRuntime, TPnp>(IReadOnlyList<TRuntime> oldPnpRuntimes, IReadOnlyList<(uint VendorId, uint DeviceId)> activeDxgiPciIds, IReadOnlyList<TPnp> scannedPnpDevices, Func<TRuntime, string> getRuntimeInstanceId, Func<TPnp, string> getPnpInstanceId, Func<TPnp, (uint VendorId, uint DeviceId)> getPnpPciId)
	{
		GpuPnpDiffResult<TRuntime, TPnp> gpuPnpDiffResult = new GpuPnpDiffResult<TRuntime, TPnp>();
		IReadOnlyList<TRuntime> readOnlyList = oldPnpRuntimes ?? Array.Empty<TRuntime>();
		IReadOnlyList<(uint, uint)> readOnlyList2 = activeDxgiPciIds ?? Array.Empty<(uint, uint)>();
		IReadOnlyList<TPnp> readOnlyList3 = scannedPnpDevices ?? Array.Empty<TPnp>();
		HashSet<TRuntime> hashSet = new HashSet<TRuntime>();
		for (int i = 0; i < readOnlyList3.Count; i++)
		{
			TPnp val = readOnlyList3[i];
			(uint, uint) tuple = getPnpPciId(val);
			bool flag = false;
			for (int j = 0; j < readOnlyList2.Count; j++)
			{
				if (readOnlyList2[j].Item1 == tuple.Item1 && readOnlyList2[j].Item2 == tuple.Item2)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				continue;
			}
			string b = getPnpInstanceId(val) ?? string.Empty;
			TRuntime item = default;
			bool flag2 = false;
			for (int k = 0; k < readOnlyList.Count; k++)
			{
				if (string.Equals(getRuntimeInstanceId(readOnlyList[k]), b, StringComparison.OrdinalIgnoreCase))
				{
					item = readOnlyList[k];
					flag2 = true;
					break;
				}
			}
			if (flag2)
			{
				gpuPnpDiffResult.Kept.Add(item);
				hashSet.Add(item);
			}
			else
			{
				gpuPnpDiffResult.AddedDevices.Add(val);
			}
		}
		for (int l = 0; l < readOnlyList.Count; l++)
		{
			TRuntime item2 = readOnlyList[l];
			if (!hashSet.Contains(item2))
			{
				gpuPnpDiffResult.Removed.Add(item2);
			}
		}
		return gpuPnpDiffResult;
	}
}
