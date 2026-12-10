namespace SysInfoWpf.Services.Profiles;

public sealed record ProfileAppFacts(string NameVi, string NameEn, bool CanInstall, bool HasWinget, bool Direct, bool Present, bool HasUpdate, bool Interactive, string Approved, string Installed);
