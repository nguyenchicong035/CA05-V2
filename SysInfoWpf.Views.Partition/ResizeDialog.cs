using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ResizeDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly bool _split;

	private readonly long _before;

	private readonly ResizeBar _bar = new ResizeBar
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
		HorizontalAlignment = HorizontalAlignment.Stretch
	};

	private readonly TextBox _bBefore;

	private readonly TextBox _bSize;

	private readonly TextBox _bAfter;

	private readonly ComboBox _unit = PDialog.UnitPicker();

	private readonly TextBlock _info = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private ComboBox _letter;

	private TextBox _label;

	private ComboBox _splitFs;

	private ComboBox _splitCluster;

	private long _min;

	private long _max;

	private long _winMin;

	private bool _sync;

	private CheckBox _shadows;

	private NativeDisk.ShrinkAnalysis _ana;

	private readonly TextBlock _anaText = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	public PartitionOperation Result;

	public bool VirtualPartition;

	public List<PartitionOperation> ResultOps = new List<PartitionOperation>();

	private readonly DiskLayout _disk;

	private readonly bool _movable;

	private double Unit
	{
		get
		{
			if (_unit.SelectedIndex != 1)
			{
				if (_unit.SelectedIndex != 2)
				{
					return 1073741824.0;
				}
				return 1099511627776.0;
			}
			return 1048576.0;
		}
	}

	public ResizeDialog(Window owner, PartInfo p, long gapBefore, long gapAfter, bool split, List<char> letters, Func<Task<(long Min, long Max)>> limits, DiskLayout disk = null, bool movable = false)
		: base(owner, split ? "Chia phân vùng" : "Di chuyển / Đổi kích thước phân vùng", "OK", 620.0)
	{
		ResizeDialog resizeDialog = this;
		_p = p;
		_split = split;
		_before = gapBefore;
		_disk = disk;
		_movable = movable && !split;
		Subtitle.Text = (split ? "Kéo vạch chia (hoặc nhập số) để chia phân vùng đang chọn thành 2 phân vùng." : "Kéo mép trái / phải để đổi kích thước, hoặc kéo giữ thân phân vùng để di chuyển vị trí.");
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		StackPanel stackPanel = Card(split ? "KÍCH THƯỚC PHÂN VÙNG" : "KÍCH THƯỚC VÀ VỊ TRÍ", _unit);
		_bar.Split = split;
		_bar.Busy = true;
		_bar.Used = Math.Max(0L, p.UsedBytes);
		_bar.Range = (split ? p.Size : (Math.Max(0L, gapBefore) + p.Size + Math.Max(0L, gapAfter)));
		_bar.Before = (split ? 0 : Math.Max(0L, gapBefore));
		_bar.Size = (split ? (p.Size / 2) : p.Size);
		_bar.LeftLocked = !_movable;
		stackPanel.Children.Add(_bar);
		if (split)
		{
			TextBox[] array = PDialog.SizeRow(stackPanel, new string[2] { "Phân vùng gốc", "Phân vùng mới" }, Nudge, FromBox);
			_bSize = array[0];
			_bAfter = array[1];
		}
		else
		{
			TextBox[] array2 = PDialog.SizeRow(stackPanel, new string[3] { "Trống phía trước", "Kích thước", "Trống phía sau" }, Nudge, FromBox);
			_bBefore = array2[0];
			_bSize = array2[1];
			_bAfter = array2[2];
			if (!_movable && (_bBefore.Parent as FrameworkElement)?.Parent is FrameworkElement frameworkElement)
			{
				frameworkElement.IsEnabled = false;
			}
			_bBefore.ToolTip = (_movable ? "Vùng trống phía trước: tăng = thu nhỏ từ trái / dời phân vùng sang phải (bộ máy dời khối, giữ nguyên dữ liệu)" : "Phân vùng này (ổ Windows / khởi động / hệ thống) không dời được khi Windows đang chạy - CA05 dời ở chế độ khởi động lại khi cần.");
		}
		_info.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stackPanel.Children.Add(_info);
		stackPanel.Children.Add(_anaText);
		if (split)
		{
			Grid g = PDialog.Form(Card("PHÂN VÙNG MỚI"));
			_label = PDialog.FieldText(g, 0, 0, PDialog.L("Tên phân vùng", "Partition label"), "Data");
			_letter = PDialog.Field(g, 0, 2, "Ký tự ổ", ((IEnumerable<char>)letters).Select((Func<char, object>)((char c) => c + ":")));
			_splitFs = PDialog.Field(g, 1, 0, "Hệ thống tệp", new object[3] { "NTFS", "exFAT", "FAT32" });
			_splitCluster = PDialog.Field(g, 1, 2, "Cỡ cluster", new object[11]
			{
				"Mặc định", "4 KB", "8 KB", "16 KB", "32 KB", "64 KB", "128 KB", "256 KB", "512 KB", "1024 KB",
				"2048 KB"
			});
		}
		_shadows = new CheckBox
		{
			Content = new TextBlock
			{
				Text = "Nếu tệp hệ thống chặn thu nhỏ: cho phép xóa điểm khôi phục (shadow copy) của riêng ổ này + tạm tắt ngủ đông (tự bật lại)",
				TextWrapping = TextWrapping.Wrap
			},
			IsChecked = false,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		_shadows.SetResourceReference(Control.ForegroundProperty, "WarnBrush");
		_shadows.ToolTip = "Mặc định TẮT. Xóa shadow copy có thể xóa điểm khôi phục của Windows; chỉ bật sau khi đã sao lưu dữ liệu.";
		Body.Children.Add(_shadows);
		_info.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_info.Text = "Đang tính giới hạn Windows cho phép (tệp không dời được như pagefile, hiberfil)...";
		Ok.IsEnabled = false;
		_bar.ValueChanged += (long v) =>
		{
			resizeDialog.Sync(fromBar: true);
			resizeDialog._shadows.Visibility = ((!resizeDialog._split && v >= resizeDialog._p.Size) ? Visibility.Collapsed : Visibility.Visible);
		};
		_unit.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			resizeDialog.Sync(fromBar: false);
		};
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			_ = 1;
			try
			{
				long item = (await limits()).Item1;
				long num = Math.Max(0L, p.UsedBytes);
				resizeDialog._winMin = item;
				resizeDialog._min = Math.Max(1073741824L, PartFmt.AlignUp((long)((double)num / 0.9)));
				resizeDialog._max = (split ? PartFmt.AlignDown(p.Size - 1073741824) : resizeDialog._bar.Range);
				bool flag = p.FileSystem == "FAT32" && p.Letter != '\0';
				if (!split && !resizeDialog.VirtualPartition && ((p.FileSystem != "NTFS" && !flag) || p.Kind == PartKind.Recovery))
				{
					resizeDialog._min = (resizeDialog._max = p.Size);
					resizeDialog._bar.SizeLocked = true;
				}
				if (!split && p.Kind == PartKind.Recovery)
				{
					resizeDialog._min = Math.Min(resizeDialog._min, p.Size);
				}
				resizeDialog._bar.Min = resizeDialog._min;
				resizeDialog._bar.Max = resizeDialog._max;
				resizeDialog._bar.Busy = false;
				if (!split && resizeDialog._max <= resizeDialog._min && resizeDialog._movable && Math.Max(0L, gapBefore) + Math.Max(0L, gapAfter) > 0)
				{
					resizeDialog._min = (resizeDialog._max = p.Size);
					resizeDialog._bar.SizeLocked = true;
					resizeDialog._bar.Min = resizeDialog._min;
					resizeDialog._bar.Max = resizeDialog._max;
				}
				if (resizeDialog._max <= resizeDialog._min && (!resizeDialog._bar.SizeLocked || !resizeDialog._movable))
				{
					resizeDialog._info.Text = (split ? ("Không chia được: không đủ chỗ trống để tách ít nhất 1 GB mà vẫn giữ 10 % trống an toàn (đang dùng " + PartFmt.Size(num) + ").") : "Không đổi được: không có vùng trống liền phía sau và đã ở mức nhỏ nhất Windows cho phép.");
					resizeDialog._bar.SetValue(resizeDialog._bar.Size, raise: false);
				}
				else
				{
					if (split)
					{
						resizeDialog._bar.SetValue(Math.Max(resizeDialog._min, Math.Min(resizeDialog._max, p.Size / 2)), raise: false);
					}
					else
					{
						resizeDialog._bar.Size = p.Size;
						resizeDialog._bar.Before = Math.Max(0L, gapBefore);
						resizeDialog._bar.InvalidateVisual();
					}
					resizeDialog._info.Text = "Đã dùng " + PartFmt.Size(num) + " · nhỏ nhất " + PartFmt.Size(resizeDialog._min) + " (giữ ≥ 10 % trống) · lớn nhất " + PartFmt.Size(resizeDialog._max) + ((item > resizeDialog._min) ? ("\nWindows hiện cho thu nhỏ ngay tới " + PartFmt.Size(item) + ". Chọn nhỏ hơn mức này: khi Áp dụng, phần mềm tự dồn dữ liệu về đầu ổ (defrag của Windows) rồi mới thu nhỏ - lâu hơn, an toàn.") : "");
					resizeDialog.Ok.IsEnabled = true;
					resizeDialog.Sync(fromBar: true);
					resizeDialog._bar.Focus();
					if (!resizeDialog._bar.SizeLocked && p.Letter != '\0' && p.FileSystem == "NTFS" && p.PartitionNumber > 0 && !p.Simulated)
					{
						resizeDialog._anaText.Text = "⏳ Đang phân tích vị trí dữ liệu trên " + p.Letter + ":…";
						char L = p.Letter;
						NativeDisk.ShrinkAnalysis ana = await Task.Run(() => NativeDisk.AnalyzeShrink(L));
						resizeDialog._ana = ana;
						resizeDialog.UpdateAnalysis();
					}
				}
			}
			catch (Exception ex)
			{
				resizeDialog._info.Text = PDialog.L("Không tính được giới hạn: ", "Could not calculate the limits: ") + Diag.UserReason(ex);
				resizeDialog._bar.Busy = false;
				resizeDialog._bar.InvalidateVisual();
			}
		};
	}

	private string Fmt(long b)
	{
		double reference = (double)b / Unit;
		string text;
		if (_unit.SelectedIndex == 1)
		{
			text = "0";
		}
		else
		{
			text = ((_unit.SelectedIndex == 2) ? "0.000" : "0.00");
		}
		return reference.ToString(text, PDialog.Inv);
	}

	private TextBox NumRow(StackPanel host, string label, bool editable)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(190.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(160.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(26.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBox t = new TextBox
		{
			Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
			IsEnabled = editable,
			VerticalContentAlignment = VerticalAlignment.Center
		};
		t.GotKeyboardFocus += (object s, KeyboardFocusChangedEventArgs e) =>
		{
			t.SelectAll();
		};
		t.PreviewMouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (!t.IsKeyboardFocusWithin)
			{
				e.Handled = true;
				t.Focus();
			}
		};
		RepeatButton repeatButton = new RepeatButton
		{
			Content = "▲",
			FontSize = 7.0,
			Padding = new Thickness(0.0),
			IsEnabled = editable,
			Interval = 60
		};
		RepeatButton repeatButton2 = new RepeatButton
		{
			Content = "▼",
			FontSize = 7.0,
			Padding = new Thickness(0.0),
			IsEnabled = editable,
			Interval = 60
		};
		UniformGrid element = new UniformGrid
		{
			Rows = 2,
			Margin = new Thickness(2.0, 0.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)repeatButton,
				(UIElement)repeatButton2
			}
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = "",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
		};
		Grid.SetColumn(t, 1);
		Grid.SetColumn(element, 2);
		grid.Children.Add(textBlock);
		grid.Children.Add(t);
		grid.Children.Add(element);
		if (host.Children.OfType<Grid>().Count() == 0)
		{
			Grid.SetColumn(_unit, 3);
			grid.Children.Add(_unit);
		}
		else
		{
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			Grid.SetColumn(textBlock2, 3);
			grid.Children.Add(textBlock2);
		}
		host.Children.Add(grid);
		if (editable)
		{
			t.LostFocus += (object s, RoutedEventArgs e) =>
			{
				FromBox(t);
			};
			t.KeyDown += (object s, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return)
				{
					FromBox(t);
				}
			};
			repeatButton.Click += (object s, RoutedEventArgs e) =>
			{
				Nudge(t, 1);
			};
			repeatButton2.Click += (object s, RoutedEventArgs e) =>
			{
				Nudge(t, -1);
			};
		}
		return t;
	}

	private void Nudge(TextBox t, int dir)
	{
		long num = ((_unit.SelectedIndex == 1) ? 268435456 : 1073741824);
		if (_split)
		{
			if (t == _bSize)
			{
				_bar.SetValue(_bar.Size + dir * num, raise: true);
			}
			else
			{
				_bar.SetValue(_bar.Size - dir * num, raise: true);
			}
		}
		else if (t == _bSize)
		{
			_bar.Set(_bar.Before, _bar.Size + dir * num, raise: true);
		}
		else if (t == _bAfter)
		{
			_bar.Set(_bar.Before, _bar.Size - dir * num, raise: true);
		}
		else if (t == _bBefore)
		{
			_bar.Set(_bar.Before + dir * num, _bar.Size, raise: true);
		}
	}

	private void FromBox(TextBox t)
	{
		if (_sync || _bar.Busy || (t.Tag is string text && text == (t.Text ?? "").Trim()))
		{
			return;
		}
		if (!double.TryParse((t.Text ?? "").Replace(',', '.'), NumberStyles.Float, PDialog.Inv, out var result))
		{
			Sync(fromBar: true);
			return;
		}
		long num = PartFmt.AlignDown((long)(result * Unit));
		if (_split)
		{
			if (t == _bSize)
			{
				_bar.SetValue(num, raise: true);
			}
			else if (t == _bAfter)
			{
				_bar.SetValue(_bar.Range - num, raise: true);
			}
		}
		else if (t == _bSize)
		{
			_bar.Set(_bar.Before, num, raise: true);
		}
		else if (t == _bAfter)
		{
			_bar.Set(_bar.Before, _bar.Range - _bar.Before - num, raise: true);
		}
		else if (t == _bBefore)
		{
			_bar.Set(num, _bar.Size, raise: true);
		}
		Sync(fromBar: true);
	}

	private void Sync(bool fromBar)
	{
		if (_sync)
		{
			return;
		}
		_sync = true;
		try
		{
			object obj;
			if (_bBefore != null)
			{
				TextBox bBefore = _bBefore;
				obj = (_bBefore.Tag = Fmt(_bar.Before));
				bBefore.Text = (string)obj;
			}
			TextBox bSize = _bSize;
			obj = (_bSize.Tag = Fmt(_bar.Size));
			bSize.Text = (string)obj;
			TextBox bAfter = _bAfter;
			obj = (_bAfter.Tag = Fmt(_split ? Math.Max(0L, _bar.Range - _bar.Size) : _bar.After));
			bAfter.Text = (string)obj;
		}
		finally
		{
			_sync = false;
		}
		UpdateAnalysis();
	}

	private void UpdateAnalysis()
	{
		NativeDisk.ShrinkAnalysis ana = _ana;
		if (ana == null)
		{
			if (_anaText.Text.StartsWith("⏳"))
			{
				_anaText.Text = "";
			}
			return;
		}
		long size = _bar.Size;
		if (!_split && size >= _p.Size)
		{
			_anaText.Text = "";
			return;
		}
		string text = PartFmt.Size(ana.InstantMin);
		string obj = ((ana.SoftMin > 0) ? (" · " + ana.SoftBlocker + " chặn ở " + PartFmt.Size(ana.SoftMin)) : "");
		string? text2;
		if (ana.HardMin > 2097152)
		{
			text2 = " · ⛔ không nhỏ hơn " + PartFmt.Size(ana.HardMin) + " (" + ana.HardBlocker + ")";
		}
		else
		{
			text2 = ((ana.HardMin < 0) ? "" : " · không có tệp cấm dời");
		}
		string text3 = "⚡ Tức thì tới " + text + obj + text2;
		string text4;
		if (size >= ana.InstantMin)
		{
			text4 = "✅ Kích thước này: thu nhỏ TỨC THÌ (không phải dời dữ liệu).";
			_anaText.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
		}
		else if (ana.HardMin > 0 && size < ana.HardMin)
		{
			text4 = "⛔ Kích thước này nhỏ hơn mức " + ana.HardBlocker + " cho phép khi Windows đang chạy" + ((_p.IsBoot || _p.Kind == PartKind.Os || _ana.HardBlocker.StartsWith("pagefile")) ? " - CA05 sẽ thu nhỏ ở chế độ KHỞI ĐỘNG LẠI (trước khi Windows chạy, như MiniTool): lúc đó pagefile / tệp hệ thống không bị khóa." : ".");
			_anaText.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
		}
		else if (ana.SoftMin > 0 && size < ana.SoftMin)
		{
			text4 = "⏳ Kích thước này: phải dời dữ liệu + " + (ana.SoftBlocker.StartsWith("hiber") ? "tạm tắt ngủ đông" : "xóa điểm khôi phục") + " (ô tick bên dưới).";
			_anaText.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		}
		else
		{
			text4 = "⏳ Kích thước này: phải dời dữ liệu ở phần bị cắt trước (" + PartFmt.Size(Math.Max(0L, ana.InstantMin - size)) + " cuối ổ) - lâu hơn, vẫn an toàn.";
			_anaText.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		}
		_anaText.Text = text3 + "\n" + text4;
	}

	protected override bool Validate()
	{
		long size = _bar.Size;
		if (_ana != null && _ana.HardMin > 0 && size < _ana.HardMin && !_bar.Busy && !PMsg.Ask(this, "Kích thước " + PartFmt.Size(size) + " nhỏ hơn mức Windows cho phép khi đang chạy (" + PartFmt.Size(_ana.HardMin) + ", do " + _ana.HardBlocker + ").\n\n" + ((_ana.HardBlocker.StartsWith("pagefile") || _p.IsBoot || _p.Kind == PartKind.Os) ? "Khi Áp dụng, CA05 sẽ khởi động lại máy và thu nhỏ ở màn hình đen TRƯỚC khi Windows chạy (như MiniTool) - lúc đó pagefile / hiberfil / tệp hệ thống chưa bị khóa nên dời được.\n\n" : "Thao tác có thể không thực hiện được.\n\n") + "Vẫn dùng kích thước này?", Title))
		{
			return false;
		}
		if (_bar.Busy || size < _min || size > _max)
		{
			PMsg.Info(this, "Kích thước phải trong khoảng " + PartFmt.Size(_min) + " - " + PartFmt.Size(_max) + ".", Title);
			return false;
		}
		bool flag = _shadows.IsChecked == true && size < _p.Size;
		if (flag && !PMsg.Ask(this, "CẢNH BÁO: thao tác này có thể XÓA điểm khôi phục / bản sao lưu VSS của ổ " + _p.Letter + ":.\n\nBạn đã sao lưu dữ liệu quan trọng và thực sự muốn cho phép xóa điểm khôi phục nếu Windows không thể thu nhỏ ổ?", "Xác nhận xóa điểm khôi phục", warning: true))
		{
			return false;
		}
		if (!_split)
		{
			long num = _p.Offset - _before + _bar.Before;
			if (size == _p.Size && num == _p.Offset)
			{
				PMsg.Info(this, "Chưa thay đổi kích thước / vị trí.", Title);
				return false;
			}
			if (VirtualPartition)
			{
				Result = new PartitionOperation
				{
					Kind = OpKind.Create,
					DiskNumber = _p.DiskNumber,
					CreateOffset = PartFmt.AlignUp(num),
					NewSize = PartFmt.AlignDown(size),
					CreateSize = PartFmt.AlignDown(size)
				};
				return true;
			}
			if (_bar.Borrowed > 0)
			{
				if (num != _p.Offset)
				{
					PMsg.Info(this, "Khi lấy thêm dung lượng từ phân vùng bên phải, hãy giữ nguyên vị trí bắt đầu (không kéo mép trái / thân cùng lúc).", Title);
					return false;
				}
				ExtendPlan extendPlan = OperationPlanner.PlanExtend(_disk, _p, size - _p.Size);
				if (!extendPlan.Feasible)
				{
					PMsg.Info(this, extendPlan.Reason, Title);
					return false;
				}
				if (!PMsg.Ask(this, "Kế hoạch: " + extendPlan.Summary + "\n\n" + string.Join("\n", extendPlan.Steps.Select((string x, int k) => k + 1 + ". " + x)) + "\n\nThêm vào hàng đợi?", Title))
				{
					return false;
				}
				ResultOps = extendPlan.Ops;
				foreach (PartitionOperation resultOp in ResultOps)
				{
					if (resultOp.Kind == OpKind.Resize && resultOp.NewSize < resultOp.OldSize)
					{
						resultOp.AllowDeleteShadows = flag;
					}
				}
				Result = ResultOps.LastOrDefault();
				return true;
			}
			if (_p.Kind == PartKind.Recovery && !PMsg.Ask(this, "Di chuyển phân vùng Recovery có thể ảnh hưởng Windows RE (môi trường khôi phục). Phần mềm sẽ kiểm tra và bật lại Windows RE sau khi dời.\nBạn có chắc chắn không?", "Di chuyển Recovery", warning: true))
			{
				return false;
			}
			try
			{
				ResultOps = OperationPlanner.CompileResizeMove(_disk, _p, num, size, _winMin);
				foreach (PartitionOperation resultOp2 in ResultOps)
				{
					if (resultOp2.Kind == OpKind.Resize && resultOp2.NewSize < resultOp2.OldSize)
					{
						resultOp2.AllowDeleteShadows = flag;
					}
				}
			}
			catch (Exception ex)
			{
				PMsg.Info(this, ex.Message, Title);
				return false;
			}
			Result = ResultOps.LastOrDefault();
			return ResultOps.Count > 0;
		}
		Result = new PartitionOperation
		{
			Kind = ((!_split) ? OpKind.Resize : OpKind.Split),
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldSize = _p.Size,
			NewSize = size,
			OldLetter = _p.Letter,
			Consolidate = true,
			AllowDeleteShadows = flag
		};
		if (_split)
		{
			Result.CreateOffset = PartFmt.AlignUp(_p.Offset + size);
			Result.CreateSize = PartFmt.AlignDown(_p.Offset + _p.Size - Result.CreateOffset);
			Result.NewLetter = ((_letter.SelectedItem as string) ?? "\0")[0];
			Result.Label = DiskPartitionManagerService.CleanLabel(_label.Text);
			Result.FileSystem = (_splitFs?.SelectedItem as string) ?? "NTFS";
			string text = (_splitCluster?.SelectedItem as string) ?? "";
			Result.ClusterSize = ((text.EndsWith(" KB", StringComparison.Ordinal) && int.TryParse(text.Split(' ')[0], out var result)) ? (result * 1024) : 0);
			if (Result.FileSystem == "FAT32" && Result.ClusterSize > 65536)
			{
				PMsg.Info(this, "FAT32 chỉ hỗ trợ cỡ cluster tới 64 KB.", Title);
				return false;
			}
			string value = ((Result.NewLetter != '\0') ? (Result.NewLetter + ": ") : "");
			string value2 = PartFmt.Size(size);
			string value3 = PartFmt.Size(Result.CreateSize);
			Result.Description = PDialog.L($"Chia {_p.Title}: giữ {value2}, tạo ổ {value}{value3}", $"Split {_p.Title}: keep {value2}, create drive {value}{value3}");
		}
		else
		{
			Result.Description = ((size < _p.Size) ? PDialog.L($"Thu nhỏ {_p.Title}: {PartFmt.Size(_p.Size)} → {PartFmt.Size(size)}", $"Shrink {_p.Title}: {PartFmt.Size(_p.Size)} → {PartFmt.Size(size)}") : PDialog.L($"Mở rộng {_p.Title}: {PartFmt.Size(_p.Size)} → {PartFmt.Size(size)}", $"Extend {_p.Title}: {PartFmt.Size(_p.Size)} → {PartFmt.Size(size)}"));
		}
		return true;
	}
}
