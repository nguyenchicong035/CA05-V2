using System;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal static class StoreAppRules
{
	private static readonly string[] Extra = new string[23]
	{
		"microsoft.windowsstore", "microsoft.desktopappinstaller", "microsoft.sechealthui", "microsoft.windows.", "windows.", "microsoft.ui.xaml", "microsoft.vclibs", "microsoft.net.", "microsoft.services.store.engagement", "microsoft.windowsappruntime",
		"microsoftwindows.", "microsoft.lockapp", "microsoft.aad.brokerplugin", "microsoft.accountscontrol", "microsoft.bioenrollment", "microsoft.credentialdialoghost", "microsoft.asynctextservice", "microsoft.ecapp", "microsoft.win32webviewhost", "ncsiuwpapp",
		"microsoft.xboxgamecallableui", "microsoft.winappruntime", "microsoftcorporationii.winappruntime"
	};

	public static bool Protected(string packageName)
	{
		string n = (packageName ?? "").Split('_')[0].Trim().ToLowerInvariant();
		if (n.Length == 0)
		{
			return true;
		}
		if (Extra.Any((string x) => (!x.EndsWith(".")) ? (n == x || n.StartsWith(x + ".", StringComparison.Ordinal)) : n.StartsWith(x, StringComparison.Ordinal)))
		{
			return true;
		}
		return BloatwarePreinstall.IsProtectedPackage(n);
	}

	public static string FamilyOf(string fullName)
	{
		string[] array = (fullName ?? "").Trim().Split('_');
		if (array.Length != 5 || array[0].Length <= 0 || array[4].Length <= 0)
		{
			return "";
		}
		return array[0] + "_" + array[4];
	}

	public static bool CanRemove(string packageName, bool isFramework, bool isResource, bool nonRemovable, bool signatureSystem, bool isBundle = false)
	{
		if (!isFramework && !isResource && !nonRemovable && !signatureSystem)
		{
			return !Protected(packageName);
		}
		return false;
	}
}
