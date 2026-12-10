using System;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepItem
{
	public DeepKind Kind;

	public string Path = "";

	public string Root = "";

	public string Value = "";

	public string Name = "";

	public string Target = "";

	public DeepWhy Why;

	public bool Sure;

	public bool Checked;

	public bool Personal;

	public string SharedWith = "";

	public string Key => (Kind.ToString() + "|" + Root + "|" + (Path ?? "").TrimEnd('\\') + "|" + Value + "|" + Name).ToLowerInvariant();

	public string Display
	{
		get
		{
			switch (Kind)
			{
			case DeepKind.Registry:
				return RegDisplay(Root, Path);
			case DeepKind.Startup:
			case DeepKind.RegValue:
				return RegDisplay(Root, Path) + " : " + Value + ((Target.Length > 0) ? ("  →  " + Target) : "");
			case DeepKind.Service:
			case DeepKind.Task:
			case DeepKind.Driver:
				return Name + "  →  " + Target;
			case DeepKind.Firewall:
				return Name + "  →  " + Target;
			default:
				return Path;
			}
		}
	}

	public static string RegDisplay(string root, string path)
	{
		string text = path ?? "";
		if (root == "HKLM32" && text.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase))
		{
			text = "SOFTWARE\\WOW6432Node\\" + text.Substring(9);
		}
		return ((root == "HKCU") ? "HKCU\\" : "HKLM\\") + text;
	}
}
