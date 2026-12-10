using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace SysInfoWpf.Services.Uninstall;

internal static class StoreAppService
{
	private static bool Removable(Package p)
	{
		bool flag = false;
		bool isResource = false;
		bool signatureSystem = false;
		try
		{
			flag = p.IsFramework;
		}
		catch (Exception)
		{
			flag = true;
		}
		try
		{
			isResource = p.IsResourcePackage;
		}
		catch (Exception)
		{
		}
		try
		{
			signatureSystem = p.SignatureKind == PackageSignatureKind.System;
		}
		catch (Exception)
		{
		}
		return StoreAppRules.CanRemove(p.Id.Name, flag, isResource, nonRemovable: false, signatureSystem);
	}

	public static List<StoreApp> List()
	{
		try
		{
			PackageManager packageManager = new PackageManager();
			List<StoreApp> list = new List<StoreApp>();
			foreach (Package item in packageManager.FindPackagesForUser(string.Empty))
			{
				try
				{
					if (Removable(item))
					{
						PackageVersion version = item.Id.Version;
						StoreApp storeApp = new StoreApp
						{
							Name = item.Id.Name,
							FullName = item.Id.FullName,
							FamilyName = item.Id.FamilyName,
							Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
						};
						try
						{
							storeApp.DisplayName = item.DisplayName ?? "";
						}
						catch (Exception)
						{
						}
						try
						{
							storeApp.Publisher = item.PublisherDisplayName ?? "";
						}
						catch (Exception)
						{
						}
						try
						{
							storeApp.InstallLocation = item.InstalledLocation?.Path ?? "";
						}
						catch (Exception)
						{
						}
						try
						{
							storeApp.Installed = item.InstalledDate.LocalDateTime;
						}
						catch (Exception)
						{
						}
						if (string.IsNullOrWhiteSpace(storeApp.DisplayName) || storeApp.DisplayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
						{
							storeApp.DisplayName = storeApp.Name;
						}
						list.Add(storeApp);
					}
				}
				catch (Exception ex5)
				{
					Diag.Silent("StoreAppService.pkg", ex5);
				}
			}
			return (from g in list.GroupBy((StoreApp x) => x.FamilyName, StringComparer.OrdinalIgnoreCase)
				select g.First()).ToList();
		}
		catch (Exception ex6)
		{
			Diag.Log("Uninstall", "Warn", "PackageManager list", ex6);
			return null;
		}
	}

	public static bool Installed(string familyName)
	{
		try
		{
			return new PackageManager().FindPackagesForUser(string.Empty, familyName).Any();
		}
		catch (Exception)
		{
			return true;
		}
	}

	public static async Task<(string Vi, string En)> RemoveAsync(string fullName)
	{
		try
		{
			PackageManager packageManager = new PackageManager();
			Package package = packageManager.FindPackageForUser(string.Empty, fullName);
			if (package == null)
			{
				return (Vi: "", En: "");
			}
			if (!Removable(package) || BloatwarePreinstall.IsProtectedPackage(package.Id.Name))
			{
				return (Vi: "Gói hệ thống / được bảo vệ — CA05 không gỡ", En: "System / protected package — CA05 does not remove it");
			}
			DeploymentResult deploymentResult = await packageManager.RemovePackageAsync(fullName).AsTask().ConfigureAwait(continueOnCapturedContext: false);
			if (deploymentResult.ExtendedErrorCode != null && deploymentResult.ExtendedErrorCode.HResult != 0)
			{
				Diag.Log("Uninstall", "Warn", "RemovePackageAsync " + fullName + ": " + deploymentResult.ErrorText, deploymentResult.ExtendedErrorCode);
				return (Vi: $"Windows không gỡ được gói (mã 0x{deploymentResult.ExtendedErrorCode.HResult:X8})", En: $"Windows could not remove the package (code 0x{deploymentResult.ExtendedErrorCode.HResult:X8})");
			}
			return (Vi: "", En: "");
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "RemovePackageAsync " + fullName, ex);
			return (Vi: $"Windows không gỡ được gói (mã 0x{ex.HResult:X8})", En: $"Windows could not remove the package (code 0x{ex.HResult:X8})");
		}
	}
}
