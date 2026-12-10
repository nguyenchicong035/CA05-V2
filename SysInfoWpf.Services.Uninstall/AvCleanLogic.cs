using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.Uninstall;

internal static class AvCleanLogic
{
	private static readonly Regex NotAvProduct = new Regex("browser|\\bvpn\\b|secureline|cleanup|clean\\s*up|tune\\s*up|utilities|driver\\s*updater|password|passwords|breach|battery|booster|uninstaller|advanced\\s*systemcare|smart\\s*defrag|anti\\s*track|privacy|photo|launcher", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<string> SelfProtectVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "avast", "avg", "malwarebytes", "sophos", "iobit malware fighter" };

	public static bool IsDefender(string name, string path = "")
	{
		return Regex.IsMatch(name + " " + path, "windows defender|microsoft defender|windows security|\\\\Windows Defender\\\\|MsMpEng", RegexOptions.IgnoreCase);
	}

	public static AvTool ToolFor(string displayName, IEnumerable<AvTool> tools)
	{
		string text = (displayName ?? "").Trim();
		if (text.Length == 0 || IsDefender(text))
		{
			return null;
		}
		AvTool result = null;
		int num = 0;
		foreach (AvTool item in tools ?? Enumerable.Empty<AvTool>())
		{
			foreach (string item2 in item.Match)
			{
				if (text.StartsWith(item2, StringComparison.OrdinalIgnoreCase) && item2.Length > num && (text.Length == item2.Length || !char.IsLetterOrDigit(text[item2.Length])))
				{
					result = item;
					num = item2.Length;
				}
			}
		}
		return result;
	}

	public static bool IsAv(string displayName, string publisher, IEnumerable<string> wscProducts, IEnumerable<AvTool> tools)
	{
		if (string.IsNullOrWhiteSpace(displayName) || IsDefender(displayName))
		{
			return false;
		}
		if (ToolFor(displayName, tools) != null)
		{
			return true;
		}
		if (IsKnownAv(displayName, publisher))
		{
			return true;
		}
		string text = DeepMatch.Norm(DeepMatch.Clean(displayName));
		if (text.Length < 3)
		{
			return false;
		}
		foreach (string item in wscProducts ?? Enumerable.Empty<string>())
		{
			if (IsDefender(item))
			{
				continue;
			}
			string text2 = DeepMatch.Norm(DeepMatch.Clean(item));
			if (text2.Length >= 3)
			{
				if (text2 == text)
				{
					return true;
				}
				if (text.StartsWith(text2, StringComparison.Ordinal) && DeepMatch.Tokens(item).Count >= 2)
				{
					return true;
				}
				if (text2.StartsWith(text, StringComparison.Ordinal) && DeepMatch.Tokens(displayName).Count >= 2)
				{
					return true;
				}
			}
		}
		return false;
	}

	public static bool IsKnownAv(string displayName, string publisher)
	{
		if (string.IsNullOrWhiteSpace(displayName) || IsDefender(displayName) || NotAvProduct.IsMatch(displayName))
		{
			return false;
		}
		AntivirusLogic.AvInfo avInfo = AntivirusLogic.Classify("", "", displayName, publisher);
		if (avInfo.IsAv)
		{
			return avInfo.Realtime;
		}
		return false;
	}

	public static bool HasSelfProtect(string displayName, string publisher, AvTool tool)
	{
		if (tool == null || !tool.SelfProtect)
		{
			return SelfProtectVendors.Contains(AntivirusLogic.Classify("", "", displayName, publisher).Vendor ?? "");
		}
		return true;
	}

	public static (string Exe, string Args, bool Silent)? NormalCommand(string msiGuid, string uninstall, string keyName, string systemDir)
	{
		if (UninstallLogic.IsMsi(msiGuid, uninstall))
		{
			return (Path.Combine(systemDir ?? "", "msiexec.exe"), "/x " + msiGuid + " /qn /norestart", true);
		}
		string text = (uninstall ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		string text2 = UninstallLogic.ExePart(text);
		if (text2.Length == 0)
		{
			return null;
		}
		string item;
		if (text.StartsWith("\""))
		{
			item = text.Substring(Math.Min(text.Length, text2.Length + 2)).Trim();
		}
		else
		{
			item = ((text.Length > text2.Length) ? text.Substring(text2.Length).Trim() : "");
		}
		if (UninstallLogic.IsInnoFile(text2) || UninstallLogic.IsInnoKey(keyName))
		{
			return (text2, "/VERYSILENT /NORESTART", true);
		}
		return (text2, item, false);
	}

	public static bool SignerMatches(string expected, string actual)
	{
		HashSet<string> hashSet = Rdns(expected);
		HashSet<string> hashSet2 = Rdns(actual);
		if (hashSet.Count > 0)
		{
			return hashSet.SetEquals(hashSet2);
		}
		return false;
	}

	private static HashSet<string> Rdns(string dn)
	{
		HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(dn))
		{
			return set;
		}
		StringBuilder cur = new StringBuilder();
		bool flag = false;
		foreach (char c in dn)
		{
			switch (c)
			{
			case '"':
				flag = !flag;
				cur.Append(c);
				continue;
			case '+':
			case ',':
				if (!flag)
				{
					Flush();
					continue;
				}
				break;
			}
			cur.Append(c);
		}
		Flush();
		return set;
		void Flush()
		{
			string text = cur.ToString().Trim();
			cur.Clear();
			int num = text.IndexOf('=');
			if (num > 0)
			{
				string text2 = text.Substring(0, num).Trim().ToUpperInvariant();
				string input = text.Substring(num + 1).Trim().Trim('"')
					.Replace("\"\"", "\"");
				if (text2 == "ST")
				{
					text2 = "S";
				}
				set.Add(text2 + "=" + Regex.Replace(input, "\\s+", " "));
			}
		}
	}

	public static ToolVerdict Verify(AvTool t, long size, string sha256, bool signatureTrusted, string subject)
	{
		if (t.Size > 0 && size != t.Size)
		{
			return ToolVerdict.SizeMismatch;
		}
		if (!string.Equals((sha256 ?? "").Trim(), t.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			return ToolVerdict.ShaMismatch;
		}
		if (!signatureTrusted)
		{
			return ToolVerdict.Unsigned;
		}
		if (!SignerMatches(t.Signer, subject))
		{
			return ToolVerdict.SignerMismatch;
		}
		return ToolVerdict.Ok;
	}

	public static bool HasResidue(bool wscStill, int services, int drivers, bool folder, bool uninstallKey)
	{
		return (wscStill || services > 0 || drivers > 0) | folder | uninstallKey;
	}

	public static AvNext AfterNormal(bool residue, bool needsReboot, bool rebootedSince, bool toolOk)
	{
		if (!rebootedSince && (needsReboot | residue))
		{
			return AvNext.AskReboot;
		}
		if (!residue)
		{
			return AvNext.Done;
		}
		if (!toolOk)
		{
			return AvNext.ResidueNoTool;
		}
		return AvNext.RunTool;
	}

	public static AvToolMode EffectiveMode(AvTool t)
	{
		if (t != null)
		{
			if (t.Mode != AvToolMode.SafeMode || t.Publisher.IndexOf("ESET", StringComparison.OrdinalIgnoreCase) >= 0 || t.Slug.StartsWith("eset", StringComparison.Ordinal))
			{
				return t.Mode;
			}
			return AvToolMode.Gui;
		}
		return AvToolMode.Gui;
	}

	public static bool RebootedSince(DateTime savedBootUtc, DateTime currentBootUtc)
	{
		return currentBootUtc - savedBootUtc > TimeSpan.FromMinutes(2L);
	}
}
