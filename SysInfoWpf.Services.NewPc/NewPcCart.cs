using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcCart
{
	public static NewPcCartGroup GroupOf(NewPcTask t)
	{
		if (t.Id.StartsWith("battery:", StringComparison.Ordinal))
		{
			return NewPcCartGroup.Windows;
		}
		if (NewPcBrowserExt.IsChild(t))
		{
			return NewPcCartGroup.BrowserExt;
		}
		return t.Tab switch
		{
			NewPcTab.Software => NewPcCartGroup.Software, 
			NewPcTab.BrowserExt => NewPcCartGroup.BrowserExt, 
			NewPcTab.Components => NewPcCartGroup.Components, 
			NewPcTab.Windows => NewPcCartGroup.Windows, 
			NewPcTab.Office => NewPcCartGroup.Office, 
			_ => NewPcCartGroup.Tweaks, 
		};
	}

	public static List<NewPcCartLine> Lines(IEnumerable<NewPcTask> tasks)
	{
		return (from x in (from g in (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) => t != null && t.Selected && !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
				select g.First()).Select((NewPcTask t, int i) => (Line: new NewPcCartLine(t, GroupOf(t)), i: i))
			orderby x.Line.Group, x.i
			select x.Line).ToList();
	}

	public static List<(NewPcCartGroup Group, List<NewPcCartLine> Lines)> Groups(IEnumerable<NewPcCartLine> lines)
	{
		return (from l in lines ?? Enumerable.Empty<NewPcCartLine>()
			group l by l.Group into g
			orderby g.Key
			select (Key: g.Key, g.ToList())).ToList();
	}

	public static int Count(IEnumerable<NewPcTask> tasks)
	{
		return Lines(tasks).Count;
	}

	public static (string Vi, string En) GroupName(NewPcCartGroup g)
	{
		return g switch
		{
			NewPcCartGroup.Software => (Vi: "Phần mềm", En: "Software"), 
			NewPcCartGroup.BrowserExt => (Vi: "Tiện ích trình duyệt", En: "Browser extensions"), 
			NewPcCartGroup.Components => (Vi: "Thành phần", En: "Components"), 
			NewPcCartGroup.Windows => (Vi: "Thiết lập Windows", En: "Windows settings"), 
			NewPcCartGroup.Tweaks => (Vi: "Tinh chỉnh", En: "Tweaks"), 
			_ => (Vi: "Office", En: "Office"), 
		};
	}

	public static (string Vi, string En) Status(NewPcTask t)
	{
		if (t.Toggle)
		{
			if (!t.WantOn)
			{
				return (Vi: "Sẽ tắt", En: "Will turn off");
			}
			return (Vi: "Sẽ bật", En: "Will turn on");
		}
		return t.State switch
		{
			NewPcState.Present => (Vi: "Đã có", En: "Already installed"), 
			NewPcState.Success => (Vi: "Đã xong", En: "Done"), 
			NewPcState.UpdateAvailable => (Vi: "Có bản mới hơn", En: "Newer version"), 
			NewPcState.NeedsAction => t.AwaitingTerms ? (Vi: "Chờ đồng ý điều khoản", En: "Awaiting terms") : (Vi: "Cần thao tác", En: "Needs action"), 
			NewPcState.Waiting => (Vi: "Đang chờ", En: "Waiting"), 
			NewPcState.Failed => (Vi: "Lỗi lần trước", En: "Failed last time"), 
			NewPcState.NeedsReboot => (Vi: "Cần khởi động lại", En: "Restart required"), 
			NewPcState.Unsupported => (Vi: "Chưa có sẵn", En: "Not available yet"), 
			NewPcState.Running => (Vi: "Đang xử lý", En: "In progress"), 
			NewPcState.Skipped => (Vi: "Bỏ qua", En: "Skipped"), 
			_ => t.SystemTask ? (Vi: "Sẽ áp dụng", En: "Will apply") : (Vi: "Cần cài", En: "To install"), 
		};
	}

	public static string Tone(NewPcTask t)
	{
		if (t.Toggle)
		{
			return "";
		}
		string result;
		switch (t.State)
		{
		case NewPcState.Present:
		case NewPcState.Success:
			result = "ok";
			break;
		case NewPcState.NeedsAction:
		case NewPcState.Failed:
		case NewPcState.Unsupported:
			result = "warn";
			break;
		default:
			result = "";
			break;
		}
		return result;
	}

	public static (string Vi, string En) TargetText(NewPcTask t)
	{
		if (!NewPcBrowserExt.IsChild(t))
		{
			return (Vi: "", En: "");
		}
		string value;
		return (t.Options.TryGetValue("target", out value) ? BrowserExtTarget.Parse(value) : ((ExtTarget?)null)) switch
		{
			ExtTarget.Edge => (Vi: "Cài vào Edge", En: "Install to Edge"), 
			ExtTarget.Both => (Vi: "Cài vào Chrome và Edge", En: "Install to Chrome and Edge"), 
			_ => (Vi: "Cài vào Chrome", En: "Install to Chrome"), 
		};
	}

	public static bool Remove(NewPcTask t)
	{
		if (t == null || !t.Selected)
		{
			return false;
		}
		t.Selected = false;
		t.Touched = true;
		return true;
	}

	public static List<NewPcTask> RemoveAll(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> list = (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) => t != null && t.Selected && !t.IsGroup).ToList();
		foreach (NewPcTask item in list)
		{
			Remove(item);
		}
		return list;
	}
}
