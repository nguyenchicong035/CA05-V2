using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class BrowserExtSnapshot
{
	public bool Is64;

	public Dictionary<BrowserKind, string> Exe = new Dictionary<BrowserKind, string>();

	public Dictionary<BrowserKind, List<InstalledBrowserExtension>> Installed = new Dictionary<BrowserKind, List<InstalledBrowserExtension>>();

	public Dictionary<string, Dictionary<BrowserKind, ExtBrowserState>> States = new Dictionary<string, Dictionary<BrowserKind, ExtBrowserState>>(StringComparer.Ordinal);

	public Dictionary<string, ExtZipState> Zip = new Dictionary<string, ExtZipState>(StringComparer.Ordinal);

	public Dictionary<string, string> ZipInstalled = new Dictionary<string, string>(StringComparer.Ordinal);

	public Dictionary<BrowserKind, Dictionary<string, ExtEnableState>> Enable = new Dictionary<BrowserKind, Dictionary<string, ExtEnableState>>();

	public string DefaultProgId = "";

	public static readonly BrowserKind[] Browsers = new BrowserKind[2]
	{
		BrowserKind.Chrome,
		BrowserKind.Edge
	};

	public IEnumerable<BrowserKind> Present => Browsers.Where((BrowserKind b) => Exe.ContainsKey(b));

	public ExtEnableState EnableOf(BrowserKind b, string extId)
	{
		if (!Enable.TryGetValue(b, out var value) || !value.TryGetValue(extId ?? "", out var value2))
		{
			return ExtEnableState.Unknown;
		}
		return value2;
	}

	public bool WaitingEnable(BrowserKind b, BrowserExtension e)
	{
		if (e == null || !e.Supports(b))
		{
			return false;
		}
		ExtBrowserState extBrowserState = (StatesOf(e.Id).TryGetValue(b, out var value) ? value : ExtBrowserState.NotSupported);
		bool flag = extBrowserState == ExtBrowserState.Pending;
		if (!flag)
		{
			bool flag2 = (uint)(extBrowserState - 4) <= 1u;
			flag = flag2 && EnableOf(b, e.IdFor(b)) == ExtEnableState.Disabled;
		}
		return flag;
	}

	public ExtZipState ZipOf(string id)
	{
		if (!Zip.TryGetValue(id ?? "", out var value))
		{
			return ExtZipState.NotInstalled;
		}
		return value;
	}

	public string ZipVersionOf(string id)
	{
		if (!ZipInstalled.TryGetValue(id ?? "", out var value))
		{
			return "";
		}
		return value;
	}

	public IReadOnlyDictionary<BrowserKind, ExtBrowserState> StatesOf(string id)
	{
		if (!States.TryGetValue(id ?? "", out var value))
		{
			return new Dictionary<BrowserKind, ExtBrowserState>();
		}
		return value;
	}

	public bool InProfile(BrowserKind b, string extId)
	{
		if (Installed.TryGetValue(b, out var value))
		{
			return value.Any((InstalledBrowserExtension x) => x.Id == extId);
		}
		return false;
	}

	public static BrowserExtSnapshot Take(IEnumerable<BrowserExtension> catalog, IExtRegistry reg, Func<BrowserKind, string> exe, Func<BrowserKind, string> userData, bool is64, string zipRoot = null)
	{
		BrowserExtSnapshot browserExtSnapshot = new BrowserExtSnapshot
		{
			Is64 = is64
		};
		BrowserKind[] browsers = Browsers;
		foreach (BrowserKind browserKind in browsers)
		{
			string text = exe?.Invoke(browserKind) ?? "";
			if (text.Length > 0)
			{
				browserExtSnapshot.Exe[browserKind] = text;
			}
			browserExtSnapshot.Installed[browserKind] = BrowserProfileScan.Scan(browserKind, userData?.Invoke(browserKind) ?? "");
		}
		foreach (BrowserExtension item in catalog ?? Enumerable.Empty<BrowserExtension>())
		{
			Dictionary<BrowserKind, ExtBrowserState> dictionary = new Dictionary<BrowserKind, ExtBrowserState>();
			browsers = Browsers;
			foreach (BrowserKind browserKind2 in browsers)
			{
				bool regKey = false;
				try
				{
					regKey = item.Supports(browserKind2) && BrowserExtLogic.HasRegistryInstall(reg, browserKind2, item.IdFor(browserKind2), is64);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) ? true : false)
				{
				}
				dictionary[browserKind2] = BrowserExtLogic.StateFor(item, browserKind2, browserExtSnapshot.Exe.ContainsKey(browserKind2), regKey, item.Supports(browserKind2) && browserExtSnapshot.InProfile(browserKind2, item.IdFor(browserKind2)));
			}
			browserExtSnapshot.States[item.Id] = dictionary;
			if (item.UsesZip && !string.IsNullOrEmpty(zipRoot))
			{
				string folder = ExtZipLogic.FolderFor(zipRoot, item);
				browserExtSnapshot.Zip[item.Id] = ExtZipLogic.StateOf(folder, item.ZipVersion);
				browserExtSnapshot.ZipInstalled[item.Id] = ExtZipLogic.InstalledVersion(folder) ?? "";
			}
		}
		List<BrowserExtension> source = (catalog ?? Enumerable.Empty<BrowserExtension>()).ToList();
		browsers = Browsers;
		foreach (BrowserKind b in browsers)
		{
			browserExtSnapshot.Enable[b] = BrowserExtTarget.ScanEnableStates(userData?.Invoke(b) ?? "", (from e in source
				where e.Supports(b)
				select e.IdFor(b)).Concat(browserExtSnapshot.Installed[b].Select((InstalledBrowserExtension x) => x.Id)));
		}
		return browserExtSnapshot;
	}

	public static BrowserExtSnapshot TakeMachine(IEnumerable<BrowserExtension> catalog)
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		BrowserExtSnapshot browserExtSnapshot = Take(catalog, new Win32ExtRegistry(), FindBrowserExe, (BrowserKind b) => BrowserProfileScan.UserDataDir(b, local), Environment.Is64BitOperatingSystem, ExtZipLogic.DefaultRoot());
		browserExtSnapshot.DefaultProgId = ReadDefaultProgId();
		return browserExtSnapshot;
	}

	public static string ReadDefaultProgId()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\https\\UserChoice", writable: false);
			return (registryKey?.GetValue("ProgId") as string) ?? "";
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) ? true : false)
		{
			return "";
		}
	}

	public static string FindBrowserExe(BrowserKind b)
	{
		string text = ((b == BrowserKind.Chrome) ? "chrome.exe" : "msedge.exe");
		List<string> list = new List<string>();
		RegistryKey[] array = new RegistryKey[2]
		{
			Registry.LocalMachine,
			Registry.CurrentUser
		};
		foreach (RegistryKey registryKey in array)
		{
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\" + text, writable: false);
				if (registryKey2?.GetValue("") is string { Length: >0 } text2)
				{
					list.Add(text2.Trim().Trim('"'));
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) ? true : false)
			{
			}
		}
		string text3 = ((b == BrowserKind.Chrome) ? Path.Combine("Google", "Chrome", "Application", text) : Path.Combine("Microsoft", "Edge", "Application", text));
		Environment.SpecialFolder[] array2 = new Environment.SpecialFolder[3]
		{
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86,
			Environment.SpecialFolder.LocalApplicationData
		};
		for (int i = 0; i < array2.Length; i++)
		{
			string folderPath = Environment.GetFolderPath(array2[i]);
			if (folderPath.Length > 0)
			{
				list.Add(Path.Combine(folderPath, text3));
			}
		}
		return PickBrowserExe(list, text3, text, File.Exists);
	}

	public static string PickBrowserExe(IEnumerable<string> cands, string vendorSub, string exe, Func<string, bool> exists)
	{
		return (from p in cands
			where p.EndsWith(exe, StringComparison.OrdinalIgnoreCase) && p.Replace('/', '\\').EndsWith("\\" + vendorSub, StringComparison.OrdinalIgnoreCase)
			orderby (p.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) >= 0) ? 1 : 0
			select p).FirstOrDefault(exists) ?? "";
	}
}
