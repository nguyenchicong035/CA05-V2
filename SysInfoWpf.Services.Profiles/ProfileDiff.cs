namespace SysInfoWpf.Services.Profiles;

public readonly record struct ProfileDiff(ProfileDiffKind Kind, string Key, string Vi, string En);
