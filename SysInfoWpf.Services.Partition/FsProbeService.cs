using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Partition;

public static class FsProbeService
{
	public static void Apply(IReadOnlyList<DiskLayout> disks)
	{
		foreach (DiskLayout disk in disks)
		{
			List<PartInfo> list = disk.Parts.Where((PartInfo p) => p.Kind == PartKind.Data && p.Size > 0 && (string.IsNullOrEmpty(p.FileSystem) || p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase))).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			try
			{
				using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(disk.Number, disk.Size, Math.Max(512, disk.SectorSize));
				foreach (PartInfo item in list)
				{
					int num = (int)Math.Min(262144L, item.Size) / 4096 * 4096;
					if (num < 4096)
					{
						continue;
					}
					byte[] b = new byte[num];
					try
					{
						physicalDiskDevice.Read(item.Offset, b, num);
						string text = PartitionLabels.Probe(b);
						if (text.Length > 0)
						{
							item.FileSystem = text;
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("WinDiskDevice.Catch", ex);
					}
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("WinDiskDevice.Catch", ex2);
			}
		}
	}
}
