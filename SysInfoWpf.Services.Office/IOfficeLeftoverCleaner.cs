using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public interface IOfficeLeftoverCleaner
{
	(int Ok, IReadOnlyList<string> Failed) CleanOfficeLeftovers();
}
