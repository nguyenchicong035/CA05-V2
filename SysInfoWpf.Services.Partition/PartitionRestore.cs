using System;
using System.IO;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class PartitionRestore
{
	public static string RestoreEntry(int disk, string style, long diskSize, int sector, long off, long size, string fs, Action<string> log)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		sector = Math.Max(512, sector);
		size = size / sector * sector;
		if (off <= 0 || off % sector != 0L || size <= 0)
		{
			return "Vị trí / kích thước phân vùng không hợp lệ.";
		}
		if (style == "RAW")
		{
			using (PhysicalDiskDevice physicalDiskDevice = new PhysicalDiskDevice(disk, diskSize, sector))
			{
				physicalDiskDevice.CreateDisk("GPT");
			}
			log("✓ Ổ chưa khởi tạo: đã tạo bảng GPT trống (IOCTL, không tạo MSR, không ghi vào vùng dữ liệu)");
		}
		int num = (int)Math.Min(65536L, size);
		int num2 = (int)Math.Min(65536L, size);
		byte[] array = new byte[num];
		byte[] array2 = new byte[num2];
		using (PhysicalDiskDevice physicalDiskDevice2 = new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + disk, sector, write: false))
		{
			physicalDiskDevice2.Read(off, array, num);
			physicalDiskDevice2.Read(off + size - num2, array2, num2);
		}
		string text = "";
		try
		{
			Directory.CreateDirectory(DiskPartitionBackup.Dir);
			text = Path.Combine(DiskPartitionBackup.Dir, "Restore_Disk" + disk + "_" + off + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bin");
			using FileStream fileStream = File.Create(text);
			fileStream.Write(array, 0, num);
			fileStream.Write(array2, 0, num2);
		}
		catch (Exception ex)
		{
			Diag.Silent("PartitionRecovery.Snap", ex);
		}
		if (fs == "NTFS" && (array.Length < 512 || array[510] != 85 || array[511] != 170 || !(Encoding.ASCII.GetString(array, 3, 8) == "NTFS    ")))
		{
			byte[] array3 = new byte[sector];
			using PhysicalDiskDevice physicalDiskDevice3 = new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + disk, sector, write: false);
			long[] array4 = new long[2]
			{
				off + size - sector,
				off + size
			};
			for (int num3 = 0; num3 < array4.Length; num3++)
			{
				long num4 = array4[num3];
				if (num4 + sector > diskSize)
				{
					continue;
				}
				physicalDiskDevice3.Read(num4, array3, sector);
				if (array3[510] != 85 || array3[511] != 170 || Encoding.ASCII.GetString(array3, 3, 8) != "NTFS    ")
				{
					continue;
				}
				long num5 = BitConverter.ToInt64(array3, 40);
				int num6 = BitConverter.ToUInt16(array3, 11);
				if (num6 == sector && num5 > 0 && (num5 + 1) * num6 >= size - 1048576 && num5 * num6 <= size)
				{
					using (PhysicalDiskDevice physicalDiskDevice4 = new PhysicalDiskDevice(disk, diskSize, sector))
					{
						physicalDiskDevice4.Write(off, array3, sector);
						physicalDiskDevice4.Flush();
					}
					Array.Copy(array3, 0, array, 0, sector);
					log("✓ Boot sector đầu đã hỏng → dựng lại từ bản sao (byte " + num4 + ")");
					break;
				}
			}
		}
		int num7 = 0;
		string why = "";
		if (DiskPartitionManagerService.NativeWrites && OperatingSystem.IsWindows())
		{
			try
			{
				num7 = NativeDisk.CreatePartition(disk, off, size, fs, out why, exact: true);
			}
			catch (Exception ex2)
			{
				why = ex2.Message;
			}
		}
		if (num7 > 0)
		{
			log("✓ Đã tạo lại mục phân vùng bằng IOCTL (đúng vị trí cũ, không ghi vào vùng dữ liệu)");
		}
		else
		{
			log("ⓘ Tạo mục bằng IOCTL không được (" + why + ") → dùng New-Partition của Windows");
			(int, string, string) tuple = DiskPartitionManagerService.RunPs("New-Partition -DiskNumber " + disk + " -Offset " + off + " -Size " + size + " -ErrorAction Stop | Out-Null", -1);
			if (tuple.Item1 != 0)
			{
				return "Không tạo được mục phân vùng: " + tuple.Item3;
			}
			num7 = DiskPartitionManagerService.PartitionAt(disk, off);
		}
		byte[] array5 = new byte[num];
		byte[] array6 = new byte[num2];
		using (PhysicalDiskDevice physicalDiskDevice5 = new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + disk, sector, write: false))
		{
			physicalDiskDevice5.Read(off, array5, num);
			physicalDiskDevice5.Read(off + size - num2, array6, num2);
		}
		if (!((ReadOnlySpan<byte>)array5.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array) || !((ReadOnlySpan<byte>)array6.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array2))
		{
			return "Windows đã ghi đè đầu / cuối phân vùng khi tạo mục - KHÔNG định dạng, KHÔNG ghi gì thêm vào ổ; dùng [Cứu tệp từ vùng này]. Bản chụp dữ liệu gốc: " + text;
		}
		if (num7 > 0)
		{
			char c = DiskPartitionManagerService.FreeLetters(new DiskLayout[0]).FirstOrDefault();
			if (c != '\0')
			{
				try
				{
					DiskPartitionManagerService.AssignLetter(disk, num7, c, log);
				}
				catch (Exception ex3)
				{
					Diag.Silent("PartitionRecovery.Letter", ex3);
				}
			}
		}
		return "";
	}
}
