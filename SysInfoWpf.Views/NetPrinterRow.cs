using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class NetPrinterRow : INotifyPropertyChanged
{
	public enum RowState
	{
		New,
		Installed,
		Installing,
		Done,
		Failed,
		NeedDriver
	}

	private static readonly Brush GreenBrush = Frozen(22, 163, 74);

	private static readonly Brush RedBrush = Frozen(220, 38, 38);

	private static readonly Brush AmberBrush = Frozen(217, 119, 6);

	private static readonly Brush GrayBrush = Frozen(148, 163, 184);

	private static readonly Brush AccentBrush = Frozen(59, 130, 246);

	private PrinterNetScanLogic.DriverPlan _plan;

	private bool _isChecked;

	private RowState _state;

	private string _statusText = "";

	private string _installedQueue = "";

	public PrinterNetScanner.FoundPrinter Found { get; }

	public PrinterNetScanLogic.DriverPlan Plan
	{
		get
		{
			return _plan;
		}
		set
		{
			_plan = value;
			Notify("Plan");
			Notify("DriverText");
			Notify("SearchDriverVisibility");
		}
	}

	public PrinterNetScanLogic.ExistingQueue ExistingQueue { get; set; }

	public bool IsChecked
	{
		get
		{
			return _isChecked;
		}
		set
		{
			if (_isChecked != value)
			{
				_isChecked = value;
				Notify("IsChecked");
			}
		}
	}

	public RowState State
	{
		get
		{
			return _state;
		}
		set
		{
			_state = value;
			Notify("State");
			Notify("StatusBrush");
			Notify("SearchDriverVisibility");
			Notify("CanCheck");
		}
	}

	public string StatusText
	{
		get
		{
			return _statusText;
		}
		set
		{
			_statusText = value ?? "";
			Notify("StatusText");
		}
	}

	public string InstalledQueue
	{
		get
		{
			return _installedQueue;
		}
		set
		{
			_installedQueue = value ?? "";
		}
	}

	public string Ip => Found.Ip;

	public string Manufacturer
	{
		get
		{
			if (!string.IsNullOrEmpty(Found.Manufacturer))
			{
				return Found.Manufacturer;
			}
			return "?";
		}
	}

	public string Model
	{
		get
		{
			if (!string.IsNullOrEmpty(Found.Model))
			{
				return Found.Model;
			}
			return L("(không đọc được model)", "(model not readable)");
		}
	}

	public string PortsText => PrinterNetScanLogic.PortsLabel(Found.Raw9100, Found.Ipp631, Found.Lpd515, Found.Wsd, Found.Mdns);

	public string PortsTip => L("Giao thức sẽ dùng: ", "Protocol to use: ") + PrinterNetScanLogic.ProtocolLabel(PrinterNetScanLogic.ChooseProtocol(Found.Raw9100, Found.Ipp631, Found.Lpd515)) + "\n" + L("Nhận dạng qua: ", "Identified via: ") + Found.IdentitySource + (string.IsNullOrEmpty(Found.Serial) ? "" : ("\n" + L("Số serial: ", "Serial number: ") + Found.Serial));

	public string DriverText => Plan?.Label ?? "";

	public string DisplayName => ((Manufacturer == "?") ? "" : (Manufacturer + " ")) + Model + " (" + Ip + ")";

	public bool CanCheck
	{
		get
		{
			if (State != RowState.Installed && State != RowState.Installing)
			{
				return State != RowState.Done;
			}
			return false;
		}
	}

	public Brush StatusBrush => State switch
	{
		RowState.Installed => GrayBrush, 
		RowState.Installing => AccentBrush, 
		RowState.Done => GreenBrush, 
		RowState.Failed => RedBrush, 
		RowState.NeedDriver => AmberBrush, 
		_ => AccentBrush, 
	};

	public Visibility SearchDriverVisibility
	{
		get
		{
			if (State != RowState.NeedDriver && State != RowState.Failed)
			{
				if (State != RowState.New)
				{
					goto IL_0048;
				}
				PrinterNetScanLogic.DriverPlan plan = Plan;
				if (plan == null || plan.Kind != PrinterNetScanLogic.DriverPlanKind.NeedVendor)
				{
					PrinterNetScanLogic.DriverPlan plan2 = Plan;
					if (plan2 == null || plan2.Kind != PrinterNetScanLogic.DriverPlanKind.WsdPair)
					{
						goto IL_0048;
					}
				}
			}
			return Visibility.Visible;
			IL_0048:
			return Visibility.Collapsed;
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	private static Brush Frozen(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public NetPrinterRow(PrinterNetScanner.FoundPrinter f)
	{
		Found = f;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public override string ToString()
	{
		return DisplayName;
	}

	private void Notify(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
