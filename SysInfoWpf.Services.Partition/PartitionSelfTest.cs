using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class PartitionSelfTest
{
	public const string Arg = "--partition-selftest";

	public static Task<int> RunAsync(Action<string> echo)
	{
		return Task.Run(() => Run(echo));
	}

	public static int Run(Action<string> echo = null)
	{
		StringBuilder log = new StringBuilder();
		if (!ElevationService.IsElevated)
		{
			L("CẦN QUYỀN ADMINISTRATOR: kiểm thử chia ổ phải tạo / gắn ổ ảo VHDX. Chuột phải CA05 → Run as administrator rồi chạy lại.");
			return 2;
		}
		string text = Path.Combine(Path.GetTempPath(), "qa98_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".vhdx");
		int num = 1;
		try
		{
			L("Tạo ổ ảo " + text);
			int num2 = TestVhdService.CreateRaw(text, 4096);
			L("VHDX gắn thành ổ " + num2 + " (đã kiểm: ổ ảo File Backed Virtual)");
			(int, string, string) tuple = DiskPartitionManagerService.RunPs("$d = Get-Disk -Number " + num2 + "; Initialize-Disk -Number $d.Number -PartitionStyle GPT; $a = New-Partition -DiskNumber $d.Number -Size 1GB -AssignDriveLetter; Format-Volume -Partition $a -FileSystem NTFS -NewFileSystemLabel P1 -Confirm:$false | Out-Null; $b = New-Partition -DiskNumber $d.Number -Size 2048MB -AssignDriveLetter; Format-Volume -Partition $b -FileSystem NTFS -NewFileSystemLabel P2 -Confirm:$false | Out-Null; $c = New-Partition -DiskNumber $d.Number -UseMaximumSize -AssignDriveLetter; Format-Volume -Partition $c -FileSystem NTFS -NewFileSystemLabel P3 -Confirm:$false | Out-Null; Write-Output $d.Number");
			if (tuple.Item1 != 0)
			{
				throw new InvalidOperationException("Không tạo được ổ ảo: " + tuple.Item3);
			}
			int disk = int.Parse(tuple.Item2.Trim().Split('\n').Last()
				.Trim());
			if (disk != num2 || !TestVhdService.IsThisVhd(disk, text))
			{
				throw new InvalidOperationException("Số ổ không khớp VHDX - DỪNG, không ghi gì.");
			}
			Thread.Sleep(3000);
			DiskLayout diskLayout = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == disk);
			PartInfo p1 = diskLayout.Parts.First((PartInfo partInfo8) => partInfo8.Label == "P1");
			PartInfo p2 = diskLayout.Parts.First((PartInfo partInfo8) => partInfo8.Label == "P2");
			L("Ổ ảo = ổ " + disk + "; P1 " + PartFmt.Size(p1.Size) + " @" + p1.Offset + ", P2 " + p2.LetterText + " " + PartFmt.Size(p2.Size) + " @" + p2.Offset);
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			Random random = new Random(42);
			string text2 = p2.Letter + ":\\data";
			Directory.CreateDirectory(text2);
			for (int num3 = 0; num3 < 300; num3++)
			{
				byte[] array = new byte[random.Next(1000, 1000000)];
				random.NextBytes(array);
				File.WriteAllBytes(Path.Combine(text2, "f" + num3 + ".bin"), array);
				dictionary["f" + num3 + ".bin"] = Convert.ToHexString(SHA256.HashData(array));
			}
			L("Đã ghi 300 tệp thử lên " + p2.LetterText);
			diskLayout = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == disk);
			p1 = diskLayout.Parts.First((PartInfo partInfo8) => partInfo8.Label == "P1");
			p2 = diskLayout.Parts.First((PartInfo partInfo8) => partInfo8.Label == "P2");
			ExtendPlan extendPlan = OperationPlanner.PlanExtend(diskLayout, p1, 536870912L);
			L("Kế hoạch: " + extendPlan.Summary + " | " + string.Join(" ; ", extendPlan.Ops.Select((PartitionOperation partitionOperation) => partitionOperation.Description)));
			if (!extendPlan.Feasible)
			{
				throw new InvalidOperationException("Planner không lập được kế hoạch: " + extendPlan.Reason);
			}
			foreach (PartitionOperation o in extendPlan.Ops)
			{
				o.DiskUniqueId = diskLayout.UniqueId;
				PartInfo partInfo = diskLayout.Parts.FirstOrDefault((PartInfo x) => x.PartitionNumber == o.PartitionNumber);
				if (partInfo != null && o.PartitionNumber > 0)
				{
					o.SourceOffset = partInfo.Offset;
				}
			}
			List<string> list = OperationPlanner.Validate(new DiskLayout[1] { diskLayout }, extendPlan.Ops);
			if (list.Count > 0)
			{
				throw new InvalidOperationException("Kế hoạch không hợp lệ: " + string.Join("; ", list));
			}
			if (extendPlan.Ops.Any((PartitionOperation partitionOperation) => partitionOperation.DiskNumber != disk) || !TestVhdService.IsThisVhd(disk, text))
			{
				throw new InvalidOperationException("Kế hoạch có thao tác ngoài VHDX - DỪNG.");
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			bool flag = DiskPartitionExecutor.Run(extendPlan.Ops, L, CancellationToken.None);
			L("⏱ BENCHMARK GĐ1 (thu nhỏ P2 → dời P2 → mở rộng P1): " + stopwatch.Elapsed.TotalSeconds.ToString("0.0") + " s · dữ liệu P2 đã dùng " + PartFmt.Size(Math.Max(0L, p2.UsedBytes)) + " · xem các dòng ⏱ ở trên cho từng giai đoạn");
			if (!flag)
			{
				throw new InvalidOperationException("Thực thi kế hoạch báo lỗi (xem nhật ký trên).");
			}
			Thread.Sleep(3000);
			DiskLayout diskLayout2 = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == disk);
			PartInfo partInfo2 = diskLayout2.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p1.PartitionNumber);
			PartInfo partInfo3 = diskLayout2.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p2.PartitionNumber);
			L("Sau: P1 " + PartFmt.Size(partInfo2.Size) + ", P2 @" + partInfo3.Offset + " (" + PartFmt.Size(partInfo3.Size) + ")");
			if (partInfo2.Size < p1.Size + 524288000)
			{
				throw new InvalidOperationException("P1 không lớn thêm như kế hoạch.");
			}
			if (partInfo3.Offset <= p2.Offset)
			{
				throw new InvalidOperationException("P2 chưa được dời.");
			}
			string path = partInfo3.Letter + ":\\data";
			int num4 = 0;
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				string path2 = Path.Combine(path, item.Key);
				if (!File.Exists(path2) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path2))) != item.Value)
				{
					num4++;
				}
			}
			L("So SHA-256: " + (dictionary.Count - num4) + "/" + dictionary.Count + " tệp khớp");
			if (num4 > 0)
			{
				throw new InvalidOperationException(num4 + " tệp KHÔNG khớp sau khi dời.");
			}
			DiskLayout diskLayout3 = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == disk);
			PartInfo partInfo4 = diskLayout3.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p1.PartitionNumber);
			PartInfo partInfo5 = diskLayout3.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p2.PartitionNumber);
			long num5 = 268435456L;
			List<PartitionOperation> list2 = OperationPlanner.CompileResizeMove(diskLayout3, partInfo5, partInfo5.Offset + num5, partInfo5.Size - num5, 0L);
			list2.Add(new PartitionOperation
			{
				Kind = OpKind.Resize,
				DiskNumber = disk,
				PartitionNumber = partInfo4.PartitionNumber,
				OldSize = partInfo4.Size,
				NewSize = partInfo4.Size + num5,
				SourceOffset = partInfo4.Offset,
				OldLetter = partInfo4.Letter,
				Description = "Mở rộng P1 thêm 256 MB"
			});
			foreach (PartitionOperation item2 in list2)
			{
				item2.DiskUniqueId = diskLayout3.UniqueId;
			}
			L("Giai đoạn 2: " + string.Join(" ; ", list2.Select((PartitionOperation partitionOperation) => partitionOperation.Description)));
			List<string> list3 = OperationPlanner.Validate(new DiskLayout[1] { diskLayout3 }, list2);
			if (list3.Count > 0)
			{
				throw new InvalidOperationException("Kế hoạch giai đoạn 2 không hợp lệ: " + string.Join("; ", list3));
			}
			if (list2.Any((PartitionOperation partitionOperation) => partitionOperation.DiskNumber != disk) || !TestVhdService.IsThisVhd(disk, text))
			{
				throw new InvalidOperationException("Thao tác ngoài VHDX - DỪNG.");
			}
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			if (!DiskPartitionExecutor.Run(list2, L, CancellationToken.None))
			{
				throw new InvalidOperationException("Giai đoạn 2 báo lỗi.");
			}
			L("⏱ BENCHMARK GĐ2 (thu nhỏ P2 từ trái 256 MB → mở rộng P1): " + stopwatch2.Elapsed.TotalSeconds.ToString("0.0") + " s");
			Thread.Sleep(3000);
			DiskLayout diskLayout4 = DiskPartitionManagerService.ReadLayout().First((DiskLayout x) => x.Number == disk);
			PartInfo partInfo6 = diskLayout4.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p1.PartitionNumber);
			PartInfo partInfo7 = diskLayout4.Parts.First((PartInfo partInfo8) => partInfo8.PartitionNumber == p2.PartitionNumber);
			L("Sau GĐ2: P1 " + PartFmt.Size(partInfo6.Size) + ", P2 @" + partInfo7.Offset + " (" + PartFmt.Size(partInfo7.Size) + ")");
			if (partInfo7.Offset != partInfo5.Offset + num5 || partInfo6.Size < partInfo4.Size + num5 - 1048576)
			{
				throw new InvalidOperationException("Giai đoạn 2 không ra bố cục mong đợi.");
			}
			int num6 = 0;
			foreach (KeyValuePair<string, string> item3 in dictionary)
			{
				string path3 = Path.Combine(partInfo7.Letter + ":\\data", item3.Key);
				if (!File.Exists(path3) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path3))) != item3.Value)
				{
					num6++;
				}
			}
			L("So SHA-256 sau GĐ2: " + (dictionary.Count - num6) + "/" + dictionary.Count + " tệp khớp");
			if (num6 > 0)
			{
				throw new InvalidOperationException(num6 + " tệp KHÔNG khớp sau khi thu nhỏ từ trái.");
			}
			L("KẾT QUẢ: ĐẠT");
			num = 0;
		}
		catch (Exception ex)
		{
			L("KẾT QUẢ: KHÔNG ĐẠT - " + ex.Message);
		}
		finally
		{
			if (num == 0)
			{
				TestVhdService.Detach(text);
			}
			else
			{
				L("GIỮ NGUYÊN hiện trường để chẩn đoán: VHDX = " + text + " (vẫn đang gắn); nhật ký dời = " + PartitionMover.Dir);
				L("Gỡ tay khi xong: PowerShell (Admin) -> Dismount-DiskImage -ImagePath '" + text + "'  rồi xóa tệp.");
			}
			try
			{
				string text3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CA05_PartitionSelfTest_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
				File.WriteAllText(text3, log.ToString());
				echo?.Invoke("Báo cáo: " + text3);
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionSelfTest.Catch", ex2);
			}
		}
		return num;
		void L(string s)
		{
			string text4 = DateTime.Now.ToString("HH:mm:ss") + "  " + s;
			log.AppendLine(text4);
			try
			{
				echo?.Invoke(text4);
			}
			catch (Exception ex3)
			{
				Diag.Silent("PartitionSelfTest.Catch", ex3);
			}
		}
	}
}
