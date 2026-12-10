using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class ExtBulkResult
{
	public readonly Dictionary<string, List<BrowserKind>> Installed = new Dictionary<string, List<BrowserKind>>(StringComparer.Ordinal);

	public readonly HashSet<string> Removed = new HashSet<string>(StringComparer.Ordinal);

	public readonly HashSet<string> Failed = new HashSet<string>(StringComparer.Ordinal);

	public readonly List<ExtBulkOp> OpenPages = new List<ExtBulkOp>();
}
