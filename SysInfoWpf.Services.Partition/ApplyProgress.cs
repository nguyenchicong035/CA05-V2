using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Partition;

public sealed class ApplyProgress
{
	public readonly OpRunState[] States;

	private static readonly Regex StepRx = new Regex("Bước (\\d+)/(\\d+)");

	private static readonly Regex PctRx = new Regex("^\\s+(\\d+) %$");

	private static readonly Regex IdxRx = new Regex("^(?:✔ Xong|✖ Lỗi|– Bỏ qua) bước (\\d+)");

	public int Current { get; private set; }

	public double Step { get; private set; }

	public bool Failed { get; private set; }

	public int UndoOk { get; private set; }

	public int UndoFail { get; private set; }

	public string Error { get; private set; } = "";

	public int Total => States.Length;

	public int DoneCount
	{
		get
		{
			int num = 0;
			OpRunState[] states = States;
			for (int i = 0; i < states.Length; i++)
			{
				if (states[i] == OpRunState.Done)
				{
					num++;
				}
			}
			return num;
		}
	}

	public double Overall
	{
		get
		{
			if (Total != 0)
			{
				return Math.Min(1.0, ((double)DoneCount + ((Current > 0 && States[Current - 1] == OpRunState.Running) ? Step : 0.0)) / (double)Total);
			}
			return 1.0;
		}
	}

	public ApplyProgress(int total)
	{
		States = new OpRunState[Math.Max(0, total)];
	}

	public static string StripPerf(string line)
	{
		if (line == null || line.Length < 3 || line[0] != '[')
		{
			return line;
		}
		int num = line.IndexOf("] [", StringComparison.Ordinal);
		if (num < 0)
		{
			num = line.IndexOf("][", StringComparison.Ordinal);
		}
		if (num < 0)
		{
			return line;
		}
		int num2 = line.IndexOf("] ", num + 2, StringComparison.Ordinal);
		if (num2 >= 0)
		{
			return line.Substring(num2 + 2);
		}
		return line;
	}

	public void Feed(string line)
	{
		line = StripPerf(line);
		if (string.IsNullOrEmpty(line))
		{
			return;
		}
		Match match = StepRx.Match(line);
		if (line.StartsWith("▶", StringComparison.Ordinal) && match.Success)
		{
			Current = int.Parse(match.Groups[1].Value);
			if (Current >= 1 && Current <= Total)
			{
				States[Current - 1] = OpRunState.Running;
			}
			Step = 0.0;
			return;
		}
		Match match2 = PctRx.Match(line);
		if (match2.Success)
		{
			Step = Math.Min(1.0, (double)int.Parse(match2.Groups[1].Value) / 100.0);
			return;
		}
		Match match3 = IdxRx.Match(line);
		if (match3.Success && (line.StartsWith("✔ Xong", StringComparison.Ordinal) || line.StartsWith("✖ Lỗi", StringComparison.Ordinal) || line.StartsWith("– Bỏ qua", StringComparison.Ordinal)))
		{
			int num = int.Parse(match3.Groups[1].Value);
			if (num >= 1 && num <= Total)
			{
				if (line[0] == '✔')
				{
					States[num - 1] = OpRunState.Done;
				}
				else if (line[0] == '–')
				{
					States[num - 1] = OpRunState.NotRun;
				}
				else
				{
					Failed = true;
					Current = num;
					int num2 = line.IndexOf(':');
					Error = ((num2 >= 0) ? line.Substring(num2 + 1).Trim() : line);
					States[num - 1] = OpRunState.Failed;
				}
				Step = 0.0;
			}
		}
		else if (line.StartsWith("✔ Xong", StringComparison.Ordinal))
		{
			if (Current >= 1 && Current <= Total)
			{
				States[Current - 1] = OpRunState.Done;
			}
			Step = 0.0;
		}
		else if (line.StartsWith("✖ Lỗi", StringComparison.Ordinal))
		{
			Failed = true;
			Error = line.Substring(Math.Min(line.Length, 7)).Trim();
			if (Current >= 1 && Current <= Total)
			{
				States[Current - 1] = OpRunState.Failed;
			}
			for (int i = Current; i < Total; i++)
			{
				States[i] = OpRunState.NotRun;
			}
		}
		else if (line.StartsWith("⛔", StringComparison.Ordinal))
		{
			Failed = true;
			Error = line.Substring(1).Trim();
			for (int j = 0; j < Total; j++)
			{
				States[j] = OpRunState.NotRun;
			}
		}
		else if (line.TrimStart().StartsWith("↺", StringComparison.Ordinal) && line.EndsWith("- xong", StringComparison.Ordinal))
		{
			UndoOk++;
		}
		else if (line.TrimStart().StartsWith("✖ Hoàn tác lỗi", StringComparison.Ordinal))
		{
			UndoFail++;
		}
	}

	public string Summary(bool success)
	{
		if (success && !Failed)
		{
			return "Hoàn tất " + Total + "/" + Total + " thao tác.";
		}
		int num = 0;
		OpRunState[] states = States;
		foreach (OpRunState opRunState in states)
		{
			if (opRunState == OpRunState.Waiting || opRunState == OpRunState.NotRun)
			{
				num++;
			}
		}
		string text = "Dừng ở bước " + Current + "/" + Total + ": " + Error + ". Đã xong " + DoneCount + " bước" + ((num > 0) ? ("; " + num + " bước chưa chạy.") : ".");
		if (UndoFail > 0)
		{
			text = text + " Hoàn tác: " + UndoFail + " lệnh LỖI - cần xử lý tay (dữ liệu không bị xóa; xem nhật ký).";
		}
		else if (UndoOk > 0)
		{
			text = text + " Đã chạy " + UndoOk + " lệnh hoàn tác không lỗi - kiểm tra bố cục sau khi đọc lại.";
		}
		return text;
	}
}
