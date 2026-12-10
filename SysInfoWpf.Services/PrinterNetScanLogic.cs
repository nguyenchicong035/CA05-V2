using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class PrinterNetScanLogic
{
	public enum NetPrinterProtocol
	{
		None,
		Raw,
		Lpr,
		Ipp
	}

	private sealed class Brand
	{
		public string Name;

		public string DriverPrefix;

		public Regex Match;

		public Regex ModelHint;

		public string[] Prefixes;

		public bool PrinterOnly;
	}

	public sealed class IdentityInput
	{
		public string SysDescr = "";

		public string SysObjectId = "";

		public string SysName = "";

		public string HrDeviceDescr = "";

		public string HrDeviceType = "";

		public string PrtGeneralPrinterName = "";

		public string PrtSerial = "";

		public bool HasPrinterMib;

		public string IppMakeModel = "";

		public string IppDeviceId = "";

		public string MdnsTy = "";

		public string MdnsUsbMfg = "";

		public string MdnsUsbMdl = "";

		public string WsdManufacturer = "";

		public string WsdModel = "";

		public bool AnnouncedAsPrinter;
	}

	public sealed class Identity
	{
		public string Manufacturer = "";

		public string Model = "";

		public string Serial = "";

		public string Source = "";

		public bool LooksLikePrinter;

		public bool LooksLikeNonPrinter;
	}

	public enum DriverPlanKind
	{
		Installed,
		TryStore,
		IppClass,
		NeedVendor,
		WsdPair
	}

	public sealed class DriverPlan
	{
		public DriverPlanKind Kind;

		public List<string> InstalledMatches = new List<string>();

		public List<string> TryNames = new List<string>();

		public bool IppFallback;

		public bool WsdFallback;

		public bool WuBlocked;

		public string Label = "";

		public bool Recommended
		{
			get
			{
				if (Kind != DriverPlanKind.NeedVendor)
				{
					if (Kind == DriverPlanKind.WsdPair)
					{
						return !WuBlocked;
					}
					return true;
				}
				return false;
			}
		}
	}

	public sealed class ExistingQueue
	{
		public string Name = "";

		public string PortName = "";

		public string PortHost = "";

		public string DriverName = "";

		public bool IsWsd;
	}

	public sealed class MdnsInfo
	{
		public Dictionary<string, string> Txt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<string> IPv4 = new List<string>();

		public List<string> PtrTargets = new List<string>();

		public bool IsResponse;
	}

	public sealed class WsdMatch
	{
		public string EndpointAddress = "";

		public string Types = "";

		public List<string> XAddrs = new List<string>();

		public bool IsPrinter => Types.IndexOf("print", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	public enum WsdWaitOutcome
	{
		Continue,
		QueueReady,
		NoDriver,
		Timeout
	}

	public const int PortRaw = 9100;

	public const int PortIpp = 631;

	public const int PortLpd = 515;

	public static readonly int[] ScanPorts = new int[3] { 9100, 631, 515 };

	public const string IppClassDriver = "Microsoft IPP Class Driver";

	public const string DefaultIppPath = "/ipp/print";

	public const string DefaultLprQueue = "lp";

	private static readonly string[] VirtualAdapterWords = new string[36]
	{
		"virtual", "vmware", "virtualbox", "hyper-v", "vethernet", "vpn", "tap-", "tap adapter", "wintun", "wireguard",
		"zerotier", "tailscale", "hamachi", "openvpn", "fortinet", "forticlient", "anyconnect", "globalprotect", "pangp", "loopback",
		"npcap", "bluetooth", "wsl", "docker", "radmin", "softether", "nordlynx", "teredo", "isatap", "pseudo",
		"tunnel", "ppp adapter", "wan miniport", "kernel debug", "sstp", "l2tp"
	};

	private static readonly Brand[] Brands = new Brand[29]
	{
		new Brand
		{
			Name = "FUJIFILM",
			DriverPrefix = "FUJIFILM",
			Match = Rx("\\bfujifilm\\b"),
			ModelHint = Rx("\\bApeos"),
			Prefixes = new string[2] { "FUJIFILM Business Innovation", "FUJIFILM" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Fuji Xerox",
			DriverPrefix = "FX",
			Match = Rx("\\bfuji\\s*xerox\\b"),
			ModelHint = Rx("\\bDocu(Print|Centre)\\b"),
			Prefixes = new string[3] { "FUJI XEROX", "Fuji Xerox", "FX" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Xerox",
			DriverPrefix = "Xerox",
			Match = Rx("\\bxerox\\b"),
			ModelHint = Rx("\\b(WorkCentre|VersaLink|AltaLink|Phaser|PrimeLink|ColorQube)\\b"),
			Prefixes = new string[1] { "Xerox" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "HP",
			DriverPrefix = "HP",
			Match = Rx("\\b(hp|hewlett[\\s-]?packard)\\b"),
			ModelHint = Rx("\\b(LaserJet|DeskJet|OfficeJet|PageWide|DesignJet|Smart\\s*Tank|Ink\\s*Tank|JetDirect|ENVY|Neverstop)\\b"),
			Prefixes = new string[3] { "Hewlett-Packard", "Hewlett Packard", "HP" }
		},
		new Brand
		{
			Name = "Canon",
			DriverPrefix = "Canon",
			Match = Rx("\\bcanon\\b"),
			ModelHint = Rx("\\b(imageRUNNER|iR-ADV|i-SENSYS|imageCLASS|PIXMA|MAXIFY|imagePROGRAF|LBP\\d)"),
			Prefixes = new string[1] { "Canon" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Epson",
			DriverPrefix = "EPSON",
			Match = Rx("\\b(seiko\\s*)?epson\\b"),
			ModelHint = Rx("\\b(EcoTank|WorkForce|SureColor)\\b"),
			Prefixes = new string[2] { "SEIKO EPSON", "EPSON" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Brother",
			DriverPrefix = "Brother",
			Match = Rx("\\bbrother\\b"),
			ModelHint = Rx("\\b(MFC|DCP|HL)-[A-Z]?\\d"),
			Prefixes = new string[1] { "Brother" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Ricoh",
			DriverPrefix = "RICOH",
			Match = Rx("\\b(ricoh|aficio|nashuatec)\\b"),
			ModelHint = Rx("\\bAficio\\b"),
			Prefixes = new string[3] { "RICOH", "Ricoh", "Aficio" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Gestetner",
			DriverPrefix = "Gestetner",
			Match = Rx("\\bgestetner\\b"),
			Prefixes = new string[1] { "Gestetner" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Lanier",
			DriverPrefix = "LANIER",
			Match = Rx("\\blanier\\b"),
			Prefixes = new string[2] { "LANIER", "Lanier" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Savin",
			DriverPrefix = "SAVIN",
			Match = Rx("\\bsavin\\b"),
			Prefixes = new string[2] { "SAVIN", "Savin" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Kyocera",
			DriverPrefix = "Kyocera",
			Match = Rx("\\bkyocera\\b"),
			ModelHint = Rx("\\b(ECOSYS|TASKalfa|FS-\\d)"),
			Prefixes = new string[5] { "KYOCERA Document Solutions", "Kyocera Mita", "KYOCERA MITA", "KYOCERA", "Kyocera" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Konica Minolta",
			DriverPrefix = "KONICA MINOLTA",
			Match = Rx("\\b(konica\\s*minolta|konica|minolta)\\b"),
			ModelHint = Rx("\\bbizhub\\b"),
			Prefixes = new string[4] { "KONICA MINOLTA", "Konica Minolta", "KONICA", "MINOLTA" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Samsung",
			DriverPrefix = "Samsung",
			Match = Rx("\\bsamsung\\b"),
			ModelHint = Rx("\\b(ML|SCX|CLP|CLX)-\\d"),
			Prefixes = new string[2] { "Samsung", "SAMSUNG" }
		},
		new Brand
		{
			Name = "Lexmark",
			DriverPrefix = "Lexmark",
			Match = Rx("\\blexmark\\b"),
			Prefixes = new string[1] { "Lexmark" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Sharp",
			DriverPrefix = "SHARP",
			Match = Rx("\\bsharp\\b"),
			Prefixes = new string[2] { "SHARP", "Sharp" }
		},
		new Brand
		{
			Name = "Toshiba",
			DriverPrefix = "TOSHIBA",
			Match = Rx("\\btoshiba\\b"),
			ModelHint = Rx("\\be-STUDIO"),
			Prefixes = new string[3] { "TOSHIBA TEC", "TOSHIBA", "Toshiba" }
		},
		new Brand
		{
			Name = "OKI",
			DriverPrefix = "OKI",
			Match = Rx("\\b(oki\\s*data|okidata|oki)\\b"),
			Prefixes = new string[3] { "OKI DATA", "OKIDATA", "OKI" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Pantum",
			DriverPrefix = "Pantum",
			Match = Rx("\\bpantum\\b"),
			Prefixes = new string[2] { "Pantum", "PANTUM" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Sindoh",
			DriverPrefix = "Sindoh",
			Match = Rx("\\bsindoh\\b"),
			Prefixes = new string[2] { "Sindoh", "SINDOH" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Dell",
			DriverPrefix = "Dell",
			Match = Rx("\\bdell\\b"),
			Prefixes = new string[1] { "Dell" }
		},
		new Brand
		{
			Name = "Lenovo",
			DriverPrefix = "Lenovo",
			Match = Rx("\\blenovo\\b"),
			Prefixes = new string[1] { "Lenovo" }
		},
		new Brand
		{
			Name = "Panasonic",
			DriverPrefix = "Panasonic",
			Match = Rx("\\bpanasonic\\b"),
			Prefixes = new string[1] { "Panasonic" }
		},
		new Brand
		{
			Name = "Olivetti",
			DriverPrefix = "Olivetti",
			Match = Rx("\\bolivetti\\b"),
			Prefixes = new string[1] { "Olivetti" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Utax",
			DriverPrefix = "UTAX",
			Match = Rx("\\butax\\b"),
			Prefixes = new string[2] { "UTAX", "Utax" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Triumph-Adler",
			DriverPrefix = "TA",
			Match = Rx("\\btriumph[\\s-]?adler\\b"),
			Prefixes = new string[2] { "Triumph-Adler", "TA Triumph-Adler" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Riso",
			DriverPrefix = "RISO",
			Match = Rx("\\briso\\b"),
			Prefixes = new string[2] { "RISO", "Riso" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Zebra",
			DriverPrefix = "ZDesigner",
			Match = Rx("\\bzebra\\b"),
			Prefixes = new string[2] { "Zebra", "ZDesigner" },
			PrinterOnly = true
		},
		new Brand
		{
			Name = "Fujitsu",
			DriverPrefix = "Fujitsu",
			Match = Rx("\\bfujitsu\\b"),
			Prefixes = new string[2] { "Fujitsu", "FUJITSU" }
		}
	};

	private static readonly Dictionary<string, string> EnterpriseBrand = new Dictionary<string, string>
	{
		{ "11", "HP" },
		{ "1602", "Canon" },
		{ "1248", "Epson" },
		{ "2435", "Brother" },
		{ "367", "Ricoh" },
		{ "1347", "Kyocera" },
		{ "253", "Xerox" },
		{ "297", "Fuji Xerox" },
		{ "236", "Samsung" },
		{ "641", "Lexmark" },
		{ "18334", "Konica Minolta" },
		{ "2385", "Sharp" },
		{ "1129", "Toshiba" },
		{ "2001", "OKI" },
		{ "674", "Dell" },
		{ "10642", "Zebra" }
	};

	private static readonly Regex GenericModelRx = Rx("^(printer|network printer|print server|printing system|laser printer|mfp|scanner|unknown|none|n/?a|generic.*)$|multi-environment|print\\s*server|printing system|built-in|network (printer|scanner|facsimile)|\\bjetdirect\\b|^nc-\\d|ethernet");

	private static readonly Regex TrailingNoiseRx = Rx("(\\s+(series|printer|mfp series|pcl\\s*-?\\s*6|pcl\\s*5[ce]?|pcl\\s*xl|postscript|ps3?|kx|ufr\\s*ii(\\s*lt)?|xps|class driver|v\\d+(\\.\\d+)+|\\d+(\\.\\d+){1,3}|firmware.*|ver\\.?\\s*\\S+|version\\s*\\S+))+$");

	public const string HrDevicePrinterOid = "1.3.6.1.2.1.25.3.1.5";

	private static readonly Regex PrinterWordsRx = Rx("\\b(printer|print|laserjet|deskjet|officejet|pagewide|designjet|jetdirect|mfp|ecosys|taskalfa|imagerunner|ir-adv|i-sensys|imageclass|pixma|maxify|ecotank|workforce|bizhub|workcentre|versalink|altalink|phaser|docuprint|docucentre|apeos|e-studio|aficio|(mfc|dcp|hl)-[a-z]?\\d|(ml|scx|clp|clx)-\\d|lbp\\d|copier|multifunction|laser|inkjet|tank)\\b");

	private static readonly Regex NonPrinterWordsRx = Rx("\\b(linux|windows|router|routeros|mikrotik|switch|synology|qnap|diskstation|nas|camera|ipcam|nvr|dvr|hikvision|dahua|ubiquiti|unifi|access point|openwrt|dd-wrt|esxi|vmware|android|darwin|freebsd|cisco ios|tp-link|zyxel|ups|smart-ups|television|smart tv|chromecast|playstation|xbox)\\b");

	private static readonly Regex GenericDriverRx = Rx("^(microsoft |generic|remote desktop|send to|onenote|fax|adobe pdf|pdf|xps|universal print class)");

	public const string WsdPairLabel = "Windows Update (ghép WSD)";

	public const string WuBlockedQuestion = "Đang bật chặn driver từ Windows Update trong CA05 — tạm mở để cài máy in?";

	public static readonly string[] IppRequestedAttributes = new string[4] { "printer-make-and-model", "printer-device-id", "printer-info", "printer-name" };

	public const string MdnsIppService = "_ipp._tcp.local";

	public const string WsdMulticast = "239.255.255.250";

	public const int WsdPort = 3702;

	public const string WsdAepProtocolId = "{782232aa-a2f9-4993-971b-aedc551346b0}";

	public static bool TryParseIPv4(string s, out uint value)
	{
		value = 0u;
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		string[] array = s.Trim().Split('.');
		if (array.Length != 4)
		{
			return false;
		}
		uint num = 0u;
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (text.Length == 0 || text.Length > 3 || !text.All((char c) => c >= '0' && c <= '9'))
			{
				return false;
			}
			if (text.Length > 1 && text[0] == '0')
			{
				return false;
			}
			int num2 = int.Parse(text, CultureInfo.InvariantCulture);
			if (num2 > 255)
			{
				return false;
			}
			num = (num << 8) | (uint)num2;
		}
		value = num;
		return true;
	}

	public static string FormatIPv4(uint v)
	{
		return ((v >> 24) & 0xFF) + "." + ((v >> 16) & 0xFF) + "." + ((v >> 8) & 0xFF) + "." + (v & 0xFF);
	}

	public static bool IsValidIPv4(string s)
	{
		uint value;
		return TryParseIPv4(s, out value);
	}

	public static int MaskToPrefix(uint mask)
	{
		int num = 0;
		uint num2 = mask;
		while ((num2 & 0x80000000u) != 0)
		{
			num++;
			num2 <<= 1;
		}
		if (num2 != 0)
		{
			return -1;
		}
		return num;
	}

	public static uint PrefixToMask(int prefix)
	{
		if (prefix > 0)
		{
			if (prefix < 32)
			{
				return (uint)(-1 << 32 - prefix);
			}
			return uint.MaxValue;
		}
		return 0u;
	}

	public static bool IsUsableHostIPv4(uint ip)
	{
		uint num = ip >> 24;
		if (num == 0 || num == 127 || num >= 224)
		{
			return false;
		}
		if ((ip & 0xFFFF0000u) == 2851995648u)
		{
			return false;
		}
		return true;
	}

	public static List<uint> HostsToScan(uint ip, uint mask)
	{
		List<uint> list = new List<uint>();
		if (!IsUsableHostIPv4(ip))
		{
			return list;
		}
		int num = MaskToPrefix(mask);
		if (num < 0 || num < 24)
		{
			num = 24;
		}
		if (num >= 31)
		{
			return list;
		}
		uint num2 = PrefixToMask(num);
		uint num3 = ip & num2;
		uint num4 = num3 | ~num2;
		for (uint num5 = num3 + 1; num5 < num4; num5++)
		{
			if (num5 != ip)
			{
				list.Add(num5);
			}
		}
		return list;
	}

	public static List<string> HostsToScan(string ip, string mask)
	{
		if (!TryParseIPv4(ip, out var value))
		{
			return new List<string>();
		}
		if (!TryParseIPv4(mask, out var value2))
		{
			value2 = PrefixToMask(24);
		}
		return HostsToScan(value, value2).Select(FormatIPv4).ToList();
	}

	public static bool IsVirtualAdapter(string name, string description)
	{
		string s = (name + " " + description).ToLowerInvariant();
		return VirtualAdapterWords.Any((string w) => s.Contains(w));
	}

	public static bool IsHyperVSwitchAdapter(string name, string description)
	{
		string text = (name + " " + description).ToLowerInvariant();
		if (!text.Contains("vethernet") && !text.Contains("hyper-v virtual ethernet"))
		{
			return false;
		}
		if (text.Contains("default switch") || text.Contains("wsl") || Regex.IsMatch(text, "\\bnat\\b"))
		{
			return false;
		}
		string rest = text.Replace("hyper-v virtual ethernet adapter", " ").Replace("hyper-v virtual ethernet", " ").Replace("vethernet", " ")
			.Replace("hyper-v", " ");
		return !VirtualAdapterWords.Any((string w) => rest.Contains(w));
	}

	public static NetPrinterProtocol ChooseProtocol(bool raw9100, bool ipp631, bool lpd515)
	{
		if (raw9100)
		{
			return NetPrinterProtocol.Raw;
		}
		if (lpd515)
		{
			return NetPrinterProtocol.Lpr;
		}
		if (ipp631)
		{
			return NetPrinterProtocol.Ipp;
		}
		return NetPrinterProtocol.None;
	}

	public static string ProtocolLabel(NetPrinterProtocol p)
	{
		return p switch
		{
			NetPrinterProtocol.Raw => "TCP/IP RAW 9100", 
			NetPrinterProtocol.Lpr => "LPR 515 (hàng đợi lp)", 
			NetPrinterProtocol.Ipp => "IPP 631", 
			_ => "—", 
		};
	}

	public static string PortsLabel(bool raw9100, bool ipp631, bool lpd515, bool wsd, bool mdns)
	{
		List<string> list = new List<string>();
		if (raw9100)
		{
			list.Add("9100");
		}
		if (ipp631)
		{
			list.Add("631");
		}
		if (lpd515)
		{
			list.Add("515");
		}
		if (wsd)
		{
			list.Add("WSD");
		}
		if (mdns)
		{
			list.Add("mDNS");
		}
		if (list.Count != 0)
		{
			return string.Join(" · ", list);
		}
		return "—";
	}

	public static string TcpPortName(string ip)
	{
		return "IP_" + (ip ?? "").Trim();
	}

	public static string IppUrl(string ip, string path = null)
	{
		string text = NormalizeIppPath(path);
		return "http://" + (ip ?? "").Trim() + ":" + 631 + text;
	}

	public static string NormalizeIppPath(string path)
	{
		string text = (path ?? "").Trim();
		if (text.Length == 0)
		{
			return "/ipp/print";
		}
		if (!Regex.IsMatch(text, "^/?[A-Za-z0-9._~/\\-]{0,80}$"))
		{
			return "/ipp/print";
		}
		if (!text.StartsWith("/", StringComparison.Ordinal))
		{
			return "/" + text;
		}
		return text;
	}

	private static Regex Rx(string p)
	{
		return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	private static Brand FindBrand(string name)
	{
		return Brands.FirstOrDefault((Brand b) => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	public static string ManufacturerFromText(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		Brand[] brands = Brands;
		foreach (Brand brand in brands)
		{
			if (brand.Match.IsMatch(text))
			{
				return brand.Name;
			}
		}
		brands = Brands;
		foreach (Brand brand2 in brands)
		{
			if (brand2.ModelHint != null && brand2.ModelHint.IsMatch(text))
			{
				return brand2.Name;
			}
		}
		return "";
	}

	public static string ManufacturerFromSysObjectId(string oid)
	{
		if (string.IsNullOrWhiteSpace(oid) || !oid.StartsWith("1.3.6.1.4.1.", StringComparison.Ordinal))
		{
			return "";
		}
		string text = oid.Substring("1.3.6.1.4.1.".Length);
		int num = text.IndexOf('.');
		string key = ((num < 0) ? text : text.Substring(0, num));
		if (!EnterpriseBrand.TryGetValue(key, out var value))
		{
			return "";
		}
		return value;
	}

	public static string CanonicalManufacturer(string raw)
	{
		string text = CollapseSpaces(raw);
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = ManufacturerFromText(text);
		if (text2.Length <= 0)
		{
			return text;
		}
		return text2;
	}

	public static string CleanModel(string manufacturer, string raw)
	{
		string text = CollapseSpaces(raw);
		if (text.Length == 0)
		{
			return "";
		}
		text = Regex.Replace(text, "[\\x00-\\x1F]", " ");
		int num = text.IndexOfAny(new char[2] { ';', ',' });
		if (num >= 0)
		{
			text = text.Substring(0, num);
		}
		int num2 = text.IndexOf(" /", StringComparison.Ordinal);
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		text = CollapseSpaces(text);
		Brand brand = FindBrand(manufacturer) ?? FindBrand(ManufacturerFromText(text));
		if (brand != null)
		{
			bool flag = true;
			while (flag)
			{
				flag = false;
				foreach (string item in brand.Prefixes.OrderByDescending((string x) => x.Length))
				{
					if (text.Length > item.Length && text.StartsWith(item, StringComparison.OrdinalIgnoreCase) && !char.IsLetterOrDigit(text[item.Length]))
					{
						text = text.Substring(item.Length).TrimStart(new char[4] { ' ', '-', '_', ':' });
						flag = true;
						break;
					}
					if (string.Equals(text, item, StringComparison.OrdinalIgnoreCase))
					{
						text = "";
						break;
					}
				}
			}
		}
		text = TrailingNoiseRx.Replace(text, "");
		text = CollapseSpaces(text).Trim(new char[5] { ' ', '-', '_', ':', '.' });
		if (text.Length == 0 || GenericModelRx.IsMatch(text))
		{
			return "";
		}
		if (text.Length > 80)
		{
			text = text.Substring(0, 80).Trim();
		}
		return text;
	}

	public static Dictionary<string, string> ParseDeviceId(string deviceId)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(deviceId))
		{
			return dictionary;
		}
		string[] array = deviceId.Split(';');
		foreach (string text in array)
		{
			int num = text.IndexOf(':');
			if (num > 0)
			{
				string text2 = text.Substring(0, num).Trim().ToUpperInvariant();
				string value = text.Substring(num + 1).Trim();
				if (text2 == "MANUFACTURER")
				{
					text2 = "MFG";
				}
				if (text2 == "MODEL")
				{
					text2 = "MDL";
				}
				if (text2.Length > 0 && !dictionary.ContainsKey(text2))
				{
					dictionary[text2] = value;
				}
			}
		}
		return dictionary;
	}

	public static Identity DeriveIdentity(IdentityInput input)
	{
		if (input == null)
		{
			input = new IdentityInput();
		}
		Identity identity = new Identity
		{
			Serial = CollapseSpaces(input.PrtSerial)
		};
		Dictionary<string, string> dictionary = ParseDeviceId(input.IppDeviceId);
		dictionary.TryGetValue("MFG", out var value);
		dictionary.TryGetValue("MDL", out var value2);
		List<Tuple<string, string, string>> list = new List<Tuple<string, string, string>>
		{
			Tuple.Create("IPP", "", input.IppMakeModel),
			Tuple.Create("IPP", value ?? "", value2 ?? ""),
			Tuple.Create("mDNS", input.MdnsUsbMfg, input.MdnsUsbMdl),
			Tuple.Create("mDNS", "", input.MdnsTy),
			Tuple.Create("WSD", input.WsdManufacturer, input.WsdModel),
			Tuple.Create("SNMP", "", input.HrDeviceDescr),
			Tuple.Create("SNMP", "", input.PrtGeneralPrinterName),
			Tuple.Create("SNMP", "", input.SysDescr)
		};
		foreach (Tuple<string, string, string> item in list)
		{
			string text = ((!string.IsNullOrWhiteSpace(item.Item2)) ? CanonicalManufacturer(item.Item2) : ManufacturerFromText(item.Item3));
			if (text.Length > 0)
			{
				identity.Manufacturer = text;
				break;
			}
		}
		if (identity.Manufacturer.Length == 0)
		{
			identity.Manufacturer = ManufacturerFromSysObjectId(input.SysObjectId);
		}
		string text2 = "";
		string source = "";
		foreach (Tuple<string, string, string> item2 in list)
		{
			string text3 = CleanModel((identity.Manufacturer.Length > 0) ? identity.Manufacturer : CanonicalManufacturer(item2.Item2), item2.Item3);
			if (text3.Length != 0)
			{
				if (text3.Any(char.IsDigit))
				{
					identity.Model = text3;
					identity.Source = item2.Item1;
					break;
				}
				if (text2.Length == 0)
				{
					text2 = text3;
					source = item2.Item1;
				}
			}
		}
		if (identity.Model.Length == 0 && text2.Length > 0)
		{
			identity.Model = text2;
			identity.Source = source;
		}
		string input2 = string.Join(" | ", new string[8]
		{
			input.SysDescr,
			input.HrDeviceDescr,
			input.PrtGeneralPrinterName,
			input.IppMakeModel,
			input.MdnsTy,
			input.WsdModel,
			input.MdnsUsbMdl,
			value2 ?? ""
		});
		Brand brand = FindBrand(identity.Manufacturer);
		identity.LooksLikePrinter = input.HasPrinterMib || string.Equals((input.HrDeviceType ?? "").Trim(), "1.3.6.1.2.1.25.3.1.5", StringComparison.Ordinal) || !string.IsNullOrWhiteSpace(input.IppMakeModel) || !string.IsNullOrWhiteSpace(value2) || input.AnnouncedAsPrinter || PrinterWordsRx.IsMatch(input2) || (brand?.PrinterOnly ?? false);
		identity.LooksLikeNonPrinter = NonPrinterWordsRx.IsMatch(input2);
		return identity;
	}

	public static bool IsLikelyPrinter(bool raw9100, bool ipp631, bool lpd515, Identity id)
	{
		if (!(raw9100 | ipp631 | lpd515))
		{
			return false;
		}
		if (id != null && id.LooksLikePrinter)
		{
			return true;
		}
		if (id != null && id.LooksLikeNonPrinter)
		{
			return false;
		}
		return raw9100;
	}

	public static string SanitizePrinterName(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = s ?? "";
		foreach (char c in text)
		{
			if (char.IsControl(c) || c == '\\' || c == ',' || c == '!' || c == '\'' || c == '"' || c == '`' || c == '‘' || c == '’' || c == '‚' || c == '‛' || c == '“' || c == '”')
			{
				stringBuilder.Append(' ');
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return CollapseSpaces(stringBuilder.ToString());
	}

	public static string QueueName(string manufacturer, string model, string ip, IEnumerable<string> existingNames)
	{
		string text = SanitizePrinterName(manufacturer);
		string text2 = SanitizePrinterName(model);
		string text3;
		if (text2.Length != 0)
		{
			text3 = ((text.Length <= 0 || text2.StartsWith(text, StringComparison.OrdinalIgnoreCase)) ? text2 : (text + " " + text2));
		}
		else
		{
			text3 = ((text.Length > 0) ? (text + " máy in mạng") : "Máy in mạng");
		}
		if (text3.Length > 180)
		{
			text3 = text3.Substring(0, 180).Trim();
		}
		string text4 = text3 + " (" + (ip ?? "").Trim() + ")";
		HashSet<string> hashSet = new HashSet<string>((existingNames ?? Enumerable.Empty<string>()).Where((string n) => n != null), StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(text4))
		{
			return text4;
		}
		for (int num = 2; num < 1000; num++)
		{
			string text5 = text4 + " #" + num;
			if (!hashSet.Contains(text5))
			{
				return text5;
			}
		}
		return text4 + " #" + Guid.NewGuid().ToString("N").Substring(0, 6);
	}

	private static string Key(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = (s ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			if (char.IsLetterOrDigit(c))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static List<string> MatchInstalledDrivers(string manufacturer, string model, IEnumerable<string> installedDrivers)
	{
		List<string> list = new List<string>();
		string mk = Key(model);
		if (mk.Length < 3 || installedDrivers == null)
		{
			return list;
		}
		Brand brand = FindBrand(manufacturer);
		List<string> mfrKeys = ((brand != null) ? (from k in brand.Prefixes.Select(Key).Concat(new string[2]
			{
				Key(brand.Name),
				Key(brand.DriverPrefix)
			})
			where k.Length > 0
			select k).Distinct().ToList() : new List<string> { Key(manufacturer) }.Where((string k) => k.Length > 0).ToList());
		List<string> source = (from d in installedDrivers
			where !string.IsNullOrWhiteSpace(d) && !GenericDriverRx.IsMatch(d.Trim())
			select d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		List<string> collection = (from d in source.Where((string d) =>
			{
				string dk2 = Key(d);
				if (!dk2.Contains(mk))
				{
					return false;
				}
				return mk.Length >= 6 || mfrKeys.Count == 0 || mfrKeys.Any((string k) => dk2.Contains(k));
			})
			orderby d.Length
			select d).ToList();
		list.AddRange(collection);
		string text = ModelStem(model);
		if (text.Length >= 4 && mfrKeys.Count > 0)
		{
			foreach (string item in source.OrderBy((string d) => d.Length))
			{
				string dk = Key(item);
				if (!list.Contains(item, StringComparer.OrdinalIgnoreCase) && mfrKeys.Any((string k) => dk.Contains(k)) && Regex.IsMatch(dk, Regex.Escape(text) + "(?!\\d)"))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	public static string ModelStem(string model)
	{
		string text = "";
		string[] array = Regex.Split(model ?? "", "[\\s\\-_/]+");
		for (int i = 0; i < array.Length; i++)
		{
			Match match = Regex.Match(array[i], "^([A-Za-z]{0,3}\\d{3,5})");
			if (match.Success && match.Groups[1].Value.Length > text.Length)
			{
				text = match.Groups[1].Value;
			}
		}
		return text.ToLowerInvariant();
	}

	public static List<string> DriverNamesToTry(string manufacturer, string model)
	{
		List<string> list = new List<string>();
		string text = SanitizePrinterName(model);
		if (text.Length == 0)
		{
			return list;
		}
		Brand brand = FindBrand(manufacturer);
		List<string> list2 = new List<string>();
		if (brand != null)
		{
			list2.Add(brand.DriverPrefix);
			if (!string.Equals(brand.Name, brand.DriverPrefix, StringComparison.OrdinalIgnoreCase))
			{
				list2.Add(brand.Name);
			}
		}
		else if (!string.IsNullOrWhiteSpace(manufacturer))
		{
			list2.Add(SanitizePrinterName(manufacturer));
		}
		if (list2.Count == 0)
		{
			list2.Add("");
		}
		string[] array = new string[8] { "", " Series", " PCL6", " PCL 6", " PCL-6", " PS", " Class Driver", " PCL6 Class Driver" };
		foreach (string item in list2)
		{
			string[] array2 = array;
			foreach (string text2 in array2)
			{
				string text3 = (((item.Length > 0 && !text.StartsWith(item + " ", StringComparison.OrdinalIgnoreCase)) ? (item + " ") : "") + text + text2).Trim();
				if (!list.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text3);
				}
			}
		}
		return list.Take(12).ToList();
	}

	public static DriverPlan PlanDriver(string manufacturer, string model, bool raw9100, bool ipp631, bool lpd515, IEnumerable<string> installedDrivers, bool wsd = false, bool wuBlocked = false)
	{
		DriverPlan driverPlan = new DriverPlan
		{
			IppFallback = ipp631,
			WsdFallback = (wsd && !ipp631),
			WuBlocked = ((wsd && !ipp631) & wuBlocked)
		};
		string text = (driverPlan.WsdFallback ? (" → Windows Update (ghép WSD)" + (driverPlan.WuBlocked ? " — đang bị CA05 chặn driver WU" : "")) : "");
		switch (ChooseProtocol(raw9100, ipp631, lpd515))
		{
		case NetPrinterProtocol.Ipp:
			driverPlan.Kind = DriverPlanKind.IppClass;
			driverPlan.Label = "Microsoft IPP Class Driver (IPP)";
			return driverPlan;
		case NetPrinterProtocol.None:
			driverPlan.Kind = DriverPlanKind.NeedVendor;
			driverPlan.Label = "Không có cổng in";
			return driverPlan;
		default:
			driverPlan.InstalledMatches = MatchInstalledDrivers(manufacturer, model, installedDrivers);
			if (driverPlan.InstalledMatches.Count > 0)
			{
				driverPlan.Kind = DriverPlanKind.Installed;
				driverPlan.Label = driverPlan.InstalledMatches[0] + " (đã có)";
				return driverPlan;
			}
			driverPlan.TryNames = DriverNamesToTry(manufacturer, model);
			if (driverPlan.TryNames.Count > 0)
			{
				driverPlan.Kind = DriverPlanKind.TryStore;
				driverPlan.Label = "Tìm trong kho Windows: " + driverPlan.TryNames[0] + (ipp631 ? " · dự phòng IPP Class" : text);
				return driverPlan;
			}
			if (ipp631)
			{
				driverPlan.Kind = DriverPlanKind.IppClass;
				driverPlan.Label = "Microsoft IPP Class Driver (IPP)";
				return driverPlan;
			}
			if (driverPlan.WsdFallback)
			{
				driverPlan.Kind = DriverPlanKind.WsdPair;
				driverPlan.Label = (driverPlan.WuBlocked ? "Windows Update (ghép WSD) — Đang bật chặn driver từ Windows Update trong CA05 — tạm mở để cài máy in?" : "Windows Update (ghép WSD)");
				return driverPlan;
			}
			driverPlan.Kind = DriverPlanKind.NeedVendor;
			driverPlan.Label = "Cần driver của hãng";
			return driverPlan;
		}
	}

	public static string DriverSearchUrl(string manufacturer, string model)
	{
		string stringToEscape = CollapseSpaces(manufacturer + " " + model + " driver Windows");
		return "https://www.google.com/search?q=" + Uri.EscapeDataString(stringToEscape);
	}

	private static bool ContainsIp(string text, string ip)
	{
		if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(ip))
		{
			return false;
		}
		return Regex.IsMatch(text, "(?<![\\d.])" + Regex.Escape(ip) + "(?!\\d|\\.\\d)");
	}

	public static ExistingQueue FindInstalled(string ip, string manufacturer, string model, IEnumerable<ExistingQueue> queues)
	{
		if (queues == null)
		{
			return null;
		}
		List<ExistingQueue> source = queues.Where((ExistingQueue q) => q != null).ToList();
		ExistingQueue existingQueue = source.FirstOrDefault((ExistingQueue q) => string.Equals((q.PortHost ?? "").Trim(), ip, StringComparison.OrdinalIgnoreCase) || ContainsIp(q.PortName, ip));
		if (existingQueue != null)
		{
			return existingQueue;
		}
		string mk = Key(model);
		if (mk.Length >= 4)
		{
			ExistingQueue existingQueue2 = source.FirstOrDefault((ExistingQueue q) => q.IsWsd && (Key(q.Name).Contains(mk) || Key(q.DriverName).Contains(mk)));
			if (existingQueue2 != null)
			{
				return existingQueue2;
			}
		}
		return null;
	}

	public static byte[] BuildIppGetPrinterAttributes(string printerUri, int requestId)
	{
		List<byte> list = new List<byte> { 1, 1, 0, 11 };
		list.Add((byte)(requestId >> 24));
		list.Add((byte)(requestId >> 16));
		list.Add((byte)(requestId >> 8));
		list.Add((byte)requestId);
		list.Add(1);
		IppAttr(list, 71, "attributes-charset", "utf-8");
		IppAttr(list, 72, "attributes-natural-language", "en");
		IppAttr(list, 69, "printer-uri", printerUri ?? "");
		for (int i = 0; i < IppRequestedAttributes.Length; i++)
		{
			IppAttr(list, 68, (i == 0) ? "requested-attributes" : "", IppRequestedAttributes[i]);
		}
		list.Add(3);
		return list.ToArray();
	}

	private static void IppAttr(List<byte> b, byte tag, string name, string value)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(name ?? "");
		byte[] bytes2 = Encoding.UTF8.GetBytes(value ?? "");
		b.Add(tag);
		b.Add((byte)(bytes.Length >> 8));
		b.Add((byte)bytes.Length);
		b.AddRange(bytes);
		b.Add((byte)(bytes2.Length >> 8));
		b.Add((byte)bytes2.Length);
		b.AddRange(bytes2);
	}

	public static Tuple<int, Dictionary<string, string>> ParseIppResponse(byte[] data)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (data == null || data.Length < 9)
		{
			return Tuple.Create(-1, dictionary);
		}
		int item = (data[2] << 8) | data[3];
		int num = 8;
		string text = "";
		try
		{
			while (num < data.Length)
			{
				byte b = data[num++];
				if (b == 3)
				{
					break;
				}
				if (b < 16)
				{
					continue;
				}
				if (num + 2 > data.Length)
				{
					break;
				}
				int num2 = (data[num] << 8) | data[num + 1];
				num += 2;
				if (num + num2 > data.Length)
				{
					break;
				}
				string text2 = ((num2 > 0) ? Encoding.UTF8.GetString(data, num, num2) : text);
				num += num2;
				if (num + 2 > data.Length)
				{
					break;
				}
				int num3 = (data[num] << 8) | data[num + 1];
				num += 2;
				if (num + num3 > data.Length)
				{
					break;
				}
				if (num2 > 0)
				{
					text = text2;
				}
				if (num2 > 0 && !dictionary.ContainsKey(text2))
				{
					if (b >= 65 && b <= 73)
					{
						dictionary[text2] = Encoding.UTF8.GetString(data, num, num3);
					}
					else if ((b == 53 || b == 54) && num3 >= 4)
					{
						int num4 = (data[num] << 8) | data[num + 1];
						int num5 = num + 2 + num4;
						if (num5 + 2 <= num + num3)
						{
							int num6 = (data[num5] << 8) | data[num5 + 1];
							if (num5 + 2 + num6 <= num + num3)
							{
								dictionary[text2] = Encoding.UTF8.GetString(data, num5 + 2, num6);
							}
						}
					}
				}
				num += num3;
			}
		}
		catch
		{
		}
		return Tuple.Create(item, dictionary);
	}

	public static byte[] BuildMdnsQuery(string serviceName = "_ipp._tcp.local", bool unicastResponse = true)
	{
		List<byte> list = new List<byte>
		{
			0, 0, 0, 0, 0, 1, 0, 0, 0, 0,
			0, 0
		};
		string[] array = (serviceName ?? "").Split(new char[1] { '.' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string s in array)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(s);
			list.Add((byte)Math.Min(63, bytes.Length));
			list.AddRange(bytes.Take(63));
		}
		list.Add(0);
		list.Add(0);
		list.Add(12);
		list.Add((byte)(unicastResponse ? 128 : 0));
		list.Add(1);
		return list.ToArray();
	}

	private static string ReadDnsName(byte[] p, ref int pos)
	{
		List<string> list = new List<string>();
		int num = 0;
		int num2 = pos;
		bool flag = false;
		while (num2 < p.Length)
		{
			int num3 = p[num2];
			if (num3 == 0)
			{
				num2++;
				break;
			}
			if ((num3 & 0xC0) == 192)
			{
				if (num2 + 1 >= p.Length || ++num > 20)
				{
					throw new FormatException("dns name");
				}
				int num4 = ((num3 & 0x3F) << 8) | p[num2 + 1];
				if (!flag)
				{
					pos = num2 + 2;
				}
				flag = true;
				num2 = num4;
			}
			else
			{
				num2++;
				if (num2 + num3 > p.Length)
				{
					throw new FormatException("dns label");
				}
				list.Add(Encoding.UTF8.GetString(p, num2, num3));
				num2 += num3;
			}
		}
		if (!flag)
		{
			pos = num2;
		}
		return string.Join(".", list);
	}

	public static MdnsInfo ParseMdnsResponse(byte[] p)
	{
		MdnsInfo mdnsInfo = new MdnsInfo();
		try
		{
			if (p == null || p.Length < 12)
			{
				return mdnsInfo;
			}
			mdnsInfo.IsResponse = (p[2] & 0x80) != 0;
			int num = (p[4] << 8) | p[5];
			int num2 = ((p[6] << 8) | p[7]) + ((p[8] << 8) | p[9]) + ((p[10] << 8) | p[11]);
			int pos = 12;
			for (int i = 0; i < num; i++)
			{
				ReadDnsName(p, ref pos);
				pos += 4;
			}
			int num5;
			int num4;
			for (int j = 0; j < num2 && pos < p.Length; pos = num5 + num4, j++)
			{
				ReadDnsName(p, ref pos);
				if (pos + 10 > p.Length)
				{
					break;
				}
				int num3 = (p[pos] << 8) | p[pos + 1];
				num4 = (p[pos + 8] << 8) | p[pos + 9];
				pos += 10;
				if (pos + num4 > p.Length)
				{
					break;
				}
				num5 = pos;
				switch (num3)
				{
				case 16:
				{
					int num6 = num5;
					while (num6 < num5 + num4)
					{
						int num7 = p[num6++];
						if (num6 + num7 > num5 + num4)
						{
							break;
						}
						string text = Encoding.UTF8.GetString(p, num6, num7);
						num6 += num7;
						int num8 = text.IndexOf('=');
						string text2 = ((num8 < 0) ? text : text.Substring(0, num8));
						string value = ((num8 < 0) ? "" : text.Substring(num8 + 1));
						if (text2.Length > 0 && !mdnsInfo.Txt.ContainsKey(text2))
						{
							mdnsInfo.Txt[text2] = value;
						}
					}
					continue;
				}
				case 1:
					if (num4 == 4)
					{
						string item = p[num5] + "." + p[num5 + 1] + "." + p[num5 + 2] + "." + p[num5 + 3];
						if (!mdnsInfo.IPv4.Contains(item))
						{
							mdnsInfo.IPv4.Add(item);
						}
						continue;
					}
					break;
				}
				if (num3 == 12)
				{
					int pos2 = num5;
					string text3 = ReadDnsName(p, ref pos2);
					if (text3.Length > 0 && !mdnsInfo.PtrTargets.Contains(text3))
					{
						mdnsInfo.PtrTargets.Add(text3);
					}
				}
			}
		}
		catch
		{
		}
		return mdnsInfo;
	}

	public static string MdnsPrinterIp(IEnumerable<string> aRecords, string responderIp)
	{
		List<string> list = (aRecords ?? Enumerable.Empty<string>()).Where((string x) => TryParseIPv4(x, out var value2) && IsUsableHostIPv4(value2)).Distinct().ToList();
		string text = ((TryParseIPv4(responderIp, out var value) && IsUsableHostIPv4(value)) ? responderIp.Trim() : "");
		if (list.Count == 1)
		{
			return list[0];
		}
		if (text.Length > 0)
		{
			return text;
		}
		if (list.Count <= 0)
		{
			return "";
		}
		return list[0];
	}

	public static string BuildWsdProbe(string messageId)
	{
		return "<?xml version=\"1.0\" encoding=\"utf-8\"?><soap:Envelope xmlns:soap=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:wsa=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\" xmlns:wsd=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" xmlns:wsdp=\"http://schemas.xmlsoap.org/ws/2006/02/devprof\"><soap:Header><wsa:To>urn:schemas-xmlsoap-org:ws:2005:04:discovery</wsa:To><wsa:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</wsa:Action><wsa:MessageID>urn:uuid:" + (messageId ?? Guid.NewGuid().ToString()) + "</wsa:MessageID></soap:Header><soap:Body><wsd:Probe><wsd:Types>wsdp:Device</wsd:Types></wsd:Probe></soap:Body></soap:Envelope>";
	}

	private static string XmlInner(string xml, string localName)
	{
		Match match = Regex.Match(xml ?? "", "<(?:[\\w\\-]+:)?" + localName + "(?:\\s[^>]*)?>(.*?)</(?:[\\w\\-]+:)?" + localName + "\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
		if (!match.Success)
		{
			return "";
		}
		return WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
	}

	public static List<WsdMatch> ParseWsdProbeMatches(string xml)
	{
		List<WsdMatch> list = new List<WsdMatch>();
		if (string.IsNullOrWhiteSpace(xml))
		{
			return list;
		}
		foreach (Match item in Regex.Matches(xml, "<(?:[\\w\\-]+:)?ProbeMatch(?:\\s[^>]*)?>(.*?)</(?:[\\w\\-]+:)?ProbeMatch\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
		{
			string value = item.Groups[1].Value;
			WsdMatch wsdMatch = new WsdMatch
			{
				EndpointAddress = XmlInner(XmlInner(value, "EndpointReference"), "Address"),
				Types = XmlInner(value, "Types")
			};
			string[] array = XmlInner(value, "XAddrs").Split(new char[4] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (string text in array)
			{
				if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				{
					wsdMatch.XAddrs.Add(text);
				}
			}
			list.Add(wsdMatch);
		}
		return list;
	}

	public static string BuildWsdGetMetadata(string endpointAddress, string messageId)
	{
		return "<?xml version=\"1.0\" encoding=\"utf-8\"?><soap:Envelope xmlns:soap=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:wsa=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\"><soap:Header><wsa:To>" + WebUtility.HtmlEncode(endpointAddress ?? "") + "</wsa:To><wsa:Action>http://schemas.xmlsoap.org/ws/2004/09/transfer/Get</wsa:Action><wsa:MessageID>urn:uuid:" + (messageId ?? Guid.NewGuid().ToString()) + "</wsa:MessageID><wsa:ReplyTo><wsa:Address>http://schemas.xmlsoap.org/ws/2004/08/addressing/role/anonymous</wsa:Address></wsa:ReplyTo></soap:Header><soap:Body/></soap:Envelope>";
	}

	public static Tuple<string, string, string> ParseWsdMetadata(string xml)
	{
		return Tuple.Create(XmlInner(xml, "Manufacturer"), XmlInner(xml, "ModelName"), XmlInner(xml, "FriendlyName"));
	}

	public static string HostFromUrl(string url)
	{
		if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out Uri result))
		{
			return "";
		}
		if (!IsValidIPv4(result.Host))
		{
			return "";
		}
		return result.Host;
	}

	public static string WsdAepSelector()
	{
		return "System.Devices.Aep.ProtocolId:=\"{782232aa-a2f9-4993-971b-aedc551346b0}\"";
	}

	public static bool AepMatchesIp(IEnumerable<string> ipAddresses, string deviceAddress, string ip)
	{
		if (!IsValidIPv4(ip))
		{
			return false;
		}
		string t = ip.Trim();
		if (ipAddresses != null && ipAddresses.Any((string a) => string.Equals((a ?? "").Trim(), t, StringComparison.Ordinal)))
		{
			return true;
		}
		return string.Equals((deviceAddress ?? "").Trim(), t, StringComparison.Ordinal);
	}

	public static string WsdPortFromInstanceId(string instanceId)
	{
		string text = (instanceId ?? "").Trim();
		if (!text.StartsWith("SWD\\PRINTENUM\\", StringComparison.OrdinalIgnoreCase))
		{
			return "";
		}
		Match match = Regex.Match(text.Substring("SWD\\PRINTENUM\\".Length), "^WSD-([0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})$");
		if (!match.Success)
		{
			return "";
		}
		return "WSD-" + match.Groups[1].Value.ToLowerInvariant();
	}

	public static bool IsGenericPlaceholderDriver(string infPath, string driverDesc)
	{
		if (!string.Equals(Path.GetFileName((infPath ?? "").Trim()), "prnms013.inf", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals((driverDesc ?? "").Trim(), "Generic printer device", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsAcceptableQueueDriver(string driverName)
	{
		string text = (driverName ?? "").Trim();
		if (text.Length == 0)
		{
			return false;
		}
		return !Regex.IsMatch(text, "^(generic\\b|generic / text only|ms publisher|microsoft enhanced point and print)", RegexOptions.IgnoreCase);
	}

	public static string WuDriverBlockReason(int? policyExcludeWuDrivers, int? mdmExcludeWuDrivers, int? searchOrderConfig, int? policySearchOrderConfig, int? policyDontSearchWu)
	{
		List<string> list = new List<string>();
		if (policyExcludeWuDrivers == 1)
		{
			list.Add("ExcludeWUDriversInQualityUpdate=1");
		}
		if (mdmExcludeWuDrivers == 1)
		{
			list.Add("MDM ExcludeWUDriversInQualityUpdate=1");
		}
		if (searchOrderConfig == 0)
		{
			list.Add("DriverSearching\\SearchOrderConfig=0");
		}
		if (policySearchOrderConfig == 2)
		{
			list.Add("Policies DriverSearching\\SearchOrderConfig=2");
		}
		if (policyDontSearchWu == 1)
		{
			list.Add("DontSearchWindowsUpdate=1");
		}
		return string.Join(", ", list);
	}

	public static WsdWaitOutcome WsdWaitStep(double elapsedSec, bool queueWithRealDriver, double placeholderSec, double graceSec, double timeoutSec)
	{
		if (queueWithRealDriver)
		{
			return WsdWaitOutcome.QueueReady;
		}
		if (placeholderSec >= 0.0 && placeholderSec >= graceSec)
		{
			return WsdWaitOutcome.NoDriver;
		}
		if (elapsedSec >= timeoutSec)
		{
			return WsdWaitOutcome.Timeout;
		}
		return WsdWaitOutcome.Continue;
	}

	public static bool IsUsableSerial(string serial)
	{
		string s = (serial ?? "").Trim();
		if (s.Length < 5)
		{
			return false;
		}
		if (s.All((char c) => c == s[0]))
		{
			return false;
		}
		if (Regex.IsMatch(s, "^(unknown|none|n/?a|serial|0+|x+|123456789?0?)$", RegexOptions.IgnoreCase))
		{
			return false;
		}
		return s.Any(char.IsLetterOrDigit);
	}

	private static string CollapseSpaces(string s)
	{
		return Regex.Replace((s ?? "").Trim(), "\\s+", " ");
	}
}
