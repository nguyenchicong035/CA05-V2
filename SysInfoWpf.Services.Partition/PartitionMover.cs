using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Partition;

public static class PartitionMover
{
	public sealed class FsEditRefused : Exception
	{
		public FsEditRefused(string m, Exception inner = null)
			: base(m, inner)
		{
		}
	}

	public sealed class NotBlankException : InvalidOperationException
	{
		public NotBlankException(string m)
			: base(m)
		{
		}
	}

	public sealed class MoveTargetBusyException : InvalidOperationException
	{
		public MoveTargetBusyException(string m)
			: base(m)
		{
		}
	}

	public static string Dir => Path.Combine(AppPaths.Common, "PartitionMoves");

	public static string[] Pending()
	{
		return (from x in Scan()
			where x.Error == null
			select x.Path).ToArray();
	}

	public static List<(string Path, string Error)> Scan()
	{
		List<(string, string)> list = new List<(string, string)>();
		string[] array = new string[2]
		{
			Dir,
			NativeBootService.Dir
		};
		foreach (string text in array)
		{
			try
			{
				if (!Directory.Exists(text))
				{
					continue;
				}
				if (text == Dir && FsEditLog.SecureDir() == null)
				{
					list.Add((text, UnsafeDirMsg()));
					continue;
				}
				string[] files = Directory.GetFiles(text, "move_*.json");
				foreach (string text2 in files)
				{
					try
					{
						if (MoveJournal.Load(text2).State != "done")
						{
							list.Add((text2, null));
						}
					}
					catch (Exception ex)
					{
						list.Add((text2, ex.Message));
					}
				}
				files = Directory.GetFiles(text, "move_*.json.new");
				foreach (string text3 in files)
				{
					if (!File.Exists(text3.Substring(0, text3.Length - 4)))
					{
						list.Add((text3, "Nhật ký ghi dở (chỉ có tệp .new)."));
					}
				}
			}
			catch (Exception ex2)
			{
				list.Add((text, "Không đọc được thư mục nhật ký: " + ex2.Message));
			}
		}
		return list;
	}

	public static bool IsWaitingForBoot(MoveJournal j)
	{
		if (j.BootScheduled && !j.CopyDone && j.ChunksDone == 0L && j.IntentChunk < 0 && !j.Hidden)
		{
			return NativeBootService.IsScheduled;
		}
		return false;
	}

	public static void FinishBoot(string path, Action<string> log, long finalLength = -1L, bool laterMove = false)
	{
		MoveJournal moveJournal = MoveJournal.Load(path);
		if (!(moveJournal.State == "done"))
		{
			if (!moveJournal.TableUpdated)
			{
				throw new InvalidOperationException("Lần dời lúc khởi động chưa cập nhật bảng phân vùng - dùng Chạy tiếp.");
			}
			(long, long, string) tuple = DiskPartitionManagerService.CurrentPartition(moveJournal.DiskNumber, moveJournal.PartitionNumber);
			long num;
			if (finalLength > 0)
			{
				num = finalLength;
			}
			else
			{
				num = ((moveJournal.NewLength > 0) ? moveJournal.NewLength : moveJournal.Length);
			}
			bool num2 = laterMove || tuple.Item1 == moveJournal.NewOffset;
			bool flag = laterMove || Math.Abs(tuple.Item2 - num) <= 1048576;
			if (!num2 || !flag)
			{
				throw new InvalidOperationException("Windows báo phân vùng tại " + tuple.Item1 + " (" + tuple.Item2 + " B), mong đợi " + moveJournal.NewOffset + " (" + num + " B).");
			}
			moveJournal.State = "done";
			moveJournal.Save(path);
			try
			{
				File.Delete(Path.ChangeExtension(path, ".bitmap"));
			}
			catch (Exception ex)
			{
				Diag.Silent("WinDiskDevice.Catch", ex);
			}
			log("  ✓ Xác minh sau khởi động: phân vùng " + moveJournal.PartitionNumber + " bắt đầu tại " + moveJournal.NewOffset / 1048576 + " MB");
		}
	}

	private static string SnapshotPath(string journalPath)
	{
		return Path.ChangeExtension(journalPath, ".bitmap");
	}

	private static bool IsHiddenNow(byte[] lay, int k, MoveJournal j)
	{
		if (k >= 0 && j.HideTypeHex.Length > 0)
		{
			return BootJob.Hex(LayoutPatcher.GetTypeBytes(lay, k)) == j.HideTypeHex;
		}
		return false;
	}

	private static string UnsafeDirMsg()
	{
		if (!LanguageManager.IsEnglish)
		{
			return "Không khoá được quyền thư mục nhật ký " + Dir + " (cần quyền Administrator).";
		}
		return "The journal folder " + Dir + " could not be locked to Administrators (Administrator rights required).";
	}

	public static bool Blocked()
	{
		if (Scan().Count <= 0 && FsEditLog.Pending().Count <= 0)
		{
			return FsEditLog.OrphanHideMarkers().Count > 0;
		}
		return true;
	}

	public static void RunFsEdit(FsEditLog fl, PhysicalDiskDevice dev, long viewLength, Func<IBlockDevice, FsEditLog.Writer, Action> prepare, Action<string> log, long viewBase = -1L)
	{
		if (FsEditLog.SecureDir() == null)
		{
			throw new FsEditRefused(UnsafeDirMsg());
		}
		byte[] layout = dev.GetLayout();
		int num = LayoutPatcher.FindByOffset(layout, fl.OldOffset, fl.OldLength);
		if (num < 0)
		{
			throw new FsEditRefused("Không thấy phân vùng trong bảng phân vùng.");
		}
		string text = LayoutPatcher.CheckNewGeometry(layout, num, fl.NewOffset, fl.NewLength, fl.DiskSize);
		if (text.Length > 0)
		{
			throw new FsEditRefused(text);
		}
		fl.OrigTypeHex = BootJob.Hex(LayoutPatcher.GetTypeBytes(layout, num));
		fl.HideTypeHex = BootJob.Hex(BootJob.HideType(BitConverter.ToInt32(layout, 0) == 1));
		PartitionView arg = new PartitionView(dev, (viewBase >= 0) ? viewBase : fl.OldOffset, viewLength);
		bool flag = false;
		bool flag2 = false;
		try
		{
			using (FsEditLog.Writer writer = fl.BeginWrite())
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				DiskPartitionExecutor.Phase("Lập kế hoạch sửa hệ thống tệp (chỉ đọc)");
				Action action;
				try
				{
					action = prepare(arg, writer);
				}
				catch (Exception ex) when (ex is InvalidOperationException || ex is InvalidDataException)
				{
					throw new FsEditRefused(ex.Message, ex);
				}
				log("  ⏱ Lập kế hoạch: " + stopwatch.ElapsedMilliseconds + " ms · nhật ký redo " + fl.Entries + " mục (" + PartFmt.Size(fl.Bytes) + ")");
				fl.WriteHideMarker();
				LayoutPatcher.SetTypeBytes(layout, num, BootJob.FromHex(fl.HideTypeHex));
				dev.SetLayout(layout);
				flag = true;
				log("  ✓ Đã ẨN phân vùng trong lúc sửa (mất điện: Windows không gắn ổ đang sửa dở)");
				stopwatch.Restart();
				DiskPartitionExecutor.Phase("Chuyển dữ liệu vào chỗ trống (đọc lại xác minh)");
				action();
				log("  ⏱ Chuyển dữ liệu: " + ((double)stopwatch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
				writer.Commit(fl.FilePath);
				flag2 = true;
			}
			FinishFsEdit(fl, dev, log);
		}
		catch (Exception) when (flag && !flag2)
		{
			try
			{
				byte[] layout2 = dev.GetLayout();
				int num2 = LayoutPatcher.FindByOffset(layout2, fl.OldOffset, fl.OldLength);
				if (num2 >= 0)
				{
					LayoutPatcher.SetTypeBytes(layout2, num2, BootJob.FromHex(fl.OrigTypeHex));
					dev.SetLayout(layout2);
				}
				File.Delete(FsEditLog.HidePath(fl.Id));
			}
			catch (Exception ex3)
			{
				Diag.Silent("WinDiskDevice.Catch", ex3);
			}
			throw;
		}
	}

	private static void FinishFsEdit(FsEditLog fl, PhysicalDiskDevice dev, Action<string> log)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (!FsEditLog.IsTrusted(fl.FilePath))
		{
			throw new InvalidDataException(UntrustedMsg(fl.FilePath));
		}
		FsEditLog fsEditLog = FsEditLog.Open(fl.FilePath) ?? throw new InvalidDataException("Nhật ký redo hỏng: " + fl.FilePath);
		byte[] layout = dev.GetLayout();
		int num = LayoutPatcher.FindByOffset(layout, fl.NewOffset, fl.NewLength);
		if (num >= 0 && fl.OrigTypeHex.Length > 0 && BootJob.Hex(LayoutPatcher.GetTypeBytes(layout, num)) == fl.OrigTypeHex && (fl.NewOffset != fl.OldOffset || fl.NewLength != fl.OldLength))
		{
			fsEditLog.MarkDone();
			log("  ✓ Lần sửa trước đã hoàn tất (bảng phân vùng ở vị trí mới, ổ đã hiện) - không ghi lại metadata");
			return;
		}
		DiskPartitionExecutor.Phase("Ghi metadata hệ thống tệp theo nhật ký redo");
		fsEditLog.Replay(dev);
		log("  ⏱ Ghi metadata: " + fsEditLog.Entries + " mục, " + PartFmt.Size(fsEditLog.Bytes) + " · " + stopwatch.ElapsedMilliseconds + " ms (đọc lại khớp)");
		DiskPartitionExecutor.Phase("Cập nhật bảng phân vùng");
		byte[] layout2 = dev.GetLayout();
		int num2 = LayoutPatcher.FindByOffset(layout2, fl.OldOffset, fl.OldLength);
		if (num2 < 0)
		{
			num2 = LayoutPatcher.FindByOffset(layout2, fl.NewOffset, fl.NewLength);
		}
		if (num2 < 0)
		{
			throw new InvalidOperationException("Không thấy phân vùng trong bảng (vị trí cũ lẫn mới) - gửi nhật ký cho kỹ thuật viên. Metadata đã ghi xong.");
		}
		if (LayoutPatcher.Start(layout2, num2) != fl.NewOffset || LayoutPatcher.Length(layout2, num2) != fl.NewLength)
		{
			string text = LayoutPatcher.CheckNewGeometry(layout2, num2, fl.NewOffset, fl.NewLength, fl.DiskSize);
			if (text.Length > 0)
			{
				throw new InvalidOperationException(text);
			}
			LayoutPatcher.SetStart(layout2, num2, fl.NewOffset);
			LayoutPatcher.SetLength(layout2, num2, fl.NewLength);
		}
		if (fl.OrigTypeHex.Length > 0)
		{
			LayoutPatcher.SetTypeBytes(layout2, num2, BootJob.FromHex(fl.OrigTypeHex));
		}
		dev.SetLayout(layout2);
		if (LayoutPatcher.FindByOffset(dev.GetLayout(), fl.NewOffset, fl.NewLength) < 0)
		{
			throw new InvalidOperationException("Đọc lại bảng: chưa thấy phân vùng ở vị trí mới.");
		}
		fsEditLog.MarkDone();
		log("  ✓ Bảng phân vùng: " + fl.NewOffset / 1048576 + " MB, " + PartFmt.Size(fl.NewLength) + " · đã hiện lại ổ");
	}

	private static string UntrustedMsg(string path)
	{
		if (!LanguageManager.IsEnglish)
		{
			return "Nhật ký redo " + path + " không do CA05 trên máy này ghi (thiếu / sai MAC) - không chạy lại.";
		}
		return "The redo journal " + path + " was not written by CA05 on this machine (missing / wrong MAC) - not replayed.";
	}

	public static void ResumeFsEdit(string path, Action<string> log)
	{
		if (!FsEditLog.IsTrusted(path))
		{
			throw new InvalidDataException(UntrustedMsg(path));
		}
		FsEditLog fsEditLog = FsEditLog.Open(path) ?? throw new InvalidDataException("Nhật ký redo HỎNG: " + path + " - KHÔNG xóa tệp; gửi cho kỹ thuật viên.");
		fsEditLog.DiskNumber = DiskPartitionManagerService.ResolveDisk(fsEditLog.DiskNumber, fsEditLog.DiskId, log);
		DiskIdentity.Require(fsEditLog.DiskId, DiskPartitionManagerService.DiskIdFor(fsEditLog.DiskNumber, fsEditLog.DiskId), fsEditLog.DiskNumber);
		using PhysicalDiskDevice dev = new PhysicalDiskDevice(fsEditLog.DiskNumber, fsEditLog.DiskSize, fsEditLog.Sector);
		FinishFsEdit(fsEditLog, dev, log);
	}

	public static bool NeedsTechnician(FsEditLog fl)
	{
		if (fl != null && File.Exists(fl.FilePath + ".new"))
		{
			return FsEditLog.Open(fl.FilePath + ".new") != null;
		}
		return false;
	}

	public static int RecoverOrphanHides(Action<string> log)
	{
		int num = 0;
		foreach (FsEditLog item in FsEditLog.OrphanHideMarkers())
		{
			if (NeedsTechnician(item))
			{
				log("⛔ Phân vùng " + item.PartitionNumber + " (ổ " + item.DiskNumber + "): lần sửa hệ thống tệp trước dừng ĐÚNG lúc chốt nhật ký (còn " + Path.GetFileName(item.FilePath) + ".new) - KHÔNG tự hiện lại ổ. Giữ nguyên các tệp trong " + FsEditLog.Dir + " và gửi cho kỹ thuật viên.");
				continue;
			}
			try
			{
				item.DiskNumber = DiskPartitionManagerService.ResolveDisk(item.DiskNumber, item.DiskId, log);
				DiskIdentity.Require(item.DiskId, DiskPartitionManagerService.DiskIdFor(item.DiskNumber, item.DiskId), item.DiskNumber);
				using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(item.DiskNumber, item.DiskSize, item.Sector))
				{
					byte[] layout = physicalDiskDevice.GetLayout();
					int num2 = LayoutPatcher.FindByOffset(layout, item.OldOffset, item.OldLength);
					if (num2 >= 0 && BootJob.Hex(LayoutPatcher.GetTypeBytes(layout, num2)) == item.HideTypeHex)
					{
						LayoutPatcher.SetTypeBytes(layout, num2, BootJob.FromHex(item.OrigTypeHex));
						physicalDiskDevice.SetLayout(layout);
					}
				}
				File.Delete(FsEditLog.HidePath(item.Id));
				num++;
				log("✓ Đã hiện lại phân vùng " + item.PartitionNumber + " (lần sửa trước dừng trước khi ghi metadata - dữ liệu nguyên vẹn)");
			}
			catch (Exception ex)
			{
				log("⚠ Chưa hiện lại được phân vùng " + item.PartitionNumber + ": " + ex.Message);
			}
		}
		return num;
	}

	public static void MoveMetadataOnly(PartitionOperation op, string lockPath, long diskSize, int sector, Action<string> log)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		long sourceOffset = op.SourceOffset;
		long oldSize = op.OldSize;
		long createOffset = op.CreateOffset;
		long num = ((op.NewSize > 0) ? op.NewSize : op.OldSize);
		QuickVolumeLock quickVolumeLock = null;
		try
		{
			DiskPartitionExecutor.Phase("Khóa ổ + kiểm tra vùng không có hệ thống tệp");
			if (!string.IsNullOrEmpty(lockPath))
			{
				quickVolumeLock = QuickVolumeLock.Acquire(lockPath);
			}
			using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(op.DiskNumber, diskSize, sector);
			string text = BootGeometry.BlankSignature(physicalDiskDevice, sourceOffset, oldSize, sector);
			if (text.Length > 0)
			{
				throw new NotBlankException("Phân vùng có chữ ký hệ thống tệp (" + text + ") - không dùng đường chỉ sửa bảng phân vùng.");
			}
			DiskPartitionExecutor.Phase("Cập nhật bảng phân vùng (chỉ metadata)");
			byte[] layout = physicalDiskDevice.GetLayout();
			int num2 = LayoutPatcher.FindByOffset(layout, sourceOffset, oldSize);
			if (num2 < 0)
			{
				throw new InvalidOperationException("Không tìm thấy phân vùng tại " + sourceOffset + " (" + oldSize + " B) trong bảng phân vùng. Chưa thay đổi gì.");
			}
			byte[] typeBytes = LayoutPatcher.GetTypeBytes(layout, num2);
			bool flag = BitConverter.ToInt32(layout, 0) == 1;
			if (!OperationPlanner.IsWindowsDataType(flag ? ("{" + new Guid(typeBytes).ToString("D") + "}") : "", (!flag) ? typeBytes[0] : 0))
			{
				throw new NotBlankException("Mã loại phân vùng (" + (flag ? new Guid(typeBytes).ToString("D") : ("MBR 0x" + typeBytes[0].ToString("X2"))) + ") không phải loại dữ liệu Windows - có thể chứa dữ liệu Linux / RAID, không dùng đường chỉ sửa bảng phân vùng.");
			}
			string text2 = LayoutPatcher.CheckNewGeometry(layout, num2, createOffset, num, diskSize);
			if (text2.Length > 0)
			{
				throw new InvalidOperationException(text2 + " Chưa thay đổi gì.");
			}
			LayoutPatcher.SetStart(layout, num2, createOffset);
			if (num != oldSize)
			{
				LayoutPatcher.SetLength(layout, num2, num);
			}
			physicalDiskDevice.SetLayout(layout);
			if (LayoutPatcher.FindByOffset(physicalDiskDevice.GetLayout(), createOffset, num) < 0)
			{
				throw new InvalidOperationException("Đọc lại bảng phân vùng: chưa thấy phân vùng tại vị trí mới " + createOffset + " - kiểm tra bằng Disk Management.");
			}
		}
		finally
		{
			quickVolumeLock?.Dispose();
		}
		log("  ✓ CHỈ METADATA: phân vùng " + op.PartitionNumber + " " + sourceOffset / 1048576 + " MB → " + createOffset / 1048576 + " MB, " + PartFmt.Size(oldSize) + " → " + PartFmt.Size(num) + " (không chép sector dữ liệu nào)  ⏱ " + stopwatch.ElapsedMilliseconds + " ms");
	}

	public static void RestoreGeometry(int disk, long diskSize, int sector, long curOff, long curLen, long oldOff, long oldLen)
	{
		using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(disk, diskSize, sector);
		byte[] layout = physicalDiskDevice.GetLayout();
		int num = LayoutPatcher.FindByOffset(layout, curOff, curLen);
		if (num < 0)
		{
			if (LayoutPatcher.FindByOffset(layout, oldOff, oldLen) < 0)
			{
				throw new InvalidOperationException("Không tìm thấy phân vùng để trả vị trí cũ.");
			}
			return;
		}
		string text = LayoutPatcher.CheckNewGeometry(layout, num, oldOff, oldLen, diskSize);
		if (text.Length > 0)
		{
			throw new InvalidOperationException(text);
		}
		LayoutPatcher.SetStart(layout, num, oldOff);
		if (oldLen != curLen)
		{
			LayoutPatcher.SetLength(layout, num, oldLen);
		}
		physicalDiskDevice.SetLayout(layout);
	}

	public static void Move(PartitionOperation op, string lockPath, long diskSize, int sector, Action<string> log, bool allowSkip = true, bool identityVerified = false)
	{
		if (FsEditLog.SecureDir() == null)
		{
			throw new UnauthorizedAccessException(UnsafeDirMsg());
		}
		MoveJournal moveJournal = new MoveJournal
		{
			Id = op.Id,
			DiskId = op.DiskUniqueId,
			DiskNumber = op.DiskNumber,
			PartitionNumber = op.PartitionNumber,
			OldOffset = op.SourceOffset,
			NewOffset = op.CreateOffset,
			Length = op.OldSize,
			ChunkSize = BlockMoveEngine.ChunkFor(op.CreateOffset - op.SourceOffset, Math.Max(512, sector))
		};
		string path = Path.Combine(Dir, "move_" + moveJournal.Id + ".json");
		moveJournal.Save(path);
		Resume(path, lockPath, diskSize, sector, log, allowSkip, identityVerified);
	}

	public static void RollbackMove(string path, string lockPath, long diskSize, int sector, Action<string> log)
	{
		MoveJournal moveJournal = MoveJournal.Load(path);
		int num = DiskPartitionManagerService.ResolveDisk(moveJournal.DiskNumber, moveJournal.DiskId, log);
		if (num != moveJournal.DiskNumber)
		{
			moveJournal.DiskNumber = num;
			moveJournal.Save(path);
		}
		DiskIdentity.Require(moveJournal.DiskId, DiskPartitionManagerService.DiskIdFor(moveJournal.DiskNumber, moveJournal.DiskId), moveJournal.DiskNumber);
		if (moveJournal.TableUpdated)
		{
			throw new InvalidOperationException("Bảng phân vùng đã cập nhật vị trí mới - không hoàn tác; hãy Chạy tiếp để hoàn tất.");
		}
		VolumeLock volumeLock = null;
		try
		{
			if (!string.IsNullOrEmpty(lockPath) && !moveJournal.Hidden)
			{
				volumeLock = new VolumeLock(lockPath);
			}
			using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(moveJournal.DiskNumber, diskSize, sector);
			BlockMoveEngine.Rollback(physicalDiskDevice, moveJournal, (MoveJournal x) =>
			{
				x.Save(path);
			}, (double f) =>
			{
			});
			try
			{
				log("  ✓ " + BootGeometry.PatchHiddenAt(physicalDiskDevice, moveJournal.OldOffset, moveJournal.Length, sector));
			}
			catch (Exception ex)
			{
				log("  ⚠ Không đồng bộ được HiddenSectors ở vị trí cũ (" + ex.Message + ") - không ảnh hưởng dữ liệu; chkdsk có thể tự sửa.");
			}
			byte[] layout = physicalDiskDevice.GetLayout();
			int num2 = LayoutPatcher.FindByOffset(layout, moveJournal.OldOffset, moveJournal.Length);
			if (IsHiddenNow(layout, num2, moveJournal) && moveJournal.OrigTypeHex.Length > 0)
			{
				LayoutPatcher.SetTypeBytes(layout, num2, BootJob.FromHex(moveJournal.OrigTypeHex));
				physicalDiskDevice.SetLayout(layout);
				log("  ✓ Đã trả mã loại phân vùng gốc (hiện lại ổ)");
			}
		}
		finally
		{
			volumeLock?.Dispose();
		}
		moveJournal = MoveJournal.Load(path);
		moveJournal.State = "done";
		moveJournal.Save(path);
		try
		{
			File.Delete(path + ".log");
		}
		catch (Exception ex2)
		{
			Diag.Silent("WinDiskDevice.Catch", ex2);
		}
		log("  ✓ Đã trả dữ liệu về vị trí cũ và xác minh từng khối - phân vùng dùng lại bình thường");
	}

	public static void Resume(string path, string lockPath, long diskSize, int sector, Action<string> log)
	{
		Resume(path, lockPath, diskSize, sector, log, allowSkip: true);
	}

	public static void Resume(string path, string lockPath, long diskSize, int sector, Action<string> log, bool allowSkip, bool identityVerified = false)
	{
		MoveJournal j = MoveJournal.Load(path);
		if (IsWaitingForBoot(j))
		{
			throw new InvalidOperationException("Lần dời này đã được lên lịch chạy lúc khởi động lại - hãy khởi động lại máy, hoặc Hủy lịch rồi xếp hàng lại.");
		}
		if (j.State == "rolling-back" || j.State == "rolled-back")
		{
			throw new InvalidOperationException("Lần dời này đang/đã được HOÀN TÁC - KHÔNG thể chạy tiếp. Hãy bấm Hoàn tác để hoàn tất trả dữ liệu về vị trí cũ.");
		}
		if (!identityVerified)
		{
			int num = DiskPartitionManagerService.ResolveDisk(j.DiskNumber, j.DiskId, log);
			if (num != j.DiskNumber)
			{
				j.DiskNumber = num;
				j.Save(path);
			}
			DiskIdentity.Require(j.DiskId, DiskPartitionManagerService.DiskIdFor(j.DiskNumber, j.DiskId), j.DiskNumber);
		}
		VolumeLock volumeLock = null;
		try
		{
			using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(j.DiskNumber, diskSize, sector);
			byte[] layout = physicalDiskDevice.GetLayout();
			int num2 = LayoutPatcher.FindByOffset(layout, j.OldOffset, j.Length);
			bool flag = IsHiddenNow(layout, num2, j);
			if (!j.CopyDone)
			{
				if (num2 < 0)
				{
					throw new InvalidOperationException("Không thấy phân vùng nguồn ở vị trí cũ trong bảng phân vùng - KHÔNG chạy tiếp. Gửi nhật ký cho kỹ thuật viên.");
				}
				string text = LayoutPatcher.CheckNewGeometry(layout, num2, j.NewOffset, (j.NewLength > 0) ? j.NewLength : j.Length, diskSize);
				if (text.Length > 0)
				{
					throw new MoveTargetBusyException("Vùng đích của lần dời không còn trống (" + text + ") - KHÔNG chạy tiếp để tránh đè dữ liệu. Hãy bấm Hoàn tác (dữ liệu nguồn vẫn nguyên vẹn nếu chưa chép khối nào đè lên).");
				}
				Stopwatch stopwatch = Stopwatch.StartNew();
				DiskPartitionExecutor.Phase("Khóa ổ + đọc bản đồ cluster");
				(byte[], long, int)? tuple = null;
				string text2;
				if (flag)
				{
					(byte[], long, int)? tuple2 = ((allowSkip && j.BitmapSnapshot) ? BootJob.ReadSnapshot(SnapshotPath(path)) : (((byte[], long, int)?)null));
					tuple = tuple2;
					text2 = "phân vùng đang ẩn (Windows không gắn) → không cần khóa; " + (tuple2.HasValue ? "dùng ảnh bitmap đã lưu lúc bắt đầu (tổng FNV khớp) → chỉ chép cluster đang dùng" : "không có ảnh bitmap hợp lệ → chép toàn bộ vùng");
				}
				else
				{
					if (!string.IsNullOrEmpty(lockPath))
					{
						volumeLock = new VolumeLock(lockPath, allowSkip && j.ChunksDone == 0L && j.IntentChunk < 0 && lockPath.Length == 1, j.DiskNumber, j.OldOffset, j.Length);
					}
					if (volumeLock != null && volumeLock.ExtentMatches == false && j.ChunksDone == 0L && j.IntentChunk < 0 && !j.Hidden)
					{
						throw new InvalidOperationException("Ổ \"" + lockPath + "\" không phải phân vùng đang dời (" + volumeLock.ExtentNote + ") - KHÔNG dời. Hãy Đọc lại rồi xếp hàng lại. Chưa thay đổi gì.");
					}
					if (volumeLock != null && volumeLock.ExtentNote.Length > 0)
					{
						log("  ⓘ Đối chiếu volume khóa: " + volumeLock.ExtentNote);
					}
					tuple = volumeLock?.Bitmap;
					text2 = volumeLock?.BitmapNote ?? "không khóa ổ (không có ký tự) → chép toàn bộ vùng";
					if (((!tuple.HasValue && volumeLock != null && volumeLock.ExtentMatches == true) & allowSkip) && j.ChunksDone == 0L && lockPath.Length == 1)
					{
						try
						{
							FatClusterMap.Result result = FatClusterMap.Read(new OffsetDevice(physicalDiskDevice, j.OldOffset, j.Length));
							long num3 = Math.Max(67108864L, volumeLock.UsedBefore / 100);
							if (volumeLock.UsedBefore < 0 || result.UsedDataBytes + num3 < volumeLock.UsedBefore)
							{
								text2 = text2 + " | " + result.Kind + ": bản đồ báo dùng " + PartFmt.Size(result.UsedDataBytes) + " - KHÔNG ĐẠT đối chiếu với Windows (" + PartFmt.Size(volumeLock.UsedBefore) + ") → chép toàn bộ vùng";
							}
							else
							{
								tuple = (result.Bitmap, result.Clusters, result.ClusterSize);
								text2 = text2 + " | " + result.Kind + ": đang dùng " + PartFmt.Size(result.UsedDataBytes) + " (Windows báo " + PartFmt.Size(volumeLock.UsedBefore) + ", đọc thô bảng cấp phát - ĐẠT) → chỉ chép cluster đang dùng";
							}
						}
						catch (Exception ex)
						{
							text2 = text2 + " | không đọc được bản đồ FAT/exFAT (" + ex.Message + ")";
						}
					}
					if (num2 >= 0 && j.ChunksDone == 0L && j.IntentChunk < 0)
					{
						if (tuple.HasValue)
						{
							try
							{
								BootJob.WriteSnapshot(SnapshotPath(path), tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item3);
								MoveJournal.AppendProgress(path, "B 1");
								j.BitmapSnapshot = true;
							}
							catch (Exception ex2)
							{
								log("  ⚠ Không lưu được ảnh bitmap (" + ex2.Message + ") - nếu gián đoạn, chạy tiếp sẽ chép toàn bộ");
							}
						}
						j.OrigTypeHex = BootJob.Hex(LayoutPatcher.GetTypeBytes(layout, num2));
						j.HideTypeHex = BootJob.Hex(BootJob.HideType(BitConverter.ToInt32(layout, 0) == 1));
						j.Save(path);
						LayoutPatcher.SetTypeBytes(layout, num2, BootJob.FromHex(j.HideTypeHex));
						physicalDiskDevice.SetLayout(layout);
						MoveJournal.AppendProgress(path, "H 1");
						j.Hidden = true;
						log("  ✓ Đã ẨN phân vùng trong lúc dời (mất điện giữa chừng: Windows không gắn ổ đang dời dở; mã loại gốc trả lại khi xong)");
					}
				}
				log("  ⏱ Khóa ổ + bản đồ cluster: " + stopwatch.ElapsedMilliseconds + " ms · " + text2);
				log("  … Dời " + PartFmt.Size(j.Length) + " từ " + j.OldOffset / 1048576 + " MB tới " + j.NewOffset / 1048576 + " MB (khối " + j.ChunkSize / 1024 + " KB, đã xong " + j.ChunksDone + "/" + j.ChunkCount + ")");
				int last = -1;
				Func<long, int, bool> needCopy = null;
				Func<long, int, List<(int, int)>> ranges = null;
				if (tuple.HasValue)
				{
					needCopy = BlockMoveEngine.FromBitmap(tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item3);
					ranges = BlockMoveEngine.RangesFromBitmap(tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item3);
					log("  ⓘ Chỉ chép CLUSTER đang dùng (bỏ khối trống + phần trống trong khối)");
				}
				Stopwatch stopwatch2 = Stopwatch.StartNew();
				DiskPartitionExecutor.Phase("Dời dữ liệu (chép khối + đọc lại xác minh)");
				using (PhysicalDiskDevice prefetchDev = new PhysicalDiskDevice(j.DiskNumber, diskSize, sector))
				{
					using MoveJournal.ProgressWriter progressWriter = MoveJournal.OpenProgress(path);
					BlockMoveEngine.Run(physicalDiskDevice, j, (MoveJournal x) =>
					{
						x.Save(path);
					}, (double f) =>
					{
						DiskPartitionExecutor.ReportMove(j);
						int num7 = (int)(f * 100.0);
						if (num7 / 5 != last)
						{
							last = num7 / 5;
							log("    " + num7 + " %  · " + j.StatsText());
						}
					}, -1L, needCopy, progressWriter.Append, prefetchDev, ranges);
				}
				log("  ⏱ Dời dữ liệu: " + stopwatch2.Elapsed.TotalSeconds.ToString("0.0") + " s · " + j.StatsText());
				log("  ✓ Đã chép + đọc lại khớp toàn bộ dữ liệu");
			}
			Stopwatch stopwatch3 = Stopwatch.StartNew();
			DiskPartitionExecutor.Phase("Cập nhật bảng phân vùng");
			if (!j.TableUpdated)
			{
				long num4 = ((j.NewLength > 0) ? j.NewLength : j.Length);
				if (!j.MetadataOnly)
				{
					try
					{
						log("  ✓ " + BootGeometry.PatchHiddenAt(physicalDiskDevice, j.NewOffset, num4, sector));
					}
					catch (Exception ex3)
					{
						log("  ⚠ Không đồng bộ được HiddenSectors (" + ex3.Message + ") - không ảnh hưởng dữ liệu; chkdsk có thể tự sửa.");
					}
				}
				byte[] layout2 = physicalDiskDevice.GetLayout();
				int num5 = LayoutPatcher.FindByOffset(layout2, j.OldOffset, j.Length);
				int num6 = LayoutPatcher.FindByOffset(layout2, j.NewOffset, num4);
				if (num5 < 0 && num6 >= 0)
				{
					if (IsHiddenNow(layout2, num6, j) && j.OrigTypeHex.Length > 0)
					{
						LayoutPatcher.SetTypeBytes(layout2, num6, BootJob.FromHex(j.OrigTypeHex));
						physicalDiskDevice.SetLayout(layout2);
					}
					j.TableUpdated = true;
				}
				else
				{
					if (num5 < 0)
					{
						throw new InvalidOperationException("Không tìm thấy mục phân vùng cần sửa trong bảng (vị trí " + j.OldOffset + "). Dữ liệu đã nằm ở vị trí mới - gửi nhật ký cho kỹ thuật viên.");
					}
					string text3 = LayoutPatcher.CheckNewGeometry(layout2, num5, j.NewOffset, num4, diskSize);
					if (text3.Length > 0)
					{
						throw new InvalidOperationException(text3 + " Bảng phân vùng CHƯA đổi.");
					}
					LayoutPatcher.SetStart(layout2, num5, j.NewOffset);
					if (num4 != j.Length)
					{
						LayoutPatcher.SetLength(layout2, num5, num4);
					}
					if (IsHiddenNow(layout2, num5, j) && j.OrigTypeHex.Length > 0)
					{
						LayoutPatcher.SetTypeBytes(layout2, num5, BootJob.FromHex(j.OrigTypeHex));
					}
					physicalDiskDevice.SetLayout(layout2);
					j.TableUpdated = true;
				}
				j.State = "table-updated";
				j.Save(path);
				log("  ✓ Đã cập nhật vị trí phân vùng trong bảng phân vùng (GPT chính + dự phòng do Windows ghi)  ⏱ " + stopwatch3.ElapsedMilliseconds + " ms");
			}
		}
		finally
		{
			volumeLock?.Dispose();
		}
		Stopwatch stopwatch4 = Stopwatch.StartNew();
		DiskPartitionExecutor.Phase("Xác minh vị trí phân vùng sau khi dời");
		(long, long, string) tuple3 = DiskPartitionManagerService.CurrentPartition(j.DiskNumber, j.PartitionNumber);
		if (tuple3.Item1 != j.NewOffset)
		{
			try
			{
				(long, long, int) tuple4 = DiskPartitionManagerService.DiskSnapshot(j.DiskNumber).Parts.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == j.NewOffset && x.Size > 0);
				if (tuple4.Item2 > 0)
				{
					if (tuple4.Item3 != j.PartitionNumber)
					{
						log("  ⓘ Windows đã đánh số lại phân vùng: " + j.PartitionNumber + " → " + tuple4.Item3);
					}
					j.PartitionNumber = tuple4.Item3;
					tuple3 = (tuple4.Item1, tuple4.Item2, tuple3.Item3);
				}
			}
			catch (Exception ex4)
			{
				Diag.Silent("WinDiskDevice.VerifyByOffset", ex4);
			}
		}
		log("  ⏱ Xác minh vị trí sau khi dời: " + stopwatch4.ElapsedMilliseconds + " ms");
		if (tuple3.Item1 != j.NewOffset)
		{
			throw new InvalidOperationException("Sau khi dời, Windows báo vị trí " + tuple3.Item1 + " (mong đợi " + j.NewOffset + ").");
		}
		j.State = "done";
		j.Save(path);
		try
		{
			File.Delete(SnapshotPath(path));
		}
		catch (Exception ex5)
		{
			Diag.Silent("WinDiskDevice.Catch", ex5);
		}
		log("  ✓ Xác minh: phân vùng " + j.PartitionNumber + " bắt đầu tại " + j.NewOffset / 1048576 + " MB");
	}
}
