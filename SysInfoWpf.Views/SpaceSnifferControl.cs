using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualBasic.FileIO;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class SpaceSnifferControl : FrameworkElement
{
	private sealed class LayoutBox
	{
		public Rect Bounds;

		public StorageToolsService.SpaceNode Node;

		public int Depth;

		public bool IsContainer;
	}

	private sealed class ParsedFilter
	{
		public long MinBytes;

		public long MaxBytes = long.MaxValue;

		public readonly List<string> Extensions = new List<string>();

		public readonly List<string> Keywords = new List<string>();

		public bool IsEmpty
		{
			get
			{
				if (MinBytes <= 0 && MaxBytes == long.MaxValue && Extensions.Count == 0)
				{
					return Keywords.Count == 0;
				}
				return false;
			}
		}
	}

	private StorageToolsService.SpaceNode _rootNode;

	private StorageToolsService.SpaceNode _viewNode;

	private readonly Stack<StorageToolsService.SpaceNode> _backStack = new Stack<StorageToolsService.SpaceNode>();

	private readonly Stack<StorageToolsService.SpaceNode> _forwardStack = new Stack<StorageToolsService.SpaceNode>();

	private readonly List<LayoutBox> _hitBoxes = new List<LayoutBox>();

	private LayoutBox _hoveredBox;

	private StorageToolsService.SpaceNode _selectedNode;

	private readonly ToolTip _tip;

	private int _maxDepth = 3;

	private bool _colorByType = true;

	private string _filterText = "";

	private static readonly Brush[] FolderFillModern = new Brush[5]
	{
		Freeze(new SolidColorBrush(Color.FromRgb(236, 241, 248))),
		Freeze(new SolidColorBrush(Color.FromRgb(224, 232, 244))),
		Freeze(new SolidColorBrush(Color.FromRgb(212, 223, 238))),
		Freeze(new SolidColorBrush(Color.FromRgb(200, 214, 232))),
		Freeze(new SolidColorBrush(Color.FromRgb(189, 205, 226)))
	};

	private static readonly Brush[] FolderHeaderModern = new Brush[5]
	{
		Freeze(new SolidColorBrush(Color.FromRgb(216, 226, 239))),
		Freeze(new SolidColorBrush(Color.FromRgb(202, 215, 232))),
		Freeze(new SolidColorBrush(Color.FromRgb(188, 204, 225))),
		Freeze(new SolidColorBrush(Color.FromRgb(175, 193, 218))),
		Freeze(new SolidColorBrush(Color.FromRgb(162, 182, 210)))
	};

	private static readonly Brush[] FolderFillClassic = new Brush[5]
	{
		Freeze(new SolidColorBrush(Color.FromRgb(222, 182, 128))),
		Freeze(new SolidColorBrush(Color.FromRgb(208, 165, 108))),
		Freeze(new SolidColorBrush(Color.FromRgb(194, 149, 90))),
		Freeze(new SolidColorBrush(Color.FromRgb(180, 134, 74))),
		Freeze(new SolidColorBrush(Color.FromRgb(166, 120, 62)))
	};

	private static readonly Brush[] FolderHeaderClassic = new Brush[5]
	{
		Freeze(new SolidColorBrush(Color.FromRgb(206, 162, 104))),
		Freeze(new SolidColorBrush(Color.FromRgb(192, 146, 86))),
		Freeze(new SolidColorBrush(Color.FromRgb(178, 131, 72))),
		Freeze(new SolidColorBrush(Color.FromRgb(164, 117, 58))),
		Freeze(new SolidColorBrush(Color.FromRgb(150, 104, 48)))
	};

	private static readonly Pen FolderBorderModernPen = FreezePen(Color.FromRgb(148, 163, 184), 1.0);

	private static readonly Pen FolderBorderClassicPen = FreezePen(Color.FromRgb(110, 78, 38), 1.0);

	private static readonly Pen InnerHighlightPen = FreezePen(Color.FromArgb(120, byte.MaxValue, byte.MaxValue, byte.MaxValue), 1.0);

	private static readonly Brush FileBlueBrush = Freeze(new SolidColorBrush(Color.FromRgb(125, 179, 232)));

	private static readonly Brush FileSmallGroupBrush = Freeze(new SolidColorBrush(Color.FromRgb(165, 196, 230)));

	private static readonly Pen FileBorderPen = FreezePen(Color.FromRgb(71, 114, 163), 1.0);

	private static readonly Brush TypeVideoBrush = Freeze(new SolidColorBrush(Color.FromRgb(96, 165, 250)));

	private static readonly Brush TypeArchiveBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 176, 64)));

	private static readonly Brush TypeExeBrush = Freeze(new SolidColorBrush(Color.FromRgb(167, 139, 250)));

	private static readonly Brush TypeDocBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 210, 149)));

	private static readonly Brush TypeImageBrush = Freeze(new SolidColorBrush(Color.FromRgb(244, 130, 188)));

	private static readonly Brush TypeAudioBrush = Freeze(new SolidColorBrush(Color.FromRgb(56, 206, 212)));

	private static readonly Brush FreeSpaceFill = Freeze(new SolidColorBrush(Color.FromRgb(167, 224, 184)));

	private static readonly Pen FreeSpacePen = FreezePen(Color.FromRgb(52, 138, 82), 1.0);

	private static readonly Brush RootBarBrush = Freeze(new SolidColorBrush(Color.FromRgb(241, 245, 249)));

	private static readonly Brush LeftReadyStripeBrush = Freeze(new SolidColorBrush(Color.FromRgb(16, 185, 129)));

	private static readonly Pen HoverPen = FreezePen(Color.FromRgb(2, 132, 199), 2.2);

	private static readonly Pen SelectPen = FreezePen(Color.FromRgb(15, 23, 42), 2.0);

	private static readonly Brush HoverOverlay = Freeze(new SolidColorBrush(Color.FromArgb(32, 56, 189, 248)));

	private static readonly Typeface UiBoldTypeface = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

	public static readonly DependencyProperty ThemeSurfaceProperty = DependencyProperty.Register("ThemeSurface", typeof(Brush), typeof(SpaceSnifferControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty ThemeMutedTextProperty = DependencyProperty.Register("ThemeMutedText", typeof(Brush), typeof(SpaceSnifferControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

	private static readonly Brush CushionBrush = Freeze(new LinearGradientBrush(new GradientStopCollection
	{
		new GradientStop(Color.FromArgb(70, byte.MaxValue, byte.MaxValue, byte.MaxValue), 0.0),
		new GradientStop(Color.FromArgb(0, byte.MaxValue, byte.MaxValue, byte.MaxValue), 0.45),
		new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55),
		new GradientStop(Color.FromArgb(60, 0, 0, 0), 1.0)
	}, new Point(0.0, 0.0), new Point(1.0, 1.0)));

	private bool _recycleBusy;

	public Brush ThemeSurface
	{
		get
		{
			return (Brush)GetValue(ThemeSurfaceProperty);
		}
		set
		{
			SetValue(ThemeSurfaceProperty, value);
		}
	}

	public Brush ThemeMutedText
	{
		get
		{
			return (Brush)GetValue(ThemeMutedTextProperty);
		}
		set
		{
			SetValue(ThemeMutedTextProperty, value);
		}
	}

	public int MaxDepth
	{
		get
		{
			return _maxDepth;
		}
		set
		{
			_maxDepth = Math.Max(1, Math.Min(5, value));
			InvalidateVisual();
		}
	}

	public bool ColorByType
	{
		get
		{
			return _colorByType;
		}
		set
		{
			_colorByType = value;
			InvalidateVisual();
		}
	}

	public string FilterText
	{
		get
		{
			return _filterText;
		}
		set
		{
			_filterText = (value ?? "").Trim();
			InvalidateVisual();
		}
	}

	public StorageToolsService.SpaceNode RootNode => _rootNode;

	public StorageToolsService.SpaceNode ViewNode => _viewNode ?? _rootNode;

	public StorageToolsService.SpaceNode SelectedNode => _selectedNode;

	public bool CanGoBack => _backStack.Count > 0;

	public bool CanGoForward => _forwardStack.Count > 0;

	public bool CanGoUp
	{
		get
		{
			if (ViewNode != null)
			{
				return ViewNode.Parent != null;
			}
			return false;
		}
	}

	public event Action<StorageToolsService.SpaceNode> ViewNodeChanged;

	public event Action<StorageToolsService.SpaceNode> NodeSelected;

	public event Action<StorageToolsService.SpaceNode> NodeHovered;

	public event Action<string> StatusMessage;

	private static Brush Freeze(Brush b)
	{
		if (b.CanFreeze)
		{
			b.Freeze();
		}
		return b;
	}

	private static Pen FreezePen(Color c, double thickness)
	{
		Pen pen = new Pen(Freeze(new SolidColorBrush(c)), thickness);
		if (pen.CanFreeze)
		{
			pen.Freeze();
		}
		return pen;
	}

	public SpaceSnifferControl()
	{
		SetResourceReference(ThemeSurfaceProperty, "SurfaceBrush");
		SetResourceReference(ThemeMutedTextProperty, "TextMutedBrush");
		ClipToBounds = true;
		Focusable = true;
		Cursor = Cursors.Arrow;
		_tip = new ToolTip
		{
			Placement = PlacementMode.Mouse
		};
		ToolTipService.SetInitialShowDelay(this, 60);
		ToolTipService.SetShowDuration(this, 30000);
		MouseMove += OnMouseMove;
		MouseLeave += OnMouseLeave;
		MouseLeftButtonDown += OnMouseLeftButtonDown;
		MouseRightButtonUp += OnMouseRightButtonUp;
		MouseWheel += OnMouseWheel;
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			InvalidateVisual();
		};
	}

	public void SetTree(StorageToolsService.SpaceNode root, bool preserveViewPath = false)
	{
		string text = ((!preserveViewPath) ? null : _viewNode?.FullPath);
		_rootNode = root;
		if (!preserveViewPath || string.IsNullOrEmpty(text) || root == null)
		{
			_viewNode = root;
			_backStack.Clear();
			_forwardStack.Clear();
		}
		else
		{
			_viewNode = FindByPath(root, text) ?? root;
		}
		_selectedNode = _viewNode;
		_hoveredBox = null;
		InvalidateVisual();
		ViewNodeChanged?.Invoke(_viewNode);
	}

	private static StorageToolsService.SpaceNode FindByPath(StorageToolsService.SpaceNode node, string path)
	{
		if (node == null)
		{
			return null;
		}
		if (string.Equals(node.FullPath, path, StringComparison.OrdinalIgnoreCase))
		{
			return node;
		}
		if (node.Children != null)
		{
			foreach (StorageToolsService.SpaceNode child in node.Children)
			{
				if (child.IsDirectory && path.StartsWith(child.FullPath, StringComparison.OrdinalIgnoreCase))
				{
					StorageToolsService.SpaceNode spaceNode = FindByPath(child, path);
					if (spaceNode != null)
					{
						return spaceNode;
					}
				}
			}
		}
		return null;
	}

	private StorageToolsService.SpaceNode ResolveLive(StorageToolsService.SpaceNode node)
	{
		if (node == null || _rootNode == null)
		{
			return node;
		}
		return FindByPath(_rootNode, node.FullPath) ?? node;
	}

	public void ZoomInto(StorageToolsService.SpaceNode target)
	{
		if (target != null && target.IsDirectory && target != ViewNode)
		{
			if (ViewNode != null)
			{
				_backStack.Push(ViewNode);
			}
			_forwardStack.Clear();
			_viewNode = target;
			_selectedNode = target;
			_hoveredBox = null;
			InvalidateVisual();
			ViewNodeChanged?.Invoke(_viewNode);
			StatusMessage?.Invoke($"Đang xem nhánh: {target.FullPath} ({target.SizeText})");
		}
	}

	public void GoBack()
	{
		if (_backStack.Count != 0)
		{
			if (_viewNode != null)
			{
				_forwardStack.Push(_viewNode);
			}
			_viewNode = ResolveLive(_backStack.Pop());
			_selectedNode = _viewNode;
			_hoveredBox = null;
			InvalidateVisual();
			ViewNodeChanged?.Invoke(_viewNode);
		}
	}

	public void GoForward()
	{
		if (_forwardStack.Count != 0)
		{
			if (_viewNode != null)
			{
				_backStack.Push(_viewNode);
			}
			_viewNode = ResolveLive(_forwardStack.Pop());
			_selectedNode = _viewNode;
			_hoveredBox = null;
			InvalidateVisual();
			ViewNodeChanged?.Invoke(_viewNode);
		}
	}

	public void GoUp()
	{
		if (ViewNode?.Parent != null)
		{
			ZoomInto(ViewNode.Parent);
		}
	}

	public void GoHome()
	{
		if (_rootNode != null && _viewNode != _rootNode)
		{
			ZoomInto(_rootNode);
		}
	}

	private static ParsedFilter ParseFilter(string raw)
	{
		ParsedFilter parsedFilter = new ParsedFilter();
		if (string.IsNullOrWhiteSpace(raw))
		{
			return parsedFilter;
		}
		string[] array = raw.Split(new char[2] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text.Length == 0)
			{
				continue;
			}
			if (text.StartsWith(">", StringComparison.Ordinal) || text.StartsWith("<", StringComparison.Ordinal))
			{
				bool flag = text[0] == '>';
				string text2 = text.Substring(1).Trim().ToUpperInvariant();
				double num = 1.0;
				if (text2.EndsWith("TB"))
				{
					num = 1099511627776.0;
					text2 = text2.Substring(0, text2.Length - 2).Trim();
				}
				else if (text2.EndsWith("GB"))
				{
					num = 1073741824.0;
					text2 = text2.Substring(0, text2.Length - 2).Trim();
				}
				else if (text2.EndsWith("MB"))
				{
					num = 1048576.0;
					text2 = text2.Substring(0, text2.Length - 2).Trim();
				}
				else if (text2.EndsWith("KB"))
				{
					num = 1024.0;
					text2 = text2.Substring(0, text2.Length - 2).Trim();
				}
				else if (text2.EndsWith("B"))
				{
					text2 = text2.Substring(0, text2.Length - 1).Trim();
				}
				if (double.TryParse(text2, NumberStyles.Any, CultureInfo.InvariantCulture, out var result))
				{
					long val = (long)(result * num);
					if (flag)
					{
						parsedFilter.MinBytes = Math.Max(parsedFilter.MinBytes, val);
					}
					else
					{
						parsedFilter.MaxBytes = Math.Min(parsedFilter.MaxBytes, val);
					}
				}
			}
			else if (text.StartsWith("*.", StringComparison.Ordinal))
			{
				parsedFilter.Extensions.Add(text.Substring(1).ToLowerInvariant());
			}
			else if (text.StartsWith(".", StringComparison.Ordinal))
			{
				parsedFilter.Extensions.Add(text.ToLowerInvariant());
			}
			else
			{
				parsedFilter.Keywords.Add(text.ToLowerInvariant());
			}
		}
		return parsedFilter;
	}

	private static StorageToolsService.SpaceNode ApplyFilterTree(StorageToolsService.SpaceNode node, ParsedFilter pf)
	{
		if (node == null || pf.IsEmpty)
		{
			return node;
		}
		if (!node.IsDirectory)
		{
			if (node.IsFreeSpace)
			{
				return null;
			}
			if (node.Bytes < pf.MinBytes || node.Bytes > pf.MaxBytes)
			{
				return null;
			}
			if (pf.Extensions.Count > 0)
			{
				string item = (node.Extension ?? "").ToLowerInvariant();
				if (!pf.Extensions.Contains(item))
				{
					return null;
				}
			}
			if (pf.Keywords.Count > 0)
			{
				string name = (node.Name ?? "").ToLowerInvariant();
				if (!pf.Keywords.Any((string k) => name.Contains(k)))
				{
					return null;
				}
			}
			return node;
		}
		List<StorageToolsService.SpaceNode> list = new List<StorageToolsService.SpaceNode>();
		long num = 0L;
		long num2 = 0L;
		if (node.Children != null)
		{
			foreach (StorageToolsService.SpaceNode child in node.Children)
			{
				StorageToolsService.SpaceNode spaceNode = ApplyFilterTree(child, pf);
				if (spaceNode != null && spaceNode.Bytes > 0)
				{
					list.Add(spaceNode);
					num += spaceNode.Bytes;
					num2 += spaceNode.FileCount;
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		list.Sort((StorageToolsService.SpaceNode a, StorageToolsService.SpaceNode b) => b.Bytes.CompareTo(a.Bytes));
		return new StorageToolsService.SpaceNode
		{
			Name = node.Name,
			FullPath = node.FullPath,
			IsDirectory = true,
			Bytes = num,
			FileCount = num2,
			FolderCount = node.FolderCount,
			Incomplete = node.Incomplete,
			Parent = node.Parent,
			Children = list
		};
	}

	protected override void OnRender(DrawingContext dc)
	{
		base.OnRender(dc);
		_hitBoxes.Clear();
		double actualWidth = ActualWidth;
		double actualHeight = ActualHeight;
		if (actualWidth < 20.0 || actualHeight < 20.0)
		{
			return;
		}
		Brush[] array = (_colorByType ? FolderFillModern : FolderFillClassic);
		Brush[] array2 = (_colorByType ? FolderHeaderModern : FolderHeaderClassic);
		Pen pen = (_colorByType ? FolderBorderModernPen : FolderBorderClassicPen);
		Rect rect = new Rect(0.0, 0.0, actualWidth, actualHeight);
		dc.DrawRectangle(ThemeSurface ?? RootBarBrush, pen, rect);
		StorageToolsService.SpaceNode viewNode = ViewNode;
		if (viewNode == null || viewNode.Bytes <= 0)
		{
			DrawCenteredPrompt(dc, rect, (_rootNode == null) ? "Chọn một thẻ ổ đĩa phía trên hoặc bấm nút  [Quét]  để vẽ bản đồ khối trực quan" : "Thư mục đang chọn trống hoặc đang bắt đầu đọc dữ liệu...");
			return;
		}
		ParsedFilter parsedFilter = ParseFilter(_filterText);
		StorageToolsService.SpaceNode spaceNode = (parsedFilter.IsEmpty ? viewNode : ApplyFilterTree(viewNode, parsedFilter));
		if (spaceNode == null || spaceNode.Bytes <= 0)
		{
			DrawCenteredPrompt(dc, rect, "Không có tệp nào khớp bộ lọc \"" + _filterText + "\". Hãy bấm [Xóa lọc] để xem toàn bộ.");
			return;
		}
		dc.DrawRectangle(LeftReadyStripeBrush, null, new Rect(2.0, 2.0, 4.0, Math.Max(0.0, actualHeight - 4.0)));
		Rect rectangle = new Rect(8.0, 2.0, Math.Max(0.0, actualWidth - 10.0), Math.Max(0.0, actualHeight - 4.0));
		dc.DrawRectangle(array[0], pen, rectangle);
		dc.DrawRectangle(array2[0], null, new Rect(rectangle.X + 1.0, rectangle.Y + 1.0, Math.Max(0.0, rectangle.Width - 2.0), 20.0));
		List<StorageToolsService.SpaceNode> list = new List<StorageToolsService.SpaceNode>();
		if (spaceNode.Children != null)
		{
			foreach (StorageToolsService.SpaceNode child in spaceNode.Children)
			{
				if (child.Bytes > 0)
				{
					list.Add(child);
				}
			}
		}
		list.Sort((StorageToolsService.SpaceNode a, StorageToolsService.SpaceNode b) => b.Bytes.CompareTo(a.Bytes));
		string text = (LanguageManager.IsEnglish ? ($"{spaceNode.FullPath}  —  {StorageToolsService.FormatBytes(spaceNode.Bytes)} ({spaceNode.FileCount:N0} files)" + (parsedFilter.IsEmpty ? "" : ("  ·  Filter: " + _filterText))) : ($"{spaceNode.FullPath}  —  {StorageToolsService.FormatBytes(spaceNode.Bytes)} ({spaceNode.FileCount:N0} tệp)" + (parsedFilter.IsEmpty ? "" : ("  ·  Đang lọc: " + _filterText))));
		DrawHeaderLabel(dc, new Rect(rectangle.X + 6.0, rectangle.Y + 2.0, Math.Max(0.0, rectangle.Width - 12.0), 18.0), text, isRoot: true);
		Rect bounds = new Rect(rectangle.X + 3.0, rectangle.Y + 22.0, Math.Max(0.0, rectangle.Width - 6.0), Math.Max(0.0, rectangle.Height - 25.0));
		if (bounds.Width > 4.0 && bounds.Height > 4.0 && list.Count > 0)
		{
			RenderTreemapChildren(dc, list, bounds, 1, array, array2, pen);
		}
		if (_selectedNode != null)
		{
			LayoutBox layoutBox = _hitBoxes.LastOrDefault((LayoutBox b) => b.Node == _selectedNode);
			if (layoutBox != null)
			{
				dc.DrawRectangle(null, SelectPen, layoutBox.Bounds);
			}
		}
		if (_hoveredBox != null)
		{
			dc.DrawRectangle(HoverOverlay, HoverPen, _hoveredBox.Bounds);
		}
	}

	private void RenderTreemapChildren(DrawingContext dc, List<StorageToolsService.SpaceNode> children, Rect bounds, int depth, Brush[] folderFills, Brush[] folderHeaders, Pen folderPen)
	{
		if (bounds.Width < 6.0 || bounds.Height < 6.0 || children == null || children.Count == 0)
		{
			return;
		}
		List<(StorageToolsService.SpaceNode, Rect)> list = Squarify(PickVisible(children, bounds), bounds);
		for (int i = 0; i < list.Count; i++)
		{
			var (spaceNode, rect) = list[i];
			if (rect.Width < 5.0 || rect.Height < 5.0)
			{
				continue;
			}
			Rect rect2 = ((rect.Width > 6.0 && rect.Height > 6.0) ? new Rect(rect.X + 0.75, rect.Y + 0.75, rect.Width - 1.5, rect.Height - 1.5) : rect);
			bool flag = spaceNode.IsDirectory && depth < _maxDepth && spaceNode.Children != null && spaceNode.Children.Count > 0 && rect2.Width >= 56.0 && rect2.Height >= 44.0;
			_hitBoxes.Add(new LayoutBox
			{
				Bounds = rect2,
				Node = spaceNode,
				Depth = depth,
				IsContainer = flag
			});
			if (spaceNode.IsFreeSpace)
			{
				dc.DrawRectangle(FreeSpaceFill, FreeSpacePen, rect2);
				DrawLeafLabel(dc, rect2, spaceNode.Name, StorageToolsService.FormatBytes(spaceNode.Bytes), Color.FromRgb(18, 56, 30));
			}
			else if (flag)
			{
				int num = Math.Min(depth, folderFills.Length - 1);
				dc.DrawRectangle(folderFills[num], folderPen, rect2);
				double num2 = Math.Min(19.0, Math.Max(15.0, rect2.Height * 0.22));
				dc.DrawRectangle(rectangle: new Rect(rect2.X + 1.0, rect2.Y + 1.0, Math.Max(0.0, rect2.Width - 2.0), num2), brush: folderHeaders[num], pen: null);
				DrawHeaderLabel(dc, new Rect(rect2.X + 5.0, rect2.Y + 1.0, Math.Max(0.0, rect2.Width - 10.0), num2), spaceNode.Name + " — " + spaceNode.SizeText, isRoot: false);
				Rect bounds2 = new Rect(rect2.X + 3.0, rect2.Y + num2 + 2.0, Math.Max(0.0, rect2.Width - 6.0), Math.Max(0.0, rect2.Height - num2 - 5.0));
				if (bounds2.Width >= 12.0 && bounds2.Height >= 12.0)
				{
					List<StorageToolsService.SpaceNode> children2 = spaceNode.Children.Where((StorageToolsService.SpaceNode c) => c.Bytes > 0).ToList();
					RenderTreemapChildren(dc, children2, bounds2, depth + 1, folderFills, folderHeaders, folderPen);
				}
			}
			else if (spaceNode.IsDirectory)
			{
				int num3 = Math.Min(depth, folderFills.Length - 1);
				dc.DrawRectangle(folderFills[num3], folderPen, rect2);
				if (rect2.Width > 10.0 && rect2.Height > 10.0)
				{
					dc.DrawRectangle(CushionBrush, null, rect2);
				}
				if (rect2.Width > 8.0 && rect2.Height > 8.0)
				{
					dc.DrawRectangle(null, InnerHighlightPen, new Rect(rect2.X + 1.0, rect2.Y + 1.0, rect2.Width - 2.0, rect2.Height - 2.0));
				}
				DrawLeafLabel(dc, rect2, spaceNode.Name, spaceNode.SizeText, Color.FromRgb(15, 23, 42));
			}
			else
			{
				Brush fileBrush = GetFileBrush(spaceNode);
				dc.DrawRectangle(fileBrush, FileBorderPen, rect2);
				if (rect2.Width > 10.0 && rect2.Height > 10.0)
				{
					dc.DrawRectangle(CushionBrush, null, rect2);
				}
				if (rect2.Width > 8.0 && rect2.Height > 8.0)
				{
					dc.DrawRectangle(null, InnerHighlightPen, new Rect(rect2.X + 1.0, rect2.Y + 1.0, rect2.Width - 2.0, rect2.Height - 2.0));
				}
				DrawLeafLabel(dc, rect2, spaceNode.Name, spaceNode.SizeText, Color.FromRgb(15, 23, 42));
			}
		}
	}

	private static List<StorageToolsService.SpaceNode> PickVisible(List<StorageToolsService.SpaceNode> children, Rect bounds)
	{
		List<StorageToolsService.SpaceNode> list = (from c in children
			where c.Bytes > 0
			orderby c.Bytes descending
			select c).ToList();
		double num = 0.0;
		foreach (StorageToolsService.SpaceNode item in list)
		{
			num += (double)item.Bytes;
		}
		if (num <= 0.0)
		{
			return list;
		}
		double num2 = bounds.Width * bounds.Height;
		List<StorageToolsService.SpaceNode> keep = new List<StorageToolsService.SpaceNode>();
		long num3 = 0L;
		long num4 = 0L;
		int num5 = 0;
		foreach (StorageToolsService.SpaceNode item2 in list)
		{
			if (keep.Count < 300 && num2 * (double)item2.Bytes / num >= 36.0)
			{
				keep.Add(item2);
				continue;
			}
			num3 += item2.Bytes;
			num4 += ((item2.IsDirectory || item2.IsGroupedSmallFiles) ? item2.FileCount : 1);
			num5++;
		}
		if (num5 == 1)
		{
			keep.Add(list.First((StorageToolsService.SpaceNode c) => !keep.Contains(c)));
		}
		else if (num5 > 1)
		{
			keep.Add(new StorageToolsService.SpaceNode
			{
				Name = (LanguageManager.IsEnglish ? $"({num5:N0} smaller items)" : $"({num5:N0} mục nhỏ khác)"),
				FullPath = (list[0].Parent?.FullPath ?? ""),
				IsGroupedSmallFiles = true,
				Bytes = num3,
				FileCount = num4,
				Extension = ".other",
				Parent = list[0].Parent
			});
		}
		return keep;
	}

	private Brush GetFileBrush(StorageToolsService.SpaceNode node)
	{
		if (node.IsGroupedSmallFiles)
		{
			return FileSmallGroupBrush;
		}
		if (!_colorByType)
		{
			return FileBlueBrush;
		}
		switch (node.Extension ?? "")
		{
		case ".mp4":
		case ".mkv":
		case ".avi":
		case ".mov":
		case ".wmv":
		case ".webm":
			return TypeVideoBrush;
		case ".mp3":
		case ".wav":
		case ".flac":
		case ".aac":
		case ".ogg":
		case ".m4a":
			return TypeAudioBrush;
		case ".zip":
		case ".rar":
		case ".7z":
		case ".iso":
		case ".tar":
		case ".gz":
		case ".vhd":
		case ".vhdx":
			return TypeArchiveBrush;
		case ".exe":
		case ".msi":
		case ".dll":
		case ".sys":
		case ".bat":
		case ".cmd":
			return TypeExeBrush;
		case ".pdf":
		case ".doc":
		case ".docx":
		case ".xls":
		case ".xlsx":
		case ".ppt":
		case ".pptx":
		case ".txt":
		case ".md":
			return TypeDocBrush;
		case ".png":
		case ".jpg":
		case ".jpeg":
		case ".gif":
		case ".webp":
		case ".bmp":
		case ".svg":
		case ".psd":
			return TypeImageBrush;
		default:
			return FileBlueBrush;
		}
	}

	private static List<(StorageToolsService.SpaceNode node, Rect rect)> Squarify(List<StorageToolsService.SpaceNode> items, Rect bounds)
	{
		List<(StorageToolsService.SpaceNode, Rect)> list = new List<(StorageToolsService.SpaceNode, Rect)>(items.Count);
		double num = 0.0;
		for (int i = 0; i < items.Count; i++)
		{
			num += (double)Math.Max(0L, items[i].Bytes);
		}
		if (num <= 0.0 || bounds.Width <= 0.0 || bounds.Height <= 0.0)
		{
			return list;
		}
		double num2 = bounds.Width * bounds.Height;
		double[] array = new double[items.Count];
		for (int j = 0; j < items.Count; j++)
		{
			array[j] = (double)Math.Max(0L, items[j].Bytes) / num * num2;
		}
		Rect rect = bounds;
		List<int> list2 = new List<int>();
		double num3 = 0.0;
		int num4 = 0;
		while (num4 < items.Count && !(rect.Width < 1.0) && !(rect.Height < 1.0))
		{
			double sideLength = Math.Min(rect.Width, rect.Height);
			double num5 = array[num4];
			if (num5 <= 0.01)
			{
				num4++;
				continue;
			}
			if (list2.Count == 0)
			{
				list2.Add(num4);
				num3 = num5;
				num4++;
				continue;
			}
			double num6 = WorstAspectRatio(list2, array, num3, sideLength);
			list2.Add(num4);
			if (WorstAspectRatio(list2, array, num3 + num5, sideLength) <= num6)
			{
				num3 += num5;
				num4++;
				continue;
			}
			list2.RemoveAt(list2.Count - 1);
			rect = LayoutRow(items, array, list2, num3, rect, list);
			list2.Clear();
			num3 = 0.0;
		}
		if (list2.Count > 0 && rect.Width >= 0.5 && rect.Height >= 0.5)
		{
			LayoutRow(items, array, list2, num3, rect, list);
		}
		return list;
	}

	private static double WorstAspectRatio(List<int> row, double[] areas, double sumArea, double sideLength)
	{
		if (row.Count == 0 || sumArea <= 0.0 || sideLength <= 0.0)
		{
			return double.MaxValue;
		}
		double num = double.MaxValue;
		double num2 = 0.0;
		for (int i = 0; i < row.Count; i++)
		{
			double num3 = areas[row[i]];
			if (num3 < num)
			{
				num = num3;
			}
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		if (num <= 0.0)
		{
			return double.MaxValue;
		}
		double num4 = sumArea * sumArea;
		double num5 = sideLength * sideLength;
		return Math.Max(num5 * num2 / num4, num4 / (num5 * num));
	}

	private static Rect LayoutRow(List<StorageToolsService.SpaceNode> items, double[] areas, List<int> row, double sumArea, Rect rect, List<(StorageToolsService.SpaceNode, Rect)> output)
	{
		bool flag = rect.Width >= rect.Height;
		double num = (flag ? rect.Height : rect.Width);
		double val = ((num > 0.0) ? (sumArea / num) : 0.0);
		if (flag)
		{
			val = Math.Min(rect.Width, Math.Max(0.0, val));
			double num2 = rect.Y;
			for (int i = 0; i < row.Count; i++)
			{
				int num3 = row[i];
				double val2;
				if (i == row.Count - 1)
				{
					val2 = Math.Max(0.0, rect.Bottom - num2);
				}
				else
				{
					val2 = ((sumArea > 0.0) ? (rect.Height * (areas[num3] / sumArea)) : 0.0);
				}
				val2 = Math.Min(Math.Max(0.0, rect.Bottom - num2), val2);
				output.Add((items[num3], new Rect(rect.X, num2, val, val2)));
				num2 += val2;
			}
			return new Rect(rect.X + val, rect.Y, Math.Max(0.0, rect.Width - val), rect.Height);
		}
		val = Math.Min(rect.Height, Math.Max(0.0, val));
		double num4 = rect.X;
		for (int j = 0; j < row.Count; j++)
		{
			int num5 = row[j];
			double val3;
			if (j == row.Count - 1)
			{
				val3 = Math.Max(0.0, rect.Right - num4);
			}
			else
			{
				val3 = ((sumArea > 0.0) ? (rect.Width * (areas[num5] / sumArea)) : 0.0);
			}
			val3 = Math.Min(Math.Max(0.0, rect.Right - num4), val3);
			output.Add((items[num5], new Rect(num4, rect.Y, val3, val)));
			num4 += val3;
		}
		return new Rect(rect.X, rect.Y + val, rect.Width, Math.Max(0.0, rect.Height - val));
	}

	private void DrawHeaderLabel(DrawingContext dc, Rect rect, string text, bool isRoot)
	{
		if (!(rect.Width < 32.0) && !(rect.Height < 12.0))
		{
			text = LanguageManager.Translate(text ?? "");
			double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
			FormattedText formattedText = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiBoldTypeface, isRoot ? 12.0 : 11.2, Freeze(new SolidColorBrush(Color.FromRgb(15, 23, 42))), pixelsPerDip)
			{
				MaxTextWidth = Math.Max(1.0, rect.Width),
				MaxTextHeight = Math.Max(1.0, rect.Height),
				MaxLineCount = 1,
				Trimming = TextTrimming.CharacterEllipsis
			};
			dc.DrawText(formattedText, new Point(rect.X, rect.Y + Math.Max(0.0, (rect.Height - formattedText.Height) / 2.0)));
		}
	}

	private void DrawLeafLabel(DrawingContext dc, Rect rect, string name, string sizeText, Color fg)
	{
		if (!(rect.Width < 38.0) && !(rect.Height < 20.0))
		{
			name = LanguageManager.Translate(name ?? "");
			double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
			double maxTextWidth = Math.Max(1.0, rect.Width - 6.0);
			Brush foreground = Freeze(new SolidColorBrush(fg));
			FormattedText formattedText = new FormattedText((rect.Height >= 36.0) ? (name + "\n" + sizeText) : name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiBoldTypeface, (rect.Width >= 160.0 && rect.Height >= 70.0) ? 14.0 : ((rect.Width >= 90.0 && rect.Height >= 44.0) ? 12.5 : 11.0), foreground, pixelsPerDip)
			{
				MaxTextWidth = maxTextWidth,
				MaxTextHeight = Math.Max(1.0, rect.Height - 4.0),
				MaxLineCount = ((!(rect.Height >= 36.0)) ? 1 : 2),
				Trimming = TextTrimming.CharacterEllipsis,
				TextAlignment = TextAlignment.Center
			};
			double y = rect.Y + Math.Max(2.0, (rect.Height - formattedText.Height) / 2.0);
			dc.DrawText(formattedText, new Point(rect.X + 3.0, y));
		}
	}

	private void DrawCenteredPrompt(DrawingContext dc, Rect rect, string message)
	{
		message = LanguageManager.Translate(message ?? "");
		double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		FormattedText formattedText = new FormattedText(message, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UiBoldTypeface, 14.0, ThemeMutedText ?? Freeze(new SolidColorBrush(Color.FromRgb(71, 85, 105))), pixelsPerDip)
		{
			MaxTextWidth = Math.Max(60.0, rect.Width - 40.0),
			TextAlignment = TextAlignment.Center
		};
		dc.DrawText(formattedText, new Point(rect.X + 20.0, rect.Y + Math.Max(10.0, (rect.Height - formattedText.Height) / 2.0)));
	}

	private LayoutBox HitTestBox(Point pt)
	{
		for (int num = _hitBoxes.Count - 1; num >= 0; num--)
		{
			LayoutBox layoutBox = _hitBoxes[num];
			if (layoutBox.Bounds.Contains(pt) && (!layoutBox.IsContainer || !(pt.Y > layoutBox.Bounds.Y + 20.0)))
			{
				return layoutBox;
			}
		}
		for (int num2 = _hitBoxes.Count - 1; num2 >= 0; num2--)
		{
			if (_hitBoxes[num2].Bounds.Contains(pt))
			{
				return _hitBoxes[num2];
			}
		}
		return null;
	}

	private void OnMouseMove(object sender, MouseEventArgs e)
	{
		LayoutBox layoutBox = HitTestBox(e.GetPosition(this));
		if (layoutBox != _hoveredBox)
		{
			_hoveredBox = layoutBox;
			InvalidateVisual();
			if (layoutBox?.Node != null)
			{
				StorageToolsService.SpaceNode node = layoutBox.Node;
				double value = ((ViewNode != null && ViewNode.Bytes > 0) ? (100.0 * (double)node.Bytes / (double)ViewNode.Bytes) : 0.0);
				bool isEnglish = LanguageManager.IsEnglish;
				string value2;
				if (node.IsFreeSpace)
				{
					value2 = (isEnglish ? "Free space on drive" : "Dung lượng trống trên ổ đĩa");
				}
				else if (node.IsDirectory)
				{
					value2 = (isEnglish ? $"Folder ({node.FileCount:N0} files, {node.FolderCount:N0} subfolders)" : $"Thư mục ({node.FileCount:N0} tệp, {node.FolderCount:N0} thư mục con)");
				}
				else if (node.IsGroupedSmallFiles)
				{
					value2 = (isEnglish ? $"Group of {node.FileCount:N0} small files in folder" : $"Nhóm {node.FileCount:N0} tệp nhỏ trong cùng thư mục");
				}
				else
				{
					value2 = (isEnglish ? ("File (" + (string.IsNullOrEmpty(node.Extension) ? "no extension" : node.Extension) + ")") : ("Tệp tin (" + (string.IsNullOrEmpty(node.Extension) ? "không đuôi" : node.Extension) + ")"));
				}
				_tip.Content = (isEnglish ? ($"{LanguageManager.Translate(node.Name)}\nType: {value2}\nSize: {node.SizeText} ({value:0.0}% of current branch)\nPath: {node.FullPath}" + (node.IsDirectory ? "\n\nDouble-click to zoom into this folder · Right-click for menu" : "\n\nDouble-click to reveal file in Explorer · Right-click for menu")) : ($"{node.Name}\nLoại: {value2}\nDung lượng: {node.SizeText} ({value:0.0}% nhánh đang xem)\nĐường dẫn: {node.FullPath}" + (node.IsDirectory ? "\n\nNhấp đúp chuột để phóng to vào thư mục này · Chuột phải để mở menu" : "\n\nNhấp đúp chuột để mở vị trí tệp trong Explorer · Chuột phải để mở menu")));
				_tip.IsOpen = true;
				NodeHovered?.Invoke(node);
			}
			else
			{
				_tip.IsOpen = false;
				NodeHovered?.Invoke(null);
			}
		}
	}

	private void OnMouseLeave(object sender, MouseEventArgs e)
	{
		if (_hoveredBox != null)
		{
			_hoveredBox = null;
			InvalidateVisual();
		}
		_tip.IsOpen = false;
	}

	private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		Focus();
		LayoutBox layoutBox = HitTestBox(e.GetPosition(this));
		if (layoutBox?.Node == null)
		{
			return;
		}
		_selectedNode = layoutBox.Node;
		InvalidateVisual();
		NodeSelected?.Invoke(_selectedNode);
		if (e.ClickCount == 2)
		{
			if (layoutBox.Node.IsDirectory)
			{
				ZoomInto(layoutBox.Node);
			}
			else if (!layoutBox.Node.IsFreeSpace)
			{
				OpenInExplorer(layoutBox.Node);
			}
			e.Handled = true;
		}
	}

	private void OnMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
		{
			MaxDepth = _maxDepth + ((e.Delta > 0) ? 1 : (-1));
			StatusMessage?.Invoke($"Độ sâu hiển thị bản đồ khối: {_maxDepth} cấp.");
			e.Handled = true;
		}
	}

	private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
	{
		StorageToolsService.SpaceNode node = HitTestBox(e.GetPosition(this))?.Node ?? ViewNode;
		if (node == null)
		{
			return;
		}
		_selectedNode = node;
		InvalidateVisual();
		NodeSelected?.Invoke(node);
		ContextMenu contextMenu = new ContextMenu();
		if (node.IsDirectory && node != ViewNode)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = (LanguageManager.IsEnglish ? $"Zoom into \"{node.Name}\" ({node.SizeText})" : $"Phóng to vào \"{node.Name}\" ({node.SizeText})")
			};
			menuItem.Click += (object s, RoutedEventArgs a) =>
			{
				ZoomInto(node);
			};
			contextMenu.Items.Add(menuItem);
		}
		if (CanGoUp)
		{
			MenuItem menuItem2 = new MenuItem
			{
				Header = "Lên thư mục cha 1 cấp"
			};
			menuItem2.Click += (object s, RoutedEventArgs a) =>
			{
				GoUp();
			};
			contextMenu.Items.Add(menuItem2);
		}
		if (!node.IsFreeSpace)
		{
			MenuItem menuItem3 = new MenuItem
			{
				Header = "Mở vị trí trong File Explorer"
			};
			menuItem3.Click += (object s, RoutedEventArgs a) =>
			{
				OpenInExplorer(node);
			};
			contextMenu.Items.Add(menuItem3);
			MenuItem menuItem4 = new MenuItem
			{
				Header = "Sao chép đường dẫn & dung lượng"
			};
			menuItem4.Click += (object s, RoutedEventArgs a) =>
			{
				try
				{
					Clipboard.SetText(node.FullPath + " (" + node.SizeText + ")");
					StatusMessage?.Invoke("Đã sao chép vào Clipboard: " + node.FullPath);
				}
				catch
				{
				}
			};
			contextMenu.Items.Add(menuItem4);
			if (!node.IsGroupedSmallFiles && node != _rootNode)
			{
				contextMenu.Items.Add(new Separator());
				MenuItem menuItem5 = new MenuItem
				{
					Header = "Chuyển vào Thùng rác Windows (có xác nhận)..."
				};
				menuItem5.Click += (object s, RoutedEventArgs a) =>
				{
					RecycleNodeWithConfirmation(node);
				};
				contextMenu.Items.Add(menuItem5);
			}
		}
		contextMenu.PlacementTarget = this;
		contextMenu.IsOpen = true;
		e.Handled = true;
	}

	public static void OpenInExplorer(StorageToolsService.SpaceNode node)
	{
		if (node == null || string.IsNullOrEmpty(node.FullPath))
		{
			return;
		}
		try
		{
			if (node.IsDirectory || node.IsGroupedSmallFiles)
			{
				if (Directory.Exists(node.FullPath))
				{
					ShellLaunch.OpenFolder(node.FullPath);
				}
			}
			else if (File.Exists(node.FullPath))
			{
				ShellLaunch.SelectInExplorer(node.FullPath);
			}
		}
		catch
		{
		}
	}

	private async void RecycleNodeWithConfirmation(StorageToolsService.SpaceNode node)
	{
		if (node == null || node.IsFreeSpace || node.IsGroupedSmallFiles || _recycleBusy)
		{
			return;
		}
		Window owner = Window.GetWindow(this);
		string text = (node.IsDirectory ? "thư mục" : "tệp tin");
		string bodyText = $"Tên {text}: {node.Name}\nDung lượng: {node.SizeText}\nĐường dẫn: {node.FullPath}\n\nMục này sẽ được chuyển vào Thùng rác Windows (có thể khôi phục lại từ Recycle Bin nếu cần).";
		if (!ToolsFluentDialog.ShowConfirm(owner, "Xác nhận chuyển vào Thùng rác", "Chuyển " + text + " đã chọn vào Recycle Bin", bodyText, "Chuyển vào Thùng rác", isDanger: true) || !ToolsWindow.ConfirmIfNoRecycleBin(owner, node.FullPath, out var permanent))
		{
			return;
		}
		_recycleBusy = true;
		try
		{
			string path = node.FullPath;
			bool isDir = node.IsDirectory;
			RecycleOption option = (permanent ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin);
			bool gone = false;
			await ToolsWindow.RunStaAsync(() =>
			{
				if (isDir)
				{
					if (!Directory.Exists(path))
					{
						return;
					}
					FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, option, UICancelOption.ThrowException);
				}
				else
				{
					if (!File.Exists(path))
					{
						return;
					}
					FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, option, UICancelOption.ThrowException);
				}
				gone = true;
			});
			if (!gone)
			{
				return;
			}
			StatusMessage?.Invoke((!permanent) ? $"Đã chuyển \"{node.Name}\" ({node.SizeText}) vào Thùng rác." : (LanguageManager.IsEnglish ? $"Permanently deleted \"{node.Name}\" ({node.SizeText})." : $"Đã xóa vĩnh viễn \"{node.Name}\" ({node.SizeText})."));
			if (node.Parent?.Children != null)
			{
				node.Parent.Children.Remove(node);
				for (StorageToolsService.SpaceNode parent = node.Parent; parent != null; parent = parent.Parent)
				{
					parent.Bytes = Math.Max(0L, parent.Bytes - node.Bytes);
				}
				InvalidateVisual();
				ViewNodeChanged?.Invoke(ViewNode);
			}
		}
		catch (Exception ex)
		{
			ToolsFluentDialog.ShowAlert(owner, "Thùng rác Windows", "Không thể chuyển mục này vào Thùng rác", ex.Message);
		}
		finally
		{
			_recycleBusy = false;
		}
	}
}
