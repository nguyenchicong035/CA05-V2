namespace SysInfoWpf.Services;

public sealed class ContextMenuItem
{
	public string RegistryPath { get; set; }

	public string KeyName { get; set; }

	public string CleanName => KeyName?.TrimStart('-') ?? "";

	public string TargetLocation { get; set; }

	public string ClsidOrCommand { get; set; }

	public bool IsEnabled => !(KeyName ?? "").StartsWith("-");

	public string StatusDisplay
	{
		get
		{
			if (!IsEnabled)
			{
				return "Đã tắt";
			}
			return "Đang bật";
		}
	}

	public string FullKeyPath => RegistryPath + "\\" + KeyName;
}
