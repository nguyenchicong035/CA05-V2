using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;
using SysInfoWpf.Services.Office;

namespace SysInfoWpf.Services;

public static class OfficeDesktopShortcuts
{
	public sealed class Result
	{
		public List<string> Created = new List<string>();

		public List<string> AlreadyThere = new List<string>();

		public string DesktopDir = "";
	}

	public static Result Create()
	{
		Result result = new Result();
		result.DesktopDir = Environment.GetFolderPath(ElevationService.IsElevated ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);
		List<OfficeShortcut> list = OfficeShortcutLogic.Pick(OfficeShortcutLogic.CandidateDirs(new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
		}), File.Exists, AppPath);
		string userDesk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
		List<OfficeShortcut> list2 = OfficeShortcutLogic.Missing(list, result.DesktopDir, (string p) => File.Exists(p) || File.Exists(Path.Combine(userDesk, Path.GetFileName(p))));
		foreach (OfficeShortcut item in list)
		{
			if (!list2.Contains(item))
			{
				result.AlreadyThere.Add(item.Name);
			}
		}
		foreach (OfficeShortcut item2 in list2)
		{
			string text = Path.Combine(result.DesktopDir, item2.LinkFileName);
			EvKeySetup.CreateShortcutReal(text, item2.ExePath);
			if (File.Exists(text))
			{
				result.Created.Add(item2.Name);
			}
			else
			{
				Diag.Log("Office", "Warn", "Không tạo được lối tắt Desktop: " + text);
			}
		}
		return result;
	}

	private static string AppPath(string exe)
	{
		RegistryView[] array = new RegistryView[2]
		{
			RegistryView.Registry64,
			RegistryView.Registry32
		};
		foreach (RegistryView view in array)
		{
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\" + exe);
				if (registryKey2?.GetValue(null) is string { Length: >0 } text)
				{
					return text;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Office.AppPath", ex);
			}
		}
		return null;
	}
}
