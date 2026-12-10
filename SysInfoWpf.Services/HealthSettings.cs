using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class HealthSettings
{
	public const int AutoCloseSeconds = 60;

	public List<HealthItem> Items { get; set; } = Defaults();

	public int StartHour { get; set; } = 8;

	public int EndHour { get; set; } = 22;

	public bool WeekdaysOnly { get; set; }

	public bool Sound { get; set; } = true;

	public bool Speak { get; set; }

	public bool AutoClose { get; set; }

	public string DateSound { get; set; }

	public List<CustomReminder> Custom { get; set; } = new List<CustomReminder>();

	public bool AnyEnabled
	{
		get
		{
			if (Items == null || !Items.Any((HealthItem i) => i.Enabled))
			{
				if (Custom != null)
				{
					return Custom.Any((CustomReminder c) => c.Enabled);
				}
				return false;
			}
			return true;
		}
	}

	public static List<HealthItem> Defaults()
	{
		return new List<HealthItem>
		{
			new HealthItem
			{
				Kind = HealthKind.Water,
				Enabled = false,
				FromHour = 8,
				ToHour = 18,
				Times = 6
			},
			new HealthItem
			{
				Kind = HealthKind.Stretch,
				Enabled = false,
				IntervalMinutes = 50
			},
			new HealthItem
			{
				Kind = HealthKind.Eyes,
				Enabled = false,
				IntervalMinutes = 20
			},
			new HealthItem
			{
				Kind = HealthKind.Posture,
				Enabled = false,
				IntervalMinutes = 45
			},
			new HealthItem
			{
				Kind = HealthKind.Breathe,
				Enabled = false,
				IntervalMinutes = 120
			},
			new HealthItem
			{
				Kind = HealthKind.Bedtime,
				Enabled = false,
				Hour = 23,
				Minute = 0
			}
		};
	}

	public HealthItem Get(HealthKind k)
	{
		if (Items == null)
		{
			List<HealthItem> list = (Items = new List<HealthItem>());
		}
		HealthItem healthItem = Items.FirstOrDefault((HealthItem x) => x.Kind == k);
		if (healthItem == null)
		{
			healthItem = Defaults().First((HealthItem x) => x.Kind == k);
			Items.Add(healthItem);
		}
		return healthItem;
	}
}
