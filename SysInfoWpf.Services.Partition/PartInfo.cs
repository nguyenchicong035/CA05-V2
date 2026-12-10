using System;

namespace SysInfoWpf.Services.Partition;

public sealed class PartInfo
{
	public int DiskNumber;

	public int PartitionNumber;

	public long Offset;

	public long Size;

	public char Letter;

	public string GptType = "";

	public int MbrType;

	public bool IsSystem;

	public bool IsBoot;

	public bool IsHidden;

	public bool IsActive;

	public string Label = "";

	public string FileSystem = "";

	public long VolumeSize;

	public long FreeBytes = -1L;

	public string VolumePath = "";

	public PartKind Kind;

	public bool Simulated;

	public bool IsLogical;

	public long End => Offset + Size;

	public long UsedBytes
	{
		get
		{
			if (FreeBytes < 0 || VolumeSize <= 0)
			{
				return -1L;
			}
			return Math.Max(0L, VolumeSize - FreeBytes);
		}
	}

	public bool IsProtected
	{
		get
		{
			if (Kind != PartKind.Esp && Kind != PartKind.Msr && Kind != PartKind.Recovery)
			{
				return Kind == PartKind.OtherSystem;
			}
			return true;
		}
	}

	public string LetterText
	{
		get
		{
			if (Letter == '\0')
			{
				return "";
			}
			return Letter + ":";
		}
	}

	public string Title => Kind switch
	{
		PartKind.Unallocated => "Chưa phân vùng", 
		PartKind.Esp => "EFI (khởi động)", 
		PartKind.Msr => "MSR (dành riêng)", 
		PartKind.Recovery => "Recovery (khôi phục)", 
		PartKind.OtherSystem => "Hệ thống", 
		_ => ((LetterText.Length > 0) ? (LetterText + " ") : "") + ((!string.IsNullOrWhiteSpace(Label)) ? Label.Trim() : ((Kind == PartKind.Os) ? "Windows" : "Dữ liệu")), 
	};

	public PartInfo Clone()
	{
		return (PartInfo)MemberwiseClone();
	}
}
