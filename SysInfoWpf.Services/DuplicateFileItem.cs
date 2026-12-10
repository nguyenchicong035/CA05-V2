using System;
using System.IO;

namespace SysInfoWpf.Services;

public sealed class DuplicateFileItem
{
	public string FullPath { get; set; }

	public string FileName
	{
		get
		{
			if (!string.IsNullOrEmpty(FullPath))
			{
				return Path.GetFileName(FullPath);
			}
			return "";
		}
	}

	public DateTime LastModified { get; set; }

	public string LastModifiedFormatted => LastModified.ToString("dd/MM/yyyy HH:mm");

	public bool IsOriginal { get; set; }

	public bool IsMarkedForDeletion { get; set; }
}
