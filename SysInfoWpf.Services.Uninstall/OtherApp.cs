using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal sealed record OtherApp(string Name, string Publisher, IReadOnlyList<string> Paths);
