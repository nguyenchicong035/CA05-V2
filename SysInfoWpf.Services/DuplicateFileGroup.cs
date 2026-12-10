using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class DuplicateFileGroup
{
	public int GroupId { get; set; }

	public List<DuplicateFileItem> Files { get; set; } = new List<DuplicateFileItem>();

	public long FileSize { get; set; }

	public string Hash { get; set; }

	public int Count => Files?.Count ?? 0;

	public string FileSizeFormatted => StorageToolsService.FormatBytes(FileSize);

	public long WastedBytes => FileSize * Math.Max(0, Count - 1);

	public string WastedFormatted => StorageToolsService.FormatBytes(WastedBytes);

	public string GroupHeaderText
	{
		get
		{
			if (LanguageManager.IsEnglish)
			{
				return $"Group #{GroupId}  ·  {FileSizeFormatted} each ({Count} copies)";
			}
			return $"Nhóm #{GroupId}  ·  Mỗi tệp {FileSizeFormatted} ({Count} bản sao)";
		}
	}

	public string WastedHeaderText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "Lãng phí: " + WastedFormatted;
			}
			return "Wasted: " + WastedFormatted;
		}
	}
}
