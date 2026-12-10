using System.Collections.Generic;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class ApplyResult
{
	public bool Ok;

	public string ErrorVi = "";

	public string ErrorEn = "";

	public int Applied;

	public List<string> NotApplied = new List<string>();

	public string BackupPath;

	public string LanguageChangedTo;

	public string Error
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return ErrorVi;
			}
			return ErrorEn;
		}
	}
}
