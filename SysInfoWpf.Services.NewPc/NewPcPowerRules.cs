using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcPowerRules
{
	public readonly record struct FastStartupPick(bool Selected, bool WantOn, bool Changed);

	public const string HibernateId = "win:hibernate";

	public const string FastStartupId = "win:faststartup";

	public static readonly string[] InteractingIds = new string[2] { "win:hibernate", "win:faststartup" };

	public static readonly (string Vi, string En) FastStartupNeedsHibernate = (Vi: "Khởi động nhanh cần ngủ đông — tắt Ngủ đông thì Khởi động nhanh cũng tắt.", En: "Fast Startup needs hibernation — turning Hibernate off also turns Fast Startup off.");

	public static bool FastStartupOnLocked(bool hibSelected, bool hibWantOn)
	{
		if (hibSelected)
		{
			return !hibWantOn;
		}
		return false;
	}

	public static bool HibernateChosen(NewPcTask hib)
	{
		if (hib != null)
		{
			if (!hib.Selected)
			{
				return ProfilePlanLogic.IsMetToggle(hib);
			}
			return true;
		}
		return false;
	}

	public static bool BatteryHibernateOff(bool hibSelected, bool hibWantOn, bool? hibNow)
	{
		if (!hibSelected)
		{
			return hibNow == false;
		}
		return !hibWantOn;
	}

	public static FastStartupPick ResolveFastStartup(bool hibSelected, bool hibWantOn, bool fsSelected, bool fsWantOn, bool? fsNow)
	{
		if (!FastStartupOnLocked(hibSelected, hibWantOn))
		{
			return new FastStartupPick(fsSelected, fsWantOn, Changed: false);
		}
		if (fsSelected && !fsWantOn)
		{
			return new FastStartupPick(Selected: true, WantOn: false, Changed: false);
		}
		if (fsNow == false)
		{
			return new FastStartupPick(Selected: false, WantOn: false, fsSelected);
		}
		return new FastStartupPick(Selected: true, WantOn: false, Changed: true);
	}

	public static NewPcResult? FinalCheck(string id, NewPcState state, bool wantOn, bool? finalNow, bool fastStartupOnInRun)
	{
		bool flag = ((state == NewPcState.Present || state == NewPcState.Success) ? true : false);
		if (!flag || !finalNow.HasValue || finalNow.Value == wantOn)
		{
			return null;
		}
		if ((id == "win:hibernate" && finalNow.Value) & fastStartupOnInRun)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại cuối phiên: Ngủ đông đang bật — bước Khởi động nhanh đã bật lại (Khởi động nhanh cần ngủ đông)", "Final read-back: Hibernate is on — the Fast Startup step turned it back on (Fast Startup needs hibernation)");
		}
		if (!finalNow.Value)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại cuối phiên: đang tắt, không khớp lựa chọn Bật (một bước sau đã đổi lại)", "Final read-back: off, does not match the On choice (a later step changed it back)");
		}
		return new NewPcResult(NewPcState.Failed, "Đọc lại cuối phiên: đang bật, không khớp lựa chọn Tắt (một bước sau đã đổi lại)", "Final read-back: on, does not match the Off choice (a later step changed it back)");
	}
}
