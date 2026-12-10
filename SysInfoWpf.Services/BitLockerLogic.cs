using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class BitLockerLogic
{
	public enum DriveState
	{
		Off,
		Encrypted,
		Encrypting,
		Decrypting,
		EncryptPaused,
		DecryptPaused,
		Locked,
		Unknown
	}

	public enum StepKind
	{
		NeedUnlock,
		ResumeDecrypt,
		ClearAutoUnlock,
		Decrypt,
		AlreadyDecrypting
	}

	public sealed class Step
	{
		public StepKind Kind;

		public string Drive;

		public override string ToString()
		{
			return Kind.ToString() + " " + Drive;
		}
	}

	private static readonly Regex KeyRx = new Regex("^\\d{6}(-\\d{6}){7}$", RegexOptions.Compiled);

	public static DriveState StateOf(BlVolume v)
	{
		if (v == null)
		{
			return DriveState.Unknown;
		}
		if (v.Lock == 1)
		{
			return DriveState.Locked;
		}
		switch (v.Conversion)
		{
		case 0:
			if (v.Protection != 1)
			{
				if (v.Protection != 0 || v.Lock != 0)
				{
					return DriveState.Unknown;
				}
				return DriveState.Off;
			}
			return DriveState.Encrypted;
		case 1:
			return DriveState.Encrypted;
		case 2:
			return DriveState.Encrypting;
		case 3:
			return DriveState.Decrypting;
		case 4:
			return DriveState.EncryptPaused;
		case 5:
			return DriveState.DecryptPaused;
		default:
			return DriveState.Unknown;
		}
	}

	public static bool IsFullyOff(BlVolume v)
	{
		return StateOf(v) == DriveState.Off;
	}

	public static List<Step> PlanTurnOffAll(IEnumerable<BlVolume> volumes)
	{
		List<BlVolume> source = (volumes ?? Enumerable.Empty<BlVolume>()).Where((BlVolume v) => v != null && !string.IsNullOrEmpty(v.Drive)).ToList();
		List<Step> steps = new List<Step>();
		foreach (BlVolume item in source.Where((BlVolume v) => StateOf(v) == DriveState.Locked && !BitLockerProtectors.HasUserSet(v.Protectors)))
		{
			steps.Add(new Step
			{
				Kind = StepKind.NeedUnlock,
				Drive = item.Drive
			});
		}
		foreach (BlVolume item2 in source.OrderBy((BlVolume v) => (v.VolumeType == 0) ? 1 : 0).ThenBy((BlVolume v) => v.Drive, StringComparer.OrdinalIgnoreCase))
		{
			if (!BitLockerProtectors.HasUserSet(item2.Protectors))
			{
				DriveState driveState = StateOf(item2);
				if (item2.VolumeType == 0)
				{
					steps.Add(new Step
					{
						Kind = StepKind.ClearAutoUnlock,
						Drive = item2.Drive
					});
				}
				switch (driveState)
				{
				case DriveState.Decrypting:
					steps.Add(new Step
					{
						Kind = StepKind.AlreadyDecrypting,
						Drive = item2.Drive
					});
					break;
				case DriveState.DecryptPaused:
					steps.Add(new Step
					{
						Kind = StepKind.ResumeDecrypt,
						Drive = item2.Drive
					});
					break;
				case DriveState.Encrypted:
				case DriveState.Encrypting:
				case DriveState.EncryptPaused:
				case DriveState.Locked:
					steps.Add(new Step
					{
						Kind = StepKind.Decrypt,
						Drive = item2.Drive
					});
					break;
				}
			}
		}
		steps.RemoveAll((Step s) => s.Kind == StepKind.ClearAutoUnlock && !steps.Any((Step d) => d.Drive == s.Drive && d.Kind == StepKind.Decrypt));
		return steps;
	}

	public static List<BlVolume> UserProtected(IEnumerable<BlVolume> volumes)
	{
		return (volumes ?? Enumerable.Empty<BlVolume>()).Where((BlVolume v) => v != null && !string.IsNullOrEmpty(v.Drive) && !IsFullyOff(v) && BitLockerProtectors.HasUserSet(v.Protectors)).ToList();
	}

	public static int OffProgressPercent(IEnumerable<BlVolume> volumes)
	{
		List<BlVolume> list = (volumes ?? Enumerable.Empty<BlVolume>()).Where((BlVolume v) => v != null).ToList();
		if (list.Count == 0)
		{
			return 100;
		}
		return (int)Math.Floor(list.Sum((BlVolume v) =>
		{
			double result = ((!IsFullyOff(v)) ? ((v.Lock != 1 && !(v.Percent < 0.0)) ? (100.0 - Math.Max(0.0, Math.Min(100.0, v.Percent))) : 0.0) : 100.0);
			return result;
		}) / (double)list.Count);
	}

	public static int? RestoreValue(string backedUp)
	{
		if (string.IsNullOrEmpty(backedUp) || backedUp == "<none>")
		{
			return null;
		}
		if (!int.TryParse(backedUp, out var result))
		{
			return null;
		}
		return result;
	}

	public static string NormalizeRecoveryKey(string raw)
	{
		string s = Regex.Replace((raw ?? "").Trim(), "[\\s–—]+", "-");
		if (Regex.IsMatch(s, "^\\d{48}$"))
		{
			s = string.Join("-", from i in Enumerable.Range(0, 8)
				select s.Substring(i * 6, 6));
		}
		if (!KeyRx.IsMatch(s))
		{
			return null;
		}
		string[] array = s.Split('-');
		for (int num = 0; num < array.Length; num++)
		{
			if (int.Parse(array[num]) % 11 != 0)
			{
				return null;
			}
		}
		return s;
	}
}
