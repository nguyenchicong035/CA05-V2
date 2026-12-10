using System;

namespace SysInfoWpf.Services;

public sealed class StaleLargeFileItem
{
	public string FullPath { get; set; }

	public string FileName { get; set; }

	public string DirectoryPath { get; set; }

	public long SizeBytes { get; set; }

	public string SizeFormatted => StorageToolsService.FormatBytes(SizeBytes);

	public DateTime LastModified { get; set; }

	public int DaysInactive { get; set; }

	public string InactivityText
	{
		get
		{
			if (DaysInactive > 0)
			{
				if (LanguageManager.IsEnglish)
				{
					return $"Not modified for {DaysInactive:N0} days ({LastModified:dd/MM/yyyy})";
				}
				return $"Không sửa đổi {DaysInactive:N0} ngày ({LastModified:dd/MM/yyyy})";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Vừa sửa đổi gần đây";
			}
			return "Modified recently";
		}
	}

	public bool IsSelected { get; set; }
}
