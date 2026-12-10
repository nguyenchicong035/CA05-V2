namespace SysInfoWpf.Services.Profiles;

public readonly record struct ProfilePreviewRow(string Key, string NameVi, string NameEn, ProfilePreviewState State, string ReasonVi, string ReasonEn);
