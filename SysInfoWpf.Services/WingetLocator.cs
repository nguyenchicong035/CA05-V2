using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter.Install;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace SysInfoWpf.Services;

internal static class WingetLocator
{
	public const string FamilyName = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";

	private static string _cached;

	private static bool _logged;

	private static readonly object Gate = new object();

	public static string Find()
	{
		lock (Gate)
		{
			if (_cached != null && File.Exists(_cached))
			{
				return _cached;
			}
			_cached = null;
			try
			{
				string text = InstalledLocation();
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
				string text2 = ((text == null) ? null : Path.Combine(text, "winget.exe"));
				if (text2 != null && WingetPathRule.IsInsideWindowsApps(text, folderPath) && File.Exists(text2) && TrustedPackageChain(text, folderPath) && IsMicrosoftSigned(text2))
				{
					_cached = text2;
				}
				else if (!_logged && (_logged = true))
				{
					Diag.Log("Winget", "Info", "khong thay winget dang tin: " + (text ?? "(chua cai App Installer)"));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("WingetLocator", ex);
			}
			return _cached ?? "";
		}
	}

	private static string InstalledLocation()
	{
		PackageManager packageManager = new PackageManager();
		Package best = null;
		try
		{
			Pick(packageManager.FindPackagesForUser(string.Empty, "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe"));
		}
		catch (Exception ex)
		{
			Diag.Silent("WingetLocator.user", ex);
		}
		if (best == null)
		{
			try
			{
				Pick(packageManager.FindPackages("Microsoft.DesktopAppInstaller_8wekyb3d8bbwe"));
			}
			catch (Exception ex2)
			{
				Diag.Silent("WingetLocator.all", ex2);
			}
		}
		return best?.InstalledLocation?.Path;
		void Pick(IEnumerable<Package> list)
		{
			foreach (Package item in list)
			{
				try
				{
					if (best == null || Ver(item) > Ver(best))
					{
						best = item;
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("WingetLocator.pkg", ex3);
				}
			}
		}
	}

	private static bool TrustedPackageChain(string loc, string pf)
	{
		try
		{
			string b = Path.GetFullPath(Path.Combine(pf, "WindowsApps")).TrimEnd('\\');
			for (string text = Path.GetFullPath(loc); text != null; text = Path.GetDirectoryName(text))
			{
				if (string.Equals(text.TrimEnd('\\'), b, StringComparison.OrdinalIgnoreCase))
				{
					DirectoryInfo directoryInfo = new DirectoryInfo(text);
					if (!directoryInfo.Exists || (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
					{
						return false;
					}
				}
				else if (!UpdateService.IsTrustedContainer(text))
				{
					return false;
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("WingetLocator.Chain", ex);
			return false;
		}
	}

	private static Version Ver(Package p)
	{
		PackageVersion version = p.Id.Version;
		return new Version(version.Major, version.Minor, version.Build, version.Revision);
	}

	private static bool IsMicrosoftSigned(string path)
	{
		try
		{
			if (!UpdateSignature.IsTrustedFile(path))
			{
				return false;
			}
			using X509Certificate x509Certificate = X509Certificate.CreateFromSignedFile(path);
			return SymptomEngine.IsMicrosoftSubject(x509Certificate.Subject);
		}
		catch (Exception)
		{
			return false;
		}
	}
}
