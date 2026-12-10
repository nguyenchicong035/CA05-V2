using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace SysInfoWpf.Services.Partition;

public static class NativeBootService
{
	public sealed class Outcome
	{
		public List<(bool Ok, string Id, string Error)> Results = new List<(bool, string, string)>();

		public List<PartitionOperation> Remaining = new List<PartitionOperation>();

		public List<PartitionOperation> BootOps = new List<PartitionOperation>();

		public string Text = "";

		public bool AllOk
		{
			get
			{
				if (Results.Count > 0)
				{
					return Results.All(((bool Ok, string Id, string Error) r) => r.Ok);
				}
				return false;
			}
		}
	}

	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	private struct TokenPrivileges
	{
		public uint Count;

		public long Luid;

		public uint Attributes;
	}

	public const string ResumeArg = "--boot-resume";

	public const string NativeName = "qa98native";

	private const string SmKey = "SYSTEM\\CurrentControlSet\\Control\\Session Manager";

	private const string RunOnceKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce";

	private const string RunOnceName = "CA05BootResume";

	private const string PowerKey = "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power";

	private static readonly JsonSerializerOptions Jopt = new JsonSerializerOptions
	{
		IncludeFields = true,
		WriteIndented = true
	};

	public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "CA05Boot");

	public static string NativePath => Path.Combine(Environment.SystemDirectory, "qa98native.exe");

	private static string JobPath => Path.Combine(Environment.SystemDirectory, "qa98job.dat");

	private static string LegacyJobPath => Path.Combine(Dir, "job.txt");

	private static string ResultPath => Path.Combine(Dir, "result.txt");

	private static string QueuePath => Path.Combine(Dir, "queue.json");

	private static string BootOpsPath => Path.Combine(Dir, "bootops.json");

	private static string HiberbootPath => Path.Combine(Dir, "hiberboot.txt");

	public static bool IsScheduled
	{
		get
		{
			try
			{
				using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager"))
				{
					if (!((registryKey?.GetValue("BootExecute") as string[]) ?? new string[0]).Any((string x) => x.TrimStart().StartsWith("qa98native", StringComparison.OrdinalIgnoreCase)))
					{
						return false;
					}
				}
				return JobPending(JobPath) || JobPending(LegacyJobPath);
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private static bool JobRunning(string p)
	{
		try
		{
			return File.Exists(p) && File.ReadAllText(p).StartsWith("RUNNING", StringComparison.Ordinal);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool JobPending(string p)
	{
		try
		{
			return File.Exists(p) && File.ReadAllText(p).StartsWith("CA05JOB", StringComparison.Ordinal);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static string NeedsBootReason(PartitionOperation op)
	{
		if ((op.Kind == OpKind.Resize || op.Kind == OpKind.Split) && op.NewSize > 0 && op.NewSize < op.OldSize && op.OldLetter != '\0')
		{
			if (NativeDisk.UsedBeyond(op.OldLetter, op.NewSize) == 0L)
			{
				return "";
			}
			(bool? Has, string Name) tuple = NativeDisk.HardBlockerBeyond(op.OldLetter, op.NewSize);
			bool? item = tuple.Has;
			string item2 = tuple.Name;
			char c = DiskPartitionManagerService.SystemLetter();
			bool flag = c != '\0' && char.ToUpperInvariant(op.OldLetter) == char.ToUpperInvariant(c);
			if (item == false)
			{
				return "";
			}
			if (item == true && !flag && item2.TrimStart('\\').StartsWith("$", StringComparison.Ordinal) && IsNtfs(op.OldLetter) && !PagefileOn(op.OldLetter) && LockProbe.Test(op.OldLetter).Length == 0)
			{
				return "";
			}
			if (item == true)
			{
				if (!flag)
				{
					return "ổ " + op.OldLetter + ": " + item2 + " nằm ở vùng bị cắt - không dời được khi Windows đang chạy";
				}
				return "ổ Windows " + op.OldLetter + ": " + item2 + " nằm ở vùng bị cắt - không dời được khi Windows đang chạy";
			}
			if (flag)
			{
				return "ổ Windows " + op.OldLetter + ": chưa xác định được tệp ở vùng bị cắt - thu nhỏ trước khi Windows khởi động";
			}
			if (PagefileOn(op.OldLetter))
			{
				return "ổ " + op.OldLetter + ": có tệp hoán trang (pagefile) nằm ở vùng bị cắt";
			}
			return "";
		}
		if (op.Kind != OpKind.Move || op.MetadataOnly || op.OldLetter == '\0')
		{
			return "";
		}
		if (PagefileOn(op.OldLetter))
		{
			return "ổ " + op.OldLetter + ": đang chứa tệp hoán trang (pagefile)";
		}
		string text = LockProbe.Test(op.OldLetter);
		if (text.Length != 0)
		{
			return "ổ " + op.OldLetter + ": " + text;
		}
		return "";
	}

	public static bool IsHard(PartitionOperation op)
	{
		return op.Kind == OpKind.Move;
	}

	private static bool IsNtfs(char letter)
	{
		try
		{
			return string.Equals(new DriveInfo(letter + ":\\").DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static int IndexOfNumber(byte[] lay, int number)
	{
		for (int i = 0; i < LayoutPatcher.Count(lay); i++)
		{
			if (BitConverter.ToInt32(lay, 48 + i * 144 + 24) == number && LayoutPatcher.Length(lay, i) > 0)
			{
				return i;
			}
		}
		return -1;
	}

	public static bool PagefileOn(char letter)
	{
		return NativeDisk.PagefileOn(letter);
	}

	public static void Schedule(IList<PartitionOperation> bootOps, IList<PartitionOperation> after, Action<string> log)
	{
		if (bootOps.Count == 0)
		{
			throw new ArgumentException("Không có bước nào cần khởi động lại.");
		}
		if (PartitionMover.Blocked())
		{
			throw new InvalidOperationException("Đang có lần dời phân vùng dở dang - hãy Chạy tiếp / Hoàn tác trước.");
		}
		Directory.CreateDirectory(Dir);
		string[] files = Directory.GetFiles(Dir, "move_*");
		foreach (string p in files)
		{
			MoveJournal moveJournal = TryLoad(p);
			if (moveJournal != null && moveJournal.State == "done")
			{
				SafeDelete(p);
			}
		}
		List<BootJob.Item> list = new List<BootJob.Item>();
		List<(MoveJournal, string)> list2 = new List<(MoveJournal, string)>();
		List<char> list3 = new List<char>();
		HashSet<int> hashSet = new HashSet<int>();
		Dictionary<(int, int), (long, long)> dictionary = new Dictionary<(int, int), (long, long)>();
		foreach (PartitionOperation op in bootOps)
		{
			op.DiskNumber = DiskPartitionManagerService.ResolveDisk(op.DiskNumber, op.DiskUniqueId, log);
			(string, long, int, List<(long, long, int)>) tuple = DiskPartitionManagerService.DiskSnapshot(op.DiskNumber);
			DiskIdentity.Require(op.DiskUniqueId, DiskPartitionManagerService.IdSameScheme(op.DiskNumber, op.DiskUniqueId, tuple.Item1), op.DiskNumber);
			byte[] layout;
			using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(op.DiskNumber, tuple.Item2, tuple.Item3))
			{
				layout = physicalDiskDevice.GetLayout();
			}
			bool gpt = BitConverter.ToInt32(layout, 0) == 1;
			bool flag = hashSet.Add(op.DiskNumber);
			DiskFingerprint diskFingerprint = DiskFingerprint.Parse(DiskPartitionManagerService.IdSameScheme(op.DiskNumber, op.DiskUniqueId, tuple.Item1));
			string label = BootJob.Ascii(((diskFingerprint.Model.Length > 0) ? diskFingerprint.Model : ("Disk " + op.DiskNumber)) + (DiskFingerprint.ValidSerial(DiskFingerprint.NormSerial(diskFingerprint.Serial)) ? (" / " + DiskFingerprint.NormSerial(diskFingerprint.Serial)) : ""), 60);
			string desc = BootJob.Ascii(op.Description, 95);
			(int, int) key = (op.DiskNumber, op.PartitionNumber);
			long item;
			long item2;
			int num;
			if (dictionary.TryGetValue(key, out var value))
			{
				item = value.Item1;
				item2 = value.Item2;
				num = IndexOfNumber(layout, op.PartitionNumber);
			}
			else
			{
				(long, long, int) tuple2 = tuple.Item4.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Number == op.PartitionNumber);
				if (tuple2.Item2 <= 0)
				{
					throw new InvalidOperationException("Không còn phân vùng " + op.PartitionNumber + ". Chưa lên lịch gì.");
				}
				if (op.SourceOffset > 0 && tuple2.Item1 != op.SourceOffset)
				{
					throw new InvalidOperationException("Vị trí phân vùng " + op.PartitionNumber + " đã khác lúc xếp hàng. Chưa lên lịch gì.");
				}
				if (op.OldSize > 0 && Math.Abs(tuple2.Item2 - op.OldSize) > 1048576)
				{
					throw new InvalidOperationException("Kích thước phân vùng " + op.PartitionNumber + " đã khác lúc xếp hàng. Chưa lên lịch gì.");
				}
				item = tuple2.Item1;
				item2 = tuple2.Item2;
				num = LayoutPatcher.FindByOffset(layout, item, item2);
			}
			if (num < 0)
			{
				throw new InvalidOperationException("Không thấy phân vùng " + op.PartitionNumber + " trong bảng phân vùng. Chưa lên lịch gì.");
			}
			if (op.Kind == OpKind.Move && !op.MetadataOnly)
			{
				if (flag)
				{
					string text = LayoutPatcher.CheckNewGeometry(layout, num, op.CreateOffset, item2, tuple.Item2);
					if (text.Length > 0)
					{
						throw new InvalidOperationException(text + " Chưa lên lịch gì.");
					}
				}
				BootJob.Item item3 = new BootJob.Item
				{
					Id = op.Id,
					Kind = "move",
					Label = label,
					Desc = desc,
					Disk = op.DiskNumber,
					Part = op.PartitionNumber,
					Sector = tuple.Item3,
					DiskSize = tuple.Item2,
					OldOff = item,
					Len = item2,
					NewOff = op.CreateOffset,
					NewLen = item2,
					Chunk = BlockMoveEngine.ChunkFor(op.CreateOffset - item, Math.Max(512, tuple.Item3)),
					DiskId = LayoutPatcher.DiskIdBytes(layout),
					OrigType = LayoutPatcher.GetTypeBytes(layout, num),
					HideType = BootJob.HideType(gpt),
					Bitmap = true,
					Hide = true
				};
				list.Add(item3);
				MoveJournal item4 = new MoveJournal
				{
					Id = op.Id,
					DiskId = op.DiskUniqueId,
					DiskNumber = op.DiskNumber,
					PartitionNumber = op.PartitionNumber,
					OldOffset = item3.OldOff,
					NewOffset = item3.NewOff,
					Length = item3.Len,
					ChunkSize = (int)item3.Chunk,
					BootScheduled = true,
					OrigTypeHex = BootJob.Hex(item3.OrigType),
					HideTypeHex = BootJob.Hex(item3.HideType)
				};
				list2.Add((item4, Path.Combine(Dir, "move_" + op.Id + ".json")));
				dictionary[key] = (item3.NewOff, item3.NewLen);
				log("  ✓ Lên lịch: dời phân vùng " + op.PartitionNumber + " (ổ " + op.DiskNumber + ") " + item3.OldOff / 1048576 + " MB → " + item3.NewOff / 1048576 + " MB - chạy lúc khởi động lại");
			}
			else
			{
				if (op.Kind != OpKind.Resize || op.NewSize <= 0 || op.NewSize >= op.OldSize)
				{
					throw new InvalidOperationException("Bước \"" + op.Description + "\" không chạy được lúc khởi động. Chưa lên lịch gì.");
				}
				long num2 = PartFmt.AlignDown(op.NewSize);
				if (num2 < 67108864 || num2 >= item2)
				{
					throw new InvalidOperationException("Kích thước mới không hợp lệ cho \"" + op.Description + "\". Chưa lên lịch gì.");
				}
				if (flag && op.OldLetter != '\0' && !IsNtfs(op.OldLetter))
				{
					throw new InvalidOperationException("Ổ " + op.OldLetter + ": không phải NTFS - chế độ khởi động lại chỉ thu nhỏ NTFS. Chưa lên lịch gì.");
				}
				if (op.AllowDeleteShadows && op.OldLetter != '\0')
				{
					list3.Add(op.OldLetter);
				}
				list.Add(new BootJob.Item
				{
					Id = op.Id,
					Kind = "shrink",
					Label = label,
					Desc = desc,
					Disk = op.DiskNumber,
					Part = op.PartitionNumber,
					Sector = tuple.Item3,
					DiskSize = tuple.Item2,
					OldOff = item,
					Len = item2,
					NewOff = item,
					NewLen = num2,
					Chunk = 0L,
					DiskId = LayoutPatcher.DiskIdBytes(layout),
					OrigType = LayoutPatcher.GetTypeBytes(layout, num),
					HideType = new byte[16],
					Bitmap = false,
					Hide = false
				});
				dictionary[key] = (item, num2);
				log("  ✓ Lên lịch: thu nhỏ " + ((op.OldLetter != '\0') ? (op.OldLetter + ": ") : ("phân vùng " + op.PartitionNumber + " ")) + "(ổ " + op.DiskNumber + ") " + PartFmt.Size(item2) + " → " + PartFmt.Size(num2) + " - chạy lúc khởi động lại");
			}
		}
		foreach (char item5 in list3.Distinct())
		{
			int num3 = DiskPartitionManagerService.Run("vssadmin.exe", "delete shadows /for=" + item5 + ": /all /quiet", out var output);
			log((num3 == 0) ? ("  ✓ Đã xóa bản sao bóng / điểm khôi phục cũ của ổ " + item5 + ": (đã cho phép)") : ("  ⚠ vssadmin không xóa được bản sao bóng ổ " + item5 + ": (mã " + num3 + ") " + (output ?? "").Trim()));
		}
		try
		{
			InstallNative();
			foreach (var (moveJournal2, text2) in list2)
			{
				SafeDelete(text2 + ".log");
				moveJournal2.Save(text2);
			}
			SafeDelete(LegacyJobPath);
			WriteAtomic(JobPath, Encoding.ASCII.GetBytes(BootJob.Format(list)));
			SafeDelete(ResultPath);
			WriteAtomic(QueuePath, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(after.ToList(), Jopt)));
			WriteAtomic(BootOpsPath, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(bootOps.ToList(), Jopt)));
			DisableFastStartup(log);
			SetBootExecute(add: true);
		}
		catch (Exception)
		{
			try
			{
				Cancel();
			}
			catch (Exception ex2)
			{
				Diag.Silent("NativeBootService.Catch", ex2);
			}
			throw;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce");
			registryKey.SetValue("CA05BootResume", "\"" + Environment.ProcessPath + "\" --boot-resume", RegistryValueKind.String);
		}
		catch (Exception ex3)
		{
			log("  ⚠ Không đặt được tự mở app sau khởi động (" + ex3.Message + ") - hãy tự mở CA05 sau khi Windows vào.");
		}
		PartitionLog.Line("BOOT: đã lên lịch " + list.Count + " bước lúc khởi động (" + string.Join(", ", list.Select((BootJob.Item x) => x.Kind)) + "); " + after.Count + " thao tác chạy tiếp sau đó");
		log("  ✓ Đã đăng ký chạy lúc khởi động (BootExecute, như MiniTool). Khởi động lại máy để thực hiện.");
	}

	private static void DisableFastStartup(Action<string> log)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power", writable: true);
			if (registryKey?.GetValue("HiberbootEnabled") is int num && num != 0)
			{
				if (!File.Exists(HiberbootPath))
				{
					File.WriteAllText(HiberbootPath, num.ToString());
				}
				registryKey.SetValue("HiberbootEnabled", 0, RegistryValueKind.DWord);
				log("  ✓ Tạm tắt Fast Startup (khởi động nhanh) cho tới khi xong - để lần khởi động lại là khởi động ĐẦY ĐỦ");
			}
		}
		catch (Exception ex)
		{
			log("  ⚠ Không tạm tắt được Fast Startup (" + ex.Message + ") - hãy dùng Restart (không dùng Shut down) để chạy thao tác.");
		}
	}

	public static void RestoreFastStartup()
	{
		try
		{
			if (!File.Exists(HiberbootPath))
			{
				return;
			}
			if (int.TryParse(File.ReadAllText(HiberbootPath).Trim(), out var result))
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power", writable: true);
				registryKey?.SetValue("HiberbootEnabled", result, RegistryValueKind.DWord);
			}
			File.Delete(HiberbootPath);
		}
		catch (Exception ex)
		{
			PartitionLog.Line("⚠ Trả Fast Startup lỗi: " + ex.Message);
		}
	}

	public static void Cancel()
	{
		SetBootExecute(add: false);
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
			registryKey?.DeleteValue("CA05BootResume", throwOnMissingValue: false);
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeBootService.Catch", ex);
		}
		SafeDelete(JobPath);
		SafeDelete(LegacyJobPath);
		SafeDelete(QueuePath);
		SafeDelete(BootOpsPath);
		RestoreFastStartup();
		foreach (string item in SafeFiles("move_*.json"))
		{
			MoveJournal moveJournal = TryLoad(item);
			if (moveJournal != null && moveJournal.BootScheduled && moveJournal.ChunksDone == 0L && moveJournal.IntentChunk < 0 && !moveJournal.Hidden && !moveJournal.CopyDone)
			{
				SafeDelete(item);
				SafeDelete(item + ".log");
				SafeDelete(item + ".bak");
			}
		}
		SafeDelete(NativePath);
		PartitionLog.Line("BOOT: đã hủy lịch chạy lúc khởi động");
	}

	public static Outcome TakeOutcome(Action<string> log)
	{
		if (!File.Exists(ResultPath))
		{
			return null;
		}
		Outcome o = new Outcome();
		string text = "";
		try
		{
			text = File.ReadAllText(ResultPath);
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeBootService.Catch", ex);
		}
		o.Results = BootJob.ParseResult(text);
		StringBuilder stringBuilder = new StringBuilder();
		List<PartitionOperation> bootOps = new List<PartitionOperation>();
		try
		{
			if (File.Exists(BootOpsPath))
			{
				bootOps = JsonSerializer.Deserialize<List<PartitionOperation>>(File.ReadAllText(BootOpsPath), Jopt) ?? bootOps;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("NativeBootService.Catch", ex2);
		}
		o.BootOps = bootOps;
		foreach (var r in o.Results.ToList())
		{
			PartitionOperation partitionOperation = bootOps.FirstOrDefault((PartitionOperation x) => x.Id == r.Id);
			if (partitionOperation == null && r.Id == "boot")
			{
				stringBuilder.AppendLine("✖ Chương trình màn hình đen dừng an toàn, CHƯA thay đổi gì trên ổ: " + r.Error);
				continue;
			}
			if (partitionOperation != null && partitionOperation.Kind == OpKind.Resize)
			{
				string text2 = "Thu nhỏ " + ((partitionOperation.OldLetter != '\0') ? (partitionOperation.OldLetter + ":") : ("phân vùng " + partitionOperation.PartitionNumber)) + " lúc khởi động → " + PartFmt.Size(PartFmt.AlignDown(partitionOperation.NewSize));
				if (!r.Ok)
				{
					stringBuilder.AppendLine("✖ " + text2 + ": " + r.Error + " - kích thước GIỮ NGUYÊN, dữ liệu không đổi.");
				}
				else if (r.Error == "FSONLY")
				{
					try
					{
						FinishShrinkTable(partitionOperation, log);
						stringBuilder.AppendLine("✓ " + text2 + ": xong (độ dài phân vùng hoàn tất trong Windows)");
					}
					catch (Exception ex3)
					{
						stringBuilder.AppendLine("✖ " + text2 + ": hệ thống tệp đã thu nhỏ nhưng chưa sửa được bảng phân vùng (" + ex3.Message + ") - dữ liệu an toàn.");
						o.Results[o.Results.IndexOf(r)] = (false, r.Id, ex3.Message);
					}
				}
				else
				{
					stringBuilder.AppendLine("✓ " + text2 + ": xong");
				}
				continue;
			}
			string path = Path.Combine(Dir, "move_" + r.Id + ".json");
			stringBuilder.AppendLine((r.Ok ? "✓ " : "✖ ") + "Dời lúc khởi động (" + r.Id + "): " + (r.Ok ? "xong" : r.Error));
			if (!r.Ok)
			{
				continue;
			}
			int idx = bootOps.FindIndex((PartitionOperation x) => x.Id == r.Id);
			List<PartitionOperation> source = ((idx < 0) ? new List<PartitionOperation>() : (from x in bootOps.Skip(idx + 1)
				where x.DiskNumber == bootOps[idx].DiskNumber && x.PartitionNumber == bootOps[idx].PartitionNumber && o.Results.Any(((bool Ok, string Id, string Error) rr) => rr.Id == x.Id && rr.Ok)
				select x).ToList());
			long finalLength = (from x in source
				where x.Kind == OpKind.Resize && x.NewSize > 0
				select PartFmt.AlignDown(x.NewSize)).DefaultIfEmpty(-1L).Last();
			try
			{
				PartitionMover.FinishBoot(path, log, finalLength, source.Any((PartitionOperation x) => x.Kind == OpKind.Move));
			}
			catch (Exception ex4)
			{
				stringBuilder.AppendLine("  ⚠ Hoàn tất nhật ký lỗi: " + ex4.Message);
				o.Results[o.Results.IndexOf(r)] = (false, r.Id, ex4.Message);
			}
		}
		foreach (PartitionOperation item in bootOps.Where((PartitionOperation b) => !o.Results.Any(((bool Ok, string Id, string Error) tuple) => tuple.Id == b.Id)))
		{
			stringBuilder.AppendLine("– Chưa chạy (bước trước lỗi): " + item.Description);
			string text3 = Path.Combine(Dir, "move_" + item.Id + ".json");
			MoveJournal moveJournal = TryLoad(text3);
			if (moveJournal != null && moveJournal.ChunksDone == 0L && moveJournal.IntentChunk < 0 && !moveJournal.Hidden && !moveJournal.CopyDone)
			{
				SafeDelete(text3);
				SafeDelete(text3 + ".log");
				SafeDelete(text3 + ".bak");
			}
			if (o.Results.Count > 0 && o.Results.All(((bool Ok, string Id, string Error) tuple) => tuple.Ok))
			{
				o.Results.Add((false, item.Id, "chưa chạy"));
			}
		}
		try
		{
			string path2 = Path.Combine(Dir, "run.log");
			if (File.Exists(path2))
			{
				foreach (string item2 in File.ReadAllLines(path2).TakeLast(40))
				{
					PartitionLog.Line("BOOT| " + item2);
				}
			}
		}
		catch (Exception ex5)
		{
			Diag.Silent("NativeBootService.Catch", ex5);
		}
		if (o.AllOk && File.Exists(QueuePath))
		{
			try
			{
				o.Remaining = JsonSerializer.Deserialize<List<PartitionOperation>>(File.ReadAllText(QueuePath), Jopt) ?? new List<PartitionOperation>();
			}
			catch (Exception ex6)
			{
				Diag.Silent("NativeBootService.Catch", ex6);
			}
			foreach (PartitionOperation item3 in o.Remaining)
			{
				try
				{
					item3.DiskNumber = DiskPartitionManagerService.ResolveDisk(item3.DiskNumber, item3.DiskUniqueId, log);
					if (item3.DestDisk >= 0 && item3.DestDiskId.Length > 0)
					{
						item3.DestDisk = DiskPartitionManagerService.ResolveDisk(item3.DestDisk, item3.DestDiskId, log);
					}
				}
				catch (Exception ex7)
				{
					Diag.Silent("NativeBootService.Catch", ex7);
				}
			}
		}
		try
		{
			File.Move(ResultPath, Path.Combine(Dir, "result_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), overwrite: true);
		}
		catch (Exception ex8)
		{
			Diag.Silent("NativeBootService.Catch", ex8);
		}
		SafeDelete(QueuePath);
		SafeDelete(JobPath);
		SafeDelete(LegacyJobPath);
		SafeDelete(BootOpsPath);
		RestoreFastStartup();
		SetBootExecute(add: false);
		if (!PartitionMover.Blocked())
		{
			SafeDelete(NativePath);
		}
		o.Text = stringBuilder.ToString().TrimEnd();
		PartitionLog.Line("BOOT: kết quả - " + o.Text.Replace("\n", " | "));
		return o;
	}

	public static string TakeInterrupted()
	{
		try
		{
			bool flag = JobRunning(JobPath) || JobRunning(LegacyJobPath);
			if (File.Exists(ResultPath) || (!flag && !JobPending(JobPath) && !JobPending(LegacyJobPath)))
			{
				return null;
			}
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager"))
			{
				if (((registryKey?.GetValue("BootExecute") as string[]) ?? new string[0]).Any((string x) => x.TrimStart().StartsWith("qa98native", StringComparison.OrdinalIgnoreCase)))
				{
					return null;
				}
			}
			SafeDelete(JobPath);
			SafeDelete(LegacyJobPath);
			SafeDelete(QueuePath);
			SafeDelete(BootOpsPath);
			try
			{
				using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
				registryKey2?.DeleteValue("CA05BootResume", throwOnMissingValue: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("NativeBootService.Catch", ex);
			}
			RestoreFastStartup();
			if (!PartitionMover.Blocked())
			{
				SafeDelete(NativePath);
			}
			PartitionLog.Line("BOOT: lần chạy lúc khởi động bị gián đoạn - đã dọn lịch");
			return "Lần chạy thao tác phân vùng trước khi Windows khởi động đã bị GIÁN ĐOẠN (mất điện / tắt máy giữa chừng). Windows vẫn khởi động bình thường.\n• Thu nhỏ ổ: NTFS tự phục hồi - kích thước giữ nguyên nếu chưa xong, dữ liệu không mất.\n• Dời phân vùng: nếu đã bắt đầu, banner đỏ \"Chạy tiếp / Hoàn tác\" xuất hiện phía trên.\nHãy kiểm tra bố cục rồi xếp lại thao tác nếu cần.";
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static void InstallNative()
	{
		byte[] array;
		using (Stream stream = typeof(NativeBootService).Assembly.GetManifestResourceStream("SysInfoWpf.Data.qa98native.exe"))
		{
			if (stream == null)
			{
				throw new InvalidOperationException("Bản build thiếu qa98native.exe (Data\\qa98native.exe). Chưa lên lịch gì.");
			}
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			array = memoryStream.ToArray();
		}
		if (array.Length < 1024 || array[0] != 77 || array[1] != 90)
		{
			throw new InvalidOperationException("qa98native.exe nhúng kèm không hợp lệ.");
		}
		WriteAtomic(NativePath, array);
		if (!((ReadOnlySpan<byte>)File.ReadAllBytes(NativePath).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array))
		{
			throw new IOException("Chép qa98native.exe vào System32 không khớp. Chưa lên lịch gì.");
		}
	}

	private static void SetBootExecute(bool add)
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager", writable: true);
		if (registryKey == null)
		{
			throw new InvalidOperationException("Không mở được khóa Session Manager.");
		}
		string[] obj = (registryKey.GetValue("BootExecute") as string[]) ?? new string[1] { "autocheck autochk *" };
		string[] array = BootJob.WithNative(obj, add);
		if (!obj.SequenceEqual(array))
		{
			registryKey.SetValue("BootExecute", array, RegistryValueKind.MultiString);
		}
	}

	private static void WriteAtomic(string path, byte[] data)
	{
		string text = path + ".new";
		using (FileStream fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
		{
			fileStream.Write(data, 0, data.Length);
			fileStream.Flush(flushToDisk: true);
		}
		File.Move(text, path, overwrite: true);
	}

	private static MoveJournal TryLoad(string p)
	{
		try
		{
			return MoveJournal.Load(p);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static IEnumerable<string> SafeFiles(string pattern)
	{
		try
		{
			return Directory.Exists(Dir) ? Directory.GetFiles(Dir, pattern) : new string[0];
		}
		catch (Exception)
		{
			return new string[0];
		}
	}

	private static void SafeDelete(string p)
	{
		try
		{
			if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeBootService.Catch", ex);
		}
	}

	public static void Reboot()
	{
		if (!OperatingSystem.IsWindows() || !EnableShutdownPrivilege() || !ExitWindowsEx(18u, 2147614724u))
		{
			Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0 /d p:2:4 /c \"" + (LanguageManager.IsEnglish ? "CA05: restarting to run partition operations" : "CA05: khởi động lại để thực hiện thao tác phân vùng") + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			});
		}
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool ExitWindowsEx(uint flags, uint reason);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, uint access, out nint token);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool LookupPrivilegeValueW(string system, string name, out long luid);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TokenPrivileges state, int len, nint prev, nint retLen);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	private static bool EnableShutdownPrivilege()
	{
		try
		{
			if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 40u, out var token))
			{
				return false;
			}
			try
			{
				if (!LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid))
				{
					return false;
				}
				TokenPrivileges state = new TokenPrivileges
				{
					Count = 1u,
					Luid = luid,
					Attributes = 2u
				};
				return AdjustTokenPrivileges(token, disableAll: false, ref state, Marshal.SizeOf<TokenPrivileges>(), IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
			}
			finally
			{
				CloseHandle(token);
			}
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static void FinishShrinkTable(PartitionOperation op, Action<string> log)
	{
		long num = PartFmt.AlignDown(op.NewSize);
		int num2 = DiskPartitionManagerService.ResolveDisk(op.DiskNumber, op.DiskUniqueId, log);
		(string, long, int, List<(long, long, int)>) tuple = DiskPartitionManagerService.DiskSnapshot(num2);
		DiskIdentity.Require(op.DiskUniqueId, DiskPartitionManagerService.IdSameScheme(num2, op.DiskUniqueId, tuple.Item1), num2);
		(long, long, int) tuple2 = tuple.Item4.FirstOrDefault(((long Offset, long Size, int Number) x) => x.Number == op.PartitionNumber);
		if (tuple2.Item2 <= 0)
		{
			throw new InvalidOperationException("không thấy phân vùng " + op.PartitionNumber);
		}
		if (Math.Abs(tuple2.Item2 - num) <= 1048576)
		{
			return;
		}
		using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(num2, tuple.Item2, tuple.Item3))
		{
			int num3 = Math.Max(512, tuple.Item3);
			byte[] b = new byte[num3];
			physicalDiskDevice.Read(tuple2.Item1, b, num3);
			BootFsKind bootFsKind = BootGeometry.Detect(b);
			if (bootFsKind != BootFsKind.Ntfs && bootFsKind != BootFsKind.Fat32)
			{
				throw new InvalidOperationException("không nhận dạng được boot sector NTFS / FAT32 để xác minh cỡ hệ thống tệp - không cắt bảng phân vùng. Chưa thay đổi gì.");
			}
			long num4 = BootGeometry.FsBytes(b, bootFsKind);
			if (num4 <= 0)
			{
				throw new InvalidOperationException("tổng sector trong boot sector " + bootFsKind.ToString() + " không hợp lệ - không cắt bảng phân vùng. Chưa thay đổi gì.");
			}
			if (num4 > num)
			{
				throw new InvalidOperationException("hệ thống tệp " + bootFsKind.ToString() + " (" + PartFmt.Size(num4) + ") vẫn lớn hơn độ dài mới (" + PartFmt.Size(num) + ") - cắt sẽ mất dữ liệu. Chưa thay đổi gì.");
			}
		}
		try
		{
			using (PhysicalDiskDevice physicalDiskDevice2 = new PhysicalDiskDevice(num2, tuple.Item2, tuple.Item3))
			{
				if (physicalDiskDevice2.GrowPartition(op.PartitionNumber, num - tuple2.Item2) && Math.Abs(DiskPartitionManagerService.CurrentPartition(num2, op.PartitionNumber).Size - num) <= 1048576)
				{
					return;
				}
				byte[] layout = physicalDiskDevice2.GetLayout();
				int num5 = LayoutPatcher.FindByOffset(layout, tuple2.Item1, tuple2.Item2);
				if (num5 < 0)
				{
					throw new InvalidOperationException("không thấy mục phân vùng");
				}
				LayoutPatcher.SetLength(layout, num5, num);
				physicalDiskDevice2.SetLayout(layout);
			}
			if (Math.Abs(DiskPartitionManagerService.CurrentPartition(num2, op.PartitionNumber).Size - num) <= 1048576)
			{
				return;
			}
		}
		catch (Exception ex)
		{
			log("  ⓘ Sửa độ dài bằng IOCTL chưa được (" + ex.Message + ") → Resize-Partition");
		}
		DiskPartitionManagerService.ResizeTo(num2, op.PartitionNumber, num, op.OldLetter, log);
	}
}
