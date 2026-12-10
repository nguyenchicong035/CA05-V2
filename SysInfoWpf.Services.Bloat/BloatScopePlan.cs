using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Bloat;

public static class BloatScopePlan
{
	private static readonly ConcurrentDictionary<string, AppxScopeInfo> ByFullName = new ConcurrentDictionary<string, AppxScopeInfo>(StringComparer.OrdinalIgnoreCase);

	public const string ScanScript = "$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $prov=@(); try { $prov=@(Get-AppxProvisionedPackage -Online -ErrorAction Stop) } catch { }; $known = $prov.Count -gt 0; $adm = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator); $all=@{}; $allN=@{}; $allKnown=$false; if ($adm) { try { foreach ($q in @(Get-AppxPackage -AllUsers -ErrorAction Stop)) { $c=@($q.PackageUserInformation | Where-Object { \"$($_.InstallState)\" -eq 'Installed' }).Count; $all[$q.PackageFullName]=$c; $allN[$q.Name]=[int]$allN[$q.Name]+$c }; $allKnown=$true } catch { } }; $cur=@(Get-AppxPackage); $mine=@{}; foreach ($q in $cur) { $mine[$q.Name]=1 }; $rows=@($cur | Where-Object { $_.NonRemovable -eq $false -and $_.IsFramework -eq $false -and \"$($_.SignatureKind)\" -ne 'System' } | ForEach-Object { $n=$_.Name; $f=$_.PackageFullName; $pn=@($prov | Where-Object { $_.DisplayName -eq $n } | ForEach-Object { $_.PackageName }); [pscustomobject]@{ Name=$n; PackageFullName=$f; PackageFamilyName=$_.PackageFamilyName; Version=\"$($_.Version)\"; Publisher=$_.Publisher; InstallLocation=$_.InstallLocation; Provisioned=($pn.Count -gt 0); ProvisionKnown=$known; ProvNames=($pn -join '|'); ProvisionedOnly=$false; AllUsersCount=$(if ($allKnown -and $all.ContainsKey($f)) { [int]$all[$f] } else { -1 }) } }); $rows += @($prov | Where-Object { $_.DisplayName -and -not $mine.ContainsKey($_.DisplayName) } | ForEach-Object { $loc=''; try { $loc=Split-Path -Parent ([Environment]::ExpandEnvironmentVariables(\"$($_.InstallLocation)\")) } catch { }; [pscustomobject]@{ Name=$_.DisplayName; PackageFullName=$_.PackageName; PackageFamilyName=''; Version=\"$($_.Version)\"; Publisher=''; InstallLocation=$loc; Provisioned=$true; ProvisionKnown=$true; ProvNames=$_.PackageName; ProvisionedOnly=$true; AllUsersCount=$(if ($allKnown) { [int]$allN[$_.DisplayName] } else { -1 }) } }); $rows | ConvertTo-Json -Compress";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Clear()
	{
		ByFullName.Clear();
	}

	public static void Put(AppxScopeInfo info)
	{
		if (!string.IsNullOrWhiteSpace(info?.FullName))
		{
			ByFullName[info.FullName] = info;
		}
	}

	public static AppxScopeInfo Get(string fullName)
	{
		if (string.IsNullOrWhiteSpace(fullName) || !ByFullName.TryGetValue(fullName, out var value))
		{
			return null;
		}
		return value;
	}

	public static IReadOnlyList<string> SplitNames(string joined)
	{
		return (from s in (joined ?? "").Split('|')
			select s.Trim() into s
			where s.Length > 0
			select s).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static string RowText(AppxScopeInfo i)
	{
		if (i == null)
		{
			return "";
		}
		if (i.ProvisionedOnly)
		{
			if (i.AllUsersInstalled >= 0)
			{
				return L($"Phạm vi: chỉ cấp sẵn cho tài khoản mới, chưa cài cho tài khoản này · đang cài ở {i.AllUsersInstalled} tài khoản khác", $"Scope: provisioned for new accounts only, not installed for this account · installed for {i.AllUsersInstalled} other accounts");
			}
			return L("Phạm vi: chỉ cấp sẵn cho tài khoản mới, chưa cài cho tài khoản này · số tài khoản: cần Admin để đọc", "Scope: provisioned for new accounts only, not installed for this account · accounts: needs Admin to read");
		}
		string text = ((i.AllUsersInstalled < 0) ? L("số tài khoản: cần Admin để đọc", "accounts: needs Admin to read") : L($"đang cài ở {i.AllUsersInstalled} tài khoản", $"installed for {i.AllUsersInstalled} accounts"));
		string text2;
		if (i.ProvisionKnown)
		{
			text2 = (i.Provisioned ? L("cấp sẵn cho tài khoản mới: có", "provisioned for new accounts: yes") : L("cấp sẵn cho tài khoản mới: không", "provisioned for new accounts: no"));
		}
		else
		{
			text2 = L("cấp sẵn: không đọc được", "provisioned: unreadable");
		}
		return L("Phạm vi: tài khoản này · " + text + " · " + text2, "Scope: this account · " + text + " · " + text2);
	}

	public static List<string> PreviewLines(AppxScopeInfo i, AppRestoreLogic.AppxScope scope)
	{
		List<string> list = new List<string>();
		if (i == null)
		{
			return list;
		}
		if (i.ProvisionedOnly)
		{
			if (scope == AppRestoreLogic.AppxScope.CurrentUser)
			{
				list.Add(L("Bỏ qua: " + i.FullName + " chỉ là gói cấp sẵn, chưa cài cho tài khoản này — bật \"mọi tài khoản + cấp sẵn\" để gỡ", "Skipped: " + i.FullName + " is only provisioned, not installed for this account — turn on \"all accounts + provisioned\" to remove it"));
				return list;
			}
			list.Add(L("Bỏ gói cấp sẵn: " + i.FullName + " (tài khoản mới sẽ không còn ứng dụng này)", "Remove provisioned package: " + i.FullName + " (new accounts will no longer get this app)"));
			if (i.AllUsersInstalled > 0)
			{
				list.Add(L($"Gỡ cho {i.AllUsersInstalled} tài khoản khác đang cài", $"Remove for {i.AllUsersInstalled} other accounts that have it"));
			}
			return list;
		}
		if (scope == AppRestoreLogic.AppxScope.CurrentUser)
		{
			list.Add(L("Gỡ cho tài khoản này: " + i.FullName, "Remove for this account: " + i.FullName));
			if (i.AllUsersInstalled > 1)
			{
				list.Add(L($"Giữ nguyên: {i.AllUsersInstalled - 1} tài khoản khác", $"Kept: {i.AllUsersInstalled - 1} other accounts"));
			}
			if (i.Provisioned)
			{
				list.Add(L("Giữ nguyên gói cấp sẵn: " + string.Join(", ", i.ProvisionedNames), "Kept provisioned package: " + string.Join(", ", i.ProvisionedNames)));
			}
			return list;
		}
		list.Add((i.AllUsersInstalled < 0) ? L("Gỡ cho mọi tài khoản: " + i.FullName + " (chưa đọc được số tài khoản)", "Remove for all accounts: " + i.FullName + " (account count unknown)") : L($"Gỡ cho mọi tài khoản: {i.FullName} ({i.AllUsersInstalled} tài khoản)", $"Remove for all accounts: {i.FullName} ({i.AllUsersInstalled} accounts)"));
		List<string> list2 = list;
		string item;
		if (i.ProvisionKnown)
		{
			item = (i.Provisioned ? L("Bỏ gói cấp sẵn: " + string.Join(", ", i.ProvisionedNames), "Remove provisioned package: " + string.Join(", ", i.ProvisionedNames)) : L("Không có gói cấp sẵn để bỏ", "No provisioned package to remove"));
		}
		else
		{
			item = L("Gói cấp sẵn: không đọc được danh sách — sẽ thử bỏ theo tên gói", "Provisioned package: list unreadable — will try to remove by package name");
		}
		list2.Add(item);
		return list;
	}

	public static string PreviewBlock(IEnumerable<AppxScopeInfo> infos, AppRestoreLogic.AppxScope scope, int max = 6)
	{
		List<AppxScopeInfo> list = infos.Where((AppxScopeInfo x) => x != null).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		List<string> list2 = new List<string>();
		foreach (AppxScopeInfo item in list.Take(max))
		{
			list2.Add("• " + item.Name);
			list2.AddRange(from x in PreviewLines(item, scope)
				select "   " + x);
		}
		if (list.Count > max)
		{
			list2.Add(L($"… và {list.Count - max} gói khác", $"… and {list.Count - max} more packages"));
		}
		return string.Join("\n", list2);
	}

	public static bool MatchSource(bool isAppx, AppxScopeInfo i, BloatSource s)
	{
		return s switch
		{
			BloatSource.All => true, 
			BloatSource.Win32 => !isAppx, 
			BloatSource.Provisioned => isAppx && i != null && i.Provisioned, 
			BloatSource.CurrentUserOnly => isAppx && (i == null || !i.Provisioned), 
			BloatSource.OtherAccounts => isAppx && i != null && i.AllUsersInstalled > 1, 
			_ => true, 
		};
	}

	public static string SourceName(BloatSource s)
	{
		return s switch
		{
			BloatSource.Provisioned => L("Gói Store cấp sẵn (Windows / hãng máy)", "Store packages provisioned (Windows / OEM)"), 
			BloatSource.CurrentUserOnly => L("Gói Store chỉ của tài khoản này", "Store packages for this account only"), 
			BloatSource.OtherAccounts => L("Gói Store có ở tài khoản khác", "Store packages also on other accounts"), 
			BloatSource.Win32 => L("Ứng dụng Win32 / MSI", "Win32 / MSI apps"), 
			_ => L("Mọi nguồn cài", "All install sources"), 
		};
	}

	public static string Summary(IEnumerable<(string Name, BloatRunResult Result)> items)
	{
		List<(string Name, BloatRunResult Result)> list = items.ToList();
		int num = Enumerable.Count(list, ((string Name, BloatRunResult Result) x) => x.Result == BloatRunResult.Applied);
		int num2 = Enumerable.Count(list, ((string Name, BloatRunResult Result) x) => x.Result == BloatRunResult.Skipped);
		int num3 = Enumerable.Count(list, ((string Name, BloatRunResult Result) x) => x.Result == BloatRunResult.Failed);
		List<string> list2 = new List<string> { L($"Kết quả lượt gỡ: {num} đã gỡ · {num2} bỏ qua · {num3} lỗi / chưa xác minh", $"Uninstall result: {num} removed · {num2} skipped · {num3} failed / unverified") };
		if (num > 0)
		{
			list2.Add(L("Đã gỡ: " + Names(BloatRunResult.Applied), "Removed: " + Names(BloatRunResult.Applied)));
		}
		if (num2 > 0)
		{
			list2.Add(L("Bỏ qua: " + Names(BloatRunResult.Skipped), "Skipped: " + Names(BloatRunResult.Skipped)));
		}
		if (num3 > 0)
		{
			list2.Add(L("Lỗi / chưa xác minh: " + Names(BloatRunResult.Failed), "Failed / unverified: " + Names(BloatRunResult.Failed)));
		}
		return string.Join("\n", list2);
		string Names(BloatRunResult r)
		{
			List<string> list3 = (from x in list
				where x.Result == r
				select x.Name).ToList();
			if (list3.Count != 0)
			{
				return string.Join(", ", list3.Take(8)) + ((list3.Count > 8) ? "…" : "");
			}
			return "";
		}
	}
}
