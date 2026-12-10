namespace SysInfoWpf.Services.Uninstall;

internal readonly record struct FlowResult(UnFlowKind Kind, bool Reboot = false, string Vi = "", string En = "");
