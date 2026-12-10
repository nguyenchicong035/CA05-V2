using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class WingetManifestSource
{
	public const string Host = "raw.githubusercontent.com";

	private const string Base = "https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/";

	public const int MaxBytes = 1048576;

	public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20L);

	private static readonly Regex KeyRe = new Regex("^([A-Za-z][A-Za-z0-9]*):(?:\\s+(.*))?$", RegexOptions.CultureInvariant);

	private static readonly string[] Keys = new string[7] { "Architecture", "InstallerType", "NestedInstallerType", "InstallerUrl", "InstallerSha256", "Scope", "InstallerLocale" };

	private const string SwPrefix = "InstallerSwitches.";

	private static readonly string[] SwitchKeys = new string[3] { "Silent", "SilentWithProgress", "Custom" };

	private static readonly Regex SafeToken = new Regex("^(?:/|--?)?[A-Za-z0-9][A-Za-z0-9_.\\-]*!?(?:=[A-Za-z0-9_.\\-+,!]*)?$", RegexOptions.CultureInvariant);

	private static readonly Regex MsiProperty = new Regex("^[A-Za-z_][A-Za-z0-9_.]*=[A-Za-z0-9_.\\-+,!]*$", RegexOptions.CultureInvariant);

	private static readonly HashSet<string> MsiOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/qn", "/qb", "/qb!", "/qb-", "/qb-!", "/qn!", "/qr", "/quiet", "/passive", "/norestart" };

	private static readonly HashSet<string> MsiDenied = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TRANSFORMS", "PATCH", "MSIPATCHREMOVE", "ACTION", "ALLUSERS", "MSIINSTALLPERUSER", "REBOOT", "REINSTALL", "REINSTALLMODE" };

	private static readonly string[] ExeDeniedPrefixes = new string[10] { "/uninstall", "--uninstall", "/layout", "/repair", "/modify", "/D=", "/DIR=", "/LOADINF", "/SAVEINF", "/LOG" };

	public static string InstallerUrl(string id, string version)
	{
		if (!SoftwareCatalogParser.IsSafeWingetId(id) || !AppCatalog.IsPinnedVersion(version))
		{
			return null;
		}
		return "https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/" + char.ToLowerInvariant(id[0]) + "/" + id.Replace('.', '/') + "/" + version + "/" + id + ".installer.yaml";
	}

	public static List<WingetInstaller> Parse(string yaml)
	{
		Dictionary<string, string> root = new Dictionary<string, string>(StringComparer.Ordinal);
		List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
		Dictionary<string, string> dictionary = null;
		bool flag = false;
		int num = -1;
		Dictionary<string, string> dictionary2 = null;
		int num2 = -1;
		string[] array = (yaml ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].TrimEnd('\r');
			string text2 = text.TrimStart(' ');
			if (text2.Length == 0 || text2[0] == '#')
			{
				continue;
			}
			int num3 = text.Length - text2.Length;
			if (dictionary2 != null)
			{
				if (num3 > num2)
				{
					if (text2[0] != '-')
					{
						Match match = KeyRe.Match(text2);
						if (match != null && match.Success)
						{
							PutSwitch(dictionary2, match);
						}
					}
					continue;
				}
				dictionary2 = null;
			}
			if (num3 == 0 && text2[0] != '-')
			{
				dictionary = null;
				flag = false;
				Match match2 = KeyRe.Match(text2);
				if (match2 != null && match2.Success)
				{
					if (match2.Groups[1].Value == "Installers")
					{
						flag = true;
						num = -1;
					}
					else if (match2.Groups[1].Value == "InstallerSwitches")
					{
						dictionary2 = root;
						num2 = 0;
					}
					else
					{
						Put(root, match2);
					}
				}
			}
			else
			{
				if (!flag)
				{
					continue;
				}
				if (text2[0] == '-' && (num < 0 || num3 == num))
				{
					num = num3;
					dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
					list.Add(dictionary);
					text2 = text2.Substring(1).TrimStart(' ');
					Match match3 = KeyRe.Match(text2);
					if (match3 != null && match3.Success)
					{
						if (match3.Groups[1].Value == "InstallerSwitches")
						{
							dictionary2 = dictionary;
							num2 = num + 2;
						}
						else
						{
							Put(dictionary, match3);
						}
					}
				}
				else
				{
					if (dictionary == null || num3 != num + 2 || text2[0] == '-')
					{
						continue;
					}
					Match match4 = KeyRe.Match(text2);
					if (match4 != null && match4.Success)
					{
						if (match4.Groups[1].Value == "InstallerSwitches")
						{
							dictionary2 = dictionary;
							num2 = num3;
						}
						else
						{
							Put(dictionary, match4);
						}
					}
				}
			}
		}
		return list.Select((Dictionary<string, string> d) => new WingetInstaller
		{
			Architecture = Get(d, "Architecture").ToLowerInvariant(),
			InstallerType = Get(d, "InstallerType").ToLowerInvariant(),
			NestedInstallerType = Get(d, "NestedInstallerType").ToLowerInvariant(),
			Url = Get(d, "InstallerUrl"),
			Sha256 = Get(d, "InstallerSha256").ToLowerInvariant(),
			Scope = Get(d, "Scope").ToLowerInvariant(),
			Locale = Get(d, "InstallerLocale"),
			Silent = Get(d, "InstallerSwitches.Silent"),
			SilentWithProgress = Get(d, "InstallerSwitches.SilentWithProgress"),
			Custom = Get(d, "InstallerSwitches.Custom")
		}).ToList();
		string Get(Dictionary<string, string> d, string k)
		{
			if (!d.TryGetValue(k, out var value))
			{
				if (!root.TryGetValue(k, out var value2))
				{
					return "";
				}
				return value2;
			}
			return value;
		}
	}

	private static void Put(Dictionary<string, string> d, Match m)
	{
		string value = m.Groups[1].Value;
		if (Array.IndexOf(Keys, value) >= 0)
		{
			d[value] = Unquote(m.Groups[2].Value);
		}
	}

	private static void PutSwitch(Dictionary<string, string> d, Match m)
	{
		string value = m.Groups[1].Value;
		if (Array.IndexOf(SwitchKeys, value) >= 0)
		{
			d["InstallerSwitches." + value] = Unquote(m.Groups[2].Value);
		}
	}

	private static string Unquote(string raw)
	{
		string text = (raw ?? "").Trim();
		if (text.Length >= 2 && (text[0] == '\'' || text[0] == '"') && text[text.Length - 1] == text[0])
		{
			text = text.Substring(1, text.Length - 2);
		}
		else
		{
			int num = text.IndexOf(" #", StringComparison.Ordinal);
			if (num >= 0)
			{
				text = text.Substring(0, num).TrimEnd();
			}
		}
		return text;
	}

	public static List<string> SafeSwitchTokens(string raw, bool msi)
	{
		List<string> list = new List<string>();
		string text = (raw ?? "").Trim();
		if (text.Length == 0)
		{
			return list;
		}
		if (text.Length > 512)
		{
			return null;
		}
		string[] array = text.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string tok in array)
		{
			if (!SafeToken.IsMatch(tok))
			{
				return null;
			}
			if (msi)
			{
				if (tok[0] == '/' || tok[0] == '-')
				{
					if (!MsiOptions.Contains(tok))
					{
						return null;
					}
				}
				else if (!MsiProperty.IsMatch(tok) || MsiDenied.Contains(tok.Substring(0, tok.IndexOf('='))))
				{
					return null;
				}
			}
			else if (ExeDeniedPrefixes.Any((string p) => tok.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || string.Equals(tok, "/x", StringComparison.OrdinalIgnoreCase) || tok.StartsWith("/x=", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			list.Add(tok);
		}
		return list;
	}

	public static (InstallerType Type, InstallerKind Kind)? Map(string wingetType)
	{
		switch ((wingetType ?? "").ToLowerInvariant())
		{
		case "msi":
		case "wix":
			return (InstallerType.Msi, InstallerKind.Msi);
		case "inno":
			return (InstallerType.ExeInteractive, InstallerKind.Inno);
		case "nullsoft":
			return (InstallerType.ExeInteractive, InstallerKind.Nsis);
		case "burn":
			return (InstallerType.ExeInteractive, InstallerKind.Burn);
		default:
			return null;
		}
	}

	public static async Task<WingetManifest> FetchAsync(HttpClient http, string id, string version, CancellationToken ct)
	{
		WingetManifest r = await FetchOnceAsync(http, id, version, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (r.State != WingetManifestState.Unavailable || http == null || InstallerUrl(id, version) == null)
		{
			return r;
		}
		try
		{
			await Task.Delay(1500, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			return r;
		}
		return await FetchOnceAsync(http, id, version, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task<WingetManifest> FetchOnceAsync(HttpClient http, string id, string version, CancellationToken ct)
	{
		string text = InstallerUrl(id, version);
		if (text == null || http == null)
		{
			return WingetManifest.Of(WingetManifestState.Unavailable);
		}
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(Timeout);
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, text);
			if (!http.DefaultRequestHeaders.UserAgent.Any())
			{
				req.Headers.TryAddWithoutValidation("User-Agent", "CA05-Installer/1");
			}
			using HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			HttpStatusCode statusCode = resp.StatusCode;
			if ((statusCode == HttpStatusCode.NotFound || statusCode == HttpStatusCode.Gone) ? true : false)
			{
				return WingetManifest.Of(WingetManifestState.NotFound);
			}
			if (resp.StatusCode != HttpStatusCode.OK || resp.Content.Headers.ContentLength > 1048576)
			{
				return WingetManifest.Of(WingetManifestState.Unavailable);
			}
			using Stream s = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			MemoryStream ms = new MemoryStream();
			byte[] buf = new byte[16384];
			int count;
			while ((count = await s.ReadAsync(buf, cts.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0)
			{
				ms.Write(buf, 0, count);
				if (ms.Length > 1048576)
				{
					return WingetManifest.Of(WingetManifestState.Unavailable);
				}
			}
			List<WingetInstaller> list = Parse(Encoding.UTF8.GetString(ms.ToArray()));
			return (list.Count == 0) ? WingetManifest.Of(WingetManifestState.Unavailable) : new WingetManifest
			{
				State = WingetManifestState.Ok,
				Installers = list
			};
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return WingetManifest.Of(WingetManifestState.Unavailable);
		}
		catch (HttpRequestException)
		{
			return WingetManifest.Of(WingetManifestState.Unavailable);
		}
		catch (IOException)
		{
			return WingetManifest.Of(WingetManifestState.Unavailable);
		}
	}
}
