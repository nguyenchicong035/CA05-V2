using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Partition;

public static class LayoutDrift
{
	public static Dictionary<int, int> Remap(IReadOnlyList<DiskLayout> queued, IReadOnlyList<DiskLayout> now, IEnumerable<int> disks)
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (int n in disks.Distinct())
		{
			DiskLayout diskLayout = queued.FirstOrDefault((DiskLayout x) => x.Number == n);
			if (diskLayout == null || string.IsNullOrWhiteSpace(diskLayout.UniqueId))
			{
				continue;
			}
			DiskLayout diskLayout2 = now.FirstOrDefault((DiskLayout x) => x.Number == n);
			if (diskLayout2 == null || !DiskIdentity.Same(diskLayout.UniqueId, diskLayout2.UniqueId))
			{
				int num = DiskFingerprint.FindDisk(diskLayout.UniqueId, now.Select((DiskLayout x) => (Number: x.Number, UniqueId: x.UniqueId)));
				if (num >= 0 && num != n)
				{
					dictionary[n] = num;
				}
			}
		}
		if (dictionary.Values.Distinct().Count() != dictionary.Count)
		{
			return new Dictionary<int, int>();
		}
		return dictionary;
	}

	public static void Apply(IEnumerable<PartitionOperation> ops, IReadOnlyDictionary<int, int> map)
	{
		if (map == null || map.Count == 0)
		{
			return;
		}
		foreach (PartitionOperation op in ops)
		{
			if (map.TryGetValue(op.DiskNumber, out var value))
			{
				op.DiskNumber = value;
			}
			if (op.DestDisk >= 0 && map.TryGetValue(op.DestDisk, out var value2))
			{
				op.DestDisk = value2;
			}
		}
	}

	public static string Describe(IReadOnlyList<DiskLayout> queued, IReadOnlyList<DiskLayout> now, IEnumerable<int> disks, IReadOnlyDictionary<int, int> map = null)
	{
		foreach (int n in from x in disks.Distinct()
			orderby x
			select x)
		{
			DiskLayout diskLayout = queued.FirstOrDefault((DiskLayout x) => x.Number == n);
			int cn = ((map != null && map.TryGetValue(n, out var value)) ? value : n);
			DiskLayout diskLayout2 = now.FirstOrDefault((DiskLayout x) => x.Number == cn);
			if (diskLayout == null)
			{
				continue;
			}
			if (diskLayout2 == null)
			{
				return "Ổ " + n + " (" + diskLayout.Model + ") không còn - đã bị rút hoặc Windows đã đánh số lại ổ (không tìm thấy ổ cùng số sê-ri).";
			}
			if (diskLayout.UniqueId.Length > 0 && diskLayout2.UniqueId.Length > 0)
			{
				DiskFingerprint.MatchResult matchResult = DiskFingerprint.Match(diskLayout.UniqueId, diskLayout2.UniqueId);
				if (!matchResult.Ok)
				{
					return "\"Ổ " + n + "\" bây giờ là ổ KHÁC (" + diskLayout2.Model + ", " + PartFmt.Size(diskLayout2.Size) + ") - trước là " + diskLayout.Model + ", " + PartFmt.Size(diskLayout.Size) + " (" + matchResult.Why + "). Windows đã đánh số lại ổ sau khi cắm / rút.";
				}
			}
			if (diskLayout.Signature.Length > 0 && diskLayout2.Signature.Length > 0 && diskLayout.Signature != diskLayout2.Signature)
			{
				return "Ổ " + n + " (" + diskLayout2.Model + ") có chữ ký bảng phân vùng khác lúc xếp hàng (" + diskLayout.Signature + " → " + diskLayout2.Signature + ") - có thể là ổ cùng loại khác, hoặc bảng phân vùng đã bị sửa bởi công cụ khác.";
			}
			if (Math.Abs(diskLayout.Size - diskLayout2.Size) > 1048576)
			{
				return "Dung lượng ổ " + n + " đã khác lúc xếp hàng.";
			}
			if (Sig(diskLayout) != Sig(diskLayout2))
			{
				return "Bảng phân vùng ổ " + n + " (" + diskLayout2.Model + ") đã thay đổi kể từ lúc đọc (công cụ khác / Disk Management / cắm rút ổ).";
			}
		}
		return "";
		static string Sig(DiskLayout d)
		{
			return string.Join(";", from p in d.Parts
				where p.Kind != PartKind.Unallocated && p.PartitionNumber > 0
				orderby p.Offset
				select p.PartitionNumber + "@" + p.Offset + "+" + p.Size);
		}
	}

	public static string Roster(IEnumerable<DiskLayout> disks)
	{
		return string.Join("|", from d in disks
			orderby d.Number
			select d.Number + "=" + d.UniqueId + "#" + d.Signature + "#" + d.Size);
	}

	public static string Layout(IEnumerable<DiskLayout> disks)
	{
		return Roster(disks) + "§" + string.Join("|", disks.OrderBy((DiskLayout d) => d.Number).SelectMany((DiskLayout d) => from p in d.Parts ?? new List<PartInfo>()
			where p.PartitionNumber > 0 && !p.Simulated
			orderby p.Offset
			select d.Number + "." + p.PartitionNumber + "@" + p.Offset + "+" + p.Size + ":" + p.Letter + ":" + p.FileSystem + ":" + p.Label));
	}
}
