using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class TweakPresets
{
	public enum Preset
	{
		Work,
		Gaming,
		Vietnam,
		Defaults
	}

	public static readonly IReadOnlyDictionary<Preset, string[]> Ids = new Dictionary<Preset, string[]>
	{
		[Preset.Work] = new string[10] { "show_ext", "explorer_thispc", "explorer_full_path", "no_web_search", "start_suggestions_off", "lockscreen_tips_off", "tips_off", "taskbar_end_task", "search_highlights_off", "start_account_notif_off" },
		[Preset.Gaming] = new string[6] { "game_mode", "mouse_accel_off", "hags_on", "tips_off", "widgets_off", "edge_background_off" },
		[Preset.Vietnam] = new string[3] { "region_date_vn", "region_time_24h", "region_number_vn" }
	};

	public const string VietnamTimeZoneId = "SE Asia Standard Time";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string PresetName(Preset p)
	{
		return p switch
		{
			Preset.Work => L("Làm việc", "Work"), 
			Preset.Gaming => L("Chơi game", "Gaming"), 
			Preset.Vietnam => L("Việt Nam (ngày, giờ, số)", "Vietnam (date, time, numbers)"), 
			_ => L("Về mặc định", "Back to defaults"), 
		};
	}

	public static bool IsUndo(Preset p)
	{
		return p == Preset.Defaults;
	}

	public static List<TweakLogic.Tweak> Resolve(Preset p, TweakLogic.Store store)
	{
		return (IsUndo(p) ? (from t in TweakLogic.Catalog.Concat(TweakLogic.Retired)
			where store.TryGetValue(t.Id, out var value) && value.Count > 0
			select t) : (from id in Ids[p]
			select TweakLogic.Catalog.FirstOrDefault((TweakLogic.Tweak t) => t.Id == id) into t
			where t != null && TweakLogic.BuildOk(t)
			select t)).Where((TweakLogic.Tweak t) => !TweakLogic.TouchesSecurity(t)).ToList();
	}

	public static string UndoPreviewText(IEnumerable<TweakLogic.Tweak> tweaks, TweakLogic.IReg reg, TweakLogic.Store store, bool isAdmin)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (TweakLogic.Tweak tweak in tweaks)
		{
			stringBuilder.Append("• ").AppendLine(TweakLogic.Name(tweak));
			if (!store.TryGetValue(tweak.Id, out var value) || value.Count == 0)
			{
				if (!TweakLogic.HasWindowsDefault(tweak) && TweakLogic.IsLocaleFormat(tweak))
				{
					string text = TweakLogic.LocaleName?.Invoke() ?? "?";
					var (localePlanKind, list) = TweakLogic.LocaleRestorePlan(tweak, (TweakLogic.RegRef r) =>
					{
						try
						{
							return reg.Read(r);
						}
						catch
						{
							return TweakLogic.Snapshot.Missing;
						}
					}, TweakLogic.LocaleDefault);
					switch (localePlanKind)
					{
					case TweakLogic.LocalePlanKind.AlreadyDefault:
						stringBuilder.AppendLine("   " + L("Định dạng này là mặc định của vùng " + text + "; không có gì để tắt.", "This format is the default for the " + text + " region; nothing to turn off."));
						continue;
					case TweakLogic.LocalePlanKind.Write:
						stringBuilder.AppendLine("   " + L("Không có bản sao lưu — sẽ đặt về định dạng mặc định của vùng " + text + ".", "No backup — will be set to the default format of the " + text + " region."));
						foreach (var item6 in list)
						{
							TweakLogic.RegOp item = item6.Item1;
							string item2 = item6.Item2;
							StringBuilder stringBuilder2 = stringBuilder;
							StringBuilder stringBuilder3 = stringBuilder2;
							StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
							handler.AppendLiteral("   ");
							handler.AppendFormatted(item.Ref);
							handler.AppendLiteral(": ");
							handler.AppendFormatted(item.Target);
							handler.AppendLiteral(" → ");
							handler.AppendFormatted(item2);
							stringBuilder3.AppendLine(ref handler);
						}
						continue;
					}
				}
				if (!TweakLogic.HasWindowsDefault(tweak))
				{
					stringBuilder.AppendLine("   " + L("Không có bản sao lưu — sẽ bỏ qua.", "No backup — will be skipped."));
					continue;
				}
				stringBuilder.AppendLine("   " + L("Không có bản sao lưu — sẽ đặt về mặc định của Windows.", "No backup — will be set to the Windows default."));
				if (tweak.NeedsAdmin && !isAdmin)
				{
					stringBuilder.AppendLine("   " + L("Cần chạy CA05 bằng Administrator — sẽ bỏ qua.", "Needs CA05 running as Administrator — will be skipped."));
				}
				foreach (var item7 in DefaultRestorePlan(tweak, reg))
				{
					TweakLogic.RegRef item3 = item7.Ref;
					string item4 = item7.Now;
					string item5 = item7.Default;
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder4 = stringBuilder2;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
					handler.AppendLiteral("   ");
					handler.AppendFormatted(item3);
					handler.AppendLiteral(": ");
					handler.AppendFormatted(TweakLogic.ShowValue(item3, item4));
					handler.AppendLiteral(" → ");
					handler.AppendFormatted((item5 == null) ? L("(xóa giá trị)", "(remove value)") : TweakLogic.ShowValue(item3, item5));
					stringBuilder4.AppendLine(ref handler);
				}
				continue;
			}
			if (tweak.NeedsAdmin && !isAdmin)
			{
				stringBuilder.AppendLine("   " + L("Cần chạy CA05 bằng Administrator — sẽ bỏ qua.", "Needs CA05 running as Administrator — will be skipped."));
			}
			foreach (TweakLogic.BackupEntry item8 in value)
			{
				TweakLogic.Snapshot snapshot;
				try
				{
					snapshot = reg.Read(item8.Ref) ?? TweakLogic.Snapshot.Missing;
				}
				catch
				{
					snapshot = TweakLogic.Snapshot.Missing;
				}
				string value2;
				if (snapshot.Exists)
				{
					value2 = ((snapshot.Kind == TweakLogic.Kind.Other) ? L("(kiểu khác)", "(other type)") : TweakLogic.ShowValue(item8.Ref, snapshot.Value));
				}
				else
				{
					value2 = L("(chưa có)", "(not set)");
				}
				string value3 = (item8.Existed ? TweakLogic.ShowValue(item8.Ref, item8.Value) : L("(xóa giá trị)", "(remove value)"));
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
				handler.AppendLiteral("   ");
				handler.AppendFormatted(item8.Ref);
				handler.AppendLiteral(": ");
				handler.AppendFormatted(value2);
				handler.AppendLiteral(" → ");
				handler.AppendFormatted(value3);
				stringBuilder5.AppendLine(ref handler);
			}
		}
		if (stringBuilder.Length != 0)
		{
			return stringBuilder.ToString().TrimEnd();
		}
		return L("Chưa có mục nào do CA05 áp dụng — không có gì để hoàn tác.", "Nothing applied by CA05 — nothing to undo.");
	}

	public static List<(TweakLogic.RegRef Ref, string Now, string Default)> DefaultRestorePlan(TweakLogic.Tweak t, TweakLogic.IReg reg)
	{
		List<(TweakLogic.RegRef, string, string)> list = new List<(TweakLogic.RegRef, string, string)>();
		if (t == null || !TweakLogic.HasWindowsDefault(t))
		{
			return list;
		}
		foreach (TweakLogic.RegOp op in t.Ops)
		{
			TweakLogic.Snapshot snapshot;
			try
			{
				snapshot = reg.Read(op.Ref) ?? TweakLogic.Snapshot.Missing;
			}
			catch
			{
				snapshot = TweakLogic.Snapshot.Missing;
			}
			if (snapshot.Matches(op.Kind, op.Target) && TweakLogic.TryWindowsDefault(op.Ref, out var value))
			{
				list.Add((op.Ref, snapshot.Value, value));
			}
		}
		return list;
	}

	public static string Preview(Preset p, TweakLogic.IReg reg, TweakLogic.Store store, bool isAdmin)
	{
		List<TweakLogic.Tweak> tweaks = Resolve(p, store);
		if (!IsUndo(p))
		{
			return TweakLogic.PreviewText(tweaks, reg, isAdmin);
		}
		return UndoPreviewText(tweaks, reg, store, isAdmin);
	}

	public static string FormatSample(string shortDate, string shortTime, string dec, string thousand)
	{
		DateTime when = new DateTime(2026, 1, 31, 14, 5, 0);
		NumberFormatInfo numberFormatInfo = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
		if (!string.IsNullOrEmpty(dec))
		{
			numberFormatInfo.NumberDecimalSeparator = dec;
		}
		numberFormatInfo.NumberGroupSeparator = thousand ?? "";
		return $"{Fmt(shortDate, "M/d/yyyy")} {Fmt(shortTime, "h:mm tt")} · {1234567.89m.ToString("#,0.00", numberFormatInfo)}";
		string Fmt(string f, string fallback)
		{
			try
			{
				return when.ToString(string.IsNullOrEmpty(f) ? fallback : f, CultureInfo.InvariantCulture);
			}
			catch (FormatException)
			{
				return f;
			}
		}
	}

	public static string VietnamSample()
	{
		return FormatSample(V("sShortDate"), V("sShortTime"), V("sDecimal"), V("sThousand"));
		static string V(string name)
		{
			return TweakLogic.Catalog.SelectMany((TweakLogic.Tweak t) => t.Ops).First((TweakLogic.RegOp o) => o.Ref.Path == "Control Panel\\International" && o.Ref.Name == name).Target;
		}
	}

	public static string FormatTimeout(uint? seconds)
	{
		uint? num = seconds;
		if (num.HasValue)
		{
			uint valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault == 0)
			{
				return L("Không bao giờ", "Never");
			}
			if (valueOrDefault % 3600 == 0)
			{
				return L($"{valueOrDefault / 3600} giờ", $"{valueOrDefault / 3600} h");
			}
			uint num2 = valueOrDefault;
			if (num2 % 60 == 0)
			{
				return L($"{num2 / 60} phút", $"{num2 / 60} min");
			}
			uint value = valueOrDefault;
			return L($"{value} giây", $"{value} s");
		}
		return L("Không hỗ trợ", "Not supported");
	}

	public static string PowerLine(string label, uint? ac, uint? dc, bool hasBattery)
	{
		if (!hasBattery)
		{
			return L(label + ": " + FormatTimeout(ac) + " (máy không có pin)", label + ": " + FormatTimeout(ac) + " (no battery)");
		}
		return L($"{label}: cắm sạc {FormatTimeout(ac)} · dùng pin {FormatTimeout(dc)}", $"{label}: plugged in {FormatTimeout(ac)} · on battery {FormatTimeout(dc)}");
	}

	public static List<(TweakLogic.Tweak T, TweakLogic.Outcome Outcome, string Detail)> Run(IEnumerable<TweakLogic.Tweak> tweaks, bool undo, TweakLogic.IReg reg, TweakLogic.Store store, bool isAdmin, Action<TweakLogic.Store> persist)
	{
		List<(TweakLogic.Tweak, TweakLogic.Outcome, string)> list = new List<(TweakLogic.Tweak, TweakLogic.Outcome, string)>();
		foreach (TweakLogic.Tweak tweak in tweaks)
		{
			TweakLogic.Outcome item;
			string item2;
			if (!undo)
			{
				(item, item2) = TweakLogic.Apply(tweak, reg, store, isAdmin, persist);
			}
			else
			{
				(item, item2) = TweakLogic.Undo(tweak, reg, store, isAdmin, windowsDefaultIfNoBackup: true, persist);
			}
			list.Add((tweak, item, item2));
		}
		return list;
	}
}
