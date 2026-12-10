using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Office;

public interface IOfficeUninstaller
{
	IReadOnlyList<OfficeUninstallPlanItem> Plan(OfficeUninstallMode mode, IReadOnlyList<OfficeInstalledProduct> selected);

	Task<OfficeUninstallResult> RunAsync(OfficeUninstallRequest request, IProgress<OfficeUninstallProgress> progress, CancellationToken ct);
}
