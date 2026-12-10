using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed record PreCheckInput(IReadOnlyList<PreCheckItem> Items, long? FreeBytes, bool IsAdmin, bool PendingReboot, IReadOnlyCollection<string> RunningProcesses);
