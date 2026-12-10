using System.Collections.Generic;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Office;

public interface IOfficeUninstallHost
{
	Task<int> RunHiddenAsync(string fileName, IReadOnlyList<string> args);

	bool IsMicrosoftSigned(string path);

	void OpenUrl(string url);
}
