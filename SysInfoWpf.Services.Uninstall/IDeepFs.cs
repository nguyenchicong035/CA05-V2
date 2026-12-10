using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal interface IDeepFs
{
	bool DirExists(string path);

	bool FileExists(string path);

	IEnumerable<string> Dirs(string path);

	IEnumerable<string> Files(string path, bool recursive);

	string ShortcutTarget(string lnk);
}
