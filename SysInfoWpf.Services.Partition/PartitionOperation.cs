using System;

namespace SysInfoWpf.Services.Partition;

public sealed class PartitionOperation
{
	public OpKind Kind;

	public bool AckLoss;

	public int DiskNumber;

	public int PartitionNumber;

	public long OldSize;

	public long SourceOffset;

	public string DiskUniqueId = "";

	public bool FullFormat;

	public bool Consolidate;

	public bool AllowDeleteShadows;

	public int AuxPartition;

	public string Value = "";

	public string OldValue = "";

	public int ClusterSize;

	public int MbrKind;

	public int DestDisk = -1;

	public string DestDiskId = "";

	public long AuxSize;

	public long AuxOffset;

	public char AuxLetter;

	public bool MetadataOnly;

	public bool FastPath;

	public long EstimatedCopyBytes = -1L;

	public bool NtfsLeftShrink;

	public bool LeftGrow;

	public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);

	public long NewSize;

	public long CreateOffset;

	public long CreateSize;

	public char OldLetter;

	public char NewLetter;

	public string Label = "";

	public string FileSystem = "NTFS";

	public string Description = "";

	public bool ShrinksLeft
	{
		get
		{
			if (MetadataOnly || NtfsLeftShrink)
			{
				return NewSize > 0;
			}
			return false;
		}
	}

	public bool Irreversible
	{
		get
		{
			if (Kind != OpKind.Delete && Kind != OpKind.Format && Kind != OpKind.DeleteAll && Kind != OpKind.WipeDisk && Kind != OpKind.ConvertStyle && Kind != OpKind.Merge && Kind != OpKind.Move && Kind != OpKind.WipePartition && Kind != OpKind.CopyDisk)
			{
				return Kind == OpKind.ConvertKeep;
			}
			return true;
		}
	}

	public bool IsDiskOp
	{
		get
		{
			if (Kind != OpKind.DeleteAll && Kind != OpKind.WipeDisk && Kind != OpKind.ConvertStyle && Kind != OpKind.InitDisk && Kind != OpKind.Mbr2Gpt && Kind != OpKind.RebuildBoot && Kind != OpKind.ConvertKeep && Kind != OpKind.DynamicToBasic)
			{
				return Kind == OpKind.CopyDisk;
			}
			return true;
		}
	}

	public PartitionOperation Clone()
	{
		return (PartitionOperation)MemberwiseClone();
	}
}
