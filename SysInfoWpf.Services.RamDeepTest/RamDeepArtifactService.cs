using System;
using System.IO;
using System.Text.Json;
using SysInfoWpf.Models.RamDeepTest;

namespace SysInfoWpf.Services.RamDeepTest;

public static class RamDeepArtifactService
{
	public sealed class ArtifactStatus
	{
		public bool Available;

		public string Version = "";

		public string Hash = "";

		public string Reason = "";

		public string Path = "";
	}

	public static string ArtifactRoot => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "RamDeepBoot");

	public static string ManifestPath => Path.Combine(ArtifactRoot, "manifest.json");

	public static ArtifactStatus Status()
	{
		try
		{
			if (!File.Exists(ManifestPath))
			{
				return new ArtifactStatus
				{
					Available = false,
					Path = ManifestPath,
					Reason = "Chưa có engine UEFI — không thấy Data/RamDeepBoot/manifest.json. Nút khởi động lại để test luôn bị khóa."
				};
			}
			RamDeepManifest ramDeepManifest = JsonSerializer.Deserialize<RamDeepManifest>(File.ReadAllText(ManifestPath));
			if (ramDeepManifest == null)
			{
				return new ArtifactStatus
				{
					Available = false,
					Path = ManifestPath,
					Reason = "Manifest artifact rỗng."
				};
			}
			var (flag, text) = ramDeepManifest.Validate();
			if (!flag)
			{
				return new ArtifactStatus
				{
					Available = false,
					Path = ManifestPath,
					Reason = "Manifest artifact không hợp lệ: " + text
				};
			}
			if (!File.Exists(Path.Combine(ArtifactRoot, "EFI", "BOOT", "BOOTX64.EFI")))
			{
				return new ArtifactStatus
				{
					Available = false,
					Path = ManifestPath,
					Reason = "Manifest OK nhưng chưa có EFI/BOOT/BOOTX64.EFI — engine UEFI chưa được build. Nút khởi động lại để test luôn bị khóa."
				};
			}
			return new ArtifactStatus
			{
				Available = true,
				Version = ramDeepManifest.EngineVersion,
				Hash = ramDeepManifest.ChecksumSha256,
				Path = ManifestPath
			};
		}
		catch (Exception ex)
		{
			return new ArtifactStatus
			{
				Available = false,
				Path = ManifestPath,
				Reason = "Lỗi đọc artifact: " + ex.Message
			};
		}
	}

	public static string StageUsbFiles(RamDeepManifest manifest)
	{
		string text = Path.Combine(RamDeepSessionStore.DefaultRoot, "usb-stage", manifest.SessionUuid);
		Directory.CreateDirectory(text);
		manifest.Seal();
		File.WriteAllText(Path.Combine(text, "manifest.json"), JsonSerializer.Serialize(manifest, RamDeepManifest.JsonOptions));
		File.WriteAllText(Path.Combine(text, "README.txt"), "CA05 RAM Deep — file chuẩn bị cho USB boot.\r\nEngine UEFI CHƯA triển khai nên thư mục này CHỈ chứa manifest, chưa có BOOTX64.EFI.\r\nKhi nào có EFI thật: copy toàn bộ thư mục này vào USB FAT32 (giữ cấu trúc), rồi chọn boot menu.\r\nCA05 không tự format USB. Session: " + manifest.SessionUuid + "\r\n");
		return text;
	}
}
