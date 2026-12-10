using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services;

public static class FirewallBlockerLogic
{
	public sealed class RuleInfo
	{
		public string Name;

		public string ApplicationName;

		public int Direction;

		public int Action;

		public bool Enabled;

		public string Grouping;

		public string Description;
	}

	public sealed class WhitelistPlan
	{
		public Dictionary<int, int> BackupToSave = new Dictionary<int, int>();

		public Dictionary<int, int> Target = new Dictionary<int, int>();

		public bool ClearBackup;
	}

	public const string Grouping = "CA05 App Blocker";

	public const string BlockPrefix = "CA05 Block - ";

	public const string AllowPrefix = "CA05 Allow - ";

	public const string RuleDescription = "Tạo bởi CA05 Tools (Chặn ứng dụng qua Firewall).";

	public const int DirIn = 1;

	public const int DirOut = 2;

	public const int ActBlock = 0;

	public const int ActAllow = 1;

	public const int ProfileDomain = 1;

	public const int ProfilePrivate = 2;

	public const int ProfilePublic = 4;

	public const int ProfilesAll = int.MaxValue;

	public const int ProtocolAny = 256;

	public static readonly int[] ProfileTypes = new int[3] { 1, 2, 4 };

	public static string ProfileKey(int profile)
	{
		return profile switch
		{
			1 => "Domain", 
			2 => "Private", 
			4 => "Public", 
			_ => "Profile" + profile, 
		};
	}

	public static string ActionLabel(int action)
	{
		if (action != 1)
		{
			return "Chặn";
		}
		return "Cho phép";
	}

	public static string EnabledLabel(bool enabled)
	{
		if (!enabled)
		{
			return "Không";
		}
		return "Có";
	}

	public static string NormalizePath(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return "";
		}
		string text = path.Trim().Trim('"').Trim();
		if (text.Length == 0)
		{
			return "";
		}
		try
		{
			text = Environment.ExpandEnvironmentVariables(text);
		}
		catch
		{
		}
		try
		{
			if (Path.IsPathRooted(text))
			{
				text = Path.GetFullPath(text);
			}
		}
		catch
		{
		}
		return text;
	}

	public static bool PathsEqual(string a, string b)
	{
		return string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsStoreAppPath(string path)
	{
		return NormalizePath(path).IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	public static bool IsExePath(string path)
	{
		string text = NormalizePath(path);
		if (text.Length > 4)
		{
			return text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string ExeName(string path)
	{
		string text = NormalizePath(path);
		if (text.Length == 0)
		{
			return "";
		}
		try
		{
			string fileName = Path.GetFileName(text);
			return string.IsNullOrEmpty(fileName) ? text : fileName;
		}
		catch
		{
			return text;
		}
	}

	public static string RuleName(string exePath, int action)
	{
		return ((action == 1) ? "CA05 Allow - " : "CA05 Block - ") + ExeName(exePath);
	}

	public static string RenameForAction(string currentName, int newAction)
	{
		string text = currentName ?? "";
		string text2 = null;
		if (text.StartsWith("CA05 Block - ", StringComparison.OrdinalIgnoreCase))
		{
			text2 = text.Substring("CA05 Block - ".Length);
		}
		else if (text.StartsWith("CA05 Allow - ", StringComparison.OrdinalIgnoreCase))
		{
			text2 = text.Substring("CA05 Allow - ".Length);
		}
		if (text2 == null)
		{
			return text;
		}
		return ((newAction == 1) ? "CA05 Allow - " : "CA05 Block - ") + text2;
	}

	public static bool IsQa98Rule(string grouping)
	{
		return string.Equals((grouping ?? "").Trim(), "CA05 App Blocker", StringComparison.OrdinalIgnoreCase);
	}

	public static string RuleKey(RuleInfo r)
	{
		if (r != null)
		{
			return r.Direction + "|" + NormalizePath(r.ApplicationName).ToLowerInvariant() + "|" + (r.Name ?? "").ToLowerInvariant();
		}
		return "";
	}

	public static bool MatchesQuery(RuleInfo r, string query)
	{
		if (r == null)
		{
			return false;
		}
		string text = (query ?? "").Trim();
		if (text.Length == 0)
		{
			return true;
		}
		if ((r.Name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
		{
			return (r.ApplicationName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static List<RuleInfo> FilterOwn(IEnumerable<RuleInfo> all, int direction, string query)
	{
		if (all == null)
		{
			return new List<RuleInfo>();
		}
		return all.Where((RuleInfo r) => r != null && IsQa98Rule(r.Grouping) && r.Direction == direction && MatchesQuery(r, query)).OrderBy((RuleInfo r) => r.Name ?? "", StringComparer.OrdinalIgnoreCase).ThenBy((RuleInfo r) => r.ApplicationName ?? "", StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static RuleInfo FindExisting(IEnumerable<RuleInfo> all, string exePath, int direction)
	{
		return all?.FirstOrDefault((RuleInfo r) => r != null && IsQa98Rule(r.Grouping) && r.Direction == direction && PathsEqual(r.ApplicationName, exePath));
	}

	public static List<string> DistinctExePaths(IEnumerable<string> paths)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		if (paths == null)
		{
			return list;
		}
		foreach (string path in paths)
		{
			if (IsExePath(path))
			{
				string item = NormalizePath(path);
				if (hashSet.Add(item))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	public static bool ShouldSaveBackup(bool backupExists)
	{
		return !backupExists;
	}

	public static WhitelistPlan PlanEnableWhitelist(IDictionary<int, int> currentOutbound, bool backupExists)
	{
		WhitelistPlan whitelistPlan = new WhitelistPlan();
		int[] profileTypes = ProfileTypes;
		foreach (int key in profileTypes)
		{
			if (ShouldSaveBackup(backupExists))
			{
				int value = 1;
				if (currentOutbound != null && currentOutbound.TryGetValue(key, out var value2) && (value2 == 0 || value2 == 1))
				{
					value = value2;
				}
				whitelistPlan.BackupToSave[key] = value;
			}
			whitelistPlan.Target[key] = 0;
		}
		return whitelistPlan;
	}

	public static int? RestoreOutboundAction(int? backedUp)
	{
		if (!backedUp.HasValue || (backedUp.Value != 0 && backedUp.Value != 1))
		{
			return null;
		}
		return backedUp.Value;
	}

	public static WhitelistPlan PlanDisableWhitelist(IDictionary<int, int?> backup)
	{
		WhitelistPlan whitelistPlan = new WhitelistPlan();
		int[] profileTypes = ProfileTypes;
		foreach (int key in profileTypes)
		{
			int? backedUp = null;
			if (backup != null && backup.TryGetValue(key, out var value))
			{
				backedUp = value;
			}
			int? num = RestoreOutboundAction(backedUp);
			if (num.HasValue)
			{
				whitelistPlan.Target[key] = num.Value;
			}
		}
		whitelistPlan.ClearBackup = whitelistPlan.Target.Count == ProfileTypes.Length;
		return whitelistPlan;
	}

	public static bool IsWhitelistActive(IDictionary<int, int> currentOutbound)
	{
		if (currentOutbound == null)
		{
			return false;
		}
		int[] profileTypes = ProfileTypes;
		foreach (int key in profileTypes)
		{
			if (!currentOutbound.TryGetValue(key, out var value) || value != 0)
			{
				return false;
			}
		}
		return true;
	}

	public static string PickOpenLocation(IEnumerable<string> checkedLocations, IEnumerable<string> selectedLocations)
	{
		List<string> list = (checkedLocations ?? Enumerable.Empty<string>()).ToList();
		if (list.Count == 0)
		{
			list = (selectedLocations ?? Enumerable.Empty<string>()).ToList();
		}
		return list.FirstOrDefault((string p) => !string.IsNullOrWhiteSpace(p));
	}
}
