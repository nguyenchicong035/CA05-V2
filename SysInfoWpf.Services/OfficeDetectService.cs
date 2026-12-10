using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.Office;
using Windows.ApplicationModel;
using Windows.Management.Deployment;
using Windows.System;

namespace SysInfoWpf.Services;

public sealed class OfficeDetectService : IOfficeDetector, IOfficeInventoryReader
{
	private const string C2RConfig = "SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration";

	private const string C2RReleaseIds = "SOFTWARE\\Microsoft\\Office\\ClickToRun\\ProductReleaseIDs";

	private const string UninstallKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(45L);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public InstalledOffice Detect()
	{
		InstalledOffice installedOffice = new InstalledOffice();
		try
		{
			bool hasC2R = ReadClickToRun(installedOffice);
			List<string> list = (List<string>)(installedOffice.MsiProducts = ReadMsiProducts());
			installedOffice.HasVisio = installedOffice.ProductReleaseIds.Any(OfficeDetectLogic.IsVisio) || list.Any(OfficeDetectLogic.IsVisio);
			installedOffice.HasProject = installedOffice.ProductReleaseIds.Any(OfficeDetectLogic.IsProject) || list.Any(OfficeDetectLogic.IsProject);
			installedOffice.Kind = OfficeDetectLogic.KindOf(hasC2R, list.Count > 0);
		}
		catch (Exception ex)
		{
			installedOffice.Kind = OfficeInstallKind.Unknown;
			installedOffice.Error = L("Không đọc được thông tin Office trong registry: " + ex.Message, "Could not read Office information from the registry: " + ex.Message);
		}
		installedOffice.RunningApps = ReadRunningApps();
		return installedOffice;
	}

	private static bool ReadClickToRun(InstalledOffice r)
	{
		RegistryView[] array = new RegistryView[2]
		{
			RegistryView.Registry64,
			RegistryView.Registry32
		};
		foreach (RegistryView view in array)
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration");
			if (registryKey2 != null)
			{
				IReadOnlyList<string> readOnlyList = OfficeDetectLogic.SplitReleaseIds(registryKey2.GetValue("ProductReleaseIds") as string);
				if (readOnlyList.Count != 0)
				{
					r.ProductReleaseIds = readOnlyList;
					r.Version = (registryKey2.GetValue("VersionToReport") as string) ?? "";
					r.Platform = (registryKey2.GetValue("Platform") as string) ?? "";
					r.Channel = OfficeDetectLogic.ChannelName(registryKey2.GetValue("UpdateChannel") as string, registryKey2.GetValue("CDNBaseUrl") as string);
					r.Languages = OfficeDetectLogic.ParseCultures(ReadCultureKeys(registryKey), registryKey2.GetValue("ClientCulture") as string);
					return true;
				}
			}
		}
		return false;
	}

	private static IEnumerable<string> ReadCultureKeys(RegistryKey hklm)
	{
		return ReadActiveSubKeyNames(hklm, "culture");
	}

	private static IReadOnlyList<string> ReadActiveSubKeyNames(RegistryKey hklm, string sub)
	{
		using RegistryKey registryKey = hklm.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\ProductReleaseIDs");
		if (registryKey == null)
		{
			return Array.Empty<string>();
		}
		string text = registryKey.GetValue("ActiveConfiguration") as string;
		string[] obj = (string.IsNullOrEmpty(text) ? registryKey.GetSubKeyNames() : new string[1] { text });
		List<string> list = new List<string>();
		string[] array = obj;
		foreach (string text2 in array)
		{
			using RegistryKey registryKey2 = registryKey.OpenSubKey((sub.Length == 0) ? text2 : (text2 + "\\" + sub));
			if (registryKey2 != null)
			{
				list.AddRange(registryKey2.GetSubKeyNames());
			}
		}
		return list;
	}

	private static List<string> ReadMsiProducts()
	{
		List<string> list = new List<string>();
		RegistryView[] array = new RegistryView[2]
		{
			RegistryView.Registry64,
			RegistryView.Registry32
		};
		foreach (RegistryView view in array)
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
			if (registryKey2 == null)
			{
				continue;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				if (!OfficeDetectLogic.MsiOfficeYear(text).HasValue)
				{
					continue;
				}
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
				if (registryKey3 == null)
				{
					continue;
				}
				string text2 = registryKey3.GetValue("DisplayName") as string;
				int systemComponent = ((registryKey3.GetValue("SystemComponent") is int num) ? num : 0);
				if (OfficeDetectLogic.IsMsiOfficeProduct(text, text2, systemComponent))
				{
					string text3 = registryKey3.GetValue("DisplayVersion") as string;
					string text4 = (string.IsNullOrEmpty(text3) ? text2 : (text2 + " (" + text3 + ")"));
					if (!list.Contains(text4, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(text4);
					}
				}
			}
		}
		return list;
	}

	private static IReadOnlyList<string> ReadRunningApps()
	{
		List<string> list = new List<string>();
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				list.Add(process.ProcessName);
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return OfficeDetectLogic.FilterOfficeProcesses(list);
	}

	public OfficeLicenseState ReadLicenseState()
	{
		return ReadLicenseCore(Detect().Kind).State;
	}

	private static (OfficeLicenseState State, string Tool) ReadLicenseCore(OfficeInstallKind kind)
	{
		try
		{
			if (kind == OfficeInstallKind.None)
			{
				return (State: OfficeLicenseState.NotInstalled, Tool: "");
			}
			OfficeLicenseState? vnext = null;
			OfficeLicenseState? ospp = null;
			string text = FindTool("vNextDiag.ps1");
			if (text != null)
			{
				string text2 = RunTool(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\\v1.0\\powershell.exe"), "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", text, "-action", "list");
				if (text2 != null)
				{
					vnext = OfficeDetectLogic.StateFromVNext(OfficeDetectLogic.ParseVNextDiag(text2));
				}
			}
			if (!vnext.HasValue)
			{
				string text3 = FindTool("OSPP.VBS");
				if (text3 != null)
				{
					string text4 = RunTool(Path.Combine(Environment.SystemDirectory, "cscript.exe"), "//NoLogo", text3, "/dstatus");
					if (text4 != null)
					{
						ospp = OfficeDetectLogic.StateFromOspp(text4);
					}
				}
			}
			OfficeLicenseState item = OfficeDetectLogic.Combine(kind, vnext, ospp);
			string item2;
			if (vnext.HasValue)
			{
				item2 = "vNextDiag.ps1";
			}
			else
			{
				item2 = (ospp.HasValue ? "OSPP.VBS" : "");
			}
			return (State: item, Tool: item2);
		}
		catch (Exception)
		{
			return (State: OfficeLicenseState.Error, Tool: "");
		}
	}

	public OfficeInventory ReadInventory()
	{
		OfficeInventory inv = new OfficeInventory();
		List<OfficeInstalledProduct> products = new List<OfficeInstalledProduct>();
		List<string> errors = new List<string>();
		Try("Click-to-Run", "Click-to-Run", () =>
		{
			products.AddRange(ReadC2RProducts());
		});
		Try("Office MSI", "Office MSI", () =>
		{
			products.AddRange(ReadMsiInventory());
		});
		Try("Microsoft Store", "Microsoft Store", () =>
		{
			products.AddRange(ReadStoreProducts());
		});
		Try("Tệp Outlook", "Outlook files", () =>
		{
			inv.PstFilesFound = HasOutlookDataFiles();
		});
		inv.Products = products;
		inv.RunningApps = ReadRunningApps();
		bool flag = products.Any((OfficeInstalledProduct p) => p.Source == OfficeProductSource.ClickToRun);
		bool flag2 = products.Any((OfficeInstalledProduct p) => p.Source == OfficeProductSource.Msi);
		OfficeInstallKind kind = ((products.Count != 0) ? ((flag | flag2) ? OfficeDetectLogic.KindOf(flag, flag2) : OfficeInstallKind.Unknown) : OfficeInstallKind.None);
		OfficeLicenseState officeLicenseState;
		string tool;
		if (errors.Count <= 0 || products.Count != 0)
		{
			(officeLicenseState, tool) = ReadLicenseCore(kind);
		}
		else
		{
			officeLicenseState = OfficeLicenseState.Unknown;
			tool = "";
		}
		inv.License = officeLicenseState;
		(inv.LicenseDetailVi, inv.LicenseDetailEn) = OfficeDetectLogic.LicenseDetail(officeLicenseState, tool);
		inv.Error = string.Join("\n", errors);
		return inv;
		void Try(string partVi, string partEn, Action a)
		{
			try
			{
				a();
			}
			catch (Exception ex)
			{
				errors.Add(L(partVi + ": " + ex.Message, partEn + ": " + ex.Message));
			}
		}
	}

	private static List<OfficeInstalledProduct> ReadC2RProducts()
	{
		List<OfficeInstalledProduct> list = new List<OfficeInstalledProduct>();
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		Dictionary<string, (string, string, string, List<string>)> dictionary = new Dictionary<string, (string, string, string, List<string>)>(StringComparer.OrdinalIgnoreCase);
		using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall"))
		{
			if (registryKey2 != null)
			{
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames)
				{
					(string, string)? tuple = OfficeDetectLogic.ParseC2RArpKeyName(text);
					if (!tuple.HasValue)
					{
						continue;
					}
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
					string text2 = (registryKey3?.GetValue("UninstallString") as string) ?? "";
					if (text2.Contains("OfficeClickToRun.exe", StringComparison.OrdinalIgnoreCase))
					{
						var (key, text3) = tuple.Value;
						if (!dictionary.TryGetValue(key, out var value))
						{
							value = (OfficeDetectLogic.StripLangSuffix((registryKey3.GetValue("DisplayName") as string) ?? "", text3), text2, (registryKey3.GetValue("DisplayVersion") as string) ?? "", new List<string>());
						}
						value.Item4.Add(text3);
						dictionary[key] = value;
					}
				}
			}
		}
		using RegistryKey registryKey4 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration");
		IReadOnlyList<string> readOnlyList = OfficeDetectLogic.SplitReleaseIds(registryKey4?.GetValue("ProductReleaseIds") as string);
		string version = (registryKey4?.GetValue("VersionToReport") as string) ?? "";
		string platform = (registryKey4?.GetValue("Platform") as string) ?? "";
		string text4 = (registryKey4?.GetValue("InstallationPath") as string) ?? "";
		string text5 = (registryKey4?.GetValue("ClientFolder") as string) ?? "";
		IReadOnlyList<string> source = ReadActiveSubKeyNames(registryKey, "");
		foreach (string prid in readOnlyList)
		{
			OfficeInstalledProduct officeInstalledProduct = NewProduct(prid, OfficeProductSource.ClickToRun);
			officeInstalledProduct.Version = version;
			officeInstalledProduct.Platform = platform;
			string text6 = source.FirstOrDefault((string n) => n.StartsWith(prid + ".", StringComparison.OrdinalIgnoreCase));
			IReadOnlyList<string> readOnlyList3;
			if (text6 == null)
			{
				IReadOnlyList<string> readOnlyList2 = Array.Empty<string>();
				readOnlyList3 = readOnlyList2;
			}
			else
			{
				readOnlyList3 = OfficeDetectLogic.ParseCultures(ReadActiveSubKeyNames(registryKey, text6), null);
			}
			IReadOnlyList<string> readOnlyList4 = readOnlyList3;
			List<string> list2 = new List<string>();
			if (dictionary.TryGetValue(prid, out var value2))
			{
				string displayName;
				if (value2.Item1.Length > 0)
				{
					(displayName, _, _, _) = value2;
				}
				else
				{
					displayName = prid;
				}
				officeInstalledProduct.DisplayName = displayName;
				officeInstalledProduct.UninstallString = value2.Item2;
				if (readOnlyList4.Count == 0)
				{
					readOnlyList4 = value2.Item4;
				}
				dictionary.Remove(prid);
			}
			else
			{
				officeInstalledProduct.DisplayName = prid;
				list2.Add(L("Không có mục gỡ trong Ứng dụng đã cài của Windows", "No entry in Windows Installed apps"));
			}
			officeInstalledProduct.Languages = readOnlyList4;
			if (text5.Length > 0 && !File.Exists(Path.Combine(text5, "OfficeClickToRun.exe")))
			{
				list2.Add(L("Thiếu OfficeClickToRun.exe", "OfficeClickToRun.exe is missing"));
			}
			if (text4.Length > 0 && !Directory.Exists(Path.Combine(text4, "root")))
			{
				list2.Add(L("Thiếu thư mục cài Office (root)", "Office install folder (root) is missing"));
			}
			SetBroken(officeInstalledProduct, list2);
			list.Add(officeInstalledProduct);
		}
		foreach (var (text8, tuple5) in dictionary)
		{
			OfficeInstalledProduct officeInstalledProduct2 = NewProduct(text8, OfficeProductSource.ClickToRun);
			string displayName2;
			if (tuple5.Item1.Length <= 0)
			{
				displayName2 = text8;
			}
			else
			{
				(displayName2, _, _, _) = tuple5;
			}
			officeInstalledProduct2.DisplayName = displayName2;
			officeInstalledProduct2.Version = tuple5.Item3;
			officeInstalledProduct2.Platform = platform;
			officeInstalledProduct2.Languages = tuple5.Item4;
			officeInstalledProduct2.UninstallString = tuple5.Item2;
			SetBroken(officeInstalledProduct2, new List<string> { L("Còn mục gỡ nhưng Click-to-Run không còn sản phẩm này", "Uninstall entry remains but Click-to-Run no longer has this product") });
			list.Add(officeInstalledProduct2);
		}
		return list;
	}

	private static List<OfficeInstalledProduct> ReadMsiInventory()
	{
		List<OfficeInstalledProduct> list = new List<OfficeInstalledProduct>();
		RegistryView[] array = new RegistryView[2]
		{
			RegistryView.Registry64,
			RegistryView.Registry32
		};
		foreach (RegistryView view in array)
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
			if (registryKey2 == null)
			{
				continue;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string code in subKeyNames)
			{
				if (!OfficeDetectLogic.MsiOfficeYear(code).HasValue || list.Any((OfficeInstalledProduct x) => x.Id.Equals(code, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(code);
				if (registryKey3 == null)
				{
					continue;
				}
				string text = registryKey3.GetValue("DisplayName") as string;
				int systemComponent = ((registryKey3.GetValue("SystemComponent") is int num) ? num : 0);
				if (OfficeDetectLogic.IsMsiOfficeProduct(code, text, systemComponent))
				{
					OfficeInstalledProduct officeInstalledProduct = NewProduct(code, OfficeProductSource.Msi);
					officeInstalledProduct.DisplayName = text;
					officeInstalledProduct.Version = (registryKey3.GetValue("DisplayVersion") as string) ?? "";
					officeInstalledProduct.Platform = OfficeDetectLogic.MsiPlatform(code);
					string text2 = OfficeDetectLogic.MsiLanguage(code);
					officeInstalledProduct.Languages = ((text2.Length <= 0) ? Array.Empty<string>() : new string[1] { text2 });
					officeInstalledProduct.IsVisio = OfficeDetectLogic.IsVisio(text);
					officeInstalledProduct.IsProject = OfficeDetectLogic.IsProject(text);
					officeInstalledProduct.IsLanguagePack = OfficeDetectLogic.IsLanguagePackName(text);
					officeInstalledProduct.UninstallString = (registryKey3.GetValue("UninstallString") as string) ?? "";
					List<string> list2 = new List<string>();
					string path = OfficeDetectLogic.ExtractExePath(officeInstalledProduct.UninstallString);
					if (officeInstalledProduct.UninstallString.Length == 0)
					{
						list2.Add(L("Không có chuỗi gỡ", "No uninstall command"));
					}
					else if (Path.IsPathRooted(path) && !File.Exists(path))
					{
						list2.Add(L("Chuỗi gỡ trỏ tới tệp không tồn tại", "Uninstall command points to a missing file"));
					}
					string text3 = (registryKey3.GetValue("InstallLocation") as string) ?? "";
					if (text3.Length > 0 && !Directory.Exists(text3))
					{
						list2.Add(L("Thư mục cài không còn", "Install folder no longer exists"));
					}
					SetBroken(officeInstalledProduct, list2);
					list.Add(officeInstalledProduct);
				}
			}
		}
		return list;
	}

	private static List<OfficeInstalledProduct> ReadStoreProducts()
	{
		List<OfficeInstalledProduct> list = new List<OfficeInstalledProduct>();
		foreach (Package item in new PackageManager().FindPackagesForUser(string.Empty))
		{
			string name = item.Id.Name;
			if (!OfficeDetectLogic.IsStoreOfficeListed(name))
			{
				continue;
			}
			OfficeInstalledProduct officeInstalledProduct = NewProduct(item.Id.FamilyName, OfficeProductSource.Store);
			string text = "";
			try
			{
				text = item.DisplayName;
			}
			catch
			{
			}
			officeInstalledProduct.DisplayName = (string.IsNullOrEmpty(text) ? name : text);
			PackageVersion version = item.Id.Version;
			officeInstalledProduct.Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
			OfficeInstalledProduct officeInstalledProduct2 = officeInstalledProduct;
			officeInstalledProduct2.Platform = item.Id.Architecture switch
			{
				ProcessorArchitecture.X64 => "x64", 
				ProcessorArchitecture.X86 => "x86", 
				ProcessorArchitecture.Arm => "arm", 
				_ => "", 
			};
			officeInstalledProduct.IsVisio = OfficeDetectLogic.IsVisio(name);
			officeInstalledProduct.IsProject = OfficeDetectLogic.IsProject(name);
			officeInstalledProduct.IsLanguagePack = OfficeDetectLogic.IsLanguagePackName(name);
			List<string> list2 = new List<string>();
			try
			{
				if (!item.Status.VerifyIsOK())
				{
					list2.Add(L("Windows báo gói ứng dụng có lỗi", "Windows reports the app package has a problem"));
				}
			}
			catch
			{
				list2.Add(L("Không đọc được trạng thái gói ứng dụng", "Could not read the app package status"));
			}
			SetBroken(officeInstalledProduct, list2);
			list.Add(officeInstalledProduct);
		}
		return list;
	}

	private static OfficeInstalledProduct NewProduct(string id, OfficeProductSource src)
	{
		return new OfficeInstalledProduct
		{
			Id = id,
			Source = src,
			IsVisio = OfficeDetectLogic.IsVisio(id),
			IsProject = OfficeDetectLogic.IsProject(id),
			IsLanguagePack = OfficeDetectLogic.IsLanguagePackName(id)
		};
	}

	private static void SetBroken(OfficeInstalledProduct p, List<string> reasons)
	{
		p.LooksBroken = reasons.Count > 0;
		p.BrokenReason = string.Join("; ", reasons);
	}

	private static bool HasOutlookDataFiles()
	{
		List<string> list = new List<string>
		{
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft\\Outlook"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Outlook Files")
		};
		string directoryName = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
		if (!string.IsNullOrEmpty(directoryName) && Directory.Exists(directoryName))
		{
			EnumerationOptions enumerationOptions = new EnumerationOptions
			{
				IgnoreInaccessible = true
			};
			foreach (string item in Directory.EnumerateDirectories(directoryName, "*", enumerationOptions))
			{
				list.Add(Path.Combine(item, "AppData\\Local\\Microsoft\\Outlook"));
				list.Add(Path.Combine(item, "Documents\\Outlook Files"));
				foreach (string item2 in Directory.EnumerateDirectories(item, "OneDrive*", enumerationOptions))
				{
					list.Add(Path.Combine(item2, "Documents\\Outlook Files"));
				}
			}
		}
		EnumerationOptions enumerationOptions2 = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = true,
			MaxRecursionDepth = 3
		};
		foreach (string item3 in list.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				if (Directory.Exists(item3) && Directory.EnumerateFiles(item3, "*.?st", enumerationOptions2).Any(OfficeDetectLogic.IsOutlookDataFile))
				{
					return true;
				}
			}
			catch (Exception)
			{
			}
		}
		return false;
	}

	private static string FindTool(string fileName)
	{
		List<string> list = new List<string>();
		using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
		{
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration");
			if (registryKey2?.GetValue("InstallationPath") is string { Length: >0 } text)
			{
				list.Add(text);
			}
		}
		string[] array = new string[3]
		{
			Environment.GetEnvironmentVariable("ProgramW6432"),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
		};
		foreach (string text2 in array)
		{
			if (!string.IsNullOrEmpty(text2))
			{
				list.Add(Path.Combine(text2, "Microsoft Office"));
			}
		}
		foreach (string item in list.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			array = new string[4] { "root\\Office16", "Office16", "Office15", "Office14" };
			foreach (string path in array)
			{
				string text3 = Path.Combine(item, path, fileName);
				if (File.Exists(text3))
				{
					return text3;
				}
			}
		}
		return null;
	}

	private static string RunTool(string exe, params string[] args)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			WindowStyle = ProcessWindowStyle.Hidden,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8
		};
		foreach (string item in args)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		try
		{
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return null;
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(ToolTimeout))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return null;
			}
			process.WaitForExit();
			return task.Result;
		}
		catch (Exception)
		{
			return null;
		}
	}
}
