using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace SysInfoWpf.Services;

public static class UiStallWatch
{
	private sealed class Agg
	{
		public double Ms;

		public int N;

		public string Name;

		public DispatcherOperation Sample;
	}

	private static Thread _th;

	private static volatile string _last = "";

	private static long _lastMarkMs;

	private static volatile bool _starting = true;

	private const long SlowOpMs = 150L;

	private static readonly Stack<(long Ts, long Seq)> _opStart = new Stack<(long, long)>();

	private static long _seq;

	private static readonly FieldInfo OpMethod = typeof(DispatcherOperation).GetField("_method", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo TimerTick = typeof(DispatcherTimer).GetField("Tick", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly Dictionary<object, Agg> _agg = new Dictionary<object, Agg>();

	private static int _gc1;

	private static int _gc2;

	private static TimeSpan _gcPause;

	private static readonly Stack<(long Ts, long Seq)> _inStart = new Stack<(long, long)>();

	private static readonly FieldInfo OpArgs = typeof(DispatcherOperation).GetField("_args", BindingFlags.Instance | BindingFlags.NonPublic);

	public static void Mark(string what)
	{
		_last = what ?? "";
		Interlocked.Exchange(ref _lastMarkMs, Environment.TickCount64);
	}

	public static void StartupDone()
	{
		_starting = false;
	}

	private static void OnOpStarted(object sender, DispatcherHookEventArgs e)
	{
		_opStart.Push((Stopwatch.GetTimestamp(), ++_seq));
	}

	private static void OnOpCompleted(object sender, DispatcherHookEventArgs e)
	{
		if (_opStart.Count == 0)
		{
			return;
		}
		(long, long) tuple = _opStart.Pop();
		if (tuple.Item2 != _seq)
		{
			return;
		}
		double num = (double)(Stopwatch.GetTimestamp() - tuple.Item1) * 1000.0 / (double)Stopwatch.Frequency;
		try
		{
			Accumulate(e.Operation, num);
		}
		catch (Exception)
		{
		}
		long num2 = (long)num;
		if (num2 < 150)
		{
			return;
		}
		try
		{
			Diag.Log("UiSlowOp", (num2 >= 500) ? "Warn" : "Info", "Việc chậm trên luồng giao diện " + num2 + " ms: " + Describe(e.Operation) + " [" + e.Operation.Priority.ToString() + "]");
		}
		catch (Exception)
		{
		}
	}

	private static void Accumulate(DispatcherOperation op, double ms)
	{
		object obj = "?";
		if (OpMethod?.GetValue(op) is Delegate obj2)
		{
			object obj3 = OpArgs?.GetValue(op);
			if (obj3 is DispatcherTimer dispatcherTimer)
			{
				obj = dispatcherTimer;
			}
			else if (obj2.Target is DispatcherTimer dispatcherTimer2)
			{
				obj = dispatcherTimer2;
			}
			else
			{
				obj = ((obj3 is Delegate obj4) ? obj4.Method : obj2.Method);
			}
		}
		if (!_agg.TryGetValue(obj, out var value))
		{
			Dictionary<object, Agg> agg = _agg;
			object key = obj;
			Agg agg2 = new Agg
			{
				Sample = op
			};
			value = agg2;
			agg[key] = agg2;
		}
		value.Ms += ms;
		value.N++;
	}

	private static string GcNote()
	{
		int num = GC.CollectionCount(1);
		int num2 = GC.CollectionCount(2);
		TimeSpan totalPauseDuration = GC.GetTotalPauseDuration();
		return " · GC trong lúc khựng: gen1 +" + (num - _gc1) + ", gen2 +" + (num2 - _gc2) + ", dừng " + (long)(totalPauseDuration - _gcPause).TotalMilliseconds + " ms";
	}

	private static void GcBaseline()
	{
		_gc1 = GC.CollectionCount(1);
		_gc2 = GC.CollectionCount(2);
		_gcPause = GC.GetTotalPauseDuration();
	}

	private static void AccumulateNamed(string name, double ms)
	{
		if (!_agg.TryGetValue(name, out var value))
		{
			Dictionary<object, Agg> agg = _agg;
			Agg agg2 = new Agg
			{
				Name = name
			};
			value = agg2;
			agg[name] = agg2;
		}
		value.Ms += ms;
		value.N++;
	}

	private static void OnProbe(long lateMs)
	{
		try
		{
			if (lateMs > 400 && _agg.Count > 0 && !_starting)
			{
				List<Agg> list = new List<Agg>(_agg.Values);
				list.Sort((Agg x, Agg y) => y.Ms.CompareTo(x.Ms));
				double num = 0.0;
				foreach (Agg item in list)
				{
					num += item.Ms;
				}
				StringBuilder stringBuilder = new StringBuilder();
				for (int num2 = 0; num2 < list.Count && num2 < 5; num2++)
				{
					Agg agg = list[num2];
					if (agg.Ms < 20.0)
					{
						break;
					}
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append("; ");
					}
					stringBuilder.Append(agg.Name ?? Describe(agg.Sample)).Append(" ×").Append(agg.N)
						.Append(" = ")
						.Append((long)agg.Ms)
						.Append(" ms");
				}
				Diag.Log("UiBusy", (lateMs >= 1000) ? "Warn" : "Info", "Khựng " + lateMs + " ms — luồng giao diện bận " + (long)num + " ms cho: " + ((stringBuilder.Length > 0) ? stringBuilder.ToString() : "(không việc nào ≥ 20 ms)") + " · ngoài hàng đợi (tin nhắn Windows…): " + Math.Max(0L, lateMs - (long)num) + " ms" + GcNote());
			}
		}
		catch (Exception)
		{
		}
		_agg.Clear();
		GcBaseline();
	}

	private static string Label(object src)
	{
		if (!(src is FrameworkElement { Name: var text } frameworkElement))
		{
			return "";
		}
		if (string.IsNullOrEmpty(text) && frameworkElement is ContentControl contentControl)
		{
			text = (contentControl.Content as string) ?? (contentControl.Content as TextBlock)?.Text;
		}
		if (string.IsNullOrEmpty(text) && frameworkElement.ToolTip is string text2)
		{
			text = text2;
		}
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		if (text.Length > 40)
		{
			text = text.Substring(0, 40) + "…";
		}
		return " \"" + text + "\"";
	}

	private static void OnPreInput(object sender, PreProcessInputEventArgs e)
	{
		_inStart.Push((Stopwatch.GetTimestamp(), _seq));
	}

	private static void OnPostInput(object sender, ProcessInputEventArgs e)
	{
		if (_inStart.Count == 0)
		{
			return;
		}
		(long, long) tuple = _inStart.Pop();
		if (tuple.Item2 != _seq)
		{
			return;
		}
		double num = (double)(Stopwatch.GetTimestamp() - tuple.Item1) * 1000.0 / (double)Stopwatch.Frequency;
		if (num < 5.0)
		{
			return;
		}
		try
		{
			InputEventArgs input = e.StagingItem.Input;
			string text = "thao tác " + (input.RoutedEvent?.Name ?? input.GetType().Name) + " trên " + (input.Source?.GetType().Name ?? "?") + Label(input.Source);
			AccumulateNamed(text, num);
			if (num >= 150.0)
			{
				Diag.Log("UiSlowOp", (num >= 500.0) ? "Warn" : "Info", "Việc chậm trên luồng giao diện " + (long)num + " ms: " + text + " [Input]");
			}
		}
		catch (Exception)
		{
		}
	}

	private static string Describe(DispatcherOperation op)
	{
		if (!(OpMethod?.GetValue(op) is Delegate obj))
		{
			return "?";
		}
		Type? declaringType = obj.Method.DeclaringType;
		if ((object)declaringType != null && declaringType.FullName?.StartsWith("System.Windows.Media.MediaContext", StringComparison.Ordinal) == true)
		{
			return "WPF dựng bố cục + vẽ (" + obj.Method.Name + ")";
		}
		object obj2 = OpArgs?.GetValue(op);
		if (obj2 is DispatcherTimer t)
		{
			return DescribeTimer(t);
		}
		if (obj.Target is DispatcherTimer t2)
		{
			return DescribeTimer(t2);
		}
		if (obj2 is Delegate d)
		{
			return DescribeDelegate(d);
		}
		return DescribeDelegate(obj);
	}

	private static string DescribeTimer(DispatcherTimer t)
	{
		List<string> list = new List<string>();
		if (TimerTick?.GetValue(t) is Delegate obj)
		{
			Delegate[] invocationList = obj.GetInvocationList();
			foreach (Delegate obj2 in invocationList)
			{
				list.Add(Name(obj2.Method));
			}
		}
		return "DispatcherTimer " + t.Interval.TotalMilliseconds + " ms → " + ((list.Count > 0) ? string.Join(", ", list) : "?");
	}

	private static string DescribeDelegate(Delegate d)
	{
		return DelegateDescriber.Describe(d);
	}

	private static string Name(MethodInfo m)
	{
		return DelegateDescriber.Name(m);
	}

	public static void Start(Dispatcher ui)
	{
		if (_th != null || ui == null)
		{
			return;
		}
		Task.Delay(30000).ContinueWith((Task _) =>
		{
			StartupDone();
		});
		try
		{
			ui.Hooks.OperationStarted += OnOpStarted;
			ui.Hooks.OperationCompleted += OnOpCompleted;
		}
		catch (Exception ex)
		{
			Diag.Silent("UiStallWatch.Hooks", ex);
		}
		try
		{
			ui.BeginInvoke((Action)(() =>
			{
				InputManager.Current.PreProcessInput += OnPreInput;
				InputManager.Current.PostProcessInput += OnPostInput;
			}));
		}
		catch (Exception ex2)
		{
			Diag.Silent("UiStallWatch.Input", ex2);
		}
		_th = new Thread(() =>
		{
			ManualResetEventSlim ack = new ManualResetEventSlim(initialState: false);
			while (!ui.HasShutdownStarted)
			{
				ack.Reset();
				Stopwatch sw = Stopwatch.StartNew();
				try
				{
					ui.BeginInvoke(DispatcherPriority.Input, (Action)(() =>
					{
						OnProbe(sw.ElapsedMilliseconds);
						ack.Set();
					}));
				}
				catch (Exception)
				{
					break;
				}
				if (!ack.Wait(15000))
				{
					Log(15000L);
				}
				else
				{
					long elapsedMilliseconds = sw.ElapsedMilliseconds;
					if (elapsedMilliseconds > 400)
					{
						Log(elapsedMilliseconds);
					}
					Thread.Sleep(250);
				}
			}
		})
		{
			IsBackground = true,
			Name = "UiStallWatch",
			Priority = ThreadPriority.BelowNormal
		};
		_th.Start();
	}

	private static void Log(long ms)
	{
		if (_starting)
		{
			Diag.Log("Perf", "Info", "Khởi động: luồng giao diện dựng + vẽ cửa sổ chính " + ms + " ms (cửa sổ chưa hiện - không phải treo)");
			return;
		}
		long num = Environment.TickCount64 - Interlocked.Read(in _lastMarkMs);
		string text = ((_last.Length > 0 && num < 10000) ? (" - ngay sau thao tác: " + _last) : "");
		Diag.Log("UiStall", (ms >= 1000) ? "Warn" : "Info", "Giao diện bị khựng " + ms + " ms" + text);
	}
}
