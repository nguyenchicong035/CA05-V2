using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SysInfoWpf.Services;

public static class DellCommandMonitorLogic
{
	public const string DownloadUrl = "https://dl.dell.com/FOLDER14907089M/1/Dell-Command-Monitor_5JH88_WIN64_10.13.2.56_A00.EXE";

	public const string FileName = "Dell-Command-Monitor_5JH88_WIN64_10.13.2.56_A00.EXE";

	public const string Sha256 = "1C55923ABF532905011894A454DEBC6BF000C16881C47F760965E42C239F7DDB";

	public const string SignerName = "Dell Technologies Inc.";

	public const string Version = "10.13.2.56";

	public const int ApproxSizeMb = 19;

	public const string ForceMissingVar = "CA05_FORCE_DCM_MISSING";

	public static bool IsDellManufacturer(string manufacturer)
	{
		string text = (manufacturer ?? "").Trim();
		if (text.IndexOf("Dell", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text.IndexOf("Alienware", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static bool ShouldOfferInstall(string manufacturer, bool dcmPresent, bool forcedMissing, bool hasFanFromOtherSource)
	{
		if (!IsDellManufacturer(manufacturer))
		{
			return false;
		}
		if (dcmPresent && !forcedMissing)
		{
			return false;
		}
		return !hasFanFromOtherSource;
	}

	public static bool IsForcedMissing(string envValue)
	{
		string text = (envValue ?? "").Trim();
		if (!(text == "1") && !text.Equals("true", StringComparison.OrdinalIgnoreCase))
		{
			return text.Equals("yes", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string FileSha256(string path)
	{
		try
		{
			using FileStream inputStream = File.OpenRead(path);
			using SHA256 sHA = SHA256.Create();
			return Convert.ToHexString(sHA.ComputeHash(inputStream));
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static bool Sha256Matches(string path, string expectedHex)
	{
		string text = (expectedHex ?? "").Replace(" ", "").Trim();
		if (text.Length != 64)
		{
			return false;
		}
		string text2 = FileSha256(path);
		if (text2.Length == 64)
		{
			return string.Equals(text2, text, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsSignedBy(string certSubject, string signer)
	{
		if (string.IsNullOrWhiteSpace(certSubject) || string.IsNullOrWhiteSpace(signer))
		{
			return false;
		}
		foreach (string item in SplitDn(certSubject))
		{
			int num = item.IndexOf('=');
			if (num > 0)
			{
				string text = item.Substring(0, num).Trim();
				string text2 = item.Substring(num + 1).Trim().Trim('"');
				if ((text.Equals("CN", StringComparison.OrdinalIgnoreCase) || text.Equals("O", StringComparison.OrdinalIgnoreCase)) && text2.Equals(signer, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static List<string> SplitDn(string dn)
	{
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		foreach (char c in dn)
		{
			if (c == '"')
			{
				flag = !flag;
			}
			if (c == ',' && !flag)
			{
				list.Add(stringBuilder.ToString());
				stringBuilder.Clear();
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return list;
	}

	public static bool IsInstallerSuccess(int exitCode)
	{
		if (exitCode != 0 && exitCode != 2)
		{
			return exitCode == 3010;
		}
		return true;
	}
}
