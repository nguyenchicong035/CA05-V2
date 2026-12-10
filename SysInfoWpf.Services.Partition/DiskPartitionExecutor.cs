using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class DiskPartitionExecutor
{
	private sealed class Undo
	{
		public string Text;

		public Action Do;
	}

	public static class ConvertJournal
	{
		public sealed class Entry
		{
			public int Disk;

			public string DiskId = "";

			public string To = "";

			public string Want = "";

			public string OldLayout = "";

			public string When = "";
		}

		public static string FilePath => Path.Combine(FsEditLog.Dir, "convert_pending.json");

		public static void Begin(Entry e)
		{
			Directory.CreateDirectory(FsEditLog.Dir);
			byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e));
			using FileStream fileStream = new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
			fileStream.Write(bytes, 0, bytes.Length);
			fileStream.Flush(flushToDisk: true);
		}

		public static void Done()
		{
			try
			{
				File.Delete(FilePath);
			}
			catch (Exception ex)
			{
				Diag.Silent("ConvertJournal.Done", ex);
			}
		}

		public static Entry Pending()
		{
			try
			{
				return File.Exists(FilePath) ? JsonSerializer.Deserialize<Entry>(File.ReadAllText(FilePath)) : null;
			}
			catch (Exception)
			{
				return null;
			}
		}

		public static string Resume(Action<string> log)
		{
			Entry entry = Pending() ?? throw new InvalidOperationException("Không có lần chuyển GPT ↔ MBR dang dở.");
			int num = DiskPartitionManagerService.ResolveDisk(entry.Disk, entry.DiskId, log);
			DiskIdentity.Require(entry.DiskId, DiskPartitionManagerService.DiskIdFor(num, entry.DiskId), num);
			List<LayoutEntry> want = LayoutConvert.Decode(entry.Want);
			(long, int) info = DiskPartitionManagerService.DiskInfo(num);
			using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(num, info.Item1, info.Item2))
			{
				byte[] layout = physicalDiskDevice.GetLayout();
				List<(long Offset, long Length)> have = LayoutConvert.Entries(layout);
				bool flag = BitConverter.ToInt32(layout, 0) == ((!(entry.To == "MBR")) ? 1 : 0);
				if (!flag || want.Any((LayoutEntry w) => !have.Contains((w.Offset, w.Length))))
				{
					if (have.Any(((long Offset, long Length) h) => !want.Any((LayoutEntry w) => w.Offset == h.Offset && w.Length == h.Length)))
					{
						throw new InvalidOperationException("Bảng phân vùng hiện tại có phân vùng khác kế hoạch - không tự ghi đè. Gửi nhật ký cho kỹ thuật viên.");
					}
					if (!flag)
					{
						physicalDiskDevice.CreateDisk(entry.To);
					}
					byte[] layout2 = physicalDiskDevice.GetLayout();
					if (entry.To == "MBR")
					{
						WipeGptRemnants(physicalDiskDevice, info, want, log);
					}
					uint num2 = BitConverter.ToUInt32(layout2, 8);
					if (num2 == 0)
					{
						num2 = (uint)new Random().Next(1, int.MaxValue);
					}
					physicalDiskDevice.SetLayout((entry.To == "MBR") ? LayoutConvert.BuildMbr(num2, want, info.Item2, 0L) : LayoutConvert.BuildGpt(layout2, want));
					List<(long Offset, long Length)> after = LayoutConvert.Entries(physicalDiskDevice.GetLayout());
					if (want.Any((LayoutEntry w) => !after.Contains((w.Offset, w.Length))))
					{
						throw new InvalidOperationException("Ghi lại bảng phân vùng chưa khớp kế hoạch - nhật ký vẫn giữ để thử lại.");
					}
					log("  ✓ Đã ghi lại bảng " + entry.To + " với " + want.Count + " phân vùng (giữ nguyên vị trí)");
				}
				else
				{
					log("  ✓ Bảng phân vùng đã đúng " + entry.To + " - chỉ đóng nhật ký");
				}
			}
			RestoreVolumesAfterConvert(num, want, new Dictionary<long, List<char>>(), log);
			Done();
			return "Ổ " + num + ": " + entry.To + ", " + want.Count + " phân vùng";
		}
	}

	public static bool PerfLog = Environment.GetEnvironmentVariable("HNQA_PARTITION_PERF") != "0";

	private static volatile ExecStatus _status = new ExecStatus();

	public static bool Parallel = Environment.GetEnvironmentVariable("HNQA_PARTITION_PARALLEL") != "0";

	private static int _done;

	public static ExecStatus Status => _status.Copy();

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static void BeginOp(int i, int n, string title)
	{
		_status = new ExecStatus
		{
			Op = i + 1,
			OpCount = n,
			OpsDone = Volatile.Read(in _done),
			OpTitle = title,
			Phase = "Kiểm tra lại ổ đĩa và vùng đích",
			OpStart = DateTime.Now,
			PhaseStart = DateTime.Now
		};
		PartitionLog.Line("BƯỚC " + (i + 1) + "/" + n + ": " + title);
	}

	public static void Phase(string name)
	{
		ExecStatus execStatus = _status.Copy();
		execStatus.Phase = name;
		execStatus.Determinate = false;
		execStatus.Fraction = 0.0;
		execStatus.Read = (execStatus.Written = (execStatus.Verified = (execStatus.Total = (execStatus.Chunks = (execStatus.ChunkTotal = 0L)))));
		execStatus.PhaseStart = DateTime.Now;
		_status = execStatus;
		PartitionLog.Line("  pha: " + name);
	}

	public static void ReportMove(MoveJournal j)
	{
		ExecStatus execStatus = _status.Copy();
		execStatus.Determinate = true;
		execStatus.Fraction = ((j.ChunkCount == 0L) ? 1.0 : ((double)j.ChunksDone / (double)j.ChunkCount));
		execStatus.Read = j.BytesRead;
		execStatus.Written = j.BytesWritten;
		execStatus.Verified = j.BytesVerified;
		execStatus.Total = j.Length;
		execStatus.Chunks = j.ChunksDone;
		execStatus.ChunkTotal = j.ChunkCount;
		_status = execStatus;
	}

	private static void EndOp(bool ok)
	{
		int opsDone = (ok ? Interlocked.Increment(ref _done) : Volatile.Read(in _done));
		ExecStatus execStatus = _status.Copy();
		execStatus.OpsDone = opsDone;
		execStatus.Determinate = false;
		_status = execStatus;
	}

	private static void CopyTree(string src, string dst, bool keepAcl, Action<string> log)
	{
		Directory.CreateDirectory(dst);
		int num = DiskPartitionManagerService.Run("robocopy.exe", "\"" + src.TrimEnd('\\') + "\\.\" \"" + dst.TrimEnd('\\') + "\" /E " + (keepAcl ? "/COPY:DATSO /SL" : "/COPY:DAT") + " /DCOPY:DAT /R:1 /W:1 /XJ /NFL /NDL /NP /XD \"System Volume Information\" \"$RECYCLE.BIN\"", out var _);
		if (num >= 8)
		{
			throw new InvalidOperationException("Chép tệp lỗi (robocopy mã " + num + ").");
		}
		List<string> list = DiskPartitionManagerService.VerifyTrees(src, dst, log);
		if (list.Count > 0)
		{
			throw new InvalidOperationException("Xác minh KHÔNG khớp " + list.Count + " mục (VD: " + string.Join("; ", list.Take(3)) + ").");
		}
	}

	public static bool MaybeEncrypted(char letter)
	{
		try
		{
			BitLockerState bitLockerState = DiskPartitionSafetyGuard.BitLocker(letter);
			return bitLockerState.Unknown || bitLockerState.Conversion != 0 || bitLockerState.Protection == 1;
		}
		catch (Exception)
		{
			return true;
		}
	}

	private static void CopyDiskRun(PartitionOperation op, Action<string> log)
	{
		int src = op.DiskNumber;
		int destDisk = op.DestDisk;
		if (destDisk < 0 || destDisk == src)
		{
			throw new InvalidOperationException("Chưa chọn ổ đích hợp lệ.");
		}
		DiskIdentity.Require(op.DestDiskId, DiskPartitionManagerService.DiskIdFor(destDisk, op.DestDiskId), destDisk);
		(long, int) tuple = DiskPartitionManagerService.DiskInfo(src);
		(long, int) tuple2 = DiskPartitionManagerService.DiskInfo(destDisk);
		if (tuple.Item2 != tuple2.Item2)
		{
			throw new InvalidOperationException("Ổ đích khác cỡ sector (" + tuple2.Item2 + " / " + tuple.Item2 + ") - chép cấp khối không an toàn. Chưa thay đổi gì.");
		}
		DiskLayout diskLayout = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == src);
		string[] array = (op.Value ?? "").Split('|');
		bool osOnly = array[0] == "os";
		bool flag = array.Contains("plain");
		List<PartInfo> list = (from p in diskLayout.Parts
			where p.Kind != PartKind.Unallocated && (!osOnly || p.Kind != PartKind.Data)
			orderby p.Offset
			select p).ToList();
		List<string> list2 = (from p in list
			where p.Letter != '\0' && MaybeEncrypted(p.Letter)
			select p.Letter + ":").ToList();
		if (list2.Count > 0 && !flag)
		{
			throw new InvalidOperationException(string.Join(", ", list2) + " đang bật BitLocker - bản sao sẽ KHÔNG được mã hóa. Hãy xếp lại thao tác và xác nhận trong hộp thoại Sao chép ổ. Chưa thay đổi gì.");
		}
		if (list2.Count > 0)
		{
			log("  ⚠ " + string.Join(", ", list2) + " có BitLocker: bản sao KHÔNG được mã hóa (người dùng đã xác nhận)");
		}
		long num = list.Max((PartInfo p) => p.End) + 1048576;
		if (tuple2.Item1 < num)
		{
			throw new InvalidOperationException("Ổ đích nhỏ hơn cần thiết (" + PartFmt.Size(num) + "). Chưa thay đổi gì.");
		}
		byte[] layout;
		using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(src, tuple.Item1, tuple.Item2))
		{
			layout = physicalDiskDevice.GetLayout();
		}
		List<string> list3 = new List<string>();
		try
		{
			log("  … Gỡ sạch bảng phân vùng ổ đích " + destDisk);
			DiskPartitionManagerService.DeleteAll(destDisk);
			using (PhysicalDiskDevice physicalDiskDevice2 = new PhysicalDiskDevice(destDisk, tuple2.Item1, tuple2.Item2))
			{
				byte[] array2 = new byte[4194304];
				byte[] array3 = new byte[array2.Length];
				foreach (PartInfo item in list)
				{
					PhysicalDiskDevice physicalDiskDevice3;
					long num2;
					if (item.Letter != '\0')
					{
						(int, string, string) tuple3 = DiskPartitionManagerService.RunPs("$r = ([WMICLASS]'root\\cimv2:Win32_ShadowCopy').Create('" + item.Letter + ":\\','ClientAccessible'); if ($r.ReturnValue -ne 0) { throw ('VSS loi ' + $r.ReturnValue) }; $s = Get-CimInstance Win32_ShadowCopy | Where-Object { $_.ID -eq $r.ShadowID }; Write-Output ($s.ID + '|' + $s.DeviceObject)");
						if (tuple3.Item1 != 0 || !tuple3.Item2.Contains("|"))
						{
							throw new InvalidOperationException("Không tạo được bản chụp VSS cho " + item.Letter + ": " + tuple3.Item3);
						}
						string[] array4 = tuple3.Item2.Trim().Split('|');
						list3.Add(array4[0]);
						physicalDiskDevice3 = new PhysicalDiskDevice(array4[1], tuple.Item2, write: false);
						num2 = 0L;
						log("  ✓ Bản chụp VSS " + item.Letter + ": (Windows vẫn chạy bình thường)");
					}
					else
					{
						physicalDiskDevice3 = new PhysicalDiskDevice(src, tuple.Item1, tuple.Item2);
						num2 = item.Offset;
					}
					using (physicalDiskDevice3)
					{
						long num3 = Math.Min(item.Size, (physicalDiskDevice3.Length == long.MaxValue) ? item.Size : physicalDiskDevice3.Length);
						num3 = num3 / tuple.Item2 * tuple.Item2;
						int num4 = -1;
						for (long num5 = 0L; num5 < num3; num5 += array2.Length)
						{
							int num6 = (int)Math.Min(array2.Length, num3 - num5);
							physicalDiskDevice3.Read(num2 + num5, array2, num6);
							physicalDiskDevice2.Write(item.Offset + num5, array2, num6);
							physicalDiskDevice2.Read(item.Offset + num5, array3, num6);
							for (int num7 = 0; num7 < num6; num7++)
							{
								if (array3[num7] != array2[num7])
								{
									throw new IOException("Đọc lại ổ đích không khớp tại byte " + (item.Offset + num5 + num7));
								}
							}
							int num8 = (int)(num5 * 100 / Math.Max(1L, num3));
							if (num8 / 10 != num4)
							{
								num4 = num8 / 10;
								log("    " + item.Title + " " + num8 + " %");
							}
						}
						physicalDiskDevice2.Flush();
					}
					log("  ✓ Đã chép + đọc lại khớp " + item.Title + " (" + PartFmt.Size(item.Size) + ")");
				}
				string style = diskLayout.Style;
				physicalDiskDevice2.CreateDisk(style);
				byte[] layout2 = physicalDiskDevice2.GetLayout();
				int num9 = BitConverter.ToInt32(layout, 4);
				HashSet<long> hashSet = new HashSet<long>(list.Select((PartInfo p) => p.Offset));
				List<int> list4 = new List<int>();
				for (int num10 = 0; num10 < num9; num10++)
				{
					int num11 = 48 + num10 * 144;
					if (BitConverter.ToInt64(layout, num11 + 16) > 0 && hashSet.Contains(BitConverter.ToInt64(layout, num11 + 8)))
					{
						list4.Add(num11);
					}
				}
				int num12 = ((style == "MBR") ? 4 : Math.Max(1, list4.Count));
				byte[] array5 = new byte[48 + num12 * 144];
				Array.Copy(layout2, 0, array5, 0, 48);
				BitConverter.GetBytes(num12).CopyTo(array5, 4);
				for (int num13 = 0; num13 < num12; num13++)
				{
					int num14 = 48 + num13 * 144;
					if (num13 < list4.Count)
					{
						Array.Copy(layout, list4[num13], array5, num14, 144);
					}
					else
					{
						BitConverter.GetBytes((!(style == "MBR")) ? 1 : 0).CopyTo(array5, num14);
					}
					BitConverter.GetBytes(num13 + 1).CopyTo(array5, num14 + 24);
					array5[num14 + 28] = 1;
					if (style == "GPT" && num13 < list4.Count)
					{
						Guid.NewGuid().ToByteArray().CopyTo(array5, num14 + 48);
					}
				}
				physicalDiskDevice2.SetLayout(array5);
				List<(long, long)> list5 = LayoutConvert.Entries(physicalDiskDevice2.GetLayout());
				foreach (PartInfo item2 in list)
				{
					if (!list5.Contains((item2.Offset, item2.Size)))
					{
						throw new InvalidOperationException("Bảng phân vùng ổ đích thiếu phân vùng tại " + item2.Offset);
					}
				}
				log("  ✓ Đã dựng bảng phân vùng ổ đích (" + style + ", " + list.Count + " phân vùng, GUID mới)");
			}
			if (list.Any((PartInfo p) => p.Kind == PartKind.Os))
			{
				PartInfo partInfo = list.First((PartInfo p) => p.Kind == PartKind.Os);
				PartInfo partInfo2 = list.FirstOrDefault((PartInfo p) => p.Kind == PartKind.Esp);
				string text = "$o = Get-Partition -DiskNumber " + destDisk + " | Where-Object { $_.Offset -eq " + partInfo.Offset + " }; $o | Add-PartitionAccessPath -AssignDriveLetter; $o = Get-Partition -DiskNumber " + destDisk + " | Where-Object { $_.Offset -eq " + partInfo.Offset + " }; ";
				if (partInfo2 != null)
				{
					text = text + "$e = Get-Partition -DiskNumber " + destDisk + " | Where-Object { $_.Offset -eq " + partInfo2.Offset + " }; $e | Add-PartitionAccessPath -AssignDriveLetter; $e = Get-Partition -DiskNumber " + destDisk + " | Where-Object { $_.Offset -eq " + partInfo2.Offset + " }; ";
				}
				text = text + "Write-Output ([string]$o.DriveLetter + '|' + " + ((partInfo2 != null) ? "[string]$e.DriveLetter" : "''") + ")";
				(int Code, string Out, string Err) tuple4 = DiskPartitionManagerService.RunPs(text, 120000);
				string[] array6 = tuple4.Out.Trim().Split('|');
				if (tuple4.Code == 0 && array6.Length >= 1 && array6[0].Length == 1)
				{
					string args = array6[0] + ":\\Windows" + ((array6.Length > 1 && array6[1].Length == 1) ? (" /s " + array6[1] + ": /f " + ((diskLayout.Style == "GPT") ? "UEFI" : "BIOS")) : "");
					int num15 = DiskPartitionManagerService.Run("bcdboot.exe", args, out var output);
					log((num15 == 0) ? "  ✓ bcdboot: ổ mới đã có cấu hình khởi động riêng" : ("  ⚠ bcdboot lỗi (mã " + num15 + "): " + LastLines(output) + " - dùng \"Dựng lại khởi động\" sau khi boot bằng ổ mới"));
					DiskPartitionManagerService.RunPs("Get-Partition -DiskNumber " + destDisk + " | Where-Object { $_.DriveLetter } | ForEach-Object { Remove-PartitionAccessPath -DiskNumber " + destDisk + " -PartitionNumber $_.PartitionNumber -AccessPath ($_.DriveLetter + ':\\') }", 60000);
				}
				else
				{
					log("  ⚠ Không gán được ký tự tạm cho ổ đích để chạy bcdboot - chạy \"Dựng lại khởi động\" sau.");
				}
			}
		}
		finally
		{
			foreach (string item3 in list3)
			{
				DiskPartitionManagerService.RunPs("Get-CimInstance Win32_ShadowCopy | Where-Object { $_.ID -eq '" + item3 + "' } | Remove-CimInstance", 120000);
			}
		}
		log("  ✓ " + (osOnly ? "Đã chuyển Windows sang ổ " : "Đã sao chép ổ sang ổ ") + destDisk + ". Rút ổ cũ hoặc chọn ổ mới trong BIOS để khởi động thử.");
	}

	private static string LastLines(string s)
	{
		string[] array = (s ?? "").Trim().Split('\n');
		return string.Join(" ", array.Skip(Math.Max(0, array.Length - 3))).Trim();
	}

	public static string MergeFolderName(string s)
	{
		return PartitionLabels.MergeFolderName(s);
	}

	private static void RepairCopy(PartitionOperation op, int dstDisk, (long Size, int Sector) info, (long Size, int Sector) dinfo, Action<string> log)
	{
		List<VolumeLock> list = new List<VolumeLock>();
		try
		{
			if (op.OldLetter != '\0')
			{
				list.Add(new VolumeLock(op.OldLetter.ToString()));
			}
			string text = (OperatingSystem.IsWindows() ? NativeLayout.VolumeAt(dstDisk, op.CreateOffset) : null);
			if (!string.IsNullOrEmpty(text))
			{
				list.Add(new VolumeLock(text));
			}
			using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(op.DiskNumber, info.Size, info.Sector);
			using PhysicalDiskDevice physicalDiskDevice2 = ((dstDisk == op.DiskNumber) ? null : new PhysicalDiskDevice(dstDisk, dinfo.Size, dinfo.Sector));
			PhysicalDiskDevice physicalDiskDevice3 = physicalDiskDevice2 ?? physicalDiskDevice;
			byte[] array = new byte[33554432];
			byte[] array2 = new byte[array.Length];
			int num = 0;
			for (long num2 = 0L; num2 < op.OldSize; num2 += array.Length)
			{
				int num3 = (int)Math.Min(array.Length, op.OldSize - num2);
				physicalDiskDevice.Read(op.SourceOffset + num2, array, num3);
				physicalDiskDevice3.Read(op.CreateOffset + num2, array2, num3);
				if (!((ReadOnlySpan<byte>)array.AsSpan(0, num3)).SequenceEqual((ReadOnlySpan<byte>)array2.AsSpan(0, num3)))
				{
					physicalDiskDevice3.Write(op.CreateOffset + num2, array, num3);
					num++;
				}
			}
			physicalDiskDevice3.Flush();
			if (BlockMoveEngine.Hash(physicalDiskDevice, op.SourceOffset, op.OldSize) != BlockMoveEngine.Hash(physicalDiskDevice3, op.CreateOffset, op.OldSize))
			{
				throw new InvalidOperationException("Bản chép KHÔNG khớp SHA-256 sau khi tạo mục phân vùng - hãy xóa phân vùng bản sao (nguồn nguyên vẹn).");
			}
			log("  ✓ Đã chép lại " + num + " khối bị Windows xóa khi tạo mục phân vùng · SHA-256 khớp");
			try
			{
				log("  ✓ " + BootGeometry.PatchHiddenAt(physicalDiskDevice3, op.CreateOffset, op.OldSize, dinfo.Sector));
			}
			catch (Exception ex)
			{
				log("  ⚠ Chưa sửa được HiddenSectors bản sao: " + ex.Message);
			}
		}
		finally
		{
			foreach (VolumeLock item in list)
			{
				item.Dispose();
			}
		}
	}

	private static void RestoreVolumesAfterConvert(int disk, List<LayoutEntry> want, Dictionary<long, List<char>> oldLetters, Action<string> log)
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		List<(long, char)> list = new List<(long, char)>();
		StringBuilder stringBuilder = new StringBuilder("select disk " + disk + "\r\n");
		int num = 0;
		for (int i = 0; i < want.Count; i++)
		{
			if (!oldLetters.TryGetValue(want[i].Offset, out var value) || value.Count == 0)
			{
				continue;
			}
			list.Add((want[i].Offset, value[0]));
			if (Directory.Exists(value[0] + ":\\"))
			{
				continue;
			}
			string text = NativeDisk.WaitVolume(disk, want[i].Offset, 4000);
			if (text != null)
			{
				DiskPartitionManagerService.BringVolumeOnline(text);
				List<char> list2 = NativeDisk.LettersOf(text);
				if ((list2 != null && list2.Contains(char.ToUpperInvariant(value[0]))) || NativeDisk.MountLetter(text, value[0]))
				{
					continue;
				}
			}
			stringBuilder.Append("select partition ").Append(i + 1).Append("\r\nonline volume noerr\r\nassign letter=")
				.Append(value[0])
				.Append(" noerr\r\n");
			num++;
		}
		stringBuilder.Append("exit\r\n");
		if (num > 0)
		{
			DiskPartitionManagerService.RefreshStorageCache();
			try
			{
				DiskPartitionManagerService.DiskPartScript(stringBuilder.ToString());
			}
			catch (Exception ex)
			{
				log("  ⚠ diskpart (đưa volume về Online / gắn ký tự): " + ex.Message);
			}
			DiskPartitionManagerService.RefreshStorageCache();
		}
		foreach (var item3 in list)
		{
			long item = item3.Item1;
			char item2 = item3.Item2;
			bool flag = false;
			for (int j = 0; j < 12; j++)
			{
				if (flag)
				{
					break;
				}
				flag = Directory.Exists(item2 + ":\\");
				if (!flag)
				{
					Thread.Sleep(250);
				}
			}
			log(flag ? ("  ✓ Phân vùng tại " + item / 1048576 + " MB: Online, gắn lại " + item2 + ":") : ("  ⚠ Chưa gắn lại được " + item2 + ": cho phân vùng tại " + item / 1048576 + " MB - gán ký tự trong Disk Management (dữ liệu vẫn nguyên)"));
		}
	}

	private static void WipeGptRemnants(PhysicalDiskDevice dev, (long Size, int Sector) info, List<LayoutEntry> want, Action<string> log)
	{
		int num = Math.Max(512, info.Sector);
		long num2 = 34L * (long)num;
		long num3 = (info.Size / num - 33) * num;
		long num4 = ((want.Count > 0) ? want.Min((LayoutEntry w) => w.Offset) : long.MaxValue);
		long num5 = ((want.Count > 0) ? want.Max((LayoutEntry w) => w.Offset + w.Length) : 0);
		if (num4 >= num2)
		{
			byte[] array = new byte[num2 - num];
			dev.Write(num, array, array.Length);
		}
		else
		{
			log("  ⚠ Phân vùng đầu nằm trong vùng GPT cũ - không xóa tiêu đề GPT chính");
		}
		if (num5 <= num3)
		{
			byte[] array2 = new byte[info.Size - num3];
			dev.Write(num3, array2, array2.Length);
		}
		else
		{
			log("  ⚠ Phân vùng cuối chạm vùng GPT dự phòng - không xóa GPT dự phòng");
		}
		dev.Flush();
	}

	private static bool PrepareBitLocker(char letter, Action<string> log, out bool resume)
	{
		resume = false;
		if (letter == '\0')
		{
			return false;
		}
		BitLockerState bitLockerState = DiskPartitionSafetyGuard.BitLocker(letter);
		if (bitLockerState.Unknown && !bitLockerState.Locked && bitLockerState.Conversion < 2)
		{
			log("  ⚠ Không xác định được trạng thái BitLocker của " + letter + ": → coi như ổ mã hóa: chép toàn bộ vùng (không bỏ khối trống)");
			return true;
		}
		if (bitLockerState.Conversion <= 0 && bitLockerState.Protection <= 0 && !bitLockerState.Locked)
		{
			return false;
		}
		resume = true;
		if (bitLockerState.Locked)
		{
			throw new InvalidOperationException("Ổ " + letter + ": đang KHÓA BitLocker - mở khóa trước (Quản lý BitLocker). Chưa thay đổi gì.");
		}
		if (bitLockerState.Conversion >= 2)
		{
			throw new InvalidOperationException("Ổ " + letter + ": đang mã hóa / giải mã dở - chờ BitLocker xong rồi thử lại. Chưa thay đổi gì.");
		}
		if (bitLockerState.Protection == 1)
		{
			(int, string, string) tuple = DiskPartitionManagerService.RunPs("Suspend-BitLocker -MountPoint '" + letter + ":' -RebootCount 0 | Out-Null", 120000);
			if (tuple.Item1 != 0)
			{
				throw new InvalidOperationException("Không tạm dừng được bảo vệ BitLocker trên " + letter + ": " + tuple.Item3);
			}
			log("  ✓ Đã tạm dừng bảo vệ BitLocker trên " + letter + ": (sẽ bật lại sau thao tác)");
		}
		return true;
	}

	private static void ResumeBitLocker(char letter, Action<string> log)
	{
		(int, string, string) tuple = DiskPartitionManagerService.RunPs("Resume-BitLocker -MountPoint '" + letter + ":' | Out-Null", 120000);
		log((tuple.Item1 == 0) ? ("  ✓ Đã bật lại bảo vệ BitLocker trên " + letter + ":") : ("  ⚠ Chưa bật lại được bảo vệ BitLocker trên " + letter + ": - mở Quản lý BitLocker → Tiếp tục bảo vệ. (" + tuple.Item3 + ")"));
	}

	private static void RefuseBitLocker(char letter)
	{
		if (letter != 0)
		{
			BitLockerState bitLockerState = DiskPartitionSafetyGuard.BitLocker(letter);
			if (bitLockerState.Unknown && !bitLockerState.Locked && bitLockerState.Protection != 1 && bitLockerState.Conversion <= 0)
			{
				throw new InvalidOperationException("Ổ " + letter + ": không xác định được trạng thái BitLocker (WMI không trả lời) - coi như ổ mã hóa, không làm thao tác này. Kiểm tra lại BitLocker (manage-bde -status) rồi thử lại. Chưa thay đổi gì.");
			}
			if (bitLockerState.MaybeEncrypted)
			{
				throw new InvalidOperationException("Ổ " + letter + ": đang dùng BitLocker - phần mềm không dời / chép cấp khối ổ mã hóa. Hãy tắt BitLocker (Control Panel → BitLocker → Turn off, chờ giải mã xong) rồi thử lại. Chưa thay đổi gì.");
			}
		}
	}

	private static bool WinReEnabled()
	{
		try
		{
			DiskPartitionManagerService.Run("reagentc.exe", "/info", out var output);
			return Regex.IsMatch(output ?? "", "(Windows RE status|Trạng thái Windows RE)\\s*:\\s*(Enabled|Đã bật)", RegexOptions.IgnoreCase);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool Run(IList<PartitionOperation> ops, Action<string> log, CancellationToken ct)
	{
		if (PartitionMover.Blocked())
		{
			log("⛔ Có lần dời phân vùng dở dang hoặc nhật ký hỏng - mở trang Chia ổ để Chạy tiếp / Hoàn tác trước. Chưa thay đổi gì.");
			return false;
		}
		if (ConvertJournal.Pending() != null)
		{
			log("⛔ Lần chuyển GPT ↔ MBR trước bị gián đoạn - mở trang Chia ổ → \"Ghi lại bảng phân vùng\" trước. Chưa thay đổi gì.");
			return false;
		}
		string batch = Guid.NewGuid().ToString("N").Substring(0, 8);
		DiskPartitionJournal.Write(batch, "BEGIN", ops.Count + " thao tác: " + string.Join(" ; ", ops.Select((PartitionOperation o) => o.Description)));
		List<List<int>> list = (Parallel ? OperationPlanner.ParallelGroups(ops) : null);
		_done = 0;
		bool flag;
		if (list == null)
		{
			flag = RunGroup(ops, Enumerable.Range(0, ops.Count).ToList(), log, ct, batch, parallel: false);
		}
		else
		{
			object gate = new object();
			Action<string> safe = (string l) =>
			{
				lock (gate)
				{
					log(l);
				}
			};
			safe("⇉ Chạy song song " + list.Count + " ổ: " + string.Join(" · ", list.Select((List<int> g) => "Ổ " + ops[g[0]].DiskNumber + " (" + g.Count + " bước)")));
			Task[] array;
			Task[] source = (array = list.Select((List<int> g) => Task.Run(() => RunGroup(ops, g, safe, ct, batch, parallel: true))).ToArray());
			Task.WaitAll((ReadOnlySpan<Task>)array);
			flag = ((IEnumerable<Task<bool>>)source).All((Task<bool> t) => t.Result);
		}
		DiskPartitionJournal.Write(batch, "END", flag ? "Hoàn tất" : "Kết thúc có lỗi (đã hoàn tác những gì hoàn tác được)");
		return flag;
	}

	private static bool RunGroup(IList<PartitionOperation> ops, List<int> idx, Action<string> log, CancellationToken ct, string batch, bool parallel)
	{
		Stack<Undo> stack = new Stack<Undo>();
		Dictionary<(int, int), (long, long)> dictionary = new Dictionary<(int, int), (long, long)>();
		Dictionary<(int, int), int> dictionary2 = new Dictionary<(int, int), int>();
		for (int i = 0; i < idx.Count; i++)
		{
			int num = idx[i];
			PartitionOperation op = ops[num];
			if (ct.IsCancellationRequested)
			{
				log("⏹ Đã dừng trước bước " + (num + 1) + ".");
				return false;
			}
			int partitionNumber = op.PartitionNumber;
			if (op.PartitionNumber > 0 && dictionary2.TryGetValue((op.DiskNumber, op.PartitionNumber), out var value))
			{
				log("  ⓘ Windows đã đánh số lại phân vùng: " + op.PartitionNumber + " → " + value + " (sau bước trước trong lần áp dụng này)");
				op.PartitionNumber = value;
			}
			if (op.PartitionNumber > 0 && dictionary.TryGetValue((op.DiskNumber, partitionNumber), out var value2) && (value2.Item1 != op.SourceOffset || Math.Abs(value2.Item2 - op.OldSize) > 1048576))
			{
				log("  ⓘ Phân vùng " + op.PartitionNumber + " đã được bước trước trong lần áp dụng này đổi vị trí / kích thước → đối chiếu theo giá trị mới (" + value2.Item1 / 1048576 + " MB, " + PartFmt.Size(value2.Item2) + ")");
				op.SourceOffset = value2.Item1;
				op.OldSize = value2.Item2;
			}
			BeginOp(num, ops.Count, op.Description);
			log("▶ Bước " + (num + 1) + "/" + ops.Count + ": " + op.Description);
			DiskPartitionJournal.Write(batch, "STEP", "op " + op.Id + " · ổ " + op.DiskNumber + " [" + op.DiskUniqueId + "] · phân vùng " + op.PartitionNumber + " @" + op.SourceOffset + " · " + op.Description);
			Stack<Undo> stack2 = new Stack<Undo>();
			Stopwatch stopwatch = Stopwatch.StartNew();
			Action<string> outerLog = log;
			string opId = op.Id;
			Action<string> log2 = (PerfLog ? ((Action<string>)((string line) =>
			{
				outerLog("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "][" + opId + "] " + line);
			})) : log);
			try
			{
				Execute(op, stack2, log2, ct);
				EndOp(ok: true);
				if (op.PartitionNumber > 0 && (op.Kind == OpKind.Resize || op.Kind == OpKind.Split || op.Kind == OpKind.Move || op.Kind == OpKind.Merge || op.Kind == OpKind.ExtendPastRecovery))
				{
					try
					{
						(string, long, int, List<(long, long, int)>) tuple = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber);
						(long, long, int) tuple2 = ((op.Kind == OpKind.Move && op.CreateOffset > 0) ? tuple.Item4.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == op.CreateOffset && x.Size > 0) : tuple.Item4.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Number == op.PartitionNumber && x.Size > 0));
						if (tuple2.Item2 > 0)
						{
							dictionary[(op.DiskNumber, partitionNumber)] = (tuple2.Item1, tuple2.Item2);
							if (tuple2.Item3 > 0 && tuple2.Item3 != partitionNumber)
							{
								dictionary2[(op.DiskNumber, partitionNumber)] = tuple2.Item3;
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("DiskPartitionExecutor.Track", ex);
					}
				}
				log("  ⏱ Tổng bước " + (num + 1) + ": " + stopwatch.Elapsed.TotalSeconds.ToString("0.0") + " s");
				foreach (Undo item in stack2.Reverse())
				{
					stack.Push(item);
				}
				if (op.Irreversible)
				{
					stack.Clear();
				}
				DiskPartitionJournal.Write(batch, "DONE", op.Description);
				log(parallel ? ("✔ Xong bước " + (num + 1) + ".") : "✔ Xong.");
			}
			catch (Exception ex2)
			{
				PartitionLog.Line("LỖI bước " + (num + 1) + " (" + op.Kind.ToString() + ", op " + op.Id + "): " + ex2);
				EndOp(ok: false);
				Diag.Log("Partition", "Warn", "Bước lỗi: " + op.Description + " - " + Diag.Reason(ex2), ex2);
				DiskPartitionJournal.Write(batch, "FAIL", op.Description + " - " + ex2.Message);
				log(parallel ? ("✖ Lỗi bước " + (num + 1) + ": " + ex2.Message) : ("✖ Lỗi: " + ex2.Message));
				for (int num2 = i + 1; (num2 < idx.Count) & parallel; num2++)
				{
					log("– Bỏ qua bước " + (idx[num2] + 1) + " (cùng ổ với bước lỗi)");
				}
				log("↺ Đang hoàn tác để đưa ổ về như ban đầu...");
				RollbackLayout(stack2, batch, log);
				if (PartitionMover.Blocked() && stack.Count > 0)
				{
					log("  ⚠ Còn lần dời phân vùng chưa khép - GIỮ NGUYÊN các bước trước (" + stack.Count + " lệnh hoàn tác chưa chạy) để Chạy tiếp / Hoàn tác an toàn ở banner đỏ.");
				}
				else
				{
					RollbackLayout(stack, batch, log);
				}
				return false;
			}
		}
		return true;
	}

	private static void RollbackLayout(Stack<Undo> st, string batch, Action<string> log)
	{
		while (st.Count > 0)
		{
			Undo undo = st.Pop();
			try
			{
				undo.Do();
				DiskPartitionJournal.Write(batch, "UNDO", undo.Text);
				log("  ↺ " + undo.Text + " - xong");
			}
			catch (Exception ex)
			{
				DiskPartitionJournal.Write(batch, "FAIL", "Hoàn tác lỗi: " + undo.Text + " - " + ex.Message);
				log("  ✖ Hoàn tác lỗi: " + undo.Text + " - " + ex.Message + " (dữ liệu KHÔNG bị xóa; mở Disk Management của Windows để mở rộng lại phân vùng)");
			}
		}
	}

	private static void Verify(PartitionOperation op, Action<string> log = null)
	{
		(string, long, int, List<(long, long, int)>) tuple = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber);
		if (!DiskIdentity.Same(op.DiskUniqueId, DiskPartitionManagerService.IdSameScheme(op.DiskNumber, op.DiskUniqueId, tuple.Item1)))
		{
			int num = DiskPartitionManagerService.FindDiskByIdentity(op.DiskUniqueId);
			if (num >= 0 && num != op.DiskNumber)
			{
				log?.Invoke("  ⓘ Windows đã đổi số thứ tự ổ: ổ lúc xếp hàng là \"Ổ " + op.DiskNumber + "\", nay là \"Ổ " + num + "\" (khớp số sê-ri) → thao tác trên đúng ổ đó");
				op.DiskNumber = num;
				tuple = DiskPartitionManagerService.DiskSnapshot(num);
			}
		}
		DiskIdentity.Require(op.DiskUniqueId, DiskPartitionManagerService.IdSameScheme(op.DiskNumber, op.DiskUniqueId, tuple.Item1), op.DiskNumber);
		if (op.IsDiskOp)
		{
			return;
		}
		List<(long, long, int)> item = tuple.Item4;
		long item2 = tuple.Item2;
		if (op.Kind == OpKind.Create)
		{
			string text = OperationPlanner.CheckDestination(item, item2, op.CreateOffset, op.CreateSize, int.MinValue);
			if (text.Length <= 0)
			{
				return;
			}
			throw new InvalidOperationException(text + " Chưa thay đổi gì - hãy Đọc lại.");
		}
		(long, long, int) tuple2 = item.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Number == op.PartitionNumber);
		if (op.SourceOffset > 0 && (tuple2.Item2 <= 0 || tuple2.Item1 != op.SourceOffset))
		{
			(long, long, int) tuple3 = item.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == op.SourceOffset && x.Size > 0 && (op.OldSize <= 0 || Math.Abs(x.Size - op.OldSize) <= 1048576));
			if (tuple3.Item2 > 0 && tuple3.Item3 > 0)
			{
				log?.Invoke("  ⓘ Windows đã đánh số lại phân vùng: " + op.PartitionNumber + " → " + tuple3.Item3 + " (khớp vị trí + kích thước lúc xếp hàng)");
				op.PartitionNumber = tuple3.Item3;
				tuple2 = tuple3;
			}
		}
		if (tuple2.Item2 <= 0)
		{
			throw new InvalidOperationException("Không còn phân vùng " + op.PartitionNumber + " trên ổ " + op.DiskNumber + ". Chưa thay đổi gì - hãy Đọc lại.");
		}
		if (op.SourceOffset > 0 && tuple2.Item1 != op.SourceOffset)
		{
			throw new InvalidOperationException("Vị trí phân vùng " + op.PartitionNumber + " đã khác lúc xếp hàng. Chưa thay đổi gì - hãy Đọc lại.");
		}
		if (op.OldSize > 0 && Math.Abs(tuple2.Item2 - op.OldSize) > 1048576)
		{
			throw new InvalidOperationException("Kích thước phân vùng " + op.PartitionNumber + " đã khác lúc xếp hàng (" + PartFmt.Size(tuple2.Item2) + " thay vì " + PartFmt.Size(op.OldSize) + "). Chưa thay đổi gì - hãy Đọc lại.");
		}
		if (op.OldLetter != '\0' && OperatingSystem.IsWindows())
		{
			List<char> list = NativeDisk.LettersOf(NativeLayout.VolumeAt(op.DiskNumber, tuple2.Item1));
			if (list != null && !list.Contains(char.ToUpperInvariant(op.OldLetter)))
			{
				throw new InvalidOperationException(LanguageManager.IsEnglish ? ("Drive letter " + op.OldLetter + ": no longer belongs to partition " + op.PartitionNumber + " on disk " + op.DiskNumber + ". Nothing was changed - please Reload.") : ("Ký tự " + op.OldLetter + ": không còn thuộc phân vùng " + op.PartitionNumber + " trên ổ " + op.DiskNumber + ". Chưa thay đổi gì - hãy Đọc lại."));
			}
		}
		if (op.Kind == OpKind.Move)
		{
			long size = ((op.ShrinksLeft || (op.LeftGrow && op.NewSize > 0)) ? op.NewSize : tuple2.Item2);
			string text2 = OperationPlanner.CheckDestination(item, item2, op.CreateOffset, size, op.PartitionNumber);
			if (text2.Length > 0)
			{
				throw new InvalidOperationException(text2 + " Chưa thay đổi gì.");
			}
		}
		if (op.Kind != OpKind.CopyPartition)
		{
			return;
		}
		List<(long, long, int)> parts = item;
		long diskSize = item2;
		if (op.DestDisk >= 0 && op.DestDisk != op.DiskNumber)
		{
			if (!DiskIdentity.Same(op.DestDiskId, DiskPartitionManagerService.DiskIdFor(op.DestDisk, op.DestDiskId)))
			{
				int num2 = DiskPartitionManagerService.FindDiskByIdentity(op.DestDiskId);
				if (num2 >= 0 && num2 != op.DestDisk)
				{
					log?.Invoke("  ⓘ Ổ đích đổi số thứ tự " + op.DestDisk + " → " + num2 + " (khớp số sê-ri)");
					op.DestDisk = num2;
				}
			}
			DiskIdentity.Require(op.DestDiskId, DiskPartitionManagerService.DiskIdFor(op.DestDisk, op.DestDiskId), op.DestDisk);
			parts = DiskPartitionManagerService.PartitionList(op.DestDisk);
			diskSize = DiskPartitionManagerService.DiskInfo(op.DestDisk).Size;
		}
		string text3 = OperationPlanner.CheckDestination(parts, diskSize, op.CreateOffset, (op.NewSize > 0) ? op.NewSize : tuple2.Item2, int.MinValue);
		if (text3.Length <= 0)
		{
			return;
		}
		throw new InvalidOperationException(text3 + " Chưa thay đổi gì.");
	}

	private static void Retry(string what, Action act, Func<bool> done, Action<string> log, int attempts = 3)
	{
		int num = 1;
		while (true)
		{
			try
			{
				act();
				break;
			}
			catch (Exception ex)
			{
				bool flag = false;
				try
				{
					flag = done?.Invoke() ?? false;
				}
				catch (Exception ex2)
				{
					Diag.Silent("DiskPartitionExecutor.Catch", ex2);
				}
				if (flag)
				{
					log("  ⓘ Windows báo lỗi khi " + what + " nhưng kiểm tra lại thấy đã xong (" + ex.Message + ")");
					break;
				}
				if (num >= attempts)
				{
					throw;
				}
				log("  ⚠ Lần " + num + " " + what + " lỗi: " + ex.Message + " → thử lại sau " + (1.5 * (double)num).ToString("0.0") + " s");
				Thread.Sleep(1500 * num);
				DiskPartitionManagerService.RefreshStorageCache();
			}
			num++;
		}
	}

	private static void ShrinkSafely(PartitionOperation op, Action<string> log)
	{
		char L = op.OldLetter;
		bool flag = false;
		List<string> list = new List<string>();
		try
		{
			bool flag2 = false;
			if (L != '\0')
			{
				Phase("Kiểm tra bản đồ cluster sau mốc thu nhỏ (FSCTL_GET_VOLUME_BITMAP)");
				long num = NativeDisk.UsedBeyond(L, op.NewSize);
				if (num == 0L)
				{
					flag2 = true;
					log("  ⓘ Sau mốc " + PartFmt.Size(op.NewSize) + " không có dữ liệu → thu nhỏ ngay");
				}
				else if (num > 0)
				{
					Phase("Dời có mục tiêu phần dữ liệu nằm sau mốc (FSCTL_MOVE_FILE)");
					string text = NativeDisk.Relocate(L, op.NewSize, log, list);
					if (text.Length == 0)
					{
						flag2 = true;
					}
					else
					{
						log("  ⓘ Chưa dời hết: " + text);
						if (OnlyNtfsMetadata(list))
						{
							string text2 = NtfsRightShrinkOffline(op, log);
							if (text2.Length == 0)
							{
								return;
							}
							log("  ⓘ Không thu nhỏ ngoại tuyến được (" + text2 + ") → cách của Windows");
						}
					}
				}
			}
			if (flag2)
			{
				try
				{
					Phase("Thu nhỏ phân vùng (Resize-Partition)");
					DiskPartitionManagerService.ResizeTo(op.DiskNumber, op.PartitionNumber, op.NewSize, L, log);
					return;
				}
				catch (Exception ex)
				{
					log("  ⓘ Windows chưa cho thu nhỏ theo đường nhanh (" + ex.Message + ") → hỏi giới hạn + giải phóng chỗ");
				}
			}
			Phase("Hỏi giới hạn thu nhỏ của Windows (Get-PartitionSupportedSize)");
			long item = DiskPartitionManagerService.SupportedSize(op.DiskNumber, op.PartitionNumber).Min;
			if (op.NewSize < item && L != '\0')
			{
				log("  ⓘ Windows hiện chỉ cho thu nhỏ tới " + PartFmt.Size(item) + " - đang giải phóng chỗ (như MiniTool: dời dữ liệu nằm ở phần bị cắt)...");
				if (op.AllowDeleteShadows && File.Exists(L + ":\\hiberfil.sys") && char.ToUpperInvariant(L) == char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter()))
				{
					Phase("Tạm tắt ngủ đông (hiberfil.sys không dời được khi Windows chạy)");
					if (DiskPartitionManagerService.SetHibernate(on: false))
					{
						flag = true;
						log("  … Đã tạm tắt ngủ đông - sẽ bật lại sau khi thu nhỏ");
					}
				}
				Phase("Dồn dữ liệu để Windows cho thu nhỏ (vssadmin + defrag /X) - có thể nhiều phút");
				DiskPartitionManagerService.Consolidate(L, op.AllowDeleteShadows, log);
				list.Clear();
				Phase("Dời có mục tiêu lần 2 (FSCTL_MOVE_FILE)");
				string text3 = NativeDisk.Relocate(L, op.NewSize, log, list);
				if (text3.Length > 0)
				{
					log("  ⓘ " + text3);
				}
				item = DiskPartitionManagerService.SupportedSize(op.DiskNumber, op.PartitionNumber).Min;
				log("  ✓ Giới hạn mới Windows cho phép: nhỏ nhất " + PartFmt.Size(item));
			}
			if (op.NewSize < item && L != '\0')
			{
				string text4 = NtfsRightShrinkOffline(op, log);
				if (text4.Length == 0)
				{
					return;
				}
				log("  ⓘ Không thu nhỏ ngoại tuyến được (" + text4 + ")");
			}
			if (op.NewSize < item)
			{
				string text5 = ((list.Count > 0) ? ("\nTệp đang chặn (không dời được khi Windows chạy): " + string.Join(", ", list.Take(6)) + ".") : "");
				string text6 = "";
				if (list.Any((string b) => b.IndexOf("pagefile", StringComparison.OrdinalIgnoreCase) >= 0 || b.IndexOf("swapfile", StringComparison.OrdinalIgnoreCase) >= 0))
				{
					text6 += "\n• pagefile / swapfile: Áp dụng lại và chọn \"Khởi động lại ngay\" (chế độ trước khi Windows khởi động, như MiniTool) - lúc đó tệp này không bị khóa nên dời được.";
				}
				if (!op.AllowDeleteShadows)
				{
					text6 += "\n• Tick \"Cho phép xóa điểm khôi phục / tạm tắt ngủ đông\" trong hộp chia ổ rồi thử lại.";
				}
				throw new InvalidOperationException("Không thu nhỏ được tới " + PartFmt.Size(op.NewSize) + ": Windows chỉ cho nhỏ nhất " + PartFmt.Size(item) + " (có tệp hệ thống nằm ở phần bị cắt)." + text5 + "\nCách xử lý: chọn kích thước ≥ " + PartFmt.Size(PartFmt.AlignUp(item)) + text6 + "\nKích thước phân vùng chưa đổi; dữ liệu nguyên vẹn (có thể đã được sắp xếp lại vị trí" + (op.AllowDeleteShadows ? ", điểm khôi phục cũ của ổ đã bị xóa" : "") + ").");
			}
			Phase("Thu nhỏ phân vùng (Resize-Partition của Windows)");
			Retry("thu nhỏ phân vùng", () =>
			{
				DiskPartitionManagerService.ResizeTo(op.DiskNumber, op.PartitionNumber, op.NewSize, L, log);
			}, () => DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber).Size == op.NewSize, log);
		}
		finally
		{
			if (flag)
			{
				log(DiskPartitionManagerService.SetHibernate(on: true) ? "  ✓ Đã bật lại ngủ đông" : "  ⚠ Chưa bật lại được ngủ đông - bật lại trong Công cụ › Tiết kiệm pin (Bật / Tắt ngủ đông) bằng quyền Quản trị");
			}
		}
	}

	private static string FsOf(char letter)
	{
		try
		{
			return new DriveInfo(letter + ":").DriveFormat;
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static void Fat32ResizeInPlace(PartitionOperation op, Action<string> log)
	{
		(long, int) tuple = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
		var (off, num, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
		if (Math.Abs(num - op.OldSize) > 1048576)
		{
			throw new InvalidOperationException("Kích thước phân vùng đã khác lúc xếp hàng. Chưa thay đổi gì.");
		}
		long newSize = op.NewSize / tuple.Item2 * tuple.Item2;
		Phase("Khóa ổ FAT32");
		using (new VolumeLock(op.OldLetter.ToString()))
		{
			using PhysicalDiskDevice dev = new PhysicalDiskDevice(op.DiskNumber, tuple.Item1, tuple.Item2);
			FsEditLog fl = new FsEditLog
			{
				Id = op.Id,
				Kind = "fat32",
				DiskId = op.DiskUniqueId,
				DiskNumber = op.DiskNumber,
				PartitionNumber = op.PartitionNumber,
				Sector = tuple.Item2,
				OldOffset = off,
				OldLength = num,
				NewOffset = off,
				NewLength = newSize,
				DiskSize = tuple.Item1
			};
			try
			{
				PartitionMover.RunFsEdit(fl, dev, Math.Max(num, newSize), (IBlockDevice view, FsEditLog.Writer w) =>
				{
					Fat32Resizer.Plan plan = Fat32Resizer.Prepare(view, newSize);
					log("  ⓘ " + plan.Summary);
					foreach (var (num2, data) in plan.Writes)
					{
						w.Add(off + num2, data);
					}
					return () =>
					{
						Fat32Resizer.CopyMoved(view, plan);
					};
				}, log, -1L);
			}
			catch (PartitionMover.FsEditRefused fsEditRefused)
			{
				throw new InvalidOperationException("Không đổi kích thước FAT32 được: " + fsEditRefused.Message + ". Chưa thay đổi gì.");
			}
		}
		log("  ✓ FAT32: " + PartFmt.Size(num) + " → " + PartFmt.Size(newSize) + " (giữ nguyên dữ liệu)");
	}

	private static bool OnlyNtfsMetadata(List<string> blockers)
	{
		if (blockers.Count > 0)
		{
			return blockers.All((string b) => b.TrimStart('\\').StartsWith("$", StringComparison.Ordinal));
		}
		return false;
	}

	private static string NtfsRightShrinkOffline(PartitionOperation op, Action<string> log)
	{
		char oldLetter = op.OldLetter;
		if (oldLetter == '\0')
		{
			return "phân vùng không có ký tự ổ";
		}
		if (char.ToUpperInvariant(oldLetter) == char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter()))
		{
			return "ổ hệ thống (cần chế độ trước khi Windows khởi động)";
		}
		if (FsOf(oldLetter) != "NTFS")
		{
			return "không phải NTFS";
		}
		if (DiskPartitionManagerService.HasPagefile(oldLetter))
		{
			return "ổ chứa pagefile";
		}
		BitLockerState bitLockerState = DiskPartitionSafetyGuard.BitLocker(oldLetter);
		if (bitLockerState.MaybeEncrypted)
		{
			if (!bitLockerState.Unknown)
			{
				return "ổ dùng BitLocker";
			}
			return "không xác định được trạng thái BitLocker (coi như ổ mã hóa)";
		}
		(long, int) tuple = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
		(long, long, string) tuple2 = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
		long off = tuple2.Item1;
		long item = tuple2.Item2;
		long newSize = op.NewSize / tuple.Item2 * tuple.Item2;
		if (newSize <= 0 || newSize >= item)
		{
			return "kích thước đã khác lúc xếp hàng";
		}
		VolumeLock volumeLock;
		try
		{
			Phase("Khóa ổ NTFS (thu nhỏ ngoại tuyến)");
			volumeLock = new VolumeLock(oldLetter.ToString());
		}
		catch (Exception ex)
		{
			return "không khóa được ổ (" + ex.Message + ")";
		}
		try
		{
			using PhysicalDiskDevice dev = new PhysicalDiskDevice(op.DiskNumber, tuple.Item1, tuple.Item2);
			FsEditLog fsEditLog = new FsEditLog
			{
				Id = op.Id,
				Kind = "ntfs-right",
				DiskId = op.DiskUniqueId,
				DiskNumber = op.DiskNumber,
				PartitionNumber = op.PartitionNumber,
				Sector = tuple.Item2,
				OldOffset = off,
				OldLength = item,
				NewOffset = off,
				NewLength = newSize
			};
			(fsEditLog.DiskSize, _) = tuple;
			PartitionMover.RunFsEdit(fsEditLog, dev, item, (IBlockDevice view, FsEditLog.Writer w) =>
			{
				NtfsLeftShrink.Plan plan = NtfsLeftShrink.PrepareRight(view, newSize, setDirty: true, w, off);
				log("  ⓘ " + plan.Summary);
				return () =>
				{
					NtfsLeftShrink.CopyMoved(view, plan, (double f) =>
					{
					});
				};
			}, log, -1L);
		}
		catch (PartitionMover.FsEditRefused fsEditRefused)
		{
			return fsEditRefused.Message;
		}
		finally
		{
			volumeLock.Dispose();
		}
		log("  ✓ Đã thu nhỏ ngoại tuyến " + oldLetter + ": " + PartFmt.Size(item) + " → " + PartFmt.Size(newSize) + " (đã dời cả tệp hệ thống Windows không dời được)");
		Phase("Kiểm tra hệ thống tệp (chkdsk /f)");
		(int, string) tuple4 = RunChkdsk(oldLetter);
		log((tuple4.Item1 <= 1) ? ("  ✓ chkdsk " + oldLetter + ": xác nhận hệ thống tệp ổn (mã " + tuple4.Item1 + ")") : ("  ⚠ chkdsk " + oldLetter + ": mã " + tuple4.Item1 + " - Windows sẽ kiểm tra lại ở lần gắn ổ tiếp theo"));
		return "";
	}

	private static void RemountAfterMove(PartitionOperation op, Action<string> log)
	{
		if (op.OldLetter == '\0' || !OperatingSystem.IsWindows())
		{
			return;
		}
		try
		{
			string text = NativeDisk.WaitVolume(op.DiskNumber, op.CreateOffset, 8000);
			if (text == null)
			{
				log("  ⚠ Chưa thấy volume ở vị trí mới để gắn lại ký tự " + op.OldLetter + ":");
				return;
			}
			List<char> list = NativeDisk.LettersOf(text);
			if (list == null || !list.Contains(char.ToUpperInvariant(op.OldLetter)))
			{
				DiskPartitionManagerService.BringVolumeOnline(text);
				log(NativeDisk.MountLetter(text, op.OldLetter) ? ("  ✓ Gắn lại ký tự " + op.OldLetter + ": cho phân vùng vừa dời") : ("  ⚠ Không gắn lại được ký tự " + op.OldLetter + ": - gán trong Quản lý ổ đĩa (dữ liệu không ảnh hưởng)"));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionExecutor.RemountAfterMove", ex);
		}
	}

	private static bool SmartMoveLeft(PartitionOperation op, Stack<Undo> local, Action<string> log)
	{
		char oldLetter = op.OldLetter;
		if (oldLetter == '\0' || op.MetadataOnly || !OperatingSystem.IsWindows())
		{
			return false;
		}
		if (char.ToUpperInvariant(oldLetter) == char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter()) || FsOf(oldLetter) != "NTFS" || DiskPartitionManagerService.HasPagefile(oldLetter))
		{
			return false;
		}
		if (DiskPartitionSafetyGuard.BitLocker(oldLetter).MaybeEncrypted)
		{
			return false;
		}
		(long Offset, long Size, string DiskId) tuple = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
		long item = tuple.Offset;
		long item2 = tuple.Size;
		long newOff = op.CreateOffset;
		long delta = item - newOff;
		if (delta <= 0 || newOff % 1048576 != 0L)
		{
			return false;
		}
		long num = ((op.LeftGrow && op.NewSize > 0) ? op.NewSize : item2);
		if (num > item2 + delta)
		{
			return false;
		}
		long num2 = num - delta;
		long num3 = -1L;
		try
		{
			DriveInfo driveInfo = new DriveInfo(oldLetter + ":");
			num3 = driveInfo.TotalSize - driveInfo.TotalFreeSpace;
		}
		catch (Exception)
		{
		}
		long num4 = ((num2 <= 0) ? num3 : NativeDisk.UsedBeyondBytes(oldLetter, num2));
		if (num3 <= 0 || num4 < 0 || (double)num4 > (double)num3 * 0.6)
		{
			log("  ⓘ Dời trái thông minh không có lợi (dữ liệu ở đuôi " + PartFmt.Size(Math.Max(0L, num4)) + " / " + PartFmt.Size(Math.Max(0L, num3)) + ") → dời thường");
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		log("  ⓘ Dời trái thông minh: nới trái " + PartFmt.Size(delta) + " chỉ sửa metadata, rồi chỉ dời " + PartFmt.Size(num4) + " dữ liệu ở đuôi (thay vì chép " + PartFmt.Size(num3) + ")");
		(long, int) tuple2 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
		VolumeLock volumeLock;
		try
		{
			Phase("Khóa ổ NTFS (nới trái)");
			volumeLock = new VolumeLock(oldLetter.ToString());
		}
		catch (Exception ex2)
		{
			log("  ⓘ Không khóa được ổ (" + ex2.Message + ") → dời thường");
			return false;
		}
		try
		{
			using PhysicalDiskDevice dev = new PhysicalDiskDevice(op.DiskNumber, tuple2.Item1, tuple2.Item2);
			FsEditLog fsEditLog = new FsEditLog
			{
				Id = op.Id,
				Kind = "ntfs-extleft",
				DiskId = op.DiskUniqueId,
				DiskNumber = op.DiskNumber,
				PartitionNumber = op.PartitionNumber,
				Sector = tuple2.Item2,
				OldOffset = item,
				OldLength = item2,
				NewOffset = newOff,
				NewLength = item2 + delta
			};
			(fsEditLog.DiskSize, _) = tuple2;
			PartitionMover.RunFsEdit(fsEditLog, dev, item2 + delta, (IBlockDevice view, FsEditLog.Writer w) =>
			{
				NtfsLeftShrink.Plan plan = NtfsLeftShrink.PrepareExtendLeft(view, delta, newOff, setDirty: true, w, newOff);
				log("  ⓘ " + plan.Summary);
				return () =>
				{
				};
			}, log, newOff);
		}
		catch (PartitionMover.FsEditRefused fsEditRefused)
		{
			log("  ⓘ Nới trái không dùng được (" + fsEditRefused.Message + ") → dời thường");
			return false;
		}
		finally
		{
			volumeLock.Dispose();
		}
		log("  ✓ Đã nới trái " + PartFmt.Size(delta) + " (chỉ metadata) · " + ((double)stopwatch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
		(long, long, int) tuple4 = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber).Parts.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == newOff);
		if (tuple4.Item2 <= 0)
		{
			throw new InvalidOperationException("Đã nới trái nhưng chưa đọc lại được phân vùng ở vị trí mới - Đọc lại rồi kiểm tra (dữ liệu nguyên vẹn).");
		}
		op.PartitionNumber = tuple4.Item3;
		RemountAfterMove(op, log);
		Phase("Kiểm tra hệ thống tệp sau khi nới trái (chkdsk /f)");
		(int, string) tuple5 = RunChkdsk(oldLetter);
		log((tuple5.Item1 <= 1) ? ("  ✓ chkdsk " + oldLetter + ": hệ thống tệp ổn sau khi nới trái (mã " + tuple5.Item1 + ")") : ("  ⚠ chkdsk " + oldLetter + ": mã " + tuple5.Item1));
		if (tuple5.Item1 > 1)
		{
			throw new InvalidOperationException("chkdsk báo lỗi sau khi nới trái (mã " + tuple5.Item1 + ") - dừng, KHÔNG thu nhỏ. Dữ liệu ở vị trí mới; chạy chkdsk " + oldLetter + ": /f rồi kiểm tra.");
		}
		if (num < item2 + delta)
		{
			ShrinkSafely(new PartitionOperation
			{
				Kind = OpKind.Resize,
				Id = op.Id + "s",
				DiskNumber = op.DiskNumber,
				DiskUniqueId = op.DiskUniqueId,
				PartitionNumber = tuple4.Item3,
				SourceOffset = newOff,
				OldSize = item2 + delta,
				NewSize = num,
				OldLetter = oldLetter,
				Consolidate = true
			}, log);
			if (DiskPartitionManagerService.CurrentPartition(op.DiskNumber, tuple4.Item3).Size != num)
			{
				throw new InvalidOperationException("Thu phải sau khi nới trái chưa đạt kích thước " + PartFmt.Size(num) + ".");
			}
		}
		log("  ✓ Dời trái thông minh xong: " + PartFmt.Size(num) + " tại " + newOff / 1048576 + " MB · " + ((double)stopwatch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
		return true;
	}

	private static (int Code, string Tail) RunChkdsk(char letter)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("chkdsk.exe", letter + ": /f /x")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardInput = true,
				CreateNoWindow = true
			});
			process.StandardInput.WriteLine("N");
			process.StandardInput.Close();
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			if (!process.WaitForExit(600000))
			{
				try
				{
					process.Kill();
				}
				catch (Exception)
				{
				}
				return (Code: -1, Tail: "");
			}
			string text = (task.Wait(5000) ? task.Result : "");
			return (Code: process.ExitCode, Tail: (text.Length > 400) ? text.Substring(text.Length - 400) : text);
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskPartitionExecutor.RunChkdsk", ex2);
			return (Code: -1, Tail: "");
		}
	}

	private static string NtfsLeftShrinkInPlace(PartitionOperation op, Action<string> log)
	{
		if (op.OldLetter == '\0')
		{
			return "phân vùng không có ký tự ổ";
		}
		if (DiskPartitionManagerService.HasPagefile(op.OldLetter))
		{
			return "ổ chứa pagefile";
		}
		BitLockerState bitLockerState = DiskPartitionSafetyGuard.BitLocker(op.OldLetter);
		if (bitLockerState.MaybeEncrypted)
		{
			if (!bitLockerState.Unknown)
			{
				return "ổ dùng BitLocker";
			}
			return "không xác định được trạng thái BitLocker (coi như ổ mã hóa)";
		}
		(long, int) tuple = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
		(long, long, string) tuple2 = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
		long off = tuple2.Item1;
		long item = tuple2.Item2;
		long delta = op.CreateOffset - off;
		if (delta <= 0 || op.NewSize != item - delta)
		{
			return "kích thước / vị trí đã khác lúc xếp hàng";
		}
		VolumeLock volumeLock;
		try
		{
			Phase("Khóa ổ NTFS");
			volumeLock = new VolumeLock(op.OldLetter.ToString());
		}
		catch (Exception ex)
		{
			return "không khóa được ổ (" + ex.Message + ")";
		}
		try
		{
			using (PhysicalDiskDevice dev = new PhysicalDiskDevice(op.DiskNumber, tuple.Item1, tuple.Item2))
			{
				FsEditLog fsEditLog = new FsEditLog
				{
					Id = op.Id,
					Kind = "ntfs-left",
					DiskId = op.DiskUniqueId,
					DiskNumber = op.DiskNumber,
					PartitionNumber = op.PartitionNumber,
					Sector = tuple.Item2,
					OldOffset = off,
					OldLength = item,
					NewOffset = off + delta,
					NewLength = item - delta
				};
				(fsEditLog.DiskSize, _) = tuple;
				PartitionMover.RunFsEdit(fsEditLog, dev, item, (IBlockDevice view, FsEditLog.Writer w) =>
				{
					NtfsLeftShrink.Plan plan = NtfsLeftShrink.Prepare(view, delta, off + delta, setDirty: true, w, off);
					log("  ⓘ " + plan.Summary);
					return () =>
					{
						NtfsLeftShrink.CopyMoved(view, plan, (double f) =>
						{
						});
					};
				}, log, -1L);
			}
			log("  ✓ Đã thu nhỏ từ trái " + PartFmt.Size(delta) + ". Windows sẽ chạy chkdsk xác nhận ổ " + op.OldLetter + ": ở lần khởi động / gắn ổ tiếp theo (cờ dirty - như ntfsresize).");
			return "";
		}
		catch (PartitionMover.FsEditRefused fsEditRefused)
		{
			return fsEditRefused.Message;
		}
		finally
		{
			volumeLock.Dispose();
		}
	}

	private static void Execute(PartitionOperation op, Stack<Undo> local, Action<string> log, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Verify(op, log);
		log("  ✓ Đã đối chiếu ổ / phân vùng đúng như lúc xếp hàng  ⏱ " + stopwatch.ElapsedMilliseconds + " ms");
		switch (op.Kind)
		{
		case OpKind.Resize:
			if (op.OldLetter != '\0' && FsOf(op.OldLetter) == "FAT32")
			{
				Fat32ResizeInPlace(op, log);
				break;
			}
			goto case OpKind.Split;
		case OpKind.Split:
		{
			Stopwatch stopwatch3 = Stopwatch.StartNew();
			bool flag7 = op.NewSize < op.OldSize || op.Kind == OpKind.Split;
			(long Offset, long Size, string DiskId) tuple27 = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			bool flag8 = op.OldLetter != '\0' && FsOf(op.OldLetter) == "FAT32";
			if (tuple27.Size == op.NewSize)
			{
				log("  ⓘ Phân vùng đã ở kích thước " + PartFmt.Size(op.NewSize) + " - bỏ qua bước đổi kích thước");
			}
			else if (flag7 & flag8)
			{
				Fat32ResizeInPlace(op, log);
			}
			else if (flag7)
			{
				ShrinkSafely(op, log);
			}
			else
			{
				log("  ⓘ Mở rộng: bỏ qua Get-PartitionSupportedSize (chỉ cần vùng trống liền sau - đã đối chiếu ở bước kiểm tra)");
				Phase("Mở rộng phân vùng");
				Retry("mở rộng phân vùng", () =>
				{
					DiskPartitionManagerService.ResizeTo(op.DiskNumber, op.PartitionNumber, op.NewSize, op.OldLetter, log);
				}, () => DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber).Size == op.NewSize, log);
			}
			log("  ⏱ " + (flag7 ? "Thu nhỏ" : "Mở rộng") + ": " + ((double)stopwatch3.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
			long old5 = op.OldSize;
			int d4 = op.DiskNumber;
			int p3 = op.PartitionNumber;
			if (flag8)
			{
				PartitionOperation back = new PartitionOperation
				{
					Kind = OpKind.Resize,
					Id = op.Id + "u",
					DiskNumber = d4,
					DiskUniqueId = op.DiskUniqueId,
					PartitionNumber = p3,
					OldSize = op.NewSize,
					NewSize = old5,
					OldLetter = op.OldLetter
				};
				local.Push(new Undo
				{
					Text = "Đưa phân vùng FAT32 " + p3 + " về " + PartFmt.Size(old5),
					Do = () =>
					{
						Fat32ResizeInPlace(back, (string _) =>
						{
						});
					}
				});
			}
			else
			{
				local.Push(new Undo
				{
					Text = "Đưa phân vùng " + p3 + " về " + PartFmt.Size(old5),
					Do = () =>
					{
						DiskPartitionManagerService.ResizeTo(d4, p3, old5);
					}
				});
			}
			log("  ✓ Đã đổi kích thước phân vùng " + p3 + " → " + PartFmt.Size(op.NewSize));
			if (op.Kind != OpKind.Split)
			{
				break;
			}
			(long Offset, long Size, string DiskId) tuple28 = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			long item6 = tuple28.Offset;
			long item7 = tuple28.Size;
			long num33 = PartFmt.AlignUp(item6 + item7);
			long num34 = PartFmt.AlignDown(((op.SourceOffset > 0) ? op.SourceOffset : item6) + op.OldSize - num33);
			if (op.CreateOffset > 0 && op.CreateSize > 0 && op.CreateOffset >= num33 && (op.CreateOffset != num33 || op.CreateSize != num34))
			{
				(string, long, int, List<(long, long, int)>) tuple29 = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber);
				string text12 = OperationPlanner.CheckDestination(tuple29.Item4, tuple29.Item2, op.CreateOffset, op.CreateSize, int.MinValue);
				if (text12.Length == 0)
				{
					num33 = op.CreateOffset;
					num34 = op.CreateSize;
				}
				else
				{
					log("  ⓘ Vị trí đã chọn cho phân vùng mới không còn trống (" + text12 + ") → dùng toàn bộ phần vừa giải phóng");
				}
			}
			if (num34 < 67108864)
			{
				throw new InvalidOperationException("Phần trống sau khi thu nhỏ quá nhỏ (" + PartFmt.Size(num34) + ").");
			}
			try
			{
				int np2 = DiskPartitionManagerService.CreateAt(op.DiskNumber, num33, num34, op.NewLetter, op.Label, op.FileSystem, log, op.ClusterSize);
				local.Push(new Undo
				{
					Text = "Xóa phân vùng mới " + np2 + " (còn trống)",
					Do = () =>
					{
						DiskPartitionManagerService.Remove(d4, np2);
					}
				});
				log("  ✓ Đã tạo + định dạng phân vùng mới " + ((op.NewLetter != '\0') ? (op.NewLetter + ":") : "") + " " + PartFmt.Size(num34));
				break;
			}
			catch (Exception ex15)
			{
				object obj = ex15.Data["NewPartition"];
				if (obj is int)
				{
					int half2 = (int)obj;
					if (half2 > 0)
					{
						local.Push(new Undo
						{
							Text = "Xóa phân vùng tạo dở " + half2,
							Do = () =>
							{
								DiskPartitionManagerService.Remove(d4, half2);
							}
						});
					}
				}
				throw;
			}
		}
		case OpKind.Create:
		{
			int d3 = op.DiskNumber;
			int np;
			try
			{
				np = DiskPartitionManagerService.CreateAt(op.DiskNumber, op.CreateOffset, op.CreateSize, op.NewLetter, op.Label, op.FileSystem, log, op.ClusterSize, op.MbrKind);
			}
			catch (Exception ex7)
			{
				object obj = ex7.Data["NewPartition"];
				if (obj is int)
				{
					int half = (int)obj;
					if (half > 0)
					{
						local.Push(new Undo
						{
							Text = "Xóa phân vùng tạo dở " + half,
							Do = () =>
							{
								DiskPartitionManagerService.Remove(d3, half);
							}
						});
					}
				}
				throw;
			}
			local.Push(new Undo
			{
				Text = "Xóa phân vùng mới " + np + " (còn trống)",
				Do = () =>
				{
					DiskPartitionManagerService.Remove(d3, np);
				}
			});
			break;
		}
		case OpKind.ChangeLetter:
		{
			DiskPartitionManagerService.SetLetter(op.DiskNumber, op.PartitionNumber, op.NewLetter);
			int d2 = op.DiskNumber;
			int p2 = op.PartitionNumber;
			char old4 = op.OldLetter;
			if (old4 != '\0')
			{
				local.Push(new Undo
				{
					Text = "Trả lại ký tự " + old4 + ":",
					Do = () =>
					{
						DiskPartitionManagerService.SetLetter(d2, p2, old4);
					}
				});
			}
			break;
		}
		case OpKind.Format:
			DiskPartitionManagerService.LockAndDismount(op.OldLetter);
			var (offset3, num19, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			if (op.FileSystem == "FAT32" && num19 > 34359738368L)
			{
				DiskPartitionManagerService.FormatPartition(op.DiskNumber, op.PartitionNumber, offset3, num19, "FAT32", op.Label, op.ClusterSize, full: false, log);
			}
			else
			{
				DiskPartitionManagerService.Format(op.OldLetter, op.Label, op.FileSystem, op.FullFormat, op.ClusterSize);
			}
			break;
		case OpKind.Label:
			DiskPartitionManagerService.SetLabel(op.OldLetter, op.Label);
			break;
		case OpKind.ExtendPastRecovery:
		{
			int d = op.DiskNumber;
			int p = op.PartitionNumber;
			int auxPartition = op.AuxPartition;
			var (num11, num12, _) = DiskPartitionManagerService.CurrentPartition(d, auxPartition);
			if (num11 != op.AuxOffset || Math.Abs(num12 - op.AuxSize) > 1048576)
			{
				throw new InvalidOperationException("Phân vùng Recovery đã khác lúc xếp hàng. Chưa thay đổi gì.");
			}
			string style = ((op.FileSystem == "MBR") ? "MBR" : "GPT");
			bool flag2 = WinReEnabled();
			DiskPartitionManagerService.Run("reagentc.exe", "/info", out var output6);
			if (flag2 && output6.IndexOf("harddisk" + d + "\\partition" + auxPartition + "\\", StringComparison.OrdinalIgnoreCase) < 0)
			{
				throw new InvalidOperationException("Windows RE không nằm trên phân vùng Recovery này (reagentc /info) - không xóa để tránh hỏng môi trường khôi phục. Chưa thay đổi gì.");
			}
			int num13 = DiskPartitionManagerService.Run("reagentc.exe", "/disable", out var _);
			log("  ✓ Tắt Windows RE (reagentc /disable) - mã " + num13);
			if (flag2 && (num13 != 0 || WinReEnabled()))
			{
				throw new InvalidOperationException("Không tắt được Windows RE (reagentc /disable mã " + num13 + ") - không xóa Recovery để tránh mất winre.wim. Chưa thay đổi gì.");
			}
			local.Push(new Undo
			{
				Text = "Bật lại Windows RE",
				Do = () =>
				{
					DiskPartitionManagerService.Run("reagentc.exe", "/enable", out var _);
				}
			});
			DiskPartitionManagerService.Remove(d, auxPartition);
			long recOff = op.AuxOffset;
			long recSize = op.AuxSize;
			local.Push(new Undo
			{
				Text = "Tạo lại Recovery ở vị trí cũ",
				Do = () =>
				{
					DiskPartitionManagerService.CreateRecovery(d, recOff, recSize, style);
				}
			});
			log("  ✓ Đã xóa phân vùng Recovery cũ");
			DiskPartitionManagerService.ResizeTo(d, p, op.NewSize);
			long old3 = op.OldSize;
			local.Push(new Undo
			{
				Text = "Đưa phân vùng " + p + " về " + PartFmt.Size(old3),
				Do = () =>
				{
					DiskPartitionManagerService.ResizeTo(d, p, old3);
				}
			});
			log("  ✓ Đã mở rộng phân vùng " + p + " → " + PartFmt.Size(op.NewSize));
			(long Offset, long Size, string DiskId) tuple10 = DiskPartitionManagerService.CurrentPartition(d, p);
			long item3 = tuple10.Offset;
			long item4 = tuple10.Size;
			int num14 = DiskPartitionManagerService.CreateRecovery(d, PartFmt.AlignUp(item3 + item4), recSize, style);
			log("  ✓ Đã tạo lại phân vùng Recovery (số " + num14 + ")");
			int num15 = DiskPartitionManagerService.Run("reagentc.exe", "/enable", out var _);
			if (flag2 && !WinReEnabled())
			{
				log("  ⚠ Windows RE CHƯA bật lại (mã " + num15 + ") - KHÔNG coi là hoàn tất: chạy 'reagentc /enable' bằng quyền Admin. Dữ liệu không ảnh hưởng.");
			}
			else
			{
				log("  ✓ Đã xác minh Windows RE " + (flag2 ? "đang bật" : "(trước đó đã tắt - giữ nguyên)"));
			}
			local.Clear();
			break;
		}
		case OpKind.Merge:
		{
			int diskNumber = op.DiskNumber;
			long item = DiskPartitionManagerService.CurrentPartition(diskNumber, op.AuxPartition).Offset;
			if (item != op.AuxOffset)
			{
				throw new InvalidOperationException("Phân vùng nguồn đã khác lúc xếp hàng. Chưa thay đổi gì.");
			}
			char auxLetter = op.AuxLetter;
			char oldLetter = op.OldLetter;
			if (auxLetter == '\0' || oldLetter == '\0')
			{
				throw new InvalidOperationException("Cả 2 phân vùng cần có ký tự ổ để gộp.");
			}
			(long, long) tuple2 = DiskPartitionManagerService.TreeStats(auxLetter + ":\\");
			(long, long, int) tuple3 = DiskPartitionManagerService.SkippedByFileCopy(auxLetter + ":\\");
			if ((tuple3.Item1 > 0 || tuple3.Item3 > 0) && !op.AckLoss)
			{
				throw new InvalidOperationException("Ổ " + auxLetter + ": có " + tuple3.Item1 + " tệp trong Thùng rác / " + tuple3.Item3 + " liên kết junction sẽ KHÔNG được chép - hãy xếp lại thao tác Gộp và xác nhận. Chưa thay đổi gì.");
			}
			if (tuple3.Item1 > 0 || tuple3.Item3 > 0)
			{
				log("  ⚠ Bỏ qua (đã xác nhận): " + tuple3.Item1 + " tệp Thùng rác, " + tuple3.Item3 + " liên kết junction / symlink");
			}
			long num3 = DiskPartitionManagerService.VolumeFree(oldLetter);
			if (num3 >= 0 && num3 < tuple2.Item2 + 67108864 + tuple2.Item2 / 20)
			{
				throw new InvalidOperationException("Ổ " + oldLetter + ": không đủ chỗ chứa " + PartFmt.Size(tuple2.Item2) + " dữ liệu của " + auxLetter + ":. Chưa thay đổi gì.");
			}
			string text3 = MergeFolderName(op.Value);
			if (text3.Length == 0)
			{
				text3 = "Gop tu o " + auxLetter + " " + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture);
			}
			string text4 = oldLetter + ":\\" + text3;
			if (Directory.Exists(text4) && Directory.EnumerateFileSystemEntries(text4).Any())
			{
				throw new InvalidOperationException("Thư mục đích " + text4 + " đã có dữ liệu - chọn tên khác. Chưa thay đổi gì.");
			}
			log("  … Chép dữ liệu " + auxLetter + ": → " + text4 + " (" + tuple2.Item1 + " tệp, " + PartFmt.Size(tuple2.Item2) + ")");
			int num4 = DiskPartitionManagerService.Run("robocopy.exe", auxLetter + ":\\ \"" + text4 + "\" /E /COPY:DATSO /DCOPY:DAT /SL /R:1 /W:1 /XJ /NFL /NDL /NP /XD \"System Volume Information\" \"$RECYCLE.BIN\"", out var _);
			if (num4 >= 8)
			{
				throw new InvalidOperationException("Chép dữ liệu lỗi (robocopy mã " + num4 + "). Ổ " + auxLetter + ": CHƯA bị xóa.");
			}
			(long, long) tuple4 = DiskPartitionManagerService.TreeStats(text4);
			if (tuple4.Item1 != tuple2.Item1 || tuple4.Item2 != tuple2.Item2)
			{
				throw new InvalidOperationException("Xác minh KHÔNG khớp (nguồn " + tuple2.Item1 + " tệp / " + tuple2.Item2 + " byte, đích " + tuple4.Item1 + " tệp / " + tuple4.Item2 + " byte). Ổ " + auxLetter + ": CHƯA bị xóa; bản chép nằm ở " + text4 + ".");
			}
			log("  … Xác minh NỘI DUNG từng tệp (SHA-256)...");
			List<string> list = DiskPartitionManagerService.VerifyTrees(auxLetter + ":\\", text4, log);
			if (list.Count > 0)
			{
				throw new InvalidOperationException("Xác minh nội dung KHÔNG khớp " + list.Count + " mục (VD: " + string.Join("; ", list.Take(3)) + "). Ổ " + auxLetter + ": CHƯA bị xóa; bản chép nằm ở " + text4 + ".");
			}
			log("  ✓ Đã xác minh: " + tuple4.Item1 + " tệp, " + PartFmt.Size(tuple4.Item2) + " - nội dung SHA-256 khớp 100 %");
			DiskPartitionManagerService.LockAndDismount(auxLetter);
			DiskPartitionManagerService.Remove(diskNumber, op.AuxPartition);
			log("  ✓ Đã xóa phân vùng nguồn " + auxLetter + ": (dữ liệu đã nằm trong " + text4 + ")");
			long num5 = op.NewSize;
			if (FsOf(oldLetter) == "FAT32")
			{
				long item2 = DiskPartitionManagerService.CurrentPartition(diskNumber, op.PartitionNumber).Size;
				Fat32ResizeInPlace(new PartitionOperation
				{
					Kind = OpKind.Resize,
					Id = op.Id + "g",
					DiskNumber = diskNumber,
					DiskUniqueId = op.DiskUniqueId,
					PartitionNumber = op.PartitionNumber,
					OldSize = item2,
					NewSize = op.NewSize,
					OldLetter = oldLetter
				}, log);
				log("  ✓ Đã mở rộng " + oldLetter + ": → " + PartFmt.Size(op.NewSize));
			}
			else
			{
				try
				{
					DiskPartitionManagerService.ResizeTo(diskNumber, op.PartitionNumber, op.NewSize, oldLetter, log);
				}
				catch (Exception)
				{
					num5 = Math.Min(DiskPartitionManagerService.SupportedSize(diskNumber, op.PartitionNumber).Max, op.NewSize);
					DiskPartitionManagerService.ResizeTo(diskNumber, op.PartitionNumber, num5);
				}
				log("  ✓ Đã mở rộng " + oldLetter + ": → " + PartFmt.Size(num5));
			}
			break;
		}
		case OpKind.Move:
		{
			if (op.NtfsLeftShrink)
			{
				string text11 = NtfsLeftShrinkInPlace(op, log);
				if (text11.Length == 0)
				{
					break;
				}
				log("  ⓘ Không dùng được cách thử nghiệm (" + text11 + ") → thu nhỏ phải + dời như thường. Chưa thay đổi gì.");
				{
					foreach (PartitionOperation item8 in OperationPlanner.ExpandLeftShrink(op))
					{
						log("  ▶ " + item8.Description);
						Execute(item8, local, log, ct);
					}
					break;
				}
			}
			if (op.MetadataOnly)
			{
				RefuseBitLocker(op.OldLetter);
				(long, int) tuple20 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
				string lockPath = ((op.OldLetter != '\0') ? op.OldLetter.ToString() : op.Label);
				var (mOff, mSize, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
				if (mOff != op.SourceOffset && op.SourceOffset > 0)
				{
					throw new InvalidOperationException("Vị trí phân vùng đã khác lúc xếp hàng. Chưa thay đổi gì.");
				}
				op.SourceOffset = mOff;
				op.OldSize = mSize;
				try
				{
					PartitionMover.MoveMetadataOnly(op, lockPath, tuple20.Item1, tuple20.Item2, log);
					long nOff = op.CreateOffset;
					long nLen = ((op.NewSize > 0) ? op.NewSize : mSize);
					int dn = op.DiskNumber;
					var (dsz, sec) = tuple20;
					local.Push(new Undo
					{
						Text = "Trả phân vùng " + op.PartitionNumber + " về vị trí cũ (chỉ metadata)",
						Do = () =>
						{
							PartitionMover.RestoreGeometry(dn, dsz, sec, nOff, nLen, mOff, mSize);
						}
					});
					RemountAfterMove(op, log);
					break;
				}
				catch (PartitionMover.NotBlankException ex12)
				{
					if (op.NewSize > 0 && op.NewSize != mSize)
					{
						throw new InvalidOperationException(ex12.Message + " Thu nhỏ từ trái kiểu chỉ-metadata bị hủy - chưa thay đổi gì. Hãy Đọc lại rồi xếp hàng lại (sẽ dùng thu nhỏ + dời có chép dữ liệu).");
					}
					log("  ⚠ " + ex12.Message + " → chuyển sang dời có chép dữ liệu (chưa ghi gì).");
					op.MetadataOnly = false;
				}
			}
			if (SmartMoveLeft(op, local, log))
			{
				break;
			}
			if (op.OldLetter != '\0' && DiskPartitionManagerService.HasPagefile(op.OldLetter))
			{
				throw new InvalidOperationException("Ổ " + op.OldLetter + ": chứa tệp hoán trang (pagefile) - không dời được khi Windows đang chạy. Chưa thay đổi gì.");
			}
			bool flag4 = PrepareBitLocker(op.OldLetter, log, out var resume2);
			(long, int) tuple23 = default;
			string lockPath2 = ((op.OldLetter != '\0') ? op.OldLetter.ToString() : op.Label);
			long num32;
			try
			{
				(long, int) tuple24 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
				tuple23 = (tuple24.Item1, tuple24.Item2);
				long sourceOffset;
				(sourceOffset, num32, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
				op.SourceOffset = sourceOffset;
				op.OldSize = num32;
				if (op.CreateOffset + num32 > tuple23.Item1 - 1048576)
				{
					throw new InvalidOperationException("Vị trí mới vượt cuối ổ. Chưa thay đổi gì.");
				}
			}
			catch
			{
				if (resume2)
				{
					ResumeBitLocker(op.OldLetter, log);
				}
				throw;
			}
			bool flag5 = op.FileSystem == "RECOVERY";
			bool flag6 = flag5 && WinReEnabled();
			if (op.EstimatedCopyBytes >= 0)
			{
				log("  ⓘ Kế hoạch: " + (op.FastPath ? ("chỉ chép cluster đang dùng ≈ " + PartFmt.Size(op.EstimatedCopyBytes) + " / " + PartFmt.Size(num32)) : ("chép " + PartFmt.Size(op.EstimatedCopyBytes))));
			}
			try
			{
				PartitionMover.Move(op, lockPath2, tuple23.Item1, tuple23.Item2, log, !flag4);
			}
			catch (Exception ex13) when (!(ex13 is PartitionMover.MoveTargetBusyException))
			{
				string path = Path.Combine(PartitionMover.Dir, "move_" + op.Id + ".json");
				if (File.Exists(path))
				{
					try
					{
						MoveJournal moveJournal = MoveJournal.Load(path);
						if (!moveJournal.TableUpdated && moveJournal.State != "done" && !PartitionMover.IsWaitingForBoot(moveJournal))
						{
							log("  ↺ Tự hoàn tác lần dời dở (nguồn chưa bị đè thì chỉ hiện lại phân vùng)…");
							PartitionMover.RollbackMove(path, lockPath2, tuple23.Item1, tuple23.Item2, log);
						}
					}
					catch (Exception ex14)
					{
						log("  ⚠ Chưa tự hoàn tác được lần dời (" + ex14.Message + ") - GIỮ NGUYÊN bố cục; mở trang Chia ổ → banner đỏ → Hoàn tác.");
					}
				}
				throw;
			}
			finally
			{
				if (resume2)
				{
					ResumeBitLocker(op.OldLetter, log);
				}
			}
			RemountAfterMove(op, log);
			if (op.LeftGrow && op.NewSize > 0 && op.NewSize != num32)
			{
				long item5 = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber).Offset;
				if (item5 != op.CreateOffset)
				{
					(long, long, int) tuple26 = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber).Parts.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == op.CreateOffset);
					if (tuple26.Item3 > 0)
					{
						op.PartitionNumber = tuple26.Item3;
					}
				}
				if (op.OldLetter != '\0' && FsOf(op.OldLetter) == "FAT32")
				{
					Fat32ResizeInPlace(new PartitionOperation
					{
						Kind = OpKind.Resize,
						Id = op.Id + "r",
						DiskNumber = op.DiskNumber,
						DiskUniqueId = op.DiskUniqueId,
						PartitionNumber = op.PartitionNumber,
						SourceOffset = op.CreateOffset,
						OldSize = num32,
						NewSize = op.NewSize,
						OldLetter = op.OldLetter
					}, log);
				}
				else if (op.NewSize > num32)
				{
					DiskPartitionManagerService.ResizeTo(op.DiskNumber, op.PartitionNumber, op.NewSize, op.OldLetter, log);
				}
				else
				{
					ShrinkSafely(new PartitionOperation
					{
						Kind = OpKind.Resize,
						Id = op.Id + "r",
						DiskNumber = op.DiskNumber,
						DiskUniqueId = op.DiskUniqueId,
						PartitionNumber = op.PartitionNumber,
						SourceOffset = op.CreateOffset,
						OldSize = num32,
						NewSize = op.NewSize,
						OldLetter = op.OldLetter,
						Consolidate = true
					}, log);
				}
				log("  ✓ Đã đổi kích thước sau khi dời → " + PartFmt.Size(op.NewSize));
			}
			if (flag5 & flag6)
			{
				if (WinReEnabled())
				{
					log("  ✓ Windows RE vẫn bật sau khi dời Recovery (reagentc /info)");
					break;
				}
				DiskPartitionManagerService.Run("reagentc.exe", "/enable", out var _);
				log(WinReEnabled() ? "  ✓ Đã bật lại Windows RE" : "  ⚠ Windows RE chưa bật lại được - chạy 'reagentc /disable' rồi 'reagentc /enable' bằng quyền Admin (dữ liệu không ảnh hưởng)");
			}
			break;
		}
		case OpKind.CopyPartition:
		{
			if (op.NewSize > 0 && op.NewSize < op.OldSize)
			{
				int disk = ((op.DestDisk >= 0) ? op.DestDisk : op.DiskNumber);
				if (op.NewLetter == '\0')
				{
					throw new InvalidOperationException("Chép kèm thu nhỏ cần gán ký tự ổ cho bản sao.");
				}
				DiskPartitionManagerService.CreateAt(disk, op.CreateOffset, op.NewSize, op.NewLetter, (op.Label.Length > 0) ? op.Label : "Ban sao", "NTFS");
				CopyTree(op.OldLetter + ":\\", op.NewLetter + ":\\", keepAcl: true, log);
				log("  ✓ Đã tạo bản sao " + PartFmt.Size(op.NewSize) + " (chép cấp tệp, đã xác minh)");
				break;
			}
			PrepareBitLocker(op.OldLetter, log, out var resume);
			int num23 = ((op.DestDisk >= 0) ? op.DestDisk : op.DiskNumber);
			try
			{
				(long, int) tuple14 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
				(long, int) dinfo = ((num23 == op.DiskNumber) ? tuple14 : DiskPartitionManagerService.DiskInfo(num23));
				if (num23 != op.DiskNumber && dinfo.Item2 != tuple14.Item2)
				{
					throw new InvalidOperationException("Ổ đích có cỡ sector khác ổ nguồn (" + dinfo.Item2 + " / " + tuple14.Item2 + " byte) - chép cấp khối không an toàn. Chưa thay đổi gì.");
				}
				var (num24, num25, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
				if (op.SourceOffset > 0 && num24 != op.SourceOffset)
				{
					throw new InvalidOperationException("Vị trí phân vùng nguồn đã khác lúc xếp hàng. Chưa thay đổi gì.");
				}
				op.SourceOffset = num24;
				op.OldSize = num25;
				(string, long, int, List<(long, long, int)>) tuple16 = DiskPartitionManagerService.DiskSnapshot(num23);
				string text8 = OperationPlanner.CheckDestination(tuple16.Item4, tuple16.Item2, op.CreateOffset, num25, int.MinValue);
				if (text8.Length > 0)
				{
					throw new InvalidOperationException(text8 + " (theo kích thước thật của nguồn " + PartFmt.Size(num25) + ") Chưa thay đổi gì.");
				}
				string text9 = "NTFS";
				try
				{
					if (op.OldLetter != '\0')
					{
						text9 = new DriveInfo(op.OldLetter + ":").DriveFormat;
					}
				}
				catch (Exception ex8)
				{
					Diag.Silent("Executor.CopyFs", ex8);
				}
				VolumeLock volumeLock = ((op.OldLetter != '\0') ? new VolumeLock(op.OldLetter.ToString(), readBitmap: true, op.DiskNumber, num24, num25) : null);
				try
				{
					if (volumeLock != null && volumeLock.ExtentMatches == false)
					{
						throw new InvalidOperationException("Ổ " + op.OldLetter + ": không phải phân vùng nguồn (" + volumeLock.ExtentNote + "). Chưa thay đổi gì.");
					}
					using PhysicalDiskDevice physicalDiskDevice3 = new PhysicalDiskDevice(op.DiskNumber, tuple14.Item1, tuple14.Item2);
					using PhysicalDiskDevice physicalDiskDevice4 = ((num23 == op.DiskNumber) ? null : new PhysicalDiskDevice(num23, dinfo.Item1, dinfo.Item2));
					PhysicalDiskDevice physicalDiskDevice5 = physicalDiskDevice4 ?? physicalDiskDevice3;
					(byte[], long, int)? tuple17 = volumeLock?.Bitmap;
					string text10 = volumeLock?.BitmapNote ?? "không khóa được nguồn (không có ký tự) → chép toàn bộ";
					if (!tuple17.HasValue && volumeLock != null && volumeLock.ExtentMatches == true && (text9 == "FAT32" || text9 == "exFAT"))
					{
						try
						{
							FatClusterMap.Result result3 = FatClusterMap.Read(new OffsetDevice(physicalDiskDevice3, num24, num25));
							long num26 = Math.Max(67108864L, volumeLock.UsedBefore / 100);
							if (volumeLock.UsedBefore >= 0 && result3.UsedDataBytes + num26 >= volumeLock.UsedBefore)
							{
								tuple17 = (result3.Bitmap, result3.Clusters, result3.ClusterSize);
								text10 = result3.Kind + ": đang dùng " + PartFmt.Size(result3.UsedDataBytes);
							}
							else
							{
								text10 = result3.Kind + ": bản đồ không khớp Windows → chép toàn bộ";
							}
						}
						catch (Exception ex9)
						{
							text10 = "không đọc được bản đồ FAT/exFAT (" + ex9.Message + ") → chép toàn bộ";
						}
					}
					Func<long, int, bool> func = ((tuple17.HasValue && !resume) ? BlockMoveEngine.FromBitmap(tuple17.Value.Item1, tuple17.Value.Item2, tuple17.Value.Item3) : null);
					byte[] array = new byte[33554432];
					byte[] array2 = new byte[array.Length];
					long num27 = 0L;
					long num28 = 0L;
					Stopwatch stopwatch2 = Stopwatch.StartNew();
					for (long num29 = 0L; num29 < op.OldSize; num29 += array.Length)
					{
						int num30 = (int)Math.Min(array.Length, op.OldSize - num29);
						if (func != null && num29 != 0L && num29 + num30 < op.OldSize && !func(num29, num30))
						{
							num28 += num30;
							continue;
						}
						physicalDiskDevice3.Read(op.SourceOffset + num29, array, num30);
						physicalDiskDevice5.Write(op.CreateOffset + num29, array, num30);
						physicalDiskDevice5.Read(op.CreateOffset + num29, array2, num30);
						if (!((ReadOnlySpan<byte>)array2.AsSpan(0, num30)).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(0, num30)))
						{
							throw new InvalidOperationException("Bản chép KHÔNG khớp khi đọc lại tại byte " + (op.CreateOffset + num29) + " - chưa tạo phân vùng đích.");
						}
						num27 += num30;
					}
					physicalDiskDevice5.Flush();
					log("  ✓ Đã chép + đọc lại khớp " + PartFmt.Size(num27) + ((num28 > 0) ? (" (bỏ qua " + PartFmt.Size(num28) + " trống theo bản đồ cluster)") : "") + " · " + ((double)stopwatch2.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s · " + text10);
					try
					{
						log("  ✓ " + BootGeometry.PatchHiddenAt(physicalDiskDevice5, op.CreateOffset, op.OldSize, dinfo.Item2));
					}
					catch (Exception ex10)
					{
						log("  ⚠ Chưa sửa được HiddenSectors bản sao: " + ex10.Message);
					}
				}
				finally
				{
					volumeLock?.Dispose();
				}
				int num31 = 0;
				string why2 = "";
				if (DiskPartitionManagerService.NativeWrites && OperatingSystem.IsWindows())
				{
					try
					{
						num31 = NativeDisk.CreatePartition(num23, op.CreateOffset, op.OldSize, text9, out why2);
					}
					catch (Exception ex11)
					{
						why2 = ex11.GetType().Name + ": " + ex11.Message;
					}
					if (num31 <= 0 && string.IsNullOrEmpty(why2))
					{
						why2 = "np=" + num31 + ", fs=" + text9;
					}
				}
				if (num31 > 0)
				{
					DiskPartitionManagerService.AssignLetter(num23, num31, op.NewLetter, log);
				}
				else
				{
					log("  ⓘ Tạo mục phân vùng bằng IOCTL không được (" + why2 + ") → New-Partition + chép lại phần Windows đã xóa");
					(int, string, string) tuple18 = DiskPartitionManagerService.RunPs("New-Partition -DiskNumber " + num23 + " -Offset " + op.CreateOffset + " -Size " + op.OldSize + " | Out-Null", -1);
					if (tuple18.Item1 != 0)
					{
						throw new InvalidOperationException("Đã chép dữ liệu nhưng không tạo được mục phân vùng đích: " + tuple18.Item3);
					}
					num31 = DiskPartitionManagerService.PartitionAt(num23, op.CreateOffset);
					RepairCopy(op, num23, tuple14, dinfo, log);
					if (num31 > 0)
					{
						DiskPartitionManagerService.AssignLetter(num23, num31, op.NewLetter, log);
					}
				}
			}
			finally
			{
				if (resume)
				{
					ResumeBitLocker(op.OldLetter, log);
				}
			}
			log("  ✓ Đã tạo phân vùng bản sao");
			if (op.NewSize <= op.OldSize)
			{
				break;
			}
			(long, long, int) tuple19 = DiskPartitionManagerService.PartitionList(num23).FirstOrDefault(((long Offset, long Size, int Number) x) => x.Offset == op.CreateOffset);
			if (tuple19.Item3 > 0)
			{
				if (op.NewLetter != '\0' && FsOf(op.NewLetter) == "FAT32")
				{
					Fat32ResizeInPlace(new PartitionOperation
					{
						Kind = OpKind.Resize,
						Id = op.Id + "g",
						DiskNumber = num23,
						PartitionNumber = tuple19.Item3,
						OldSize = tuple19.Item2,
						NewSize = op.NewSize,
						OldLetter = op.NewLetter
					}, log);
				}
				else
				{
					DiskPartitionManagerService.ResizeTo(num23, tuple19.Item3, op.NewSize, op.NewLetter, log);
				}
				log("  ✓ Đã mở rộng bản sao lên " + PartFmt.Size(op.NewSize));
			}
			break;
		}
		case OpKind.WipePartition:
		{
			WipeMethod m = (Enum.TryParse<WipeMethod>(op.Value, out var result2) ? result2 : WipeMethod.Zero);
			(long, int) tuple5 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
			var (offset, num6, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			log("  … " + WipeEngine.Name(m) + " trên " + PartFmt.Size(num6) + " - KHÔNG tắt máy");
			using ((op.OldLetter != '\0') ? new VolumeLock(op.OldLetter.ToString()) : null)
			{
				using PhysicalDiskDevice dev2 = new PhysicalDiskDevice(op.DiskNumber, tuple5.Item1, tuple5.Item2);
				int last2 = -1;
				WipeEngine.Run(dev2, offset, num6, m, (double f) =>
				{
					int num35 = (int)(f * 100.0);
					if (num35 / 5 != last2)
					{
						last2 = num35 / 5;
						log("    " + num35 + " %");
					}
				}, ct);
			}
			log("  ✓ Đã xóa sạch + đọc lại kiểm tra. Phân vùng chưa định dạng - dùng \"Định dạng\" nếu muốn dùng lại.");
			break;
		}
		case OpKind.CopyDisk:
			CopyDiskRun(op, log);
			break;
		case OpKind.ConvertKeep:
		{
			string text6 = ((op.FileSystem == "MBR") ? "MBR" : "GPT");
			List<LayoutEntry> list2 = LayoutConvert.Decode(op.Value);
			(long, int) info = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
			List<VolumeLock> list3 = new List<VolumeLock>();
			Dictionary<long, List<char>> dictionary = new Dictionary<long, List<char>>();
			if (OperatingSystem.IsWindows())
			{
				foreach (LayoutEntry item9 in list2)
				{
					try
					{
						dictionary[item9.Offset] = NativeDisk.LettersOf(NativeLayout.VolumeAt(op.DiskNumber, item9.Offset)) ?? new List<char>();
					}
					catch (Exception ex5)
					{
						Diag.Silent("Executor.ConvertLetters", ex5);
					}
				}
			}
			try
			{
				foreach (char item10 in DiskPartitionManagerService.LettersOnDisk(op.DiskNumber))
				{
					list3.Add(new VolumeLock(item10.ToString()));
				}
				if (OperatingSystem.IsWindows())
				{
					foreach (LayoutEntry item11 in list2)
					{
						string text7 = NativeLayout.VolumeAt(op.DiskNumber, item11.Offset);
						List<char> list4 = NativeDisk.LettersOf(text7);
						if (text7 != null && list4 != null && list4.Count == 0)
						{
							list3.Add(new VolumeLock(text7));
						}
					}
				}
				using PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(op.DiskNumber, info.Item1, info.Item2);
				byte[] layout = physicalDiskDevice.GetLayout();
				int num16 = BitConverter.ToInt32(layout, 0);
				List<(long, long)> list5 = LayoutConvert.Entries(layout);
				if (LayoutConvert.TableDigest(layout, text6 == "MBR") != LayoutConvert.TableDigest(list2))
				{
					throw new InvalidOperationException(DiskPartitionExecutor.L("Bảng phân vùng trên ổ đã khác lúc lập kế hoạch (có phân vùng được thêm / xóa / dời / đổi kích thước - có thể Disk Management hoặc phần mềm khác vừa đổi). Chưa thay đổi gì - hãy Đọc lại.", "The disk's partition table changed since planning (a partition was added / removed / moved / resized - Disk Management or another tool may have altered it). Nothing was changed - please Reload."));
				}
				DiskPartitionJournal.Write("convert", "OLDLAYOUT", Convert.ToBase64String(layout));
				ConvertJournal.Begin(new ConvertJournal.Entry
				{
					Disk = op.DiskNumber,
					DiskId = (op.DiskUniqueId ?? ""),
					To = text6,
					Want = LayoutConvert.Encode(list2),
					OldLayout = Convert.ToBase64String(layout),
					When = DateTime.Now.ToString("o")
				});
				physicalDiskDevice.CreateDisk(text6);
				try
				{
					if (text6 == "MBR")
					{
						WipeGptRemnants(physicalDiskDevice, info, list2, log);
					}
					byte[] layout2 = physicalDiskDevice.GetLayout();
					uint num17 = BitConverter.ToUInt32(layout2, 8);
					if (num17 == 0)
					{
						num17 = (uint)new Random().Next(1, int.MaxValue);
					}
					byte[] layout3 = ((text6 == "MBR") ? LayoutConvert.BuildMbr(num17, list2, info.Item2, 0L) : LayoutConvert.BuildGpt(layout2, list2));
					physicalDiskDevice.SetLayout(layout3);
					List<(long, long)> list6 = LayoutConvert.Entries(physicalDiskDevice.GetLayout());
					foreach (LayoutEntry item12 in list2)
					{
						if (!list6.Contains((item12.Offset, item12.Length)))
						{
							throw new InvalidOperationException("Đọc lại bảng mới không thấy phân vùng tại " + item12.Offset);
						}
					}
					ConvertJournal.Done();
				}
				catch (Exception ex6)
				{
					log("  ✖ " + ex6.Message + " → ghi lại bảng phân vùng cũ...");
					physicalDiskDevice.CreateDisk((num16 == 1) ? "GPT" : "MBR");
					for (int num18 = 0; num18 < BitConverter.ToInt32(layout, 4); num18++)
					{
						layout[48 + num18 * 144 + 28] = 1;
					}
					physicalDiskDevice.SetLayout(layout);
					bool flag3 = LayoutConvert.Entries(physicalDiskDevice.GetLayout()).Count == list5.Count;
					log(flag3 ? "  ↺ Đã ghi lại bảng cũ và đọc lại khớp số phân vùng" : "  ✖ Hoàn tác lỗi: ghi bảng cũ chưa khớp - dùng bản sao lưu bảng phân vùng (Xuất nhật ký) để khôi phục");
					if (flag3)
					{
						ConvertJournal.Done();
					}
					throw;
				}
			}
			finally
			{
				foreach (VolumeLock item13 in list3)
				{
					item13.Dispose();
				}
			}
			log("  ✓ Đã chuyển sang " + text6 + ", " + list2.Count + " phân vùng giữ nguyên vị trí");
			RestoreVolumesAfterConvert(op.DiskNumber, list2, dictionary, log);
			break;
		}
		case OpKind.ChangeClusterKeep:
		case OpKind.NtfsToFat32:
		{
			char oldLetter2 = op.OldLetter;
			char auxLetter2 = op.AuxLetter;
			if (oldLetter2 == '\0' || auxLetter2 == '\0')
			{
				throw new InvalidOperationException("Cần ký tự ổ nguồn và ổ chứa tạm.");
			}
			if (char.ToUpperInvariant(oldLetter2) == char.ToUpperInvariant(auxLetter2))
			{
				throw new InvalidOperationException("Ổ chứa tạm phải khác ổ nguồn. Chưa thay đổi gì.");
			}
			string text5 = auxLetter2 + ":\\CA05_TamGiu_" + oldLetter2 + "_" + op.Id;
			(long, long) tuple7 = DiskPartitionManagerService.TreeStats(oldLetter2 + ":\\");
			long num9 = DiskPartitionManagerService.VolumeFree(auxLetter2);
			if (num9 >= 0 && num9 < tuple7.Item2 + 1073741824)
			{
				throw new InvalidOperationException("Ổ " + auxLetter2 + ": không đủ chỗ tạm (" + PartFmt.Size(tuple7.Item2) + "). Chưa thay đổi gì.");
			}
			bool flag = op.Kind == OpKind.NtfsToFat32;
			if (flag && DiskPartitionManagerService.HasFileOver4G(oldLetter2))
			{
				throw new InvalidOperationException("Có tệp lớn hơn 4 GB - FAT32 không chứa được. Chưa thay đổi gì.");
			}
			log("  … Chép " + tuple7.Item1 + " tệp (" + PartFmt.Size(tuple7.Item2) + ") ra " + text5);
			CopyTree(oldLetter2 + ":\\", text5, !flag, log);
			log("  … Định dạng nhanh " + oldLetter2 + ": " + (flag ? "FAT32" : ("NTFS cluster " + op.ClusterSize / 1024 + " KB")));
			var (offset2, num10, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			try
			{
				if (flag && num10 > 34359738368L)
				{
					DiskPartitionManagerService.LockAndDismount(oldLetter2);
					DiskPartitionManagerService.FormatPartition(op.DiskNumber, op.PartitionNumber, offset2, num10, "FAT32", op.Label, op.ClusterSize, full: false, log);
				}
				else
				{
					DiskPartitionManagerService.Format(oldLetter2, op.Label, flag ? "FAT32" : "NTFS", full: false, op.ClusterSize);
				}
			}
			catch (Exception ex2)
			{
				throw new InvalidOperationException(ex2.Message + " - DỮ LIỆU VẪN NGUYÊN trong " + text5 + ".");
			}
			try
			{
				CopyTree(text5, oldLetter2 + ":\\", !flag, log);
			}
			catch (Exception ex3)
			{
				throw new InvalidOperationException(ex3.Message + " - DỮ LIỆU VẪN NGUYÊN trong " + text5 + ".");
			}
			try
			{
				Directory.Delete(text5, recursive: true);
			}
			catch (Exception)
			{
				log("  ⚠ Chưa xóa được thư mục tạm " + text5 + " - xóa tay sau.");
			}
			log("  ✓ Xong - dữ liệu đã chép trả + xác minh SHA-256");
			break;
		}
		case OpKind.DynamicToBasic:
			DiskPartitionManagerService.DiskPartScript("select disk " + op.DiskNumber + "\r\nconvert basic\r\n");
			break;
		case OpKind.Mbr2Gpt:
		{
			int num7 = DiskPartitionManagerService.Run("mbr2gpt.exe", "/validate /disk:" + op.DiskNumber + " /allowFullOS", out var output4);
			if (num7 != 0)
			{
				throw new InvalidOperationException("mbr2gpt /validate không đạt (mã " + num7 + "): " + LastLines(output4) + " Chưa thay đổi gì.");
			}
			log("  ✓ mbr2gpt /validate đạt");
			int num8 = DiskPartitionManagerService.Run("mbr2gpt.exe", "/convert /disk:" + op.DiskNumber + " /allowFullOS", out var output5);
			if (num8 != 0)
			{
				throw new InvalidOperationException("mbr2gpt /convert lỗi (mã " + num8 + "): " + LastLines(output5));
			}
			log("  ✓ Đã chuyển sang GPT. TRƯỚC KHI khởi động lại: vào BIOS / UEFI đổi chế độ khởi động sang UEFI (tắt CSM / Legacy), nếu không máy sẽ không khởi động.");
			break;
		}
		case OpKind.RebuildBoot:
		{
			string text = Environment.GetEnvironmentVariable("windir") ?? "C:\\Windows";
			int num = DiskPartitionManagerService.Run("bcdboot.exe", "\"" + text + "\" /f ALL", out var output);
			if (num != 0)
			{
				throw new InvalidOperationException("bcdboot lỗi (mã " + num + "): " + LastLines(output));
			}
			log("  ✓ bcdboot: đã dựng lại tệp khởi động + BCD");
			if (op.FileSystem == "MBR")
			{
				string text2 = Path.Combine(text, "System32", "bootsect.exe");
				if (File.Exists(text2))
				{
					int num2 = DiskPartitionManagerService.Run(text2, "/nt60 SYS /mbr", out var output2);
					log((num2 == 0) ? "  ✓ bootsect: đã ghi lại mã khởi động MBR" : ("  ⚠ bootsect lỗi (mã " + num2 + "): " + LastLines(output2)));
				}
				else
				{
					log("  ⓘ Máy không có bootsect.exe - mã khởi động MBR chưa ghi lại (bcdboot đã xong). Dùng đĩa cài Windows → bootrec /fixmbr nếu cần.");
				}
			}
			break;
		}
		case OpKind.SetHidden:
		{
			int dd = op.DiskNumber;
			int pp = op.PartitionNumber;
			bool mbr = op.AuxLetter == 'M';
			int t = ((op.OldValue.Length > 0) ? Convert.ToInt32(op.OldValue, 16) : 0);
			char L = op.OldLetter;
			if (OperatingSystem.IsWindows() && NativeDisk.TryReadMbrType(dd, pp, out var mbr2, out var type))
			{
				if (mbr2 != mbr || (mbr2 && type != t))
				{
					log("  ⓘ Mã loại phân vùng đọc lại từ ổ: " + (mbr2 ? ("MBR 0x" + type.ToString("X2")) : "GPT") + " (hàng đợi ghi " + (mbr ? ("MBR 0x" + t.ToString("X2")) : "GPT") + ")");
				}
				mbr = mbr2;
				if (mbr2)
				{
					t = type;
				}
			}
			if (op.Value == "1")
			{
				if (L != '\0')
				{
					DiskPartitionManagerService.DismountForDelete(L, log);
					DiskPartitionManagerService.RemoveLetter(dd, pp, L);
				}
				if (L != '\0')
				{
					local.Push(new Undo
					{
						Text = "Gắn lại ký tự " + L + ":",
						Do = () =>
						{
							DiskPartitionManagerService.AssignLetter(dd, pp, L, null);
						}
					});
				}
				DiskPartitionManagerService.SetHidden(dd, pp, hide: true, mbr, t);
				local.Push(new Undo
				{
					Text = "Bỏ ẩn phân vùng " + pp,
					Do = () =>
					{
						DiskPartitionManagerService.SetHidden(dd, pp, hide: false, mbr, DiskPartitionManagerService.HiddenMbrType(t, hide: true));
					}
				});
			}
			else
			{
				DiskPartitionManagerService.SetHidden(dd, pp, hide: false, mbr, t);
				local.Push(new Undo
				{
					Text = "Ẩn lại phân vùng " + pp,
					Do = () =>
					{
						DiskPartitionManagerService.SetHidden(dd, pp, hide: true, mbr, DiskPartitionManagerService.HiddenMbrType(t, hide: false));
					}
				});
				DiskPartitionManagerService.RefreshStorageCache();
				DiskPartitionManagerService.AssignLetter(dd, pp, op.NewLetter, log);
			}
			break;
		}
		case OpKind.SetActive:
		{
			bool on = op.Value == "1";
			int dd2 = op.DiskNumber;
			int pp2 = op.PartitionNumber;
			DiskPartitionManagerService.SetActive(dd2, pp2, on);
			int prev = op.AuxPartition;
			local.Push(new Undo
			{
				Text = "Trả lại cờ Active",
				Do = () =>
				{
					if (prev > 0)
					{
						DiskPartitionManagerService.SetActive(dd2, prev, on: true);
					}
					else
					{
						DiskPartitionManagerService.SetActive(dd2, pp2, !on);
					}
				}
			});
			break;
		}
		case OpKind.SetMbrKind:
		{
			bool toL = op.Value == "L";
			(long, int) tuple12 = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
			var (num20, num21, _) = DiskPartitionManagerService.CurrentPartition(op.DiskNumber, op.PartitionNumber);
			using (PhysicalDiskDevice physicalDiskDevice2 = new PhysicalDiskDevice(op.DiskNumber, tuple12.Item1, tuple12.Item2))
			{
				byte[] layout4 = MbrChain.SetKind(physicalDiskDevice2.GetLayout(), num20, num21, toL, tuple12.Item1, tuple12.Item2, out var why) ?? throw new InvalidOperationException("Không đổi được: " + why + ". Chưa thay đổi gì.");
				physicalDiskDevice2.SetLayout(layout4);
				byte[] layout5 = physicalDiskDevice2.GetLayout();
				int num22 = LayoutPatcher.FindByOffset(layout5, num20, num21);
				if (num22 < 0)
				{
					throw new InvalidOperationException("Đọc lại bảng: không thấy phân vùng ở vị trí cũ - Đọc lại rồi kiểm tra.");
				}
				if (MbrChain.IsLogical(layout5, num22) != toL)
				{
					throw new InvalidOperationException("Đọc lại bảng: phân vùng chưa đổi kiểu.");
				}
			}
			log("  ✓ Đã đặt " + ((op.OldLetter != '\0') ? (op.OldLetter + ": ") : "") + "thành phân vùng " + (toL ? "LOGIC" : "CHÍNH") + " (chỉ sửa bảng, dữ liệu không đổi)");
			int dd4 = op.DiskNumber;
			long so = num20;
			long ss = num21;
			local.Push(new Undo
			{
				Text = "Trả lại kiểu phân vùng",
				Do = () =>
				{
					(long, int) tuple30 = DiskPartitionManagerService.DiskInfo(dd4);
					using PhysicalDiskDevice physicalDiskDevice6 = new PhysicalDiskDevice(dd4, tuple30.Item1, tuple30.Item2);
					byte[] array3 = MbrChain.SetKind(physicalDiskDevice6.GetLayout(), so, ss, !toL, tuple30.Item1, tuple30.Item2, out var _);
					if (array3 != null)
					{
						physicalDiskDevice6.SetLayout(array3);
					}
				}
			});
			break;
		}
		case OpKind.ChangeType:
		{
			DiskPartitionManagerService.SetType(op.DiskNumber, op.PartitionNumber, (op.AuxLetter == 'M') ? "MBR" : "GPT", op.Value);
			int dd3 = op.DiskNumber;
			int pp3 = op.PartitionNumber;
			string old2 = op.OldValue;
			string st = ((op.AuxLetter == 'M') ? "MBR" : "GPT");
			if (old2.Length > 0)
			{
				local.Push(new Undo
				{
					Text = "Trả lại mã loại cũ " + old2,
					Do = () =>
					{
						DiskPartitionManagerService.SetType(dd3, pp3, st, old2);
					}
				});
			}
			break;
		}
		case OpKind.ChangeSerial:
		{
			RefuseBitLocker(op.OldLetter);
			string old = VolumeSerial.Apply(op.OldLetter, op.FileSystem, VolumeSerial.Parse(op.Value));
			log("  ✓ Serial " + old + " → " + op.Value);
			char L2 = op.OldLetter;
			string fs = op.FileSystem;
			local.Push(new Undo
			{
				Text = "Trả lại serial " + old,
				Do = () =>
				{
					VolumeSerial.Apply(L2, fs, VolumeSerial.Parse(old));
				}
			});
			break;
		}
		case OpKind.ConvertToNtfs:
			RefuseBitLocker(op.OldLetter);
			DiskPartitionManagerService.ConvertToNtfs(op.OldLetter, op.Label);
			break;
		case OpKind.DeleteAll:
			DiskPartitionManagerService.DeleteAll(op.DiskNumber);
			break;
		case OpKind.WipeDisk:
		{
			WipeMethod wipeMethod = (Enum.TryParse<WipeMethod>(op.Value, out var result) ? result : WipeMethod.Zero);
			if (wipeMethod == WipeMethod.Zero)
			{
				log("  … Ghi số 0 lên toàn bộ ổ (diskpart clean all) - ổ lớn có thể mất nhiều giờ, KHÔNG tắt máy");
				DiskPartitionManagerService.Wipe(op.DiskNumber);
				break;
			}
			DiskPartitionManagerService.DeleteAll(op.DiskNumber);
			(long, int) tuple = DiskPartitionManagerService.DiskInfo(op.DiskNumber);
			log("  … " + WipeEngine.Name(wipeMethod) + " trên toàn bộ " + PartFmt.Size(tuple.Item1) + " - KHÔNG tắt máy");
			using PhysicalDiskDevice dev = new PhysicalDiskDevice(op.DiskNumber, tuple.Item1, tuple.Item2);
			int last = -1;
			WipeEngine.Run(dev, 0L, tuple.Item1 / tuple.Item2 * tuple.Item2, wipeMethod, (double f) =>
			{
				int num35 = (int)(f * 100.0);
				if (num35 / 5 != last)
				{
					last = num35 / 5;
					log("    " + num35 + " %");
				}
			}, ct);
			break;
		}
		case OpKind.ConvertStyle:
			DiskPartitionManagerService.ConvertStyle(op.DiskNumber, op.FileSystem);
			break;
		case OpKind.InitDisk:
			DiskPartitionManagerService.InitDisk(op.DiskNumber, op.FileSystem);
			break;
		case OpKind.Delete:
			if (op.OldLetter != '\0')
			{
				DiskPartitionManagerService.DismountForDelete(op.OldLetter, log);
			}
			DiskPartitionManagerService.Remove(op.DiskNumber, op.PartitionNumber);
			break;
		}
	}
}
