using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ExtendDialog : PDialog
{
	private readonly DiskLayout _d;

	private readonly PartInfo _t;

	private readonly ComboBox _src = new ComboBox
	{
		Margin = new Thickness(0.0, 2.0, 0.0, 10.0)
	};

	private readonly Slider _sl = new Slider
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
		IsSnapToTickEnabled = false
	};

	private readonly TextBlock _lMin = new TextBlock
	{
		FontSize = 11.0
	};

	private readonly TextBlock _lMax = new TextBlock
	{
		FontSize = 11.0,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly TextBlock _tNew = new TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.SemiBold,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _sNew = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly List<ExtendSource> _sources;

	private readonly TextBox _amount;

	private bool _syncAmt;

	public ExtendPlan Result;

	private ExtendSource Cur => _src.SelectedItem as ExtendSource;

	private long Take => PartFmt.AlignDown((long)(_sl.Value * 1048576.0));

	public ExtendDialog(Window owner, DiskLayout d, PartInfo target)
		: base(owner, "Mở rộng phân vùng", "OK", 600.0)
	{
		_d = d;
		_t = target;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Subtitle.Text = "Lấy dung lượng từ phân vùng khác hoặc vùng chưa phân vùng trên cùng ổ để mở rộng " + target.Title + ".";
		_sources = OperationPlanner.ExtendSources(d, target);
		StackPanel stackPanel = Card("LẤY DUNG LƯỢNG TỪ");
		_src.Height = 36.0;
		_src.Padding = new Thickness(10.0, 4.0, 8.0, 4.0);
		_src.VerticalContentAlignment = VerticalAlignment.Center;
		_src.FontSize = 13.0;
		_src.Margin = new Thickness(0.0);
		foreach (ExtendSource source in _sources)
		{
			_src.Items.Add(source);
		}
		stackPanel.Children.Add(_src);
		StackPanel stackPanel2 = Card("LẤY BAO NHIÊU");
		stackPanel2.Children.Add(_sl);
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition()
			}
		};
		Grid.SetColumn(_lMax, 1);
		grid.Children.Add(_lMin);
		grid.Children.Add(_lMax);
		TextBlock[] array = new TextBlock[3] { _lMin, _lMax, _sNew };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		}
		_tNew.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel2.Children.Add(grid);
		_amount = PDialog.SizeRow(stackPanel2, new string[1] { "Lấy thêm (GB)" }, (TextBox t, int dir) =>
		{
			_sl.Value = Math.Max(_sl.Minimum, Math.Min(_sl.Maximum, _sl.Value + (double)(dir * 1024)));
		}, (TextBox t) =>
		{
			if (!_syncAmt)
			{
				if (double.TryParse((t.Text ?? "").Replace(',', '.'), NumberStyles.Float, PDialog.Inv, out var result))
				{
					_sl.Value = Math.Max(_sl.Minimum, Math.Min(_sl.Maximum, result * 1024.0));
				}
				else
				{
					ShowValues();
				}
			}
		})[0];
		StackPanel element = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)_tNew,
				(UIElement)_sNew
			}
		};
		stackPanel2.Children.Add(element);
		_src.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Reset();
		};
		_sl.ValueChanged += (object s, RoutedPropertyChangedEventArgs<double> e) =>
		{
			ShowValues();
		};
		if (_sources.Count > 0)
		{
			_src.SelectedIndex = 0;
			return;
		}
		Text(PDialog.L("Không có nguồn nào lấy được dung lượng (không có vùng trống / phân vùng dữ liệu dư phía sau, hoặc bị phân vùng không dời được chắn).", "No source can provide space (no free space / spare data partition after it, or blocked by a partition that cannot be moved)."), 12.0, bold: false, "ErrBrush");
		Ok.IsEnabled = false;
	}

	private void Reset()
	{
		ExtendSource cur = Cur;
		if (cur != null)
		{
			_sl.Minimum = 0.0;
			_sl.Maximum = (double)cur.Max / 1048576.0;
			_sl.Value = ((cur.PartitionNumber > 0) ? 0.0 : _sl.Maximum);
			_sl.SmallChange = 1024.0;
			_sl.LargeChange = 10240.0;
			_lMin.Text = "0 MB";
			_lMax.Text = PartFmt.Size(cur.Max);
			ShowValues();
		}
	}

	private void ShowValues()
	{
		ExtendSource cur = Cur;
		if (cur != null)
		{
			long take = Take;
			if (_amount != null)
			{
				_syncAmt = true;
				_amount.Text = ((double)take / 1073741824.0).ToString("0.00", PDialog.Inv);
				_syncAmt = false;
			}
			_tNew.Text = _t.Title + ": " + PartFmt.Size(_t.Size) + " → " + PartFmt.Size(_t.Size + take);
			_sNew.Text = ((cur.PartitionNumber > 0) ? ("Nguồn " + cur.Label.Split('(')[0].Trim() + ": ") : "Vùng chưa phân vùng: ") + PartFmt.Size(cur.SourceSize) + " → " + PartFmt.Size(cur.SourceSize - take);
			Ok.IsEnabled = take >= 1048576;
		}
	}

	protected override bool Validate()
	{
		ExtendSource cur = Cur;
		long take = Take;
		if (cur == null || take < 1048576)
		{
			PMsg.Info(this, "Hãy kéo thanh trượt để chọn lượng dung lượng cần lấy.", Title);
			return false;
		}
		Result = OperationPlanner.PlanExtend(_d, _t, take, cur.PartitionNumber, (cur.PartitionNumber > 0) ? (-1) : cur.GapOffset);
		if (!Result.Feasible)
		{
			PMsg.Info(this, Result.Reason, Title);
			return false;
		}
		List<string> list = OperationPlanner.Validate(new DiskLayout[1] { _d }, Result.Ops);
		if (list.Count > 0)
		{
			PMsg.Info(this, string.Join("\n", list), Title);
			return false;
		}
		return true;
	}
}
