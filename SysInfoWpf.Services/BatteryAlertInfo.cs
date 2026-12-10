using System;

namespace SysInfoWpf.Services;

public sealed class BatteryAlertInfo
{
	public BatteryAlertKind Kind { get; set; }

	public string MessageKey { get; set; }

	public object[] Args { get; set; } = new object[0];

	public DateTime Time { get; set; } = DateTime.Now;

	public string Message => LanguageManager.T(MessageKey, Args);
}
