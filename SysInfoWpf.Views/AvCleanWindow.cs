using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Views;

internal sealed class AvCleanWindow : Window
{
	private readonly UninstallEntry _entry;

	private readonly AvTool _tool;

	private AvCleanState _st;

	private readonly bool _resume;

	private bool _toolOk;

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private TaskCompletionSource<string> _answer;

	private readonly StackPanel _steps = new StackPanel
	{
		Margin = new Thickness(0.0, 10.0, 0.0, 10.0)
	};

	private readonly TextBlock _msg = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		FontSize = 13.5,
		Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
	};

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 6.0,
		Minimum = 0.0,
		Maximum = 100.0,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
	};

	private readonly WrapPanel _btns = new WrapPanel
	{
		HorizontalAlignment = HorizontalAlignment.Right,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly List<TextBlock> _marks = new List<TextBlock>();

	private static readonly (string Vi, string En)[] StepNames = new (string, string)[8]
	{
		("Tạo điểm khôi phục", "Create a restore point"),
		("Tải công cụ gỡ của hãng và kiểm chữ ký", "Download and verify the vendor removal tool"),
		("Tắt tự bảo vệ của phần mềm (nếu có)", "Turn off the app's self-protection (if any)"),
		("Gỡ cài đặt thường", "Standard uninstall"),
		("Khởi động lại và kiểm tra phần còn sót", "Restart and check what is left"),
		("Chạy công cụ của hãng (nếu còn sót)", "Run the vendor tool (if anything is left)"),
		("Dọn tàn dư", "Clean leftovers"),
		("Kiểm tra Microsoft Defender", "Check Microsoft Defender")
	};

	public AvOutcome Outcome { get; private set; }

	public (string Vi, string En) Message { get; private set; } = (Vi: "Đã huỷ", En: "Cancelled");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string L((string Vi, string En) t)
	{
		return L(t.Vi, t.En);
	}

	public AvCleanWindow(Window owner, string name, string publisher, UninstallEntry entry, DeepTarget snapshot, AvTool tool, AvCleanState state)
	{
		Owner = owner;
		_entry = entry;
		_tool = tool;
		_resume = state != null;
		_st = state ?? new AvCleanState
		{
			Slug = (tool?.Slug ?? ""),
			Name = (name ?? ""),
			Publisher = (publisher ?? ""),
			KeyName = (entry?.KeyName ?? ""),
			KeyRoot = ((entry != null) ? RealDeepReg.RootOf(entry.Hive, entry.View) : ""),
			Dirs = (snapshot?.Dirs?.ToList() ?? new List<string>()),
			Services = (snapshot?.Services?.Select((DeepService s) => s.Name).ToList() ?? new List<string>())
		};
		_toolOk = _st.ToolOk;
		Title = L("Gỡ sạch " + _st.Name, "Clean removal of " + _st.Name);
		Width = 640.0;
		SizeToContent = SizeToContent.Height;
		MinWidth = 520.0;
		ResizeMode = ResizeMode.CanMinimize;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 18.0, 22.0, 18.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = Title,
			FontSize = 18.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		TextBlock textBlock = new TextBlock
		{
			Text = L("Phần mềm diệt virus cần gỡ theo quy trình riêng. CA05 hỏi bạn trước mỗi bước quan trọng và không tự khởi động lại máy.", "Antivirus software needs its own removal steps. CA05 asks before every important step and never restarts the PC by itself."),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		(string, string)[] stepNames = StepNames;
		foreach ((string, string) t in stepNames)
		{
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
			};
			TextBlock textBlock2 = new TextBlock
			{
				Text = "○",
				Width = 22.0,
				FontSize = 13.0
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel2.Children.Add(textBlock2);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = L(t),
				FontSize = 13.0,
				TextWrapping = TextWrapping.Wrap
			});
			_marks.Add(textBlock2);
			_steps.Children.Add(stackPanel2);
		}
		stackPanel.Children.Add(_steps);
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 10.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)_msg,
				(UIElement)_bar,
				(UIElement)_btns
			}
		};
		stackPanel.Children.Add(border);
		Content = stackPanel;
		Closing += (object? _, CancelEventArgs __) =>
		{
			_cts.Cancel();
			_answer?.TrySetResult("cancel");
		};
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			try
			{
				await RunAsync();
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				Diag.Log("Uninstall", "Error", "av clean flow", ex2);
				Outcome = AvOutcome.Failed;
				Message = (Vi: "Lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán", En: "Unexpected error — details were written to the diagnostic log");
				await Ask(L(Message) + ".", ("close", L("Đóng", "Close")));
				Close();
			}
		};
	}

	private void Mark(int step, string glyph, string brush = null)
	{
		TextBlock textBlock = _marks[step];
		textBlock.Text = glyph;
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush ?? "TextBrush");
	}

	private void Running(int s)
	{
		Mark(s, "●", "AccentBrush");
	}

	private void Done(int s)
	{
		Mark(s, "✓", "OkBrush");
	}

	private void Warn(int s)
	{
		Mark(s, "!", "WarnBrush");
	}

	private void Skip(int s)
	{
		Mark(s, "–", "TextMutedBrush");
	}

	private Task<string> Ask(string text, params (string Key, string Label)[] buttons)
	{
		_msg.Text = text;
		_btns.Children.Clear();
		_answer = new TaskCompletionSource<string>();
		for (int i = 0; i < buttons.Length; i++)
		{
			(string, string) tuple = buttons[i];
			string key = tuple.Item1;
			string item = tuple.Item2;
			Button button = new Button
			{
				Content = item,
				Padding = new Thickness(14.0, 5.0, 14.0, 6.0),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, (i == 0) ? "HubBtnMain" : "HubBtnSoft");
			button.Click += (object _, RoutedEventArgs __) =>
			{
				_answer.TrySetResult(key);
			};
			_btns.Children.Add(button);
		}
		return _answer.Task;
	}

	private void Say(string text)
	{
		_msg.Text = text;
		_btns.Children.Clear();
	}

	private string AvExe()
	{
		string text = UninstallLogic.ExeFromIcon(_entry?.DisplayIcon ?? "");
		if (text.Length > 0 && File.Exists(text))
		{
			return text;
		}
		return (from p in AvCleanService.WscProducts()
			select p.Exe).FirstOrDefault(File.Exists) ?? "";
	}

	private async Task RunAsync()
	{
		CancellationToken ct = _cts.Token;
		if (!_resume)
		{
			if (await Ask(L("Gỡ sạch " + _st.Name + ". Máy có thể cần khởi động lại 1–2 lần (CA05 hỏi trước mỗi lần). Hãy lưu công việc đang mở trước khi bắt đầu.", "Clean removal of " + _st.Name + ". The PC may need to restart 1–2 times (CA05 asks every time). Save your open work before starting."), ("go", L("Bắt đầu", "Start")), ("cancel", L("Huỷ", "Cancel"))) != "go")
			{
				Close();
				return;
			}
			Running(0);
			Say(L("Đang tạo điểm khôi phục…", "Creating a restore point…"));
			if (await Task.Run(() => RestorePointNative.Create("CA05 - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " (antivirus)"), ct) == RestorePointNative.Result.Created)
			{
				Done(0);
			}
			else
			{
				Warn(0);
			}
			if (_tool == null)
			{
				Skip(1);
			}
			else
			{
				Running(1);
				Say(L("Đang tải công cụ gỡ của hãng…", "Downloading the vendor removal tool…"));
				_bar.Visibility = Visibility.Visible;
				_bar.Value = 0.0;
				Progress<int> pct = new Progress<int>((int p) =>
				{
					_bar.Value = Math.Clamp(p, 0, 100);
				});
				var (toolVerdict, text, text2) = await AvCleanService.DownloadAsync(_tool, pct, ct);
				_bar.Visibility = Visibility.Collapsed;
				_toolOk = toolVerdict == ToolVerdict.Ok && text.Length > 0;
				_st.ToolOk = _toolOk;
				_st.ToolPath = text;
				if (_toolOk)
				{
					Done(1);
				}
				else
				{
					Warn(1);
					await Ask((text2.Length > 0) ? L("Không tải được công cụ của hãng (" + text2 + "). CA05 vẫn gỡ thường rồi kiểm tra phần còn sót.", "Could not download the vendor tool (" + text2 + "). CA05 still runs the standard uninstall, then checks what is left.") : L("Công cụ của hãng vừa cập nhật (không khớp mã kiểm tra / chữ ký trong danh mục) nên CA05 không chạy nó — chỉ gỡ thường rồi kiểm tra phần còn sót.", "The vendor tool was just updated (it does not match the catalog checksum / signature), so CA05 will not run it — standard uninstall and leftover check only."), ("next", L("Tiếp", "Next")));
				}
			}
			if (AvCleanLogic.HasSelfProtect(_st.Name, _st.Publisher, _tool))
			{
				Running(2);
				string text3 = _tool?.HintVi;
				string vi = ((text3 != null && text3.Length > 0) ? text3 : "Mở phần mềm diệt virus › Cài đặt › tắt Tự bảo vệ (Self-Defense / Tamper Protection), rồi bấm Tiếp.");
				string text4 = _tool?.HintEn;
				string hint = L(vi, (text4 != null && text4.Length > 0) ? text4 : "Open the antivirus › Settings › turn off Self-Defense / Tamper Protection, then click Next.");
				string text5;
				while (true)
				{
					text5 = await Ask(hint, ("next", L("Tiếp", "Next")), ("open", L("Mở " + _st.Name, "Open " + _st.Name)), ("cancel", L("Huỷ", "Cancel")));
					if (!(text5 == "open"))
					{
						break;
					}
					if (!AvCleanService.OpenAv(await Task.Run((Func<string>)AvExe)))
					{
						Say(L("Không tìm thấy tệp chạy của phần mềm — mở nó từ khay hệ thống.", "Could not find the app's program file — open it from the system tray."));
					}
				}
				if (text5 != "next")
				{
					Close();
					return;
				}
				Done(2);
			}
			else
			{
				Skip(2);
			}
			Running(3);
			(string, string, bool)? tuple2 = ((_entry == null) ? (((string, string, bool)?)null) : AvCleanLogic.NormalCommand(_entry.MsiGuid, _entry.Uninstall, _entry.KeyName, Environment.SystemDirectory));
			if (tuple2.HasValue)
			{
				(string, string, bool) valueOrDefault = tuple2.GetValueOrDefault();
				var (exe, _, _) = valueOrDefault;
				if (exe != null)
				{
					string args = valueOrDefault.Item2;
					if (args != null)
					{
						bool item = valueOrDefault.Item3;
						Say(item ? L("Đang gỡ cài đặt…", "Uninstalling…") : L("Trình gỡ của hãng đã mở — làm theo hướng dẫn trong đó (có thể nằm sau cửa sổ này).", "The vendor uninstaller is open — follow its steps (it may be behind this window)."));
						RunResult runResult = await Task.Run(() =>
						{
							string exe2 = exe;
							string args3 = args;
							CancellationToken ct2 = ct;
							bool asUser = _entry.Hive == RegistryHive.CurrentUser;
							return UninstallEngine.Run(exe2, args3, ct2, 1800, default, null, asUser);
						}, ct);
						if (runResult.Stop == RunStop.None)
						{
							Done(3);
						}
						else
						{
							Warn(3);
							Diag.Log("Uninstall", "Warn", "av normal uninstall " + runResult.Stop.ToString() + " " + runResult.ExitCode);
						}
						goto IL_088e;
					}
				}
			}
			Warn(3);
			goto IL_088e;
		}
		for (int num = 0; num < 4; num++)
		{
			Done(num);
		}
		if (_tool != null && _st.ToolPath.Length > 0)
		{
			_toolOk = await Task.Run(() => AvCleanService.StillValid(_tool, _st.ToolPath), ct);
		}
		goto IL_096d;
		IL_088e:
		_st.Stage = AvStage.NormalDone;
		AvCleanService.SaveState(_st);
		goto IL_096d;
		IL_096d:
		Running(4);
		Say(L("Đang kiểm tra phần còn sót…", "Checking what is left…"));
		(bool, int, int, bool, bool) tuple4 = await Task.Run(() => AvCleanService.Residue(_st), ct);
		AvNext avNext = AvCleanLogic.AfterNormal(AvCleanLogic.HasResidue(tuple4.Item1, tuple4.Item2, tuple4.Item3, tuple4.Item4, tuple4.Item5), rebootedSince: AvCleanLogic.RebootedSince(_st.BootUtc, AvCleanService.BootUtc) || _st.Stage >= AvStage.SafeModeArmed, needsReboot: _tool?.NeedsReboot ?? false, toolOk: _toolOk && _tool != null);
		if (avNext == AvNext.AskReboot)
		{
			_st.Stage = AvStage.AwaitReboot;
			AvCleanService.SaveState(_st);
			Outcome = AvOutcome.PendingReboot;
			Message = (Vi: "Cần khởi động lại để hoàn tất — sau đó mở CA05 › Gỡ cài đặt để tiếp tục", En: "Restart needed to finish — then open CA05 › Uninstall to continue");
			if (await Ask(L("Cần khởi động lại máy để hoàn tất. Sau khi khởi động lại, mở CA05 › Gỡ cài đặt — CA05 sẽ hỏi để tiếp tục kiểm tra phần còn sót.", "The PC needs to restart to finish. After restarting, open CA05 › Uninstall — CA05 will offer to continue checking what is left."), ("restart", L("Khởi động lại ngay", "Restart now")), ("later", L("Để sau", "Later"))) == "restart" && AppDialog.Show(this, L("Khởi động lại máy ngay bây giờ? Hãy lưu công việc đang mở.", "Restart the PC now? Save your open work first."), L("Khởi động lại", "Restart"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK)
			{
				AvCleanService.Restart();
			}
			Close();
			return;
		}
		Done(4);
		switch (avNext)
		{
		case AvNext.RunTool:
		{
			Running(5);
			AvToolMode avToolMode = AvCleanLogic.EffectiveMode(_tool);
			string text6 = L(_tool.StepsVi, _tool.StepsEn);
			if (avToolMode == AvToolMode.SafeMode)
			{
				if (await Ask(L("Còn sót. Công cụ ESET phải chạy trong Safe Mode: CA05 đặt máy khởi động vào Safe Mode MỘT lần, công cụ tự chạy, lần khởi động sau tự về chế độ thường. Có BitLocker thì tạm dừng trong 3 lần khởi động.", "Something is left. The ESET tool must run in Safe Mode: CA05 sets the PC to boot into Safe Mode ONCE, the tool runs by itself, and the next boot returns to normal. BitLocker is suspended for 3 restarts if it is on."), ("arm", L("Chuẩn bị Safe Mode", "Prepare Safe Mode")), ("skip", L("Bỏ qua", "Skip"))) == "arm")
				{
					string path = _st.ToolPath;
					var (text7, en) = await Task.Run(() => AvCleanService.ArmSafeMode(_tool, path, _st), ct);
					if (text7.Length <= 0)
					{
						Outcome = AvOutcome.PendingReboot;
						Message = (Vi: "Đã sẵn sàng chạy công cụ ESET trong Safe Mode — khởi động lại để tiếp tục", En: "Ready to run the ESET tool in Safe Mode — restart to continue");
						if (await Ask(L("Đã sẵn sàng. Khởi động lại vào Safe Mode bây giờ? Sau khi về chế độ thường, mở CA05 › Gỡ cài đặt để kiểm tra lần cuối.", "Ready. Restart into Safe Mode now? After returning to normal mode, open CA05 › Uninstall for the final check."), ("restart", L("Khởi động lại ngay", "Restart now")), ("later", L("Để sau", "Later"))) == "restart")
						{
							AvCleanService.Restart();
						}
						Close();
						return;
					}
					Warn(5);
					await Ask(L(text7, en) + ".", ("next", L("Tiếp", "Next")));
				}
				else
				{
					Skip(5);
				}
			}
			else if (await Ask(((text6.Length > 0) ? (text6 + "\n\n") : "") + L("CA05 sẽ mở công cụ gỡ của hãng — làm theo hướng dẫn trong đó (có thể phải nhập mã hiện trên màn hình).", "CA05 will open the vendor removal tool — follow its steps (you may need to type a code shown on screen)."), ("run", L("Mở công cụ", "Open the tool")), ("skip", L("Bỏ qua", "Skip"))) == "run")
			{
				Say(L("Đang chờ công cụ của hãng đóng…", "Waiting for the vendor tool to close…"));
				string path2 = _st.ToolPath;
				string args2 = string.Join(" ", _tool.Args);
				RunResult runResult2 = await Task.Run(() => UninstallEngine.Run(path2, args2, ct), ct);
				_st.Stage = AvStage.ToolDone;
				AvCleanService.SaveState(_st);
				if (runResult2.Stop == RunStop.None)
				{
					Done(5);
				}
				else
				{
					Warn(5);
				}
			}
			else
			{
				Skip(5);
			}
			break;
		}
		case AvNext.ResidueNoTool:
			Warn(5);
			await Ask(L("Vẫn còn sót mà không có công cụ của hãng dùng được. Bước sau sẽ quét tàn dư để bạn chọn xoá.", "Something is still left and no usable vendor tool is available. The next step scans leftovers for you to pick."), ("next", L("Tiếp", "Next")));
			break;
		default:
			Skip(5);
			break;
		}
		Running(6);
		Say(L("Đang quét tàn dư…", "Scanning for leftovers…"));
		DeepTarget target = new DeepTarget
		{
			Name = _st.Name,
			Publisher = _st.Publisher,
			KeyName = _st.KeyName,
			KeyRoot = _st.KeyRoot,
			Dirs = _st.Dirs.ToList(),
			Services = _st.Services.Select((string n) => new DeepService(n, "", Driver: false)).ToList()
		};
		if ((await Task.Run(() => DeepSystem.Scan(target, LeftoverLevel.Moderate), ct)).Count > 0)
		{
			DeepCleanWindow deepCleanWindow = new DeepCleanWindow(this, L("Tàn dư của " + _st.Name, "Leftovers of " + _st.Name), L("Mục in đậm chắc chắn thuộc phần mềm (đã tick sẵn). Xem lại rồi bấm Xoá.", "Bold items surely belong to the app (pre-ticked). Review, then press Delete."), _st.Name, (LeftoverLevel lv) => DeepSystem.Scan(target, lv));
			deepCleanWindow.ShowDialog();
			Message = (Vi: "Đã gỡ sạch · " + deepCleanWindow.Deleted.Text().Vi.ToLowerInvariant(), En: "Removed cleanly · " + deepCleanWindow.Deleted.Text().En.ToLowerInvariant());
		}
		else
		{
			Message = (Vi: "Đã gỡ sạch", En: "Removed cleanly");
		}
		Done(6);
		Running(7);
		Say(L("Đang kiểm tra Microsoft Defender…", "Checking Microsoft Defender…"));
		if (await Task.Run((Func<DefenderState>)AvCleanService.Defender, ct) == DefenderState.On)
		{
			Done(7);
		}
		else
		{
			Warn(7);
			if (await Ask(L("Microsoft Defender chưa chạy bảo vệ thời gian thực. Windows thường tự bật lại sau khi gỡ phần mềm diệt virus khác và khởi động lại; bạn cũng có thể bật trong Windows Security.", "Microsoft Defender real-time protection is not running yet. Windows usually turns it back on after another antivirus is removed and the PC restarts; you can also turn it on in Windows Security."), ("open", L("Mở Windows Security", "Open Windows Security")), ("done", L("Xong", "Done"))) == "open")
			{
				AvCleanService.OpenWindowsSecurity();
			}
		}
		_st.Stage = AvStage.Finished;
		AvCleanService.ClearState();
		Outcome = AvOutcome.Removed;
		await Ask(L(Message) + ".", ("close", L("Đóng", "Close")));
		Close();
	}
}
