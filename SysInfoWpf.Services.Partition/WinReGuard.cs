using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Partition;

public static class WinReGuard
{
	public sealed class State
	{
		public bool Enabled;

		public string Location = "";
	}

	private static string StatePath => Path.Combine(AppPaths.Common, "winre_state.txt");

	public static State Parse(string info)
	{
		State state = new State();
		info = info ?? "";
		state.Enabled = Regex.IsMatch(info, "(Windows RE status|Trạng thái Windows RE)[ \\t]*:[ \\t]*(Enabled|Đã bật)", RegexOptions.IgnoreCase);
		Match match = Regex.Match(info, "(Windows RE location|Vị trí Windows RE)[ \\t]*:[ \\t]*(\\S+)", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			state.Location = match.Groups[2].Value.Trim();
		}
		return state;
	}

	public static State Read()
	{
		DiskPartitionManagerService.Run("reagentc.exe", "/info", out var output);
		return Parse(output);
	}

	public static State Capture()
	{
		DiskPartitionManagerService.Run("reagentc.exe", "/info", out var output);
		State state = Parse(output);
		Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
		File.WriteAllText(StatePath, (state.Enabled ? "1" : "0") + "\r\n" + state.Location + "\r\n" + DateTime.Now.ToString("s") + "\r\n" + output);
		return state;
	}

	public static void Restore(IEnumerable<PartitionOperation> ops, Action<string> log)
	{
		try
		{
			if (!File.Exists(StatePath))
			{
				return;
			}
			string[] array = File.ReadAllLines(StatePath);
			File.Delete(StatePath);
			if (array.Length != 0 && !(array[0].Trim() != "1"))
			{
				bool flag = (ops ?? Enumerable.Empty<PartitionOperation>()).Any((PartitionOperation o) => o.FileSystem == "RECOVERY" || o.Kind == OpKind.ExtendPastRecovery);
				State state = Read();
				if (state.Enabled && state.Location.Length > 0 && !flag)
				{
					log?.Invoke("✓ Windows RE vẫn bật (" + state.Location + ")");
					return;
				}
				DiskPartitionManagerService.Run("reagentc.exe", "/disable", out var output);
				DiskPartitionManagerService.Run("reagentc.exe", "/enable", out output);
				State state2 = Read();
				log?.Invoke(state2.Enabled ? ("✓ Đã cấu hình lại Windows RE (" + state2.Location + ")") : "⚠ Chưa bật lại được Windows RE - chạy 'reagentc /enable' bằng quyền Admin (dữ liệu không ảnh hưởng).");
			}
		}
		catch (Exception ex)
		{
			log?.Invoke("⚠ Kiểm tra Windows RE lỗi: " + ex.Message);
		}
	}
}
