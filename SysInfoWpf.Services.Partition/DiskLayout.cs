using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Partition;

public sealed class DiskLayout
{
	public int Number;

	public string Model = "";

	public long Size;

	public string Style = "";

	public bool IsBoot;

	public bool IsSystem;

	public bool IsReadOnly;

	public bool IsOffline;

	public string BusType = "";

	public int SectorSize = 512;

	public string UniqueId = "";

	public string Signature = "";

	public string Unsupported = "";

	public List<PartInfo> Parts = new List<PartInfo>();

	public long ExtOffset;

	public long ExtSize;

	public bool HasExtended => ExtSize > 0;

	public int MbrSlotsUsed => Enumerable.Count(Parts, (PartInfo p) => p.Kind != PartKind.Unallocated && !p.IsLogical) + ((ExtSize > 0) ? 1 : 0);

	public bool InExtended(long off, long size)
	{
		if (ExtSize > 0 && off >= ExtOffset)
		{
			return off + size <= ExtOffset + ExtSize;
		}
		return false;
	}

	public DiskLayout Clone()
	{
		DiskLayout diskLayout = (DiskLayout)MemberwiseClone();
		diskLayout.Parts = Parts.Select((PartInfo p) => p.Clone()).ToList();
		return diskLayout;
	}
}
