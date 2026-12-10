using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public sealed class DeletedFile
{
	public long Record;

	public long ParentRecord = -1L;

	public string Name = "";

	public string FolderPath = "\\";

	public long Size;

	public DateTime ModifiedUtc;

	public string Category = "Khác";

	public string Integrity = "Tốt (Nguyên vẹn)";

	public bool Resident;

	public byte[] ResidentData;

	public List<(long Lcn, long Count)> Runs = new List<(long, long)>();

	public bool IsRawCarved;

	public long RawOffset;

	public bool Deleted = true;

	public bool Compressed;

	public bool Encrypted;

	public int CompressionUnit;

	public string Note = "";

	public List<(long Off, long Len)> ByteRuns;

	public double Overwritten = -1.0;

	public int ParentSeq;

	public bool Partial;

	internal List<(long StartVcn, long Rec)> AttrList;

	internal List<(long Lcn, long Count)> AttrListRuns;

	internal long AttrListSize;

	internal List<(long StartVcn, List<(long Lcn, long Count)> Runs)> DataPieces;

	public long NameSize;

	public bool RunsLost
	{
		get
		{
			if (Deleted && !Resident && !IsRawCarved && (Runs == null || Runs.Count == 0))
			{
				if (NameSize <= 0 && AttrList == null)
				{
					return AttrListRuns != null;
				}
				return true;
			}
			return false;
		}
	}

	public string OrigFolder => RecoveryPath.Canon(FolderPath);

	public string SizeText
	{
		get
		{
			if (!RunsLost || Size > 0 || NameSize <= 0)
			{
				return PartFmt.Size(Size);
			}
			return "~" + PartFmt.Size(NameSize);
		}
	}

	public string Tip => Name + "\nThư mục: " + FolderPath + "\nDung lượng: " + SizeText + "\nPhân loại: " + Category + "\nTrạng thái: " + Integrity;

	public string DateText
	{
		get
		{
			if (ModifiedUtc.Year <= 1980)
			{
				return "—";
			}
			return ModifiedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
		}
	}

	public override string ToString()
	{
		return Name + " (" + PartFmt.Size(Size) + ")";
	}
}
