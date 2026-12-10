namespace SysInfoWpf.Services.Uninstall;

internal sealed record DeepService(string Name, string Image, bool Driver, string DisplayName = "");
