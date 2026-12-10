namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed record PreCheckIssue(PreCheckLevel Level, string Code, string Vi, string En);
