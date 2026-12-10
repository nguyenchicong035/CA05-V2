using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class TestVhdService
{
	public static string FilePath => Path.Combine(AppPaths.Common, "PartitionTest", "qa98_test.vhdx");

	public static bool Exists => File.Exists(FilePath);

	private static void DiskPart(string script)
	{
		string text = Path.Combine(Path.GetTempPath(), "qa98_dp_" + Guid.NewGuid().ToString("N") + ".txt");
		File.WriteAllText(text, script, Encoding.ASCII);
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("diskpart.exe", "/s \"" + text + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(180000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception)
				{
				}
				throw new TimeoutException("diskpart VHDX không trả lời sau 180 giây.");
			}
			InlineArray2<Task> buffer = default;
			buffer[0] = task;
			buffer[1] = task2;
			Task.WaitAll(buffer);
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("diskpart báo lỗi: " + task.Result.Trim() + " " + task2.Result.Trim());
			}
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception ex2)
			{
				Diag.Silent("TestVhdService.Catch", ex2);
			}
		}
	}

	public static void Create(int sizeGb = 8)
	{
		if (Exists)
		{
			throw new InvalidOperationException("Ổ ảo thử nghiệm đã có. Hãy gỡ trước khi tạo lại.");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
		DiskPart("create vdisk file=\"" + FilePath + "\" maximum=" + sizeGb * 1024 + " type=expandable\r\nselect vdisk file=\"" + FilePath + "\"\r\nattach vdisk\r\n");
		(int, string, string) tuple = DiskPartitionManagerService.RunPs("$d = Get-DiskImage -ImagePath " + PsQuoting.Quote(FilePath) + " | Get-Disk; Initialize-Disk -Number $d.Number -PartitionStyle GPT; New-Partition -DiskNumber $d.Number -Size 3GB -AssignDriveLetter | Format-Volume -FileSystem NTFS -NewFileSystemLabel 'CA05 THU' -Confirm:$false -Force | Out-Null", 300000);
		if (tuple.Item1 != 0)
		{
			throw new InvalidOperationException("Đã tạo ổ ảo nhưng khởi tạo lỗi: " + tuple.Item3);
		}
	}

	public static int CreateRaw(string path, int sizeMb)
	{
		DiskPart("create vdisk file=\"" + path + "\" maximum=" + sizeMb + " type=expandable\r\nselect vdisk file=\"" + path + "\"\r\nattach vdisk\r\n");
		(int, string, string) tuple = DiskPartitionManagerService.RunPs("$d = Get-DiskImage -ImagePath " + PsQuoting.Quote(path) + " | Get-Disk; $d = $d | Select-Object -First 1; Write-Output ($d.Number.ToString() + '|' + [string]$d.BusType)", 120000);
		if (tuple.Item1 != 0 || !TryParseDiskBus(tuple.Item2, out var disk, out var bus))
		{
			throw new InvalidOperationException("Không gắn được VHDX: " + ((tuple.Item3.Trim().Length > 0) ? tuple.Item3.Trim() : ("không đọc được số ổ (\"" + tuple.Item2.Trim() + "\")")));
		}
		if (!IsFileBackedVirtual(bus))
		{
			throw new InvalidOperationException("Ổ vừa gắn KHÔNG phải ổ ảo (BusType " + bus + ") - dừng để bảo vệ ổ thật.");
		}
		return disk;
	}

	public static void RequireTestTarget(int expectedDisk, int actualDisk, string busType, string imagePath)
	{
		if (expectedDisk < 0 || actualDisk != expectedDisk)
		{
			throw new InvalidOperationException("Ổ đích (" + actualDisk + ") không phải ổ VHDX thử nghiệm (" + expectedDisk + ") - từ chối ghi.");
		}
		if (!IsFileBackedVirtual(busType))
		{
			throw new InvalidOperationException("Ổ " + actualDisk + " không phải ổ ảo (BusType " + busType + ") - từ chối ghi.");
		}
		string fullPath = Path.GetFullPath(Path.GetTempPath());
		string fullPath2 = Path.GetFullPath(imagePath ?? "");
		if (!fullPath2.StartsWith(fullPath, StringComparison.OrdinalIgnoreCase) || !fullPath2.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Tệp ảnh " + fullPath2 + " không phải VHDX thử nghiệm trong thư mục tạm - từ chối ghi.");
		}
	}

	public static bool IsFileBackedVirtual(string bus)
	{
		string text = (bus ?? "").Trim();
		if (text == "15")
		{
			return true;
		}
		return string.Equals(text.Replace(" ", ""), "FileBackedVirtual", StringComparison.OrdinalIgnoreCase);
	}

	public static bool TryParseDiskBus(string output, out int disk, out string bus)
	{
		disk = -1;
		bus = "";
		string text = (from x in (output ?? "").Replace("\r", "").Split('\n')
			select x.Trim()).LastOrDefault((string x) => x.Length > 0) ?? "";
		int num = text.IndexOf('|');
		if (num < 0)
		{
			num = text.IndexOf(' ');
		}
		if (num <= 0)
		{
			return false;
		}
		if (!int.TryParse(text.Substring(0, num).Trim(), out disk) || disk < 0)
		{
			disk = -1;
			return false;
		}
		bus = text.Substring(num + 1).Trim();
		return bus.Length > 0;
	}

	public static bool IsThisVhd(int disk, string path)
	{
		(int, string, string) tuple = DiskPartitionManagerService.RunPs("$d = Get-DiskImage -ImagePath " + PsQuoting.Quote(path) + " | Get-Disk; $d = $d | Select-Object -First 1; Write-Output ($d.Number.ToString() + '|' + [string]$d.BusType)", 60000);
		if (tuple.Item1 != 0 || !TryParseDiskBus(tuple.Item2, out var disk2, out var bus))
		{
			return false;
		}
		try
		{
			RequireTestTarget(disk, disk2, bus, path);
			return true;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	public static void Detach(string path)
	{
		DetachImage(path);
	}

	private static string DetachScript(string path)
	{
		string text = PsQuoting.Quote(path);
		return "$d = Get-DiskImage -ImagePath " + text + " -ErrorAction SilentlyContinue | Get-Disk -ErrorAction SilentlyContinue; if ($d) { Get-Partition -DiskNumber $d.Number -ErrorAction SilentlyContinue | Where-Object DriveLetter | ForEach-Object { Remove-PartitionAccessPath -DiskNumber $d.Number -PartitionNumber $_.PartitionNumber -AccessPath ('' + $_.DriveLetter + ':\\') -ErrorAction SilentlyContinue } }; Dismount-DiskImage -ImagePath " + text + " | Out-Null";
	}

	private static void DetachImage(string path)
	{
		try
		{
			DiskPartitionManagerService.RunPs(DetachScript(path), 120000);
		}
		catch (Exception ex)
		{
			Diag.Silent("TestVhdService.Catch", ex);
		}
		try
		{
			File.Delete(path);
		}
		catch (Exception ex2)
		{
			Diag.Silent("TestVhdService.Catch", ex2);
		}
	}

	public static void Remove()
	{
		if (Exists)
		{
			DiskPartitionManagerService.RunPs(DetachScript(FilePath), 120000);
			File.Delete(FilePath);
		}
	}

	public static string ExportLogs()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CA05_ChiaO_NhatKy_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip");
		ZipArchive z = ZipFile.Open(text, ZipArchiveMode.Create);
		try
		{
			if (File.Exists(DiskPartitionJournal.FilePath))
			{
				z.CreateEntryFromFile(DiskPartitionJournal.FilePath, "partition_operations.journal");
			}
			if (Directory.Exists(DiskPartitionBackup.Dir))
			{
				string[] files = Directory.GetFiles(DiskPartitionBackup.Dir);
				foreach (string text2 in files)
				{
					z.CreateEntryFromFile(text2, "PartitionTables/" + Path.GetFileName(text2));
				}
			}
			AddDir(PartitionLog.Dir, "ApplyLogs/", "*.log");
			AddDir(Path.Combine(AppPaths.Common, "PartitionMoves"), "MoveJournals/", "*");
			AddDir(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SelfTest/", "CA05_PartitionSelfTest_*.txt");
			return text;
		}
		finally
		{
			if (z != null)
			{
				((IDisposable)z).Dispose();
			}
		}
		void AddDir(string dir, string prefix, string pattern)
		{
			if (Directory.Exists(dir))
			{
				string[] files2 = Directory.GetFiles(dir, pattern);
				foreach (string path in files2)
				{
					try
					{
						using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
						using Stream destination = z.CreateEntry(prefix + Path.GetFileName(path)).Open();
						fileStream.CopyTo(destination);
					}
					catch (Exception ex)
					{
						Diag.Silent("TestVhdService.Catch", ex);
					}
				}
			}
		}
	}
}
