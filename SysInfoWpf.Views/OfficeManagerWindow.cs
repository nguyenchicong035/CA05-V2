using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using SysInfoWpf.Controls.Wizard;
using SysInfoWpf.Services;
using SysInfoWpf.Services.NewPc;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Views;

internal sealed class OfficeManagerWindow : Window
{
	private sealed class InvRow
	{
		public string Name { get; set; }

		public string Version { get; set; }

		public string Arch { get; set; }

		public string Source { get; set; }

		public string Langs { get; set; }

		public string State { get; set; }
	}

	private static class OfficeTemplateCom
	{
		internal sealed record Result(string Path, string Backup, List<string> Mismatch, string Error);

		internal static Task<Result> RunAsync(OfficeConvApp app, WordFormatPreset p)
		{
			TaskCompletionSource<Result> tcs = new TaskCompletionSource<Result>();
			Thread thread = new Thread(() =>
			{
				try
				{
					tcs.SetResult(Run(app, p));
				}
				catch (Exception exception)
				{
					tcs.SetException(exception);
				}
			});
			thread.IsBackground = true;
			thread.Name = "OfficeTemplate";
			thread.SetApartmentState(ApartmentState.STA);
			thread.Start();
			return tcs.Task;
		}

		private static dynamic Open(OfficeConvApp app)
		{
			bool flag = app == OfficeConvApp.Excel;
			dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID(flag ? "Excel.Application" : "PowerPoint.Application") ?? throw new InvalidOperationException(flag ? L("Máy chưa có Microsoft Excel.", "Microsoft Excel is not installed on this PC.") : L("Máy chưa có Microsoft PowerPoint.", "Microsoft PowerPoint is not installed on this PC.")));
			int num = -1;
			try
			{
				val.AutomationSecurity = 3;
				num = (int)val.AutomationSecurity;
			}
			catch
			{
			}
			if (num != 3)
			{
				OfficeTemplateCom.Close(val);
				throw new InvalidOperationException(L("Không tắt được macro của Office (chính sách tổ chức?) — dừng, không ghi gì.", "Could not turn off Office macros (organization policy?) — stopped, nothing written."));
			}
			if (flag)
			{
				try
				{
					val.EnableEvents = false;
				}
				catch
				{
				}
				try
				{
					val.DisplayAlerts = false;
				}
				catch
				{
				}
				try
				{
					val.Visible = false;
				}
				catch
				{
				}
			}
			else
			{
				try
				{
					val.DisplayAlerts = 1;
				}
				catch
				{
				}
			}
			return val;
		}

		private static void Close(dynamic a)
		{
			try
			{
				a.Quit();
			}
			catch
			{
			}
			try
			{
				Marshal.FinalReleaseComObject(a);
			}
			catch
			{
			}
		}

		private static string Dir(OfficeConvApp app)
		{
			string personalTemplates = null;
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Office\\16.0\\" + ((app == OfficeConvApp.Excel) ? "Excel" : "PowerPoint") + "\\Options", writable: false);
				personalTemplates = registryKey?.GetValue("PersonalTemplates") as string;
			}
			catch
			{
			}
			return OfficeTemplatePreset.TemplateDir(personalTemplates, Environment.GetFolderPath(Environment.SpecialFolder.Personal));
		}

		private static Result Run(OfficeConvApp app, WordFormatPreset p)
		{
			bool flag = app == OfficeConvApp.Excel;
			string backup = null;
			string text2;
			try
			{
				string text = Dir(app);
				Directory.CreateDirectory(text);
				text2 = System.IO.Path.Combine(text, flag ? "CA05-A4-VN.xltx" : "CA05-A4-VN.potx");
				backup = WordFormatPreset.MoveOldToBackup(text2, DateTime.Now);
			}
			catch (Exception ex)
			{
				return new Result(null, backup, new List<string>(), L("Không tạo được thư mục mẫu: " + Err(ex), "Could not prepare the template folder: " + Err(ex)));
			}
			dynamic val = Open(app);
			try
			{
				if (flag)
				{
					dynamic val2 = val.Workbooks.Add();
					try
					{
						dynamic val3 = val2.Worksheets[1].PageSetup;
						val3.PaperSize = 9;
						val3.TopMargin = WordFormatPreset.CmToPoints(p.TopCm);
						val3.BottomMargin = WordFormatPreset.CmToPoints(p.BottomCm);
						val3.LeftMargin = WordFormatPreset.CmToPoints(p.LeftCm);
						val3.RightMargin = WordFormatPreset.CmToPoints(p.RightCm);
						dynamic val4 = val2.Styles["Normal"];
						val4.Font.Name = p.Font;
						val4.Font.Size = p.SizePt;
						val2.SaveAs(Filename: text2, FileFormat: 54);
					}
					finally
					{
						try
						{
							val2.Close(false);
						}
						catch
						{
						}
						Marshal.FinalReleaseComObject(val2);
					}
				}
				else
				{
					dynamic val5 = val.Presentations.Add(0);
					try
					{
						val5.PageSetup.SlideSize = 3;
						dynamic val6 = val5.SlideMaster.Theme.ThemeFontScheme;
						val6.MajorFont.Item(1).Name = p.Font;
						val6.MinorFont.Item(1).Name = p.Font;
						val5.SaveAs(text2, 26);
					}
					finally
					{
						try
						{
							val5.Close();
						}
						catch
						{
						}
						Marshal.FinalReleaseComObject(val5);
					}
				}
			}
			catch (Exception ex2)
			{
				OfficeTemplateCom.Close(val);
				return new Result(null, backup, new List<string>(), WordFormatPreset.WriteError(L(Err(ex2) + " (máy chưa có máy in mặc định, thư mục bị tổ chức quản lý hoặc chỉ đọc?)", Err(ex2) + " (no default printer, folder managed by your organization or read-only?)"), backup));
			}
			OfficeTemplateCom.Close(val);
			dynamic val7 = Open(app);
			try
			{
				if (flag)
				{
					dynamic val8 = val7.Workbooks.Add(text2);
					try
					{
						dynamic val9 = val8.Worksheets[1].PageSetup;
						dynamic val10 = val8.Styles["Normal"];
						OfficeTemplatePreset.ExcelReadBack r = new OfficeTemplatePreset.ExcelReadBack(Convert.ToInt32(val9.PaperSize), (string)val10.Font.Name, Convert.ToDouble(val10.Font.Size), Convert.ToDouble(val9.TopMargin), Convert.ToDouble(val9.BottomMargin), Convert.ToDouble(val9.LeftMargin), Convert.ToDouble(val9.RightMargin));
						return new Result(text2, backup, OfficeTemplatePreset.ExcelMismatches(p, r), null);
					}
					finally
					{
						try
						{
							val8.Close(false);
						}
						catch
						{
						}
						Marshal.FinalReleaseComObject(val8);
					}
				}
				dynamic val11 = val7.Presentations.Open(FileName: text2, ReadOnly: -1, Untitled: -1, WithWindow: 0);
				try
				{
					dynamic val12 = val11.SlideMaster.Theme.ThemeFontScheme;
					OfficeTemplatePreset.PowerPointReadBack r2 = new OfficeTemplatePreset.PowerPointReadBack(Convert.ToInt32(val11.PageSetup.SlideSize), (string)val12.MajorFont.Item(1).Name, (string)val12.MinorFont.Item(1).Name);
					return new Result(text2, backup, OfficeTemplatePreset.PowerPointMismatches(p, r2), null);
				}
				finally
				{
					try
					{
						val11.Close();
					}
					catch
					{
					}
					Marshal.FinalReleaseComObject(val11);
				}
			}
			catch (Exception ex3)
			{
				return new Result(text2, backup, new List<string> { L("không đọc lại được (" + Err(ex3) + ")", "could not read back (" + Err(ex3) + ")") }, null);
			}
			finally
			{
				OfficeTemplateCom.Close(val7);
			}
		}
	}

	private static class WordFormatCom
	{
		internal sealed record Result(string Path, string Backup, List<string> Mismatch, string Error);

		internal static Task<Result> RunAsync(WordFormatPreset p, bool toNormal)
		{
			TaskCompletionSource<Result> tcs = new TaskCompletionSource<Result>();
			Thread thread = new Thread(() =>
			{
				try
				{
					tcs.SetResult(Run(p, toNormal));
				}
				catch (Exception exception)
				{
					tcs.SetException(exception);
				}
			});
			thread.IsBackground = true;
			thread.Name = "WordFormat";
			thread.SetApartmentState(ApartmentState.STA);
			thread.Start();
			return tcs.Task;
		}

		private static dynamic Open()
		{
			dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("Word.Application") ?? throw new InvalidOperationException(L("Máy chưa có Microsoft Word.", "Microsoft Word is not installed on this PC.")));
			int num = -1;
			try
			{
				val.AutomationSecurity = 3;
				num = (int)val.AutomationSecurity;
			}
			catch
			{
			}
			if (num != 3)
			{
				WordFormatCom.Close(val);
				throw new InvalidOperationException(L("Không tắt được macro của Word (chính sách tổ chức?) — dừng, không ghi gì.", "Could not turn off Word macros (organization policy?) — stopped, nothing written."));
			}
			try
			{
				val.WordBasic.DisableAutoMacros(1);
			}
			catch
			{
			}
			try
			{
				val.DisplayAlerts = 0;
			}
			catch
			{
			}
			try
			{
				val.Visible = false;
			}
			catch
			{
			}
			return val;
		}

		private static void Close(dynamic a)
		{
			try
			{
				a.Quit(0);
			}
			catch
			{
			}
			try
			{
				Marshal.FinalReleaseComObject(a);
			}
			catch
			{
			}
		}

		private static void Apply(dynamic d, WordFormatPreset p)
		{
			d.PageSetup.PaperSize = 7;
			d.PageSetup.TopMargin = (float)WordFormatPreset.CmToPoints(p.TopCm);
			d.PageSetup.BottomMargin = (float)WordFormatPreset.CmToPoints(p.BottomCm);
			d.PageSetup.LeftMargin = (float)WordFormatPreset.CmToPoints(p.LeftCm);
			d.PageSetup.RightMargin = (float)WordFormatPreset.CmToPoints(p.RightCm);
			dynamic val = d.Styles[-1];
			val.Font.Name = p.Font;
			val.Font.Size = (float)p.SizePt;
			val.ParagraphFormat.LineSpacingRule = 5;
			val.ParagraphFormat.LineSpacing = (float)WordFormatPreset.LineSpacingPoints(p.LineSpacing);
		}

		private static WordFormatPreset.ReadBack Read(dynamic d)
		{
			dynamic val = d.Styles[-1];
			return new WordFormatPreset.ReadBack(Convert.ToInt32(d.PageSetup.PaperSize), (string)val.Font.Name, Convert.ToDouble(val.Font.Size), Convert.ToInt32(val.ParagraphFormat.LineSpacingRule), Convert.ToDouble(val.ParagraphFormat.LineSpacing), Convert.ToDouble(d.PageSetup.TopMargin), Convert.ToDouble(d.PageSetup.BottomMargin), Convert.ToDouble(d.PageSetup.LeftMargin), Convert.ToDouble(d.PageSetup.RightMargin));
		}

		private static Result Run(WordFormatPreset p, bool toNormal)
		{
			string text = null;
			dynamic val = Open();
			string text2;
			try
			{
				if (toNormal)
				{
					text2 = (string)val.NormalTemplate.FullName;
					if (File.Exists(text2))
					{
						text = WordFormatPreset.BackupName(text2, DateTime.Now);
						File.Copy(text2, text, overwrite: false);
					}
					dynamic val2 = val.NormalTemplate.OpenAsDocument();
					try
					{
						WordFormatCom.Apply(val2, p);
						val2.Save();
					}
					finally
					{
						try
						{
							val2.Close(0);
						}
						catch
						{
						}
						Marshal.FinalReleaseComObject(val2);
					}
				}
				else
				{
					string text3 = null;
					try
					{
						text3 = (string)val.Options.DefaultFilePath(2);
					}
					catch
					{
					}
					if (string.IsNullOrWhiteSpace(text3))
					{
						text3 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Templates");
					}
					Directory.CreateDirectory(text3);
					text2 = System.IO.Path.Combine(text3, "CA05-A4-VN.dotx");
					text = WordFormatPreset.MoveOldToBackup(text2, DateTime.Now);
					dynamic val3 = val.Documents.Add();
					try
					{
						WordFormatCom.Apply(val3, p);
						val3.SaveAs2(FileName: text2, FileFormat: 14, AddToRecentFiles: false);
					}
					finally
					{
						try
						{
							val3.Close(0);
						}
						catch
						{
						}
						Marshal.FinalReleaseComObject(val3);
					}
				}
			}
			catch (Exception ex)
			{
				WordFormatCom.Close(val);
				return new Result(null, text, new List<string>(), WordFormatPreset.WriteError(L(Err(ex) + " (thư mục mẫu bị chuyển hướng, do tổ chức quản lý hoặc không ghi được?)", Err(ex) + " (template folder redirected, managed by your organization or read-only?)"), text));
			}
			WordFormatCom.Close(val);
			dynamic val4 = Open();
			try
			{
				dynamic val5 = (toNormal ? val4.Documents.Add() : val4.Documents.Add(Template: text2));
				try
				{
					return new Result(text2, text, p.Mismatches(WordFormatCom.Read(val5)), null);
				}
				finally
				{
					try
					{
						val5.Close(0);
					}
					catch
					{
					}
					Marshal.FinalReleaseComObject(val5);
				}
			}
			catch (Exception ex2)
			{
				return new Result(text2, text, new List<string> { L("không đọc lại được (" + Err(ex2) + ")", "could not read back (" + Err(ex2) + ")") }, null);
			}
			finally
			{
				WordFormatCom.Close(val4);
			}
		}
	}

	private sealed class UninstallFlow : IWizardFlow
	{
		private readonly OfficeManagerWindow _w;

		public (string Vi, string En) Title => (Vi: "Gỡ cài đặt Office", En: "Uninstall Office");

		public PickMode Mode => PickMode.Multi;

		public IReadOnlyList<ChipItem> Chips => Array.Empty<ChipItem>();

		public UninstallFlow(OfficeManagerWindow w)
		{
			_w = w;
		}

		public Task<IReadOnlyList<PickCardItem>> LoadAsync(CancellationToken ct)
		{
			return Task.FromResult(_w.UninstallItems());
		}

		public bool Matches(PickCardItem item, string chipKey, string search)
		{
			if (search.Length != 0)
			{
				return item.Title.Contains(search, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		public string PrimaryText(int n)
		{
			if (n != 0)
			{
				return L($"Gỡ {n} mục", $"Remove {n} items");
			}
			return L("Chọn bản Office cần gỡ", "Pick the Office to remove");
		}

		public void BuildReview(ReviewPage page, IReadOnlyList<PickCardItem> picked)
		{
			_w.BuildUnReview(page, picked);
		}

		public Task RunAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
		{
			return _w.RunUninstallAsync(picked, progress, ct);
		}
	}

	private static readonly OfficeStage[] Stages = new OfficeStage[8]
	{
		OfficeStage.CheckSystem,
		OfficeStage.CheckOffice,
		OfficeStage.VerifyConfig,
		OfficeStage.DownloadOdt,
		OfficeStage.DownloadOffice,
		OfficeStage.Install,
		OfficeStage.Verify,
		OfficeStage.Done
	};

	private readonly Brush _fg;

	private readonly Brush _sub;

	private readonly Brush _warn;

	private readonly Brush _ok;

	private readonly Brush _err;

	private readonly Brush _card;

	private readonly Brush _line;

	private readonly Brush _accent;

	private readonly Brush _accentSoft;

	private readonly IOfficeDetector _detector = new OfficeDetectService();

	private readonly TabControl _tabs = new TabControl();

	private TabItem _tabInstall;

	private TabItem _tabUninstall;

	private TabItem _tabInspect;

	private readonly bool _os64 = Environment.Is64BitOperatingSystem;

	private readonly StepHeader _steps = new StepHeader
	{
		Visibility = Visibility.Collapsed
	};

	private readonly ChipBar _prodChips = new ChipBar
	{
		Margin = new Thickness(2.0, 0.0, 2.0, 8.0)
	};

	private readonly PickCardGrid _products = new PickCardGrid
	{
		Mode = PickMode.Single,
		MinCell = 210.0
	};

	private readonly PickCardGrid _appGrid = new PickCardGrid
	{
		Mode = PickMode.Multi,
		MinCell = 150.0
	};

	private readonly SelectionBar _bar = new SelectionBar();

	private Button _btnQuick;

	private readonly FrameworkElement _pickPage;

	private List<PickCardItem> _prodItems = new List<PickCardItem>();

	private List<PickCardItem> _appItems = new List<PickCardItem>();

	private string _prodChip = "";

	private bool _restoring;

	private readonly TextBlock _existing = new TextBlock();

	private readonly TextBlock _conflicts = new TextBlock();

	private readonly TextBlock _productNote = new TextBlock();

	private readonly TextBlock _configError = new TextBlock();

	private readonly ComboBox _lang = new ComboBox();

	private readonly ComboBox _arch = new ComboBox();

	private readonly CheckBox _volume = new CheckBox();

	private readonly CheckBox _keepCache = new CheckBox();

	private readonly CheckBox _downloadOnly = new CheckBox();

	private readonly CheckBox _desktopLnk = new CheckBox();

	private readonly ComboBox _deployChannel = new ComboBox();

	private readonly Dictionary<string, CheckBox> _addOns = new Dictionary<string, CheckBox>();

	private readonly TextBox _cacheDir = new TextBox();

	private readonly TextBlock _diskInfo = new TextBlock();

	private readonly Button _btnPortal;

	private readonly TextBlock _archHint = new TextBlock();

	private readonly TextBlock _reviewSize = new TextBlock();

	private readonly TextBlock _reviewWarnText = new TextBlock();

	private Border _reviewWarn;

	private InstalledOffice _installed;

	private readonly ReviewPage _review = new ReviewPage
	{
		Visibility = Visibility.Collapsed
	};

	private readonly ProgressPage _runPage = new ProgressPage
	{
		Visibility = Visibility.Collapsed
	};

	private readonly StackPanel _pRun = new StackPanel();

	private readonly StackPanel _pResult = new StackPanel();

	private readonly Dictionary<OfficeStage, TextBlock> _stageRows = new Dictionary<OfficeStage, TextBlock>();

	private readonly ProgressBar _bar3 = new ProgressBar
	{
		Height = 8.0,
		Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
	};

	private readonly TextBlock _bytes = new TextBlock();

	private readonly TextBox _log = new TextBox();

	private readonly TextBox _techLog = new TextBox();

	private readonly TextBlock _dlLine = new TextBlock();

	private readonly TextBlock _instLine = new TextBlock();

	private DispatcherTimer _runTimer;

	private DateTime _runStart;

	private long _officeBase = -1L;

	private long _officeNow;

	private double _dlPct;

	private double _instPct;

	private readonly OfficeDownloadMeter _meter = new OfficeDownloadMeter();

	private readonly Stopwatch _meterClock = new Stopwatch();

	private bool _officeMeasuring;

	private CancellationTokenSource _cts;

	private OfficeStage _stage;

	private readonly StackPanel _resultLines = new StackPanel();

	private readonly TextBlock _errTitle = new TextBlock();

	private readonly TextBlock _errCause = new TextBlock();

	private readonly TextBlock _errFix = new TextBlock();

	private readonly Border _errBox;

	private readonly Button _btnWord;

	private readonly TextBlock _status = new TextBlock();

	private OfficeInstallRequest _request;

	private OfficeWizardStep _step;

	private readonly TextBlock _sumProduct = new TextBlock();

	private readonly TextBlock _sumApps = new TextBlock();

	private readonly TextBlock _sumArch = new TextBlock();

	private readonly TextBlock _sumLang = new TextBlock();

	private readonly TextBlock _sumChannel = new TextBlock();

	private readonly TextBlock _sumSize = new TextBlock();

	private int _diskGen;

	private string _failDetail = "";

	private Button _btnClose;

	private UIElement _flowCard;

	private bool _readsStarted;

	private OfficeInventory _inventory;

	private bool _invLoading;

	private readonly ListView _invGrid = new ListView
	{
		MinHeight = 160.0
	};

	private readonly TextBlock _invInfo = new TextBlock();

	private readonly TextBlock _invLicense = new TextBlock();

	private Button _btnInspect;

	private readonly bool[] _flowDone = new bool[4];

	private readonly Border[] _flowDots = new Border[4];

	private readonly TextBlock[] _flowNums = new TextBlock[4];

	private readonly TextBlock[] _flowNames = new TextBlock[4];

	private Style _switchStyle;

	private static readonly Dictionary<string, ImageSource> _logoCache = new Dictionary<string, ImageSource>(StringComparer.Ordinal);

	private static readonly Lazy<string> _office16 = new Lazy<string>(() => OfficeDeployService.Office16Dir());

	private readonly IDictionary<string, string> _plan;

	private TabItem _tabTools;

	private readonly TextBlock _toolsNote = new TextBlock();

	private readonly TextBlock _toolsStatus = new TextBlock();

	private readonly ComboBox _channel = new ComboBox
	{
		Width = 220.0
	};

	private Button _btnChannel;

	private CancellationTokenSource _convCts;

	private readonly StackPanel _addinList = new StackPanel();

	private bool _autoOn;

	private readonly ChipBar _toolChips = new ChipBar
	{
		Margin = new Thickness(2.0, 0.0, 2.0, 4.0)
	};

	private readonly PickCardGrid _toolGrid = new PickCardGrid
	{
		Mode = PickMode.Action,
		MinCell = 210.0
	};

	private readonly TextBlock _toolChipNote = new TextBlock();

	private readonly ContentControl _toolDetail = new ContentControl();

	private readonly Dictionary<string, PickCardItem> _toolItems = new Dictionary<string, PickCardItem>(StringComparer.Ordinal);

	private readonly List<(string Key, string Vi, string En, string SubVi, string SubEn)> _toolGroups = new List<(string, string, string, string, string)>();

	private string _toolChip = "repair";

	private string _toolOpen;

	private ScrollViewer _toolsScroll;

	private PickCardItem _toolCur;

	private readonly TextBox _wfFont = new TextBox();

	private readonly TextBox _wfSize = new TextBox();

	private readonly TextBox _wfLine = new TextBox();

	private readonly TextBox _wfTop = new TextBox();

	private readonly TextBox _wfBottom = new TextBox();

	private readonly TextBox _wfLeft = new TextBox();

	private readonly TextBox _wfRight = new TextBox();

	private readonly TextBlock _wfPreview = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _wfStatus = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap
	};

	private Button _btnWfTemplate;

	private Button _btnWfDefault;

	private Button _btnWfExcel;

	private Button _btnWfPpt;

	private bool _wfBusy;

	private static readonly string[] OfficeProcs = new string[9] { "WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "ONENOTE", "MSACCESS", "MSPUB", "VISIO", "WINPROJ" };

	private static readonly TimeSpan C2RWatchLimit = TimeSpan.FromHours(3);

	private readonly TextBox _rollVer = new TextBox();

	private readonly ComboBox _langPick = new ComboBox();

	private readonly TextBlock _langNote = new TextBlock();

	private readonly TextBlock _stVersion = new TextBlock();

	private readonly TextBlock _stChannel = new TextBlock();

	private readonly TextBlock _stArch = new TextBlock();

	private readonly TextBlock _stLang = new TextBlock();

	private readonly TextBlock _stUpdates = new TextBlock();

	private readonly TextBlock _stLicense = new TextBlock();

	private Button _btnRoll;

	private Button _btnLangAdd;

	private Button _btnLangRemove;

	private Button _btnLicense;

	private bool _langBusy;

	private bool _chanBusy;

	private bool _c2rBusy;

	private static readonly TimeSpan LanguageSetupTimeout = TimeSpan.FromMinutes(90L);

	private bool _addinSync;

	private static readonly OfficeUninstallStage[] UnStages = new OfficeUninstallStage[6]
	{
		OfficeUninstallStage.CheckOffice,
		OfficeUninstallStage.CheckRunningApps,
		OfficeUninstallStage.PrepareTool,
		OfficeUninstallStage.Uninstalling,
		OfficeUninstallStage.CheckLeftovers,
		OfficeUninstallStage.Done
	};

	private bool _unFinished;

	private IOfficeUninstaller _uninstaller;

	private OfficeUninstallStage _unStage;

	private WizardHost _unHost;

	private FrameworkElement _unPage;

	private Button _btnUnBack;

	private UIElement _unOptions;

	private List<PickCardItem> _unPicked = new List<PickCardItem>();

	private bool _unRunnable;

	private IProgress<WizardItemState> _unProgress;

	private readonly StackPanel _planList = new StackPanel();

	private readonly TextBlock _unListInfo = new TextBlock();

	private readonly RadioButton _modeStd = new RadioButton();

	private readonly RadioButton _modeDeep = new RadioButton();

	private readonly CheckBox _deepConfirm = new CheckBox();

	private readonly Border _deepWarn = new Border();

	private readonly TextBlock _deepPst = new TextBlock();

	private DispatcherTimer _unTimer;

	private DateTime _unStart;

	private DateTime _unStageStart;

	private string _unDetail = "";

	private double _unShown;

	private long _unBaseBytes = -1L;

	private double _unMeasured;

	private bool _unMeasuring;

	private DateTime? _unTailStart;

	private const double UnTailThreshold = 0.97;

	private const int UnLongRunMinutes = 20;

	private IReadOnlyList<OfficeUninstallPlanItem> _unPlan = Array.Empty<OfficeUninstallPlanItem>();

	private static UserPrefs Prefs => UserPrefs.Current;

	private OfficeProduct Product => _prodItems.FirstOrDefault((PickCardItem i) => i.Selected)?.Tag as OfficeProduct;

	private OfficeArch Arch => (OfficeArch)((_arch.SelectedItem as ComboBoxItem)?.Tag ?? ((object)OfficeArch.Auto));

	private bool Busy
	{
		get
		{
			if (_step != OfficeWizardStep.Running)
			{
				return _unHost?.IsRunning ?? false;
			}
			return true;
		}
	}

	internal bool IsBusy => ToolsBusy;

	private IOfficeInventoryReader InventoryReader => _detector as IOfficeInventoryReader;

	private bool C2RInstalled
	{
		get
		{
			bool flag = _installed != null && _installed.Error.Length == 0;
			if (flag)
			{
				OfficeInstallKind kind = _installed.Kind;
				bool flag2 = ((kind == OfficeInstallKind.ClickToRun || kind == OfficeInstallKind.Both) ? true : false);
				flag = flag2;
			}
			return flag;
		}
	}

	private bool ToolsBusy
	{
		get
		{
			if (!Busy && !_langBusy && !_chanBusy)
			{
				return _c2rBusy;
			}
			return true;
		}
	}

	private static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

	private static string RoamingData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

	private OfficeUninstallMode UnMode
	{
		get
		{
			if (_modeDeep.IsChecked != true)
			{
				return OfficeUninstallMode.Standard;
			}
			return OfficeUninstallMode.DeepOfficial;
		}
	}

	internal event Action<int> SectionChanged;

	internal event Action PlanChanged;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void AddDesktopShortcutsLine()
	{
		try
		{
			OfficeDesktopShortcuts.Result result = OfficeDesktopShortcuts.Create();
			string text = string.Join(", ", result.Created);
			string text2 = string.Join(", ", result.AlreadyThere);
			string s;
			if (result.Created.Count > 0)
			{
				s = L("Đã tạo lối tắt ngoài Desktop: " + text, "Desktop shortcuts created: " + text);
			}
			else
			{
				s = ((result.AlreadyThere.Count > 0) ? L("Lối tắt Desktop đã có sẵn: " + text2, "Desktop shortcuts already exist: " + text2) : L("Không tìm thấy ứng dụng Office nào để tạo lối tắt.", "No installed Office app found to create shortcuts for."));
			}
			_resultLines.Children.Add(Text(s, _sub, 12.5, new Thickness(0.0, 3.0, 0.0, 3.0)));
		}
		catch (Exception ex)
		{
			Diag.Silent("Office.DesktopShortcuts", ex);
		}
	}

	public OfficeManagerWindow(Window owner)
		: this(owner, null)
	{
	}

	internal OfficeManagerWindow(Window owner, IDictionary<string, string> plan)
	{
		_plan = plan;
		bool isDark = ThemeManager.IsDark;
		Brush background = T("WindowBgBrush", isDark ? "#202020" : "#F3F3F3");
		_card = T("SurfaceBrush", isDark ? "#2B2B2B" : "#FFFFFF");
		_line = T("LineBrush", isDark ? "#3A3A3A" : "#E5E5E5");
		_accent = T("AccentBrush", isDark ? "#60CDFF" : "#005FB8");
		_accentSoft = T("AccentSoftBrush", isDark ? "#1F3445" : "#E5F1FB");
		_fg = T("TextBrush", isDark ? "#FFFFFF" : "#1B1B1B");
		_sub = T("TextMutedBrush", isDark ? "#C5C5C5" : "#5F5F5F");
		_warn = T("WarnBrush", isDark ? "#FCE100" : "#9D5D00");
		_ok = T("OkBrush", isDark ? "#6CCB5F" : "#0F7B0F");
		_err = T("ErrBrush", isDark ? "#FF99A4" : "#C42B1C");
		Owner = owner;
		Title = "CA05 Office Manager";
		Width = 860.0;
		Height = 820.0;
		MinWidth = 660.0;
		MinHeight = 560.0;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		Background = background;
		ShowInTaskbar = false;
		Foreground = _fg;
		Resources.MergedDictionaries.Add(InstallHubWindow.LookResources());
		Resources.MergedDictionaries.Add(WizardLook.Resources());
		Grid grid = new Grid
		{
			Margin = new Thickness(16.0)
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.Children.Add(Text(L("Cài, gỡ và kiểm tra Microsoft Office bằng công cụ chính thức của Microsoft (Office Deployment Tool, bộ gỡ do bộ cài đăng ký). CA05 không cung cấp giấy phép và không kích hoạt Office: sau khi cài, bạn tự đăng nhập tài khoản Microsoft có giấy phép của mình.", "Install, uninstall and check Microsoft Office with Microsoft's official tools (Office Deployment Tool, the uninstallers registered by setup). CA05 does not provide a license and does not activate Office: after installing, sign in with your own licensed Microsoft account."), _sub, 12.5, new Thickness(2.0, 0.0, 2.0, 10.0)));
		UIElement uIElement = (_flowCard = BuildTechFlow());
		uIElement.Visibility = Visibility.Collapsed;
		Grid.SetRow(uIElement, 1);
		grid.Children.Add(uIElement);
		_existing.Text = L("Đang đọc Office trên máy…", "Reading Office on this PC…");
		_btnPortal = Btn(L("Mở trang chính thức của Microsoft", "Open Microsoft's official page"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			OpenPortal();
		});
		_btnPortal.HorizontalAlignment = HorizontalAlignment.Left;
		_btnPortal.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		_lang.Items.Add(Item(L("Tiếng Việt", "Vietnamese"), "vi-vn"));
		_lang.Items.Add(Item("English", "en-us"));
		_lang.Items.Add(Item(L("Theo ngôn ngữ Windows", "Match Windows"), "MatchOS"));
		_arch.Items.Add(Item(L("Tự động", "Automatic"), OfficeArch.Auto));
		_arch.Items.Add(Item("64-bit", OfficeArch.X64));
		_arch.Items.Add(Item("32-bit", OfficeArch.X86));
		SelectLangArch();
		_lang.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Save("office.lang", (string)((ComboBoxItem)_lang.SelectedItem).Tag);
			PaintSummary();
		};
		_arch.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Save("office.arch", Arch.ToString());
			Refresh();
		};
		ComboBox[] array = new ComboBox[2] { _lang, _arch };
		foreach (ComboBox obj in array)
		{
			obj.Padding = new Thickness(8.0, 5.0, 8.0, 5.0);
			obj.FontSize = 13.0;
		}
		string text = AdminWorkDir.Under("OfficeSetup");
		string b = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CA05", "OfficeSetup");
		TextBox cacheDir = _cacheDir;
		string text2 = Prefs.Get<string>("office.cache_dir");
		cacheDir.Text = ((text2 != null && text2.Length > 0 && !string.Equals(text2.TrimEnd('\\'), b, StringComparison.OrdinalIgnoreCase)) ? text2 : text);
		_cacheDir.Padding = new Thickness(6.0, 5.0, 6.0, 5.0);
		_cacheDir.Background = _card;
		_cacheDir.Foreground = _fg;
		_cacheDir.BorderBrush = _line;
		_cacheDir.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			Save("office.cache_dir", _cacheDir.Text.Trim());
			Refresh();
		};
		DockPanel dockPanel = new DockPanel();
		Button element = Btn(L("Chọn…", "Browse…"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			BrowseDir();
		});
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(_cacheDir);
		_keepCache.Content = null;
		Switch(_keepCache);
		_keepCache.IsChecked = PlanKeepCache() ?? Prefs.Get("office.keep_cache", fallback: false);
		_keepCache.Checked += (object _, RoutedEventArgs __) =>
		{
			Save("office.keep_cache", value: true);
			PlanTouched();
		};
		_keepCache.Unchecked += (object _, RoutedEventArgs __) =>
		{
			Save("office.keep_cache", value: false);
			PlanTouched();
		};
		_desktopLnk.Content = null;
		Switch(_desktopLnk);
		AutomationProperties.SetName(_desktopLnk, L("Tạo lối tắt ngoài Desktop sau khi cài", "Create Desktop shortcuts after installing"));
		_desktopLnk.IsChecked = PlanDesktopLnk() ?? Prefs.Get("office.desktop_shortcuts", fallback: true);
		_desktopLnk.Checked += (object _, RoutedEventArgs __) =>
		{
			Save("office.desktop_shortcuts", value: true);
			PlanTouched();
		};
		_desktopLnk.Unchecked += (object _, RoutedEventArgs __) =>
		{
			Save("office.desktop_shortcuts", value: false);
			PlanTouched();
		};
		_volume.Content = null;
		Switch(_volume);
		_volume.Checked += (object _, RoutedEventArgs __) =>
		{
			Refresh();
		};
		_volume.Unchecked += (object _, RoutedEventArgs __) =>
		{
			Refresh();
		};
		_downloadOnly.Content = null;
		Switch(_downloadOnly);
		_downloadOnly.IsChecked = _plan == null && Prefs.Get("office.download_only", fallback: false);
		_downloadOnly.Checked += (object _, RoutedEventArgs __) =>
		{
			Save("office.download_only", value: true);
			Refresh();
		};
		_downloadOnly.Unchecked += (object _, RoutedEventArgs __) =>
		{
			Save("office.download_only", value: false);
			Refresh();
		};
		_deployChannel.Items.Add(Item(L("Theo phiên bản", "Edition default"), ""));
		foreach (string deployChannel in OfficeConfigXml.DeployChannels)
		{
			_deployChannel.Items.Add(Item(ChannelName(deployChannel), deployChannel));
		}
		_deployChannel.SelectedIndex = 0;
		_deployChannel.Padding = new Thickness(8.0, 5.0, 8.0, 5.0);
		_deployChannel.FontSize = 13.0;
		_deployChannel.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (_deployChannel.IsEnabled)
			{
				Save("office.channel", (string)((ComboBoxItem)_deployChannel.SelectedItem).Tag);
			}
			PaintSummary();
		};
		foreach (string addOn in OfficeCatalog.AddOns)
		{
			CheckBox checkBox = new CheckBox();
			Switch(checkBox);
			_addOns[addOn] = checkBox;
			checkBox.Checked += (object _, RoutedEventArgs __) =>
			{
				SaveAddOns();
			};
			checkBox.Unchecked += (object _, RoutedEventArgs __) =>
			{
				SaveAddOns();
			};
		}
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)Styled(_existing, B("#F2FFFFFF")) }
		};
		_existing.FontSize = 13.5;
		_existing.LineHeight = 20.0;
		Styled(_conflicts, Brushes.White).FontSize = 12.5;
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Background = B("#33000000"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = _conflicts
		};
		border.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility")
		{
			Source = _conflicts
		});
		stackPanel.Children.Add(border);
		Border element2 = Hero(OfficeLogo(), L("OFFICE TRÊN MÁY NÀY", "OFFICE ON THIS PC"), L("Triển khai Microsoft Office", "Deploy Microsoft Office"), stackPanel, L("Nguồn chính thức Microsoft", "Official Microsoft source"), L("Office Deployment Tool", "Office Deployment Tool"), L("Không kích hoạt, không bẻ khóa", "No activation, no cracks"));
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 10.0)
		};
		stackPanel2.Children.Add(element2);
		stackPanel2.Children.Add((_plan != null) ? GroupHead(L("Bản Office", "Office edition"), L("Chọn một bản hoặc Không cài Office. Office cài theo thứ tự cùng các bước khác khi bấm Bắt đầu, không cài ngay.", "Pick one edition or Don't install Office. Office installs in order with the other steps when you press Start, not right away.")) : GroupHead(L("Bản Office", "Office edition"), L("Chọn một bản. Bản cài từ trang tài khoản Microsoft chỉ mở trang chính thức.", "Pick one edition. Editions installed from your Microsoft account page only open the official page.")));
		stackPanel2.Children.Add(_prodChips);
		stackPanel2.Children.Add(_products);
		Styled(_productNote, _sub).FontSize = 13.0;
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(2.0, 0.0, 2.0, 12.0)
		};
		stackPanel3.Children.Add(_productNote);
		stackPanel3.Children.Add(_btnPortal);
		stackPanel2.Children.Add(stackPanel3);
		stackPanel2.Children.Add(Section(L("Ngôn ngữ", "Language"), L("Ngôn ngữ giao diện của Word, Excel, PowerPoint…", "Display language of Word, Excel, PowerPoint…"), Sized(_lang, 240.0)));
		stackPanel2.Children.Add(GroupHead(L("Ứng dụng", "Apps"), L("Bấm thẻ để bật / tắt. Ứng dụng không thuộc bản đã chọn bị làm mờ.", "Click a card to turn it on or off. Apps that are not part of the selected edition are greyed out.")));
		stackPanel2.Children.Add(_appGrid);
		PickCardGrid[] array2 = new PickCardGrid[2] { _products, _appGrid };
		foreach (PickCardGrid obj2 in array2)
		{
			obj2.Panel.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
			PassWheel(obj2);
		}
		_prodChips.ChipChanged += (string k) =>
		{
			_prodChip = k;
			PaintProductChips();
		};
		_products.SelectionChanged += () =>
		{
			OnProductChanged(user: true);
		};
		_appGrid.SelectionChanged += () =>
		{
			SaveApps();
			Refresh();
		};
		_bar.Primary.Click += (object _, RoutedEventArgs __) =>
		{
			GoNext();
		};
		_bar.Primary.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnQuick = Primary(L("Cài ngay", "Install Now"), (object _, RoutedEventArgs __) =>
		{
			QuickInstall();
		});
		_btnQuick.MinWidth = 150.0;
		_btnQuick.MinHeight = 38.0;
		ToolTipService.SetShowOnDisabled(_btnQuick, value: true);
		if (_plan == null)
		{
			_bar.Buttons.Children.Add(_btnQuick);
		}
		else
		{
			_bar.Visibility = Visibility.Collapsed;
		}
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(_bar, Dock.Bottom);
		dockPanel2.Children.Add(_bar);
		ScrollViewer scrollViewer = Scroll(stackPanel2);
		scrollViewer.Padding = new Thickness(0.0, 0.0, 8.0, 0.0);
		dockPanel2.Children.Add(scrollViewer);
		_pickPage = ((_plan == null) ? ((Panel)HubPageLook.TwoColumns(dockPanel2, HubPageLook.Side(BuildSummary()))) : ((Panel)dockPanel2));
		Grid grid2 = Row(L("Giấy phép Volume", "Volume license"), Text(L("Tôi thuộc tổ chức có giấy phép Volume phù hợp cho phiên bản này.", "I belong to an organization with a suitable Volume license for this edition."), _sub, 12.0, new Thickness(0.0)), _volume);
		grid2.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility")
		{
			Source = _volume
		});
		_diskInfo.FontSize = 13.0;
		Styled(_configError, _err).Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		_reviewSize.Margin = new Thickness(2.0, 0.0, 2.0, 12.0);
		_reviewSize.FontSize = 12.5;
		Styled(_reviewSize, _sub);
		Styled(_reviewWarnText, _fg);
		_reviewWarn = new Border
		{
			Background = _card,
			BorderBrush = _warn,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			Child = _reviewWarnText,
			Visibility = Visibility.Collapsed
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Children = 
			{
				(UIElement)_configError,
				(UIElement)_reviewWarn,
				(UIElement)_reviewSize,
				(UIElement)SectionI("\ue713", "#3B82F6", "#1D4ED8", L("Tuỳ chọn cài đặt", "Install options"), L("Đã chọn sẵn theo máy và lần cài trước; chỉ đổi khi cần.", "Preset for this PC and your last install; change only if needed."), null, Row(L("Kênh cập nhật", "Update channel"), Text(L("Chỉ Microsoft 365 Apps chọn được kênh. Bản bán lẻ và LTSC dùng kênh riêng của Microsoft.", "Only Microsoft 365 Apps can pick a channel. Retail and LTSC editions use Microsoft's own channel."), _sub, 12.0, new Thickness(0.0)), _deployChannel), grid2, new Expander
				{
					Header = Text(L("Nâng cao: kiến trúc 32/64-bit (đã tự chọn theo máy)", "Advanced: 32/64-bit architecture (already chosen for this PC)"), _sub, 13.0, new Thickness(0.0)),
					Content = Row(L("Kiến trúc", "Architecture"), ArchDesc(), _arch),
					Margin = new Thickness(20.0, 10.0, 20.0, 10.0),
					Foreground = _fg
				}),
				(UIElement)SectionI("\ue710", "#F59E0B", "#B45309", L("Sản phẩm kèm", "Additional products"), L("Cài cùng lúc với Office, cùng kênh, kiến trúc và ngôn ngữ. Visio và Project cần giấy phép riêng của Microsoft.", "Installed together with Office, same channel, architecture and language. Visio and Project need their own Microsoft license."), null, Row("Visio", Text(L("Vẽ sơ đồ, lưu đồ. Cần giấy phép Visio riêng.", "Diagrams and flowcharts. Needs its own Visio license."), _sub, 12.0, new Thickness(0.0)), _addOns["visio"]), Row("Project", Text(L("Quản lý dự án. Cần giấy phép Project riêng.", "Project management. Needs its own Project license."), _sub, 12.0, new Thickness(0.0)), _addOns["project"]), Row(L("Công cụ soát chính tả", "Proofing tools"), Text(L("Kiểm tra chính tả, ngữ pháp cho ngôn ngữ đã chọn. Miễn phí.", "Spelling and grammar checking for the selected language. Free."), _sub, 12.0, new Thickness(0.0)), _addOns["proofing"])),
				(UIElement)SectionI("\ue896", "#8B5CF6", "#6D28D9", L("Tải về", "Download"), L("Nơi lưu bộ cài tải từ Microsoft.", "Where the installer downloaded from Microsoft is stored."), null, Row(L("Thư mục tải", "Download folder"), Styled(_diskInfo, _sub), dockPanel, 340.0), Row(L("Giữ bộ cài sau khi cài xong", "Keep the downloaded files"), Text(L("Cài lại không phải tải lại.", "Reinstall without downloading again."), _sub, 12.0, new Thickness(0.0)), _keepCache), Row(L("Tạo lối tắt ngoài Desktop sau khi cài", "Create Desktop shortcuts after installing"), Text(L("Word, Excel, PowerPoint… - chỉ ứng dụng thực sự được cài, không ghi đè lối tắt đã có.", "Word, Excel, PowerPoint… - only apps that are actually installed; existing shortcuts are not overwritten."), _sub, 12.0, new Thickness(0.0)), _desktopLnk), PlanHide(Row(L("Chỉ tải về (bộ cài offline)", "Download only (offline installer)"), Text(L("Không cài vào máy này. Tạo thư mục gồm setup.exe + configuration.xml + Office, chép sang máy khác cài không cần mạng.", "Does not install on this PC. Creates a folder with setup.exe + configuration.xml + Office to copy to another PC and install without internet."), _sub, 12.0, new Thickness(0.0)), _downloadOnly)))
			}
		};
		StackPanel stackPanel5 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		stackPanel5.Children.Add(Text(L(Profile.OfficeLicense.Vi + ".", Profile.OfficeLicense.En + "."), _fg, 13.5, new Thickness(0.0, 0.0, 0.0, 4.0), FontWeights.SemiBold));
		stackPanel5.Children.Add(Text(L("CA05 hỗ trợ tải và cài đặt Microsoft Office từ nguồn chính thức. Bạn cần có giấy phép Microsoft phù hợp để sử dụng các tính năng yêu cầu bản quyền. Điều khoản sử dụng do Microsoft hiển thị — bạn tự đọc và chấp nhận.", "CA05 helps you download and install Microsoft Office from the official source. You need a suitable Microsoft license to use features that require one. Microsoft shows its license terms — you read and accept them yourself."), _sub, 12.5, new Thickness(0.0)));
		_review.BackRequested += GoBack;
		_review.StartRequested += () =>
		{
			GoNext();
		};
		_review.AgreeChanged += PaintReview;
		_review.ItemRemoved += (PickCardItem it) =>
		{
			it.Selected = false;
			_appGrid.RefreshCards();
			SaveApps();
			Refresh();
			if (SelectedApps().Count == 0)
			{
				Show(OfficeWizardStep.Pick);
			}
			else
			{
				FillReview();
			}
		};
		if (_plan != null)
		{
			stackPanel2.Children.Add(stackPanel5);
			stackPanel2.Children.Add(stackPanel4);
		}
		else
		{
			_review.OptionsHost.Content = stackPanel4;
			_review.TermsHost.Content = stackPanel5;
		}
		StackPanel stackPanel6 = new StackPanel();
		OfficeStage[] stages = Stages;
		foreach (OfficeStage key in stages)
		{
			TextBlock textBlock = Text("", _sub, 13.0, new Thickness(0.0, 2.0, 0.0, 2.0));
			_stageRows[key] = textBlock;
			stackPanel6.Children.Add(textBlock);
		}
		_bytes.Foreground = _sub;
		TextBlock[] array3 = new TextBlock[2] { _dlLine, _instLine };
		foreach (TextBlock obj3 in array3)
		{
			Styled(obj3, _fg);
			obj3.FontSize = 14.0;
			obj3.FontWeight = FontWeights.SemiBold;
			obj3.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		}
		_bar3.Minimum = 0.0;
		_bar3.Maximum = 100.0;
		_pRun.Children.Add(Card(L("Tiến trình", "Progress"), stackPanel6, _bar3, _dlLine, _instLine, _bytes));
		StackPanel stackPanel7 = new StackPanel
		{
			Children = { (UIElement)Styled(_errTitle, _err) }
		};
		_errTitle.FontWeight = FontWeights.SemiBold;
		stackPanel7.Children.Add(Styled(_errCause, _fg));
		stackPanel7.Children.Add(Styled(_errFix, _fg));
		_errCause.Margin = (_errFix.Margin = new Thickness(0.0, 6.0, 0.0, 0.0));
		_errBox = new Border
		{
			BorderBrush = _err,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Child = stackPanel7
		};
		_btnWord = Primary(L("Mở Word để đăng nhập và kích hoạt bằng giấy phép của bạn", "Open Word to sign in and activate with your license"), (object _, RoutedEventArgs __) =>
		{
			OpenWord();
		});
		_btnWord.HorizontalAlignment = HorizontalAlignment.Left;
		_btnWord.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		_pResult.Children.Add(Card(L("Kết quả", "Result"), _resultLines, _errBox, _btnWord));
		_runPage.Body.Margin = new Thickness(24.0, 0.0, 24.0, 8.0);
		_runPage.Body.Children.Add(_pRun);
		_runPage.Body.Children.Add(_pResult);
		_runPage.Stop.Content = L("Hủy", "Cancel");
		_runPage.Retry.Content = L("Thử lại", "Retry");
		_runPage.StopRequested += CancelRun;
		_runPage.RetryRequested += () =>
		{
			RunAsync();
		};
		_runPage.DoneRequested += () =>
		{
			Show(OfficeWizardStep.Pick);
		};
		_steps.SetNames(L("1 Chọn bản và ứng dụng", "1 Edition and apps"), L("2 Xem lại và đồng ý", "2 Review and accept"), L("3 Đang cài", "3 Installing"), L("Về bước chọn bản (lựa chọn vẫn giữ nguyên)", "Back to choosing the edition (your choices are kept)"));
		_steps.BackToFirst += () =>
		{
			if (!Busy)
			{
				Show(OfficeWizardStep.Pick);
			}
		};
		Grid grid3 = new Grid();
		FrameworkElement[] array4 = new FrameworkElement[3] { _pickPage, _review, _runPage };
		foreach (FrameworkElement element3 in array4)
		{
			grid3.Children.Add(element3);
		}
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		DockPanel.SetDock(_steps, Dock.Top);
		dockPanel3.Children.Add(_steps);
		dockPanel3.Children.Add(grid3);
		BuildUninstallTab();
		_tabInstall = new TabItem
		{
			Header = L("Cài đặt Office", "Install Office"),
			Content = dockPanel3
		};
		_tabUninstall = new TabItem
		{
			Header = L("Gỡ cài đặt Office", "Uninstall Office")
		};
		_tabInspect = new TabItem
		{
			Header = L("Kiểm tra Office", "Check Office"),
			Content = Scroll(BuildInspectTab())
		};
		_tabTools = new TabItem
		{
			Header = L("Công cụ", "Toolbox"),
			Content = BuildToolsTab()
		};
		_tabs.Items.Add(_tabInstall);
		_tabs.Items.Add(_tabTools);
		_tabs.Background = Brushes.Transparent;
		_tabs.BorderThickness = new Thickness(0.0);
		StyleTabs(isDark);
		Grid.SetRow(_tabs, 2);
		grid.Children.Add(_tabs);
		grid.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.System && _tabs.SelectedItem == _tabInstall)
			{
				if (e.SystemKey == Key.Left)
				{
					GoBack();
					e.Handled = true;
				}
				else if (e.SystemKey == Key.Right)
				{
					GoNext();
					e.Handled = true;
				}
			}
		};
		DockPanel dockPanel4 = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		_btnClose = Btn(L("Đóng", "Close"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			Close();
		});
		DockPanel.SetDock(_btnClose, Dock.Right);
		dockPanel4.Children.Add(_btnClose);
		_status.Foreground = _sub;
		_status.TextWrapping = TextWrapping.Wrap;
		_status.VerticalAlignment = VerticalAlignment.Center;
		dockPanel4.Children.Add(_status);
		_tabs.SelectionChanged += (object _, SelectionChangedEventArgs e) =>
		{
			if (e.Source == _tabs)
			{
				_status.Visibility = ((_tabs.SelectedItem != _tabInstall) ? Visibility.Collapsed : Visibility.Visible);
			}
		};
		Grid.SetRow(dockPanel4, 3);
		grid.Children.Add(dockPanel4);
		Content = grid;
		FillProducts();
		Show(OfficeWizardStep.Pick);
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (Busy)
			{
				e.Cancel = true;
				_status.Visibility = Visibility.Visible;
				_status.Text = L("Đang chạy — bấm Hủy và chờ dừng hẳn rồi mới đóng.", "Running — press Cancel and wait until it stops before closing.");
			}
		};
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			await StartReadsAsync();
		};
	}

	private void FillProducts()
	{
		_prodItems = ((_plan != null) ? NewPcOffice.Products : OfficeCatalog.All).Select((OfficeProduct p) =>
		{
			PickCardItem pickCardItem = new PickCardItem
			{
				Id = p.Key,
				Title = L(p.NameVi, p.NameEn),
				Tag = p
			};
			DateTime? supportEnds = p.SupportEnds;
			string sub;
			if (supportEnds.HasValue)
			{
				DateTime valueOrDefault = supportEnds.GetValueOrDefault();
				sub = L($"Hỗ trợ đến {valueOrDefault:MM/yyyy}", $"Supported until {valueOrDefault:yyyy-MM}");
			}
			else
			{
				sub = AudienceName(p.Audience);
			}
			pickCardItem.Sub = sub;
			PickCardItem pickCardItem2 = pickCardItem;
			pickCardItem2.Badge = p.Method switch
			{
				OfficeInstallMethod.AccountPortal => L("Cài từ trang Microsoft", "Install from Microsoft"), 
				OfficeInstallMethod.Locked => L("Không cài qua CA05", "Not via CA05"), 
				_ => p.IsVolume ? L("Cần giấy phép Volume", "Needs a Volume license") : "", 
			};
			pickCardItem.Icon = OfficeLogo();
			return pickCardItem;
		}).ToList();
		if (_plan != null)
		{
			_prodItems.Insert(0, NoOfficeItem());
		}
		OfficeProduct officeProduct = ((_plan != null) ? NewPcOffice.ProductByKey(GetText("office.product")) : OfficeWizardLogic.DefaultProduct(OfficeCatalog.All, Prefs.Get<string>("office.product")));
		foreach (PickCardItem prodItem in _prodItems)
		{
			prodItem.Selected = prodItem.Tag == officeProduct;
		}
		_prodChip = ((officeProduct != null && _plan == null) ? officeProduct.Audience.ToString() : "");
		_products.SetItems(_prodItems);
		PaintProductChips();
		if (_prodItems.Count == 0)
		{
			_productNote.Text = L("Chưa có phiên bản Office nào trong danh mục.", "No Office editions in the catalog yet.");
		}
		OnProductChanged(user: false);
	}

	private void PaintProductChips()
	{
		List<ChipItem> chips = (from a in new OfficeAudience[3]
			{
				OfficeAudience.Personal,
				OfficeAudience.Business,
				OfficeAudience.VolumeOrganization
			}
			select (a: a, n: Enumerable.Count(OfficeCatalog.All, (OfficeProduct p) => p.Audience == a)) into x
			where x.n > 0
			select new ChipItem(x.a.ToString(), AudienceName(x.a), AudienceName(x.a), x.n)).ToList();
		_prodChips.SetChips(chips, _prodChip);
		_products.SetFilter((PickCardItem it) => _prodChip.Length == 0 || ((OfficeProduct)it.Tag).Audience.ToString() == _prodChip);
	}

	private static string AudienceName(OfficeAudience a)
	{
		return a switch
		{
			OfficeAudience.Personal => L("Cá nhân", "Personal"), 
			OfficeAudience.Business => L("Doanh nghiệp", "Business"), 
			_ => L("Tổ chức (Volume)", "Organization (Volume)"), 
		};
	}

	private List<OfficeApp> SelectedApps()
	{
		return (from i in _appItems
			where i.Selected && i.Enabled
			select (OfficeApp)i.Tag).ToList();
	}

	private void OnProductChanged(bool user)
	{
		OfficeProduct p = Product;
		if (user)
		{
			Save("office.product", p?.Key);
		}
		_restoring = true;
		try
		{
			IReadOnlyList<OfficeApp> apps = (user ? OfficeWizardLogic.AppsAfterSwitch(p, from i in _appItems
				where i.Enabled && !i.Selected
				select (OfficeApp)i.Tag) : OfficeWizardLogic.RestoreApps(p, GetList("office.apps")));
			_appItems = Enum.GetValues(typeof(OfficeApp)).Cast<OfficeApp>().Select((OfficeApp a) =>
			{
				bool flag = p != null && p.Method == OfficeInstallMethod.Odt && p.Apps.Contains(a);
				return new PickCardItem
				{
					Id = a.ToString(),
					Title = AppName(a),
					Tag = a,
					Enabled = flag,
					Selected = (flag && apps.Contains(a)),
					Icon = AppIcon(a)
				};
			})
				.ToList();
			_appGrid.SetItems(_appItems);
			if (p != null && !p.Supports32Bit && Arch == OfficeArch.X86)
			{
				_arch.SelectedIndex = 0;
			}
			((ComboBoxItem)_arch.Items[2]).IsEnabled = p == null || p.Supports32Bit;
			_volume.IsChecked = false;
			_deployChannel.IsEnabled = OfficeConfigXml.CanPickChannel(p);
			_deployChannel.SelectedIndex = Math.Max(0, IndexOfTag(_deployChannel, OfficeWizardLogic.RestoreChannel(p, GetText("office.channel"))));
			IReadOnlyList<string> source = OfficeWizardLogic.RestoreAddOns(p, GetList("office.addons"));
			foreach (KeyValuePair<string, CheckBox> addOn in _addOns)
			{
				addOn.Value.IsEnabled = OfficeCatalog.AddOnProductId(addOn.Key, p) != null;
				addOn.Value.IsChecked = source.Contains(addOn.Key);
			}
		}
		finally
		{
			_restoring = false;
		}
		if (user)
		{
			SaveApps();
		}
		Refresh();
	}

	private StackPanel BuildSummary()
	{
		return new StackPanel
		{
			Children = 
			{
				(UIElement)HubPageLook.SideTitle(L("Tóm tắt triển khai", "Deployment summary")),
				(UIElement)HubPageLook.SumRow(L("Bản đã chọn", "Edition"), _sumProduct),
				(UIElement)HubPageLook.SumRow(L("Ứng dụng", "Apps"), _sumApps),
				(UIElement)HubPageLook.SumRow(L("Kiến trúc", "Architecture"), _sumArch),
				(UIElement)HubPageLook.SumRow(L("Ngôn ngữ", "Language"), _sumLang),
				(UIElement)HubPageLook.SumRow(L("Kênh cập nhật", "Update channel"), _sumChannel),
				(UIElement)HubPageLook.SumRow(L("Dung lượng tải", "Download size"), _sumSize),
				(UIElement)HubPageLook.InfoBox(L("Lưu ý bản quyền:", "License note:"), L("Cài xong bạn tự đăng nhập tài khoản Microsoft có giấy phép (Microsoft 365) hoặc dùng key của bạn (bản bán lẻ / LTSC) để kích hoạt. CA05 không làm bước này hộ.", "After installing, sign in with your licensed Microsoft account (Microsoft 365) or use your own key (retail / LTSC) to activate. CA05 does not do this step for you."), new Thickness(0.0, 16.0, 0.0, 0.0))
			}
		};
	}

	private void PaintSummary()
	{
		if (_plan == null)
		{
			PickCardItem pickCardItem = _prodItems.FirstOrDefault((PickCardItem i) => i.Selected);
			_sumProduct.Text = pickCardItem?.Title ?? L("Chưa chọn", "None");
			_sumApps.Text = SelectedApps().Count.ToString(CultureInfo.InvariantCulture);
			_sumArch.Text = OfficeConfigXml.ResolveArch(Arch, _os64, _installed) + "-bit";
			_sumLang.Text = ((_lang.SelectedItem as ComboBoxItem)?.Content as string) ?? "";
			_sumChannel.Text = (_deployChannel.IsEnabled ? (((_deployChannel.SelectedItem as ComboBoxItem)?.Content as string) ?? "") : L("Mặc định của Microsoft", "Microsoft default"));
			_sumSize.Text = "≈ " + StorageToolsService.FormatBytes(OfficeWizardLogic.DownloadEstimateBytes(1, SelectedAddOns().Count));
		}
	}

	private void Refresh()
	{
		OfficeProduct product = Product;
		if (product != null)
		{
			List<string> list = new List<string>();
			string text = L(product.NoteVi, product.NoteEn);
			if (text.Length > 0)
			{
				list.Add(text);
			}
			DateTime? supportEnds = product.SupportEnds;
			if (supportEnds.HasValue)
			{
				DateTime valueOrDefault = supportEnds.GetValueOrDefault();
				list.Add((valueOrDefault < DateTime.Today) ? L($"Đã hết hỗ trợ từ {valueOrDefault:dd/MM/yyyy}.", $"Support ended on {valueOrDefault:yyyy-MM-dd}.") : L($"Được hỗ trợ đến {valueOrDefault:dd/MM/yyyy}.", $"Supported until {valueOrDefault:yyyy-MM-dd}."));
			}
			if (product.Method == OfficeInstallMethod.Locked)
			{
				list.Add(L("Phiên bản này không cho cài qua CA05.", "This edition cannot be installed through CA05."));
			}
			else if (product.Method == OfficeInstallMethod.AccountPortal)
			{
				list.Add(L("Phiên bản này cài từ trang tài khoản Microsoft của bạn. Bấm nút bên dưới để mở trang chính thức.", "This edition installs from your Microsoft account page. Use the button below to open the official page."));
			}
			_productNote.Text = string.Join("\n", list);
			_productNote.Foreground = ((product.Method == OfficeInstallMethod.Locked) ? _warn : _sub);
		}
		else if (_plan != null)
		{
			_productNote.Text = L("Không cài Office trong lần thiết lập này.", "Office is not installed in this setup.");
			_productNote.Foreground = _sub;
		}
		_btnPortal.Visibility = ((product == null || product.Method != OfficeInstallMethod.AccountPortal || product.PortalUrl.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_volume.Visibility = ((product == null || !product.IsVolume || product.Method != OfficeInstallMethod.Odt) ? Visibility.Collapsed : Visibility.Visible);
		_conflicts.Text = string.Join("\n", Conflicts());
		_conflicts.Visibility = ((_conflicts.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		PaintDiskInfoAsync();
		_keepCache.IsEnabled = _downloadOnly.IsChecked != true;
		_desktopLnk.IsEnabled = _downloadOnly.IsChecked != true;
		_configError.Text = "";
		_configError.Visibility = Visibility.Collapsed;
		string text2 = OfficeConfigXml.ResolveArch(OfficeArch.Auto, _os64, _installed);
		_archHint.Text = L("Gợi ý cho máy này: " + text2 + "-bit.", "Suggested for this PC: " + text2 + "-bit.");
		PaintSummary();
		List<OfficeApp> list2 = SelectedApps();
		_bar.Update(list2.Count, list2.Select(AppName), L("Xem lại & tuỳ chọn", "Review & Options"), OfficeWizardLogic.CanContinue(product, list2.Count));
		if (_btnQuick != null)
		{
			OfficeWizardLogic.QuickInstall quickInstall = OfficeWizardLogic.QuickPath(product, list2.Count, Prefs.Get("office.terms_ok", fallback: false));
			_btnQuick.IsEnabled = quickInstall != OfficeWizardLogic.QuickInstall.Disabled;
			Button btnQuick = _btnQuick;
			btnQuick.ToolTip = quickInstall switch
			{
				OfficeWizardLogic.QuickInstall.Review => (object)L("Bản Volume: cần xác nhận giấy phép ở bước sau.", "Volume edition: confirm the license on the next step."), 
				OfficeWizardLogic.QuickInstall.Disabled => L("Chọn một bản cài được và ít nhất một ứng dụng.", "Pick an installable edition and at least one app."), 
				_ => L("Cài ngay với bản, ngôn ngữ và tuỳ chọn đang chọn.", "Install now with the selected edition, language and options."), 
			};
		}
		_bar.CountText.Text = ((product == null) ? WizardText.NoneSelected : L(product.NameVi, product.NameEn));
		_bar.NamesText.Text = ((product != null && product.Method == OfficeInstallMethod.Odt) ? L($"{list2.Count} ứng dụng", $"{list2.Count} apps") : "");
		if (product != null && product.Method != OfficeInstallMethod.Odt)
		{
			_bar.Primary.ToolTip = L("Bản này không cài qua CA05 — chọn bản khác.", "This edition does not install through CA05 — pick another one.");
		}
		PaintReview();
	}

	private void PaintReview()
	{
		_review.Paint(OfficeWizardLogic.VolumeOk(Product, _volume.IsChecked == true) && _step == OfficeWizardStep.Review);
	}

	private static string ExistingSummary(InstalledOffice o)
	{
		List<string> list = (from n in o.ProductReleaseIds.Select(OfficeDetectLogic.FriendlyProduct)
			where n.Length > 0
			select n).Distinct().ToList();
		if (o.HasVisio && !list.Contains("Visio"))
		{
			list.Add("Visio");
		}
		if (o.HasProject && !list.Contains("Project"))
		{
			list.Add("Project");
		}
		List<string> list2 = list.Where((string n) => (n == "Visio" || n == "Project") ? true : false).ToList();
		List<string> list3 = list.Except(list2).ToList();
		string text;
		if (list3.Count > 0)
		{
			text = string.Join(", ", list3);
		}
		else
		{
			text = ((o.MsiProducts.Count > 0) ? o.MsiProducts[0] : "Microsoft Office");
		}
		string text2 = ((list2.Count == 0) ? "" : L(" (kèm " + string.Join(", ", list2) + ")", " (with " + string.Join(", ", list2) + ")"));
		string text3 = ((o.Kind == OfficeInstallKind.Msi) ? L(" (bản cài kiểu cũ MSI)", " (older MSI install)") : "");
		List<string> list4 = new List<string> { L("Máy đã có " + text + text2 + text3, "This PC has " + text + text2 + text3) };
		if (o.Languages.Count > 0)
		{
			string text4 = string.Join(", ", o.Languages.Select(LangName));
			list4.Add((LanguageManager.IsEnglish || text4.Length == 0) ? text4 : (char.ToLower(text4[0], new CultureInfo("vi-VN")) + text4.Substring(1)));
		}
		string text5 = ChannelPlain(o.Channel);
		if (text5.Length > 0)
		{
			list4.Add(text5);
		}
		return string.Join(" · ", list4);
	}

	private static string ChannelPlain(string c)
	{
		switch (c)
		{
		case "Current":
		case "MonthlyEnterprise":
			return L("tự cập nhật hằng tháng", "updates monthly");
		case "CurrentPreview":
		case "BetaChannel":
			return L("tự cập nhật bản dùng thử", "gets preview updates");
		case "SemiAnnual":
		case "SemiAnnualPreview":
			return L("tự cập nhật 6 tháng một lần", "updates every 6 months");
		default:
			if (c.StartsWith("PerpetualVL", StringComparison.OrdinalIgnoreCase))
			{
				return L("bản cố định, chỉ nhận bản vá bảo mật", "fixed version, security fixes only");
			}
			return "";
		}
	}

	private StackPanel ArchDesc()
	{
		StackPanel result = new StackPanel
		{
			Children = 
			{
				(UIElement)Text(L("Tự động: theo Windows và Office đang có trên máy.", "Automatic: follows Windows and the Office already on this PC."), _sub, 12.0, new Thickness(0.0)),
				(UIElement)Styled(_archHint, _accent)
			}
		};
		_archHint.FontSize = 12.5;
		_archHint.FontWeight = FontWeights.SemiBold;
		_archHint.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		return result;
	}

	private async Task DetectAsync()
	{
		try
		{
			_installed = await Task.Run(() => _detector.Detect());
		}
		catch (Exception ex)
		{
			_installed = new InstalledOffice
			{
				Error = ex.Message
			};
		}
		InstalledOffice installed = _installed;
		_existing.ToolTip = null;
		if (installed.Error.Length > 0)
		{
			_existing.Text = L("Không đọc được Office trên máy: " + installed.Error, "Could not read Office on this PC: " + installed.Error);
		}
		else if (installed.Kind == OfficeInstallKind.None)
		{
			_existing.Text = L("Chưa có Microsoft Office.", "Microsoft Office is not installed.");
		}
		else
		{
			List<string> list = new List<string>();
			string value = installed.Kind switch
			{
				OfficeInstallKind.ClickToRun => "Click-to-Run", 
				OfficeInstallKind.Msi => "MSI", 
				OfficeInstallKind.Both => "Click-to-Run + MSI", 
				_ => L("không rõ loại", "unknown type"), 
			};
			list.Add(L($"Đang có Office ({value}) {installed.Version} {installed.Platform}".TrimEnd(), $"Office installed ({value}) {installed.Version} {installed.Platform}".TrimEnd()));
			if (installed.ProductReleaseIds.Count > 0)
			{
				list.Add(L("Sản phẩm: " + string.Join(", ", installed.ProductReleaseIds), "Products: " + string.Join(", ", installed.ProductReleaseIds)));
			}
			if (installed.Channel.Length > 0)
			{
				list.Add(L("Kênh cập nhật: " + installed.Channel, "Update channel: " + installed.Channel));
			}
			if (installed.Languages.Count > 0)
			{
				list.Add(L("Ngôn ngữ: " + string.Join(", ", installed.Languages), "Languages: " + string.Join(", ", installed.Languages)));
			}
			if (installed.HasVisio || installed.HasProject)
			{
				list.Add(L("Có Visio / Project trên máy.", "Visio / Project is installed."));
			}
			_existing.Text = ExistingSummary(installed);
			_existing.ToolTip = string.Join("\n", list);
		}
		PaintTools(syncChannel: true);
		Refresh();
	}

	private IEnumerable<string> Conflicts()
	{
		InstalledOffice o = _installed;
		if (o != null && o.Error.Length <= 0)
		{
			if (o.MsiProducts.Count > 0 || o.Kind == OfficeInstallKind.Msi || o.Kind == OfficeInstallKind.Both)
			{
				yield return L("Máy có Office bản MSI (" + string.Join(", ", o.MsiProducts) + "). Bản MSI không cài chung được với bản Office cài qua mạng (Microsoft 365, Office 2016 trở lên); hãy tự gỡ bản MSI trong Cài đặt → Ứng dụng trước khi cài.", "This PC has MSI Office (" + string.Join(", ", o.MsiProducts) + "). MSI Office cannot coexist with online-installed Office (Microsoft 365, Office 2016 or later); remove the MSI version yourself in Settings → Apps before installing.");
			}
			string text = OfficeConfigXml.ResolveArch(Arch, _os64, o);
			if (OfficeDeployLogic.ArchConflict(o, text))
			{
				yield return ArchConflictText(text);
			}
			if (o.RunningApps.Count > 0)
			{
				yield return L("Office đang mở: " + string.Join(", ", o.RunningApps) + ". Hãy lưu và đóng trước khi cài.", "Office is running: " + string.Join(", ", o.RunningApps) + ". Save your work and close it before installing.");
			}
		}
	}

	private static string ArchConflictText(string want)
	{
		string value = ((want == "64") ? "32" : "64");
		return L($"Office trên máy là {value}-bit nhưng đang chọn {want}-bit. Không cài được khác kiến trúc khi bản cũ còn trên máy; chọn {value}-bit hoặc tự gỡ bản cũ trước.", $"Installed Office is {value}-bit but {want}-bit is selected. A different architecture cannot be installed while the old one is present; choose {value}-bit or remove the old version yourself first.");
	}

	private async Task PaintDiskInfoAsync()
	{
		int gen = ++_diskGen;
		string dir = _cacheDir.Text.Trim();
		string text = await Task.Run(() => DiskText(dir));
		if (gen == _diskGen)
		{
			_diskInfo.Text = text;
		}
	}

	private static string DiskText(string dir)
	{
		try
		{
			string pathRoot = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(dir));
			if (string.IsNullOrEmpty(pathRoot))
			{
				return "";
			}
			long availableFreeSpace = new DriveInfo(pathRoot).AvailableFreeSpace;
			string value = StorageToolsService.FormatBytes(availableFreeSpace);
			return (availableFreeSpace < 10737418240L) ? L($"Ổ {pathRoot} còn trống {value} — có thể không đủ (nên còn ít nhất 10 GB).", $"Drive {pathRoot} has {value} free — may not be enough (at least 10 GB recommended).") : L($"Ổ {pathRoot} còn trống {value}.", $"Drive {pathRoot} has {value} free.");
		}
		catch
		{
			return L("Đường dẫn thư mục không hợp lệ.", "The folder path is not valid.");
		}
	}

	private void BrowseDir()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = L("Chọn thư mục tải bộ cài Office", "Choose the folder for Office downloads")
		};
		if (openFolderDialog.ShowDialog(Window.GetWindow(_tabs) ?? this) == true)
		{
			_cacheDir.Text = openFolderDialog.FolderName;
		}
	}

	private void OpenPortal()
	{
		OfficeProduct product = Product;
		if (product == null || product.PortalUrl.Length == 0)
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(product.PortalUrl)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			_status.Text = L("Không mở được trang: " + Diag.UserReason(ex), "Could not open the page: " + Diag.UserReason(ex));
		}
	}

	private void Save<TV>(string key, TV value)
	{
		if (!_restoring)
		{
			if (_plan != null && PlanKey(key) != null)
			{
				SnapshotPlan();
			}
			else
			{
				Prefs.Set(key, value);
			}
		}
	}

	private void SaveApps()
	{
		Save("office.apps", (from a in SelectedApps()
			select a.ToString()).ToArray());
	}

	private void SaveAddOns()
	{
		Save("office.addons", (from kv in _addOns
			where kv.Value.IsEnabled && kv.Value.IsChecked == true
			select kv.Key).ToArray());
	}

	private static int IndexOfTag(ComboBox cb, object tag)
	{
		for (int i = 0; i < cb.Items.Count; i++)
		{
			if (object.Equals((cb.Items[i] as ComboBoxItem)?.Tag, tag))
			{
				return i;
			}
		}
		return -1;
	}

	private void GoNext()
	{
		if (_step == OfficeWizardStep.Pick && _bar.Primary.IsEnabled)
		{
			FillReview();
			Show(OfficeWizardStep.Review);
		}
		else if (_step == OfficeWizardStep.Review && _review.Primary.IsEnabled)
		{
			StartInstall();
		}
	}

	private void GoBack()
	{
		if (!Busy && OfficeWizardLogic.CanBack(_step))
		{
			Show(OfficeWizardStep.Pick);
		}
	}

	private void QuickInstall()
	{
		switch (OfficeWizardLogic.QuickPath(Product, SelectedApps().Count, Prefs.Get("office.terms_ok", fallback: false)))
		{
		case OfficeWizardLogic.QuickInstall.Disabled:
			return;
		case OfficeWizardLogic.QuickInstall.Review:
			GoNext();
			return;
		case OfficeWizardLogic.QuickInstall.AskTerms:
			if (!AskYes(Profile.OfficeLicense.Vi + ".\n\nCA05 hỗ trợ tải và cài đặt Microsoft Office từ nguồn chính thức. Bạn cần có giấy phép Microsoft phù hợp để sử dụng các tính năng yêu cầu bản quyền. Điều khoản sử dụng do Microsoft hiển thị — bạn tự đọc và chấp nhận.", Profile.OfficeLicense.En + ".\n\nCA05 helps you download and install Microsoft Office from the official source. You need a suitable Microsoft license to use features that require one. Microsoft shows its license terms — you read and accept them yourself.", "Đồng ý điều khoản", "Accept Terms"))
			{
				return;
			}
			Prefs.Set("office.terms_ok", value: true);
			break;
		}
		FillReview();
		Show(OfficeWizardStep.Review);
		_review.Agree.IsChecked = true;
		StartInstall();
	}

	private void FillReview()
	{
		OfficeProduct product = Product;
		List<PickCardItem> list = _appItems.Where((PickCardItem i) => i.Selected && i.Enabled).ToList();
		if (product != null && list.Count != 0)
		{
			_review.Agree.IsChecked = false;
			_review.SetPicked(list, (_downloadOnly.IsChecked == true) ? L("Tải về", "Download") : L("Cài đặt", "Install"));
			_review.Title.Text = L($"Xem lại: {product.NameVi} · {list.Count} ứng dụng", $"Review: {product.NameEn} · {list.Count} apps");
			_reviewSize.Text = L("Dung lượng tải ước tính: khoảng " + StorageToolsService.FormatBytes(OfficeWizardLogic.DownloadEstimateBytes(1, SelectedAddOns().Count)) + ". Microsoft không báo trước tổng dung lượng nên đây là ước lượng.", "Estimated download: about " + StorageToolsService.FormatBytes(OfficeWizardLogic.DownloadEstimateBytes(1, SelectedAddOns().Count)) + ". Microsoft does not report the total size in advance, so this is an estimate.");
			List<string> list2 = new List<string>();
			InstalledOffice installed = _installed;
			if (installed != null && installed.Error.Length == 0 && installed.Kind != OfficeInstallKind.None)
			{
				string text = (installed.Version + " " + installed.Platform).Trim();
				list2.Add((text.Length > 0) ? L("Máy đang có Office " + text + ". Muốn thay hẳn bản cũ thì gỡ trước ở mục Công cụ.", "Office " + text + " is already on this PC. To replace it completely, uninstall it first in Toolbox.") : L("Máy đang có Office. Muốn thay hẳn bản cũ thì gỡ trước ở mục Công cụ.", "Office is already on this PC. To replace it completely, uninstall it first in Toolbox."));
			}
			list2.AddRange(Conflicts());
			_reviewWarnText.Text = string.Join(Environment.NewLine, list2);
			_reviewWarn.Visibility = ((list2.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			_configError.Visibility = Visibility.Collapsed;
			_review.Scroll.ScrollToTop();
		}
	}

	private List<string> SelectedAddOns()
	{
		return (from kv in _addOns
			where kv.Value.IsEnabled && kv.Value.IsChecked == true
			select kv.Key).ToList();
	}

	private void StartInstall()
	{
		OfficeProduct product = Product;
		List<OfficeApp> list = SelectedApps();
		if (OfficeWizardLogic.CanStart(product, list.Count, _volume.IsChecked == true, _review.Agree.IsChecked == true))
		{
			OfficeInstallRequest officeInstallRequest = OfficeWizardLogic.BuildRequest(product, list, (string)((ComboBoxItem)_lang.SelectedItem).Tag, Arch, _cacheDir.Text, _keepCache.IsChecked == true, _volume.IsChecked == true, _deployChannel.IsEnabled ? ((string)((ComboBoxItem)_deployChannel.SelectedItem).Tag) : "", SelectedAddOns(), _downloadOnly.IsChecked == true);
			OfficeErrorCode officeErrorCode = OfficeConfigXml.Validate(officeInstallRequest, _os64, out var reason);
			string text = OfficeConfigXml.ResolveArch(officeInstallRequest.Arch, _os64, _installed);
			if (officeErrorCode == OfficeErrorCode.None && !officeInstallRequest.DownloadOnly && OfficeDeployLogic.ArchConflict(_installed, text))
			{
				officeErrorCode = OfficeErrorCode.WrongArchitecture;
				reason = ArchConflictText(text);
			}
			if (officeErrorCode != OfficeErrorCode.None)
			{
				OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(officeErrorCode);
				TextBlock configError = _configError;
				string text2 = L("[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleVi, "[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleEn);
				string obj = ((reason.Length > 0) ? ("\n" + reason) : "");
				string text3 = Pick(officeErrorInfo.FixVi, officeErrorInfo.FixEn);
				configError.Text = text2 + obj + ((text3 != null && text3.Length > 0) ? ("\n" + text3) : "");
				_configError.Visibility = Visibility.Visible;
				_review.Scroll.ScrollToTop();
			}
			else
			{
				_request = officeInstallRequest;
				RunAsync();
			}
		}
	}

	private async Task RunAsync()
	{
		if (_request == null || _step == OfficeWizardStep.Running)
		{
			return;
		}
		if (ToolsBusy)
		{
			_configError.Text = L("Đang có thao tác Office khác chạy — chờ xong rồi thử lại.", "Another Office operation is running — wait until it finishes, then try again.");
			_configError.Visibility = Visibility.Visible;
			return;
		}
		_failDetail = "";
		Show(OfficeWizardStep.Running);
		LockTabs(locked: true);
		_stage = OfficeStage.CheckSystem;
		OfficeStage[] stages = Stages;
		foreach (OfficeStage s in stages)
		{
			PaintStage(s);
		}
		_log.Clear();
		_techLog.Clear();
		_bar3.IsIndeterminate = false;
		_bar3.Value = 0.0;
		_bytes.Text = "";
		_runStart = DateTime.Now;
		_meterClock.Restart();
		_meter.Start(NetBytes(), 0.0);
		_officeBase = -1L;
		_dlPct = (_instPct = 0.0);
		Task.Run((Func<long>)OfficeFilesBytes).ContinueWith((Task<long> t) =>
		{
			_officeBase = t.Result;
			_officeNow = t.Result;
		}, TaskScheduler.FromCurrentSynchronizationContext());
		if (_runTimer == null)
		{
			_runTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
		}
		_runTimer.Tick -= OnRunTick;
		_runTimer.Tick += OnRunTick;
		_runTimer.Start();
		PaintRun();
		_runPage.Stop.IsEnabled = true;
		_cts = new CancellationTokenSource();
		Progress<OfficeProgress> progress = new Progress<OfficeProgress>(OnProgress);
		OfficeRunResult officeRunResult;
		try
		{
			officeRunResult = await new OfficeDeployService(_detector).RunAsync(_request, progress, _cts.Token);
		}
		catch (OperationCanceledException)
		{
			officeRunResult = new OfficeRunResult
			{
				Error = OfficeErrorCode.Cancelled
			};
		}
		catch (Exception ex2)
		{
			Diag.Log("Office", "Error", "RunAsync", ex2);
			officeRunResult = new OfficeRunResult
			{
				Error = OfficeErrorCode.Unknown,
				TechLog = ex2.ToString()
			};
		}
		finally
		{
			_cts.Dispose();
			_cts = null;
			_runTimer?.Stop();
		}
		AppTelemetryService.TrackOfficeInstall(_request, officeRunResult);
		if (officeRunResult.TechLog.Length > 0)
		{
			_techLog.AppendText(officeRunResult.TechLog + "\n");
		}
		if (officeRunResult.Downloaded)
		{
			_dlPct = 100.0;
		}
		if (officeRunResult.Installed)
		{
			_instPct = 100.0;
		}
		_meter.Finish();
		PaintRun();
		ShowResult(officeRunResult);
		LockTabs(locked: false);
		if (officeRunResult.Error == OfficeErrorCode.None)
		{
			MarkFlow(3);
		}
		await DetectAsync();
		LoadInventoryAsync();
	}

	private void OnProgress(OfficeProgress p)
	{
		if (Array.IndexOf(Stages, p.Stage) > Array.IndexOf(Stages, _stage))
		{
			_stage = p.Stage;
			OfficeStage[] stages = Stages;
			foreach (OfficeStage s in stages)
			{
				PaintStage(s);
			}
		}
		if (p.Stage == OfficeStage.DownloadOffice)
		{
			long? bytesDone = p.BytesDone;
			if (bytesDone.HasValue)
			{
				long valueOrDefault = bytesDone.GetValueOrDefault();
				_meter.Report(valueOrDefault, p.BytesPerSecond);
			}
		}
		OfficeStage stage = p.Stage;
		bool flag = (uint)(stage - 8) <= 1u;
		if (flag || Array.IndexOf(Stages, p.Stage) > Array.IndexOf(Stages, OfficeStage.DownloadOffice))
		{
			stage = p.Stage;
			if ((uint)(stage - 8) > 1u)
			{
				_dlPct = 100.0;
			}
			_meter.Finish();
		}
		PaintRun();
		string text = Pick(p.DetailVi, p.DetailEn);
		flag = text.Length > 0;
		if (flag)
		{
			stage = p.Stage;
			bool flag2 = (uint)(stage - 8) <= 1u;
			flag = flag2;
		}
		if (flag)
		{
			_failDetail = text;
		}
		if (text.Length > 0)
		{
			_log.AppendText($"{DateTime.Now:HH:mm:ss}  {text}\n");
			_log.ScrollToEnd();
		}
		if (p.TechLine.Length > 0)
		{
			_techLog.AppendText(p.TechLine + "\n");
			_techLog.ScrollToEnd();
		}
	}

	private void OnRunTick(object sender, EventArgs e)
	{
		_meter.Sample(NetBytes(), _meterClock.Elapsed.TotalSeconds);
		int num;
		if (_stage != OfficeStage.DownloadOffice)
		{
			num = ((_stage == OfficeStage.Install) ? 1 : 0);
			if (num == 0)
			{
				goto IL_0096;
			}
		}
		else
		{
			num = 1;
		}
		if (_dlPct < 100.0 && !_meter.Finished)
		{
			_dlPct = Math.Max(_dlPct, Math.Min(99.0, 100.0 * (double)_meter.Bytes / (double)DownloadEstimate()));
		}
		goto IL_0096;
		IL_0096:
		if (num != 0 && _officeBase >= 0 && !_officeMeasuring && (DateTime.Now - _runStart).Seconds % 3 == 0)
		{
			_officeMeasuring = true;
			Task.Run((Func<long>)OfficeFilesBytes).ContinueWith((Task<long> t) =>
			{
				_officeMeasuring = false;
				_officeNow = t.Result;
				_instPct = Math.Max(_instPct, Math.Min(99.0, 100.0 * (double)Math.Max(0L, _officeNow - _officeBase) / (double)InstallEstimate()));
				if (_stage == OfficeStage.DownloadOffice)
				{
					OfficeInstallRequest request = _request;
					if (request != null && !request.DownloadOnly && _officeNow - _officeBase > 104857600)
					{
						_stage = OfficeStage.Install;
						OfficeStage[] stages = Stages;
						foreach (OfficeStage s in stages)
						{
							PaintStage(s);
						}
					}
				}
			}, TaskScheduler.FromCurrentSynchronizationContext());
		}
		PaintRun();
	}

	private long DownloadEstimate()
	{
		return OfficeWizardLogic.DownloadEstimateBytes(_request?.Languages.Count ?? 1, _request?.AddOns.Count ?? 0);
	}

	private long InstallEstimate()
	{
		return DownloadEstimate();
	}

	private void PaintRun()
	{
		bool flag = _request?.DownloadOnly ?? false;
		double val = (flag ? _dlPct : ((_dlPct + _instPct) / 2.0));
		_bar3.Value = Math.Max(_bar3.Value, val);
		int num = (int)(DateTime.Now - _runStart).TotalSeconds;
		var (num2, num3) = _meter.Shown(DownloadEstimate());
		string text;
		if (num2.HasValue)
		{
			long valueOrDefault = num2.GetValueOrDefault();
			text = StorageToolsService.FormatBytes(valueOrDefault);
		}
		else
		{
			text = "";
		}
		string text2 = text;
		string text3;
		if (num3.HasValue)
		{
			double valueOrDefault2 = num3.GetValueOrDefault();
			text3 = StorageToolsService.FormatBytes((long)valueOrDefault2);
		}
		else
		{
			text3 = "";
		}
		string text4 = text3;
		string text5 = ((text4.Length > 0) ? L(text4 + "/giây", text4 + "/s") : "");
		string text6 = ((text2.Length > 0) ? ("   ·   " + text2) : "") + ((text5.Length > 0) ? ("   ·   " + text5) : "");
		_dlLine.Text = L("Tải về: " + fmt(_dlPct) + text6, "Download: " + fmt(_dlPct) + text6);
		_instLine.Text = L("Cài đặt: " + fmt(_instPct), "Install: " + fmt(_instPct));
		_instLine.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		_bytes.Text = L($"Đã chạy {num / 60} phút {num % 60} giây. Microsoft không báo tổng dung lượng nên % là ước lượng.", $"Running for {num / 60} min {num % 60} s. Microsoft does not report the total size, so % is an estimate.");
		static string fmt(double v)
		{
			if (!(v >= 100.0))
			{
				return L($"khoảng {(int)v} %", $"about {(int)v} %");
			}
			return "100 %";
		}
	}

	private static long NetBytes()
	{
		long num = 0L;
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (OfficeDeployLogic.CountsForDownload(networkInterface.OperationalStatus == OperationalStatus.Up, networkInterface.NetworkInterfaceType, networkInterface.Name, networkInterface.Description))
				{
					num += networkInterface.GetIPStatistics().BytesReceived;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Office.NetBytes", ex);
		}
		return num;
	}

	private void PaintStage(OfficeStage s)
	{
		int num = Array.IndexOf(Stages, _stage);
		int num2 = Array.IndexOf(Stages, s);
		TextBlock textBlock = _stageRows[s];
		string text;
		if (num2 < num || (_stage == OfficeStage.Done && num2 == num))
		{
			text = "✓";
		}
		else
		{
			text = ((num2 == num) ? "►" : "○");
		}
		textBlock.Text = text + "  " + StageName(s);
		TextBlock textBlock2 = textBlock;
		Brush foreground;
		if (num2 < num || _stage == OfficeStage.Done)
		{
			foreground = _ok;
		}
		else
		{
			foreground = ((num2 == num) ? _accent : _sub);
		}
		textBlock2.Foreground = foreground;
		textBlock.FontWeight = ((num2 == num) ? FontWeights.SemiBold : FontWeights.Normal);
	}

	private void CancelRun()
	{
		if (_cts != null)
		{
			_cts.Cancel();
			_runPage.Stop.IsEnabled = false;
			_status.Text = L("Đang hủy — chờ tiến trình dừng hẳn…", "Cancelling — waiting for the process to stop…");
		}
	}

	private void ShowResult(OfficeRunResult r)
	{
		_resultLines.Children.Clear();
		Line(L("Đã tải bộ cài", "Downloaded"), r.Downloaded);
		bool flag = r.OfflineFolder.Length > 0;
		if (flag)
		{
			_resultLines.Children.Add(Text(L("Bộ cài offline: " + r.OfflineFolder + "\nĐể cài: mở thư mục này, chạy với quyền quản trị: setup.exe /configure configuration.xml", "Offline installer: " + r.OfflineFolder + "\nTo install: open this folder and run as administrator: setup.exe /configure configuration.xml"), _fg, 13.5, new Thickness(0.0, 3.0, 0.0, 3.0)));
		}
		else
		{
			Line(L("Đã cài đặt", "Installed"), r.Installed);
		}
		if (r.Installed)
		{
			Line(L("Đủ ứng dụng đã chọn", "All selected apps present"), r.AppsVerified, (r.MissingApps.Count > 0) ? L("thiếu: " + string.Join(", ", r.MissingApps.Select(AppName)), "missing: " + string.Join(", ", r.MissingApps.Select(AppName))) : "");
		}
		TextBlock element = Text(L("Giấy phép (theo Microsoft báo): " + LicenseText(r.License), "License (as reported by Microsoft): " + LicenseText(r.License)), (r.License == OfficeLicenseState.ActivatedPerMicrosoft) ? _ok : _fg, 13.5, new Thickness(0.0, 3.0, 0.0, 3.0));
		_resultLines.Children.Add(element);
		if (r.RebootRequired)
		{
			_resultLines.Children.Add(Text(L("Cần khởi động lại máy để hoàn tất.", "Restart the PC to finish."), _warn, 13.5, new Thickness(0.0, 3.0, 0.0, 3.0)));
		}
		int? exitCode = r.ExitCode;
		if (exitCode.HasValue)
		{
			int valueOrDefault = exitCode.GetValueOrDefault();
			_resultLines.Children.Add(Text(L($"Mã thoát của setup: {valueOrDefault}", $"Setup exit code: {valueOrDefault}"), _sub, 12.0, new Thickness(0.0, 3.0, 0.0, 3.0)));
		}
		bool flag2 = r.Error != OfficeErrorCode.None;
		_errBox.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		bool flag3 = false;
		if (flag2)
		{
			OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(r.Error);
			_errTitle.Text = L("[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleVi, "[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleEn);
			string text = Pick(officeErrorInfo.CauseVi, officeErrorInfo.CauseEn);
			SetOpt(_errCause, (_failDetail.Length > 0 && text.Length > 0) ? (_failDetail + "\n" + text) : (_failDetail + text), L("Nguyên nhân", "Cause"));
			SetOpt(_errFix, Pick(officeErrorInfo.FixVi, officeErrorInfo.FixEn), L("Cách sửa", "How to fix"));
			flag3 = officeErrorInfo.CanRetry;
		}
		if (r.Installed && _desktopLnk.IsChecked == true)
		{
			AddDesktopShortcutsLine();
		}
		_btnWord.Visibility = ((!r.Installed || FindWord() == null) ? Visibility.Collapsed : Visibility.Visible);
		TextBlock value;
		if (!flag2)
		{
			_stage = OfficeStage.Done;
			OfficeStage[] stages = Stages;
			foreach (OfficeStage s in stages)
			{
				PaintStage(s);
			}
		}
		else if (_stageRows.TryGetValue(_stage, out value))
		{
			value.Text = "✗  " + StageName(_stage);
			value.Foreground = _err;
		}
		_bar3.IsIndeterminate = false;
		if (!flag2)
		{
			_bar3.Value = 100.0;
		}
		Show(OfficeWizardStep.Result);
		_runPage.Retry.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		_runPage.Retry.SetResourceReference(FrameworkElement.StyleProperty, flag3 ? "HubBtnMain" : "HubBtnSoft");
		_runPage.Done.SetResourceReference(FrameworkElement.StyleProperty, flag3 ? "HubBtnSoft" : "HubBtnMain");
		TextBlock status = _status;
		string text2;
		if (r.Error == OfficeErrorCode.Cancelled)
		{
			text2 = L("Đã hủy.", "Cancelled.");
		}
		else if (flag2)
		{
			text2 = L("Chưa hoàn tất — xem lỗi bên trên.", "Not completed — see the error above.");
		}
		else
		{
			text2 = (flag ? L("Đã tải xong bộ cài offline.", "The offline installer is ready.") : L("Đã chạy xong. Hãy mở Word và tự đăng nhập tài khoản Microsoft có giấy phép của bạn.", "Finished. Open Word and sign in with your own licensed Microsoft account."));
		}
		status.Text = text2;
		_status.Foreground = (flag2 ? _warn : _ok);
	}

	private void Line(string label, bool yes, string extra = "")
	{
		string text = (yes ? L("Có", "Yes") : L("Không", "No"));
		string text2 = ((extra.Length > 0) ? $"{label}: {text} ({extra})" : (label + ": " + text));
		_resultLines.Children.Add(Text((yes ? "✓  " : "✗  ") + text2, yes ? _ok : _warn, 13.5, new Thickness(0.0, 3.0, 0.0, 3.0)));
	}

	private static void SetOpt(TextBlock t, string value, string label)
	{
		t.Text = ((value.Length > 0) ? (label + ": " + value) : "");
		t.Visibility = ((value.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private static string LicenseText(OfficeLicenseState s)
	{
		return s switch
		{
			OfficeLicenseState.NotInstalled => L("chưa có Office", "Office not installed"), 
			OfficeLicenseState.NotSignedIn => L("chưa đăng nhập tài khoản Microsoft", "not signed in to a Microsoft account"), 
			OfficeLicenseState.NeedsActivation => L("cần kích hoạt bằng giấy phép của bạn", "needs activation with your license"), 
			OfficeLicenseState.ActivatedPerMicrosoft => L("Microsoft báo đã kích hoạt", "Microsoft reports activated"), 
			OfficeLicenseState.Error => L("không đọc được", "could not be read"), 
			_ => L("chưa rõ", "unknown"), 
		};
	}

	private static string FindWord()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\Winword.exe");
			if (registryKey?.GetValue("") is string text && File.Exists(text.Trim('"')))
			{
				return text.Trim('"');
			}
		}
		catch
		{
		}
		Environment.SpecialFolder[] array = new Environment.SpecialFolder[2]
		{
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86
		};
		foreach (Environment.SpecialFolder folder in array)
		{
			InlineArray5<string> buffer = default;
			buffer[0] = Environment.GetFolderPath(folder);
			buffer[1] = "Microsoft Office";
			buffer[2] = "root";
			buffer[3] = "Office16";
			buffer[4] = "WINWORD.EXE";
			string text2 = System.IO.Path.Combine(buffer);
			if (File.Exists(text2))
			{
				return text2;
			}
		}
		return null;
	}

	private void OpenWord()
	{
		string text = FindWord();
		if (text == null)
		{
			_status.Text = L("Không tìm thấy Word trên máy.", "Word was not found on this PC.");
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(text)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			_status.Text = L("Không mở được Word: " + Diag.UserReason(ex), "Could not open Word: " + Diag.UserReason(ex));
		}
	}

	private void LockTabs(bool locked)
	{
		foreach (TabItem item in (IEnumerable)_tabs.Items)
		{
			item.IsEnabled = !locked || item == _tabs.SelectedItem;
		}
	}

	private static ScrollViewer Scroll(UIElement content)
	{
		return new ScrollViewer
		{
			Content = content,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Padding = new Thickness(0.0, 0.0, 4.0, 0.0)
		};
	}

	private static void PassWheel(PickCardGrid g)
	{
		g.Scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
		g.Scroll.PreviewMouseWheel += (object _, MouseWheelEventArgs e) =>
		{
			if (!e.Handled)
			{
				e.Handled = true;
				(VisualTreeHelper.GetParent(g) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
				{
					RoutedEvent = UIElement.MouseWheelEvent,
					Source = g
				});
			}
		};
	}

	private static FrameworkElement Sized(FrameworkElement f, double w)
	{
		f.Width = w;
		f.VerticalAlignment = VerticalAlignment.Center;
		return f;
	}

	private void Show(OfficeWizardStep step)
	{
		_step = step;
		_pickPage.Visibility = ((step != OfficeWizardStep.Pick) ? Visibility.Collapsed : Visibility.Visible);
		_review.Visibility = ((step != OfficeWizardStep.Review) ? Visibility.Collapsed : Visibility.Visible);
		_runPage.Visibility = ((step < OfficeWizardStep.Running) ? Visibility.Collapsed : Visibility.Visible);
		_steps.Visibility = ((step == OfficeWizardStep.Pick && _plan != null) ? Visibility.Collapsed : Visibility.Visible);
		_steps.Paint(OfficeWizardLogic.Index(step));
		_pResult.Visibility = ((step != OfficeWizardStep.Result) ? Visibility.Collapsed : Visibility.Visible);
		_runPage.Stop.Visibility = ((step != OfficeWizardStep.Running) ? Visibility.Collapsed : Visibility.Visible);
		if (step != OfficeWizardStep.Result)
		{
			_runPage.Retry.Visibility = Visibility.Collapsed;
		}
		_runPage.Done.IsEnabled = step != OfficeWizardStep.Running;
		_runPage.Done.ToolTip = ((step == OfficeWizardStep.Running) ? WizardText.DoneBusyTip : null);
		TextBlock title = _runPage.Title;
		string text;
		if (step != OfficeWizardStep.Running)
		{
			text = L("Kết quả", "Result");
		}
		else
		{
			OfficeInstallRequest request = _request;
			text = ((request != null && request.DownloadOnly) ? L("Đang tải Office", "Downloading Office") : L("Đang cài Office", "Installing Office"));
		}
		title.Text = text;
		Cursor = ((step == OfficeWizardStep.Running) ? Cursors.AppStarting : null);
		if (step < OfficeWizardStep.Running)
		{
			Refresh();
		}
		_status.Foreground = _sub;
		TextBlock status = _status;
		status.Text = step switch
		{
			OfficeWizardStep.Pick => L("Bước 1/3: chọn bản Office, ngôn ngữ và ứng dụng rồi bấm Cài ngay (hoặc Xem lại & tuỳ chọn).", "Step 1/3: choose the edition, language and apps, then press Install Now (or Review & Options)."), 
			OfficeWizardStep.Review => L("Bước 2/3: xem lại tuỳ chọn, tick đồng ý rồi bấm Cài đặt.", "Step 2/3: review the options, tick to accept, then press Install."), 
			OfficeWizardStep.Running => L("Đang chạy… cửa sổ vẫn dùng được, có thể bấm Hủy.", "Running… the window stays usable; you can press Cancel."), 
			_ => _status.Text, 
		};
		Control focus = step switch
		{
			OfficeWizardStep.Running => (Control)_runPage.Stop, 
			OfficeWizardStep.Review => _review.Agree, 
			OfficeWizardStep.Pick => _bar.Primary, 
			_ => _runPage.Done, 
		};
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (focus.IsVisible && focus.IsEnabled)
			{
				focus.Focus();
			}
		}), DispatcherPriority.Loaded);
	}

	private static string StageName(OfficeStage s)
	{
		return s switch
		{
			OfficeStage.CheckSystem => L("Kiểm tra máy", "Check system"), 
			OfficeStage.CheckOffice => L("Kiểm tra Office hiện có", "Check existing Office"), 
			OfficeStage.VerifyConfig => L("Kiểm tra cấu hình", "Verify configuration"), 
			OfficeStage.DownloadOdt => L("Chuẩn bị công cụ cài của Microsoft", "Prepare Microsoft's setup tool"), 
			OfficeStage.DownloadOffice => L("Tải bộ cài Office", "Download Office"), 
			OfficeStage.Install => L("Cài đặt", "Install"), 
			OfficeStage.Verify => L("Xác minh", "Verify"), 
			_ => L("Hoàn tất", "Done"), 
		};
	}

	private static string AppName(OfficeApp a)
	{
		return a switch
		{
			OfficeApp.OneNote => "OneNote", 
			OfficeApp.PowerPoint => "PowerPoint", 
			OfficeApp.OneDrive => "OneDrive", 
			_ => a.ToString(), 
		};
	}

	private static (string Letter, string C1, string C2) AppBrand(OfficeApp a)
	{
		return a switch
		{
			OfficeApp.Word => (Letter: "W", C1: "#2B7CD3", C2: "#185ABD"), 
			OfficeApp.Excel => (Letter: "X", C1: "#21A366", C2: "#107C41"), 
			OfficeApp.PowerPoint => (Letter: "P", C1: "#ED6C47", C2: "#C43E1C"), 
			OfficeApp.Outlook => (Letter: "O", C1: "#28A8EA", C2: "#0F6CBD"), 
			OfficeApp.OneNote => (Letter: "N", C1: "#CA64EA", C2: "#7719AA"), 
			OfficeApp.Access => (Letter: "A", C1: "#C94F60", C2: "#A4373A"), 
			OfficeApp.Publisher => (Letter: "P", C1: "#1A9BA1", C2: "#077568"), 
			OfficeApp.Teams => (Letter: "T", C1: "#7B83EB", C2: "#5B5FC7"), 
			_ => (Letter: "D", C1: "#28A8EA", C2: "#0364B8"), 
		};
	}

	private static string Pick(string vi, string en)
	{
		return L(vi ?? "", string.IsNullOrEmpty(en) ? (vi ?? "") : en);
	}

	private Border Card(string title, params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Text(title, _fg, 16.0, new Thickness(0.0, 0.0, 0.0, 10.0), FontWeights.SemiBold));
		foreach (UIElement element in children)
		{
			stackPanel.Children.Add(element);
		}
		return new Border
		{
			Background = _card,
			BorderBrush = _line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(20.0, 16.0, 20.0, 18.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
			Child = stackPanel
		};
	}

	private static TextBlock Text(string s, Brush fg, double size, Thickness margin, FontWeight? weight = null)
	{
		return new TextBlock
		{
			Text = s,
			Foreground = fg,
			FontSize = size,
			Margin = margin,
			TextWrapping = TextWrapping.Wrap,
			FontWeight = (weight ?? FontWeights.Normal)
		};
	}

	private static TextBlock Styled(TextBlock t, Brush fg)
	{
		t.Foreground = fg;
		t.TextWrapping = TextWrapping.Wrap;
		t.FontSize = 13.0;
		return t;
	}

	private static ComboBoxItem Item(string text, object tag)
	{
		return new ComboBoxItem
		{
			Content = text,
			Tag = tag
		};
	}

	private Button Primary(string text, RoutedEventHandler click)
	{
		Button button = new Button
		{
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		TextBlock textBlock = new TextBlock
		{
			Text = text
		};
		textBlock.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
		{
			Source = button
		});
		button.Content = textBlock;
		button.Click += click;
		return button;
	}

	private Button Btn(string text, Brush bg, Brush border, RoutedEventHandler click)
	{
		Button button = new Button();
		button.Content = text;
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.Cursor = Cursors.Hand;
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += click;
		return button;
	}

	private static SolidColorBrush B(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}

	internal void ShowSection(int index)
	{
		if (index >= 0 && index < _tabs.Items.Count && _tabs.SelectedIndex != index)
		{
			if (ToolsBusy)
			{
				SectionChanged?.Invoke(_tabs.SelectedIndex);
			}
			else
			{
				_tabs.SelectedIndex = index;
			}
		}
	}

	private Task StartReadsAsync()
	{
		if (_readsStarted)
		{
			return Task.CompletedTask;
		}
		_readsStarted = true;
		InlineArray2<Task> buffer = default;
		buffer[0] = DetectAsync();
		buffer[1] = LoadInventoryAsync();
		return Task.WhenAll(buffer);
	}

	internal FrameworkElement DetachContent()
	{
		FrameworkElement frameworkElement = (FrameworkElement)Content;
		Content = null;
		_btnClose.Visibility = Visibility.Collapsed;
		TextElement.SetForeground(frameworkElement, _fg);
		if (frameworkElement is Grid grid)
		{
			foreach (UIElement child in grid.Children)
			{
				if (Grid.GetRow(child) == 0 && child is TextBlock)
				{
					child.Visibility = Visibility.Collapsed;
				}
			}
			grid.Margin = new Thickness(16.0, 0.0, 16.0, 12.0);
		}
		_tabs.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate TargetType='TabControl' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid><TabPanel IsItemsHost='True' Height='0' Visibility='Hidden'/><ContentPresenter x:Name='PART_SelectedContentHost' ContentSource='SelectedContent' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/></Grid></ControlTemplate>");
		_tabs.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (e.OriginalSource == _tabs)
			{
				SectionChanged?.Invoke(_tabs.SelectedIndex);
			}
		};
		frameworkElement.Loaded += async (object _, RoutedEventArgs __) =>
		{
			await StartReadsAsync();
		};
		return frameworkElement;
	}

	private UIElement BuildTechFlow()
	{
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		dockPanel.Children.Add(Text(L("Quy trình cho laptop cũ", "Used-laptop workflow"), _fg, 13.5, new Thickness(0.0), FontWeights.SemiBold));
		dockPanel.Children.Add(Text(L("  ·  từng bước bạn tự bấm, CA05 không tự chạy liên tiếp", "  ·  you start each step yourself, CA05 never chains them"), _sub, 12.5, new Thickness(0.0)));
		stackPanel.Children.Add(dockPanel);
		WrapPanel wrapPanel = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		string[] array = new string[4]
		{
			L("Kiểm tra", "Check"),
			L("Gỡ Office cũ", "Remove old Office"),
			L("Kiểm tra lại", "Check again"),
			L("Cài Office mới", "Install new Office")
		};
		for (int i = 0; i < 4; i++)
		{
			int k = i;
			_flowNums[i] = new TextBlock
			{
				Text = (i + 1).ToString(),
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			_flowDots[i] = new Border
			{
				Width = 28.0,
				Height = 28.0,
				CornerRadius = new CornerRadius(14.0),
				BorderThickness = new Thickness(0.0),
				Child = _flowNums[i]
			};
			_flowNames[i] = new TextBlock
			{
				Text = array[i],
				FontSize = 13.0,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel2.Children.Add(_flowDots[i]);
			stackPanel2.Children.Add(_flowNames[i]);
			Button button = new Button
			{
				Content = stackPanel2,
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				Padding = new Thickness(4.0, 2.0, 6.0, 2.0),
				Cursor = Cursors.Hand,
				FocusVisualStyle = null
			};
			button.Template = FlatButtonTemplate();
			button.Click += (object _, RoutedEventArgs __) =>
			{
				TabControl tabs = _tabs;
				TabItem selectedItem = ((k == 0 || k == 2) ? _tabInspect : ((k == 1) ? _tabUninstall : _tabInstall));
				tabs.SelectedItem = selectedItem;
			};
			wrapPanel.Children.Add(button);
			if (i < 3)
			{
				wrapPanel.Children.Add(new Border
				{
					Width = 32.0,
					Height = 1.5,
					Background = _line,
					Margin = new Thickness(6.0, 0.0, 6.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				});
			}
		}
		stackPanel.Children.Add(wrapPanel);
		stackPanel.Children.Add(Text("ⓘ  " + L("Chủ máy cũ còn bản quyền Office hợp lệ thì không gỡ hộ. Xoá dữ liệu chủ cũ là quy trình khác (đặt lại Windows).", "If the previous owner still has a valid Office license, do not remove it. Wiping their data is a separate process (reset Windows)."), _warn, 12.0, new Thickness(0.0, 10.0, 0.0, 0.0)));
		PaintFlow();
		return new Border
		{
			Background = _card,
			BorderBrush = _line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(20.0, 14.0, 20.0, 14.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Child = stackPanel
		};
	}

	private static ControlTemplate FlatButtonTemplate()
	{
		return (ControlTemplate)XamlReader.Parse("\r\n<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Border x:Name='Bd' Background='Transparent' CornerRadius='16' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center'/></Border>\r\n  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#1A808080'/></Trigger></ControlTemplate.Triggers>\r\n</ControlTemplate>");
	}

	private void MarkFlow(int i)
	{
		_flowDone[i] = true;
		PaintFlow();
	}

	private void PaintFlow()
	{
		for (int i = 0; i < 4; i++)
		{
			bool flag = _flowDone[i];
			_flowDots[i].Background = (flag ? _ok : _accentSoft);
			_flowDots[i].BorderBrush = Brushes.Transparent;
			_flowNums[i].Text = (flag ? "✓" : (i + 1).ToString());
			_flowNums[i].Foreground = (flag ? _card : _accent);
			_flowNames[i].Foreground = (flag ? _ok : _fg);
			_flowNames[i].FontWeight = FontWeights.SemiBold;
		}
	}

	private UIElement BuildInspectTab()
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		_btnInspect = Primary(L("Kiểm tra", "Check"), async (object _, RoutedEventArgs __) =>
		{
			await LoadInventoryAsync(user: true);
		});
		_btnInspect.HorizontalAlignment = HorizontalAlignment.Left;
		_btnInspect.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		stackPanel.Children.Add(_btnInspect);
		GridView gridView = new GridView();
		gridView.Columns.Add(Col(L("Sản phẩm", "Product"), "Name", 250.0));
		gridView.Columns.Add(Col(L("Phiên bản", "Version"), "Version", 120.0));
		gridView.Columns.Add(Col(L("Kiến trúc", "Architecture"), "Arch", 100.0));
		gridView.Columns.Add(Col(L("Nguồn", "Source"), "Source", 90.0));
		gridView.Columns.Add(Col(L("Ngôn ngữ", "Languages"), "Langs", 100.0));
		gridView.Columns.Add(Col(L("Tình trạng", "Status"), "State", 160.0));
		_invGrid.View = gridView;
		_invGrid.Background = _card;
		_invGrid.Foreground = _fg;
		_invGrid.BorderBrush = _line;
		stackPanel.Children.Add(Card(L("Office trên máy", "Office on this PC"), _invGrid, Styled(_invInfo, _sub)));
		_invInfo.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		stackPanel.Children.Add(Card(L("Trạng thái cấp phép (theo Microsoft báo)", "License status (as reported by Microsoft)"), Styled(_invLicense, _fg), Text(L("CA05 chỉ hiện điều Microsoft báo; đây không phải kết luận về tính hợp pháp của giấy phép.", "CA05 only shows what Microsoft reports; this is not a verdict on whether a license is genuine."), _sub, 12.0, new Thickness(0.0, 6.0, 0.0, 0.0))));
		_invInfo.Text = ((InventoryReader == null) ? NotReadyText() : L("Bấm Kiểm tra để đọc Office trên máy.", "Press Check to read Office on this PC."));
		_btnInspect.IsEnabled = InventoryReader != null;
		return stackPanel;
	}

	private static string NotReadyText()
	{
		return L("Phần đọc Office của CA05 chưa sẵn sàng trong bản này.", "CA05's Office reader is not available in this build.");
	}

	private async Task LoadInventoryAsync(bool user = false)
	{
		IOfficeInventoryReader reader = InventoryReader;
		if (reader == null || _invLoading)
		{
			return;
		}
		_invLoading = true;
		_btnInspect.IsEnabled = false;
		_invInfo.Text = L("Đang đọc Office trên máy…", "Reading Office on this PC…");
		try
		{
			_inventory = await Task.Run(() => reader.ReadInventory());
		}
		catch (Exception ex)
		{
			_inventory = new OfficeInventory
			{
				Error = ex.Message
			};
		}
		_invLoading = false;
		_btnInspect.IsEnabled = true;
		OfficeInventory inventory = _inventory;
		_invGrid.ItemsSource = inventory.Products.Select((OfficeInstalledProduct p) => new InvRow
		{
			Name = p.DisplayName,
			Version = p.Version,
			Arch = p.Platform,
			Source = SourceText(p.Source),
			Langs = string.Join(", ", p.Languages),
			State = ((!p.LooksBroken) ? (p.IsLanguagePack ? L("Gói ngôn ngữ", "Language pack") : L("Bình thường", "OK")) : ((p.BrokenReason.Length > 0) ? L("Hỏng / cài dở: " + p.BrokenReason, "Broken / incomplete: " + p.BrokenReason) : L("Hỏng / cài dở", "Broken / incomplete")))
		}).ToList();
		List<string> list = new List<string>();
		if (inventory.Error.Length > 0)
		{
			list.Add(L("Lỗi khi đọc: " + inventory.Error, "Read error: " + inventory.Error));
		}
		list.Add((inventory.Products.Count == 0) ? L("Không tìm thấy Microsoft Office trên máy.", "No Microsoft Office found on this PC.") : L($"Tìm thấy {inventory.Products.Count} mục.", $"Found {inventory.Products.Count} items."));
		if (inventory.RunningApps.Count > 0)
		{
			list.Add(L("Đang mở: " + string.Join(", ", inventory.RunningApps), "Running: " + string.Join(", ", inventory.RunningApps)));
		}
		if (inventory.PstFilesFound)
		{
			list.Add(L("Có tệp dữ liệu Outlook (.pst / .ost) trong hồ sơ người dùng.", "Outlook data files (.pst / .ost) found in the user profile."));
		}
		_invInfo.Text = string.Join("\n", list);
		string text = Pick(inventory.LicenseDetailVi, inventory.LicenseDetailEn);
		_invLicense.Text = LicenseText(inventory.License) + ((text.Length > 0) ? ("\n" + text) : "");
		if (user)
		{
			MarkFlow(_unFinished ? 2 : 0);
		}
		FillUninstallList();
	}

	private static string SourceText(OfficeProductSource s)
	{
		return s switch
		{
			OfficeProductSource.ClickToRun => "Click-to-Run", 
			OfficeProductSource.Msi => "MSI", 
			OfficeProductSource.Store => "Microsoft Store", 
			_ => L("không rõ", "unknown"), 
		};
	}

	private static GridViewColumn Col(string header, string path, double width)
	{
		return new GridViewColumn
		{
			Header = header,
			DisplayMemberBinding = new Binding(path),
			Width = width
		};
	}

	private Border Section(string title, string sub, UIElement right, params UIElement[] rows)
	{
		return SectionI(null, null, null, title, sub, right, rows);
	}

	private static Brush T(string key, string fallback)
	{
		return (Application.Current?.TryFindResource(key) as Brush) ?? B(fallback);
	}

	private static LinearGradientBrush Grad(string a, string b)
	{
		return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), new Point(0.0, 0.0), new Point(1.0, 1.0));
	}

	private static Border IconBadge(string glyph, string c1, string c2, double size = 36.0, double radius = 10.0, double fontSize = 17.0, FontFamily font = null)
	{
		return new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(radius),
			Background = Grad(c1, c2),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = glyph,
				FontFamily = (font ?? new FontFamily("Segoe MDL2 Assets")),
				FontSize = fontSize,
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
	}

	private static ImageSource BadgeImage(string glyph, string c1, string c2, string font = "Segoe MDL2 Assets")
	{
		DrawingGroup drawingGroup = new DrawingGroup();
		drawingGroup.Children.Add(new GeometryDrawing(Grad(c1, c2), null, new RectangleGeometry(new Rect(0.0, 0.0, 52.0, 52.0), 12.0, 12.0)));
		FormattedText formattedText = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 24.0, Brushes.White, 1.0);
		drawingGroup.Children.Add(new GeometryDrawing(Brushes.White, null, formattedText.BuildGeometry(new Point((52.0 - formattedText.Width) / 2.0, (52.0 - formattedText.Height) / 2.0))));
		drawingGroup.Freeze();
		return new DrawingImage(drawingGroup);
	}

	private static ImageSource InstalledLogo(string name)
	{
		lock (_logoCache)
		{
			if (_logoCache.TryGetValue(name, out var value))
			{
				return value;
			}
			ImageSource imageSource = null;
			try
			{
				string text = ((_office16.Value == null) ? null : System.IO.Path.Combine(_office16.Value, "LogoImages", name + "Small.scale-180.png"));
				if (text != null && File.Exists(text))
				{
					BitmapImage bitmapImage = new BitmapImage();
					bitmapImage.BeginInit();
					bitmapImage.UriSource = new Uri(text);
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.EndInit();
					imageSource = Trim(new FormatConvertedBitmap(bitmapImage, PixelFormats.Bgra32, null, 0.0));
					imageSource.Freeze();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Office.logo." + name, ex);
				imageSource = null;
			}
			return _logoCache[name] = imageSource;
		}
	}

	private static BitmapSource Trim(BitmapSource src)
	{
		int pixelWidth = src.PixelWidth;
		int pixelHeight = src.PixelHeight;
		byte[] array = new byte[pixelWidth * pixelHeight * 4];
		src.CopyPixels(array, pixelWidth * 4, 0);
		int num = pixelWidth;
		int num2 = pixelHeight;
		int num3 = -1;
		int num4 = -1;
		for (int i = 0; i < pixelHeight; i++)
		{
			for (int j = 0; j < pixelWidth; j++)
			{
				if (array[(i * pixelWidth + j) * 4 + 3] > 16)
				{
					if (j < num)
					{
						num = j;
					}
					if (j > num3)
					{
						num3 = j;
					}
					if (i < num2)
					{
						num2 = i;
					}
					if (i > num4)
					{
						num4 = i;
					}
				}
			}
		}
		if (num3 < 0)
		{
			return src;
		}
		int num5 = Math.Max(num3 - num, num4 - num2) + 5;
		int num6 = (num + num3) / 2;
		int num7 = (num2 + num4) / 2;
		int num8 = Math.Clamp(num6 - num5 / 2, 0, Math.Max(0, pixelWidth - num5));
		int num9 = Math.Clamp(num7 - num5 / 2, 0, Math.Max(0, pixelHeight - num5));
		return new CroppedBitmap(src, new Int32Rect(num8, num9, Math.Min(num5, pixelWidth - num8), Math.Min(num5, pixelHeight - num9)));
	}

	private static ImageSource OfficeLogo()
	{
		ImageSource imageSource = InstalledLogo("FirstRunLogo");
		if (imageSource != null)
		{
			return imageSource;
		}
		lock (_logoCache)
		{
			if (_logoCache.TryGetValue("*office", out var value))
			{
				return value;
			}
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = new Point(0.0, 0.0),
				EndPoint = new Point(1.0, 1.0)
			};
			linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF8F3F"), 0.0));
			linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E6491C"), 0.5));
			linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#B8231C"), 1.0));
			Geometry geometry = Geometry.Parse("F0 M 10,12 L 32,4 L 43,8 L 43,44 L 32,48 L 10,40 Z M 19,16.5 L 32,13 L 32,39 L 19,35.5 Z");
			DrawingGroup drawingGroup = new DrawingGroup();
			drawingGroup.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0.0, 0.0, 52.0, 52.0))));
			drawingGroup.Children.Add(new GeometryDrawing(linearGradientBrush, null, geometry));
			drawingGroup.Freeze();
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return _logoCache["*office"] = drawingImage;
		}
	}

	private static ImageSource AppIcon(OfficeApp a)
	{
		string text = a switch
		{
			OfficeApp.Word => "WinWord", 
			OfficeApp.Excel => "Excel", 
			OfficeApp.PowerPoint => "PowerPnt", 
			OfficeApp.Outlook => "Outlook", 
			OfficeApp.OneNote => "OneNote", 
			OfficeApp.Access => "MSAccess", 
			OfficeApp.Publisher => "MSPub", 
			_ => null, 
		};
		if (text != null)
		{
			ImageSource imageSource = InstalledLogo(text);
			if (imageSource != null)
			{
				return imageSource;
			}
		}
		var (textToFormat, a2, text2) = AppBrand(a);
		lock (_logoCache)
		{
			string key = "*app" + a;
			if (_logoCache.TryGetValue(key, out var value))
			{
				return value;
			}
			DrawingGroup drawingGroup = new DrawingGroup();
			drawingGroup.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0.0, 0.0, 52.0, 52.0))));
			drawingGroup.Children.Add(new GeometryDrawing(Grad(a2, text2), null, new RectangleGeometry(new Rect(15.0, 5.0, 33.0, 42.0), 6.0, 6.0)));
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(90, byte.MaxValue, byte.MaxValue, byte.MaxValue));
			solidColorBrush.Freeze();
			for (int i = 0; i < 4; i++)
			{
				drawingGroup.Children.Add(new GeometryDrawing(solidColorBrush, null, new RectangleGeometry(new Rect(31.0, 12 + i * 8, 12.0, 3.0), 1.5, 1.5)));
			}
			SolidColorBrush solidColorBrush2 = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0));
			solidColorBrush2.Freeze();
			drawingGroup.Children.Add(new GeometryDrawing(solidColorBrush2, null, new RectangleGeometry(new Rect(4.0, 17.0, 27.0, 27.0), 5.0, 5.0)));
			drawingGroup.Children.Add(new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString(text2)), null, new RectangleGeometry(new Rect(3.0, 15.0, 27.0, 27.0), 5.0, 5.0)));
			FormattedText formattedText = new FormattedText(textToFormat, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 18.0, Brushes.White, 1.0);
			drawingGroup.Children.Add(new GeometryDrawing(Brushes.White, null, formattedText.BuildGeometry(new Point(3.0 + (27.0 - formattedText.Width) / 2.0, 15.0 + (27.0 - formattedText.Height) / 2.0))));
			drawingGroup.Freeze();
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return _logoCache[key] = drawingImage;
		}
	}

	private Border Hero(ImageSource logo, string eyebrow, string title, UIElement body, params string[] pills)
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush
		{
			StartPoint = new Point(0.0, 0.0),
			EndPoint = new Point(1.0, 1.0)
		};
		linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C2410C"), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#BE185D"), 0.55));
		linearGradientBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#6D28D9"), 1.0));
		Grid grid = new Grid();
		grid.Children.Add(new Ellipse
		{
			Width = 240.0,
			Height = 240.0,
			Fill = B("#14FFFFFF"),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, -120.0, -60.0, 0.0),
			IsHitTestVisible = false
		});
		grid.Children.Add(new Ellipse
		{
			Width = 150.0,
			Height = 150.0,
			Fill = B("#0FFFFFFF"),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0.0, 0.0, 220.0, -80.0),
			IsHitTestVisible = false
		});
		DockPanel dockPanel = new DockPanel();
		Border element = new Border
		{
			Width = 64.0,
			Height = 64.0,
			CornerRadius = new CornerRadius(12.0),
			Margin = new Thickness(0.0, 0.0, 20.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Background = B("#F2FFFFFF"),
			BorderBrush = B("#40FFFFFF"),
			BorderThickness = new Thickness(1.0),
			Child = new Image
			{
				Source = logo,
				Width = 42.0,
				Height = 42.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Text(eyebrow, B("#D9FFFFFF"), 11.5, new Thickness(0.0, 0.0, 0.0, 4.0), FontWeights.Bold));
		stackPanel.Children.Add(Text(title, Brushes.White, 22.0, new Thickness(0.0, 0.0, 0.0, 6.0), FontWeights.Bold));
		if (body != null)
		{
			stackPanel.Children.Add(body);
		}
		if (pills.Length != 0)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			};
			foreach (string text in pills)
			{
				wrapPanel.Children.Add(new Border
				{
					CornerRadius = new CornerRadius(12.0),
					Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
					Margin = new Thickness(0.0, 4.0, 8.0, 0.0),
					Background = B("#26FFFFFF"),
					Child = Text("✓  " + text, Brushes.White, 12.0, new Thickness(0.0), FontWeights.SemiBold)
				});
			}
			stackPanel.Children.Add(wrapPanel);
		}
		dockPanel.Children.Add(stackPanel);
		grid.Children.Add(dockPanel);
		return new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(24.0, 22.0, 24.0, 22.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0),
			Background = linearGradientBrush,
			ClipToBounds = true,
			Child = grid,
			Effect = new DropShadowEffect
			{
				BlurRadius = 18.0,
				ShadowDepth = 3.0,
				Direction = 270.0,
				Opacity = 0.16,
				Color = Colors.Black
			}
		};
	}

	private StackPanel GroupHead(string title, string sub)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(2.0, 4.0, 2.0, 10.0)
		};
		stackPanel.Children.Add(Text(title, _fg, 17.0, new Thickness(0.0), FontWeights.SemiBold));
		if (!string.IsNullOrEmpty(sub))
		{
			stackPanel.Children.Add(Text(sub, _sub, 12.5, new Thickness(0.0, 2.0, 0.0, 0.0)));
		}
		return stackPanel;
	}

	private UniformGrid TileGrid(params UIElement[] tiles)
	{
		UniformGrid g = new UniformGrid
		{
			Columns = 2,
			Margin = new Thickness(0.0, 0.0, -12.0, 6.0)
		};
		g.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			int num2 = Math.Max(1, Math.Min(3, (int)(e.NewSize.Width / 360.0)));
			if (g.Columns != num2)
			{
				g.Columns = num2;
			}
		};
		foreach (UIElement element in tiles)
		{
			g.Children.Add(element);
		}
		return g;
	}

	private Border Tile(string glyph, string c1, string c2, string title, UIElement desc, UIElement action)
	{
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		if (action != null)
		{
			if (action is FrameworkElement frameworkElement)
			{
				frameworkElement.HorizontalAlignment = HorizontalAlignment.Left;
				if (frameworkElement is Button button)
				{
					button.Margin = new Thickness(0.0);
				}
			}
			Border element = new Border
			{
				Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
				Child = action
			};
			DockPanel.SetDock(element, Dock.Bottom);
			dockPanel.Children.Add(element);
		}
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		Border border = IconBadge(glyph, c1, c2, 40.0, 11.0, 18.0);
		border.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel2.Children.Add(border);
		TextBlock textBlock = Text(title, _fg, 15.0, new Thickness(0.0), FontWeights.SemiBold);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		dockPanel2.Children.Add(textBlock);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		if (desc is TextBlock textBlock2)
		{
			textBlock2.FontSize = 12.5;
			textBlock2.Foreground = _sub;
			textBlock2.LineHeight = 18.0;
		}
		dockPanel.Children.Add(desc ?? new Border());
		Border card = new Border
		{
			Background = _card,
			BorderBrush = _line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(18.0, 16.0, 18.0, 16.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 12.0),
			Child = dockPanel
		};
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			card.BorderBrush = _accent;
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			card.BorderBrush = _line;
		};
		return card;
	}

	private Border SectionI(string glyph, string c1, string c2, string title, string sub, UIElement right, params UIElement[] rows)
	{
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(20.0, 16.0, 16.0, 16.0)
		};
		if (right != null)
		{
			DockPanel.SetDock(right, Dock.Right);
			dockPanel.Children.Add(right);
		}
		if (glyph != null)
		{
			Border border = ((c1 != null) ? IconBadge(glyph, c1, c2 ?? c1, 40.0, 11.0, 18.0) : new Border
			{
				Width = 40.0,
				Height = 40.0,
				CornerRadius = new CornerRadius(8.0),
				Background = _accentSoft,
				VerticalAlignment = VerticalAlignment.Center,
				Child = new TextBlock
				{
					Text = glyph,
					FontFamily = new FontFamily("Segoe MDL2 Assets"),
					FontSize = 17.0,
					Foreground = _accent,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			});
			border.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
			DockPanel.SetDock(border, Dock.Left);
			dockPanel.Children.Add(border);
		}
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		stackPanel2.Children.Add(Text(title, _fg, 16.0, new Thickness(0.0), FontWeights.SemiBold));
		if (!string.IsNullOrEmpty(sub))
		{
			stackPanel2.Children.Add(Text(sub, _sub, 12.5, new Thickness(0.0, 2.0, 0.0, 0.0)));
		}
		dockPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(dockPanel);
		foreach (UIElement uIElement in rows)
		{
			if (uIElement != null)
			{
				Border border2 = new Border
				{
					Height = 1.0,
					Background = _line,
					Opacity = 0.7
				};
				if (uIElement is FrameworkElement source)
				{
					border2.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility")
					{
						Source = source
					});
				}
				stackPanel.Children.Add(border2);
				stackPanel.Children.Add(uIElement);
			}
		}
		return new Border
		{
			Background = _card,
			BorderBrush = _line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
			Child = stackPanel
		};
	}

	private Grid Row(string title, UIElement desc, UIElement control, double controlWidth = 300.0)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(20.0, 12.0, 20.0, 12.0),
			MinHeight = 36.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		stackPanel.Children.Add(Text(title, _fg, 13.5, new Thickness(0.0)));
		if (desc != null)
		{
			if (desc is TextBlock textBlock)
			{
				textBlock.FontSize = 13.0;
				textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
			}
			stackPanel.Children.Add(desc);
		}
		grid.Children.Add(stackPanel);
		if (control != null)
		{
			if (control is FrameworkElement frameworkElement && controlWidth > 0.0 && !(frameworkElement is CheckBox))
			{
				frameworkElement.Width = controlWidth;
			}
			if (control is FrameworkElement frameworkElement2)
			{
				frameworkElement2.VerticalAlignment = VerticalAlignment.Center;
			}
			Grid.SetColumn(control, 1);
			grid.Children.Add(control);
		}
		return grid;
	}

	private CheckBox Switch(CheckBox c)
	{
		if (_switchStyle == null)
		{
			_switchStyle = BuildSwitchStyle();
		}
		c.Style = _switchStyle;
		c.Foreground = _fg;
		return c;
	}

	private Style BuildSwitchStyle()
	{
		string value = ((SolidColorBrush)_accent).Color.ToString();
		string value2 = ((SolidColorBrush)_sub).Color.ToString();
		return (Style)XamlReader.Parse($"\r\n<Style TargetType='CheckBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Setter Property='Cursor' Value='Hand'/>\r\n  <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>\r\n  <Setter Property='Template'>\r\n    <Setter.Value>\r\n      <ControlTemplate TargetType='CheckBox'>\r\n        <StackPanel Orientation='Horizontal' Background='Transparent'>\r\n          <Grid Width='40' Height='20' VerticalAlignment='Center'>\r\n            <Border x:Name='Track' CornerRadius='10' Background='Transparent' BorderBrush='{value2}' BorderThickness='1.5'/>\r\n            <Ellipse x:Name='Thumb' Width='10' Height='10' Fill='{value2}' HorizontalAlignment='Left' Margin='5,0,0,0'/>\r\n          </Grid>\r\n          <ContentPresenter x:Name='Cp' Margin='10,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>\r\n        </StackPanel>\r\n        <ControlTemplate.Triggers>\r\n          <Trigger Property='IsChecked' Value='True'>\r\n            <Setter TargetName='Track' Property='Background' Value='{value}'/>\r\n            <Setter TargetName='Track' Property='BorderBrush' Value='{value}'/>\r\n            <Setter TargetName='Thumb' Property='Fill' Value='White'/>\r\n            <Setter TargetName='Thumb' Property='Width' Value='12'/>\r\n            <Setter TargetName='Thumb' Property='Height' Value='12'/>\r\n            <Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/>\r\n            <Setter TargetName='Thumb' Property='Margin' Value='0,0,4,0'/>\r\n          </Trigger>\r\n          <Trigger Property='Content' Value='{{x:Null}}'>\r\n            <Setter TargetName='Cp' Property='Margin' Value='0'/>\r\n          </Trigger>\r\n          <Trigger Property='IsKeyboardFocused' Value='True'>\r\n            <Setter TargetName='Track' Property='BorderThickness' Value='2'/>\r\n            <Setter TargetName='Track' Property='BorderBrush' Value='{value}'/>\r\n          </Trigger>\r\n          <Trigger Property='IsEnabled' Value='False'>\r\n            <Setter Property='Opacity' Value='0.4'/>\r\n          </Trigger>\r\n        </ControlTemplate.Triggers>\r\n      </ControlTemplate>\r\n    </Setter.Value>\r\n  </Setter>\r\n</Style>");
	}

	private void StyleTabs(bool dark)
	{
		string value = (dark ? "#2C2C2C" : "#EAEAEA");
		string value2 = (dark ? "#383838" : "#DEDEDE");
		string value3 = ((SolidColorBrush)_sub).Color.ToString();
		string value4 = ((SolidColorBrush)_accent).Color.ToString();
		string value5 = (dark ? "#000000" : "#FFFFFF");
		string xamlText = $"\r\n<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Style TargetType='TabItem'>\r\n    <Setter Property='Foreground' Value='{value3}'/>\r\n    <Setter Property='FontSize' Value='13.5'/>\r\n    <Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'>\r\n      <Setter.Value>\r\n        <ControlTemplate TargetType='TabItem'>\r\n          <Border x:Name='Bd' CornerRadius='8' Padding='18,8' Margin='2' Background='Transparent'>\r\n            <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>\r\n          </Border>\r\n          <ControlTemplate.Triggers>\r\n            <Trigger Property='IsSelected' Value='True'>\r\n              <Setter TargetName='Bd' Property='Background' Value='{value4}'/>\r\n              <Setter Property='Foreground' Value='{value5}'/>\r\n              <Setter Property='FontWeight' Value='SemiBold'/>\r\n            </Trigger>\r\n            <MultiTrigger>\r\n              <MultiTrigger.Conditions>\r\n                <Condition Property='IsMouseOver' Value='True'/>\r\n                <Condition Property='IsSelected' Value='False'/>\r\n              </MultiTrigger.Conditions>\r\n              <Setter TargetName='Bd' Property='Background' Value='{value2}'/>\r\n            </MultiTrigger>\r\n            <Trigger Property='IsEnabled' Value='False'>\r\n              <Setter Property='Opacity' Value='0.45'/>\r\n            </Trigger>\r\n          </ControlTemplate.Triggers>\r\n        </ControlTemplate>\r\n      </Setter.Value>\r\n    </Setter>\r\n  </Style>\r\n  <Style TargetType='TabControl'>\r\n    <Setter Property='Template'>\r\n      <Setter.Value>\r\n        <ControlTemplate TargetType='TabControl'>\r\n          <DockPanel>\r\n            <Border DockPanel.Dock='Top' HorizontalAlignment='Left' CornerRadius='9' Background='{value}' Padding='3' Margin='0,0,0,14'>\r\n              <TabPanel IsItemsHost='True'/>\r\n            </Border>\r\n            <ContentPresenter ContentSource='SelectedContent'/>\r\n          </DockPanel>\r\n        </ControlTemplate>\r\n      </Setter.Value>\r\n    </Setter>\r\n  </Style>\r\n</ResourceDictionary>";
		_tabs.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(xamlText));
	}

	private static string PlanKey(string prefKey)
	{
		return prefKey switch
		{
			"office.product" => "product", 
			"office.apps" => "apps", 
			"office.lang" => "lang", 
			"office.arch" => "arch", 
			"office.channel" => "channel", 
			"office.addons" => "addons", 
			_ => null, 
		};
	}

	private string GetText(string prefKey)
	{
		if (_plan != null)
		{
			string text = PlanKey(prefKey);
			if (text != null)
			{
				if (!_plan.TryGetValue(text, out var value))
				{
					return null;
				}
				return value;
			}
		}
		return Prefs.Get<string>(prefKey);
	}

	private string[] GetList(string prefKey)
	{
		if (_plan == null || PlanKey(prefKey) == null)
		{
			return Prefs.Get<string[]>(prefKey);
		}
		return GetText(prefKey)?.Split('.', StringSplitOptions.RemoveEmptyEntries);
	}

	private void SelectLangArch()
	{
		ComboBox lang = _lang;
		int num = IndexOfTag(_lang, GetText("office.lang"));
		lang.SelectedIndex = ((num >= 0) ? num : ((!(CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "vi")) ? 2 : 0));
		_arch.SelectedIndex = Math.Max(0, IndexOfTag(_arch, Enum.TryParse<OfficeArch>(GetText("office.arch"), out var result) ? result : OfficeArch.Auto));
	}

	private void SnapshotPlan()
	{
		if (_plan != null)
		{
			OfficeProduct product = Product;
			_plan["product"] = product?.Key ?? "";
			if (product != null)
			{
				_plan["apps"] = string.Join(".", SelectedApps());
				_plan["lang"] = ((string)((ComboBoxItem)_lang.SelectedItem)?.Tag) ?? "MatchOS";
				_plan["arch"] = Arch.ToString();
				_plan["channel"] = (_deployChannel.IsEnabled ? (((string)((ComboBoxItem)_deployChannel.SelectedItem)?.Tag) ?? "") : "");
				_plan["addons"] = string.Join(".", SelectedAddOns());
				_plan["keepCache"] = ((_keepCache.IsChecked == true) ? "1" : "0");
				_plan["desktopLnk"] = ((_desktopLnk.IsChecked == true) ? "1" : "0");
			}
			PlanChanged?.Invoke();
		}
	}

	private bool? PlanKeepCache()
	{
		if (_plan == null || !_plan.TryGetValue("keepCache", out var value))
		{
			return null;
		}
		return NewPcOffice.ParseFlag(value);
	}

	private bool? PlanDesktopLnk()
	{
		if (_plan == null || !_plan.TryGetValue("desktopLnk", out var value))
		{
			return null;
		}
		return NewPcOffice.ParseFlag(value);
	}

	private void PlanTouched()
	{
		if (_plan != null && !_restoring)
		{
			SnapshotPlan();
		}
	}

	private PickCardItem NoOfficeItem()
	{
		return new PickCardItem
		{
			Id = "none",
			Title = L("Không cài Office", "Don't install Office"),
			Sub = L("Bỏ qua bước Office", "Skip the Office step"),
			Tag = null,
			Icon = OfficeLogo()
		};
	}

	private UIElement PlanHide(UIElement e)
	{
		if (_plan != null)
		{
			e.Visibility = Visibility.Collapsed;
		}
		return e;
	}

	internal void ReloadPlan()
	{
		if (_plan == null)
		{
			return;
		}
		_restoring = true;
		try
		{
			SelectLangArch();
			bool? flag = PlanKeepCache();
			if (flag.HasValue)
			{
				bool valueOrDefault = flag == true;
				_keepCache.IsChecked = valueOrDefault;
			}
			flag = PlanDesktopLnk();
			if (flag.HasValue)
			{
				bool valueOrDefault2 = flag == true;
				_desktopLnk.IsChecked = valueOrDefault2;
			}
		}
		finally
		{
			_restoring = false;
		}
		FillProducts();
		SnapshotPlan();
	}

	internal FrameworkElement DetachPlanContent()
	{
		Content = null;
		(_pickPage.Parent as Panel)?.Children.Remove(_pickPage);
		_prodChips.Visibility = Visibility.Collapsed;
		Border border = new Border
		{
			Child = _pickPage,
			Margin = new Thickness(20.0, 0.0, 20.0, 0.0)
		};
		foreach (ResourceDictionary item in Resources.MergedDictionaries.ToList())
		{
			Resources.MergedDictionaries.Remove(item);
			border.Resources.MergedDictionaries.Add(item);
		}
		TextElement.SetForeground(border, _fg);
		border.Loaded += async (object _, RoutedEventArgs __) =>
		{
			if (!_readsStarted)
			{
				_readsStarted = true;
				await DetectAsync();
			}
		};
		SnapshotPlan();
		return border;
	}

	private UIElement BuildToolsTab()
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		List<PickCardItem> items = new List<PickCardItem>();
		_btnLicense = Btn(L("Xem giấy phép", "Check License"), _card, _line, async (object _, RoutedEventArgs __) =>
		{
			await CheckLicenseAsync();
		});
		stackPanel.Children.Add(BuildStatusCard());
		_toolGroups.Add(("repair", "Sửa lỗi", "Repair", "Word, Excel… lỗi, không mở được hoặc chạy chập chờn. Thử theo thứ tự từ trái sang phải.", "Word, Excel… crash, won't open or misbehave. Try them from left to right."));
		AddTool("repair", "quick", G("\ue90f", "#22C55E", "#15803D"), "Sửa nhanh", "Quick Repair", "Vài phút, không cần mạng", "A few minutes, offline", (Action)(() =>
		{
			Repair(full: false);
		}));
		AddTool("repair", "full", G("\ue753", "#3B82F6", "#1D4ED8"), "Sửa trực tuyến", "Online Repair", "Cài lại Office, cần mạng", "Reinstalls Office, online", (Action)(() =>
		{
			Repair(full: true);
		}));
		(OfficeApp, string)[] array = new (OfficeApp, string)[4]
		{
			(OfficeApp.Word, "WINWORD.EXE"),
			(OfficeApp.Excel, "EXCEL.EXE"),
			(OfficeApp.PowerPoint, "POWERPNT.EXE"),
			(OfficeApp.Outlook, "OUTLOOK.EXE")
		};
		for (int num = 0; num < array.Length; num++)
		{
			var (a, exe) = array[num];
			AddTool("repair", "safe-" + exe, AppIcon(a), AppName(a) + " an toàn", AppName(a) + " Safe Mode", "Mở không nạp add-in", "Opens without add-ins", (Action)(() =>
			{
				OpenSafeMode(exe);
			}));
		}
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Desc("Add-in (phần bổ trợ) hỏng hay làm Word, Excel, Outlook treo, chậm. Tắt bớt rồi mở lại ứng dụng để thử; bật lại bất cứ lúc nào.", "A broken add-in often makes Word, Excel or Outlook hang or slow down. Turn some off, then reopen the app to test; turn them back on any time."));
		_addinList.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stackPanel2.Children.Add(_addinList);
		AddTool("repair", "addins", G("\uea86", "#A855F7", "#7E22CE"), "Xem / tắt add-in", "View / Turn Off Add-ins", "Add-in làm Office treo, chậm", "Add-ins that hang Office", Panel("\uea86", "#A855F7", "#7E22CE", "Xem / tắt add-in", "View / Turn Off Add-ins", stackPanel2, null));
		_toolGroups.Add(("update", "Cập nhật", "Updates", "Chỉ cho bản Office cài qua mạng (Microsoft 365, Office 2016 trở lên). Tải từ máy chủ Microsoft.", "Online-installed Office only (Microsoft 365, Office 2016 or later). Downloads from Microsoft's servers."));
		foreach (string channel in OfficeToolsLogic.Channels)
		{
			_channel.Items.Add(Item(ChannelName(channel), channel));
		}
		_channel.SelectedIndex = 0;
		_channel.Padding = new Thickness(8.0, 5.0, 8.0, 5.0);
		_channel.FontSize = 13.0;
		_btnChannel = Btn(L("Đổi kênh", "Change Channel"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			ChangeChannel();
		});
		_rollVer.FontSize = 13.0;
		_rollVer.Padding = new Thickness(6.0, 4.0, 6.0, 4.0);
		_rollVer.Width = 170.0;
		_rollVer.ToolTip = L("Số bản, VD 16.0.17928.20156 (xem trang \"Lịch sử cập nhật Microsoft 365 Apps\" của Microsoft)", "Build number, e.g. 16.0.17928.20156 (see Microsoft's \"Update history for Microsoft 365 Apps\" page)");
		_rollVer.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			PaintTools();
		};
		_btnRoll = Btn(L("Về bản này", "Go to Build"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			Rollback();
		});
		AddTool("update", "update", G("\ue895", "#06B6D4", "#0E7490"), "Cập nhật Office ngay", "Update Office Now", "Bản vá mới nhất của kênh", "Latest build of the channel", (Action)(() =>
		{
			RunC2R("OfficeC2RClient.exe", "/update user displaylevel=True forceappshutdown=True", L("Đã mở trình cập nhật Office.", "Office update started."));
		}));
		AddTool("update", "autoupd", G("\ue777", "#64748B", "#334155"), "Cập nhật tự động", "Automatic Updates", "Bật / tắt tự cập nhật", "Turn updates on or off", (Action)(() =>
		{
			SetAutoUpdates(!_autoOn);
		}));
		AddTool("update", "channel", G("\ue8ab", "#8B5CF6", "#6D28D9"), "Kênh cập nhật", "Update Channel", "Hằng tháng, 6 tháng…", "Monthly, every 6 months…", Panel("\ue8ab", "#8B5CF6", "#6D28D9", "Kênh cập nhật", "Update Channel", Desc("Current: tính năng mới hằng tháng. Monthly Enterprise: ổn định hơn. Semi-Annual: 6 tháng, ổn định nhất.", "Current: new features monthly. Monthly Enterprise: more stable. Semi-Annual: every 6 months, most stable."), Pair(new UIElement[2] { _channel, _btnChannel })));
		AddTool("update", "rollback", G("\ue7a7", "#F59E0B", "#B45309"), "Về bản trước", "Go Back to a Build", "Khi bản mới gây lỗi", "When a new build breaks", Panel("\ue7a7", "#F59E0B", "#B45309", "Về bản trước", "Go Back to a Build", Desc("Bản mới gây lỗi? Nhập số bản cũ (VD 16.0.17928.20156) để quay về. Nên tắt tự cập nhật ngay sau đó, không Office lại lên bản lỗi.", "New build broke something? Enter an older build number (e.g. 16.0.17928.20156) to go back. Turn off automatic updates afterwards, or Office updates again."), Pair(new UIElement[2] { _rollVer, _btnRoll })));
		_toolGroups.Add(("outlook", "Outlook & Teams", "Outlook & Teams", "Công cụ chính thức của Outlook. Đóng Outlook trước khi bấm; thư trên máy chủ không bị ảnh hưởng.", "Outlook's official tools. Close Outlook before clicking; mail on the server is not affected."));
		AddTool("outlook", "ol-profiles", AppIcon(OfficeApp.Outlook), "Chọn hồ sơ Outlook", "Choose Outlook Profile", "Mở Outlook với hồ sơ khác", "Open with another profile", (Action)(() =>
		{
			RunOutlookTool("/profiles");
		}));
		AddTool("outlook", "ol-navpane", G("\ue8a0", "#0EA5E9", "#0369A1"), "Dựng lại ngăn thư mục", "Rebuild Folder Pane", "Ngăn thư mục trống hoặc lỗi", "Folder pane empty or broken", (Action)(() =>
		{
			RunOutlookTool("/resetnavpane");
		}));
		AddTool("outlook", "ol-views", G("\ue8fd", "#0EA5E9", "#0369A1"), "Đặt lại dạng xem", "Reset Folder Views", "Danh sách thư hiện lạ", "Mail list looks wrong", (Action)(() =>
		{
			RunOutlookTool("/cleanviews");
		}));
		AddTool("outlook", "ol-scanpst", G("\ue90f", "#0284C7", "#075985"), "Sửa tệp .pst", "Repair .pst File", "SCANPST của Microsoft", "Microsoft's SCANPST", (Action)(() =>
		{
			RunOutlookTool("scanpst");
		}));
		AddTool("outlook", "ol-ost", G("\ue72c", "#0284C7", "#075985"), "Dựng lại tệp .ost", "Rebuild .ost File", "Thư không đồng bộ, lỗi tệp", "Mail not syncing, file errors", new Action(RebuildOst));
		AddTool("outlook", "ol-mail", G("\ue715", "#0EA5E9", "#0369A1"), "Hồ sơ thư (Mail)", "Mail Profiles", "Thêm, xoá hồ sơ Outlook", "Add or remove profiles", new Action(OpenMailProfiles));
		AddTool("outlook", "teams-cache", AppIcon(OfficeApp.Teams), "Dọn bộ nhớ đệm Teams", "Clear Teams Cache", "Teams chậm, lỗi đăng nhập", "Teams slow, sign-in errors", new Action(ClearTeamsCache));
		_toolGroups.Add(("lang", "Ngôn ngữ", "Languages", "Đổi ngôn ngữ hiển thị sau khi thêm: Tệp > Tùy chọn > Ngôn ngữ.", "Switch the display language after adding: File > Options > Language."));
		foreach (string language in OfficeToolsLogic.Languages)
		{
			_langPick.Items.Add(Item(LangName(language), language));
		}
		_langPick.SelectedIndex = Math.Max(0, IndexOfTag(_langPick, Prefs.Get<string>("office.tools.lang_pick")));
		_langPick.Padding = new Thickness(8.0, 5.0, 8.0, 5.0);
		_langPick.FontSize = 13.0;
		_langPick.Width = 190.0;
		_langPick.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Prefs.Set("office.tools.lang_pick", (_langPick.SelectedItem as ComboBoxItem)?.Tag as string);
			PaintTools();
		};
		_btnLangAdd = Btn(L("Thêm", "Add"), _card, _line, async (object _, RoutedEventArgs __) =>
		{
			await ChangeLanguageAsync(add: true);
		});
		_btnLangRemove = Btn(L("Gỡ", "Remove"), _card, _line, async (object _, RoutedEventArgs __) =>
		{
			await ChangeLanguageAsync(add: false);
		});
		Styled(_langNote, _sub).Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(Desc("Thêm gói ngôn ngữ (giao diện, soát chính tả) hoặc gỡ ngôn ngữ không dùng. Dùng Office Deployment Tool của Microsoft, giữ nguyên phiên bản đang cài; cần mạng.", "Add a language pack (interface, proofing) or remove one you don't use. Uses Microsoft's Office Deployment Tool and keeps the installed version; needs internet."));
		stackPanel3.Children.Add(_langNote);
		AddTool("lang", "lang", G("\ue775", "#14B8A6", "#0F766E"), "Thêm / gỡ ngôn ngữ Office", "Add / Remove Office Languages", "Gói giao diện, soát chính tả", "Interface, proofing packs", Panel("\ue775", "#14B8A6", "#0F766E", "Thêm / gỡ ngôn ngữ Office", "Add / Remove Office Languages", stackPanel3, Pair(new UIElement[3] { _langPick, _btnLangAdd, _btnLangRemove })));
		_toolGroups.Add(("reset", "Đặt lại & dọn dẹp", "Reset & Clean Up", "Chạy ngay trên máy, không tải gì. Mọi thứ bị thay đều được giữ bản cũ (đổi tên, sao lưu .reg hoặc vào Thùng rác).", "Runs on this PC, downloads nothing. Everything replaced is kept (renamed, backed up to .reg or moved to the Recycle Bin)."));
		AddTool("reset", "lockfiles", G("\ue72e", "#F97316", "#C2410C"), "Xoá tệp khoá ~$", "Remove ~$ Lock Files", "Báo tệp đang mở dù không ai mở", "\"File in use\" by nobody", new Action(ClearLockFiles));
		AddTool("reset", "cache", G("\ue753", "#0EA5E9", "#0369A1"), "Xóa bộ nhớ đệm tài liệu", "Clear Document Cache", "Lỗi đồng bộ OneDrive trong Office", "OneDrive sync issues in Office", new Action(ClearOfficeCache));
		AddTool("reset", "signout", G("\ue77b", "#8B5CF6", "#6D28D9"), "Đăng nhập lại Office", "Sign In to Office Again", "Lỗi tài khoản, kẹt đăng nhập", "Account errors, stuck sign-in", new Action(SignOutOffice));
		AddTool("reset", "start", G("\ue8a5", "#EC4899", "#BE185D"), "Bỏ màn hình bắt đầu", "Skip the Start Screen", "Mở thẳng tài liệu trống", "Open a blank document", new Action(ToggleStartScreen));
		AddTool("reset", "assoc", G("\ue8e5", "#10B981", "#047857"), "Chọn Office mở tệp", "Open Files with Office", ".docx, .xlsx không mở bằng Office", ".docx, .xlsx not opening in Office", new Action(OpenDefaultApps));
		array = new (OfficeApp, string)[3]
		{
			(OfficeApp.Word, "word"),
			(OfficeApp.Excel, "excel"),
			(OfficeApp.PowerPoint, "ppt")
		};
		for (int num = 0; num < array.Length; num++)
		{
			var (app, key) = array[num];
			AddTool("reset", "reset-" + key, AppIcon(app), "Đặt lại " + AppName(app), "Reset " + AppName(app), "Thiết lập về mặc định, có sao lưu", "Default settings, backed up", (Action)(() =>
			{
				ResetAppSettings(AppName(app), "reset-" + key);
			}));
		}
		AddTool("reset", "normal", G("\ue8a5", "#2563EB", "#1E40AF"), "Đặt lại mẫu Word", "Reset Word Template", "Normal.dotm, mẫu cũ được giữ", "Normal.dotm, old one kept", new Action(ResetNormalTemplate));
		_toolGroups.Add(("docs", "Tài liệu & mẫu", "Documents & Templates", "Dùng chính Word, Excel, PowerPoint trên máy; macro không chạy.", "Uses Word, Excel and PowerPoint on this PC; macros do not run."));
		AddTool("docs", "unsaved", G("\ue81c", "#F59E0B", "#B45309"), "Tìm tài liệu chưa lưu", "Find Unsaved Documents", "Bản tự lưu khi Office bị tắt", "Autosaved when Office closed", new Action(OpenUnsaved));
		AddTool("docs", "conv-new", G("\ue8ab", "#F59E0B", "#B45309"), "Chuyển sang định dạng mới", "Convert to New Format", ".doc → .docx, .xls → .xlsx", ".doc → .docx, .xls → .xlsx", (Action)(() =>
		{
			ConvertDocs(pdf: false);
		}));
		AddTool("docs", "conv-pdf", G("\uea90", "#DC2626", "#991B1B"), "Xuất PDF", "Export PDF", "Word, Excel, PowerPoint → PDF", "Word, Excel, PowerPoint → PDF", (Action)(() =>
		{
			ConvertDocs(pdf: true);
		}));
		AddTool("docs", "format", G("\ue8d2", "#2563EB", "#1E40AF"), "Bộ định dạng Word, Excel, PowerPoint", "Word, Excel, PowerPoint format preset", "A4 · font · giãn dòng · lề", "A4 · font · line spacing · margins", BuildWordFormatGroup());
		_toolGroups.Add(("remove", "Gỡ cài đặt", "Uninstall", "Gỡ Office bằng phương thức chính thức: chọn bản, xem kế hoạch và đồng ý, rồi theo dõi tiến độ.", "Remove Office with official methods: pick the editions, review the plan and accept, then follow the progress."));
		AddTool("remove", "remove", G("\ue74d", "#EF4444", "#B91C1C"), "Gỡ Office", "Uninstall Office", "Gỡ thường hoặc gỡ sạch", "Standard or full removal", (Action)(() =>
		{
			ShowUninstall(on: true);
		}));
		Styled(_toolChipNote, _sub).Margin = new Thickness(2.0, 0.0, 2.0, 8.0);
		_toolChipNote.FontSize = 12.5;
		stackPanel.Children.Add(_toolChips);
		stackPanel.Children.Add(_toolChipNote);
		_toolGrid.Panel.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		_toolGrid.SetItems(items);
		PaintStartScreen();
		PassWheel(_toolGrid);
		stackPanel.Children.Add(_toolGrid);
		Styled(_toolsStatus, _ok).Margin = new Thickness(2.0, 0.0, 2.0, 8.0);
		_toolsStatus.FontSize = 13.5;
		_toolsStatus.FontWeight = FontWeights.SemiBold;
		_toolsStatus.Visibility = Visibility.Collapsed;
		DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(_toolsStatus, (object? _, EventArgs __) =>
		{
			_toolsStatus.Visibility = (string.IsNullOrEmpty(_toolsStatus.Text) ? Visibility.Collapsed : Visibility.Visible);
		});
		stackPanel.Children.Add(_toolsStatus);
		stackPanel.Children.Add(_toolDetail);
		_toolChips.ChipChanged += (string k) =>
		{
			_toolChip = k;
			Prefs.Set("office.tools.chip", k);
			PaintToolChips();
		};
		_toolGrid.CardInvoked += InvokeTool;
		string saved = Prefs.Get<string>("office.tools.chip");
		if (_toolGroups.Any(((string Key, string Vi, string En, string SubVi, string SubEn) g) => g.Key == saved))
		{
			_toolChip = saved;
		}
		PaintToolChips();
		PaintTools(syncChannel: true);
		_toolsScroll = Scroll(stackPanel);
		return new Grid
		{
			Children = 
			{
				(UIElement)_toolsScroll,
				(UIElement)_unPage
			}
		};
		void AddTool(string group, string id, ImageSource icon, string titleVi, string titleEn, string subVi, string subEn, object run)
		{
			PickCardItem pickCardItem = new PickCardItem
			{
				Id = id,
				Title = L(titleVi, titleEn),
				Sub = L(subVi, subEn),
				Icon = icon,
				Tag = (group, run)
			};
			items.Add(pickCardItem);
			_toolItems[id] = pickCardItem;
		}
		UIElement Desc(string vi, string en)
		{
			return Text(L(vi, en), _sub, 13.0, new Thickness(0.0));
		}
		static ImageSource G(string glyph, string c1, string c2)
		{
			return BadgeImage(glyph, c1, c2);
		}
		static StackPanel Pair(params UIElement[] xs)
		{
			WrapPanel wrapPanel = new WrapPanel();
			foreach (UIElement element in xs)
			{
				wrapPanel.Children.Add(element);
			}
			return new StackPanel
			{
				Children = { (UIElement)wrapPanel }
			};
		}
		UIElement Panel(string glyph, string c1, string c2, string titleVi, string titleEn, UIElement desc, UIElement action)
		{
			return Tile(glyph, c1, c2, L(titleVi, titleEn), desc, action);
		}
	}

	private void PaintToolChips()
	{
		_toolChips.SetChips(_toolGroups.Select(((string Key, string Vi, string En, string SubVi, string SubEn) g) => new ChipItem(g.Key, g.Vi, g.En)).ToList(), _toolChip);
		(string, string, string, string, string) tuple = _toolGroups.FirstOrDefault(((string Key, string Vi, string En, string SubVi, string SubEn) g) => g.Key == _toolChip);
		_toolChipNote.Text = ((tuple.Item1 == null) ? "" : L(tuple.Item4, tuple.Item5));
		_toolGrid.SetFilter((PickCardItem it) => (((string, object))it.Tag).Item1 == _toolChip);
		if (_toolOpen != null && (((string, object))_toolItems[_toolOpen].Tag).Item1 != _toolChip)
		{
			ShowToolPanel(null);
		}
	}

	private void InvokeTool(PickCardItem it)
	{
		if (!((((string, object))it.Tag).Item2 is Action action))
		{
			if (it.Id == "addins" && _toolOpen != it.Id)
			{
				FillAddins();
			}
			ShowToolPanel((_toolOpen == it.Id) ? null : it.Id);
			return;
		}
		ShowToolPanel(null);
		_toolCur = it;
		try
		{
			action();
		}
		finally
		{
			_toolCur = null;
		}
	}

	private void RedrawTools()
	{
		if (_toolItems.Count > 0 && _toolGrid.Items.Count > 0)
		{
			_toolGrid.SetItems(_toolGrid.Items.ToList());
		}
	}

	private void CardBadge(PickCardItem it, string text, string tone)
	{
		if (it != null)
		{
			it.Badge = text ?? "";
			it.BadgeTone = tone ?? "";
			RedrawTools();
		}
	}

	private async void RunCardJob(PickCardItem it, Func<PickCardItem, Task> job)
	{
		if (it != null)
		{
			it.Enabled = false;
			CardBadge(it, L("Đang chạy…", "Running…"), "");
		}
		ToolsSay("Đang chạy…", "Running…", _sub);
		try
		{
			await job(it);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "job " + it?.Id, ex);
			CardSay(it, L("Không làm được: " + Err(ex), "Failed: " + Err(ex)), _err);
		}
		finally
		{
			if (it != null)
			{
				it.Enabled = true;
				RedrawTools();
			}
			PaintTools();
		}
	}

	private void ShowToolPanel(string id)
	{
		string text = ((id == null) ? null : (((string, object))_toolItems[id].Tag).Item1);
		if (text != null && text != _toolChip)
		{
			_toolChip = text;
			_toolOpen = null;
			PaintToolChips();
		}
		_toolOpen = id;
		foreach (PickCardItem value in _toolItems.Values)
		{
			value.Selected = value.Id == id;
		}
		_toolGrid.RefreshCards();
		if (id == null)
		{
			_toolDetail.Content = null;
			return;
		}
		UIElement uIElement = (UIElement)(((string, object))_toolItems[id].Tag).Item2;
		Button button = Btn("✕", _card, _line, (object _, RoutedEventArgs __) =>
		{
			ShowToolPanel(null);
		});
		button.ToolTip = L("Đóng", "Close");
		AutomationProperties.SetName(button, L("Đóng", "Close"));
		button.HorizontalAlignment = HorizontalAlignment.Right;
		button.VerticalAlignment = VerticalAlignment.Top;
		button.Margin = new Thickness(0.0, 10.0, 22.0, 0.0);
		button.Padding = new Thickness(9.0, 3.0, 9.0, 3.0);
		if (uIElement is FrameworkElement { Parent: Grid parent })
		{
			parent.Children.Clear();
		}
		Grid g = new Grid();
		g.Children.Add(uIElement);
		g.Children.Add(button);
		_toolDetail.Content = g;
		Dispatcher.BeginInvoke((Action)(() =>
		{
			g.BringIntoView();
		}), DispatcherPriority.Loaded);
	}

	private UIElement BuildWordFormatGroup()
	{
		WordFormatPreset vietnamAdmin = WordFormatPreset.VietnamAdmin;
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		(string, TextBox, string, double)[] array = new (string, TextBox, string, double)[8]
		{
			(L("Font", "Font"), _wfFont, vietnamAdmin.Font, 170.0),
			(L("Cỡ chữ (pt)", "Size (pt)"), _wfSize, n(vietnamAdmin.SizePt), 70.0),
			(L("Giãn dòng", "Line spacing"), _wfLine, n(vietnamAdmin.LineSpacing), 70.0),
			(L("Khổ giấy", "Paper"), null, "A4", 70.0),
			(L("Lề trên (cm)", "Top margin (cm)"), _wfTop, n(vietnamAdmin.TopCm), 70.0),
			(L("Lề dưới (cm)", "Bottom margin (cm)"), _wfBottom, n(vietnamAdmin.BottomCm), 70.0),
			(L("Lề trái (cm)", "Left margin (cm)"), _wfLeft, n(vietnamAdmin.LeftCm), 70.0),
			(L("Lề phải (cm)", "Right margin (cm)"), _wfRight, n(vietnamAdmin.RightCm), 70.0)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, TextBox, string, double) tuple = array[i];
			string item = tuple.Item1;
			TextBox item2 = tuple.Item2;
			string item3 = tuple.Item3;
			double item4 = tuple.Item4;
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 10.0, 6.0)
			};
			stackPanel.Children.Add(Text(item, _sub, 12.0, new Thickness(0.0, 0.0, 0.0, 2.0)));
			if (item2 == null)
			{
				stackPanel.Children.Add(Text(item3, _fg, 13.0, new Thickness(0.0, 4.0, 0.0, 0.0), FontWeights.SemiBold));
			}
			else
			{
				item2.Text = item3;
				item2.MinWidth = item4;
				item2.FontSize = 13.0;
				item2.Padding = new Thickness(6.0, 3.0, 6.0, 3.0);
				item2.TextChanged += (object _, TextChangedEventArgs __) =>
				{
					PaintWordFormat();
				};
				stackPanel.Children.Add(item2);
			}
			wrapPanel.Children.Add(stackPanel);
		}
		_btnWfTemplate = Primary(L("Tạo mẫu riêng", "Create separate template"), (object _, RoutedEventArgs __) =>
		{
			_ = RunWordFormatAsync(toNormal: false);
		});
		_btnWfDefault = Btn(L("Đặt làm mặc định cho tài liệu mới…", "Make default for new documents…"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			_ = RunWordFormatAsync(toNormal: true);
		});
		_btnWfExcel = Btn(L("Tạo mẫu Excel", "Create Excel template"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			_ = RunOfficeTemplateAsync(OfficeConvApp.Excel);
		});
		_btnWfPpt = Btn(L("Tạo mẫu PowerPoint", "Create PowerPoint template"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			_ = RunOfficeTemplateAsync(OfficeConvApp.PowerPoint);
		});
		WrapPanel wrapPanel2 = new WrapPanel();
		wrapPanel2.Children.Add(_btnWfTemplate);
		_btnWfDefault.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel2.Children.Add(_btnWfDefault);
		Button btnWfExcel = _btnWfExcel;
		Thickness margin = (_btnWfPpt.Margin = new Thickness(8.0, 0.0, 0.0, 0.0));
		btnWfExcel.Margin = margin;
		wrapPanel2.Children.Add(_btnWfExcel);
		wrapPanel2.Children.Add(_btnWfPpt);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Text(L("Tạo mẫu Word riêng CA05-A4-VN.dotx trong thư mục mẫu của tài khoản (Tệp > Mới > Cá nhân). Normal.dotm chỉ đổi khi bấm nút mặc định — có sao lưu trước. Mặc định theo thể thức văn bản hành chính: Times New Roman 14, giãn dòng 1,15, lề Trên 2 / Dưới 2 / Trái 3 / Phải 2 cm. Cần đóng Word; macro không chạy.", "Creates a separate Word template CA05-A4-VN.dotx in this account's template folder (File > New > Personal). Normal.dotm only changes with the default button — backed up first. Defaults follow Vietnamese administrative documents: Times New Roman 14, line spacing 1.15, margins Top 2 / Bottom 2 / Left 3 / Right 2 cm. Word must be closed; macros do not run."), _sub, 12.5, new Thickness(0.0, 0.0, 0.0, 10.0)));
		stackPanel2.Children.Add(wrapPanel);
		Styled(_wfPreview, _fg).FontSize = 12.5;
		_wfPreview.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		stackPanel2.Children.Add(_wfPreview);
		Styled(_wfStatus, _sub).FontSize = 12.5;
		_wfStatus.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel2.Children.Add(_wfStatus);
		PaintWordFormat();
		stackPanel2.Children.Insert(1, Text(L("Excel: mẫu riêng CA05-A4-VN.xltx (A4, font, cỡ, lề). PowerPoint: mẫu riêng CA05-A4-VN.potx (trang chiếu A4, font). Lưu ở thư mục Cá nhân của Tệp > Mới; không đổi mặc định của Excel / PowerPoint. Giãn dòng chỉ áp cho Word.", "Excel: separate template CA05-A4-VN.xltx (A4, font, size, margins). PowerPoint: separate template CA05-A4-VN.potx (A4 slides, font). Saved in the Personal folder of File > New; Excel / PowerPoint defaults stay unchanged. Line spacing applies to Word only."), _sub, 12.5, new Thickness(0.0, 0.0, 0.0, 10.0)));
		return Tile("\ue8a5", "#2563EB", "#1E40AF", L("A4 · font · giãn dòng · lề", "A4 · font · line spacing · margins"), stackPanel2, wrapPanel2);
		static string n(double v)
		{
			return v.ToString("0.##", LanguageManager.IsEnglish ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("vi-VN"));
		}
	}

	private WordFormatPreset ReadWordFormat(out string error)
	{
		error = null;
		double[] array = new double[6];
		TextBox[] array2 = new TextBox[6] { _wfSize, _wfLine, _wfTop, _wfBottom, _wfLeft, _wfRight };
		for (int i = 0; i < array2.Length; i++)
		{
			if (!WordFormatPreset.TryNumber(array2[i].Text, out array[i]))
			{
				error = L("Số không hợp lệ: \"" + array2[i].Text + "\"", "Invalid number: \"" + array2[i].Text + "\"");
				return null;
			}
		}
		WordFormatPreset wordFormatPreset = new WordFormatPreset((_wfFont.Text ?? "").Trim(), array[0], array[1], array[2], array[3], array[4], array[5]);
		List<string> list = wordFormatPreset.Validate();
		if (list.Count > 0)
		{
			error = string.Join(" · ", list);
			return null;
		}
		return wordFormatPreset;
	}

	private void PaintWordFormat()
	{
		WordFormatPreset wordFormatPreset = ReadWordFormat(out var error);
		_wfPreview.Foreground = ((wordFormatPreset == null) ? _warn : _fg);
		_wfPreview.Text = ((wordFormatPreset == null) ? error : L("Xem trước: " + wordFormatPreset.Summary(), "Preview: " + wordFormatPreset.Summary()));
		if (_btnWfTemplate != null)
		{
			Button[] array = new Button[4] { _btnWfTemplate, _btnWfDefault, _btnWfExcel, _btnWfPpt };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].IsEnabled = wordFormatPreset != null && !_wfBusy;
			}
		}
	}

	private void WordSay(string text, Brush fg)
	{
		_wfStatus.Foreground = fg;
		_wfStatus.Text = text;
	}

	private async Task RunWordFormatAsync(bool toNormal)
	{
		WordFormatPreset p = ReadWordFormat(out var error);
		if (p == null)
		{
			WordSay(error, _warn);
		}
		else
		{
			if (_wfBusy)
			{
				return;
			}
			if (RunningOfficeApps().Contains("WINWORD"))
			{
				WordSay(L("Word đang mở — hãy lưu và đóng Word rồi bấm lại (mẫu không được ghi khi Word đang dùng).", "Word is open — save and close Word, then try again (templates are not written while Word uses them)."), _warn);
			}
			else if (!OfficeConvertService.IsAvailable(OfficeConvApp.Word))
			{
				WordSay(L("Máy chưa có Microsoft Word.", "Microsoft Word is not installed on this PC."), _warn);
			}
			else
			{
				if (toNormal && !AskYes("Đặt bộ định dạng này làm mặc định cho MỌI tài liệu Word mới?\n\n" + p.Summary() + "\n\nNormal.dotm hiện tại được sao chép sang bản sao lưu cùng thư mục trước khi ghi. Muốn trả lại: đóng Word, xóa Normal.dotm rồi đổi tên bản sao lưu về Normal.dotm (hoặc dùng \"Đặt lại mẫu Word\").", "Make this format the default for ALL new Word documents?\n\n" + p.Summary() + "\n\nThe current Normal.dotm is copied to a backup in the same folder before writing. To go back: close Word, delete Normal.dotm and rename the backup to Normal.dotm (or use \"Reset Word template\").", "Đặt mặc định cho Word", "Make Word default", MessageBoxImage.Exclamation))
				{
					return;
				}
				_wfBusy = true;
				PaintWordFormat();
				WordSay(L("Đang làm việc với Word (ẩn)…", "Working with Word (hidden)…"), _sub);
				try
				{
					WordFormatCom.Result result = await WordFormatCom.RunAsync(p, toNormal);
					if (result.Error != null)
					{
						WordSay(result.Error, _err);
					}
					else if (result.Mismatch.Count > 0)
					{
						WordSay(L($"Đã ghi {result.Path} nhưng mở lại tài liệu mới thấy chưa khớp: {string.Join(", ", result.Mismatch)}.{BackupText(result.Backup)}", $"Wrote {result.Path} but a new document reopened does not match: {string.Join(", ", result.Mismatch)}.{BackupText(result.Backup)}"), _warn);
					}
					else if (toNormal)
					{
						WordSay(L("✓ Đã đặt mặc định, kiểm tra bằng tài liệu mới sau khi mở lại Word: " + p.Summary() + "." + BackupText(result.Backup), "✓ Default set, checked with a new document after reopening Word: " + p.Summary() + "." + BackupText(result.Backup)), _ok);
					}
					else
					{
						WordSay(L("✓ Đã tạo mẫu " + result.Path + " (kiểm tra bằng tài liệu mới sau khi mở lại Word). Dùng: Word > Tệp > Mới > Cá nhân." + BackupText(result.Backup), "✓ Created template " + result.Path + " (checked with a new document after reopening Word). Use it: Word > File > New > Personal." + BackupText(result.Backup)), _ok);
					}
				}
				catch (Exception ex)
				{
					Diag.Log("OfficeTools", "Warn", "word format", ex);
					WordSay(L("Không làm được: " + Err(ex), "Failed: " + Err(ex)), _err);
				}
				finally
				{
					_wfBusy = false;
					PaintWordFormat();
				}
			}
		}
	}

	private static string BackupText(string backup)
	{
		if (backup != null)
		{
			return L(" Bản sao lưu: " + backup, " Backup: " + backup);
		}
		return "";
	}

	private async Task RunOfficeTemplateAsync(OfficeConvApp app)
	{
		WordFormatPreset p = ReadWordFormat(out var error);
		if (p == null)
		{
			WordSay(error, _warn);
		}
		else
		{
			if (_wfBusy)
			{
				return;
			}
			bool xl = app == OfficeConvApp.Excel;
			string name = (xl ? "Excel" : "PowerPoint");
			if (RunningOfficeApps().Contains(xl ? "EXCEL" : "POWERPNT"))
			{
				WordSay(L(name + " đang mở — hãy lưu và đóng " + name + " rồi bấm lại.", name + " is open — save and close " + name + ", then try again."), _warn);
				return;
			}
			if (OfficeConvertService.IsAvailable(app))
			{
				_wfBusy = true;
				PaintWordFormat();
				WordSay(L("Đang làm việc với " + name + " (ẩn)…", "Working with " + name + " (hidden)…"), _sub);
				try
				{
					OfficeTemplateCom.Result result = await OfficeTemplateCom.RunAsync(app, p);
					string value = (xl ? OfficeTemplatePreset.ExcelSummary(p) : OfficeTemplatePreset.PowerPointSummary(p));
					if (result.Error != null)
					{
						WordSay(result.Error, _err);
					}
					else if (result.Mismatch.Count > 0)
					{
						WordSay(L($"Đã ghi {result.Path} nhưng mở lại thấy chưa khớp: {string.Join(", ", result.Mismatch)}.{BackupText(result.Backup)}", $"Wrote {result.Path} but reopening shows a mismatch: {string.Join(", ", result.Mismatch)}.{BackupText(result.Backup)}"), _warn);
					}
					else
					{
						WordSay(L($"✓ Đã tạo mẫu {result.Path} — {value} (đã mở lại kiểm tra). Dùng: {name} > Tệp > Mới > Cá nhân.{BackupText(result.Backup)}", $"✓ Created template {result.Path} — {value} (reopened and checked). Use it: {name} > File > New > Personal.{BackupText(result.Backup)}"), _ok);
					}
					return;
				}
				catch (Exception ex)
				{
					Diag.Log("OfficeTools", "Warn", "office template " + name, ex);
					WordSay(L("Không làm được: " + Err(ex), "Failed: " + Err(ex)), _err);
					return;
				}
				finally
				{
					_wfBusy = false;
					PaintWordFormat();
				}
			}
			WordSay(L("Máy chưa có Microsoft " + name + ".", "Microsoft " + name + " is not installed on this PC."), _warn);
		}
	}

	private static string[] RunningOfficeApps()
	{
		return OfficeProcs.Where((string n) =>
		{
			Process[] processesByName = Process.GetProcessesByName(n);
			try
			{
				return processesByName.Length != 0;
			}
			finally
			{
				Process[] array = processesByName;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Dispose();
				}
			}
		}).ToArray();
	}

	private void ToolsSay(string vi, string en, Brush fg)
	{
		CardSay(_toolCur, L(vi, en), fg);
	}

	private void CardSay(PickCardItem it, string text, Brush fg)
	{
		_toolsStatus.Foreground = fg;
		_toolsStatus.Text = text;
		if (it != null && fg != _sub)
		{
			if (fg == _ok)
			{
				CardBadge(it, L("✓ Xong", "✓ Done"), "ok");
			}
			else if (fg == _warn)
			{
				CardBadge(it, L("Cần chú ý", "Needs attention"), "warn");
			}
			else
			{
				CardBadge(it, L("Lỗi", "Failed"), "err");
			}
		}
	}

	private bool AskTool(string id, string vi, string en, string titleVi, string titleEn)
	{
		if (OfficeToolsLogic.NeedsConfirm(id, RunningOfficeApps().Length != 0))
		{
			return AskYes(vi, en, titleVi, titleEn, MessageBoxImage.Exclamation);
		}
		return true;
	}

	private bool AskYes(string vi, string en, string titleVi, string titleEn, MessageBoxImage icon = MessageBoxImage.Question)
	{
		return AppDialog.Show(Window.GetWindow(_tabs) ?? this, L(vi, en), L(titleVi, titleEn), MessageBoxButton.YesNo, icon) == MessageBoxResult.Yes;
	}

	private void OpenSafeMode(string exe)
	{
		string text = OfficeDeployService.Office16Dir();
		string text2 = ((text == null) ? null : System.IO.Path.Combine(text, exe));
		if (text2 == null || !File.Exists(text2))
		{
			ToolsSay("Không thấy " + exe + " trên máy.", exe + " was not found on this PC.", _warn);
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(text2, "/safe")
			{
				UseShellExecute = true
			})?.Dispose();
			ToolsSay("Đã mở ở chế độ an toàn. Nếu hết lỗi: lỗi do add-in — tắt bớt add-in trong Tệp > Tùy chọn > Phần bổ trợ.", "Opened in Safe Mode. If the problem is gone, an add-in causes it — turn add-ins off in File > Options > Add-ins.", _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "safe " + exe, ex);
			ToolsSay("Không mở được: " + Err(ex), "Could not open: " + Err(ex), _err);
		}
	}

	private void ResetNormalTemplate()
	{
		string text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Templates", "Normal.dotm");
		if (!File.Exists(text))
		{
			ToolsSay("Không có Normal.dotm — Word đang dùng mẫu mặc định.", "No Normal.dotm — Word already uses the default template.", _ok);
		}
		else if (RunningOfficeApps().Contains("WINWORD"))
		{
			ToolsSay("Đóng Word trước rồi bấm lại.", "Close Word first, then try again.", _warn);
		}
		else if (AskTool("normal", "Đặt lại mẫu Word? Kiểu chữ, macro và thiết lập lưu trong Normal.dotm sẽ về mặc định (mẫu cũ được đổi tên, giữ lại cùng thư mục).", "Reset the Word template? Styles, macros and settings stored in Normal.dotm go back to default (the old template is renamed and kept in the same folder).", "Đặt lại mẫu Word", "Reset Word template"))
		{
			try
			{
				string path = WordFormatPreset.MoveOldToBackup(text, DateTime.Now);
				ToolsSay("Đã đặt lại. Mẫu cũ: " + System.IO.Path.GetFileName(path), "Reset done. Old template: " + System.IO.Path.GetFileName(path), _ok);
			}
			catch (Exception ex)
			{
				Diag.Log("OfficeTools", "Warn", "normal.dotm", ex);
				ToolsSay("Không đổi tên được: " + Err(ex), "Could not rename: " + Err(ex), _err);
			}
		}
	}

	private void ClearOfficeCache()
	{
		InlineArray5<string> buffer = default;
		buffer[0] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		buffer[1] = "Microsoft";
		buffer[2] = "Office";
		buffer[3] = "16.0";
		buffer[4] = "OfficeFileCache";
		string text = System.IO.Path.Combine(buffer);
		if (!Directory.Exists(text))
		{
			ToolsSay("Bộ nhớ đệm đang trống.", "The cache is already empty.", _ok);
			return;
		}
		string[] array = RunningOfficeApps();
		if (array.Length != 0)
		{
			ToolsSay("Đóng ứng dụng Office trước (" + string.Join(", ", array) + ") rồi bấm lại.", "Close Office apps first (" + string.Join(", ", array) + "), then try again.", _warn);
		}
		else if (AskTool("cache", "Xóa bộ nhớ đệm tài liệu Office? Tài liệu OneDrive / SharePoint đang chờ tải lên trong Office có thể mất bản chưa đồng bộ (bộ nhớ đệm vào Thùng rác, khôi phục được).", "Clear the Office document cache? OneDrive / SharePoint documents still waiting to upload from Office may lose unsynced changes (the cache goes to the Recycle Bin and can be restored).", "Xóa bộ nhớ đệm", "Clear cache"))
		{
			try
			{
				FileSystem.DeleteDirectory(text, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
				ToolsSay("Đã xóa bộ nhớ đệm. Office tự tạo lại khi mở.", "Cache cleared. Office recreates it when opened.", _ok);
			}
			catch (Exception ex)
			{
				Diag.Log("OfficeTools", "Warn", "cache", ex);
				ToolsSay("Không xóa được: " + Err(ex), "Could not clear: " + Err(ex), _err);
			}
		}
	}

	private static int? ReadDword(RegistryKey hive, string path)
	{
		try
		{
			using RegistryKey registryKey = hive.OpenSubKey(path);
			return (registryKey?.GetValue("DisableBootToOfficeStart") is int value) ? new int?(value) : ((int?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeTools.startscreen.read", ex);
			return null;
		}
	}

	private static OfficeStartScreenLogic.AppValue[] ReadStartScreen()
	{
		return OfficeStartScreenLogic.Apps.Select((string a) => new OfficeStartScreenLogic.AppValue(a, ReadDword(Registry.CurrentUser, OfficeStartScreenLogic.UserKey(a)), ReadDword(Registry.CurrentUser, OfficeStartScreenLogic.PolicyKey(a)) ?? ReadDword(Registry.LocalMachine, OfficeStartScreenLogic.PolicyKey(a)))).ToArray();
	}

	private void PaintStartScreen()
	{
		if (_toolItems.TryGetValue("start", out var value))
		{
			OfficeStartScreenLogic.AppValue[] array = ReadStartScreen();
			PickCardItem pickCardItem = value;
			pickCardItem.Sub = OfficeStartScreenLogic.Combine(array) switch
			{
				OfficeStartScreenLogic.Overall.Skipped => L("Đang bỏ · bấm để hiện lại", "Skipped · click to show again"), 
				OfficeStartScreenLogic.Overall.Shown => L("Đang hiện · bấm để bỏ", "Shown · click to skip"), 
				_ => L("Một phần · bấm để bỏ hết", "Partly · click to skip all"), 
			};
			value.Enabled = array.Any((OfficeStartScreenLogic.AppValue x) => !x.Managed);
			RedrawTools();
		}
	}

	private void ToggleStartScreen()
	{
		SetStartScreen(OfficeStartScreenLogic.Combine(ReadStartScreen()) != OfficeStartScreenLogic.Overall.Skipped);
	}

	private static string StartLine(OfficeStartScreenLogic.AppValue x)
	{
		if (!x.Managed)
		{
			if (!x.Skipped)
			{
				return L(x.App + ": hiện màn hình bắt đầu", x.App + ": shows the Start screen");
			}
			return L(x.App + ": mở thẳng tài liệu trống", x.App + ": opens a blank document");
		}
		if (!x.Skipped)
		{
			return L(x.App + ": hiện màn hình bắt đầu (do tổ chức quản lý)", x.App + ": Start screen shown (managed by your organization)");
		}
		return L(x.App + ": bỏ màn hình bắt đầu (do tổ chức quản lý)", x.App + ": Start screen skipped (managed by your organization)");
	}

	private void SetStartScreen(bool skip)
	{
		OfficeStartScreenLogic.AppValue[] values = ReadStartScreen();
		List<string> list = new List<string>();
		foreach (string item in OfficeStartScreenLogic.ToWrite(values, skip))
		{
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey(OfficeStartScreenLogic.UserKey(item));
				registryKey.SetValue("DisableBootToOfficeStart", skip ? 1 : 0, RegistryValueKind.DWord);
			}
			catch (Exception ex)
			{
				Diag.Log("OfficeTools", "Warn", "startscreen " + item, ex);
				list.Add(item);
			}
		}
		OfficeStartScreenLogic.AppValue[] source = ReadStartScreen();
		PaintStartScreen();
		bool flag = source.All((OfficeStartScreenLogic.AppValue x) => x.Skipped == skip);
		string text = string.Join(" · ", source.Select(StartLine));
		if (flag)
		{
			ToolsSay(skip ? ("Đã bỏ màn hình bắt đầu (áp dụng từ lần mở sau). " + text) : ("Đã bật lại màn hình bắt đầu. " + text), skip ? ("Start screen skipped (from the next launch). " + text) : ("Start screen turned back on. " + text), _ok);
		}
		else
		{
			ToolsSay("Chỉ đổi được một phần: " + text + ((list.Count > 0) ? (" (lỗi ghi: " + string.Join(", ", list) + ")") : ""), "Only partly changed: " + text + ((list.Count > 0) ? (" (write failed: " + string.Join(", ", list) + ")") : ""), _warn);
		}
	}

	private static string ChannelName(string c)
	{
		return c switch
		{
			"Current" => L("Current (hằng tháng)", "Current (monthly)"), 
			"MonthlyEnterprise" => "Monthly Enterprise", 
			"SemiAnnual" => L("Semi-Annual (6 tháng)", "Semi-Annual (6 months)"), 
			"CurrentPreview" => L("Current Preview (dùng thử)", "Current Preview (preview)"), 
			_ => L("Semi-Annual Preview (dùng thử)", "Semi-Annual Preview (preview)"), 
		};
	}

	private void PaintTools(bool syncChannel = false)
	{
		if (_btnChannel != null && _toolItems.Count != 0)
		{
			bool flag = C2RInstalled && File.Exists(System.IO.Path.Combine(OfficeToolsLogic.ClickToRunDir(), "OfficeC2RClient.exe"));
			_btnChannel.IsEnabled = flag && !ToolsBusy;
			string[] array = new string[3] { "quick", "full", "update" };
			foreach (string key in array)
			{
				_toolItems[key].Enabled = flag && !ToolsBusy;
			}
			_toolItems["remove"].Enabled = _uninstaller != null && !ToolsBusy;
			_toolGrid.RefreshCards();
			_channel.IsEnabled = flag;
			if ((syncChannel & flag) && OfficeToolsLogic.Channels.Contains(_installed.Channel))
			{
				_channel.SelectedIndex = OfficeToolsLogic.Channels.ToList().IndexOf(_installed.Channel);
			}
			PaintToolsMore(flag);
			TextBlock toolsNote = _toolsNote;
			string text;
			if (_installed == null)
			{
				text = L("Đang đọc Office trên máy…", "Reading Office on this PC…");
			}
			else
			{
				text = (flag ? L("Bản Office cài qua mạng (Microsoft 365, Office 2016 trở lên). Các công cụ dưới đây là của Microsoft, chạy với quyền quản trị.", "Online-installed Office (Microsoft 365, Office 2016 or later). These are Microsoft's own tools and run as administrator.") : L("Cần bản Office cài qua mạng (Microsoft 365, Office 2016 trở lên) trên máy. Bản MSI cũ thì sửa trong Cài đặt > Ứng dụng.", "Requires online-installed Office (Microsoft 365, Office 2016 or later). For old MSI Office, repair it in Settings > Apps."));
			}
			toolsNote.Text = text;
		}
	}

	private async void ConvertDocs(bool pdf)
	{
		if (_convCts != null)
		{
			_convCts.Cancel();
			ToolsSay("Đang dừng sau tệp hiện tại…", "Stopping after the current file…", _sub);
			return;
		}
		PickCardItem card = _toolCur;
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Multiselect = true,
			Title = L("Chọn tài liệu cần chuyển", "Choose documents to convert"),
			Filter = L("Tài liệu Office", "Office documents") + "|" + string.Join(";", OfficeConvertLogic.InputExts.Select((string e) => "*" + e))
		};
		if (openFileDialog.ShowDialog(Window.GetWindow(_tabs) ?? this) != true || openFileDialog.FileNames.Length == 0)
		{
			return;
		}
		List<string> files = openFileDialog.FileNames.Where((string f) => OfficeConvertLogic.Plan(f, pdf) != null).ToList();
		int skipped = openFileDialog.FileNames.Length - files.Count;
		if (files.Count == 0)
		{
			CardSay(card, L("Các tệp đã chọn đã là định dạng mới. Dùng thẻ \"Xuất PDF\" nếu muốn xuất PDF.", "The selected files are already in the new format. Use the \"Export PDF\" card to export PDF."), _warn);
			return;
		}
		List<OfficeConvApp> missing = (from a in files.Select(OfficeConvertLogic.AppFor).Distinct()
			where !OfficeConvertService.IsAvailable(a)
			select a).ToList();
		if (missing.Count > 0)
		{
			string text = string.Join(", ", missing);
			files = files.Where((string f) => !missing.Contains(OfficeConvertLogic.AppFor(f))).ToList();
			if (files.Count == 0)
			{
				CardSay(card, L("Máy chưa có " + text + " nên chưa chuyển được các tệp đó. Cài Office trước ở trang Cài đặt.", text + " is not installed, so those files cannot be converted. Install Office first on the Install page."), _warn);
				return;
			}
		}
		_convCts = new CancellationTokenSource();
		CardBadge(card, L("Đang chuyển · bấm để dừng", "Converting · click to stop"), "");
		Dispatcher ui = Dispatcher;
		try
		{
			List<OfficeConvResult> source = await OfficeConvertService.ConvertAsync(files, pdf, (int done, int total, string cur) =>
			{
				ui.BeginInvoke((Action)(() =>
				{
					_toolsStatus.Foreground = _sub;
					_toolsStatus.Text = ((cur.Length == 0) ? L("Đang đóng ứng dụng Office…", "Closing Office apps…") : L($"Đang chuyển {done + 1}/{total} · {System.IO.Path.GetFileName(cur)}", $"Converting {done + 1}/{total} · {System.IO.Path.GetFileName(cur)}"));
				}));
			}, _convCts.Token);
			int num = Enumerable.Count(source, (OfficeConvResult x) => x.Error == "app-open");
			int num2 = Enumerable.Count(source, (OfficeConvResult x) => x.Error == "macro-policy");
			int value = Enumerable.Count(source, (OfficeConvResult x) => x.Error.Length == 0);
			int num3 = Enumerable.Count(source, (OfficeConvResult x) => x.Error.Length > 0 && x.Error != "cancelled" && x.Error != "skip") - num - num2;
			int num4 = Enumerable.Count(source, (OfficeConvResult x) => x.Error == "cancelled");
			string text2 = source.FirstOrDefault((OfficeConvResult x) => x.Error.Length == 0)?.Output ?? "";
			string text3 = L($"Đã chuyển {value}/{files.Count} tệp", $"Converted {value}/{files.Count} files") + ((num3 > 0) ? L($" · {num3} tệp lỗi (tệp hỏng, có mật khẩu hoặc đang mở)", $" · {num3} failed (damaged, password-protected or open)") : "") + ((num4 > 0) ? L($" · dừng trước {num4} tệp", $" · stopped before {num4} files") : "") + ((num > 0) ? L($" · {num} tệp chưa chuyển vì PowerPoint đang mở (đóng PowerPoint rồi thử lại)", $" · {num} files skipped because PowerPoint is open (close PowerPoint and try again)") : "") + ((num2 > 0) ? L($" · {num2} tệp chưa chuyển vì không tắt được macro của Office (an toàn)", $" · {num2} files skipped because Office macros could not be disabled (for safety)") : "") + ((skipped > 0) ? L($" · bỏ qua {skipped} tệp đã là định dạng mới", $" · skipped {skipped} files already in the new format") : "") + ((missing.Count > 0) ? L(" · máy chưa có " + string.Join(", ", missing), " · " + string.Join(", ", missing) + " not installed") : "") + ((text2.Length > 0) ? L("\nLưu tại: " + System.IO.Path.GetDirectoryName(text2), "\nSaved in: " + System.IO.Path.GetDirectoryName(text2)) : "");
			CardSay(card, text3, (num3 > 0 || num4 > 0 || num > 0 || num2 > 0 || missing.Count > 0) ? _warn : _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeConvert", "Error", "batch", ex);
			CardSay(card, L("Không chuyển được: " + Err(ex), "Conversion failed: " + Err(ex)), _err);
		}
		finally
		{
			_convCts.Dispose();
			_convCts = null;
		}
	}

	private void Repair(bool full)
	{
		if (!SayIfBusy())
		{
			string message = (full ? L("Sửa trực tuyến sẽ đóng mọi ứng dụng Office, tải lại và cài lại Office (cần mạng, có thể mất 15–60 phút). Tài liệu đã lưu không bị ảnh hưởng. Tiếp tục?", "Online repair closes all Office apps, then downloads and reinstalls Office (internet, may take 15–60 minutes). Saved documents are not affected. Continue?") : L("Sửa nhanh sẽ đóng mọi ứng dụng Office đang mở (lưu tài liệu trước). Tiếp tục?", "Quick repair closes all open Office apps (save your documents first). Continue?"));
			if (!OfficeToolsLogic.NeedsConfirm(full ? "full" : "quick", RunningOfficeApps().Length != 0) || AppDialog.Show(Window.GetWindow(_tabs) ?? this, message, full ? L("Sửa trực tuyến", "Online repair") : L("Sửa nhanh", "Quick repair"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				string culture = _installed.Languages.FirstOrDefault() ?? "en-us";
				RunC2R("OfficeClickToRun.exe", OfficeToolsLogic.RepairArgs(_installed.Platform, culture, full), L("Đã mở trình sửa Office. Làm theo cửa sổ của Microsoft.", "Office repair started. Follow Microsoft's window."));
			}
		}
	}

	private async void ChangeChannel()
	{
		if (!(_channel.SelectedItem is ComboBoxItem { Tag: var tag }))
		{
			return;
		}
		string channel = tag as string;
		if (channel == null || SayIfBusy())
		{
			return;
		}
		if (!OfficeToolsLogic.CanChangeChannel(_installed))
		{
			_toolsStatus.Foreground = _warn;
			_toolsStatus.Text = OfficeToolsLogic.ChannelBlockedText();
			return;
		}
		if (!OfficeDeployService.TryBeginC2ROperation(out var c2rScope))
		{
			SayIfBusy();
			return;
		}
		_chanBusy = true;
		PaintTools();
		try
		{
			OfficeToolsLogic.ChannelResult r = await Task.Run(() => OfficeToolsLogic.ChangeChannel(channel, OfficeToolsLogic.RunC2RClient));
			TextBlock toolsStatus = _toolsStatus;
			Brush foreground;
			if (r.Step != OfficeToolsLogic.ChannelStep.Done)
			{
				foreground = ((r.Step == OfficeToolsLogic.ChannelStep.UpdateNotStarted) ? _warn : _err);
			}
			else
			{
				foreground = _ok;
			}
			toolsStatus.Foreground = foreground;
			_toolsStatus.Text = OfficeToolsLogic.ChannelText(r, channel);
		}
		catch (Exception ex)
		{
			SayC2RError(ex, "OfficeC2RClient.exe channel " + channel);
		}
		finally
		{
			c2rScope.Dispose();
			_chanBusy = false;
			PaintTools();
		}
	}

	private bool RunC2R(string exe, string args, string done)
	{
		if (SayIfBusy())
		{
			return false;
		}
		if (!OfficeDeployService.TryBeginC2ROperation(out var scope))
		{
			SayIfBusy();
			return false;
		}
		string text = System.IO.Path.Combine(OfficeToolsLogic.ClickToRunDir(), exe);
		Process process = null;
		try
		{
			if (!File.Exists(text))
			{
				throw new FileNotFoundException(text);
			}
			process = Process.Start(new ProcessStartInfo(text, args)
			{
				UseShellExecute = true,
				Verb = "runas"
			});
			if (done != null)
			{
				CardSay(_toolCur, done, _ok);
			}
			if (process == null)
			{
				scope.Dispose();
				return true;
			}
			_c2rBusy = true;
			PaintTools();
			WatchC2RAsync(process, scope, exe);
			return true;
		}
		catch (Exception ex)
		{
			process?.Dispose();
			scope.Dispose();
			SayC2RError(ex, exe + " " + args);
		}
		return false;
	}

	private async Task WatchC2RAsync(Process p, IDisposable scope, string exe)
	{
		try
		{
			await Task.Run(() =>
			{
				try
				{
					p.WaitForExit((int)C2RWatchLimit.TotalMilliseconds);
				}
				catch (Exception ex3)
				{
					Diag.Silent("OfficeTools.c2r.wait", ex3);
				}
			});
		}
		finally
		{
			try
			{
				p.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeTools.c2r.dispose", ex);
			}
			scope.Dispose();
			_c2rBusy = false;
			try
			{
				PaintTools();
			}
			catch (Exception ex2)
			{
				Diag.Silent("OfficeTools.c2r.paint " + exe, ex2);
			}
		}
	}

	private void SayC2RError(Exception ex, string what)
	{
		if (ex is Win32Exception { NativeErrorCode: 1223 })
		{
			CardSay(_toolCur, L("Bạn đã từ chối quyền quản trị (UAC); chưa làm gì.", "Administrator permission (UAC) was declined; nothing was done."), _warn);
			return;
		}
		Diag.Log("OfficeTools", "Error", what, ex);
		CardSay(_toolCur, L("Không chạy được công cụ của Microsoft: " + Err(ex), "Could not run Microsoft's tool: " + Err(ex)), _err);
	}

	private static string Err(Exception ex)
	{
		return OfficeToolsLogic.ErrorText(ex, LanguageManager.IsEnglish);
	}

	private bool SayIfBusy()
	{
		if (!ToolsBusy && !OfficeDeployService.IsOfficeBusy)
		{
			return false;
		}
		ToolsSay("Đang có thao tác Office khác chạy — chờ xong rồi thử lại.", "Another Office operation is running — wait until it finishes, then try again.", _warn);
		return true;
	}

	private Border BuildStatusCard()
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(20.0, 12.0, 8.0, 6.0)
		};
		(string, TextBlock)[] array = new (string, TextBlock)[6]
		{
			(L("Phiên bản", "Version"), _stVersion),
			(L("Kênh cập nhật", "Update channel"), _stChannel),
			(L("Kiến trúc", "Architecture"), _stArch),
			(L("Ngôn ngữ", "Languages"), _stLang),
			(L("Cập nhật tự động", "Automatic updates"), _stUpdates),
			(L("Giấy phép", "License"), _stLicense)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, TextBlock) tuple = array[i];
			string item = tuple.Item1;
			TextBlock item2 = tuple.Item2;
			StackPanel stackPanel = new StackPanel
			{
				Width = 180.0,
				Margin = new Thickness(0.0, 0.0, 12.0, 10.0)
			};
			stackPanel.Children.Add(Text(item, _sub, 13.0, new Thickness(0.0, 0.0, 0.0, 2.0)));
			Styled(item2, _fg).FontSize = 14.0;
			item2.FontWeight = FontWeights.SemiBold;
			item2.Text = "—";
			stackPanel.Children.Add(item2);
			wrapPanel.Children.Add(stackPanel);
		}
		_stLicense.Text = L("Chưa kiểm tra", "Not checked yet");
		Styled(_toolsNote, _sub).Margin = new Thickness(20.0, 0.0, 20.0, 14.0);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(wrapPanel);
		stackPanel2.Children.Add(_toolsNote);
		return SectionI("\ue946", "#F97316", "#C2410C", L("Office trên máy này", "Office on this PC"), L("Giấy phép chỉ xem theo Microsoft báo — CA05 không kích hoạt, không đổi giấy phép.", "License is shown as Microsoft reports it — CA05 does not activate or change licenses."), _btnLicense, stackPanel2);
	}

	private static string LangName(string code)
	{
		return code switch
		{
			"vi-vn" => L("Tiếng Việt", "Vietnamese"), 
			"en-us" => L("Tiếng Anh (Mỹ)", "English (US)"), 
			"en-gb" => L("Tiếng Anh (Anh)", "English (UK)"), 
			"fr-fr" => L("Tiếng Pháp", "French"), 
			"de-de" => L("Tiếng Đức", "German"), 
			"es-es" => L("Tiếng Tây Ban Nha", "Spanish"), 
			"it-it" => L("Tiếng Ý", "Italian"), 
			"pt-br" => L("Tiếng Bồ Đào Nha (Brazil)", "Portuguese (Brazil)"), 
			"ru-ru" => L("Tiếng Nga", "Russian"), 
			"ja-jp" => L("Tiếng Nhật", "Japanese"), 
			"ko-kr" => L("Tiếng Hàn", "Korean"), 
			"zh-cn" => L("Tiếng Trung (Giản thể)", "Chinese (Simplified)"), 
			"zh-tw" => L("Tiếng Trung (Phồn thể)", "Chinese (Traditional)"), 
			"th-th" => L("Tiếng Thái", "Thai"), 
			"id-id" => L("Tiếng Indonesia", "Indonesian"), 
			_ => code, 
		};
	}

	private static object ReadReg(RegistryKey hive, string path, string name)
	{
		try
		{
			using RegistryKey registryKey = hive.OpenSubKey(path);
			return registryKey?.GetValue(name);
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeTools.reg.read", ex);
			return null;
		}
	}

	private void PaintToolsMore(bool c2r)
	{
		string dir;
		if (_btnRoll != null)
		{
			InstalledOffice installed = _installed;
			bool flag = installed != null && installed.Error.Length == 0 && installed.Kind != OfficeInstallKind.None;
			TextBlock stVersion = _stVersion;
			string text;
			if (installed == null)
			{
				text = L("Đang đọc…", "Reading…");
			}
			else if (flag)
			{
				text = ((installed.Version.Length > 0) ? installed.Version : L("không rõ", "unknown"));
			}
			else
			{
				text = L("Chưa có Office", "No Office");
			}
			stVersion.Text = text;
			string text2 = (flag ? ChannelPlain(installed.Channel) : "");
			TextBlock stChannel = _stChannel;
			string text3;
			if (!flag || installed.Channel.Length == 0)
			{
				text3 = "—";
			}
			else
			{
				text3 = ((text2.Length > 0) ? (char.ToUpper(text2[0], CultureInfo.CurrentCulture) + text2.Substring(1)) : installed.Channel);
			}
			stChannel.Text = text3;
			_stChannel.ToolTip = ((flag && installed.Channel.Length > 0) ? installed.Channel : null);
			_stArch.Text = ((flag && installed.Platform.Length > 0) ? installed.Platform : "—");
			_stLang.Text = ((flag && installed.Languages.Count > 0) ? string.Join(", ", installed.Languages.Select(LangName)) : "—");
			_stLang.ToolTip = ((flag && installed.Languages.Count > 0) ? string.Join(", ", installed.Languages) : null);
			_btnLicense.IsEnabled = flag;
			_btnRoll.IsEnabled = c2r && !ToolsBusy && OfficeToolsLogic.IsBuild(_rollVer.Text);
			_rollVer.IsEnabled = c2r;
			bool? flag2 = OfficeToolsLogic.PolicyUpdates(ReadReg(Registry.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\office\\16.0\\common\\officeupdate", "enableautomaticupdates"));
			bool flag3 = (_autoOn = flag2 ?? OfficeToolsLogic.UpdatesOn(ReadReg(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration", "UpdatesEnabled")));
			PickCardItem pickCardItem = _toolItems["autoupd"];
			pickCardItem.Enabled = c2r && !flag2.HasValue && !ToolsBusy;
			ref string sub = ref pickCardItem.Sub;
			string text4;
			if (flag2.HasValue)
			{
				text4 = L("Do tổ chức quản lý", "Managed by your organization");
			}
			else
			{
				text4 = (flag3 ? L("Đang bật · bấm để tắt", "On · click to turn off") : L("Đang tắt · bấm để bật", "Off · click to turn on"));
			}
			sub = text4;
			TextBlock stUpdates = _stUpdates;
			string text5;
			if (c2r)
			{
				if (flag2.HasValue)
				{
					text5 = (flag3 ? L("Bật (tổ chức quản lý)", "On (managed)") : L("Tắt (tổ chức quản lý)", "Off (managed)"));
				}
				else
				{
					text5 = (flag3 ? L("Bật", "On") : L("Tắt", "Off"));
				}
			}
			else
			{
				text5 = "—";
			}
			stUpdates.Text = text5;
			_stUpdates.Foreground = ((c2r && !flag3) ? _warn : _fg);
			string lang = (_langPick.SelectedItem as ComboBoxItem)?.Tag as string;
			IReadOnlyList<string> readOnlyList = installed?.Languages ?? Array.Empty<string>();
			_btnLangAdd.IsEnabled = c2r && !ToolsBusy && OfficeToolsLogic.CanAddLanguage(readOnlyList, lang);
			_btnLangRemove.IsEnabled = c2r && !ToolsBusy && OfficeToolsLogic.CanRemoveLanguage(readOnlyList, lang);
			_langPick.IsEnabled = c2r && !_langBusy;
			if (!_langBusy)
			{
				TextBlock langNote = _langNote;
				string text6;
				if (c2r)
				{
					text6 = ((readOnlyList.Count == 0) ? "" : L("Đang có: " + string.Join(", ", readOnlyList.Select(LangName)), "Installed: " + string.Join(", ", readOnlyList.Select(LangName))));
				}
				else
				{
					text6 = L("Cần bản Office cài qua mạng (Microsoft 365, Office 2016 trở lên).", "Requires online-installed Office (Microsoft 365, Office 2016 or later).");
				}
				langNote.Text = text6;
			}
			dir = OfficeDeployService.Office16Dir();
			string[] array = new string[4] { "WINWORD.EXE", "EXCEL.EXE", "POWERPNT.EXE", "OUTLOOK.EXE" };
			foreach (string text7 in array)
			{
				_toolItems["safe-" + text7].Enabled = Has(text7);
			}
			array = new string[3] { "ol-profiles", "ol-navpane", "ol-views" };
			foreach (string key in array)
			{
				_toolItems[key].Enabled = Has("OUTLOOK.EXE");
			}
			_toolItems["ol-scanpst"].Enabled = Has("SCANPST.EXE");
			_toolItems["ol-mail"].Enabled = Has("MLCFG32.CPL");
			array = new string[3] { "reset-word", "reset-excel", "reset-ppt" };
			foreach (string key2 in array)
			{
				_toolItems[key2].Enabled = flag;
			}
			RedrawTools();
		}
		bool Has(string exe)
		{
			if (dir != null)
			{
				return File.Exists(System.IO.Path.Combine(dir, exe));
			}
			return false;
		}
	}

	private async Task CheckLicenseAsync()
	{
		_btnLicense.IsEnabled = false;
		_stLicense.Text = L("Đang hỏi Microsoft…", "Asking Microsoft…");
		_stLicense.Foreground = _sub;
		try
		{
			OfficeLicenseState officeLicenseState = await Task.Run(() => _detector.ReadLicenseState());
			_stLicense.Text = LicenseText(officeLicenseState);
			TextBlock stLicense = _stLicense;
			Brush foreground;
			if (officeLicenseState == OfficeLicenseState.ActivatedPerMicrosoft)
			{
				foreground = _ok;
			}
			else
			{
				bool flag = (uint)(officeLicenseState - 1) <= 1u;
				foreground = (flag ? _warn : _fg);
			}
			stLicense.Foreground = foreground;
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "license", ex);
			_stLicense.Text = LicenseText(OfficeLicenseState.Error);
			_stLicense.Foreground = _err;
		}
		finally
		{
			_btnLicense.IsEnabled = true;
		}
	}

	private void Rollback()
	{
		string text = _rollVer.Text.Trim();
		string text2 = OfficeToolsLogic.RollbackArgs(text);
		if (text2 != null && !SayIfBusy() && AskYes($"Đưa Office về bản {text}?\n\nMọi ứng dụng Office đang mở sẽ bị đóng (lưu tài liệu trước), Office tải bản này từ Microsoft (cần mạng). Số bản phải đúng với kênh đang dùng ({_installed?.Channel}), không thì Microsoft báo lỗi và Office giữ nguyên.\n\nSau khi xong, hãy tắt \"Cập nhật tự động\" để Office không lên lại bản mới.", $"Move Office to build {text}?\n\nAll open Office apps will be closed (save your work first), and Office downloads this build from Microsoft (internet). The build must belong to the current channel ({_installed?.Channel}), otherwise Microsoft reports an error and Office stays as it is.\n\nWhen done, turn off \"Automatic updates\" so Office does not update again.", "Về bản trước", "Go Back to a Build", MessageBoxImage.Exclamation))
		{
			RunC2R("OfficeC2RClient.exe", text2, L("Đã mở trình cập nhật Office để về bản " + text + ". Làm theo cửa sổ của Microsoft.", "Office update started to go to build " + text + ". Follow Microsoft's window."));
		}
	}

	private void SetAutoUpdates(bool on)
	{
		if (!on && !AskTool("autoupd-off", "Tắt cập nhật tự động của Office?\n\nOffice sẽ không nhận bản vá bảo mật cho đến khi bật lại. Chỉ nên tắt tạm thời (VD vừa về bản trước).", "Turn off Office automatic updates?\n\nOffice gets no security fixes until you turn them back on. Turn off only for a while (e.g. right after going back to an older build).", "Cập nhật tự động", "Automatic Updates"))
		{
			PaintTools();
			return;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration");
			registryKey.SetValue("UpdatesEnabled", OfficeToolsLogic.UpdatesText(on), RegistryValueKind.String);
			if (on)
			{
				ToolsSay("Đã bật cập nhật tự động của Office.", "Office automatic updates turned on.", _ok);
			}
			else
			{
				ToolsSay("Đã tắt cập nhật tự động. Nhớ bật lại khi Microsoft sửa xong lỗi.", "Automatic updates turned off. Remember to turn them back on once Microsoft fixes the problem.", _warn);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "updates " + on, ex);
			ToolsSay("Không đổi được: " + Err(ex), "Could not change: " + Err(ex), _err);
		}
		PaintTools();
	}

	private async Task ChangeLanguageAsync(bool add)
	{
		string lang = (_langPick.SelectedItem as ComboBoxItem)?.Tag as string;
		IReadOnlyList<string> installed = _installed?.Languages ?? Array.Empty<string>();
		if (!(add ? OfficeToolsLogic.CanAddLanguage(installed, lang) : OfficeToolsLogic.CanRemoveLanguage(installed, lang)) || SayIfBusy())
		{
			return;
		}
		string name = LangName(lang);
		string text = (add ? L("Thêm " + name + " cho Office?\n\nCA05 tải Office Deployment Tool chính thức của Microsoft rồi để Microsoft tải gói ngôn ngữ (cần mạng, vài phút). Ứng dụng Office đang mở có thể cần đóng.", "Add " + name + " to Office?\n\nCA05 downloads Microsoft's official Office Deployment Tool, which then downloads the language pack (internet, a few minutes). Open Office apps may need to close.") : L($"Gỡ {name} khỏi Office?\n\nGiao diện và soát chính tả {name} sẽ mất; thêm lại được bất cứ lúc nào. Ứng dụng Office đang mở có thể cần đóng.", $"Remove {name} from Office?\n\nThe {name} interface and proofing tools will be removed; you can add it back any time. Open Office apps may need to close."));
		string text2 = (add ? L("Thêm ngôn ngữ", "Add Language") : L("Gỡ ngôn ngữ", "Remove Language"));
		if (!AskYes(text, text, text2, text2, add ? MessageBoxImage.Question : MessageBoxImage.Exclamation))
		{
			return;
		}
		if (!OfficeDeployService.TryBeginC2ROperation(out var c2rScope))
		{
			SayIfBusy();
			return;
		}
		_langBusy = true;
		LockTabs(locked: true);
		PaintTools();
		_langNote.Foreground = _sub;
		_langNote.Text = L("Đang lấy Office Deployment Tool của Microsoft…", "Getting Microsoft's Office Deployment Tool…");
		string workDir = System.IO.Path.Combine(AppPaths.Temp, "OfficeLanguage");
		string odtDir = null;
		Brush fg = _err;
		string text3;
		try
		{
			string setup = await new OfficeDeployService(_detector).EnsureOdtAsync(workDir, null, default);
			odtDir = System.IO.Path.GetDirectoryName(setup);
			string cfg = System.IO.Path.Combine(odtDir, "language.xml");
			File.WriteAllText(cfg, OfficeToolsLogic.LanguageConfigXml(lang, add));
			_langNote.Text = (add ? L("Microsoft đang cài " + name + " — làm theo cửa sổ của Office…", "Microsoft is installing " + name + " — follow Office's window…") : L("Microsoft đang gỡ " + name + " — làm theo cửa sổ của Office…", "Microsoft is removing " + name + " — follow Office's window…"));
			int? code = await Task.Run(() =>
			{
				using Process process = Process.Start(new ProcessStartInfo(setup, "/configure \"" + cfg + "\"")
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					WorkingDirectory = odtDir
				}) ?? throw new IOException(L("Không chạy được setup.exe.", "Could not run setup.exe."));
				if (process.WaitForExit((int)LanguageSetupTimeout.TotalMilliseconds))
				{
					return process.ExitCode;
				}
				try
				{
					process.Kill(entireProcessTree: true);
					process.WaitForExit(15000);
				}
				catch (Exception ex3)
				{
					Diag.Silent("OfficeTools.language.kill", ex3);
				}
				return (int?)null;
			});
			await DetectAsync();
			bool flag = add == (_installed?.Languages ?? Array.Empty<string>()).Any((string x) => string.Equals(x, lang, StringComparison.OrdinalIgnoreCase));
			fg = (flag ? _ok : _warn);
			if (flag)
			{
				text3 = (add ? L("✓ Đã thêm " + name + ". Chọn làm ngôn ngữ hiển thị: Tệp > Tùy chọn > Ngôn ngữ.", "✓ " + name + " added. Make it the display language: File > Options > Language.") : L("✓ Đã gỡ " + name + ".", "✓ " + name + " removed."));
			}
			else
			{
				text3 = ((!code.HasValue) ? L($"Office Deployment Tool chạy quá {(int)LanguageSetupTimeout.TotalMinutes} phút nên CA05 đã dừng. Khởi động lại máy rồi thử lại.", $"The Office Deployment Tool ran for more than {(int)LanguageSetupTimeout.TotalMinutes} minutes, so CA05 stopped it. Restart the PC and try again.") : L($"Office Deployment Tool kết thúc (mã {code}) nhưng chưa thấy thay đổi. Kiểm tra mạng rồi thử lại.", $"Office Deployment Tool finished (code {code}) but nothing changed. Check the internet connection and try again."));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "language " + lang, ex);
			text3 = L("Không làm được: " + Err(ex), "Failed: " + Err(ex));
		}
		finally
		{
			try
			{
				if (odtDir != null && Directory.Exists(odtDir) && System.IO.Path.GetFileName(odtDir).StartsWith("odt-", StringComparison.OrdinalIgnoreCase))
				{
					Directory.Delete(odtDir, recursive: true);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("OfficeTools.odt.cleanup", ex2);
			}
			c2rScope.Dispose();
			_langBusy = false;
			LockTabs(locked: false);
			PaintTools();
		}
		_langNote.Foreground = fg;
		_langNote.Text = text3;
	}

	private void ResetAppSettings(string app, string id)
	{
		List<string> list = OfficeToolsLogic.ResetKeys(app).Where((string k) =>
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey(k);
			return registryKey != null;
		}).ToList();
		if (list.Count == 0)
		{
			ToolsSay(app + " đang dùng thiết lập mặc định, không cần đặt lại.", app + " already uses default settings, nothing to reset.", _ok);
			return;
		}
		string text;
		if (app == "Word")
		{
			text = "WINWORD";
		}
		else
		{
			text = ((!(app == "Excel")) ? "POWERPNT" : "EXCEL");
		}
		string value = text;
		if (RunningOfficeApps().Contains(value))
		{
			ToolsSay("Đóng " + app + " trước rồi bấm lại.", "Close " + app + " first, then try again.", _warn);
		}
		else
		{
			if (!AskTool(id, $"Đặt lại thiết lập của {app}?\n\nTùy chọn, thanh công cụ và danh sách tệp gần đây của {app} về mặc định. Tài liệu không bị ảnh hưởng. Thiết lập cũ được sao lưu ra tệp .reg (bấm đúp tệp đó để khôi phục).", $"Reset {app} settings?\n\n{app} options, toolbars and recent file lists go back to default. Documents are not affected. Old settings are backed up to a .reg file (double-click it to restore).", "Đặt lại thiết lập", "Reset Settings"))
			{
				return;
			}
			string text2 = System.IO.Path.Combine(AppPaths.Local, "OfficeBackup", app + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
			int num = 0;
			bool flag = false;
			try
			{
				Directory.CreateDirectory(text2);
				for (int num2 = 0; num2 < list.Count; num2++)
				{
					RegBackup(list[num2], System.IO.Path.Combine(text2, $"{app}-{num2 + 1}.reg"));
				}
				flag = true;
				foreach (string item in list)
				{
					Registry.CurrentUser.DeleteSubKeyTree(item, throwOnMissingSubKey: false);
					num++;
				}
				ToolsSay("Đã đặt lại " + app + ". Bản sao lưu: " + text2, app + " reset. Backup: " + text2, _ok);
			}
			catch (Exception ex)
			{
				Diag.Log("OfficeTools", "Warn", "reset " + app, ex);
				if (flag)
				{
					ToolsSay($"Mới đặt lại được một phần {app}: đã xóa {num}/{list.Count} khóa thiết lập rồi gặp lỗi ({Err(ex)}). Bấm đúp tệp .reg trong thư mục sao lưu để khôi phục: {text2}", $"{app} was only partly reset: {num} of {list.Count} settings keys were deleted before an error ({Err(ex)}). Double-click the .reg files in the backup folder to restore: {text2}", _err);
				}
				else
				{
					ToolsSay("Không đặt lại được: " + Err(ex), "Could not reset: " + Err(ex), _err);
				}
			}
		}
	}

	private void RunOutlookTool(string act)
	{
		string text = OfficeDeployService.Office16Dir();
		string text2 = ((act == "scanpst") ? "SCANPST.EXE" : "OUTLOOK.EXE");
		string text3 = ((text == null) ? null : System.IO.Path.Combine(text, text2));
		if (text3 == null || !File.Exists(text3))
		{
			ToolsSay("Không thấy " + text2 + " trên máy.", text2 + " was not found on this PC.", _warn);
			return;
		}
		string text4 = ((act == "scanpst") ? "" : OfficeToolsLogic.OutlookArgs(act));
		if (text4 == null)
		{
			return;
		}
		if (OfficeToolsLogic.OutlookMustBeClosed(act))
		{
			if (RunningOfficeApps().Contains("OUTLOOK"))
			{
				ToolsSay("Đóng Outlook trước rồi bấm lại.", "Close Outlook first, then try again.", _warn);
				return;
			}
			if ((act == "/cleanviews" && !AskTool("ol-views", "Đặt lại mọi dạng xem thư mục của Outlook? Dạng xem tự tạo (cột, sắp xếp, bộ lọc) sẽ mất; thư và thư mục không bị ảnh hưởng.", "Reset all Outlook folder views? Custom views (columns, sorting, filters) are lost; mail and folders are not affected.", "Đặt lại dạng xem", "Reset Views")) || (act == "/resetnavpane" && !AskTool("ol-navpane", "Dựng lại ngăn thư mục của Outlook? Mục Yêu thích và các lối tắt trong ngăn thư mục sẽ mất; thư và thư mục không bị ảnh hưởng.", "Rebuild the Outlook folder pane? Favorites and shortcuts in the folder pane are lost; mail and folders are not affected.", "Dựng lại ngăn thư mục", "Rebuild Folder Pane")))
			{
				return;
			}
		}
		try
		{
			Process.Start(new ProcessStartInfo(text3, text4)
			{
				UseShellExecute = true
			})?.Dispose();
			if (act == "scanpst")
			{
				ToolsSay("Đã mở SCANPST. Chọn tệp .pst / .ost rồi bấm Start; nên sao lưu tệp trước.", "SCANPST opened. Pick the .pst / .ost file and click Start; back the file up first.", _ok);
			}
			else
			{
				ToolsSay("Đã mở Outlook.", "Outlook opened.", _ok);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "outlook " + act, ex);
			ToolsSay("Không mở được: " + Err(ex), "Could not open: " + Err(ex), _err);
		}
	}

	private static bool Running(string proc)
	{
		Process[] processesByName = Process.GetProcessesByName(proc);
		try
		{
			return processesByName.Length != 0;
		}
		finally
		{
			Process[] array = processesByName;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
		}
	}

	private static void RegBackup(string key, string file)
	{
		string arguments = OfficeToolsLogic.RegExportArgs(key, file) ?? throw new IOException(L("khóa không được phép sao lưu", "key is not allowed for backup"));
		using Process process = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "reg.exe"), arguments)
		{
			UseShellExecute = false,
			CreateNoWindow = true
		});
		if (!process.WaitForExit(30000))
		{
			try
			{
				process.Kill();
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeTools.RegBackup", ex);
			}
		}
		if (!process.HasExited || process.ExitCode != 0 || !File.Exists(file))
		{
			throw new IOException(L("không sao lưu được registry, chưa xóa gì", "could not back up the registry, nothing was deleted"));
		}
	}

	private static Task<int> RecycleAsync(IReadOnlyList<string> paths)
	{
		TaskCompletionSource<int> tcs = new TaskCompletionSource<int>();
		Thread thread = new Thread(() =>
		{
			int num = 0;
			foreach (string path in paths)
			{
				try
				{
					if (Directory.Exists(path))
					{
						FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
						goto IL_003f;
					}
					if (File.Exists(path))
					{
						FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
						goto IL_003f;
					}
					continue;
					IL_003f:
					if (!Directory.Exists(path) && !File.Exists(path))
					{
						num++;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("OfficeTools.recycle", ex);
				}
			}
			tcs.SetResult(num);
		});
		thread.IsBackground = true;
		thread.Name = "OfficeRecycle";
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return tcs.Task;
	}

	private void ClearLockFiles()
	{
		string[] array = RunningOfficeApps();
		if (array.Length != 0)
		{
			ToolsSay("Đóng ứng dụng Office trước (" + string.Join(", ", array) + ") rồi bấm lại.", "Close Office apps first (" + string.Join(", ", array) + "), then try again.", _warn);
			return;
		}
		RunCardJob(_toolCur, async (PickCardItem it) =>
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			string[] roots = new string[5]
			{
				Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
				Environment.GetFolderPath(Environment.SpecialFolder.Personal),
				System.IO.Path.Combine(folderPath, "Downloads"),
				Environment.GetEnvironmentVariable("OneDrive"),
				Environment.GetEnvironmentVariable("OneDriveCommercial")
			};
			List<string> files = await Task.Run(() => OfficeToolsLogic.FindLockFiles(roots));
			if (files.Count == 0)
			{
				CardSay(it, L("Không có tệp khoá nào còn sót.", "No leftover lock files."), _ok);
			}
			else
			{
				int num = await RecycleAsync(files);
				CardSay(it, L($"Đã chuyển {num}/{files.Count} tệp khoá ~$ vào Thùng rác. Mở lại tài liệu sẽ không còn báo \"đang bị khoá\".", $"Moved {num}/{files.Count} ~$ lock files to the Recycle Bin. Documents no longer show \"locked for editing\"."), (num == files.Count) ? _ok : _warn);
			}
		});
	}

	private void ClearTeamsCache()
	{
		if (OfficeToolsLogic.TeamsProcs.Any(Running))
		{
			ToolsSay("Thoát Teams trước (chuột phải biểu tượng Teams ở khay > Thoát) rồi bấm lại.", "Quit Teams first (right-click the Teams tray icon > Quit), then try again.", _warn);
			return;
		}
		List<string> dirs = OfficeToolsLogic.TeamsCacheDirs(LocalData, RoamingData).Where(Directory.Exists).ToList();
		if (dirs.Count == 0)
		{
			ToolsSay("Bộ nhớ đệm Teams đang trống.", "The Teams cache is already empty.", _ok);
			return;
		}
		RunCardJob(_toolCur, async (PickCardItem it) =>
		{
			int num = await RecycleAsync(dirs);
			CardSay(it, (num == dirs.Count) ? L("Đã dọn bộ nhớ đệm Teams (vào Thùng rác). Mở Teams và đăng nhập lại nếu được hỏi.", "Teams cache cleared (moved to the Recycle Bin). Open Teams and sign in again if asked.") : L("Mới dọn được một phần bộ nhớ đệm Teams — có tệp đang dùng. Khởi động lại máy rồi thử lại.", "Only part of the Teams cache was cleared — some files are in use. Restart the PC and try again."), (num == dirs.Count) ? _ok : _warn);
		});
	}

	private void SignOutOffice()
	{
		string[] array = RunningOfficeApps();
		if (array.Length != 0)
		{
			ToolsSay("Đóng ứng dụng Office trước (" + string.Join(", ", array) + ") rồi bấm lại.", "Close Office apps first (" + string.Join(", ", array) + "), then try again.", _warn);
		}
		else
		{
			if (!AskTool("signout", "Đăng xuất mọi tài khoản khỏi Office? Lần mở sau Word, Excel… sẽ hỏi đăng nhập lại. Tài liệu không bị ảnh hưởng; thiết lập đăng nhập cũ được sao lưu .reg.", "Sign all accounts out of Office? Next time Word, Excel… ask you to sign in again. Documents are not affected; the old sign-in settings are backed up to .reg.", "Đăng nhập lại Office", "Sign In to Office Again"))
			{
				return;
			}
			RunCardJob(_toolCur, async (PickCardItem it) =>
			{
				using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Office\\16.0\\Common\\Identity"))
				{
					if (k != null)
					{
						string dir = System.IO.Path.Combine(AppPaths.Local, "OfficeBackup", "Identity-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
						Directory.CreateDirectory(dir);
						await Task.Run(() =>
						{
							RegBackup("Software\\Microsoft\\Office\\16.0\\Common\\Identity", System.IO.Path.Combine(dir, "Identity.reg"));
						});
					}
				}
				Registry.CurrentUser.DeleteSubKeyTree("Software\\Microsoft\\Office\\16.0\\Common\\Identity", throwOnMissingSubKey: false);
				await RecycleAsync(OfficeToolsLogic.IdentityDirs(LocalData).Where(Directory.Exists).ToList());
				CardSay(it, L("Đã đăng xuất Office. Mở Word và đăng nhập lại bằng tài khoản Microsoft của bạn.", "Signed out of Office. Open Word and sign in again with your Microsoft account."), _ok);
			});
		}
	}

	private void RebuildOst()
	{
		if (Running("OUTLOOK"))
		{
			ToolsSay("Đóng Outlook trước rồi bấm lại.", "Close Outlook first, then try again.", _warn);
			return;
		}
		string text = System.IO.Path.Combine(LocalData, "Microsoft", "Outlook");
		string[] array = (Directory.Exists(text) ? Directory.GetFiles(text, "*.ost") : Array.Empty<string>());
		if (array.Length == 0)
		{
			ToolsSay("Không có tệp .ost (tài khoản POP dùng .pst, hoặc Outlook chưa dùng trên máy này).", "No .ost file (POP accounts use .pst, or Outlook has not been used on this PC).", _ok);
		}
		else
		{
			if (!AskTool("ol-ost", $"Dựng lại {array.Length} tệp .ost? Outlook sẽ tải lại thư từ máy chủ (có thể lâu). Thư chưa kịp đồng bộ trong tệp cũ chỉ còn trong bản đổi tên.", $"Rebuild {array.Length} .ost files? Outlook downloads mail from the server again (may take a while). Unsynced items stay only in the renamed old file.", "Dựng lại tệp .ost", "Rebuild .ost File"))
			{
				return;
			}
			int num = 0;
			string[] array2 = array;
			foreach (string text2 in array2)
			{
				try
				{
					File.Move(text2, OfficeToolsLogic.OstBackupName(text2, DateTime.Now));
					num++;
				}
				catch (Exception ex)
				{
					Diag.Log("OfficeTools", "Warn", "ost", ex);
				}
			}
			ToolsSay($"Đã đổi tên {num}/{array.Length} tệp .ost (bản cũ giữ ở {text}). Mở Outlook để tải lại thư.", $"Renamed {num}/{array.Length} .ost files (old copies kept in {text}). Open Outlook to download mail again.", (num == array.Length) ? _ok : _warn);
		}
	}

	private void OpenMailProfiles()
	{
		string text = OfficeDeployService.Office16Dir();
		string text2 = ((text == null) ? null : System.IO.Path.Combine(text, "MLCFG32.CPL"));
		if (text2 == null || !File.Exists(text2))
		{
			ToolsSay("Không thấy MLCFG32.CPL (Outlook chưa cài).", "MLCFG32.CPL was not found (Outlook is not installed).", _warn);
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "control.exe"), "\"" + text2 + "\"")
			{
				UseShellExecute = true
			})?.Dispose();
			ToolsSay("Đã mở hộp Mail. Bấm \"Show Profiles\" để thêm hoặc xoá hồ sơ Outlook.", "Mail opened. Click \"Show Profiles\" to add or remove Outlook profiles.", _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "mlcfg", ex);
			ToolsSay("Không mở được: " + Err(ex), "Could not open: " + Err(ex), _err);
		}
	}

	private void OpenDefaultApps()
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
			{
				UseShellExecute = true
			})?.Dispose();
			ToolsSay("Đã mở Ứng dụng mặc định. Gõ Word (hoặc Excel, PowerPoint) vào ô tìm rồi đặt làm mặc định.", "Default apps opened. Type Word (or Excel, PowerPoint) in the search box and set it as default.", _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "defaultapps", ex);
			ToolsSay("Không mở được: " + Err(ex), "Could not open: " + Err(ex), _err);
		}
	}

	private void OpenUnsaved()
	{
		List<(string, int)> list = (from d in OfficeToolsLogic.RecoveryDirs(LocalData, RoamingData)
			select (Dir: d, Count: Directory.Exists(d) ? SafeCount(d) : 0) into x
			where x.Count > 0
			select x).ToList();
		if (list.Count == 0)
		{
			ToolsSay("Không có tài liệu chưa lưu nào. Trong Word: Tệp > Thông tin > Quản lý tài liệu > Khôi phục tài liệu chưa lưu.", "No unsaved documents found. In Word: File > Info > Manage Document > Recover Unsaved Documents.", _ok);
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe", "\"" + list[0].Item1 + "\"")
			{
				UseShellExecute = true
			})?.Dispose();
			int value = list.Sum(((string Dir, int Count) x) => x.Count);
			ToolsSay($"Tìm thấy {value} tệp chưa lưu / tự lưu, đã mở {list[0].Item1}. Mở tệp bằng Word / Excel rồi Lưu thành.", $"Found {value} unsaved / autosaved files and opened {list[0].Item1}. Open a file in Word / Excel, then Save As.", _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "unsaved", ex);
			ToolsSay("Không mở được: " + Err(ex), "Could not open: " + Err(ex), _err);
		}
	}

	private static int SafeCount(string dir)
	{
		try
		{
			return Directory.EnumerateFiles(dir, "*", System.IO.SearchOption.TopDirectoryOnly).Count((string f) => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeTools.unsaved.count", ex);
			return 0;
		}
	}

	private void FillAddins()
	{
		_addinList.Children.Clear();
		List<(RegistryKey, string, string)> list = new List<(RegistryKey, string, string)>();
		foreach (string addinApp in OfficeToolsLogic.AddinApps)
		{
			string text = OfficeToolsLogic.AddinRoot(addinApp);
			list.Add((Registry.CurrentUser, text, addinApp));
			list.Add((Registry.LocalMachine, text, addinApp));
			list.Add((Registry.LocalMachine, text.Replace("Software\\", "Software\\WOW6432Node\\"), addinApp));
		}
		int num = 0;
		foreach (var (registryKey, text2, text3) in list)
		{
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(text2);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text4 in subKeyNames)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text4);
					if (registryKey3?.GetValue("LoadBehavior") is int loadBehavior)
					{
						string friendly = ((registryKey3.GetValue("FriendlyName") is string { Length: >0 } text5 && !text5.StartsWith("@")) ? text5 : text4);
						CheckBox sw = Switch(new CheckBox
						{
							Content = text3 + " · " + friendly,
							IsChecked = OfficeToolsLogic.AddinOn(loadBehavior),
							Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
						});
						string full = text2 + "\\" + text4;
						RegistryKey h = registryKey;
						sw.Checked += (object _, RoutedEventArgs __) =>
						{
							SetAddin(h, full, on: true, sw, friendly);
						};
						sw.Unchecked += (object _, RoutedEventArgs __) =>
						{
							SetAddin(h, full, on: false, sw, friendly);
						};
						_addinList.Children.Add(sw);
						num++;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeTools.addins.read", ex);
			}
		}
		if (num == 0)
		{
			_addinList.Children.Add(Text(L("Không thấy add-in nào của Word, Excel, PowerPoint, Outlook trên máy.", "No Word, Excel, PowerPoint or Outlook add-ins found on this PC."), _sub, 13.0, new Thickness(0.0)));
		}
	}

	private void SetAddin(RegistryKey hive, string path, bool on, CheckBox sw, string name)
	{
		if (_addinSync)
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = hive.OpenSubKey(path, writable: true) ?? throw new IOException(path);
			int loadBehavior = ((registryKey.GetValue("LoadBehavior") is int num) ? num : 0);
			registryKey.SetValue("LoadBehavior", OfficeToolsLogic.AddinSet(loadBehavior, on), RegistryValueKind.DWord);
			CardSay(null, on ? L("Đã bật add-in " + name + ". Mở lại ứng dụng để áp dụng.", "Add-in " + name + " turned on. Reopen the app to apply.") : L("Đã tắt add-in " + name + ". Mở lại ứng dụng để áp dụng.", "Add-in " + name + " turned off. Reopen the app to apply."), _ok);
		}
		catch (Exception ex)
		{
			Diag.Log("OfficeTools", "Warn", "addin " + path, ex);
			_addinSync = true;
			sw.IsChecked = !on;
			_addinSync = false;
			bool flag = ((ex is UnauthorizedAccessException || ex is SecurityException) ? true : false);
			CardSay(null, flag ? L("Add-in " + name + " cài cho cả máy — cần chạy CA05 bằng quyền quản trị để đổi.", "Add-in " + name + " is installed for all users — run CA05 as administrator to change it.") : L("Không đổi được add-in " + name + ": " + Err(ex), "Could not change add-in " + name + ": " + Err(ex)), _warn);
		}
	}

	private void BuildUninstallTab()
	{
		IOdtProvider odtProvider = new OfficeDeployService(_detector) as IOdtProvider;
		if (InventoryReader != null && odtProvider != null)
		{
			_uninstaller = new OfficeUninstallService(InventoryReader, odtProvider);
		}
		_modeStd.Content = L("A. Gỡ thông thường (khuyên dùng)", "A. Standard uninstall (recommended)");
		_modeDeep.Content = L("B. Gỡ sạch toàn bộ Office (tự động)", "B. Remove all of Office (automatic)");
		bool flag = Prefs.Get("office.un_mode", "std") == "deep";
		_modeDeep.IsChecked = flag;
		_modeStd.IsChecked = !flag;
		RadioButton[] array = new RadioButton[2] { _modeStd, _modeDeep };
		foreach (RadioButton obj in array)
		{
			obj.GroupName = "qa98-office-unmode";
			obj.Foreground = _fg;
			obj.Margin = new Thickness(0.0, 3.0, 0.0, 3.0);
			obj.Checked += (object _, RoutedEventArgs __) =>
			{
				Prefs.Set("office.un_mode", (UnMode == OfficeUninstallMode.DeepOfficial) ? "deep" : "std");
				PaintUnPlan();
			};
		}
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Text(L("Điều khoản gỡ sạch", "Full removal terms"), _fg, 13.5, new Thickness(0.0, 0.0, 0.0, 4.0), FontWeights.SemiBold));
		stackPanel.Children.Add(Text(L("1. CA05 tải công cụ gỡ chính thức từ máy chủ Microsoft, kiểm chữ ký số Microsoft rồi chạy ẩn trên máy này. Công cụ này thuộc Microsoft và dùng theo Điều khoản cấp phép phần mềm của Microsoft.\n2. Gỡ MỌI bản Office Click-to-Run trên máy (Microsoft 365, Office 2016 – 2024, Visio, Project, gói ngôn ngữ), không chỉ mục đã chọn. Bản MSI / Microsoft Store gỡ bằng bộ gỡ chính thức của nó. Gỡ xong, CA05 dọn thư mục Office còn sót, shortcut ngoài Desktop / Start Menu và khóa Click-to-Run (thư mục, shortcut vào Thùng rác; registry được sao lưu trước).\n3. Ứng dụng Office đang mở phải được đóng trước. Có thể cần khởi động lại máy.\n4. Không xóa tài liệu, email, OneDrive. Giấy phép Office gắn với tài khoản Microsoft của bạn: cài lại và đăng nhập là dùng tiếp. CA05 không cung cấp, không đổi, không kích hoạt giấy phép.\n5. Thiết lập riêng của Office có thể mất. Hãy tự sao lưu trước: tệp dữ liệu Outlook (.pst), mẫu tài liệu (Normal.dotm), chữ ký email, add-in.", "1. CA05 downloads the official removal tool from Microsoft's servers, checks its Microsoft signature and runs it in the background on this PC. The tool belongs to Microsoft and is used under the Microsoft Software License Terms.\n2. Removes EVERY Click-to-Run Office on this PC (Microsoft 365, Office 2016 – 2024, Visio, Project, language packs), not only the selected items. MSI / Microsoft Store versions are removed with their own official uninstaller. Afterwards CA05 cleans leftover Office folders, Desktop / Start Menu shortcuts and Click-to-Run keys (folders and shortcuts go to the Recycle Bin; registry is backed up first).\n3. Open Office apps must be closed first. A restart may be required.\n4. Documents, email and OneDrive are not deleted. Your Office license belongs to your Microsoft account: reinstall and sign in to keep using it. CA05 does not provide, change or activate licenses.\n5. Custom Office settings may be lost. Back up first: Outlook data files (.pst), document templates (Normal.dotm), email signatures, add-ins."), _fg, 12.5, new Thickness(0.0)));
		stackPanel.Children.Add(Styled(_deepPst, _warn));
		_deepPst.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_deepConfirm.Content = new TextBlock
		{
			Text = L("Tôi đã đọc, đồng ý các điều khoản trên và đã sao lưu dữ liệu cần giữ", "I have read and agree to the terms above and have backed up what I need"),
			TextWrapping = TextWrapping.Wrap,
			Foreground = _fg
		};
		_deepConfirm.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		_deepConfirm.Checked += (object _, RoutedEventArgs __) =>
		{
			PaintUnReview();
		};
		_deepConfirm.Unchecked += (object _, RoutedEventArgs __) =>
		{
			PaintUnReview();
		};
		stackPanel.Children.Add(_deepConfirm);
		_deepWarn.Child = stackPanel;
		_deepWarn.BorderBrush = _warn;
		_deepWarn.BorderThickness = new Thickness(1.0);
		_deepWarn.CornerRadius = new CornerRadius(6.0);
		_deepWarn.Padding = new Thickness(12.0, 8.0, 12.0, 8.0);
		_deepWarn.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Card(L("Chế độ gỡ", "Removal mode"), _modeStd, _modeDeep, _deepWarn));
		stackPanel2.Children.Add(Card(L("Kế hoạch gỡ", "Removal plan"), _planList));
		_unOptions = stackPanel2;
		_unHost = new WizardHost(new UninstallFlow(this));
		_unHost.Steps.SetNames(L("1 Chọn bản cần gỡ", "1 Pick what to remove"), L("2 Xem lại và đồng ý", "2 Review and accept"), L("3 Đang gỡ", "3 Removing"));
		if (_unHost.Search.Parent is FrameworkElement { Parent: FrameworkElement parent })
		{
			parent.Visibility = Visibility.Collapsed;
		}
		_unHost.Review.AgreeChanged += PaintUnReview;
		_unHost.RunFinished += () =>
		{
			LockTabs(locked: false);
			_btnUnBack.IsEnabled = true;
			PaintTools();
			LoadInventoryAsync(user: true);
			DetectAsync();
		};
		_btnUnBack = Btn(L("‹ Công cụ Office", "‹ Office tools"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			ShowUninstall(on: false);
		});
		_btnUnBack.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		_btnUnBack.VerticalAlignment = VerticalAlignment.Top;
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(Text(L("Gỡ cài đặt Office", "Uninstall Office"), _fg, 17.0, new Thickness(0.0), FontWeights.SemiBold));
		stackPanel3.Children.Add(Text(L("CA05 tự gỡ ngay trong phần mềm bằng phương thức chính thức: công cụ gỡ của Microsoft, bộ gỡ do bộ cài đăng ký với Windows, hoặc gỡ gói Microsoft Store. CA05 không cam kết giữ nguyên mọi thiết lập của Office, và gỡ Office không phải là xóa dữ liệu an toàn.", "CA05 removes Office right inside the app with official methods: Microsoft's removal tool, the uninstaller registered with Windows, or removing the Microsoft Store package. CA05 does not promise to keep every Office setting, and uninstalling Office is not secure data erasure."), _sub, 12.5, new Thickness(0.0, 2.0, 0.0, 0.0)));
		stackPanel3.Children.Add(Styled(_unListInfo, _warn));
		_unListInfo.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 10.0)
		};
		DockPanel.SetDock(_btnUnBack, Dock.Left);
		dockPanel.Children.Add(_btnUnBack);
		dockPanel.Children.Add(stackPanel3);
		Border element = new Border
		{
			Child = _unHost,
			BorderBrush = _line,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			ClipToBounds = true
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Visibility = Visibility.Collapsed
		};
		DockPanel.SetDock(dockPanel, Dock.Top);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(element);
		_unPage = dockPanel2;
		FillUninstallList();
	}

	private void ShowUninstall(bool on)
	{
		if (on || !_unHost.IsRunning)
		{
			_toolsScroll.Visibility = (on ? Visibility.Collapsed : Visibility.Visible);
			_unPage.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
			if (on && _unHost.Step != WizardStep.Run)
			{
				_unHost.GoTo(WizardStep.Pick);
				FillUninstallList();
			}
		}
	}

	private IReadOnlyList<PickCardItem> UninstallItems()
	{
		if (_uninstaller == null || _inventory == null)
		{
			return Array.Empty<PickCardItem>();
		}
		ImageSource icon = BadgeImage("\ue74d", "#EF4444", "#B91C1C");
		return _inventory.Products.Select((OfficeInstalledProduct p) => new PickCardItem
		{
			Id = $"{p.DisplayName}|{p.Version}|{p.Platform}|{p.Source}",
			Title = p.DisplayName,
			Tag = p,
			Icon = icon,
			Sub = string.Join(" · ", new string[3]
			{
				p.Version,
				p.Platform,
				SourceText(p.Source)
			}.Where((string x) => x.Length > 0)),
			Badge = (p.LooksBroken ? L("Hỏng / cài dở", "Broken / incomplete") : "")
		}).ToList();
	}

	private void FillUninstallList()
	{
		if (_unHost == null)
		{
			return;
		}
		OfficeInventory inventory = _inventory;
		List<string> list = new List<string>();
		if (_uninstaller == null)
		{
			list.Add(NotReadyText());
		}
		else if (inventory == null)
		{
			list.Add(L("Đang đọc Office trên máy…", "Reading Office on this PC…"));
		}
		else
		{
			if (inventory.Error.Length > 0)
			{
				list.Add(L("Lỗi khi đọc: " + inventory.Error, "Read error: " + inventory.Error));
			}
			if (inventory.Products.Count == 0)
			{
				list.Add(L("Không tìm thấy Microsoft Office trên máy.", "No Microsoft Office found on this PC."));
			}
			if (inventory.RunningApps.Count > 0)
			{
				list.Add(L("Office đang mở: " + string.Join(", ", inventory.RunningApps) + ". Hãy lưu và đóng trước khi gỡ.", "Office is running: " + string.Join(", ", inventory.RunningApps) + ". Save your work and close it before removing."));
			}
		}
		_unListInfo.Text = string.Join("\n", list);
		_unListInfo.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_deepPst.Text = ((inventory != null && inventory.PstFilesFound) ? L("Máy này có tệp dữ liệu Outlook (.pst / .ost) trong hồ sơ người dùng — hãy sao lưu trước.", "This PC has Outlook data files (.pst / .ost) in the user profile — back them up first.") : "");
		_deepPst.Visibility = ((_deepPst.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		if (_unHost.IsRunning)
		{
			return;
		}
		IReadOnlyList<PickCardItem> readOnlyList = UninstallItems();
		foreach (PickCardItem item in readOnlyList)
		{
			item.Selected = _unHost.State.Selected.Contains(item.Id);
		}
		_unHost.SetItems(readOnlyList);
		if (_unHost.Step == WizardStep.Review)
		{
			_unHost.GoTo(WizardStep.Review);
		}
		if (readOnlyList.Count == 0)
		{
			_unHost.Cards.ShowEmpty(empty: true, (list.Count > 0) ? list[0] : L("Không tìm thấy Microsoft Office trên máy.", "No Microsoft Office found on this PC."), showClear: false);
		}
	}

	private void BuildUnReview(ReviewPage page, IReadOnlyList<PickCardItem> picked)
	{
		_unPicked = picked.ToList();
		_deepConfirm.IsChecked = false;
		page.OptionsHost.Content = _unOptions;
		page.TermsHost.Content = Text(L("Chỉ gỡ bằng phương thức chính thức trong kế hoạch bên trên. Tài liệu, email, OneDrive không bị xóa.", "Removes only with the official methods in the plan above. Documents, email and OneDrive are not deleted."), _sub, 12.5, new Thickness(0.0, 0.0, 0.0, 8.0));
		PaintUnPlan();
	}

	private void PaintUnPlan()
	{
		_planList.Children.Clear();
		List<OfficeInstalledProduct> list = _unPicked.Select((PickCardItem p) => (OfficeInstalledProduct)p.Tag).ToList();
		OfficeUninstallMode unMode = UnMode;
		IReadOnlyList<OfficeUninstallPlanItem> readOnlyList = Array.Empty<OfficeUninstallPlanItem>();
		if (_uninstaller != null && list.Count > 0)
		{
			try
			{
				readOnlyList = _uninstaller.Plan(unMode, list);
			}
			catch (Exception ex)
			{
				Diag.Log("Office", "Error", "Uninstall.Plan", ex);
			}
		}
		_planList.Children.Add(Text((unMode == OfficeUninstallMode.DeepOfficial) ? L("Chế độ: B. Gỡ sạch toàn bộ Office (tự động)", "Mode: B. Remove all of Office (automatic)") : L("Chế độ: A. Gỡ thông thường", "Mode: A. Standard uninstall"), _fg, 13.0, new Thickness(0.0, 0.0, 0.0, 6.0), FontWeights.SemiBold));
		foreach (OfficeUninstallPlanItem item in readOnlyList)
		{
			string text = item.Product?.DisplayName ?? "";
			_planList.Children.Add(Text("• " + text + "   —   " + MethodText(item.Method), _fg, 13.0, new Thickness(0.0, 4.0, 0.0, 0.0), FontWeights.SemiBold));
			string text2 = Pick(item.ExplainVi, item.ExplainEn);
			if (text2.Length > 0)
			{
				_planList.Children.Add(Text(text2, _sub, 12.5, new Thickness(14.0, 2.0, 0.0, 0.0)));
			}
		}
		_unPlan = readOnlyList;
		_unRunnable = readOnlyList.Any((OfficeUninstallPlanItem i) => i.Method != OfficeUninstallMethod.NotSupported);
		if (!_unRunnable)
		{
			_planList.Children.Add(Text(L("Không lập được kế hoạch gỡ cho các mục đã chọn.", "Could not build a removal plan for the selected items."), _warn, 13.0, new Thickness(0.0, 6.0, 0.0, 0.0)));
		}
		PaintUnReview();
	}

	private void PaintUnReview()
	{
		bool flag = UnMode == OfficeUninstallMode.DeepOfficial;
		_deepWarn.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		_unHost?.Review.Paint(_unRunnable && (!flag || _deepConfirm.IsChecked == true));
	}

	private async Task RunUninstallAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
	{
		OfficeUninstallMode unMode = UnMode;
		OfficeUninstallRequest req = new OfficeUninstallRequest
		{
			Mode = unMode,
			Products = picked.Select((PickCardItem pickCardItem) => (OfficeInstalledProduct)pickCardItem.Tag).ToList(),
			DeepConfirmed = (unMode == OfficeUninstallMode.DeepOfficial && _deepConfirm.IsChecked == true),
			WorkDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CA05", "OfficeRemove"),
			UserConfirmed = true
		};
		if (_step == OfficeWizardStep.Running || _langBusy || OfficeDeployService.IsOfficeBusy)
		{
			foreach (PickCardItem item in picked)
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Failed, L("Đang có thao tác Office khác chạy — chờ xong rồi thử lại.", "Another Office operation is running — wait until it finishes, then try again.")));
			}
			return;
		}
		if (_uninstaller == null || !_unRunnable || (unMode == OfficeUninstallMode.DeepOfficial && !req.DeepConfirmed))
		{
			foreach (PickCardItem item2 in picked)
			{
				progress.Report(new WizardItemState(item2.Id, WizardItemKind.Skipped, L("Chưa đủ xác nhận, chưa gỡ gì.", "Not confirmed, nothing removed.")));
			}
			return;
		}
		_unProgress = progress;
		_unPicked = picked.ToList();
		LockTabs(locked: true);
		_btnUnBack.IsEnabled = false;
		PaintTools();
		_unStage = OfficeUninstallStage.CheckOffice;
		_unStart = (_unStageStart = DateTime.Now);
		_unDetail = "";
		_unShown = 0.0;
		_unMeasured = 0.0;
		_unBaseBytes = -1L;
		_unTailStart = null;
		Task.Run((Func<long>)OfficeFilesBytes).ContinueWith((Task<long> t) => _unBaseBytes = t.Result, TaskScheduler.FromCurrentSynchronizationContext());
		if (_unTimer == null)
		{
			_unTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
		}
		_unTimer.Tick -= OnUnTick;
		_unTimer.Tick += OnUnTick;
		_unTimer.Start();
		TickUn();
		_status.Foreground = _sub;
		_status.Text = L("Đang gỡ… cửa sổ vẫn dùng được, có thể bấm Dừng tất cả.", "Uninstalling… the window stays usable; you can press Stop all.");
		Progress<OfficeUninstallProgress> p = new Progress<OfficeUninstallProgress>((OfficeUninstallProgress x) =>
		{
			if (Array.IndexOf(UnStages, x.Stage) >= 0 && x.Stage != _unStage)
			{
				_unStage = x.Stage;
				_unStageStart = DateTime.Now;
			}
			string text = Pick(x.DetailVi, x.DetailEn);
			if (text.Length > 0)
			{
				_unDetail = text;
			}
			TickUn();
		});
		OfficeUninstallResult r;
		try
		{
			r = await Task.Run(() => _uninstaller.RunAsync(req, p, ct));
		}
		catch (OperationCanceledException)
		{
			r = new OfficeUninstallResult
			{
				Error = OfficeErrorCode.Cancelled
			};
		}
		catch (Exception ex2)
		{
			Diag.Log("Office", "Error", "Uninstall.RunAsync", ex2);
			r = new OfficeUninstallResult
			{
				Error = OfficeErrorCode.Unknown,
				TechLog = ex2.ToString()
			};
		}
		finally
		{
			_unTimer?.Stop();
			_unProgress = null;
		}
		ReportUnResult(r, picked, progress);
	}

	private void ReportUnResult(OfficeUninstallResult r, IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress)
	{
		bool flag = r.Error != OfficeErrorCode.None;
		bool flag2 = r.Error == OfficeErrorCode.Cancelled;
		List<string> list = new List<string>();
		if (r.LeftoversRemoved > 0)
		{
			list.Add(L($"đã dọn {r.LeftoversRemoved} mục còn sót (thư mục, shortcut vào Thùng rác)", $"cleaned {r.LeftoversRemoved} leftover items (folders, shortcuts in the Recycle Bin)"));
		}
		if (r.LeftoversFailed.Count > 0)
		{
			list.Add(L($"không dọn được {r.LeftoversFailed.Count} mục (khởi động lại máy rồi gỡ lại để dọn nốt)", $"could not clean {r.LeftoversFailed.Count} items (restart the PC and run removal again)"));
		}
		if (r.RebootRequired)
		{
			list.Add(L("cần khởi động lại máy để hoàn tất", "restart the PC to finish"));
		}
		int? exitCode = r.ExitCode;
		if (exitCode.HasValue)
		{
			int valueOrDefault = exitCode.GetValueOrDefault();
			list.Add(L($"mã thoát {valueOrDefault}", $"exit code {valueOrDefault}"));
		}
		string text = ((list.Count > 0) ? (" · " + string.Join(" · ", list)) : "");
		string text2 = "";
		string detail = "";
		if (flag)
		{
			OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(r.Error);
			text2 = L("[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleVi, "[" + officeErrorInfo.Id + "] " + officeErrorInfo.TitleEn);
			string text3 = Pick(officeErrorInfo.CauseVi, officeErrorInfo.CauseEn);
			string text4 = Pick(officeErrorInfo.FixVi, officeErrorInfo.FixEn);
			detail = string.Join("\n", new string[2]
			{
				(text3.Length > 0) ? L("Nguyên nhân: " + text3, "Cause: " + text3) : "",
				(text4.Length > 0) ? L("Cách sửa: " + text4, "How to fix: " + text4) : ""
			}.Where((string s) => s.Length > 0));
		}
		foreach (PickCardItem item in picked)
		{
			OfficeInstalledProduct prod = (OfficeInstalledProduct)item.Tag;
			OfficeUninstallRow officeUninstallRow = OfficeUninstallLogic.RowOutcome(prod, r, _unPlan.Any((OfficeUninstallPlanItem i) => i.Product == prod && i.Method == OfficeUninstallMethod.NotSupported));
			bool flag3 = officeUninstallRow == OfficeUninstallRow.StillPresent;
			if (officeUninstallRow == OfficeUninstallRow.NotSupported)
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Failed, L("Chưa gỡ: không có phương thức gỡ chính thức cho mục này", "Not removed: no official removal method for this item"), L("Chọn chế độ B. Gỡ sạch, hoặc gỡ mục này trong Cài đặt của Windows.", "Choose mode B. Remove all, or uninstall this item in Windows Settings.")));
			}
			else if (flag2)
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Stopped, L("Đã dừng", "Stopped") + text, detail));
			}
			else if (flag)
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Failed, text2 + text, detail));
			}
			else if (flag3 || !r.ToolFinished)
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Failed, (flag3 ? L("Đọc lại máy: vẫn còn trên máy", "Re-checked this PC: still present") : L("Công cụ gỡ chưa chạy xong", "The removal tool did not finish")) + text, L("Khởi động lại máy rồi thử gỡ lại; vẫn còn thì chọn chế độ B. Gỡ sạch.", "Restart the PC and try again; if it is still there, choose mode B. Remove all.")));
			}
			else
			{
				progress.Report(new WizardItemState(item.Id, WizardItemKind.Done, L("Đã gỡ", "Removed") + text));
			}
		}
		if (!flag)
		{
			_unFinished = true;
			MarkFlow(1);
		}
		TextBlock status = _status;
		string text5;
		if (flag2)
		{
			text5 = L("Đã hủy gỡ cài đặt.", "Uninstall cancelled.");
		}
		else
		{
			text5 = (flag ? L("Gỡ chưa hoàn tất — xem kết quả bên trên.", "Uninstall not completed — see the result above.") : L("Đã gỡ xong Office.", "Office has been removed."));
		}
		status.Text = text5;
		_status.Foreground = (flag ? _warn : _ok);
	}

	private void OnUnTick(object sender, EventArgs e)
	{
		if (_unStage == OfficeUninstallStage.Uninstalling && _unBaseBytes > 0 && !_unMeasuring && (DateTime.Now - _unStart).Seconds % 3 == 0)
		{
			_unMeasuring = true;
			Task.Run((Func<long>)OfficeFilesBytes).ContinueWith((Task<long> t) =>
			{
				_unMeasuring = false;
				_unMeasured = Math.Max(_unMeasured, Math.Clamp(1.0 - (double)t.Result / (double)_unBaseBytes, 0.0, 1.0));
			}, TaskScheduler.FromCurrentSynchronizationContext());
		}
		TickUn();
	}

	private void TickUn()
	{
		if (_unProgress == null)
		{
			return;
		}
		double stageSec = (DateTime.Now - _unStageStart).TotalSeconds;
		bool estimate = false;
		bool flag = _unStage == OfficeUninstallStage.Uninstalling && _unMeasured >= 0.97;
		if (flag && !_unTailStart.HasValue)
		{
			_unTailStart = DateTime.Now;
		}
		DateTime? unTailStart = _unTailStart;
		double num;
		if (unTailStart.HasValue)
		{
			DateTime valueOrDefault = unTailStart.GetValueOrDefault();
			num = (DateTime.Now - valueOrDefault).TotalSeconds;
		}
		else
		{
			num = 0.0;
		}
		double num2 = num;
		double val = _unStage switch
		{
			OfficeUninstallStage.CheckOffice => 2.0, 
			OfficeUninstallStage.CheckRunningApps => 5.0, 
			OfficeUninstallStage.PrepareTool => 6.0 + 9.0 * creep(30.0), 
			OfficeUninstallStage.Uninstalling => (!flag) ? (15.0 + 80.0 * ((_unMeasured > 0.0) ? _unMeasured : Est())) : (15.0 + 80.0 * _unMeasured + 1.8 * (1.0 - Math.Exp((0.0 - num2) / 300.0))), 
			OfficeUninstallStage.CheckLeftovers => 96.0, 
			OfficeUninstallStage.Done => 100.0, 
			_ => _unShown, 
		};
		if (_unStage == OfficeUninstallStage.Uninstalling)
		{
			val = Math.Min(val, 95.9);
		}
		_unShown = Math.Max(_unShown, Math.Min(val, 99.0));
		int num3 = (int)(DateTime.Now - _unStart).TotalSeconds;
		int value = (int)_unShown;
		int num4;
		string text;
		if (num3 >= 1200)
		{
			num4 = ((_unStage == OfficeUninstallStage.Uninstalling) ? 1 : 0);
			if (num4 != 0)
			{
				text = " · vẫn đang chạy, đừng tắt máy hoặc đóng cửa sổ";
				goto IL_0252;
			}
		}
		else
		{
			num4 = 0;
		}
		text = "";
		goto IL_0252;
		IL_0252:
		string value2 = text;
		string value3 = ((num4 != 0) ? " · still running, do not shut down or close this window" : "");
		string value4;
		if (flag)
		{
			value4 = L("Đang dọn dẹp cuối (dịch vụ, registry)…", "Finishing cleanup (services, registry)…");
		}
		else
		{
			value4 = ((_unDetail.Length > 0) ? _unDetail : UnStageName(_unStage));
		}
		string text2 = (estimate ? L($"{value4} · khoảng {value} % · đã chạy {num3 / 60} phút {num3 % 60} giây{value2}", $"{value4} · about {value} % · running for {num3 / 60} min {num3 % 60} s{value3}") : L($"{value4} · {value} % · đã chạy {num3 / 60} phút {num3 % 60} giây{value2}", $"{value4} · {value} % · running for {num3 / 60} min {num3 % 60} s{value3}"));
		foreach (PickCardItem item in _unPicked)
		{
			_unProgress.Report(new WizardItemState(item.Id, WizardItemKind.Running, text2, "", _unShown));
		}
		double Est()
		{
			estimate = true;
			return 0.9 * creep(240.0);
		}
		double creep(double tau)
		{
			return 1.0 - Math.Exp((0.0 - stageSec) / tau);
		}
	}

	private static long OfficeFilesBytes()
	{
		long num = 0L;
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		foreach (string item in new Environment.SpecialFolder[2]
		{
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86
		}.Select((Environment.SpecialFolder f) => System.IO.Path.Combine(Environment.GetFolderPath(f), "Microsoft Office")).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				if (!Directory.Exists(item))
				{
					continue;
				}
				foreach (FileInfo item2 in new DirectoryInfo(item).EnumerateFiles("*", enumerationOptions))
				{
					num += item2.Length;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeUninstall.Size", ex);
			}
		}
		return num;
	}

	private static string UnStageName(OfficeUninstallStage s)
	{
		return s switch
		{
			OfficeUninstallStage.CheckOffice => L("Kiểm tra Office", "Check Office"), 
			OfficeUninstallStage.CheckRunningApps => L("Kiểm tra ứng dụng đang mở", "Check running apps"), 
			OfficeUninstallStage.PrepareTool => L("Chuẩn bị công cụ gỡ", "Prepare removal tool"), 
			OfficeUninstallStage.Uninstalling => L("Đang gỡ", "Uninstalling"), 
			OfficeUninstallStage.CheckLeftovers => L("Kiểm tra phần còn sót", "Check leftovers"), 
			_ => L("Hoàn tất", "Done"), 
		};
	}

	private static string MethodText(OfficeUninstallMethod m)
	{
		return m switch
		{
			OfficeUninstallMethod.OdtRemove => L("tự gỡ bằng công cụ của Microsoft", "automatic removal with Microsoft's tool"), 
			OfficeUninstallMethod.RegisteredUninstaller => L("bộ gỡ do bộ cài đăng ký với Windows", "uninstaller registered with Windows"), 
			OfficeUninstallMethod.StoreUninstall => L("gỡ ứng dụng Microsoft Store", "uninstall the Microsoft Store app"), 
			OfficeUninstallMethod.MicrosoftTroubleshooter => L("công cụ gỡ của Microsoft", "Microsoft's removal tool"), 
			OfficeUninstallMethod.OpenOfficialGuide => L("mở hướng dẫn chính thức để bạn tự làm", "open the official guide for you to follow"), 
			_ => L("CA05 không gỡ được mục này", "CA05 cannot remove this item"), 
		};
	}
}
