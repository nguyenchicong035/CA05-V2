using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

internal static class LunarReminderRunner
{
	private static DispatcherTimer _timer;

	private static LunarReminderData _data = new LunarReminderData();

	private static DateTime _stamp = DateTime.MinValue;

	private static HashSet<string> _fired;

	public static Action<LunarReminderData> DataChanged;

	private static readonly Dictionary<HealthKind, DateTime> _healthLast = new Dictionary<HealthKind, DateTime>();

	private static readonly Dictionary<string, DateTime> _customLast = new Dictionary<string, DateTime>();

	private static int _water;

	private static DateTime _waterDay;

	public static LunarReminderData Data => _data;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	internal static void FireHealth(HealthKind k, HealthSettings settings = null)
	{
		try
		{
			HealthSettings healthSettings = settings ?? _data.Health ?? new HealthSettings();
			DateTime now = DateTime.Now;
			if (_waterDay != now.Date)
			{
				_waterDay = now.Date;
				_water = 0;
			}
			HealthCardText t = HealthLogic.Card(k, now, _water, healthSettings.Get(HealthKind.Water).Times, LanguageManager.IsEnglish);
			ReminderCard.ShowHealth(k, t, (k == HealthKind.Water) ? ((Action)(() =>
			{
				_water++;
			})) : null, healthSettings.Sound, HealthSound.IdFor(k, healthSettings));
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.Health", ex);
		}
	}

	public static void Start()
	{
		if (_timer != null)
		{
			return;
		}
		_fired = LunarReminderStore.LoadFired();
		Reload(force: true);
		_timer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(30L)
		};
		_timer.Tick += (object? s, EventArgs e) =>
		{
			Tick();
		};
		_timer.Start();
		SystemEvents.PowerModeChanged += (object s, PowerModeChangedEventArgs e) =>
		{
			if (e.Mode == PowerModes.Resume)
			{
				Application.Current?.Dispatcher.BeginInvoke(new Action(Tick));
			}
		};
		DispatcherTimer first = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(15L)
		};
		first.Tick += (object? s, EventArgs e) =>
		{
			first.Stop();
			Tick();
		};
		first.Start();
	}

	private static void Reload(bool force = false)
	{
		DateTime dateTime = LunarReminderStore.LastWrite();
		if (!force && dateTime == _stamp)
		{
			return;
		}
		_stamp = dateTime;
		_data = LunarReminderStore.Load();
		try
		{
			DataChanged?.Invoke(_data);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.Changed", ex);
		}
	}

	private static void Tick()
	{
		try
		{
			Reload();
			DateTime now = DateTime.Now;
			List<ReminderSnooze> list = LunarReminderStore.LoadSnoozes();
			if (list.Count > 0)
			{
				List<ReminderSnooze> list2 = ReminderSnoozeLogic.TakeDue(list, now);
				if (list2.Count > 0)
				{
					LunarReminderStore.SaveSnoozes(list);
					foreach (ReminderSnooze item in list2)
					{
						if (item.Health == HealthKind.Custom)
						{
							ReminderCard.ShowHealth(HealthKind.Custom, new HealthCardText(item.Icon, item.Title, item.Body, L("Đã xong", "Done"), 0), null, _data.Health?.Sound ?? true);
						}
						else if (item.Health.HasValue)
						{
							FireHealth(item.Health.Value);
						}
						else
						{
							ReminderCard.Show(item.Title, item.Body, item.Today, item.Icon);
						}
					}
				}
			}
			HealthSettings health = _data.Health;
			if (health != null && health.AnyEnabled)
			{
				double idleSeconds = HealthEnv.IdleSeconds();
				bool busy = HealthEnv.Busy();
				foreach (HealthKind item2 in HealthLogic.Due(health, _healthLast, now, idleSeconds, busy))
				{
					FireHealth(item2);
				}
				int num = Enumerable.Count(health.Custom, (CustomReminder c) => c.Enabled && c.OnceAt.HasValue);
				foreach (CustomReminder item3 in HealthLogic.DueCustom(health, _customLast, now, idleSeconds, busy))
				{
					ReminderCard.ShowHealth(HealthKind.Custom, HealthLogic.CustomCard(item3, LanguageManager.IsEnglish), null, health.Sound, item3.Sound);
				}
				if (Enumerable.Count(health.Custom, (CustomReminder c) => c.Enabled && c.OnceAt.HasValue) != num)
				{
					LunarReminderStore.Save(_data);
					_stamp = LunarReminderStore.LastWrite();
				}
			}
			List<DueReminder> list3 = LunarReminderLogic.Due(_data, now, _fired, LanguageManager.IsEnglish);
			if (list3.Count == 0)
			{
				return;
			}
			foreach (DueReminder item4 in list3)
			{
				_fired.Add(item4.Key);
				ReminderCard.Show(item4.Title, item4.Body, item4.DaysLeft == 0, item4.Icon);
			}
			LunarReminderStore.SaveFired(_fired, now.Date);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.Tick", ex);
		}
	}
}
