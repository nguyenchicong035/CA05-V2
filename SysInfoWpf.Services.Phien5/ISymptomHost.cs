using System;

namespace SysInfoWpf.Services.Phien5;

internal interface ISymptomHost
{
	IProcRunner Runner { get; }

	bool IsAdmin { get; }

	bool Is64BitOs { get; }

	string WindowsDir { get; }

	string TempDir { get; }

	DateTime Now { get; }

	SvcInfo Service(string name);

	WuLockInfo ReadWuLock();

	bool DirectoryExists(string path);

	bool FileExists(string path);

	bool Rename(string path, string newName, out string error);

	void TryDelete(string path);

	int? ReadHklmDword(string key, string value, bool view32);

	DownloadResult Download(string url, string destPath);

	SignatureInfo Signature(string path);
}
