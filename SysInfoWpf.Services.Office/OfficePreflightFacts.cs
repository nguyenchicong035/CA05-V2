using System;

namespace SysInfoWpf.Services.Office;

public sealed class OfficePreflightFacts
{
	public Version OsVersion = new Version(10, 0);

	public bool IsAdmin;

	public long? FreeBytesWorkDrive;

	public long? FreeBytesSystemDrive;

	public bool SameDrive;

	public int LanguageCount = 1;

	public bool NetworkUp = true;

	public bool MicrosoftReachable = true;

	public InstalledOffice Existing;

	public bool UsesCache = true;

	public bool DownloadOnly;
}
