using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public partial class FeedbackWindow : Window, IComponentConnector, IStyleConnector
{
	private static readonly Regex EmailRx = new Regex("^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$", RegexOptions.CultureInvariant);

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private readonly DispatcherTimer _tick = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	private readonly bool _openMine;

	private bool _sending;

	private bool _mineLoaded;

	private bool _publicLoaded;

	private bool _mineLoading;

	private bool _publicLoading;

	private string _sendNote = "";

	private Brush _sendNoteBrush;

	private string _captchaToken = "";

	private bool _captchaLoading;

	private DateTime _captchaAt;

	private readonly List<AppTelemetryService.FeedbackImage> _images = new List<AppTelemetryService.FeedbackImage>();

	private string SelectedKind
	{
		get
		{
			if (RbImprove.IsChecked != true)
			{
				if (RbBug.IsChecked != true)
				{
					if (RbOther.IsChecked != true)
					{
						return "feature";
					}
					return "other";
				}
				return "bug";
			}
			return "improve";
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public FeedbackWindow()
		: this(openMine: false)
	{
	}

	public FeedbackWindow(bool openMine)
	{
		InitializeComponent();
		FluentShell.Apply(this, "\ued15", null, L("Gửi đề xuất · theo dõi phản hồi · bình chọn cùng cộng đồng", "Send ideas · track replies · vote with the community"), resizable: true);
		_openMine = openMine;
		ApplyTexts();
		RefreshImages();
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
			{
				try
				{
					if (Clipboard.ContainsImage() && !Clipboard.ContainsText())
					{
						PasteImage();
						e.Handled = true;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("Feedback.CtrlV", ex);
				}
			}
		};
		LanguageManager.LanguageChanged += OnLanguageChanged;
		_tick.Tick += (object? s, EventArgs e) =>
		{
			UpdateSendState();
		};
		_tick.Start();
		Closed += (object? s, EventArgs e) =>
		{
			LanguageManager.LanguageChanged -= OnLanguageChanged;
			_tick.Stop();
			try
			{
				_cts.Cancel();
			}
			catch (ObjectDisposedException ex)
			{
				Diag.Silent("FeedbackWindow.Catch", ex);
			}
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			LoadCaptchaAsync();
			if (_openMine)
			{
				Tabs.SelectedItem = TabMine;
			}
			else
			{
				TxtTitle.Focus();
			}
		};
	}

	private static string Tr(string key)
	{
		return LanguageManager.T(key);
	}

	private void OnLanguageChanged()
	{
		ApplyTexts();
		ApplyImageTexts();
		if (_mineLoaded)
		{
			LoadMineAsync();
		}
		if (_publicLoaded)
		{
			LoadPublicAsync();
		}
	}

	private void ApplyTexts()
	{
		Title = Tr("fb.title");
		TabSend.Header = Tr("fb.tab.send");
		TabMine.Header = (AppTelemetryService.FeedbackHasUnread ? Tr("fb.tab.mine.new") : Tr("fb.tab.mine"));
		TabPublic.Header = Tr("fb.tab.public");
		TxtIntro.Text = Tr("fb.intro");
		LblKind.Text = Tr("fb.kind");
		RbFeature.Content = Tr("fb.kind.feature");
		RbImprove.Content = Tr("fb.kind.improve");
		RbBug.Content = Tr("fb.kind.bug");
		RbOther.Content = Tr("fb.kind.other");
		LblTitle.Text = Tr("fb.f.title");
		LblBody.Text = Tr("fb.f.body");
		LblEmail.Text = Tr("fb.f.email");
		LblCaptcha.Text = Tr("fb.f.captcha");
		TxtCaptchaHint.Text = Tr("fb.f.captcha.hint");
		BtnCaptchaReload.ToolTip = Tr("fb.captcha.reload");
		if (_captchaLoading)
		{
			TxtCaptchaState.Text = Tr("fb.loading");
		}
		ChkSystem.Content = Tr("fb.f.system");
		TxtSystemHint.Text = Tr("fb.f.system.hint");
		BtnReloadMine.Content = Tr("fb.reload");
		BtnReloadPublic.Content = Tr("fb.reload");
		BtnClose.Content = Tr("fb.close");
		UpdateCounters();
		UpdateSendState();
	}

	private void Input_Changed(object sender, TextChangedEventArgs e)
	{
		UpdateCounters();
		if (!_sending && !_captchaLoading && _sendNote.Length > 0)
		{
			SetNote("", null);
		}
		UpdateSendState();
	}

	private void UpdateCounters()
	{
		int length = TxtTitle.Text.Trim().Length;
		int length2 = TxtBody.Text.Trim().Length;
		TxtTitleCount.Text = LanguageManager.T("fb.count", length, 120);
		TxtBodyCount.Text = LanguageManager.T("fb.count", length2, 3000);
		TxtTitleCount.Foreground = ((length > 0 && length < 5) ? WarnBrush() : MutedBrush());
		TxtBodyCount.Foreground = ((length2 > 0 && length2 < 15) ? WarnBrush() : MutedBrush());
	}

	private void UpdateSendState()
	{
		int num = AppTelemetryService.FeedbackWaitSeconds(out var dailyLeft);
		if (_sending)
		{
			BtnSend.Content = Tr("fb.sending");
			BtnSend.IsEnabled = false;
		}
		else if (num > 0)
		{
			BtnSend.Content = LanguageManager.T("fb.wait", num);
			BtnSend.IsEnabled = false;
		}
		else
		{
			BtnSend.Content = Tr("fb.send");
			BtnSend.IsEnabled = true;
		}
		if (!string.IsNullOrEmpty(_sendNote))
		{
			TxtSendStatus.Text = _sendNote;
			TxtSendStatus.Foreground = _sendNoteBrush ?? MutedBrush();
		}
		else if (dailyLeft == 0)
		{
			TxtSendStatus.Text = LanguageManager.T("fb.e.daily_limit", 8);
			TxtSendStatus.Foreground = WarnBrush();
		}
		else
		{
			TxtSendStatus.Text = ((dailyLeft == int.MaxValue) ? "" : LanguageManager.T("fb.left", dailyLeft));
			TxtSendStatus.Foreground = MutedBrush();
		}
	}

	private void SetNote(string text, Brush brush)
	{
		_sendNote = text ?? "";
		_sendNoteBrush = brush;
		UpdateSendState();
	}

	private string Validate(out Control focus)
	{
		focus = null;
		int length = TxtTitle.Text.Trim().Length;
		int length2 = TxtBody.Text.Trim().Length;
		if (length < 5 || length > 120)
		{
			focus = TxtTitle;
			return LanguageManager.T("fb.v.title", 5, 120);
		}
		if (length2 < 15 || length2 > 3000)
		{
			focus = TxtBody;
			return LanguageManager.T("fb.v.body", 15, 3000);
		}
		string text = TxtEmail.Text.Trim();
		if (text.Length > 0 && !EmailRx.IsMatch(text))
		{
			focus = TxtEmail;
			return Tr("fb.v.email");
		}
		if (_captchaToken.Length == 0)
		{
			focus = BtnCaptchaReload;
			return Tr("fb.e.captcha_load");
		}
		if (TxtCaptcha.Text.Trim().Length == 0)
		{
			focus = TxtCaptcha;
			return Tr("fb.v.captcha");
		}
		return null;
	}

	private static string ErrorText(string code)
	{
		switch (code)
		{
		case "captcha_expired":
		case "cooldown":
		case "too_long":
		case "duplicate":
		case "too_short":
		case "blocked":
		case "network":
		case "captcha_wrong":
		case "captcha_required":
		case "rate_limited":
		case "unknown_installation":
		case "busy":
			return Tr("fb.e." + code);
		case "daily_limit":
			return LanguageManager.T("fb.e.daily_limit", 8);
		case "too_many_images":
			return L("Tối đa " + 3 + " ảnh mỗi đề xuất.", "At most " + 3 + " images per suggestion.");
		case "image_too_large":
			return L("Ảnh quá dung lượng cho phép (1,5 MB / ảnh, 4 MB / đề xuất).", "Images exceed the size limit (1.5 MB each, 4 MB total).");
		case "bad_image":
			return L("Ảnh không hợp lệ - chỉ nhận PNG / JPG / WEBP.", "Invalid image - only PNG / JPG / WEBP are accepted.");
		default:
			return LanguageManager.T("fb.e.other", string.IsNullOrEmpty(code) ? "?" : code);
		}
	}

	private async void BtnSend_Click(object sender, RoutedEventArgs e)
	{
		if (_sending)
		{
			return;
		}
		string text = Validate(out var focus);
		if (text != null)
		{
			SetNote(text, WarnBrush());
			focus?.Focus();
			return;
		}
		if ((DateTime.UtcNow - _captchaAt).TotalSeconds > 540.0)
		{
			SetNote(Tr("fb.e.captcha_expired"), WarnBrush());
			LoadCaptchaAsync();
			return;
		}
		string captchaToken = _captchaToken;
		string text2 = TxtCaptcha.Text;
		_sending = true;
		UpdateSendState();
		SetNote("", null);
		try
		{
			FeedbackResult feedbackResult = await AppTelemetryService.SubmitFeedbackAsync(SelectedKind, TxtTitle.Text, TxtBody.Text, TxtEmail.Text, ChkSystem.IsChecked == true, captchaToken, text2, _images, _cts.Token);
			if (!IsLoaded)
			{
				return;
			}
			if (feedbackResult.Ok)
			{
				_sending = false;
				TxtTitle.Clear();
				TxtBody.Clear();
				_images.Clear();
				RefreshImages();
				SetNote(LanguageManager.T("fb.ok", feedbackResult.Id), OkBrush());
				_mineLoaded = false;
			}
			else
			{
				_sending = false;
				SetNote(ErrorText(feedbackResult.Error), ErrBrush());
				if (feedbackResult.Error.StartsWith("captcha", StringComparison.Ordinal))
				{
					TxtCaptcha.Focus();
				}
			}
			if (feedbackResult.Error != "cooldown" && feedbackResult.Error != "daily_limit")
			{
				LoadCaptchaAsync();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("FeedbackWindow.Send", ex);
			_sending = false;
			SetNote(ErrorText("network"), ErrBrush());
		}
		finally
		{
			_sending = false;
			UpdateSendState();
		}
	}

	private void BtnAddImage_Click(object sender, RoutedEventArgs e)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = L("Ảnh (PNG, JPG, WEBP, BMP)|*.png;*.jpg;*.jpeg;*.webp;*.bmp", "Images (PNG, JPG, WEBP, BMP)|*.png;*.jpg;*.jpeg;*.webp;*.bmp"),
			Multiselect = true
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		string[] fileNames = openFileDialog.FileNames;
		foreach (string text in fileNames)
		{
			if (_images.Count >= 3)
			{
				break;
			}
			try
			{
				if (new FileInfo(text).Length > 26214400)
				{
					SetNote(L("Ảnh quá lớn (trên 25 MB).", "Image too large (over 25 MB)."), WarnBrush());
					continue;
				}
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.UriSource = new Uri(text);
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				AddImage(bitmapImage, Path.GetFileName(text));
			}
			catch (Exception ex)
			{
				Diag.Silent("Feedback.AddImage", ex);
				SetNote(L("Không đọc được ảnh: ", "Could not read image: ") + Path.GetFileName(text), WarnBrush());
			}
		}
	}

	private void BtnPasteImage_Click(object sender, RoutedEventArgs e)
	{
		PasteImage();
	}

	private void PasteImage()
	{
		try
		{
			if (!Clipboard.ContainsImage())
			{
				SetNote(L("Bộ nhớ tạm chưa có ảnh - chụp màn hình bằng Win + Shift + S rồi bấm lại.", "No image on the clipboard - take a screenshot with Win + Shift + S and try again."), WarnBrush());
				return;
			}
			BitmapSource image = Clipboard.GetImage();
			if (image != null)
			{
				AddImage(image, "anh-chup-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".png");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.Paste", ex);
		}
	}

	private void AddImage(BitmapSource src, string name)
	{
		if (_images.Count >= 3)
		{
			SetNote(L("Tối đa ", "At most ") + 3 + L(" ảnh.", " images."), WarnBrush());
			return;
		}
		BitmapSource b = src;
		double num = Math.Max(src.PixelWidth, src.PixelHeight);
		if (num > 1920.0)
		{
			double num2 = 1920.0 / num;
			b = new TransformedBitmap(src, new ScaleTransform(num2, num2));
		}
		byte[] array = Encode(new PngBitmapEncoder(), b);
		if (array.Length > 1228800)
		{
			array = Encode(new JpegBitmapEncoder
			{
				QualityLevel = 85
			}, b);
		}
		if (array.Length > 1572864)
		{
			array = Encode(new JpegBitmapEncoder
			{
				QualityLevel = 70
			}, b);
		}
		if (array.Length > 1572864)
		{
			SetNote(L("Ảnh vẫn quá 1,5 MB sau khi nén.", "Image still exceeds 1.5 MB after compression."), WarnBrush());
			return;
		}
		long num3 = array.Length;
		foreach (AppTelemetryService.FeedbackImage image in _images)
		{
			num3 += image.Data.Length;
		}
		if (num3 > 4194304)
		{
			SetNote(L("Tổng dung lượng ảnh vượt 4 MB.", "Total image size exceeds 4 MB."), WarnBrush());
			return;
		}
		_images.Add(new AppTelemetryService.FeedbackImage
		{
			Name = (name ?? "anh.png"),
			Data = array
		});
		RefreshImages();
	}

	private static byte[] Encode(BitmapEncoder enc, BitmapSource b)
	{
		BitmapSource source = b;
		if (enc is JpegBitmapEncoder && b.Format != PixelFormats.Bgr24 && b.Format != PixelFormats.Bgr32)
		{
			source = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0.0);
		}
		enc.Frames.Add(BitmapFrame.Create(source));
		using MemoryStream memoryStream = new MemoryStream();
		enc.Save(memoryStream);
		return memoryStream.ToArray();
	}

	private void RefreshImages()
	{
		for (int num = ImgPanel.Children.Count - 1; num >= 0; num--)
		{
			if (ImgPanel.Children[num] is Border)
			{
				ImgPanel.Children.RemoveAt(num);
			}
		}
		int num2 = 0;
		AppTelemetryService.FeedbackImage[] array = _images.ToArray();
		foreach (AppTelemetryService.FeedbackImage feedbackImage in array)
		{
			Image image = new Image
			{
				Height = 48.0,
				MaxWidth = 90.0,
				Stretch = Stretch.Uniform
			};
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.DecodePixelHeight = 96;
				bitmapImage.StreamSource = new MemoryStream(feedbackImage.Data);
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				image.Source = bitmapImage;
			}
			catch (Exception ex)
			{
				Diag.Silent("FeedbackWindow.Catch", ex);
			}
			TextBlock element = new TextBlock
			{
				Text = feedbackImage.Data.Length / 1024 + " KB",
				FontSize = 11.0,
				Margin = new Thickness(6.0, 0.0, 4.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			Button button = new Button
			{
				Content = "✕",
				Padding = new Thickness(6.0, 0.0, 6.0, 1.0),
				ToolTip = L("Bỏ ảnh này", "Remove this image")
			};
			AppTelemetryService.FeedbackImage target = feedbackImage;
			button.Click += (object s, RoutedEventArgs e) =>
			{
				_images.Remove(target);
				RefreshImages();
			};
			StackPanel child = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Children = 
				{
					(UIElement)image,
					(UIElement)element,
					(UIElement)button
				}
			};
			Border border = new Border
			{
				Child = child,
				Padding = new Thickness(4.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
				CornerRadius = new CornerRadius(6.0),
				BorderThickness = new Thickness(1.0)
			};
			border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			ImgPanel.Children.Insert(num2++, border);
		}
		Button btnAddImage = BtnAddImage;
		bool isEnabled = (BtnPasteImage.IsEnabled = _images.Count < 3);
		btnAddImage.IsEnabled = isEnabled;
		ApplyImageTexts();
	}

	private void ApplyImageTexts()
	{
		LblImages.Text = L("Ảnh chụp màn hình (không bắt buộc)", "Screenshots (optional)");
		BtnAddImage.Content = L("\ud83d\uddbc  Chọn ảnh...", "\ud83d\uddbc  Choose image...");
		BtnPasteImage.Content = L("\ud83d\udccb  Dán ảnh (Ctrl+V)", "\ud83d\udccb  Paste image (Ctrl+V)");
		TxtImgHint.Text = L($"Tối đa {3} ảnh, mỗi ảnh tự nén còn ≤ 1,5 MB (tổng ≤ 4 MB). Chụp nhanh: Win + Shift + S rồi Ctrl+V. Đang có {_images.Count} ảnh.", $"Up to {3} images, each auto-compressed to ≤ 1.5 MB (total ≤ 4 MB). Quick capture: Win + Shift + S then Ctrl+V. {_images.Count} attached.");
	}

	private void BtnCaptchaReload_Click(object sender, RoutedEventArgs e)
	{
		LoadCaptchaAsync();
	}

	private async Task LoadCaptchaAsync()
	{
		if (_captchaLoading)
		{
			return;
		}
		_captchaLoading = true;
		_captchaToken = "";
		BtnCaptchaReload.IsEnabled = false;
		ImgCaptcha.Source = null;
		TxtCaptchaQuestion.Text = "";
		TxtCaptchaState.Text = Tr("fb.loading");
		TxtCaptcha.Text = "";
		try
		{
			FeedbackCaptcha feedbackCaptcha = await AppTelemetryService.GetFeedbackCaptchaAsync(_cts.Token);
			if (!IsLoaded)
			{
				return;
			}
			if (feedbackCaptcha == null)
			{
				TxtCaptchaState.Text = Tr("fb.e.captcha_load");
				return;
			}
			if (feedbackCaptcha.Image != null)
			{
				BitmapImage bitmapImage = new BitmapImage();
				using (MemoryStream streamSource = new MemoryStream(feedbackCaptcha.Image))
				{
					bitmapImage.BeginInit();
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.StreamSource = streamSource;
					bitmapImage.EndInit();
				}
				bitmapImage.Freeze();
				ImgCaptcha.Source = bitmapImage;
			}
			else
			{
				TxtCaptchaQuestion.Text = feedbackCaptcha.Question;
			}
			TxtCaptchaState.Text = "";
			_captchaToken = feedbackCaptcha.Token;
			_captchaAt = DateTime.UtcNow;
		}
		catch (Exception ex)
		{
			Diag.Silent("FeedbackWindow.Captcha", ex);
			if (IsLoaded)
			{
				TxtCaptchaState.Text = Tr("fb.e.captcha_load");
			}
		}
		finally
		{
			_captchaLoading = false;
			BtnCaptchaReload.IsEnabled = true;
		}
	}

	private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (e.OriginalSource == Tabs)
		{
			if (Tabs.SelectedItem == TabMine && !_mineLoaded)
			{
				LoadMineAsync();
			}
			else if (Tabs.SelectedItem == TabPublic && !_publicLoaded)
			{
				LoadPublicAsync();
			}
		}
	}

	private void BtnReloadMine_Click(object sender, RoutedEventArgs e)
	{
		LoadMineAsync();
	}

	private void BtnReloadPublic_Click(object sender, RoutedEventArgs e)
	{
		LoadPublicAsync();
	}

	private async Task LoadMineAsync()
	{
		if (_mineLoading)
		{
			return;
		}
		_mineLoading = true;
		BtnReloadMine.IsEnabled = false;
		TxtMineStatus.Text = Tr("fb.loading");
		try
		{
			List<FeedbackItem> list = await AppTelemetryService.GetMyFeedbackAsync(_cts.Token);
			if (!IsLoaded)
			{
				return;
			}
			if (list == null)
			{
				TxtMineStatus.Text = Tr("fb.loadfail");
				return;
			}
			List<FeedbackRow> list2 = new List<FeedbackRow>();
			foreach (FeedbackItem item in list)
			{
				list2.Add(new FeedbackRow(item, publicList: false));
			}
			ListMine.ItemsSource = list2;
			TxtMineStatus.Text = ((list2.Count == 0) ? Tr("fb.mine.empty") : LanguageManager.T("fb.mine.count", list2.Count));
			_mineLoaded = true;
			AppTelemetryService.MarkFeedbackRepliesSeen(list);
			TabMine.Header = Tr("fb.tab.mine");
		}
		catch (Exception ex)
		{
			Diag.Silent("FeedbackWindow.Mine", ex);
			TxtMineStatus.Text = Tr("fb.loadfail");
		}
		finally
		{
			_mineLoading = false;
			BtnReloadMine.IsEnabled = true;
		}
	}

	private async Task LoadPublicAsync()
	{
		if (_publicLoading)
		{
			return;
		}
		_publicLoading = true;
		BtnReloadPublic.IsEnabled = false;
		TxtPublicStatus.Text = Tr("fb.loading");
		try
		{
			List<FeedbackItem> list = await AppTelemetryService.GetPublicFeedbackAsync(_cts.Token);
			if (!IsLoaded)
			{
				return;
			}
			if (list == null)
			{
				TxtPublicStatus.Text = Tr("fb.loadfail");
				return;
			}
			List<FeedbackRow> list2 = new List<FeedbackRow>();
			foreach (FeedbackItem item in list)
			{
				list2.Add(new FeedbackRow(item, publicList: true));
			}
			ListPublic.ItemsSource = list2;
			TxtPublicStatus.Text = ((list2.Count == 0) ? Tr("fb.public.empty") : LanguageManager.T("fb.public.count", list2.Count));
			_publicLoaded = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("FeedbackWindow.Public", ex);
			TxtPublicStatus.Text = Tr("fb.loadfail");
		}
		finally
		{
			_publicLoading = false;
			BtnReloadPublic.IsEnabled = true;
		}
	}

	private async void Vote_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is Button { DataContext: var dataContext } btn) || !(dataContext is FeedbackRow { Busy: false } row))
		{
			return;
		}
		row.Busy = true;
		btn.IsEnabled = false;
		try
		{
			bool want = !row.Voted;
			int num = await AppTelemetryService.VoteFeedbackAsync(row.Id, want, _cts.Token);
			if (IsLoaded)
			{
				if (num < 0)
				{
					TxtPublicStatus.Text = Tr("fb.vote.fail");
				}
				else
				{
					row.SetVote(want, num);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("FeedbackWindow.Vote", ex);
			TxtPublicStatus.Text = Tr("fb.vote.fail");
		}
		finally
		{
			row.Busy = false;
			btn.IsEnabled = true;
		}
	}

	private void BtnClose_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private Brush ThemeBrush(string key, Color fallback)
	{
		return (TryFindResource(key) as Brush) ?? new SolidColorBrush(fallback);
	}

	private Brush MutedBrush()
	{
		return ThemeBrush("TextMutedBrush", Colors.Gray);
	}

	private Brush WarnBrush()
	{
		return ThemeBrush("WarnBrush", Colors.DarkOrange);
	}

	private Brush ErrBrush()
	{
		return ThemeBrush("ErrBrush", Colors.IndianRed);
	}

	private Brush OkBrush()
	{
		return ThemeBrush("OkBrush", Colors.SeaGreen);
	}
}
