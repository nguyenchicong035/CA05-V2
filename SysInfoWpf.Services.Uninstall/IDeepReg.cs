using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal interface IDeepReg
{
	bool Exists(string root, string path);

	IEnumerable<string> SubKeys(string root, string path);

	IEnumerable<string> Values(string root, string path);

	string Str(string root, string path, string name);
}
