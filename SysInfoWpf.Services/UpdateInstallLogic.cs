using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class UpdateInstallLogic
{
	public const string UninstallKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{39CA872A-B3E3-43B9-AD9A-DB3991C5D31B}_is1";

	public const string UpdateParam = "/CA05UPDATE=1";

	private static readonly byte[] InnoMarker = Encoding.ASCII.GetBytes("Inno Setup Setup Data");

	private const string TrustedDomain = "hoangngocquanganh.com";

	public static bool IsInnoInstaller(byte[] head, int length)
	{
		if (head == null || length < 2 || head[0] != 77 || head[1] != 90)
		{
			return false;
		}
		return ((ReadOnlySpan<byte>)head.AsSpan(0, Math.Min(length, head.Length))).IndexOf((ReadOnlySpan<byte>)InnoMarker) >= 0;
	}

	public static bool IsInnoInstallerFile(string path, int maxBytes = 4194304)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			byte[] array = new byte[(int)Math.Min(maxBytes, fileStream.Length)];
			int i;
			int num;
			for (i = 0; i < array.Length; i += num)
			{
				if ((num = fileStream.Read(array, i, array.Length - i)) <= 0)
				{
					break;
				}
			}
			return IsInnoInstaller(array, i);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static string ResolvePackageType(string configured, bool isZip, bool isInno)
	{
		string text = (configured ?? "").Trim().ToLowerInvariant();
		if (text == "browser_link")
		{
			return text;
		}
		if (isInno)
		{
			return "installer_run";
		}
		if (isZip)
		{
			return "portable_swap";
		}
		if (!(text == "installer_run"))
		{
			return "portable_swap";
		}
		return "installer_run";
	}

	public static string InstallerArgs(bool msi, string msiPath = null)
	{
		if (!msi)
		{
			return "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /SP- /CA05UPDATE=1";
		}
		return "/i \"" + msiPath + "\" /passive /norestart";
	}

	public static bool PackageVersionOk(string packageVersion, string latest, string current)
	{
		Version version = Ver(packageVersion);
		Version version2 = Ver(latest);
		Version version3 = Ver(current);
		if (version != null && version2 != null && version3 != null && version == version2)
		{
			return version > version3;
		}
		return false;
	}

	private static Version Ver(string s)
	{
		Match match = Regex.Match(s ?? "", "\\d+(?:\\.\\d+){0,3}");
		if (!match.Success || !Version.TryParse(match.Value.Contains('.') ? match.Value : (match.Value + ".0"), out Version result))
		{
			return null;
		}
		return new Version(result.Major, result.Minor, Math.Max(0, result.Build), Math.Max(0, result.Revision));
	}

	public static bool IsTrustedBrowserLink(string url)
	{
		if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out Uri result) || result.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(result.UserInfo))
		{
			return false;
		}
		string text = result.IdnHost.TrimEnd('.').ToLowerInvariant();
		if (!(text == "hoangngocquanganh.com"))
		{
			return text.EndsWith(".hoangngocquanganh.com", StringComparison.Ordinal);
		}
		return true;
	}

	public static bool NeedsVersionSync(string installLocation, string appDir, string displayVersion, string current)
	{
		if (string.IsNullOrWhiteSpace(installLocation) || string.IsNullOrWhiteSpace(appDir) || string.IsNullOrWhiteSpace(current))
		{
			return false;
		}
		string a = installLocation.Trim().Trim('"').TrimEnd('\\');
		string b = appDir.Trim().TrimEnd('\\');
		if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return !string.Equals((displayVersion ?? "").Trim(), current.Trim(), StringComparison.OrdinalIgnoreCase);
	}
}
