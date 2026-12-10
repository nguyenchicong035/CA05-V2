using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Power;

public static class BatteryPolicyLogic
{
	public const int ActionHibernate = 2;

	public const int ActionShutDown = 3;

	public const int ErrorBlockedByPolicy = 1260;

	public const string KeyAction = "637EA02F-BBCB-4015-8E2C-A1C7B9C0B546";

	public const string KeyLow = "8183ba9a-e910-48da-8769-14ae6dc1170a";

	public const string KeyCritical = "9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469";

	public const string KeyReserve = "F3C5027D-CD16-4930-AA6B-90DB844A8F00";

	public const string KeyNotify = "bcded951-187b-4d05-bccc-f7e51960c258";

	public static readonly string[] WrittenKeys = new string[5] { "637EA02F-BBCB-4015-8E2C-A1C7B9C0B546", "8183ba9a-e910-48da-8769-14ae6dc1170a", "9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469", "F3C5027D-CD16-4930-AA6B-90DB844A8F00", "bcded951-187b-4d05-bccc-f7e51960c258" };

	public static readonly (int Low, int Reserve, int Critical)[] Qa98Levels = new (int, int, int)[3]
	{
		(25, 24, 20),
		(30, 28, 25),
		(20, 18, 15)
	};

	public static readonly Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");

	public static readonly Guid SubButtons = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");

	public static readonly (Guid Sub, Guid Setting, string Name)[] CarryOverSettings = new (Guid, Guid, string)[4]
	{
		(SubVideo, new Guid("fbd9aa66-9553-4097-ba44-ed6e9d65eab8"), "ADAPTBRIGHT"),
		(SubButtons, new Guid("5ca83367-6e45-459f-a27b-476b1d01c936"), "LIDACTION"),
		(SubButtons, new Guid("7648efa3-dd9c-4e3e-b566-50f929386280"), "PBUTTONACTION"),
		(SubButtons, new Guid("96996bc0-ad50-47ec-923b-6f41874dd9eb"), "SBUTTONACTION")
	};

	public static int CriticalAction(bool hibernateOff)
	{
		if (!hibernateOff)
		{
			return 2;
		}
		return 3;
	}

	public static IReadOnlyDictionary<string, int> Targets(int low, int reserve, int critical, bool hibernateOff)
	{
		return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
		{
			["637EA02F-BBCB-4015-8E2C-A1C7B9C0B546"] = CriticalAction(hibernateOff),
			["8183ba9a-e910-48da-8769-14ae6dc1170a"] = low,
			["9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469"] = critical,
			["F3C5027D-CD16-4930-AA6B-90DB844A8F00"] = reserve,
			["bcded951-187b-4d05-bccc-f7e51960c258"] = 1
		};
	}

	private static int? Get(IReadOnlyDictionary<string, int?> d, string k)
	{
		if (d == null)
		{
			return null;
		}
		foreach (KeyValuePair<string, int?> item in d)
		{
			if (string.Equals(item.Key, k, StringComparison.OrdinalIgnoreCase))
			{
				return item.Value;
			}
		}
		return null;
	}

	public static IReadOnlyList<string> OwnedKeys(IReadOnlyDictionary<string, int?> current, bool hasBackup, IReadOnlyDictionary<string, int?> original)
	{
		List<string> list = WrittenKeys.Where((string k) => Get(current, k).HasValue).ToList();
		if (hasBackup)
		{
			return list.Where((string k) => Get(original, k) != Get(current, k)).ToList();
		}
		int? num = Get(current, "8183ba9a-e910-48da-8769-14ae6dc1170a");
		int? num2 = Get(current, "F3C5027D-CD16-4930-AA6B-90DB844A8F00");
		int? num3 = Get(current, "9A66D8D7-4FF7-4EF9-B5A2-5A326CA2A469");
		int? num4 = Get(current, "637EA02F-BBCB-4015-8E2C-A1C7B9C0B546");
		int? num5 = Get(current, "bcded951-187b-4d05-bccc-f7e51960c258");
		bool num6 = num.HasValue && num2.HasValue && num3.HasValue && Qa98Levels.Contains((num.Value, num2.Value, num3.Value));
		bool flag = !num4.HasValue || num4 == 2 || num4 == 3;
		bool flag2 = !num5.HasValue || num5 == 1;
		if (!(num6 & flag & flag2))
		{
			return new List<string>();
		}
		return list;
	}

	public static bool TolerateBlocked(int nativeError, bool applying)
	{
		if (applying)
		{
			return nativeError == 1260;
		}
		return false;
	}

	public static bool NeedsCarryOver(Guid? from, Guid? to)
	{
		if (from.HasValue)
		{
			Guid valueOrDefault = from.GetValueOrDefault();
			if (to.HasValue)
			{
				Guid valueOrDefault2 = to.GetValueOrDefault();
				if (valueOrDefault != Guid.Empty && valueOrDefault2 != Guid.Empty)
				{
					return valueOrDefault != valueOrDefault2;
				}
			}
		}
		return false;
	}
}
