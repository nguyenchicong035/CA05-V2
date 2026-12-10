using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class DiskInfoContext
{
	public StorageSmart[] Lhm = new StorageSmart[0];

	public readonly HashSet<StorageSmart> LhmUsed = new HashSet<StorageSmart>();

	public int DiskCount;

	public readonly Dictionary<string, byte[]> AtaData = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public readonly Dictionary<string, byte[]> AtaThresholds = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
}
