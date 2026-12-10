using System;
using System.IO;
using System.Windows;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services;

internal static class ProfileLaunch
{
	public const string ProfileArg = "--profile";

	public const string UnattendedArg = "--unattended";

	public static bool TryHandle(string[] args, out string profilePath, out bool unattended)
	{
		profilePath = null;
		unattended = false;
		if (args == null)
		{
			return false;
		}
		for (int i = 0; i < args.Length; i++)
		{
			string text = args[i] ?? "";
			if (string.Equals(text, "--unattended", StringComparison.OrdinalIgnoreCase))
			{
				unattended = true;
			}
			else if (string.Equals(text, "--profile", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && !(args[i + 1] ?? "").StartsWith("--", StringComparison.Ordinal))
			{
				profilePath = args[++i];
			}
			else if (text.StartsWith("--profile=", StringComparison.OrdinalIgnoreCase))
			{
				profilePath = text.Substring("--profile".Length + 1);
			}
		}
		profilePath = profilePath?.Trim().Trim('"');
		if (string.IsNullOrEmpty(profilePath))
		{
			profilePath = null;
			return false;
		}
		try
		{
			profilePath = Path.GetFullPath(profilePath);
		}
		catch (Exception)
		{
		}
		return true;
	}

	public static void Open(Window owner, string profilePath, bool unattended)
	{
		try
		{
			ProfileRunWindow.Show(owner, profilePath, unattended);
		}
		catch (Exception ex)
		{
			Diag.Log("Profile", "Error", "open-profile", ex);
		}
	}
}
