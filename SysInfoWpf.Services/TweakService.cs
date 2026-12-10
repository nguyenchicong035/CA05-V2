using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class TweakService
{
	public sealed class RealReg : TweakLogic.IReg
	{
		public bool NoSlowReads { get; init; }

		private static RegistryKey Base(TweakLogic.Hive h)
		{
			return RegistryKey.OpenBaseKey((h == TweakLogic.Hive.HKLM) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
		}

		public TweakLogic.Snapshot Read(TweakLogic.RegRef r)
		{
			if (r.Hive == TweakLogic.Hive.Service)
			{
				string text = WindowsComponentService.ReadServiceStart(r.Path);
				if (text != null)
				{
					return new TweakLogic.Snapshot(Exists: true, TweakLogic.Kind.DWord, text);
				}
				return TweakLogic.Snapshot.Missing;
			}
			if (r.Hive == TweakLogic.Hive.Feature)
			{
				if (!WindowsComponentService.TryCached(r.Path, out var s))
				{
					if (NoSlowReads)
					{
						throw new NotReadYetException(r.Path);
					}
					s = WindowsComponentService.ReadFeature(r.Path);
				}
				string text2 = WindowsComponentService.ToValue(s);
				if (text2 != null)
				{
					return new TweakLogic.Snapshot(Exists: true, TweakLogic.Kind.DWord, text2);
				}
				return TweakLogic.Snapshot.Missing;
			}
			using RegistryKey registryKey = Base(r.Hive);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(r.Path, writable: false);
			object obj = registryKey2?.GetValue(r.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
			if (obj == null)
			{
				return TweakLogic.Snapshot.Missing;
			}
			return registryKey2.GetValueKind(r.Name) switch
			{
				RegistryValueKind.DWord => new TweakLogic.Snapshot(Exists: true, TweakLogic.Kind.DWord, ((uint)(int)obj).ToString(CultureInfo.InvariantCulture)), 
				RegistryValueKind.String => new TweakLogic.Snapshot(Exists: true, TweakLogic.Kind.String, (string)obj), 
				_ => new TweakLogic.Snapshot(Exists: true, TweakLogic.Kind.Other, null), 
			};
		}

		public void Write(TweakLogic.RegRef r, TweakLogic.Kind kind, string v)
		{
			if (kind == TweakLogic.Kind.Other)
			{
				throw new InvalidOperationException("unsupported kind");
			}
			if (r.Hive == TweakLogic.Hive.Service)
			{
				WindowsComponentService.SetServiceStart(r.Path, v);
				return;
			}
			if (r.Hive == TweakLogic.Hive.Feature)
			{
				WindowsComponentService.SetFeature(r.Path, v == "1");
				return;
			}
			using RegistryKey registryKey = Base(r.Hive);
			using RegistryKey registryKey2 = registryKey.CreateSubKey(r.Path, writable: true) ?? throw new UnauthorizedAccessException(r.Path);
			if (kind == TweakLogic.Kind.DWord)
			{
				registryKey2.SetValue(r.Name, (int)uint.Parse(v, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
			}
			else
			{
				registryKey2.SetValue(r.Name, v ?? "", RegistryValueKind.String);
			}
		}

		public void Delete(TweakLogic.RegRef r)
		{
			if (TweakLogic.IsComponent(r.Hive))
			{
				throw new NotSupportedException(r.ToString());
			}
			using RegistryKey registryKey = Base(r.Hive);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(r.Path, writable: true);
			registryKey2?.DeleteValue(r.Name, throwOnMissingValue: false);
		}
	}

	public sealed class NotReadYetException : Exception
	{
		public NotReadYetException(string feature)
			: base(feature)
		{
		}
	}

	private struct PowerStatus
	{
		public byte AcLine;

		public byte BatteryFlag;

		public byte BatteryPercent;

		public byte Reserved;

		public int LifeTime;

		public int FullLifeTime;
	}

	private static readonly Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");

	private static readonly Guid VideoIdle = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");

	private static readonly Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");

	private static readonly Guid StandbyIdle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

	public static string StorePath => Path.Combine(AppPaths.Local, "tweaks_backup.json");

	public static bool SlowPending(TweakLogic.Tweak t)
	{
		return t.Ops.Any((TweakLogic.RegOp o) => o.Ref.Hive == TweakLogic.Hive.Feature && !WindowsComponentService.TryCached(o.Ref.Path, out var _));
	}

	public static void WarmSlow(IEnumerable<TweakLogic.Tweak> tweaks)
	{
		WindowsComponentService.WarmFeatures(from o in tweaks.SelectMany((TweakLogic.Tweak t) => t.Ops)
			where o.Ref.Hive == TweakLogic.Hive.Feature
			select o.Ref.Path);
	}

	public static string SystemLine()
	{
		string text = "";
		string text2 = "";
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", writable: false);
			text = (registryKey2?.GetValue("EditionID") as string) ?? "";
			text2 = (registryKey2?.GetValue("DisplayVersion") as string) ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.Edition", ex);
		}
		RealReg reg = new RealReg();
		int num = Enumerable.Count(TweakLogic.Catalog, (TweakLogic.Tweak t) => TweakLogic.IsManaged(t, reg));
		RealReg cached = new RealReg
		{
			NoSlowReads = true
		};
		int num2 = Enumerable.Count(TweakLogic.Catalog, (TweakLogic.Tweak t) => !TweakLogic.BuildOk(t) || TweakLogic.IsUnavailable(t, cached));
		string text3 = string.Join(" ", new string[2] { text, text2 }.Where((string x) => x.Length > 0));
		return L($"Máy: Windows build {TweakLogic.OsBuild}{((text3.Length > 0) ? (" · " + text3) : "")} · {num} mục bị chính sách quản lý · {num2} mục không hỗ trợ trên bản này.", $"This PC: Windows build {TweakLogic.OsBuild}{((text3.Length > 0) ? (" · " + text3) : "")} · {num} {((num == 1) ? "item" : "items")} managed by policy · {num2} {((num2 == 1) ? "item" : "items")} not supported on this version.");
		static string L(string vi, string en)
		{
			if (!LanguageManager.IsEnglish)
			{
				return vi;
			}
			return en;
		}
	}

	[DllImport("powrprof.dll")]
	private static extern uint PowerGetActiveScheme(nint root, out nint scheme);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadACValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadDCValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint p);

	[DllImport("kernel32.dll")]
	private static extern bool GetSystemPowerStatus(out PowerStatus s);

	public static string PowerPreview()
	{
		bool battery = GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != byte.MaxValue;
		List<string> list = new List<string>
		{
			TweakPresets.PowerLine(L("Tắt màn hình", "Turn off display"), ac(SubVideo, VideoIdle), dc(SubVideo, VideoIdle), battery),
			TweakPresets.PowerLine(L("Ngủ", "Sleep"), ac(SubSleep, StandbyIdle), dc(SubSleep, StandbyIdle), battery)
		};
		try
		{
			BatteryPowerState state = BatteryPowerService.GetState();
			list.Add(battery ? L($"Turbo CPU: cắm sạc {state.BoostPluggedIn} · dùng pin {state.BoostOnBattery}", $"CPU Turbo: plugged in {state.BoostPluggedIn} · on battery {state.BoostOnBattery}") : L($"Turbo CPU: {state.BoostPluggedIn}", $"CPU Turbo: {state.BoostPluggedIn}"));
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.PowerState", ex);
		}
		return string.Join("\n", list);
		static string L(string vi, string en)
		{
			if (!LanguageManager.IsEnglish)
			{
				return vi;
			}
			return en;
		}
		static uint? ac(Guid sub, Guid set)
		{
			return Read(acPower: true, sub, set);
		}
		uint? dc(Guid sub, Guid set)
		{
			if (!battery)
			{
				return null;
			}
			return Read(acPower: false, sub, set);
		}
	}

	private static uint? Read(bool acPower, Guid sub, Guid set)
	{
		nint scheme = IntPtr.Zero;
		try
		{
			if (PowerGetActiveScheme(IntPtr.Zero, out scheme) != 0 || scheme == IntPtr.Zero)
			{
				return null;
			}
			Guid scheme2 = Marshal.PtrToStructure<Guid>(scheme);
			uint value;
			return ((acPower ? PowerReadACValueIndex(IntPtr.Zero, ref scheme2, ref sub, ref set, out value) : PowerReadDCValueIndex(IntPtr.Zero, ref scheme2, ref sub, ref set, out value)) == 0) ? new uint?(value) : ((uint?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.PowerRead", ex);
			return null;
		}
		finally
		{
			if (scheme != IntPtr.Zero)
			{
				LocalFree(scheme);
			}
		}
	}

	public static void BroadcastIntlChanged()
	{
		try
		{
			SendMessageTimeout(65535, 26u, IntPtr.Zero, "intl", 2u, 2000u, out var _);
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.BroadcastIntl", ex);
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint SendMessageTimeout(nint hWnd, uint msg, nint wParam, string lParam, uint flags, uint timeout, out nint result);

	public static TweakLogic.Store LoadStore()
	{
		try
		{
			if (!File.Exists(StorePath))
			{
				return new TweakLogic.Store();
			}
			return JsonSerializer.Deserialize<TweakLogic.Store>(File.ReadAllText(StorePath, Encoding.UTF8)) ?? new TweakLogic.Store();
		}
		catch (Exception ex)
		{
			Diag.Log("Tweaks", "Warn", "Tệp sao lưu tinh chỉnh hỏng: " + Diag.Reason(ex), ex);
			try
			{
				File.Move(StorePath, StorePath + "." + DateTime.Now.ToString("yyyyMMddHHmmss") + ".bad", overwrite: true);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Tweaks.MoveBad", ex2);
			}
			return new TweakLogic.Store();
		}
	}

	public static void SaveStore(TweakLogic.Store s)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
		string text = StorePath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(s, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(text, StorePath, overwrite: true);
	}
}
