using Microsoft.Win32;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Services;

internal sealed class Leftover
{
	public LeftoverKind Kind;

	public string Path = "";

	public RegistryHive Hive;

	public RegistryView View;

	public bool Checked = true;

	public bool Sure = true;

	public LeftoverCategory Category;

	public string Name = "";

	public object Deep;

	public bool Personal => Category == LeftoverCategory.Personal;

	public string Display
	{
		get
		{
			if (!(Deep is DeepItem { Display: var display }))
			{
				string result;
				switch (Kind)
				{
				case LeftoverKind.Registry:
					result = ((Hive == RegistryHive.LocalMachine) ? "HKLM\\" : "HKCU\\") + ((View == RegistryView.Registry32 && Hive == RegistryHive.LocalMachine) ? Path.Replace("SOFTWARE\\", "SOFTWARE\\WOW6432Node\\") : Path);
					break;
				case LeftoverKind.Service:
				case LeftoverKind.Task:
					result = Name + "  →  " + Path;
					break;
				case LeftoverKind.Startup:
					result = ((Hive == RegistryHive.LocalMachine) ? "HKLM\\" : "HKCU\\") + Name.Replace("|", " : ") + "  →  " + Path;
					break;
				default:
					result = Path;
					break;
				}
				return result;
			}
			return display;
		}
	}
}
