using System;
using System.Runtime.Versioning;

namespace SysInfoWpf.Services.SoftwareCenter.Inventory;

[SupportedOSPlatform("windows")]
public static class InventoryService
{
	public static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(60L);

	private static readonly SnapshotCache<SoftwareInventory> Cache = new SnapshotCache<SoftwareInventory>(SoftwareInventoryReader.Read, DefaultTtl, null, (SoftwareInventory inv) => inv.ReadOk);

	public static SoftwareInventory Get()
	{
		return Cache.Get();
	}

	public static void Invalidate()
	{
		Cache.Invalidate();
	}
}
