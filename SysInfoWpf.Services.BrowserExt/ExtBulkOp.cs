namespace SysInfoWpf.Services.BrowserExt;

public readonly record struct ExtBulkOp(string Key, BrowserKind Browser, string ExtId, ExtBulkOpKind Kind);
