using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.ViewModels;

public sealed class DiskPartitionViewModel
{
	private readonly Stack<List<PartitionOperation>> _undo = new Stack<List<PartitionOperation>>();

	private readonly Stack<List<PartitionOperation>> _redo = new Stack<List<PartitionOperation>>();

	public List<DiskLayout> Disks { get; set; } = new List<DiskLayout>();

	public List<DiskLayout> SimDisks { get; private set; } = new List<DiskLayout>();

	public ObservableCollection<PartitionOperation> PendingOperations { get; } = new ObservableCollection<PartitionOperation>();

	public PartInfo Selected { get; set; }

	public string LoadError { get; private set; } = "";

	public bool CanRedo => _redo.Count > 0;

	public string LastTidy { get; private set; } = "";

	public void Refresh()
	{
		try
		{
			Disks = DiskPartitionManagerService.ReadLayout();
			LoadError = "";
		}
		catch (Exception ex)
		{
			Disks = new List<DiskLayout>();
			LoadError = ex.Message;
			Diag.Log("Partition", "Warn", "Đọc bố cục ổ lỗi: " + Diag.Reason(ex), ex);
		}
		PendingOperations.Clear();
		_undo.Clear();
		_redo.Clear();
		Simulate();
	}

	public void Simulate()
	{
		SimDisks = OperationPlanner.Simulate(Disks, PendingOperations);
		Selected = null;
	}

	public List<string> Validate()
	{
		return OperationPlanner.Validate(Disks, PendingOperations);
	}

	private List<PartitionOperation> Copy()
	{
		return PendingOperations.Select((PartitionOperation o) => o.Clone()).ToList();
	}

	private void Snapshot()
	{
		_undo.Push(Copy());
		_redo.Clear();
	}

	private void Restore(List<PartitionOperation> l)
	{
		PendingOperations.Clear();
		foreach (PartitionOperation item in l)
		{
			PendingOperations.Add(item);
		}
		Simulate();
	}

	public void Redo()
	{
		if (_redo.Count != 0)
		{
			_undo.Push(Copy());
			Restore(_redo.Pop());
		}
	}

	public DiskLayout SimDisk(int n)
	{
		return SimDisks.FirstOrDefault((DiskLayout d) => d.Number == n);
	}

	public static int CreatedNumber(int opIndex)
	{
		return OperationPlanner.CreatedNumber(opIndex);
	}

	public static int OpIndexOf(PartInfo p)
	{
		return OperationPlanner.OpIndexOf(p);
	}

	public void Replace(int index, PartitionOperation op)
	{
		if (index >= 0 && index < PendingOperations.Count)
		{
			Snapshot();
			PartitionOperation partitionOperation = PendingOperations[index];
			op.DiskUniqueId = partitionOperation.DiskUniqueId;
			op.SourceOffset = partitionOperation.SourceOffset;
			if (partitionOperation.OldSize > 0 && op.PartitionNumber > 0)
			{
				op.OldSize = partitionOperation.OldSize;
			}
			OperationPlanner.AlignNew(op);
			PendingOperations[index] = op;
			Tidy();
		}
	}

	public void Add(PartitionOperation op)
	{
		DiskLayout diskLayout = Disks.FirstOrDefault((DiskLayout x) => x.Number == op.DiskNumber);
		if (diskLayout != null)
		{
			op.DiskUniqueId = diskLayout.UniqueId ?? "";
		}
		PartInfo partInfo = diskLayout?.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == op.PartitionNumber && x.Kind != PartKind.Unallocated);
		if (partInfo != null && op.PartitionNumber > 0)
		{
			op.SourceOffset = partInfo.Offset;
			if (op.OldSize <= 0)
			{
				op.OldSize = partInfo.Size;
			}
		}
		OperationPlanner.AlignNew(op);
		Snapshot();
		PendingOperations.Add(op);
		Tidy();
	}

	private void Tidy()
	{
		LastTidy = "";
		try
		{
			List<string> list = new List<string>();
			List<PartitionOperation> list2 = PendingOperations.ToList();
			List<PartitionOperation> ops = OperationPlanner.RepairOrder(Disks, list2, list);
			List<PartitionOperation> list3 = OperationPlanner.OptimizeSmart(Disks, ops, list);
			if (list.Count > 0 && list3.Count <= list2.Count)
			{
				PendingOperations.Clear();
				foreach (PartitionOperation item in list3)
				{
					PendingOperations.Add(item);
				}
				LastTidy = string.Join(" · ", list);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Partition", "Warn", "Tự tối ưu hàng đợi lỗi (giữ nguyên hàng đợi): " + Diag.Reason(ex), ex);
		}
		Simulate();
	}

	public void ReplaceAndAddPlan(int index, PartitionOperation op, IEnumerable<PartitionOperation> ops)
	{
		int count = _undo.Count;
		Replace(index, op);
		AddPlan(ops);
		while (_undo.Count > count + 1)
		{
			_undo.Pop();
		}
	}

	public void AddPlan(IEnumerable<PartitionOperation> ops)
	{
		Snapshot();
		foreach (PartitionOperation op in ops)
		{
			DiskLayout diskLayout = Disks.FirstOrDefault((DiskLayout x) => x.Number == op.DiskNumber);
			if (diskLayout != null)
			{
				op.DiskUniqueId = diskLayout.UniqueId ?? "";
			}
			PartInfo partInfo = diskLayout?.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == op.PartitionNumber && x.Kind != PartKind.Unallocated);
			if (partInfo != null && op.PartitionNumber > 0)
			{
				if (op.SourceOffset <= 0)
				{
					op.SourceOffset = partInfo.Offset;
				}
				if (op.OldSize <= 0)
				{
					op.OldSize = partInfo.Size;
				}
			}
			OperationPlanner.AlignNew(op);
			PendingOperations.Add(op);
		}
		Tidy();
	}

	public int RemoveAt(int index)
	{
		if (index < 0 || index >= PendingOperations.Count)
		{
			return 0;
		}
		Snapshot();
		int diskNumber = PendingOperations[index].DiskNumber;
		int num = 0;
		for (int num2 = PendingOperations.Count - 1; num2 >= index; num2--)
		{
			if (num2 == index || PendingOperations[num2].DiskNumber == diskNumber)
			{
				PendingOperations.RemoveAt(num2);
				num++;
			}
		}
		Simulate();
		return num;
	}

	public void UndoLast()
	{
		if (_undo.Count > 0)
		{
			_redo.Push(Copy());
			Restore(_undo.Pop());
			return;
		}
		if (PendingOperations.Count > 0)
		{
			PendingOperations.RemoveAt(PendingOperations.Count - 1);
		}
		Simulate();
	}

	public void Discard()
	{
		if (PendingOperations.Count > 0)
		{
			Snapshot();
		}
		PendingOperations.Clear();
		Simulate();
	}

	public string CanEdit(PartInfo p)
	{
		if (p == null)
		{
			return "Hãy bấm chọn 1 phân vùng trên bản đồ.";
		}
		if (p.IsProtected && p.Kind != PartKind.Recovery)
		{
			return "Phân vùng EFI / MSR / hệ thống chỉ cho phép XÓA (có cảnh báo) - các thao tác khác bị khóa để máy luôn khởi động được.";
		}
		DiskLayout diskLayout = Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
		if (diskLayout != null && diskLayout.Unsupported.Length > 0)
		{
			return diskLayout.Unsupported;
		}
		if (p.Kind == PartKind.Unallocated)
		{
			return "";
		}
		DiskLayout diskLayout2 = Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
		if (diskLayout2 != null && (diskLayout2.IsReadOnly || diskLayout2.IsOffline))
		{
			return "Ổ đang chỉ đọc / offline.";
		}
		if (diskLayout2 != null && diskLayout2.Unsupported.Length > 0)
		{
			return diskLayout2.Unsupported;
		}
		return "";
	}

	public List<char> FreeLetters()
	{
		return DiskPartitionManagerService.FreeLetters(SimDisks.Concat(Disks));
	}
}
