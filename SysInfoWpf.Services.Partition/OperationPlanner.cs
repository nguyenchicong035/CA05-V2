using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Partition;

public static class OperationPlanner
{
	public sealed class BootPlan
	{
		public List<PartitionOperation> Pre = new List<PartitionOperation>();

		public List<PartitionOperation> Boot = new List<PartitionOperation>();

		public List<PartitionOperation> Post = new List<PartitionOperation>();

		public Dictionary<string, string> Why = new Dictionary<string, string>();

		public bool Hard;

		public string Error = "";

		public bool Any => Boot.Count > 0;

		public bool RequiresPreOsReboot => Any;

		public List<PartitionOperation> All => Pre.Concat(Boot).Concat(Post).ToList();
	}

	public const long EdgeCopyBytes = 67108864L;

	public static int CreatedNumber(int opIndex)
	{
		return -1000 - opIndex;
	}

	public static int OpIndexOf(PartInfo p)
	{
		if (p == null || p.PartitionNumber > -1000)
		{
			return -1;
		}
		return -1000 - p.PartitionNumber;
	}

	public static List<DiskLayout> Simulate(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops)
	{
		List<DiskLayout> list = real.Select((DiskLayout d) => d.Clone()).ToList();
		for (int num = 0; num < ops.Count; num++)
		{
			Apply(ops[num], list, num);
		}
		return list;
	}

	private static PartInfo Find(DiskLayout d, int part)
	{
		return d.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == part && x.Kind != PartKind.Unallocated);
	}

	private static PartInfo NewPart(DiskLayout d, PartitionOperation op, int index, long off, long size)
	{
		return new PartInfo
		{
			DiskNumber = d.Number,
			PartitionNumber = CreatedNumber(index),
			Offset = off,
			Size = size,
			Letter = op.NewLetter,
			Label = op.Label,
			FileSystem = op.FileSystem,
			Kind = PartKind.Data,
			Simulated = true,
			VolumeSize = size,
			FreeBytes = size
		};
	}

	public static void Apply(PartitionOperation op, List<DiskLayout> disks, int index)
	{
		DiskLayout diskLayout = disks.FirstOrDefault((DiskLayout x) => x.Number == op.DiskNumber);
		if (diskLayout == null)
		{
			return;
		}
		if (op.IsDiskOp)
		{
			if (op.Kind == OpKind.DeleteAll || op.Kind == OpKind.WipeDisk)
			{
				diskLayout.Parts.Clear();
				diskLayout.Style = "RAW";
			}
			if (op.Kind == OpKind.ConvertStyle || op.Kind == OpKind.InitDisk)
			{
				diskLayout.Style = op.FileSystem;
			}
			if (op.Kind == OpKind.Mbr2Gpt)
			{
				diskLayout.Style = "GPT";
			}
			if (op.Kind == OpKind.CopyDisk)
			{
				DiskLayout t = disks.FirstOrDefault((DiskLayout x) => x.Number == op.DestDisk);
				if (t != null)
				{
					t.Style = diskLayout.Style;
					t.Parts = diskLayout.Parts.Where((PartInfo x) => x.Kind != PartKind.Unallocated && (!(op.Value ?? "").StartsWith("os", StringComparison.Ordinal) || x.Kind != PartKind.Data)).Select((PartInfo x) =>
					{
						PartInfo partInfo6 = x.Clone();
						partInfo6.DiskNumber = t.Number;
						partInfo6.Letter = '\0';
						partInfo6.IsBoot = (partInfo6.IsSystem = false);
						partInfo6.Simulated = true;
						return partInfo6;
					}).ToList();
					DiskPartitionManagerService.AddGaps(t);
				}
				return;
			}
			if (op.Kind == OpKind.ConvertKeep)
			{
				diskLayout.Style = op.FileSystem;
				if (op.FileSystem == "MBR")
				{
					diskLayout.Parts.RemoveAll((PartInfo x) => x.Kind == PartKind.Msr);
				}
			}
			if (op.Kind == OpKind.DynamicToBasic)
			{
				diskLayout.Style = ((op.FileSystem.Length > 0) ? op.FileSystem : diskLayout.Style);
			}
			DiskPartitionManagerService.AddGaps(diskLayout);
			return;
		}
		PartInfo partInfo = Find(diskLayout, op.PartitionNumber);
		switch (op.Kind)
		{
		case OpKind.Split:
		case OpKind.Resize:
			if (partInfo == null)
			{
				return;
			}
			if (partInfo.FreeBytes >= 0)
			{
				partInfo.FreeBytes = Math.Max(0L, partInfo.FreeBytes + (op.NewSize - partInfo.Size));
			}
			partInfo.VolumeSize = op.NewSize;
			partInfo.Size = op.NewSize;
			partInfo.Simulated = true;
			if (op.Kind == OpKind.Split)
			{
				diskLayout.Parts.Add(NewPart(diskLayout, op, index, op.CreateOffset, op.CreateSize));
			}
			break;
		case OpKind.Create:
			diskLayout.Parts.Add(NewPart(diskLayout, op, index, op.CreateOffset, op.CreateSize));
			break;
		case OpKind.Delete:
			if (partInfo != null)
			{
				diskLayout.Parts.Remove(partInfo);
			}
			break;
		case OpKind.Format:
			if (partInfo != null)
			{
				partInfo.Label = op.Label;
				partInfo.FileSystem = op.FileSystem;
				partInfo.FreeBytes = partInfo.VolumeSize;
				partInfo.Simulated = true;
			}
			break;
		case OpKind.ChangeLetter:
			if (partInfo != null)
			{
				partInfo.Letter = op.NewLetter;
				partInfo.Simulated = true;
			}
			break;
		case OpKind.Label:
			if (partInfo != null)
			{
				partInfo.Label = op.Label;
				partInfo.Simulated = true;
			}
			break;
		case OpKind.WipePartition:
			if (partInfo != null)
			{
				partInfo.FileSystem = "";
				partInfo.FreeBytes = -1L;
				partInfo.VolumeSize = -1L;
				partInfo.Label = "";
				partInfo.Simulated = true;
			}
			break;
		case OpKind.ConvertToNtfs:
			if (partInfo != null)
			{
				partInfo.FileSystem = "NTFS";
				partInfo.Simulated = true;
			}
			break;
		case OpKind.NtfsToFat32:
			if (partInfo != null)
			{
				partInfo.FileSystem = "FAT32";
				partInfo.Simulated = true;
			}
			break;
		case OpKind.ChangeClusterKeep:
			if (partInfo != null)
			{
				partInfo.Simulated = true;
			}
			break;
		case OpKind.ChangeType:
		case OpKind.ChangeSerial:
			if (partInfo != null)
			{
				partInfo.Simulated = true;
			}
			break;
		case OpKind.SetHidden:
			if (partInfo != null)
			{
				bool flag = (partInfo.IsHidden = op.Value == "1");
				partInfo.Simulated = true;
				partInfo.Letter = ((!flag) ? op.NewLetter : '\0');
				if (!flag && partInfo.Kind == PartKind.OtherSystem && !partInfo.IsSystem && (partInfo.GptType.Length == 0 || partInfo.GptType == "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}"))
				{
					partInfo.Kind = PartKind.Data;
				}
			}
			break;
		case OpKind.SetMbrKind:
		{
			if (partInfo == null)
			{
				break;
			}
			partInfo.IsLogical = op.Value == "L";
			partInfo.Simulated = true;
			List<PartInfo> list = diskLayout.Parts.Where((PartInfo x) => x.IsLogical && x.Kind != PartKind.Unallocated).ToList();
			if (list.Count == 0)
			{
				diskLayout.ExtOffset = 0L;
				diskLayout.ExtSize = 0L;
				break;
			}
			long num3 = list.Min((PartInfo x) => x.Offset) - 1048576;
			long num4 = list.Max((PartInfo x) => x.End);
			if (op.Value == "L")
			{
				num3 = Math.Min(num3, (diskLayout.ExtSize > 0) ? diskLayout.ExtOffset : num3);
				num4 = Math.Max(num4, (diskLayout.ExtSize > 0) ? (diskLayout.ExtOffset + diskLayout.ExtSize) : num4);
			}
			diskLayout.ExtOffset = num3;
			diskLayout.ExtSize = num4 - num3;
			break;
		}
		case OpKind.SetActive:
		{
			if (partInfo == null)
			{
				break;
			}
			bool flag2 = op.Value == "1";
			if (flag2)
			{
				foreach (PartInfo part in diskLayout.Parts)
				{
					part.IsActive = false;
				}
			}
			partInfo.IsActive = flag2;
			partInfo.Simulated = true;
			break;
		}
		case OpKind.ExtendPastRecovery:
		{
			PartInfo partInfo3 = Find(diskLayout, op.AuxPartition);
			if (partInfo == null || partInfo3 == null)
			{
				return;
			}
			diskLayout.Parts.Remove(partInfo3);
			if (partInfo.FreeBytes >= 0)
			{
				partInfo.FreeBytes += op.NewSize - partInfo.Size;
			}
			partInfo.VolumeSize = op.NewSize;
			partInfo.Size = op.NewSize;
			partInfo.Simulated = true;
			PartInfo partInfo4 = partInfo3.Clone();
			partInfo4.Offset = PartFmt.AlignUp(partInfo.End);
			partInfo4.Simulated = true;
			partInfo4.PartitionNumber = CreatedNumber(index);
			diskLayout.Parts.Add(partInfo4);
			break;
		}
		case OpKind.Move:
			if (partInfo == null)
			{
				break;
			}
			partInfo.Offset = op.CreateOffset;
			partInfo.Simulated = true;
			if (op.MetadataOnly && op.NewSize > 0)
			{
				partInfo.Size = op.NewSize;
				partInfo.VolumeSize = -1L;
				partInfo.FreeBytes = -1L;
			}
			else if (op.LeftGrow && op.NewSize > 0)
			{
				if (partInfo.FreeBytes >= 0)
				{
					partInfo.FreeBytes = Math.Max(0L, partInfo.FreeBytes + (op.NewSize - partInfo.Size));
				}
				partInfo.Size = op.NewSize;
				if (partInfo.VolumeSize > 0)
				{
					partInfo.VolumeSize = op.NewSize;
				}
			}
			else if (op.NtfsLeftShrink && op.NewSize > 0)
			{
				if (partInfo.FreeBytes >= 0)
				{
					partInfo.FreeBytes = Math.Max(0L, partInfo.FreeBytes - (partInfo.Size - op.NewSize));
				}
				partInfo.Size = op.NewSize;
				if (partInfo.VolumeSize > 0)
				{
					partInfo.VolumeSize = op.NewSize;
				}
			}
			break;
		case OpKind.CopyPartition:
			if (partInfo != null)
			{
				DiskLayout diskLayout2 = ((op.DestDisk >= 0) ? (disks.FirstOrDefault((DiskLayout x) => x.Number == op.DestDisk) ?? diskLayout) : diskLayout);
				PartInfo partInfo5 = partInfo.Clone();
				partInfo5.DiskNumber = diskLayout2.Number;
				partInfo5.Offset = op.CreateOffset;
				partInfo5.Letter = op.NewLetter;
				partInfo5.PartitionNumber = CreatedNumber(index);
				partInfo5.Simulated = true;
				if (op.NewSize > 0 && op.NewSize != partInfo5.Size)
				{
					long num2 = Math.Max(0L, partInfo.UsedBytes);
					partInfo5.Size = op.NewSize;
					partInfo5.VolumeSize = op.NewSize;
					partInfo5.FreeBytes = Math.Max(0L, op.NewSize - num2);
				}
				partInfo5.IsBoot = (partInfo5.IsSystem = false);
				if (partInfo5.Kind == PartKind.Os)
				{
					partInfo5.Kind = PartKind.Data;
				}
				diskLayout2.Parts.Add(partInfo5);
				diskLayout2.Parts = (from x in diskLayout2.Parts
					where x.Kind != PartKind.Unallocated
					orderby x.Offset
					select x).ToList();
				DiskPartitionManagerService.AddGaps(diskLayout2);
			}
			break;
		case OpKind.Merge:
		{
			PartInfo partInfo2 = Find(diskLayout, op.AuxPartition);
			if (partInfo == null || partInfo2 == null)
			{
				return;
			}
			long num = Math.Max(0L, partInfo2.UsedBytes);
			diskLayout.Parts.Remove(partInfo2);
			if (partInfo.FreeBytes >= 0)
			{
				partInfo.FreeBytes = Math.Max(0L, partInfo.FreeBytes + (op.NewSize - partInfo.Size) - num);
			}
			partInfo.VolumeSize = op.NewSize;
			partInfo.Size = op.NewSize;
			partInfo.Simulated = true;
			break;
		}
		}
		diskLayout.Parts = (from x in diskLayout.Parts
			where x.Kind != PartKind.Unallocated
			orderby x.Offset
			select x).ToList();
		if (diskLayout.Style == "MBR")
		{
			foreach (PartInfo item in diskLayout.Parts.Where((PartInfo x) => x.Simulated).ToList())
			{
				if (item.IsLogical || diskLayout.InExtended(item.Offset, item.Size))
				{
					item.IsLogical = true;
				}
				else
				{
					if ((op.Kind != OpKind.Create && op.Kind != OpKind.Split && op.Kind != OpKind.CopyPartition) || item.PartitionNumber != CreatedNumber(index) || !((MbrPlace(diskLayout, item.Offset, item.Size, item, out var logical, out var es, out var ee, out var shift, op.MbrKind).Length == 0) & logical))
					{
						continue;
					}
					item.IsLogical = true;
					diskLayout.ExtOffset = es;
					diskLayout.ExtSize = ee - es;
					if (shift > 0)
					{
						item.Offset += shift;
						item.Size -= shift;
						if (item.VolumeSize > 0)
						{
							item.VolumeSize -= shift;
						}
						if (item.FreeBytes > 0)
						{
							item.FreeBytes = Math.Max(0L, item.FreeBytes - shift);
						}
					}
				}
			}
			List<PartInfo> list2 = diskLayout.Parts.Where((PartInfo x) => x.IsLogical).ToList();
			if (list2.Count == 0)
			{
				diskLayout.ExtOffset = 0L;
				diskLayout.ExtSize = 0L;
			}
			else
			{
				long num5 = Math.Min((diskLayout.ExtSize > 0) ? diskLayout.ExtOffset : long.MaxValue, list2.Min((PartInfo x) => x.Offset) - 1048576);
				long num6 = Math.Max((diskLayout.ExtSize > 0) ? (diskLayout.ExtOffset + diskLayout.ExtSize) : 0, list2.Max((PartInfo x) => x.End));
				diskLayout.ExtOffset = num5;
				diskLayout.ExtSize = num6 - num5;
			}
		}
		DiskPartitionManagerService.AddGaps(diskLayout);
	}

	public static string MbrKindWhy(DiskLayout d, PartInfo p, bool toLogical)
	{
		if (d.Style != "MBR")
		{
			return "chỉ ổ MBR mới có phân vùng chính / logical.";
		}
		if (p.IsProtected || p.Kind == PartKind.Os || p.IsBoot || p.IsActive)
		{
			return "không đổi kiểu phân vùng Windows / khởi động / Active (máy có thể không khởi động được).";
		}
		List<PartInfo> source = d.Parts.Where((PartInfo x) => x.Kind != PartKind.Unallocated && x != p).ToList();
		long num = Math.Max(512, d.SectorSize);
		if (toLogical)
		{
			if (p.IsLogical)
			{
				return "đã là phân vùng logical.";
			}
			long num2 = (from x in source
				where x.End <= p.Offset
				select x.End).DefaultIfEmpty(num).Max();
			if (p.Offset - num2 < num)
			{
				return "không có chỗ cho EBR ngay trước phân vùng (cần ≥ 1 MB trống phía trước) - dời phân vùng sang phải 1 MB trước.";
			}
			if (d.ExtSize > 0)
			{
				long a = Math.Min(p.Offset, d.ExtOffset);
				long b = Math.Max(p.End, d.ExtOffset + d.ExtSize);
				if (source.Any((PartInfo x) => !x.IsLogical && x.Offset < b && x.End > a))
				{
					return "có phân vùng chính nằm giữa phân vùng này và vùng mở rộng.";
				}
			}
			return "";
		}
		if (!p.IsLogical)
		{
			return "đã là phân vùng chính.";
		}
		List<PartInfo> list = source.Where((PartInfo x) => x.IsLogical).ToList();
		if (list.Any((PartInfo x) => x.Offset < p.Offset) && list.Any((PartInfo x) => x.Offset > p.Offset))
		{
			return "chỉ đổi được phân vùng logical ĐẦU hoặc CUỐI vùng mở rộng.";
		}
		if (Enumerable.Count(source, (PartInfo x) => !x.IsLogical) + ((list.Count > 0) ? 1 : 0) >= 4)
		{
			return "ổ MBR đã dùng hết 4 khe chính.";
		}
		return "";
	}

	public static string MbrPlace(DiskLayout d, long off, long size, PartInfo self, out bool logical, out long es, out long ee)
	{
		long shift;
		return MbrPlace(d, off, size, self, out logical, out es, out ee, out shift);
	}

	public static string MbrPlace(DiskLayout d, long off, long size, PartInfo self, out bool logical, out long es, out long ee, out long shift, int mbrKind = 0)
	{
		logical = false;
		es = d.ExtOffset;
		ee = d.ExtOffset + d.ExtSize;
		shift = 0L;
		if (d.Style != "MBR")
		{
			return "";
		}
		if (off + size > 2199023255552L)
		{
			return "MBR không quản lý được phần vượt 2 TB.";
		}
		List<PartInfo> real = d.Parts.Where((PartInfo x) => x.Kind != PartKind.Unallocated && x != self).ToList();
		int num = Enumerable.Count(real, (PartInfo x) => !x.IsLogical) + ((d.ExtSize > 0) ? 1 : 0);
		bool flag = d.InExtended(off, size);
		if (!flag && d.ExtSize > 0 && off < ee && es < off + size)
		{
			return "phân vùng chính không được chồng lên vùng mở rộng (logical).";
		}
		if (flag || (d.ExtSize > 0 && num >= 4) || (d.ExtSize == 0L && num == 3))
		{
			logical = true;
		}
		else if (num >= 4)
		{
			return "ổ MBR đã dùng hết 4 khe chính - không tạo thêm được.";
		}
		switch (mbrKind)
		{
		case 1:
			if (flag)
			{
				return "vùng trống nằm trong vùng mở rộng - chỉ tạo được phân vùng Logic";
			}
			if (num >= 4)
			{
				return "ổ MBR đã dùng hết 4 khe chính - chọn tạo dạng Logic";
			}
			logical = false;
			break;
		case 2:
			if (d.ExtSize == 0L && num >= 4)
			{
				return "ổ MBR đã dùng hết 4 khe chính - không tạo thêm được.";
			}
			logical = true;
			break;
		}
		if (!logical)
		{
			return "";
		}
		if (real.Any((PartInfo x) => x.Offset < off && x.End > off - Math.Max(512, d.SectorSize)))
		{
			if ((self != null && !self.Simulated) || size <= 2097152 || real.Any((PartInfo x) => x.Offset >= off && x.Offset < off + 1048576))
			{
				return "không còn chỗ cho EBR ngay trước phân vùng logical (cần 1 MB trống phía trước).";
			}
			off += 1048576L;
			size -= 1048576L;
			shift = 1048576L;
		}
		if (real.Any((PartInfo x) => x.IsLogical && x.Offset >= off + size && x.Offset < off + size + Math.Max(512, d.SectorSize)))
		{
			return "không còn chỗ cho EBR của phân vùng logical phía sau.";
		}
		if (d.ExtSize == 0L)
		{
			long num2 = 1048576L;
			long num3 = Math.Min(d.Size, 2199023255552L);
			foreach (PartInfo item in real)
			{
				if (item.End <= off)
				{
					num2 = Math.Max(num2, item.End);
				}
				if (item.Offset >= off + size)
				{
					num3 = Math.Min(num3, item.Offset);
				}
			}
			es = ((PartFmt.AlignUp(num2) < off) ? PartFmt.AlignUp(num2) : num2);
			ee = Math.Max(off + size, PartFmt.AlignDown(num3));
			if (es >= off)
			{
				return "không còn chỗ cho EBR trước phân vùng logical.";
			}
			return "";
		}
		long num4 = (flag ? es : Math.Min(es, off - 1048576));
		long num5 = (flag ? ee : Math.Max(ee, off + size));
		if (Blocks(num4, es) || Blocks(ee, num5))
		{
			return "vùng mở rộng không nới tới được vị trí này (vướng phân vùng chính) - chọn vùng trống liền kề vùng mở rộng.";
		}
		es = num4;
		ee = num5;
		return "";
		bool Blocks(long a, long b)
		{
			if (b > a)
			{
				return real.Any((PartInfo x) => !x.IsLogical && x.Offset < b && x.End > a);
			}
			return false;
		}
	}

	public static bool IsHiddenData(PartInfo p)
	{
		if (p != null && p.Kind == PartKind.OtherSystem && p.IsHidden && !p.IsBoot && !p.IsSystem)
		{
			if (!string.IsNullOrEmpty(p.GptType))
			{
				return string.Equals(p.GptType, "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static List<string> Validate(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops)
	{
		List<string> list = new List<string>();
		List<DiskLayout> list2 = real.Select((DiskLayout x) => x.Clone()).ToList();
		for (int num = 0; num < ops.Count; num++)
		{
			PartitionOperation op = ops[num];
			string text = "Thao tác " + (num + 1) + " (" + op.Description + "): ";
			DiskLayout diskLayout = list2.FirstOrDefault((DiskLayout x) => x.Number == op.DiskNumber);
			if (diskLayout == null)
			{
				list.Add(text + "không còn ổ " + op.DiskNumber + ".");
				continue;
			}
			if (op.IsDiskOp && diskLayout.Parts.Any((PartInfo p) => p.IsBoot || p.IsSystem || p.Kind == PartKind.Os))
			{
				list.Add(text + "không thao tác cấp ổ (xoá / khởi tạo / chuyển kiểu toàn ổ) trên ổ đang chứa Windows hoặc phân vùng khởi động.");
			}
			if (!op.IsDiskOp && op.Kind != OpKind.Create)
			{
				PartInfo partInfo = Find(diskLayout, op.PartitionNumber);
				if (partInfo == null)
				{
					list.Add(text + "phân vùng không còn tồn tại ở bước này (đã bị xóa / gộp bởi thao tác trước?).");
					continue;
				}
				if (partInfo.IsProtected && op.Kind != OpKind.ExtendPastRecovery && (op.Kind != OpKind.Move || !Movable(diskLayout, partInfo)) && (op.Kind != OpKind.Delete || partInfo.Kind != PartKind.Recovery || partInfo.IsBoot || partInfo.IsSystem) && (op.Kind != OpKind.Delete || !IsHiddenData(partInfo)) && ((op.Kind != OpKind.SetHidden && op.Kind != OpKind.SetActive) || partInfo.Kind != PartKind.OtherSystem) && (op.Kind != OpKind.ChangeType || (partInfo.Kind != PartKind.Recovery && partInfo.Kind != PartKind.OtherSystem) || partInfo.IsBoot || partInfo.IsSystem))
				{
					list.Add(text + "phân vùng hệ thống (EFI / MSR / Recovery) không được thao tác.");
				}
				if (op.Kind == OpKind.SetActive && diskLayout.Style != "MBR")
				{
					list.Add(text + "cờ Active chỉ có trên ổ MBR.");
				}
				if (op.Kind == OpKind.SetActive && op.Value == "1" && partInfo.IsLogical)
				{
					list.Add(text + "phân vùng Logic không đặt Active được (BIOS chỉ khởi động từ phân vùng Chính) - đổi thành phân vùng Chính trước.");
				}
				if (op.Kind == OpKind.Resize && op.NewSize > 0 && op.NewSize != partInfo.Size && !partInfo.Simulated && partInfo.FileSystem == "exFAT")
				{
					list.Add(text + "exFAT không đổi kích thước được (chỉ dời được).");
				}
				if (op.Kind == OpKind.Split && !partInfo.Simulated && partInfo.FileSystem == "exFAT")
				{
					list.Add(text + "exFAT không chia được (Windows không thu nhỏ được exFAT) - sao lưu dữ liệu rồi xóa / tạo lại, hoặc chuyển sang NTFS trước.");
				}
				if (op.Kind == OpKind.CopyPartition && !partInfo.Simulated && partInfo.FileSystem == "exFAT" && op.NewSize > op.OldSize)
				{
					list.Add(text + "bản sao exFAT không mở rộng được - giữ cỡ bằng phân vùng gốc.");
				}
				if (op.Kind == OpKind.Merge && !partInfo.Simulated && partInfo.FileSystem == "exFAT")
				{
					list.Add(text + "phân vùng đích exFAT không mở rộng được sau khi gộp - chọn đích NTFS / FAT32 (hoặc gộp theo chiều ngược lại).");
				}
				if (op.Kind == OpKind.SetHidden && op.Value == "1" && (partInfo.Kind == PartKind.Os || partInfo.IsBoot))
				{
					list.Add(text + "không ẩn ổ đang chạy Windows.");
				}
				if (op.Kind == OpKind.Resize && op.NewSize > partInfo.Size)
				{
					int num2 = diskLayout.Parts.IndexOf(partInfo);
					long num3 = ((num2 + 1 < diskLayout.Parts.Count && diskLayout.Parts[num2 + 1].Kind == PartKind.Unallocated) ? diskLayout.Parts[num2 + 1].Size : 0);
					if (op.NewSize - partInfo.Size > num3)
					{
						list.Add(text + "mở rộng thêm " + PartFmt.Size(op.NewSize - partInfo.Size) + " nhưng vùng trống liền sau chỉ " + PartFmt.Size(num3) + ".");
					}
				}
				if ((op.Kind == OpKind.Resize || op.Kind == OpKind.Split) && op.NewSize < 16777216)
				{
					list.Add(text + "kích thước quá nhỏ.");
				}
			}
			long es;
			long ee;
			if (op.Kind == OpKind.Move || op.Kind == OpKind.CopyPartition)
			{
				PartInfo partInfo2 = Find(diskLayout, op.PartitionNumber);
				DiskLayout diskLayout2 = ((op.Kind == OpKind.CopyPartition && op.DestDisk >= 0) ? list2.FirstOrDefault((DiskLayout x) => x.Number == op.DestDisk) : diskLayout);
				if (diskLayout2 == null)
				{
					list.Add(text + "không còn ổ đích " + op.DestDisk + ".");
					continue;
				}
				long a = op.CreateOffset;
				long b = op.CreateOffset + ((op.NewSize > 0 && (op.Kind == OpKind.CopyPartition || op.ShrinksLeft || op.LeftGrow)) ? op.NewSize : (partInfo2?.Size ?? op.OldSize));
				PartInfo self = ((op.Kind == OpKind.Move) ? partInfo2 : null);
				if (a % 1048576 != 0L)
				{
					list.Add(text + "vị trí mới không căn 1 MiB.");
				}
				if (diskLayout2.Parts.Any((PartInfo x) => x.Kind != PartKind.Unallocated && x != self && x.Offset < b && x.End > a))
				{
					list.Add(text + "vị trí mới chồng lên phân vùng khác.");
				}
				if (b > diskLayout2.Size - 1048576)
				{
					list.Add(text + "vị trí mới vượt cuối ổ.");
				}
				if (diskLayout2.Style == "MBR" && (op.Kind == OpKind.CopyPartition || (self != null && (self.IsLogical || diskLayout2.HasExtended))))
				{
					string text2 = MbrPlace(diskLayout2, a, b - a, self, out var logical, out es, out ee);
					if (text2.Length == 0 && self != null && self.IsLogical != logical)
					{
						text2 = (self.IsLogical ? "phân vùng logical chỉ dời được trong / sát vùng mở rộng." : "phân vùng chính không dời được vào vùng mở rộng.");
					}
					if (text2.Length > 0)
					{
						list.Add(text + text2);
					}
				}
			}
			if (op.Kind == OpKind.Split)
			{
				PartInfo sp = Find(diskLayout, op.PartitionNumber);
				if (sp != null)
				{
					long a2 = op.CreateOffset;
					long b2 = op.CreateOffset + op.CreateSize;
					if (op.CreateSize <= 0 || a2 < sp.Offset + op.NewSize)
					{
						list.Add(text + "phân vùng mới chồng lên phần giữ lại của phân vùng gốc.");
					}
					else if (diskLayout.Parts.Any((PartInfo x) => x.Kind != PartKind.Unallocated && x != sp && x.Offset < b2 && x.End > a2))
					{
						list.Add(text + "phân vùng mới chồng lên phân vùng khác.");
					}
					else if (b2 > diskLayout.Size - 1048576)
					{
						list.Add(text + "phân vùng mới vượt cuối ổ.");
					}
				}
			}
			if (op.Kind == OpKind.SetMbrKind)
			{
				PartInfo partInfo3 = Find(diskLayout, op.PartitionNumber);
				string text3 = ((partInfo3 == null) ? "không còn phân vùng này." : MbrKindWhy(diskLayout, partInfo3, op.Value == "L"));
				if (text3.Length > 0)
				{
					list.Add(text + text3);
				}
			}
			if ((op.Kind == OpKind.Split || op.Kind == OpKind.Create) && diskLayout.Style == "MBR" && op.CreateSize > 0)
			{
				DiskLayout diskLayout3 = diskLayout;
				if (op.Kind == OpKind.Split)
				{
					diskLayout3 = diskLayout.Clone();
					PartInfo partInfo4 = diskLayout3.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == op.PartitionNumber && x.Kind != PartKind.Unallocated);
					if (partInfo4 != null && op.NewSize > 0)
					{
						partInfo4.Size = op.NewSize;
					}
				}
				string text4 = MbrPlace(diskLayout3, op.CreateOffset, op.CreateSize, null, out var _, out ee, out es, out var _, op.MbrKind);
				if (text4.Length > 0)
				{
					list.Add(text + text4);
				}
			}
			if ((op.Kind == OpKind.Create || op.Kind == OpKind.Split) && op.CreateSize > 0 && (op.CreateOffset % 1048576 != 0L || op.CreateSize % 1048576 != 0L))
			{
				list.Add(text + "phân vùng mới không căn 1 MiB (vị trí / độ dài phải là bội của 2048 sector 512 B = 256 sector 4 KB).");
			}
			if (op.Kind == OpKind.Create && !diskLayout.Parts.Any((PartInfo g) => g.Kind == PartKind.Unallocated && op.CreateOffset >= g.Offset && op.CreateOffset + op.CreateSize <= g.End))
			{
				list.Add(text + "vùng tạo phân vùng không nằm trọn trong vùng trống.");
			}
			if (op.Kind == OpKind.ChangeLetter || ((op.Kind == OpKind.Create || op.Kind == OpKind.Split) && op.NewLetter != '\0'))
			{
				char L = op.NewLetter;
				if (L != '\0' && list2.SelectMany((DiskLayout x) => x.Parts).Any((PartInfo x) => x.Letter == L && (x.DiskNumber != op.DiskNumber || x.PartitionNumber != op.PartitionNumber)))
				{
					list.Add(text + "ký tự " + L + ": đã được dùng.");
				}
			}
			Apply(op, list2, num);
		}
		return list;
	}

	public static string CheckDestination(IEnumerable<(long Offset, long Size, int Number)> parts, long diskSize, long dest, long size, int selfNumber)
	{
		if (size <= 0)
		{
			return "Kích thước vùng ghi không hợp lệ.";
		}
		if (dest % 1048576 != 0L)
		{
			return "Vị trí đích không căn 1 MiB.";
		}
		if (dest < 1048576)
		{
			return "Vùng đích chạm vùng MBR / GPT chính (1 MiB đầu ổ).";
		}
		if (dest + size > diskSize - 1048576)
		{
			return "Vùng đích vượt giới hạn ổ hoặc chạm GPT dự phòng (1 MiB cuối ổ).";
		}
		foreach (var part in parts)
		{
			if (part.Number != selfNumber && part.Offset < dest + size && part.Offset + part.Size > dest)
			{
				return "Vùng đích chồng lên phân vùng " + part.Number + " (" + part.Offset / 1048576 + " - " + (part.Offset + part.Size) / 1048576 + " MB).";
			}
		}
		return "";
	}

	public static bool Movable(DiskLayout d, PartInfo p)
	{
		if (p.PartitionNumber > 0)
		{
			if (p.Kind != PartKind.Data || p.IsBoot || p.IsSystem)
			{
				if (p.Kind == PartKind.Recovery)
				{
					return d.Style == "GPT";
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private static PartitionOperation MoveOp(DiskLayout d, PartInfo p, long shift, long sizeOverride = 0L)
	{
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Move;
		partitionOperation.DiskNumber = d.Number;
		partitionOperation.PartitionNumber = p.PartitionNumber;
		partitionOperation.SourceOffset = p.Offset;
		partitionOperation.OldSize = ((sizeOverride > 0) ? sizeOverride : p.Size);
		partitionOperation.CreateOffset = p.Offset + shift;
		partitionOperation.OldLetter = p.Letter;
		partitionOperation.Label = ((p.Letter == '\0') ? p.VolumePath : "");
		partitionOperation.FileSystem = ((p.Kind == PartKind.Recovery) ? "RECOVERY" : "");
		partitionOperation.Description = "Dời " + p.Title + " sang phải " + PartFmt.Size(shift) + " (giữ nguyên dữ liệu)";
		ClassifyMove(partitionOperation, p);
		return partitionOperation;
	}

	public static bool IsBlankFs(PartInfo p)
	{
		if (p != null && p.Kind == PartKind.Data && p.PartitionNumber > 0 && !p.IsBoot && !p.IsSystem && IsWindowsDataType(p.GptType, p.MbrType))
		{
			if (!string.IsNullOrEmpty(p.FileSystem))
			{
				return p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static bool IsWindowsMbrType(int t)
	{
		if (t != 1 && t != 4 && t != 6 && t != 7 && t != 11 && t != 12)
		{
			return t == 14;
		}
		return true;
	}

	public static bool IsWindowsDataType(string gptType, int mbrType)
	{
		string text = (gptType ?? "").Trim();
		if (text.Length > 0)
		{
			return string.Equals(text.Trim(new char[2] { '{', '}' }), "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}".Trim(new char[2] { '{', '}' }), StringComparison.OrdinalIgnoreCase);
		}
		return IsWindowsMbrType(mbrType);
	}

	public static void ClassifyMove(PartitionOperation op, PartInfo p)
	{
		long num = ((op.OldSize > 0) ? op.OldSize : p.Size);
		op.MetadataOnly = IsBlankFs(p);
		op.FastPath = !op.MetadataOnly && p.FileSystem == "NTFS" && p.UsedBytes >= 0;
		ref long estimatedCopyBytes = ref op.EstimatedCopyBytes;
		long num2;
		if (op.MetadataOnly)
		{
			num2 = 0L;
		}
		else
		{
			num2 = (op.FastPath ? Math.Min(num, p.UsedBytes + 67108864) : num);
		}
		estimatedCopyBytes = num2;
		if (op.MetadataOnly)
		{
			op.Description = op.Description.Replace("(giữ nguyên dữ liệu)", "(chỉ sửa bảng phân vùng - không có hệ thống tệp)");
		}
		else if (op.FastPath)
		{
			op.Description = op.Description.Replace("(giữ nguyên dữ liệu)", "(chỉ chép phần dữ liệu đang dùng)");
		}
	}

	public static bool CanLeftShrinkNtfs(DiskLayout d, PartInfo p)
	{
		if (PartitionFeatures.Experimental && p.FileSystem == "NTFS" && p.Kind == PartKind.Data && p.Letter != '\0' && Movable(d, p))
		{
			return p.UsedBytes >= 0;
		}
		return false;
	}

	private static PartitionOperation LeftShrinkNtfsOp(DiskLayout d, PartInfo p, long shift)
	{
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Move;
		partitionOperation.DiskNumber = d.Number;
		partitionOperation.PartitionNumber = p.PartitionNumber;
		partitionOperation.SourceOffset = p.Offset;
		partitionOperation.OldSize = p.Size;
		partitionOperation.NewSize = p.Size - shift;
		partitionOperation.CreateOffset = p.Offset + shift;
		partitionOperation.OldLetter = p.Letter;
		partitionOperation.NtfsLeftShrink = true;
		partitionOperation.FastPath = true;
		partitionOperation.EstimatedCopyBytes = Math.Min(Math.Max(0L, p.UsedBytes), shift) + 67108864;
		partitionOperation.Description = "Thu nhỏ " + p.Title + " từ trái " + PartFmt.Size(shift) + " (THỬ NGHIỆM: chỉ chuyển dữ liệu ở phần cắt + viết lại bảng MFT, không dời cả ổ)";
		return partitionOperation;
	}

	public static List<PartitionOperation> ExpandLeftShrink(PartitionOperation op)
	{
		long b = op.CreateOffset - op.SourceOffset;
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Resize;
		partitionOperation.DiskNumber = op.DiskNumber;
		partitionOperation.DiskUniqueId = op.DiskUniqueId;
		partitionOperation.PartitionNumber = op.PartitionNumber;
		partitionOperation.OldSize = op.OldSize;
		partitionOperation.NewSize = op.NewSize;
		partitionOperation.SourceOffset = op.SourceOffset;
		partitionOperation.OldLetter = op.OldLetter;
		partitionOperation.Consolidate = true;
		partitionOperation.AllowDeleteShadows = false;
		partitionOperation.Description = "Thu nhỏ phân vùng " + op.PartitionNumber + " (từ phải): " + PartFmt.Size(op.OldSize) + " → " + PartFmt.Size(op.NewSize);
		PartitionOperation item = partitionOperation;
		partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Move;
		partitionOperation.DiskNumber = op.DiskNumber;
		partitionOperation.DiskUniqueId = op.DiskUniqueId;
		partitionOperation.PartitionNumber = op.PartitionNumber;
		partitionOperation.SourceOffset = op.SourceOffset;
		partitionOperation.OldSize = op.NewSize;
		partitionOperation.CreateOffset = op.CreateOffset;
		partitionOperation.OldLetter = op.OldLetter;
		partitionOperation.Label = op.Label;
		partitionOperation.FastPath = op.FastPath;
		partitionOperation.EstimatedCopyBytes = op.EstimatedCopyBytes;
		partitionOperation.Description = "Dời phân vùng " + op.PartitionNumber + " sang phải " + PartFmt.Size(b) + " (giữ nguyên dữ liệu)";
		PartitionOperation item2 = partitionOperation;
		return new List<PartitionOperation> { item, item2 };
	}

	public static long EstimatedCopyBytes(IEnumerable<PartitionOperation> ops)
	{
		long num = 0L;
		foreach (PartitionOperation op in ops)
		{
			if (op.Kind == OpKind.Move || op.Kind == OpKind.CopyPartition)
			{
				if (op.EstimatedCopyBytes < 0)
				{
					return -1L;
				}
				num += op.EstimatedCopyBytes;
			}
		}
		return num;
	}

	private static PartitionOperation ShrinkLeftMetadataOp(DiskLayout d, PartInfo p, long shift)
	{
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Move;
		partitionOperation.DiskNumber = d.Number;
		partitionOperation.PartitionNumber = p.PartitionNumber;
		partitionOperation.SourceOffset = p.Offset;
		partitionOperation.OldSize = p.Size;
		partitionOperation.NewSize = p.Size - shift;
		partitionOperation.CreateOffset = p.Offset + shift;
		partitionOperation.OldLetter = p.Letter;
		partitionOperation.Label = ((p.Letter == '\0') ? p.VolumePath : "");
		partitionOperation.MetadataOnly = true;
		partitionOperation.EstimatedCopyBytes = 0L;
		partitionOperation.Description = "Thu nhỏ " + p.Title + " từ trái " + PartFmt.Size(shift) + " (chỉ sửa bảng phân vùng - không có hệ thống tệp)";
		return partitionOperation;
	}

	public static List<PartitionOperation> CompileResizeMove(DiskLayout d, PartInfo p, long newOffset, long newSize, long winMin)
	{
		List<PartitionOperation> list = new List<PartitionOperation>();
		newOffset = PartFmt.AlignDown(newOffset);
		if (newOffset == p.Offset)
		{
			if (newSize != p.Size)
			{
				list.Add(Resize(p.Size, newSize, p.Offset));
			}
			return list;
		}
		if (!Movable(d, p))
		{
			throw new InvalidOperationException(p.Title + " không dời được khi Windows đang chạy (ổ Windows / khởi động / hệ thống) - cần môi trường WinPE.");
		}
		long num = newOffset - p.Offset;
		if (IsBlankFs(p) && num > 0 && newOffset + newSize == p.End)
		{
			list.Add(ShrinkLeftMetadataOp(d, p, num));
			return list;
		}
		if (CanLeftShrinkNtfs(d, p) && num > 0 && newOffset + newSize == p.End)
		{
			list.Add(LeftShrinkNtfsOp(d, p, num));
			return list;
		}
		if (newSize < p.Size)
		{
			list.Add(Resize(p.Size, newSize, p.Offset));
			list.Add(MoveOp(d, p, num, newSize));
		}
		else
		{
			list.Add(MoveOp(d, p, num, 0L));
			if (newSize > p.Size)
			{
				list.Add(Resize(p.Size, newSize, newOffset));
			}
		}
		foreach (PartitionOperation item in list.Where((PartitionOperation o) => o.Kind == OpKind.Move))
		{
			item.Description = "Dời " + p.Title + ((num > 0) ? " sang phải " : " sang trái ") + PartFmt.Size(Math.Abs(num)) + " (giữ nguyên dữ liệu)";
			ClassifyMove(item, p);
		}
		return list;
		PartitionOperation Resize(long from, long to, long at)
		{
			return new PartitionOperation
			{
				Kind = OpKind.Resize,
				DiskNumber = d.Number,
				PartitionNumber = p.PartitionNumber,
				OldSize = from,
				NewSize = to,
				SourceOffset = at,
				OldLetter = p.Letter,
				Consolidate = (to < from),
				AllowDeleteShadows = false,
				Description = ((to < from) ? "Thu nhỏ " : "Mở rộng ") + p.Title + ": " + PartFmt.Size(from) + " → " + PartFmt.Size(to)
			};
		}
	}

	public static ExtendPlan PlanExtend(DiskLayout d, PartInfo target, long extra)
	{
		return PlanExtend(d, target, extra, 0);
	}

	public static string MoveStepText(PartitionOperation o)
	{
		if (!o.MetadataOnly)
		{
			if (!o.FastPath)
			{
				return "chép khối có nhật ký, đọc lại xác minh";
			}
			return "chỉ chép ≈ " + PartFmt.Size(o.EstimatedCopyBytes) + " cluster đang dùng theo $Bitmap, đọc lại xác minh";
		}
		return "chỉ sửa bảng phân vùng, không chép dữ liệu";
	}

	private static ExtendPlan PlanFromGap(DiskLayout d, PartInfo target, long extra, long gapOffset)
	{
		ExtendPlan extendPlan = new ExtendPlan();
		int num = d.Parts.FindIndex((PartInfo x) => x.Offset == target.Offset);
		int num2 = d.Parts.FindIndex((PartInfo x) => x.Kind == PartKind.Unallocated && x.Offset == gapOffset);
		if (num < 0 || num2 <= num)
		{
			extendPlan.Reason = "Vùng trống nguồn không nằm phía sau " + target.Title + ".";
			return extendPlan;
		}
		PartInfo partInfo = d.Parts[num2];
		if (partInfo.Size + 1048576 < extra)
		{
			extendPlan.Reason = "Vùng trống chỉ có " + PartFmt.Size(partInfo.Size) + ".";
			return extendPlan;
		}
		List<PartInfo> list = (from x in d.Parts.Skip(num + 1).Take(num2 - num - 1)
			where x.Kind != PartKind.Unallocated
			select x).ToList();
		PartInfo partInfo2 = list.FirstOrDefault((PartInfo x) => !Movable(d, x));
		if (partInfo2 != null)
		{
			extendPlan.Reason = partInfo2.Title + " nằm giữa và không dời được khi Windows đang chạy.";
			return extendPlan;
		}
		long num3 = target.Size + extra;
		extendPlan.Feasible = true;
		for (int num4 = list.Count - 1; num4 >= 0; num4--)
		{
			extendPlan.Ops.Add(MoveOp(d, list[num4], extra, 0L));
			extendPlan.Steps.Add("Dời " + list[num4].Title + " sang phải " + PartFmt.Size(extra) + ".");
		}
		extendPlan.Ops.Add(new PartitionOperation
		{
			Kind = OpKind.Resize,
			DiskNumber = d.Number,
			PartitionNumber = target.PartitionNumber,
			OldSize = target.Size,
			NewSize = num3,
			OldLetter = target.Letter,
			Description = "Mở rộng " + target.Title + ": " + PartFmt.Size(target.Size) + " → " + PartFmt.Size(num3)
		});
		extendPlan.Steps.Add("Mở rộng " + target.Title + " thêm " + PartFmt.Size(extra) + ".");
		extendPlan.Summary = "Lấy " + PartFmt.Size(extra) + " từ vùng chưa phân vùng" + ((list.Count > 0) ? (" (dời " + list.Count + " phân vùng ở giữa).") : ".");
		return extendPlan;
	}

	public static (long Max, string Source) MaxExtend(DiskLayout d, PartInfo target)
	{
		int num = d.Parts.FindIndex((PartInfo x) => x.Offset == target.Offset);
		if (num < 0)
		{
			return (Max: 0L, Source: "");
		}
		List<(long, string)> list = new List<(long, string)>();
		PartInfo partInfo = ((num + 1 < d.Parts.Count) ? d.Parts[num + 1] : null);
		if (partInfo != null && partInfo.Kind == PartKind.Unallocated)
		{
			list.Add((PartFmt.AlignDown(partInfo.Size), "vùng trống liền sau"));
		}
		for (int num2 = num + 1; num2 < d.Parts.Count; num2++)
		{
			PartInfo partInfo2 = d.Parts[num2];
			if (partInfo2.Kind == PartKind.Unallocated && num2 > num + 1)
			{
				list.Add((PartFmt.AlignDown(partInfo2.Size), "vùng trống phía sau (dời phân vùng ở giữa)"));
			}
			if (IsBlankFs(partInfo2) && partInfo2.Size > 67108864)
			{
				list.Add((PartFmt.AlignDown(partInfo2.Size - 67108864), partInfo2.Title));
			}
			if (partInfo2.Kind == PartKind.Data && (partInfo2.FileSystem == "NTFS" || partInfo2.FileSystem == "FAT32") && partInfo2.UsedBytes >= 0 && partInfo2.PartitionNumber > 0)
			{
				list.Add((PartFmt.AlignDown(partInfo2.Size - Math.Max(1073741824L, PartFmt.AlignUp((long)((double)partInfo2.UsedBytes / 0.9)))), partInfo2.Title));
			}
		}
		long num3 = 0L;
		string item = "";
		foreach (var (num4, text) in list.OrderByDescending(((long, string) x) => x.Item1))
		{
			if (num4 > num3 && num4 >= 1048576 && PlanExtend(d, target, num4).Feasible)
			{
				num3 = num4;
				item = text;
				break;
			}
		}
		return (Max: num3, Source: item);
	}

	public static List<PartitionOperation> Optimize(IList<PartitionOperation> ops)
	{
		List<PartitionOperation> list = ops.Select((PartitionOperation o) => o).ToList();
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int num = 0; num + 1 < list.Count; num++)
			{
				PartitionOperation a = list[num];
				PartitionOperation b = list[num + 1];
				if (a.DiskNumber != b.DiskNumber || a.PartitionNumber != b.PartitionNumber || a.PartitionNumber <= 0 || a.Kind != b.Kind)
				{
					continue;
				}
				PartitionOperation partitionOperation = null;
				bool flag2 = false;
				switch (a.Kind)
				{
				case OpKind.Resize:
					if (b.NewSize == a.OldSize)
					{
						flag2 = true;
						break;
					}
					partitionOperation = Clone(a, (PartitionOperation x) =>
					{
						x.NewSize = b.NewSize;
						x.Consolidate = a.Consolidate || b.Consolidate;
						x.AllowDeleteShadows = a.AllowDeleteShadows || b.AllowDeleteShadows;
						x.Description = ((b.NewSize < a.OldSize) ? "Thu nhỏ " : "Mở rộng ") + "phân vùng " + a.PartitionNumber + ": " + PartFmt.Size(a.OldSize) + " → " + PartFmt.Size(b.NewSize) + " (đã gộp)";
					});
					break;
				case OpKind.Move:
					if (a.MetadataOnly || b.MetadataOnly || a.NtfsLeftShrink || b.NtfsLeftShrink)
					{
						break;
					}
					if (b.CreateOffset == a.SourceOffset)
					{
						flag2 = true;
						break;
					}
					partitionOperation = Clone(a, (PartitionOperation x) =>
					{
						x.CreateOffset = b.CreateOffset;
						x.Description = "Dời phân vùng " + a.PartitionNumber + " " + PartFmt.Size(Math.Abs(b.CreateOffset - a.SourceOffset)) + ((b.CreateOffset > a.SourceOffset) ? " sang phải" : " sang trái") + " (đã gộp 2 lần dời)";
					});
					break;
				case OpKind.Format:
				case OpKind.Label:
					partitionOperation = b;
					break;
				case OpKind.ChangeLetter:
					partitionOperation = Clone(b, (PartitionOperation x) =>
					{
						x.OldLetter = a.OldLetter;
					});
					break;
				}
				if (flag2)
				{
					list.RemoveRange(num, 2);
					flag = true;
					break;
				}
				if (partitionOperation != null)
				{
					list[num] = partitionOperation;
					list.RemoveAt(num + 1);
					flag = true;
					break;
				}
			}
		}
		return list;
	}

	public static List<PartitionOperation> OptimizeSmart(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops, List<string> notes)
	{
		List<PartitionOperation> list = ops.ToList();
		List<PartitionOperation> list2 = Optimize(list);
		if (list2.Count < list.Count && Ok(list2))
		{
			notes?.Add("Gộp " + (list.Count - list2.Count) + " thao tác lặp lại trên cùng phân vùng");
			list = list2;
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int i = 0; i < list.Count; i++)
			{
				if (flag)
				{
					break;
				}
				PartitionOperation partitionOperation = list[i];
				if (partitionOperation.Kind != OpKind.Delete)
				{
					continue;
				}
				for (int num = i - 1; num >= 0; num--)
				{
					PartitionOperation partitionOperation2 = list[num];
					if (partitionOperation2.DiskNumber == partitionOperation.DiskNumber)
					{
						if (partitionOperation2.IsDiskOp)
						{
							break;
						}
						bool flag2 = partitionOperation.PartitionNumber > 0 && partitionOperation2.PartitionNumber == partitionOperation.PartitionNumber;
						if (partitionOperation.PartitionNumber <= -1000 && OpIndexOfNumber(partitionOperation.PartitionNumber) == num && partitionOperation2.Kind == OpKind.Create)
						{
							List<PartitionOperation> list3 = list.ToList();
							RemoveAndShift(list3, i);
							RemoveAndShift(list3, num);
							if (Ok(list3))
							{
								notes?.Add("Bỏ cặp \"Tạo rồi Xóa\" phân vùng " + PartFmt.Size(partitionOperation2.CreateSize) + " (không cần ghi đĩa)");
								list = list3;
								flag = true;
							}
							break;
						}
						if (flag2)
						{
							if (partitionOperation2.Kind == OpKind.Label || partitionOperation2.Kind == OpKind.ChangeLetter || partitionOperation2.Kind == OpKind.Format || partitionOperation2.Kind == OpKind.ChangeSerial || partitionOperation2.Kind == OpKind.ChangeType)
							{
								List<PartitionOperation> list4 = list.ToList();
								RemoveAndShift(list4, num);
								if (Ok(list4))
								{
									notes?.Add("Bỏ \"" + partitionOperation2.Description + "\" vì phân vùng đó bị Xóa ngay sau");
									list = list4;
									flag = true;
								}
							}
							break;
						}
					}
				}
			}
		}
		bool flag3 = true;
		while (flag3)
		{
			flag3 = false;
			for (int j = 0; j < list.Count; j++)
			{
				if (flag3)
				{
					break;
				}
				PartitionOperation partitionOperation3 = list[j];
				if (!IsShrinkStep(partitionOperation3))
				{
					continue;
				}
				for (int num2 = j - 1; num2 >= 0; num2--)
				{
					PartitionOperation partitionOperation4 = list[num2];
					if (partitionOperation4.DiskNumber == partitionOperation3.DiskNumber)
					{
						if (partitionOperation4.IsDiskOp)
						{
							break;
						}
						if (IsShrinkStep(partitionOperation4) && partitionOperation4.PartitionNumber == partitionOperation3.PartitionNumber)
						{
							if (partitionOperation3.NewSize < partitionOperation4.NewSize)
							{
								List<PartitionOperation> list5 = CoalesceShrink(list, num2, j);
								if (list5 != null && Ok(list5))
								{
									notes?.Add("Gộp 2 lần thu nhỏ phân vùng " + ((partitionOperation4.OldLetter != '\0') ? (partitionOperation4.OldLetter + ":") : ("#" + partitionOperation4.PartitionNumber)) + " thành 1 lần (" + PartFmt.Size(partitionOperation4.OldSize) + " → " + PartFmt.Size(partitionOperation3.NewSize) + ") - bớt 1 lần hỏi giới hạn / dồn dữ liệu của Windows");
									list = list5;
									flag3 = true;
								}
							}
							break;
						}
						if (Touches(partitionOperation4, partitionOperation3.PartitionNumber))
						{
							break;
						}
					}
				}
			}
		}
		bool flag4 = true;
		while (flag4)
		{
			flag4 = false;
			for (int k = 0; k < list.Count; k++)
			{
				if (flag4)
				{
					break;
				}
				PartitionOperation a = list[k];
				if (!IsPlainMoveOrResize(a))
				{
					continue;
				}
				int l;
				for (l = k; l + 1 < list.Count && IsPlainMoveOrResize(list[l + 1]) && list[l + 1].DiskNumber == a.DiskNumber && list[l + 1].PartitionNumber == a.PartitionNumber; l++)
				{
				}
				int moves = 0;
				for (int m = k; m <= l; m++)
				{
					if (list[m].Kind == OpKind.Move)
					{
						moves++;
					}
				}
				if (l - k + 1 < 3 || moves < 2)
				{
					continue;
				}
				PartitionOperation firstMove = list.Skip(k).Take(l - k + 1).First((PartitionOperation o) => o.Kind == OpKind.Move);
				PartitionOperation partitionOperation5 = list.Skip(k).Take(l - k + 1).Last((PartitionOperation o) => o.Kind == OpKind.Move);
				List<PartitionOperation> resizes = (from o in list.Skip(k).Take(l - k + 1)
					where o.Kind == OpKind.Resize
					select o).ToList();
				long origOff = firstMove.SourceOffset;
				long finalOff = partitionOperation5.CreateOffset;
				long num3 = ((list[k].Kind == OpKind.Resize) ? list[k].OldSize : firstMove.OldSize);
				long finalSize = ((resizes.Count > 0) ? resizes.Last().NewSize : num3);
				PartitionOperation partitionOperation6 = ((finalOff == origOff) ? null : Clone(firstMove, (PartitionOperation x) =>
				{
					x.CreateOffset = finalOff;
					x.SourceOffset = origOff;
					x.Description = "Dời phân vùng " + a.PartitionNumber + ((a.OldLetter != '\0') ? (" (" + a.OldLetter + ":)") : "") + " " + PartFmt.Size(Math.Abs(finalOff - origOff)) + ((finalOff > origOff) ? " sang phải" : " sang trái") + " (gộp " + moves + " lần dời)";
				}));
				List<List<PartitionOperation>> list6 = new List<List<PartitionOperation>>();
				List<PartitionOperation> list7 = new List<PartitionOperation>
				{
					Rz(origOff, num3),
					partitionOperation6
				}.Where((PartitionOperation x) => x != null).ToList();
				if (partitionOperation6 != null && list7.Count == 2)
				{
					PartitionOperation value = Clone(partitionOperation6, (PartitionOperation x) =>
					{
						x.OldSize = finalSize;
					});
					list7[1] = value;
				}
				List<PartitionOperation> item = new List<PartitionOperation>
				{
					partitionOperation6,
					Rz(finalOff, num3)
				}.Where((PartitionOperation x) => x != null).ToList();
				if (finalSize < num3)
				{
					list6.Add(list7);
					list6.Add(item);
				}
				else
				{
					list6.Add(item);
					list6.Add(list7);
				}
				foreach (List<PartitionOperation> item2 in list6)
				{
					if (item2.Count < l - k + 1)
					{
						List<PartitionOperation> list8 = list.Take(k).Concat(item2).Concat(list.Skip(l + 1))
							.ToList();
						if (Ok(list8))
						{
							notes?.Add("Gộp " + (l - k + 1) + " bước dời / đổi kích thước phân vùng " + a.PartitionNumber + " thành " + item2.Count + " bước (bớt " + (moves - ((partitionOperation6 != null) ? 1 : 0)) + " lần chép dữ liệu)");
							list = list8;
							flag4 = true;
							break;
						}
					}
				}
				PartitionOperation Rz(long at, long from)
				{
					if (finalSize != from)
					{
						return Clone((resizes.Count > 0) ? resizes.Last() : firstMove, (PartitionOperation x) =>
						{
							x.Kind = OpKind.Resize;
							x.SourceOffset = at;
							x.OldSize = from;
							x.NewSize = finalSize;
							x.CreateOffset = 0L;
							x.Consolidate = true;
							x.AllowDeleteShadows = resizes.Any((PartitionOperation r) => r.AllowDeleteShadows);
							x.Description = ((finalSize < from) ? "Thu nhỏ " : "Mở rộng ") + "phân vùng " + a.PartitionNumber + ": " + PartFmt.Size(from) + " → " + PartFmt.Size(finalSize) + " (đã gộp)";
						});
					}
					return null;
				}
			}
		}
		bool flag5 = true;
		while (flag5)
		{
			flag5 = false;
			for (int num4 = 0; num4 < list.Count; num4++)
			{
				if (flag5)
				{
					break;
				}
				PartitionOperation partitionOperation7 = list[num4];
				if (partitionOperation7.Kind != OpKind.Move || !IsPlainMoveOrResize(partitionOperation7))
				{
					continue;
				}
				int num5 = -1;
				for (int num6 = num4 + 1; num6 < list.Count; num6++)
				{
					if (list[num6].DiskNumber == partitionOperation7.DiskNumber)
					{
						if (list[num6].IsDiskOp)
						{
							break;
						}
						if (list[num6].Kind == OpKind.Move && list[num6].PartitionNumber == partitionOperation7.PartitionNumber && IsPlainMoveOrResize(list[num6]))
						{
							num5 = num6;
							break;
						}
						if (Touches(list[num6], partitionOperation7.PartitionNumber))
						{
							break;
						}
					}
				}
				if (num5 < 0 || num5 == num4 + 1)
				{
					continue;
				}
				List<PartitionOperation> list9 = list.ToList();
				int num7 = num4;
				int num8 = num5;
				while (num8 > num7 + 1)
				{
					int num9 = num7 + 1;
					PartitionOperation partitionOperation8 = list9[num9];
					if (partitionOperation8.Kind == OpKind.Delete || (partitionOperation8.Kind == OpKind.Resize && partitionOperation8.NewSize > 0 && partitionOperation8.NewSize < partitionOperation8.OldSize))
					{
						list9 = MoveOpTo(list9, num9, num7);
						num7++;
					}
					else
					{
						list9 = MoveOpTo(list9, num9, num8);
						num8--;
					}
				}
				if (num8 == num7 + 1)
				{
					PartitionOperation m2 = list9[num7];
					PartitionOperation m3 = list9[num8];
					PartitionOperation value2 = Clone(m2, (PartitionOperation x) =>
					{
						x.CreateOffset = m3.CreateOffset;
						x.Description = "Dời phân vùng " + ((m2.OldLetter != '\0') ? (m2.OldLetter + ":") : ("#" + m2.PartitionNumber)) + " " + PartFmt.Size(Math.Abs(m3.CreateOffset - m2.SourceOffset)) + ((m3.CreateOffset > m2.SourceOffset) ? " sang phải" : " sang trái") + " (gộp 2 lần dời)";
						x.EstimatedCopyBytes = Math.Max(m2.EstimatedCopyBytes, m3.EstimatedCopyBytes);
					});
					list9[num7] = value2;
					RemoveAndShift(list9, num8);
					if (Ok(list9))
					{
						notes?.Add("Gộp 2 lần dời phân vùng " + ((m2.OldLetter != '\0') ? (m2.OldLetter + ":") : ("#" + m2.PartitionNumber)) + " thành 1 lần (bớt 1 lần chép toàn bộ dữ liệu)");
						list = list9;
						flag5 = true;
					}
				}
			}
		}
		for (int num10 = 0; num10 + 1 < list.Count; num10++)
		{
			PartitionOperation mv = list[num10];
			PartitionOperation rz = list[num10 + 1];
			if (mv.Kind == OpKind.Move && !mv.LeftGrow && !mv.ShrinksLeft && mv.PartitionNumber > 0 && mv.CreateOffset < mv.SourceOffset && rz.Kind == OpKind.Resize && rz.DiskNumber == mv.DiskNumber && rz.PartitionNumber == mv.PartitionNumber && rz.NewSize > 0)
			{
				PartitionOperation value3 = Clone(mv, (PartitionOperation x) =>
				{
					x.LeftGrow = true;
					x.NewSize = rz.NewSize;
					x.AllowDeleteShadows = rz.AllowDeleteShadows;
					x.Description = "Dời " + ((mv.OldLetter != '\0') ? (mv.OldLetter + ":") : ("phân vùng " + mv.PartitionNumber)) + " sang trái " + PartFmt.Size(mv.SourceOffset - mv.CreateOffset) + " + đổi cỡ " + PartFmt.Size(mv.OldSize) + " → " + PartFmt.Size(rz.NewSize);
				});
				List<PartitionOperation> list10 = list.ToList();
				list10[num10] = value3;
				RemoveAndShift(list10, num10 + 1);
				if (Ok(list10))
				{
					notes?.Add("Gộp \"dời trái\" + \"đổi cỡ\" phân vùng " + ((mv.OldLetter != '\0') ? (mv.OldLetter + ":") : ("#" + mv.PartitionNumber)) + " thành 1 bước (dời trái thông minh: chỉ chép phần dữ liệu ở đuôi bị cắt)");
					list = list10;
				}
			}
		}
		return list;
		bool Ok(List<PartitionOperation> cand)
		{
			if (SameResult(real, ops, cand))
			{
				return Validate(real, cand).Count == 0;
			}
			return false;
		}
	}

	public static List<PartitionOperation> RepairOrder(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops, List<string> notes)
	{
		List<PartitionOperation> list = ops.ToList();
		List<string> list2 = Validate(real, list);
		int count = list2.Count;
		if (count == 0)
		{
			return list;
		}
		for (int i = 0; i < list.Count * list.Count; i++)
		{
			if (list2.Count <= 0)
			{
				break;
			}
			Match match = Regex.Match(list2[0], "^Thao tác (\\d+) ");
			if (!match.Success)
			{
				break;
			}
			int num = int.Parse(match.Groups[1].Value) - 1;
			if (num < 0 || num >= list.Count)
			{
				break;
			}
			bool flag = false;
			foreach (int item in Enumerable.Range(num + 1, Math.Max(0, list.Count - num - 1)).Concat(Enumerable.Range(0, num).Reverse()))
			{
				List<PartitionOperation> list3 = MoveOpTo(list, num, item);
				List<string> list4 = Validate(real, list3);
				if (list4.Count < list2.Count)
				{
					list = list3;
					list2 = list4;
					flag = true;
					break;
				}
			}
			for (int j = num + 1; j < list.Count; j++)
			{
				if (flag)
				{
					break;
				}
				List<PartitionOperation> list5 = MoveOpTo(list, j, num);
				List<string> list6 = Validate(real, list5);
				if (list6.Count < list2.Count)
				{
					list = list5;
					list2 = list6;
					flag = true;
				}
			}
			if (!flag)
			{
				break;
			}
		}
		if (list2.Count >= count)
		{
			return ops.ToList();
		}
		notes?.Add("Tự sắp xếp lại thứ tự hàng đợi để mọi bước chạy được (" + count + " → " + list2.Count + " lỗi)");
		return list;
	}

	private static List<PartitionOperation> MoveOpTo(List<PartitionOperation> list, int f, int t)
	{
		int self = CreatedNumber(f);
		List<PartitionOperation> list2 = list.Select((PartitionOperation o2) => Map(o2, self, -999)).ToList();
		PartitionOperation o = list2[f];
		list2.RemoveAt(f);
		for (int num = 0; num < list2.Count; num++)
		{
			list2[num] = Renumber(list2[num], f, -1);
		}
		o = Renumber(o, f, -1);
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			list2[num2] = Renumber(list2[num2], t, 1);
		}
		o = Renumber(o, t, 1);
		list2.Insert(t, o);
		return list2.Select((PartitionOperation o2) => Map(o2, -999, CreatedNumber(t))).ToList();
		static PartitionOperation Map(PartitionOperation partitionOperation, int from, int to)
		{
			if (partitionOperation.PartitionNumber != from && partitionOperation.AuxPartition != from)
			{
				return partitionOperation;
			}
			return Clone(partitionOperation, (PartitionOperation c) =>
			{
				if (c.PartitionNumber == from)
				{
					c.PartitionNumber = to;
				}
				if (c.AuxPartition == from)
				{
					c.AuxPartition = to;
				}
				c.Id = partitionOperation.Id;
			});
		}
	}

	public static void AlignNew(PartitionOperation op)
	{
		if (op == null)
		{
			return;
		}
		switch (op.Kind)
		{
		case OpKind.Split:
		case OpKind.Create:
			if (op.CreateSize > 0)
			{
				long num = op.CreateOffset + op.CreateSize;
				op.CreateOffset = PartFmt.AlignUp(op.CreateOffset);
				op.CreateSize = PartFmt.AlignDown(Math.Max(0L, num - op.CreateOffset));
			}
			if (op.Kind == OpKind.Split && op.NewSize > 0)
			{
				op.NewSize = PartFmt.AlignDown(op.NewSize);
			}
			break;
		case OpKind.Resize:
			if (op.NewSize > 0)
			{
				op.NewSize = PartFmt.AlignDown(op.NewSize);
			}
			break;
		case OpKind.Move:
		case OpKind.CopyPartition:
			if (op.CreateOffset > 0)
			{
				op.CreateOffset = PartFmt.AlignUp(op.CreateOffset);
			}
			if (op.NewSize > 0)
			{
				op.NewSize = PartFmt.AlignDown(op.NewSize);
			}
			break;
		}
	}

	public static bool BootCapable(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops, int index)
	{
		PartitionOperation o = ops[index];
		if (o.PartitionNumber <= 0)
		{
			return false;
		}
		if (o.Kind == OpKind.Move)
		{
			if (!o.MetadataOnly && !o.ShrinksLeft)
			{
				return !o.NtfsLeftShrink;
			}
			return false;
		}
		if (o.Kind != OpKind.Resize || o.NewSize <= 0 || o.NewSize >= o.OldSize)
		{
			return false;
		}
		PartInfo partInfo = Simulate(real, ops.Take(index).ToList()).FirstOrDefault((DiskLayout d) => d.Number == o.DiskNumber)?.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == o.PartitionNumber);
		if (partInfo != null)
		{
			return string.Equals(partInfo.FileSystem, "NTFS", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static List<PartitionOperation> ExpandSplitAt(IList<PartitionOperation> cur, int i)
	{
		PartitionOperation a = cur[i];
		List<PartitionOperation> list = cur.ToList();
		if (a.Kind != OpKind.Split)
		{
			return list;
		}
		PartitionOperation op = Clone(a, (PartitionOperation x) =>
		{
			x.Kind = OpKind.Resize;
			x.CreateOffset = 0L;
			x.CreateSize = 0L;
			x.NewLetter = '\0';
			x.Label = "";
			x.FileSystem = "";
			x.Description = "Thu nhỏ " + ((a.OldLetter != '\0') ? (a.OldLetter + ": ") : ("phân vùng " + a.PartitionNumber + " ")) + PartFmt.Size(a.OldSize) + " → " + PartFmt.Size(a.NewSize) + " (phần thu nhỏ của lần chia)";
		});
		list[i] = CreateFromSplit(a);
		InsertAndShift(list, i, op);
		return list;
	}

	public static BootPlan PlanBoot(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> ops, Func<PartitionOperation, string> reason, Func<PartitionOperation, bool> hard = null, int bootDisk = -1)
	{
		BootPlan bootPlan = new BootPlan();
		List<PartitionOperation> l = ops.ToList();
		Dictionary<string, string> why = new Dictionary<string, string>();
		for (int i = 0; i < l.Count; i++)
		{
			if (l[i].Kind == OpKind.Split && R(l[i]).Length > 0)
			{
				string value = why[l[i].Id];
				List<PartitionOperation> list = ExpandSplitAt(l, i);
				if (!SameResult(real, l, list))
				{
					bootPlan.Error = "Không tách được lần chia \"" + l[i].Description + "\" để chạy lúc khởi động.";
					bootPlan.Pre = l;
					return bootPlan;
				}
				l = list;
				why[l[i].Id] = value;
			}
		}
		int num = Enumerable.Range(0, l.Count).FirstOrDefault((int index) => R(l[index]).Length > 0, -1);
		if (num < 0)
		{
			bootPlan.Pre = l;
			return bootPlan;
		}
		if (!BootCapable(real, l, num))
		{
			bootPlan.Error = "Bước \"" + l[num].Description + "\" cần chạy lúc khởi động lại (" + why[l[num].Id] + ") nhưng chế độ này chưa hỗ trợ loại thao tác đó.";
			bootPlan.Pre = l;
			return bootPlan;
		}
		int num2;
		for (num2 = num; num2 < l.Count && BootCapable(real, l, num2); num2++)
		{
		}
		for (int num3 = num2; num3 < l.Count; num3++)
		{
			if (R(l[num3]).Length != 0)
			{
				if (!BootCapable(real, l, num3))
				{
					bootPlan.Error = "Bước \"" + l[num3].Description + "\" cần chạy lúc khởi động lại nhưng chế độ này chưa hỗ trợ loại thao tác đó.";
					break;
				}
				List<PartitionOperation> list2 = MoveOpTo(l, num3, num2);
				if (!SameResult(real, l, list2) || Validate(real, list2).Count != 0)
				{
					bootPlan.Error = "Bước \"" + l[num3].Description + "\" cần chạy lúc khởi động lại nhưng nằm sau thao tác phải chạy trong Windows (\"" + l[num2].Description + "\") - không đổi thứ tự được. Hãy chia làm 2 lần Áp dụng.";
					break;
				}
				l = list2;
				num2++;
			}
		}
		bootPlan.Pre = l.Take(num).ToList();
		bootPlan.Boot = l.Skip(num).Take(num2 - num).ToList();
		bootPlan.Post = l.Skip(num2).ToList();
		foreach (PartitionOperation item in bootPlan.Boot)
		{
			string text = R(item);
			bootPlan.Why[item.Id] = ((text.Length > 0) ? text : "đi cùng lần khởi động lại (liền với bước trên)");
			if (hard == null || text.Length <= 0)
			{
				continue;
			}
			try
			{
				if (hard(item))
				{
					bootPlan.Hard = true;
				}
			}
			catch (Exception)
			{
				bootPlan.Hard = true;
			}
		}
		return bootPlan;
		string R(PartitionOperation o)
		{
			if (!why.TryGetValue(o.Id, out var value2))
			{
				value2 = "";
				try
				{
					value2 = reason(o) ?? "";
				}
				catch (Exception ex2)
				{
					Diag.Silent("OperationPlanner.Catch", ex2);
				}
				why[o.Id] = value2;
			}
			return value2;
		}
	}

	private static bool IsPlainMoveOrResize(PartitionOperation o)
	{
		if (o.PartitionNumber > 0)
		{
			if (o.Kind != OpKind.Move || o.MetadataOnly || o.NtfsLeftShrink || o.ShrinksLeft)
			{
				if (o.Kind == OpKind.Resize)
				{
					return o.NewSize > 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private static bool IsShrinkStep(PartitionOperation o)
	{
		if ((o.Kind == OpKind.Resize || o.Kind == OpKind.Split) && o.PartitionNumber > 0 && o.NewSize > 0 && o.NewSize < o.OldSize && !o.MetadataOnly)
		{
			return !o.NtfsLeftShrink;
		}
		return false;
	}

	private static bool Touches(PartitionOperation o, int part)
	{
		if (o.PartitionNumber != part)
		{
			return o.AuxPartition == part;
		}
		return true;
	}

	private static int OpIndexOfNumber(int number)
	{
		if (number > -1000)
		{
			return -1;
		}
		return -1000 - number;
	}

	private static void RemoveAndShift(List<PartitionOperation> l, int index)
	{
		l.RemoveAt(index);
		for (int i = 0; i < l.Count; i++)
		{
			l[i] = Renumber(l[i], index, -1);
		}
	}

	private static void InsertAndShift(List<PartitionOperation> l, int index, PartitionOperation op)
	{
		for (int i = 0; i < l.Count; i++)
		{
			l[i] = Renumber(l[i], index, 1);
		}
		l.Insert(index, op);
	}

	private static PartitionOperation Renumber(PartitionOperation o, int from, int delta)
	{
		int p = Fix(o.PartitionNumber);
		int x = Fix(o.AuxPartition);
		if (p == o.PartitionNumber && x == o.AuxPartition)
		{
			return o;
		}
		return Clone(o, (PartitionOperation c) =>
		{
			c.PartitionNumber = p;
			c.AuxPartition = x;
			c.Id = o.Id;
		});
		int Fix(int n)
		{
			int num = OpIndexOfNumber(n);
			if (num < 0 || !((delta > 0) ? (num >= from) : (num > from)))
			{
				return n;
			}
			return CreatedNumber(num + delta);
		}
	}

	private static PartitionOperation CreateFromSplit(PartitionOperation s)
	{
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Create;
		partitionOperation.DiskNumber = s.DiskNumber;
		partitionOperation.DiskUniqueId = s.DiskUniqueId;
		partitionOperation.CreateOffset = s.CreateOffset;
		partitionOperation.CreateSize = s.CreateSize;
		partitionOperation.NewLetter = s.NewLetter;
		partitionOperation.Label = s.Label;
		partitionOperation.FileSystem = (string.IsNullOrEmpty(s.FileSystem) ? "NTFS" : s.FileSystem);
		partitionOperation.ClusterSize = s.ClusterSize;
		partitionOperation.Description = "Tạo " + ((s.NewLetter != '\0') ? (s.NewLetter + ": ") : "") + PartFmt.Size(s.CreateSize) + ((s.Label.Length > 0) ? (" \"" + s.Label + "\"") : "") + " (từ lần chia, đã gộp)";
		return partitionOperation;
	}

	private static List<PartitionOperation> CoalesceShrink(List<PartitionOperation> cur, int i, int j)
	{
		PartitionOperation a = cur[i];
		PartitionOperation b = cur[j];
		List<PartitionOperation> list = cur.ToList();
		PartitionOperation partitionOperation = Clone(a, (PartitionOperation x) =>
		{
			x.Kind = OpKind.Resize;
			x.NewSize = b.NewSize;
			x.CreateOffset = 0L;
			x.CreateSize = 0L;
			x.NewLetter = '\0';
			x.Label = "";
			x.FileSystem = a.FileSystem;
			x.Consolidate = a.Consolidate || b.Consolidate;
			x.AllowDeleteShadows = a.AllowDeleteShadows || b.AllowDeleteShadows;
			x.Description = "Thu nhỏ " + ((a.OldLetter != '\0') ? (a.OldLetter + ": ") : ("phân vùng " + a.PartitionNumber + " ")) + PartFmt.Size(a.OldSize) + " → " + PartFmt.Size(b.NewSize) + " (1 lần cho nhiều lần chia)";
		});
		if (a.Kind == OpKind.Split)
		{
			list[i] = CreateFromSplit(a);
			InsertAndShift(list, i, partitionOperation);
			j++;
		}
		else
		{
			list[i] = partitionOperation;
		}
		if (b.Kind == OpKind.Split)
		{
			list[j] = CreateFromSplit(b);
		}
		else
		{
			RemoveAndShift(list, j);
		}
		return list;
	}

	public static List<List<int>> ParallelGroups(IList<PartitionOperation> ops)
	{
		if (ops.Count < 2)
		{
			return null;
		}
		foreach (PartitionOperation op in ops)
		{
			if (op.DestDisk >= 0 && op.DestDisk != op.DiskNumber)
			{
				return null;
			}
			if (op.Kind == OpKind.CopyDisk || op.Kind == OpKind.Mbr2Gpt || op.Kind == OpKind.RebuildBoot || op.Kind == OpKind.ExtendPastRecovery || op.Kind == OpKind.ConvertKeep)
			{
				return null;
			}
			if (op.Kind == OpKind.ChangeClusterKeep || op.Kind == OpKind.NtfsToFat32 || op.Kind == OpKind.Merge)
			{
				return null;
			}
		}
		List<List<int>> list = (from x in ops.Select((PartitionOperation o, int i) => (DiskNumber: o.DiskNumber, i: i))
			group x by x.DiskNumber into g
			select g.Select(((int DiskNumber, int i) x) => x.i).ToList()).ToList();
		if (list.Count < 2)
		{
			return null;
		}
		return list;
	}

	private static PartitionOperation Clone(PartitionOperation o, Action<PartitionOperation> edit)
	{
		PartitionOperation partitionOperation = (PartitionOperation)o.GetType().GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, null);
		partitionOperation.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
		edit(partitionOperation);
		return partitionOperation;
	}

	public static bool SameResult(IReadOnlyList<DiskLayout> real, IList<PartitionOperation> a, IList<PartitionOperation> b)
	{
		return Sig(Simulate(real, a)) == Sig(Simulate(real, b));
		static string Sig(List<DiskLayout> s)
		{
			return string.Join("|", s.SelectMany((DiskLayout d) => from p in d.Parts
				where p.Kind != PartKind.Unallocated
				orderby p.Offset
				select d.Number + ":" + p.Offset + ":" + p.Size + ":" + p.Letter + ":" + p.Label + ":" + p.FileSystem).Concat(s.Select((DiskLayout d) => d.Number + d.Style)));
		}
	}

	public static (PartitionOperation Op, string Reason) CompileAlign(DiskLayout d, PartInfo p)
	{
		if (p.Offset % 1048576 == 0L)
		{
			return (Op: null, Reason: p.Title + " đã căn 1 MiB.");
		}
		if (!Movable(d, p))
		{
			return (Op: null, Reason: p.Title + " không dời được khi Windows đang chạy - không căn chỉnh được.");
		}
		long num = PartFmt.AlignUp(p.Offset) - p.Offset;
		int num2 = d.Parts.FindIndex((PartInfo x) => x.Offset == p.Offset);
		PartInfo partInfo = ((num2 + 1 < d.Parts.Count) ? d.Parts[num2 + 1] : null);
		if (partInfo == null || partInfo.Kind != PartKind.Unallocated || partInfo.Size < num)
		{
			return (Op: null, Reason: "Cần ít nhất " + PartFmt.Size(num) + " vùng trống ngay sau " + p.Title + " để dời tới mốc 1 MiB.");
		}
		PartitionOperation partitionOperation = MoveOp(d, p, num, 0L);
		partitionOperation.Description = "Căn chỉnh " + p.Title + " (dời " + num / 1024 + " KB tới mốc 1 MiB)";
		return (Op: partitionOperation, Reason: "");
	}

	public static List<ExtendSource> ExtendSources(DiskLayout d, PartInfo target)
	{
		List<ExtendSource> list = new List<ExtendSource>();
		int num = d.Parts.FindIndex((PartInfo x) => x.Offset == target.Offset);
		if (num < 0)
		{
			return list;
		}
		bool flag = true;
		for (int num2 = num + 1; num2 < d.Parts.Count; num2++)
		{
			PartInfo partInfo = d.Parts[num2];
			if (partInfo.Kind == PartKind.Unallocated)
			{
				if (flag && partInfo.Size >= 1048576)
				{
					list.Add(new ExtendSource
					{
						Label = "Vùng chưa phân vùng " + PartFmt.Size(partInfo.Size) + " (tại " + partInfo.Offset / 1048576 + " MB)",
						GapOffset = partInfo.Offset,
						Max = PartFmt.AlignDown(partInfo.Size),
						SourceSize = partInfo.Size
					});
				}
				continue;
			}
			if (flag && IsBlankFs(partInfo) && Movable(d, partInfo) && partInfo.Size > 67108864)
			{
				list.Add(new ExtendSource
				{
					Label = partInfo.Title + " (" + PartFmt.Size(partInfo.Size) + ", không có hệ thống tệp)",
					PartitionNumber = partInfo.PartitionNumber,
					Max = PartFmt.AlignDown(partInfo.Size - 67108864),
					SourceSize = partInfo.Size
				});
			}
			else if (flag && partInfo.Kind == PartKind.Data && (partInfo.FileSystem == "NTFS" || partInfo.FileSystem == "FAT32") && partInfo.UsedBytes >= 0 && partInfo.PartitionNumber > 0 && Movable(d, partInfo))
			{
				long num3 = PartFmt.AlignDown(partInfo.Size - Math.Max(1073741824L, PartFmt.AlignUp((long)((double)partInfo.UsedBytes / 0.9))));
				if (num3 >= 1048576)
				{
					list.Add(new ExtendSource
					{
						Label = partInfo.Title + " (" + PartFmt.Size(partInfo.Size) + ", đã dùng " + PartFmt.Size(partInfo.UsedBytes) + ")",
						PartitionNumber = partInfo.PartitionNumber,
						Max = num3,
						SourceSize = partInfo.Size
					});
				}
			}
			if (!Movable(d, partInfo))
			{
				flag = false;
			}
		}
		return list;
	}

	public static ExtendPlan PlanExtend(DiskLayout d, PartInfo target, long extra, int sourcePartition)
	{
		return PlanExtend(d, target, extra, sourcePartition, -1L);
	}

	public static ExtendPlan PlanExtend(DiskLayout d, PartInfo target, long extra, int sourcePartition, long sourceGapOffset)
	{
		if (sourceGapOffset >= 0)
		{
			return PlanFromGap(d, target, PartFmt.AlignUp(extra), sourceGapOffset);
		}
		ExtendPlan extendPlan = new ExtendPlan();
		extra = PartFmt.AlignUp(extra);
		long num = target.Size + extra;
		int num2 = d.Parts.FindIndex((PartInfo x) => x.Offset == target.Offset);
		PartitionOperation partitionOperation = new PartitionOperation();
		partitionOperation.Kind = OpKind.Resize;
		partitionOperation.DiskNumber = d.Number;
		partitionOperation.PartitionNumber = target.PartitionNumber;
		partitionOperation.OldSize = target.Size;
		partitionOperation.NewSize = num;
		partitionOperation.OldLetter = target.Letter;
		partitionOperation.Description = "Mở rộng " + target.Title + ": " + PartFmt.Size(target.Size) + " → " + PartFmt.Size(num);
		PartitionOperation item = partitionOperation;
		PartInfo partInfo = ((num2 + 1 < d.Parts.Count) ? d.Parts[num2 + 1] : null);
		if (partInfo != null && partInfo.Kind == PartKind.Unallocated && partInfo.Size + 1048576 >= extra)
		{
			extendPlan.Feasible = true;
			extendPlan.Ops.Add(item);
			extendPlan.Steps.Add("Mở rộng " + target.Title + " vào vùng trống liền sau.");
			extendPlan.Summary = "Mở rộng trực tiếp - không dời dữ liệu.";
			return extendPlan;
		}
		List<PartInfo> list = new List<PartInfo>();
		PartInfo partInfo2 = null;
		for (int num3 = num2 + 1; num3 < d.Parts.Count; num3++)
		{
			PartInfo partInfo3 = d.Parts[num3];
			if (partInfo3.Kind == PartKind.Unallocated)
			{
				if (partInfo3.Size + 1048576 >= extra)
				{
					partInfo2 = partInfo3;
					break;
				}
			}
			else
			{
				list.Add(partInfo3);
			}
		}
		if (sourcePartition <= 0 && partInfo2 != null && list.All((PartInfo q) => Movable(d, q)))
		{
			extendPlan.Feasible = true;
			for (int num4 = list.Count - 1; num4 >= 0; num4--)
			{
				extendPlan.Ops.Add(MoveOp(d, list[num4], extra, 0L));
				extendPlan.Steps.Add("Dời " + list[num4].Title + " sang phải " + PartFmt.Size(extra) + " (" + MoveStepText(extendPlan.Ops[extendPlan.Ops.Count - 1]) + ").");
			}
			extendPlan.EstimatedCopyBytes = EstimatedCopyBytes(extendPlan.Ops);
			extendPlan.Ops.Add(item);
			extendPlan.Steps.Add("Mở rộng " + target.Title + " thêm " + PartFmt.Size(extra) + ".");
			extendPlan.Summary = "Dời " + list.Count + " phân vùng sang phải vào vùng trống phía sau rồi mở rộng - không xóa phân vùng nào.";
			return extendPlan;
		}
		for (int num5 = 0; num5 < list.Count; num5++)
		{
			PartInfo partInfo4 = list[num5];
			if (!list.Take(num5 + 1).All((PartInfo x) => Movable(d, x)))
			{
				break;
			}
			if (sourcePartition > 0 && partInfo4.PartitionNumber != sourcePartition)
			{
				continue;
			}
			if (IsBlankFs(partInfo4))
			{
				if (partInfo4.Size - extra >= 16777216)
				{
					extendPlan.Feasible = true;
					extendPlan.Ops.Add(ShrinkLeftMetadataOp(d, partInfo4, extra));
					extendPlan.Steps.Add("Thu nhỏ " + partInfo4.Title + " từ trái " + PartFmt.Size(extra) + " - CHỈ sửa bảng phân vùng (không có hệ thống tệp, không chép dữ liệu).");
					for (int num6 = num5 - 1; num6 >= 0; num6--)
					{
						extendPlan.Ops.Add(MoveOp(d, list[num6], extra, 0L));
						extendPlan.Steps.Add("Dời " + list[num6].Title + " sang phải " + PartFmt.Size(extra) + " (" + MoveStepText(extendPlan.Ops[extendPlan.Ops.Count - 1]) + ").");
					}
					extendPlan.Ops.Add(item);
					extendPlan.Steps.Add("Mở rộng " + target.Title + " thêm " + PartFmt.Size(extra) + ".");
					extendPlan.EstimatedCopyBytes = EstimatedCopyBytes(extendPlan.Ops);
					extendPlan.Summary = "Lấy " + PartFmt.Size(extra) + " từ " + partInfo4.Title + " (không có hệ thống tệp) - " + ((extendPlan.EstimatedCopyBytes == 0L) ? "chỉ sửa bảng phân vùng, không chép dữ liệu." : ("chép ≈ " + PartFmt.Size(extendPlan.EstimatedCopyBytes) + "."));
					return extendPlan;
				}
			}
			else
			{
				if (partInfo4.Kind != PartKind.Data || (partInfo4.FileSystem != "NTFS" && partInfo4.FileSystem != "FAT32") || partInfo4.UsedBytes < 0)
				{
					continue;
				}
				long val = PartFmt.AlignUp((long)((double)partInfo4.UsedBytes / 0.9));
				long num7 = PartFmt.AlignDown(partInfo4.Size - extra);
				if (num7 < Math.Max(val, 1073741824L))
				{
					continue;
				}
				extendPlan.Feasible = true;
				if (CanLeftShrinkNtfs(d, partInfo4) && num7 + extra == partInfo4.Size)
				{
					extendPlan.Ops.Add(LeftShrinkNtfsOp(d, partInfo4, extra));
					extendPlan.Steps.Add("Thu nhỏ " + partInfo4.Title + " từ trái " + PartFmt.Size(extra) + " (THỬ NGHIỆM: chỉ chuyển dữ liệu ở phần cắt + viết lại bảng MFT).");
					for (int num8 = num5 - 1; num8 >= 0; num8--)
					{
						extendPlan.Ops.Add(MoveOp(d, list[num8], extra, 0L));
						extendPlan.Steps.Add("Dời " + list[num8].Title + " sang phải " + PartFmt.Size(extra) + " (" + MoveStepText(extendPlan.Ops[extendPlan.Ops.Count - 1]) + ").");
					}
					extendPlan.Ops.Add(item);
					extendPlan.Steps.Add("Mở rộng " + target.Title + " thêm " + PartFmt.Size(extra) + ".");
					extendPlan.EstimatedCopyBytes = EstimatedCopyBytes(extendPlan.Ops);
					extendPlan.Summary = "Lấy " + PartFmt.Size(extra) + " từ " + partInfo4.Title + " (thử nghiệm: chỉ chép ≈ " + PartFmt.Size(extendPlan.EstimatedCopyBytes) + ").";
					return extendPlan;
				}
				extendPlan.Ops.Add(new PartitionOperation
				{
					Kind = OpKind.Resize,
					DiskNumber = d.Number,
					PartitionNumber = partInfo4.PartitionNumber,
					OldSize = partInfo4.Size,
					NewSize = num7,
					OldLetter = partInfo4.Letter,
					Consolidate = true,
					AllowDeleteShadows = false,
					Description = "Thu nhỏ " + partInfo4.Title + " (từ phải): " + PartFmt.Size(partInfo4.Size) + " → " + PartFmt.Size(num7)
				});
				extendPlan.Steps.Add((partInfo4.FileSystem == "FAT32") ? ("Thu nhỏ " + partInfo4.Title + " " + PartFmt.Size(extra) + " ở phía cuối (bộ máy FAT32 của CA05, dời cluster nếu cần).") : ("Thu nhỏ " + partInfo4.Title + " " + PartFmt.Size(extra) + " ở phía cuối (Windows; tự dồn dữ liệu nếu cần)."));
				for (int num9 = num5; num9 >= 0; num9--)
				{
					extendPlan.Ops.Add(MoveOp(d, list[num9], extra, (num9 == num5) ? num7 : 0));
					extendPlan.Steps.Add("Dời " + list[num9].Title + " sang phải " + PartFmt.Size(extra) + " (" + MoveStepText(extendPlan.Ops[extendPlan.Ops.Count - 1]) + ").");
				}
				extendPlan.Ops.Add(item);
				extendPlan.Steps.Add("Mở rộng " + target.Title + " thêm " + PartFmt.Size(extra) + ".");
				extendPlan.EstimatedCopyBytes = EstimatedCopyBytes(extendPlan.Ops);
				extendPlan.Summary = "Lấy " + PartFmt.Size(extra) + " từ " + partInfo4.Title + " (dữ liệu " + partInfo4.Title + " giữ nguyên, được dời sang phải" + ((extendPlan.EstimatedCopyBytes >= 0) ? ("; chỉ chép ≈ " + PartFmt.Size(extendPlan.EstimatedCopyBytes) + " dữ liệu đang dùng") : "") + ").";
				return extendPlan;
			}
		}
		extendPlan.Feasible = false;
		PartInfo partInfo5 = list.FirstOrDefault((PartInfo x) => !Movable(d, x));
		extendPlan.Reason = ((partInfo5 != null) ? ("Phân vùng " + partInfo5.Title + " nằm trong đường dời nhưng không dời được khi Windows đang chạy (ổ Windows / khởi động / phân vùng hệ thống" + ((partInfo5.Kind == PartKind.Recovery) ? " - Recovery trên ổ MBR" : "") + ").") : ("Không đủ chỗ: không có vùng trống ≥ " + PartFmt.Size(extra) + " phía sau, và không phân vùng dữ liệu nào bên cạnh dư đủ " + PartFmt.Size(extra) + " (sau khi giữ 10 % trống)."));
		return extendPlan;
	}
}
