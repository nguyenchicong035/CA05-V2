using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

public sealed class OfficeUninstallService : IOfficeUninstaller
{
	private sealed class Host : IOfficeUninstallHost, IOfficeLeftoverCleaner
	{
		private static readonly string[] OfficeShortcutNames = new string[21]
		{
			"Word", "Excel", "PowerPoint", "Outlook", "OneNote", "Access", "Publisher", "Visio", "Project", "Skype for Business",
			"Microsoft Word", "Microsoft Excel", "Microsoft PowerPoint", "Microsoft Outlook", "Microsoft OneNote", "Microsoft Access", "Microsoft Publisher", "Microsoft Visio", "Microsoft Project", "OneNote 2016",
			"OneDrive for Business"
		};

		public (int Ok, IReadOnlyList<string> Failed) CleanOfficeLeftovers()
		{
			List<Leftover> items = new List<Leftover>();
			foreach (string item in new string[2]
			{
				Sf(Environment.SpecialFolder.ProgramFiles),
				Sf(Environment.SpecialFolder.ProgramFilesX86)
			}.Where((string x) => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				Folder(Path.Combine(item, "Microsoft Office"));
			}
			string text = Sf(Environment.SpecialFolder.CommonApplicationData);
			if (text.Length > 0)
			{
				Folder(Path.Combine(text, "Microsoft", "ClickToRun"));
				Folder(Path.Combine(text, "Microsoft", "Office"));
			}
			foreach (string item2 in new string[2]
			{
				Sf(Environment.SpecialFolder.LocalApplicationData),
				Sf(Environment.SpecialFolder.ApplicationData)
			}.Where((string x) => x.Length > 0))
			{
				Folder(Path.Combine(item2, "Microsoft", "Office"));
			}
			foreach (string item3 in new string[2]
			{
				Sf(Environment.SpecialFolder.CommonPrograms),
				Sf(Environment.SpecialFolder.Programs)
			}.Where((string x) => x.Length > 0))
			{
				Folder(Path.Combine(item3, "Microsoft Office Tools"));
			}
			foreach (string item4 in new string[4]
			{
				Sf(Environment.SpecialFolder.DesktopDirectory),
				Sf(Environment.SpecialFolder.CommonDesktopDirectory),
				Sf(Environment.SpecialFolder.CommonPrograms),
				Sf(Environment.SpecialFolder.Programs)
			}.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				string[] files;
				try
				{
					files = Directory.GetFiles(item4, "*.lnk", System.IO.SearchOption.TopDirectoryOnly);
				}
				catch (Exception ex)
				{
					Diag.Silent("OfficeClean.Lnk", ex);
					continue;
				}
				string[] array = files;
				foreach (string text2 in array)
				{
					string text3 = ShortcutTarget(text2);
					bool flag = text3.Contains("\\Microsoft Office\\", StringComparison.OrdinalIgnoreCase);
					bool flag2 = OfficeShortcutNames.Contains(Path.GetFileNameWithoutExtension(text2), StringComparer.OrdinalIgnoreCase);
					bool flag3 = text3.Length == 0 || !File.Exists(text3);
					if (flag || (flag2 & flag3))
					{
						items.Add(new Leftover
						{
							Kind = LeftoverKind.Shortcut,
							Path = text2
						});
					}
				}
			}
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office", writable: false);
				if (registryKey2 != null)
				{
					items.Add(new Leftover
					{
						Kind = LeftoverKind.Registry,
						Path = "SOFTWARE\\Microsoft\\Office",
						Hive = RegistryHive.CurrentUser,
						View = RegistryView.Default
					});
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("OfficeClean.RegCU", ex2);
			}
			RegistryView[] array2 = new RegistryView[2]
			{
				RegistryView.Registry64,
				RegistryView.Registry32
			};
			foreach (RegistryView view in array2)
			{
				try
				{
					using RegistryKey registryKey3 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
					using RegistryKey registryKey4 = registryKey3.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun", writable: false);
					if (registryKey4 != null)
					{
						items.Add(new Leftover
						{
							Kind = LeftoverKind.Registry,
							Path = "SOFTWARE\\Microsoft\\Office\\ClickToRun",
							Hive = RegistryHive.LocalMachine,
							View = view
						});
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("OfficeClean.Reg", ex3);
				}
			}
			int num2 = 0;
			List<string> list = new List<string>();
			foreach (Leftover item5 in items.Where((Leftover i) => i.Kind == LeftoverKind.Folder))
			{
				try
				{
					FileSystem.DeleteDirectory(item5.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
					num2++;
				}
				catch (Exception ex4)
				{
					list.Add(item5.Path + ": " + ex4.Message);
					Diag.Log("OfficeClean", "Warn", item5.Path, ex4);
				}
			}
			var (num3, collection, _) = UninstallEngine.Clean(items.Where((Leftover i) => i.Kind != LeftoverKind.Folder), "MicrosoftOffice");
			list.AddRange(collection);
			return (Ok: num2 + num3, Failed: list);
			void Folder(string p)
			{
				if (p.Length > 0 && Directory.Exists(p))
				{
					items.Add(new Leftover
					{
						Kind = LeftoverKind.Folder,
						Path = Path.GetFullPath(p).TrimEnd('\\')
					});
				}
			}
			static string Sf(Environment.SpecialFolder f)
			{
				try
				{
					return Environment.GetFolderPath(f);
				}
				catch
				{
					return "";
				}
			}
		}

		private static string ShortcutTarget(string lnk)
		{
			try
			{
				Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
				if (typeFromProgID == null)
				{
					return "";
				}
				dynamic val = Activator.CreateInstance(typeFromProgID);
				try
				{
					return ((string)val.CreateShortcut(lnk).TargetPath) ?? "";
				}
				finally
				{
					Marshal.FinalReleaseComObject(val);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeClean.Target", ex);
				return "";
			}
		}

		public async Task<int> RunHiddenAsync(string fileName, IReadOnlyList<string> args)
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(fileName)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden
			};
			foreach (string arg in args)
			{
				processStartInfo.ArgumentList.Add(arg);
			}
			using Process p = Process.Start(processStartInfo) ?? throw new InvalidOperationException("process did not start");
			await p.WaitForExitAsync().ConfigureAwait(continueOnCapturedContext: false);
			return p.ExitCode;
		}

		public bool IsMicrosoftSigned(string path)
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

		public void OpenUrl(string url)
		{
			if (url != "https://aka.ms/SaRA-officeUninstallFromPC" && url != "https://support.microsoft.com/office/9dd49b83-264a-477a-8fcc-2fdf5dbf61d8")
			{
				throw new ArgumentException("url not allowed");
			}
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			})?.Dispose();
		}
	}

	private readonly IOfficeInventoryReader _inventory;

	private readonly IOdtProvider _odt;

	public OfficeUninstallService(IOfficeInventoryReader inventory, IOdtProvider odt)
	{
		_inventory = inventory;
		_odt = odt;
	}

	public IReadOnlyList<OfficeUninstallPlanItem> Plan(OfficeUninstallMode mode, IReadOnlyList<OfficeInstalledProduct> selected)
	{
		return OfficeUninstallLogic.Plan(mode, selected);
	}

	public Task<OfficeUninstallResult> RunAsync(OfficeUninstallRequest request, IProgress<OfficeUninstallProgress> progress, CancellationToken ct)
	{
		return new OfficeUninstallRunner(_inventory, _odt, new Host(), OfficeUninstallLogic.DefaultAllowedRoots(), Environment.SystemDirectory).RunAsync(request, progress, ct);
	}
}
