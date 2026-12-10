using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace SysInfoWpf.Services;

internal static class AppxNative
{
	private static PackageManager New()
	{
		return new PackageManager();
	}

	private static List<Package> MineOrNull()
	{
		try
		{
			return New().FindPackagesForUser(string.Empty).ToList();
		}
		catch (Exception ex)
		{
			Diag.Silent("AppxNative.list", ex);
			return null;
		}
	}

	private static string NameOf(Package p)
	{
		try
		{
			return p.Id.Name;
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static string FullOf(Package p)
	{
		try
		{
			return p.Id.FullName;
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static int CurrentUserPresence(string packageName)
	{
		List<Package> list = MineOrNull();
		if (list == null)
		{
			return 2;
		}
		return (!list.Any((Package p) => string.Equals(NameOf(p), packageName, StringComparison.OrdinalIgnoreCase))) ? 1 : 0;
	}

	public static bool? CurrentUserHas(string packageFullName, string packageFamilyName)
	{
		string full = packageFullName ?? "";
		string fam = packageFamilyName ?? "";
		if (full.Length == 0 && fam.Length == 0)
		{
			return null;
		}
		return MineOrNull()?.Any((Package p) =>
		{
			try
			{
				return (full.Length > 0 && string.Equals(p.Id.FullName, full, StringComparison.OrdinalIgnoreCase)) || (fam.Length > 0 && string.Equals(p.Id.FamilyName, fam, StringComparison.OrdinalIgnoreCase));
			}
			catch (Exception)
			{
				return false;
			}
		});
	}

	public static int Preflight(string packageFullName)
	{
		List<Package> list = MineOrNull();
		if (list == null)
		{
			return AppRestoreLogic.PreflightCode(queryOk: false, found: false, isFramework: false, isResource: false, systemSigned: false, hasDependents: false);
		}
		Package p = list.FirstOrDefault((Package x) => string.Equals(FullOf(x), packageFullName, StringComparison.OrdinalIgnoreCase));
		if (p == null)
		{
			return AppRestoreLogic.PreflightCode(queryOk: true, found: false, isFramework: false, isResource: false, systemSigned: false, hasDependents: false);
		}
		try
		{
			bool systemSigned = p.SignatureKind == PackageSignatureKind.System;
			bool hasDependents = list.Any((Package o) => (object)o != p && !string.Equals(FullOf(o), packageFullName, StringComparison.OrdinalIgnoreCase) && DependsOn(o, packageFullName));
			return AppRestoreLogic.PreflightCode(queryOk: true, found: true, p.IsFramework, p.IsResourcePackage, systemSigned, hasDependents);
		}
		catch (Exception ex)
		{
			Diag.Silent("AppxNative.preflight", ex);
			return AppRestoreLogic.PreflightCode(queryOk: false, found: false, isFramework: false, isResource: false, systemSigned: false, hasDependents: false);
		}
	}

	private static bool DependsOn(Package o, string full)
	{
		try
		{
			return o.Dependencies.Any((Package d) => string.Equals(FullOf(d), full, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool RemoveForCurrentUser(string packageFullName, int timeoutMs, IProgress<string> logger)
	{
		try
		{
			Task<DeploymentResult> task = New().RemovePackageAsync(packageFullName).AsTask();
			if (!task.Wait(timeoutMs))
			{
				logger?.Report(LanguageManager.IsEnglish ? "The command timed out." : "Hết thời gian chờ lệnh.");
				return false;
			}
			DeploymentResult result = task.Result;
			if (result?.ExtendedErrorCode != null && result.ExtendedErrorCode.HResult != 0)
			{
				Diag.Log("AppxNative", "Warn", "remove " + packageFullName + ": " + result.ErrorText);
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("AppxNative", "Warn", "remove " + packageFullName, ex);
			return false;
		}
	}

	public static bool RegisterByFamilyName(string familyName, int timeoutMs, out string error)
	{
		error = "";
		try
		{
			Task<DeploymentResult> task = New().RegisterPackageByFamilyNameAsync(familyName, null, DeploymentOptions.None, null, null).AsTask();
			if (!task.Wait(timeoutMs))
			{
				error = "timeout";
				return false;
			}
			DeploymentResult result = task.Result;
			if (result?.ExtendedErrorCode != null && result.ExtendedErrorCode.HResult != 0)
			{
				error = result.ErrorText + " " + result.ExtendedErrorCode.Message;
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Exception ex2 = ((ex is AggregateException { InnerException: not null } ex3) ? ex3.InnerException : ex);
			error = ex2.Message ?? "";
			Diag.Silent("AppxNative.register", ex2);
			return false;
		}
	}

	public static bool AddPackage(string path, IEnumerable<string> dependencyPaths, int timeoutMs, out string error)
	{
		error = "";
		try
		{
			List<Uri> dependencyPackageUris = dependencyPaths.Select((string p) => new Uri(p)).ToList();
			Task<DeploymentResult> task = New().AddPackageAsync(new Uri(path), dependencyPackageUris, DeploymentOptions.ForceApplicationShutdown).AsTask();
			if (!task.Wait(timeoutMs))
			{
				error = "timeout";
				return false;
			}
			DeploymentResult result = task.Result;
			if (result?.ExtendedErrorCode != null && result.ExtendedErrorCode.HResult != 0)
			{
				error = result.ErrorText + " " + result.ExtendedErrorCode.Message;
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Exception ex2 = ((ex is AggregateException { InnerException: not null } ex3) ? ex3.InnerException : ex);
			error = ex2.Message ?? "";
			Diag.Silent("AppxNative.add", ex2);
			return false;
		}
	}
}
