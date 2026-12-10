using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcOrder
{
	public sealed record Dependency(Func<NewPcTask, bool> First, Func<NewPcTask, bool> Then, string Vi, string En);

	public const string WantKey = "want";

	public const string VnTimeId = "win:vntime";

	public static readonly IReadOnlyList<Dependency> Dependencies = new Dependency[6]
	{
		new Dependency((NewPcTask t) => t.Stage == NewPcStage.BitLocker, IsRestart, "Tắt BitLocker phải chạy trước các bước có thể cần khởi động lại", "Turning off BitLocker must run before steps that may need a restart"),
		new Dependency((NewPcTask t) => t.Stage == NewPcStage.Runtime, (NewPcTask t) =>
		{
			NewPcStage stage = t.Stage;
			return (stage == NewPcStage.App || stage == NewPcStage.Office) ? true : false;
		}, "Thành phần (.NET / Visual C++ / WebView2) phải cài trước phần mềm và Office", "Components (.NET / Visual C++ / WebView2) must install before apps and Office"),
		new Dependency((NewPcTask t) => IsInstall(t) && !IsAntivirus(t), (NewPcTask t) =>
		{
			NewPcStage stage = t.Stage;
			return (uint)(stage - 3) <= 1u && !IsEarly(t);
		}, "Cài đặt (thành phần, phần mềm, Office) nên xong trước tinh chỉnh và chế độ pin", "Installs (components, apps, Office) should finish before tweaks and battery mode"),
		new Dependency((NewPcTask t) => !IsRestart(t) && !WuOff(t), IsRestart, "Mục cần khởi động lại nên để cuối", "Items that need a restart should come last"),
		new Dependency((NewPcTask t) => !IsRestart(t) && !IsAntivirus(t), IsAntivirus, "Phần mềm diệt virus phải cài cuối cùng (nó có thể chặn CA05)", "Antivirus software must install last (it may block CA05)"),
		new Dependency(IsBrowser, NewPcBrowserExt.IsChild, "Trình duyệt (Chrome / Edge) phải cài trước tiện ích trình duyệt", "The browser (Chrome / Edge) must install before browser extensions")
	};

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static bool WuOn(NewPcTask t)
	{
		if (t.Stage == NewPcStage.WindowsUpdate && t.Options.TryGetValue("want", out var value))
		{
			return value == "on";
		}
		return false;
	}

	public static bool WuOff(NewPcTask t)
	{
		if (t.Stage == NewPcStage.WindowsUpdate)
		{
			return !WuOn(t);
		}
		return false;
	}

	public static bool IsInstall(NewPcTask t)
	{
		NewPcStage stage = t.Stage;
		if ((uint)(stage - 1) <= 1u || stage == NewPcStage.Office)
		{
			return true;
		}
		return false;
	}

	public static bool IsRestart(NewPcTask t)
	{
		return t.NeedsRestart;
	}

	public static bool IsEarly(NewPcTask t)
	{
		if (t != null && !t.IsGroup)
		{
			return string.Equals(t.Id, "win:vntime", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsBrowser(NewPcTask t)
	{
		if (t == null || t.IsGroup || t.Stage != NewPcStage.App || NewPcBrowserExt.IsChild(t))
		{
			return false;
		}
		string x;
		if (t.Options.TryGetValue("wingetId", out var value))
		{
			x = value;
		}
		else
		{
			x = (t.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) ? t.Id.Substring(4) : t.Id);
		}
		if (!Is(x, "Google.Chrome"))
		{
			return Is(x, "Microsoft.Edge");
		}
		return true;
		static bool Is(string text, string root)
		{
			if (!string.Equals(text, root, StringComparison.OrdinalIgnoreCase))
			{
				return text.StartsWith(root + ".", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	public static bool IsAntivirus(NewPcTask t)
	{
		return AvOf(t).IsAv;
	}

	public static bool IsRealtimeAntivirus(NewPcTask t)
	{
		return AvOf(t).Realtime;
	}

	private static AntivirusLogic.AvInfo AvOf(NewPcTask t)
	{
		if (t == null || t.IsGroup || t.Stage != NewPcStage.App || NewPcBrowserExt.IsChild(t))
		{
			return default;
		}
		string wingetId;
		if (t.Options.TryGetValue("wingetId", out var value))
		{
			wingetId = value;
		}
		else
		{
			wingetId = (t.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) ? t.Id.Substring(4) : t.Id);
		}
		return AntivirusLogic.Classify(null, wingetId, t.En + " " + t.Vi, t.SubEn);
	}

	public static List<NewPcTask> AntivirusLast(IReadOnlyList<NewPcTask> order)
	{
		List<NewPcTask> list = order.Where(IsAntivirus).ToList();
		if (list.Count == 0)
		{
			return order.ToList();
		}
		List<NewPcTask> list2 = order.Where((NewPcTask t) => !IsAntivirus(t)).ToList();
		int index = list2.FindLastIndex((NewPcTask t) => !IsRestart(t)) + 1;
		list2.InsertRange(index, list);
		return list2;
	}

	public static int Rank(NewPcTask t)
	{
		return t.Stage switch
		{
			NewPcStage.BitLocker => 0, 
			NewPcStage.WindowsUpdate => WuOn(t) ? 10 : 80, 
			NewPcStage.Runtime => 20, 
			NewPcStage.App => IsAntivirus(t) ? 85 : (NewPcBrowserExt.IsChild(t) ? 35 : 30), 
			NewPcStage.Office => 40, 
			NewPcStage.Battery => 60, 
			_ => IsEarly(t) ? 5 : (t.NeedsRestart ? 90 : 50), 
		};
	}

	public static List<NewPcTask> Auto(IEnumerable<NewPcTask> tasks)
	{
		return tasks.OrderBy(Rank).ThenBy((NewPcTask t) => t.Order).ThenBy((NewPcTask t) => t.Id, StringComparer.Ordinal)
			.ToList();
	}

	public static List<NewPcTask> ApplyCustom(IReadOnlyList<NewPcTask> auto, IReadOnlyList<string> custom)
	{
		if (custom == null || custom.Count == 0)
		{
			return auto.ToList();
		}
		Dictionary<string, int> idx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < custom.Count; i++)
		{
			if (!string.IsNullOrEmpty(custom[i]))
			{
				idx.TryAdd(custom[i], i);
			}
		}
		Queue<NewPcTask> q = new Queue<NewPcTask>(from t in auto
			where idx.ContainsKey(t.Id)
			orderby idx[t.Id]
			select t);
		return auto.Select((NewPcTask t) => (!idx.ContainsKey(t.Id)) ? t : q.Dequeue()).ToList();
	}

	private static string Name(NewPcTask t, bool en)
	{
		if (!en)
		{
			return t.Vi;
		}
		return t.En;
	}

	public static List<(string Vi, string En)> Check(IReadOnlyList<NewPcTask> order, IEnumerable<NewPcRule> rules = null, IEnumerable<NewPcTask> known = null)
	{
		List<(string, string)> list = new List<(string, string)>();
		foreach (Dependency dependency in Dependencies)
		{
			bool flag = false;
			for (int i = 0; i < order.Count; i++)
			{
				if (flag)
				{
					break;
				}
				if (!dependency.Then(order[i]))
				{
					continue;
				}
				for (int j = i + 1; j < order.Count; j++)
				{
					if (dependency.First(order[j]) && order[i] != order[j])
					{
						list.Add(($"{dependency.Vi}: \"{Name(order[j], en: false)}\" đang đứng sau \"{Name(order[i], en: false)}\"", $"{dependency.En}: \"{Name(order[j], en: true)}\" is after \"{Name(order[i], en: true)}\""));
						flag = true;
						break;
					}
				}
			}
		}
		foreach (NewPcRule item in rules ?? Enumerable.Empty<NewPcRule>())
		{
			int num = Pos(item.After);
			if (num < 0)
			{
				(string, string) tuple = Label(item.After);
				list.Add(("Luật: mục \"" + tuple.Item1 + "\" không có trong kế hoạch — luật không chạy", "Rule: \"" + tuple.Item2 + "\" is not in the plan — the rule never runs"));
			}
			else
			{
				if (item.Action == NewPcRuleAction.Stop)
				{
					continue;
				}
				int num2 = Pos(item.Target);
				NewPcTask newPcTask = order[num];
				if (num2 < 0)
				{
					(string, string) tuple2 = Label(item.Target);
					list.Add(($"Luật sau \"{newPcTask.Vi}\": mục \"{tuple2.Item1}\" không có trong kế hoạch", $"Rule after \"{newPcTask.En}\": \"{tuple2.Item2}\" is not in the plan"));
					continue;
				}
				NewPcTask newPcTask2 = order[num2];
				if (num2 == num)
				{
					list.Add(("Luật sau \"" + newPcTask.Vi + "\": mục đích trùng chính nó", "Rule after \"" + newPcTask.En + "\": the target is the same item"));
				}
				else if (num2 < num)
				{
					list.Add((item.Action == NewPcRuleAction.Skip) ? ($"Luật sau \"{newPcTask.Vi}\": \"{newPcTask2.Vi}\" chạy trước nên không bỏ qua được", $"Rule after \"{newPcTask.En}\": \"{newPcTask2.En}\" runs earlier, so it cannot be skipped") : ($"Luật sau \"{newPcTask.Vi}\": \"{newPcTask2.Vi}\" đã chạy trước đó", $"Rule after \"{newPcTask.En}\": \"{newPcTask2.En}\" already runs earlier"));
				}
			}
		}
		return list;
		(string Vi, string En) Label(string id)
		{
			NewPcTask newPcTask3 = known?.FirstOrDefault((NewPcTask k) => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase));
			if (newPcTask3 != null)
			{
				return (Vi: newPcTask3.Vi, En: newPcTask3.En);
			}
			string text = id ?? "";
			if (text.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
			{
				text = text.Substring(4);
			}
			return (Vi: text, En: text);
		}
		int Pos(string id)
		{
			if (id != null)
			{
				return order.ToList().FindIndex((NewPcTask t) => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
			}
			return -1;
		}
	}

	public static List<NewPcTask> Fix(IReadOnlyList<NewPcTask> order)
	{
		List<NewPcTask> left = order.ToList();
		List<NewPcTask> list = new List<NewPcTask>(left.Count);
		while (left.Count > 0)
		{
			NewPcTask item = left.FirstOrDefault((NewPcTask t) => !Blocked(t)) ?? left[0];
			list.Add(item);
			left.Remove(item);
		}
		return list;
		bool Blocked(NewPcTask t)
		{
			return left.Any((NewPcTask o) => o != t && Dependencies.Any((Dependency d) => d.First(o) && d.Then(t) && (!d.First(t) || !d.Then(o))));
		}
	}

	public static (string Vi, string En)? RuleProblem(NewPcRule r, IReadOnlyList<NewPcTask> plan, IEnumerable<NewPcRule> existing)
	{
		List<NewPcRule> source = (existing ?? Enumerable.Empty<NewPcRule>()).Where((NewPcRule x) => x != null).ToList();
		int num = Pos(r?.After);
		if (num < 0)
		{
			return Bi("Chọn mục ở ô \"Sau khi\" (mục có trong kế hoạch).", "Pick an item in the \"After\" box (an item in the plan).");
		}
		NewPcTask newPcTask = plan[num];
		if (r.Action == NewPcRuleAction.Stop)
		{
			if (!source.Any((NewPcRule x) => x.Action == NewPcRuleAction.Stop && Same(x.After, r.After) && x.When == r.When))
			{
				return null;
			}
			return Bi("Luật này đã có trong danh sách.", "This rule is already in the list.");
		}
		int num2 = Pos(r.Target);
		if (num2 < 0)
		{
			return Bi("Chọn mục bị tác động ở ô cuối.", "Pick the affected item in the last box.");
		}
		NewPcTask newPcTask2 = plan[num2];
		if (num2 == num)
		{
			return Bi("Một mục không thể tác động lên chính nó — chọn mục khác ở ô cuối.", "An item cannot act on itself — pick another item in the last box.");
		}
		if (num2 < num)
		{
			return ($"\"{newPcTask2.Vi}\" chạy trước \"{newPcTask.Vi}\" nên luật không có tác dụng — chọn mục xếp sau.", $"\"{newPcTask2.En}\" runs before \"{newPcTask.En}\", so the rule has no effect — pick an item that runs later.");
		}
		if (source.Any((NewPcRule x) => x.Action == r.Action && x.When == r.When && Same(x.After, r.After) && Same(x.Target, r.Target)))
		{
			return Bi("Luật này đã có trong danh sách.", "This rule is already in the list.");
		}
		if (source.Any((NewPcRule x) => x.Action != NewPcRuleAction.Stop && x.Action != r.Action && Same(x.After, r.After) && Same(x.Target, r.Target) && Overlap(x.When, r.When)))
		{
			return ("Mâu thuẫn với luật đã có: cùng lúc vừa \"làm ngay\" vừa \"bỏ qua\" \"" + newPcTask2.Vi + "\".", "Conflicts with an existing rule: \"" + newPcTask2.En + "\" would be both run now and skipped.");
		}
		List<NewPcRule> source2 = source.Where((NewPcRule x) => x.Action != NewPcRuleAction.Stop).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Stack<string> stack = new Stack<string>();
		stack.Push(r.Target);
		while (stack.Count > 0)
		{
			string cur = stack.Pop();
			if (Same(cur, r.After))
			{
				return ($"Tạo vòng lặp: \"{newPcTask2.Vi}\" đã có luật dẫn ngược về \"{newPcTask.Vi}\".", $"Creates a loop: \"{newPcTask2.En}\" already has a rule leading back to \"{newPcTask.En}\".");
			}
			if (!hashSet.Add(cur))
			{
				continue;
			}
			foreach (NewPcRule item in source2.Where((NewPcRule e) => Same(e.After, cur)))
			{
				stack.Push(item.Target);
			}
		}
		return null;
		static bool Overlap(NewPcRuleWhen x, NewPcRuleWhen y)
		{
			if (x != y && x != NewPcRuleWhen.Finished)
			{
				return y == NewPcRuleWhen.Finished;
			}
			return true;
		}
		int Pos(string id)
		{
			if (!string.IsNullOrEmpty(id))
			{
				return plan.ToList().FindIndex((NewPcTask t) => Same(t.Id, id));
			}
			return -1;
		}
		static bool Same(string a, string b)
		{
			return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
		}
	}

	public static bool Matches(NewPcRuleWhen w, NewPcState s)
	{
		bool flag = ((s == NewPcState.Present || (uint)(s - 4) <= 1u) ? true : false);
		bool flag2 = flag;
		flag = (((uint)(s - 6) <= 1u || (uint)(s - 9) <= 1u) ? true : false);
		bool flag3 = flag;
		return w switch
		{
			NewPcRuleWhen.Success => flag2, 
			NewPcRuleWhen.Failed => flag3, 
			_ => flag2 | flag3, 
		};
	}

	public static bool Fire(List<NewPcTask> plan, int done, IDictionary<string, NewPcRuleFired> skip, IEnumerable<NewPcRule> rules, List<NewPcRuleFired> fired = null)
	{
		NewPcTask newPcTask = plan[done];
		int num = done + 1;
		bool result = false;
		foreach (NewPcRule r in rules ?? Enumerable.Empty<NewPcRule>())
		{
			if (!string.Equals(r.After, newPcTask.Id, StringComparison.OrdinalIgnoreCase) || !Matches(r.When, newPcTask.State))
			{
				continue;
			}
			fired?.Add(new NewPcRuleFired(r, newPcTask));
			if (r.Action == NewPcRuleAction.Stop)
			{
				result = true;
				continue;
			}
			int num2 = plan.FindIndex(done + 1, (NewPcTask t) => string.Equals(t.Id, r.Target, StringComparison.OrdinalIgnoreCase));
			if (num2 < 0)
			{
				continue;
			}
			if (r.Action == NewPcRuleAction.Skip)
			{
				skip[plan[num2].Id] = new NewPcRuleFired(r, newPcTask);
				continue;
			}
			skip.Remove(plan[num2].Id);
			if (num2 >= num)
			{
				NewPcTask item = plan[num2];
				plan.RemoveAt(num2);
				plan.Insert(num++, item);
			}
		}
		return result;
	}

	public static (string Vi, string En) WhenText(NewPcRuleWhen w)
	{
		return w switch
		{
			NewPcRuleWhen.Success => Bi("thành công", "succeeds"), 
			NewPcRuleWhen.Failed => Bi("bị lỗi", "fails"), 
			_ => Bi("xong (bất kể kết quả)", "finishes (any result)"), 
		};
	}

	public static (string Vi, string En) ActionText(NewPcRuleAction a)
	{
		return a switch
		{
			NewPcRuleAction.RunNext => Bi("làm ngay mục", "run next"), 
			NewPcRuleAction.Skip => Bi("bỏ qua mục", "skip"), 
			_ => Bi("dừng cả kế hoạch", "stop the whole plan"), 
		};
	}

	public static (string Vi, string En) Describe(NewPcRule r, Func<string, (string Vi, string En)> name)
	{
		(string, string) tuple = name(r.After);
		(string, string) tuple2 = WhenText(r.When);
		(string, string) tuple3 = ActionText(r.Action);
		if (r.Action == NewPcRuleAction.Stop)
		{
			return (Vi: $"Sau khi {tuple.Item1} {tuple2.Item1} → {tuple3.Item1}", En: $"When {tuple.Item2} {tuple2.Item2} → {tuple3.Item2}");
		}
		(string, string) tuple4 = name(r.Target);
		return (Vi: $"Sau khi {tuple.Item1} {tuple2.Item1} → {tuple3.Item1} {tuple4.Item1}", En: $"When {tuple.Item2} {tuple2.Item2} → {tuple3.Item2} {tuple4.Item2}");
	}

	public static (string Vi, string En) RuleReason(NewPcRuleFired f, bool stop)
	{
		(string, string) tuple = WhenText(f.Rule.When);
		if (!stop)
		{
			return (Vi: "bỏ qua theo luật: sau khi " + f.Source.Vi + " " + tuple.Item1, En: "skipped by rule: after " + f.Source.En + " " + tuple.Item2);
		}
		return (Vi: "dừng theo luật: sau khi " + f.Source.Vi + " " + tuple.Item1, En: "stopped by rule: after " + f.Source.En + " " + tuple.Item2);
	}
}
