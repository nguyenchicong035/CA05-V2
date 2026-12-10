using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public static class GpuSpecsDb
{
	private sealed class IndexedRecord
	{
		public uint Vendor;

		public GpuSpecRecord Rec;

		public string NormName = "";

		public string? Code;

		public bool Ti;

		public bool Super;

		public bool Xt;

		public bool Xtx;

		public bool Ada;

		public bool Quadro;

		public bool AVariant;

		public bool Gre;

		public bool Laptop;
	}

	private sealed class Builder
	{
		public readonly Dictionary<(uint VendorId, uint DeviceId), GpuSpecRecord> Table = new Dictionary<(uint, uint), GpuSpecRecord>();

		public readonly List<KeyValuePair<uint, GpuSpecRecord>> Records = new List<KeyValuePair<uint, GpuSpecRecord>>();

		public GpuSpecRecord? FamilyIrisXe;

		public GpuSpecRecord? FamilyIntelUhd;
	}

	private sealed class JsonEntry
	{
		public uint Vendor;

		public GpuSpecRecord Rec;

		public uint[] Ids = new uint[0];
	}

	private sealed class Snapshot
	{
		public Dictionary<(uint VendorId, uint DeviceId), GpuSpecRecord> Table;

		public List<IndexedRecord> Index;

		public GpuSpecRecord? FamilyIrisXe;

		public GpuSpecRecord? FamilyIntelUhd;

		public int JsonCount;

		public string? JsonVersion;

		public string? JsonSource;
	}

	private sealed class KnownText
	{
		public Regex Pattern;

		public string Text;

		public KnownText(string pattern, string text)
		{
			Pattern = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
			Text = text;
		}
	}

	private const string KPas = "Pascal";

	private const string KPasS = "14nm (Samsung 14LPP)";

	private const string KPasT = "16nm (TSMC 16FF)";

	private const string KTur = "Turing";

	private const string KTurP = "12nm (TSMC 12FFN)";

	private const string KAmp = "Ampere";

	private const string KAmpP = "8nm (Samsung 8N)";

	private const string KAda = "Ada Lovelace";

	private const string KAdaP = "4nm (TSMC 4N)";

	private const string KBw = "Blackwell";

	private const string KBwP = "4nm (TSMC 4N)";

	private const string KG5 = "GDDR5";

	private const string KG6 = "GDDR6";

	private const string KG6X = "GDDR6X";

	private const string KG7 = "GDDR7";

	private const string KG6Ecc = "GDDR6 (ECC)";

	private const string KG7Ecc = "GDDR7 (ECC)";

	private const string KShared = "Shared System Memory";

	private const string KWmma = "WMMA AI Accelerator";

	private const string KMobileNote = "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.";

	private const string KWsLaptopNote = "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.";

	private const string KFamilyNote = "Device ID dùng chung cho nhiều SKU khác số nhân / xung / bus - chỉ biết chắc die và kiến trúc. Tên thật do driver báo sẽ chọn đúng SKU.";

	private const string KBootCampNote = "Windows Boot Camp chỉ hỗ trợ Mac chip Intel. Trên Mac Apple Silicon, Windows chạy trong máy ảo nên GPU thường hiện dưới dạng card ảo; bản ghi này dùng khi tên GPU Apple xuất hiện.";

	public const uint VendorNvidia = 4318u;

	public const uint VendorAmd = 4098u;

	public const uint VendorIntel = 32902u;

	public const uint VendorQualcomm = 20803u;

	public const uint VendorApple = 4203u;

	public const string CacheFileName = "gpu_specs.json";

	public const string TierLabelPciId = "Tầng 1 · Khớp PCI Device ID";

	public const string TierLabelName = "Tầng 2 · Khớp tên mẫu (Regex)";

	public const string TierLabelReference = "[N/A - Chưa có trong CSDL]";

	private const long MaxJsonBytes = 4194304L;

	private const int MaxJsonRecords = 5000;

	private static readonly Regex ModelRegex = new Regex("\\b(?:RTX|GTX|GT|MX|RX|ARC|QUADRO|RADEON(?:\\s+(?:RX|PRO))?|(?:UHD|HD)\\s+GRAPHICS|IRIS\\s+(?:PLUS|XE)\\s+GRAPHICS)\\s+([A-Z]?\\d{3,4}[A-Z]{0,2})\\b|\\b(T\\d{3,4})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex TiRegex = new Regex("\\bTI\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex SuperRegex = new Regex("\\bSUPER\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex XtRegex = new Regex("\\bXTX?\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex XtxRegex = new Regex("\\bXTX\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex AdaRegex = new Regex("\\bADA\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex QuadroRegex = new Regex("\\bQUADRO\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex AVariantRegex = new Regex("\\bRTX\\s+\\d{4}\\s+A\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex GreRegex = new Regex("\\bGRE\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex LaptopRegex = new Regex("\\b(?:LAPTOP|MOBILE|MAX-Q|MAX Q)\\b|\\b\\d{3,4}M\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex CapacityRegex = new Regex("\\b(\\d{1,2})\\s*GB\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex SpaceRegex = new Regex("\\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PciVenTagRegex = new Regex("VEN_(?<v>[0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PciDevTagRegex = new Regex("DEV_(?<d>[0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PciPairRegex = new Regex("^\\s*(?:0X)?(?<v>[0-9A-F]{4})\\s*[:&]\\s*(?:0X)?(?<d>[0-9A-F]{4})\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PciBareRegex = new Regex("^\\s*(?:0X)?(?<d>[0-9A-F]{4})\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Lazy<Builder> _embeddedLazy = new Lazy<Builder>(BuildEmbedded, isThreadSafe: true);

	private static Lazy<Snapshot> _stateLazy = new Lazy<Snapshot>(LoadInitial, isThreadSafe: true);

	public const string GeminiAppUrl = "https://gemini.google.com/app";

	private const int MaxQueryTokenLength = 120;

	private const string LaptopNote = "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất.";

	private const string SharedRamNote = "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.";

	private const RegexOptions Rx = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly Regex PatT1200 = new Regex("\\bT1200\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatTSeries = new Regex("\\b(?:QUADRO\\s+)?T(400|500|550|600|1000|2000)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatRtxA = new Regex("\\bRTX\\s+A(\\d{3,4})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatRtxAda = new Regex("\\bRTX\\s+(\\d{3,4})\\s+(?:SFF\\s+)?ADA\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatRadeonMobile = new Regex("\\bRADEON\\b(?:\\s+RX)?\\s+(\\d{3,4}[MS])\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatRadeonPro = new Regex("\\bRADEON\\s+PRO\\s+(W\\d{4})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatArc = new Regex("\\bARC\\s+(?:PRO\\s+)?([AB]\\d{2,3}M?|1[34]0[VT])\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatAdreno = new Regex("\\bADRENO\\b.*?\\bX1-?(85|45)\\b|\\bX1-?(85|45)\\b.*\\bADRENO\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatSnapdragon = new Regex("\\bSNAPDRAGON\\s+X\\s+(ELITE|PLUS)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatApple = new Regex("\\bAPPLE\\s+M([1-4])(?:\\s+(PRO|MAX|ULTRA))?\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex PatLaptopWord = new Regex("\\b(?:LAPTOP|MOBILE|MAX-Q|NOTEBOOK)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const string EccYesText = "Hỗ trợ bộ nhớ sửa lỗi ECC (Tăng độ ổn định render/tính toán)";

	public const string EccNoText = "Non-ECC";

	public const string IsvYesText = "Đạt chuẩn tối ưu ISV cho AutoCAD, SolidWorks, Maya, Blender, Adobe Premiere";

	public const string AiFwNvidiaTensor = "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible";

	private const string ApiDx12U = "DirectX 12 Ultimate (FL 12_2)";

	private const string ApiDx121 = "DirectX 12 (FL 12_1)";

	private const string SocBus = "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)";

	private const string NoWinDriver = "Không hỗ trợ (driver Windows)";

	private static readonly Regex WorkstationRegex = new Regex("QUADRO|\\bRTX\\s+A\\d{3,4}\\b|ADA\\s+GENERATION|\\bRTX\\s+PRO\\b|RADEON\\s+PRO|\\bPRO\\s+W\\d{4}\\b|FIREPRO|\\bARC\\s+PRO\\b|^NVIDIA\\s+T\\d{3,4}\\b|\\bT\\d{3,4}\\s+(?:LAPTOP|MOBILE)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex GenNumberRegex = new Regex("Gen\\s*(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Dictionary<string, GpuArchProfile> Profiles = BuildProfiles();

	private static readonly Regex[] NvNameRules = new Regex[8]
	{
		new Regex("RTX\\s*PRO\\s*\\d{3,4}.*BLACKWELL|\\bRTX\\s*50\\d0\\b|BLACKWELL", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bADA\\b|\\bRTX\\s*40\\d0\\b|\\bRTX\\s+\\d{4}\\s+A\\s+LAPTOP", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bRTX\\s*A\\d{3,4}\\b|\\bRTX\\s*30\\d0\\b|\\bRTX\\s*2050\\b|\\bMX\\s*570\\b|\\bA\\d{3,4}\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("QUADRO\\s+RTX|\\bRTX\\s*20[6-8]0\\b|TITAN\\s+RTX", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bGTX\\s*16\\d0\\b|\\bMX\\s*[45]50\\b|\\bT\\d{3,4}\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("TITAN\\s+V\\b|\\bGV100\\b|\\bV100\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bGTX\\s*10\\d0\\b|\\bGT\\s*10[13]0\\b|\\bMX\\s*[123][0-9]0\\b|QUADRO\\s+P\\d|TITAN\\s+XP?\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bGTX\\s*9\\d0M?\\b|\\bGTX\\s*7[45]0\\b|\\b9[2-4]0MX?\\b|QUADRO\\s+M\\d", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant)
	};

	private static readonly string[] NvNameKeys = new string[8] { "NV-BW", "NV-ADA", "NV-AMP", "NV-TUR", "NV-TUR16", "NV-VOLTA", "NV-PAS", "NV-MAX" };

	private static readonly Regex[] AmdNameRules = new Regex[8]
	{
		new Regex("\\bRX\\s*9\\d{3}\\b|\\bR9700\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\b8[2-9]0M\\b|\\b80[4-6]0S\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bRX\\s*7\\d{3}\\b|\\b7[4-8]0M\\b|\\bW7\\d{3}\\b|\\bRX\\s*7\\d00[MS]\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bRX\\s*6\\d{3}\\b|\\b6[1-8]0M\\b|\\bW6\\d{3}\\b|\\b6\\d00[MS]\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bRX\\s*5\\d{3}M?\\b|\\bW5\\d{3}\\b|\\bPRO\\s+5[3-6]00M\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bVEGA\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bRX\\s*[45]\\d0X?\\b|\\bPRO\\s+WX\\b|\\bRADEON\\s+5[345]0X?\\b|\\bRX\\s*640\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bR[579]\\s+(?:M?\\d{3}X?)\\b|\\bHD\\s+[78]\\d{3}M?\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant)
	};

	private static readonly string[] AmdNameKeys = new string[8] { "AMD-R4", "AMD-R35", "AMD-R3", "AMD-R2", "AMD-R1", "AMD-GCN5", "AMD-GCN4", "AMD-GCN" };

	private static readonly Regex[] IntelNameRules = new Regex[12]
	{
		new Regex("\\bARC\\s*(?:PRO\\s*)?B3[79]0\\b|PANTHER\\s+LAKE|\\bXE3\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bARC\\s*(?:PRO\\s*)?B\\d{2,3}\\b|BATTLEMAGE", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bARC\\s*1[34]0V\\b|LUNAR\\s+LAKE", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bARC\\s*(?:PRO\\s*)?A\\d{2,3}M?\\b|ALCHEMIST|\\bDG2\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bARC\\s*1[34]0T\\b|\\bARC\\b|METEOR\\s+LAKE|ARROW\\s+LAKE", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("IRIS\\s*XE|\\bUHD\\s+GRAPHICS\\s+7\\d\\d\\b|XE\\s+MAX|TIGER\\s+LAKE|ALDER\\s+LAKE|RAPTOR\\s+LAKE|ROCKET\\s+LAKE", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("IRIS\\s+PLUS\\s+GRAPHICS\\s+G[147]\\b|\\bUHD\\s+GRAPHICS\\s+G1\\b|ICE\\s+LAKE|JASPER\\s+LAKE", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bUHD\\s+GRAPHICS\\s+6[0-3]\\d\\b|\\bHD\\s+GRAPHICS\\s+6[1-3]\\d\\b|IRIS\\s+PLUS\\s+GRAPHICS\\s+6[45]\\d\\b|\\bUHD\\s+GRAPHICS\\s+61[57]\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bHD\\s+GRAPHICS\\s+5[0-3]\\d\\b|IRIS\\s+(?:PRO\\s+)?GRAPHICS\\s+5[4-8]\\d\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bHD\\s+GRAPHICS\\s+(?:5[3-6]00|6000)\\b|IRIS\\s+(?:PRO\\s+)?GRAPHICS\\s+6[12]00\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bHD\\s+GRAPHICS\\s+(?:4[2-6]00|5000)\\b|IRIS\\s+(?:PRO\\s+)?GRAPHICS\\s+5[12]00\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant),
		new Regex("\\bHD\\s+GRAPHICS\\s+(?:2500|4000)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant)
	};

	private static readonly string[] IntelNameKeys = new string[12]
	{
		"INT-XE3", "INT-XE2HPG", "INT-XE2LPG", "INT-XEHPG", "INT-XELPG", "INT-XELP", "INT-GEN11", "INT-GEN95", "INT-GEN9", "INT-GEN8",
		"INT-GEN75", "INT-GEN7"
	};

	public const string NaRef = "N/A - chưa có trong CSDL, bấm Google để tra";

	private const string DynBoost25 = " (+25W Dynamic Boost, tùy thiết kế máy)";

	private static readonly KnownText[] KnownTgp = new KnownText[24]
	{
		new KnownText("RTX\\s*4090\\s+LAPTOP", "80W – 150W (+25W Dynamic Boost, tùy thiết kế máy)"),
		new KnownText("RTX\\s*4080\\s+LAPTOP", "60W – 150W (+25W Dynamic Boost, tùy thiết kế máy)"),
		new KnownText("RTX\\s*4070\\s+LAPTOP", "35W – 115W (+25W Dynamic Boost, tùy thiết kế máy)"),
		new KnownText("RTX\\s*4060\\s+LAPTOP", "35W – 115W (+25W Dynamic Boost, tùy thiết kế máy)"),
		new KnownText("RTX\\s*4050\\s+LAPTOP", "35W – 115W (+25W Dynamic Boost, tùy thiết kế máy)"),
		new KnownText("RTX\\s*3080\\s+TI\\s+LAPTOP", "80W – 150W+ (Dynamic Boost 2.0, tùy thiết kế máy)"),
		new KnownText("RTX\\s*3080\\s+LAPTOP", "80W – 150W+ (Dynamic Boost 2.0, tùy thiết kế máy)"),
		new KnownText("RTX\\s*3070\\s+TI\\s+LAPTOP", "80W – 125W (tùy thiết kế máy)"),
		new KnownText("RTX\\s*3070\\s+LAPTOP", "80W – 125W (tùy thiết kế máy)"),
		new KnownText("RTX\\s*3060\\s+LAPTOP", "60W – 115W (tùy thiết kế máy)"),
		new KnownText("RTX\\s*3050\\s+TI\\s+LAPTOP", "35W – 80W (tùy thiết kế máy)"),
		new KnownText("RTX\\s*3050\\s+LAPTOP", "35W – 80W (tùy thiết kế máy)"),
		new KnownText("RTX\\s*20[78]0\\s+(?:SUPER\\s+)?LAPTOP", "80W – 150W (gồm bản Max-Q, tùy thiết kế máy)"),
		new KnownText("RTX\\s*2060\\s+LAPTOP", "60W – 115W (gồm bản Max-Q, tùy thiết kế máy)"),
		new KnownText("GTX\\s*1660\\s+TI\\s+LAPTOP", "60W – 80W (tùy thiết kế máy)"),
		new KnownText("GTX\\s*1650\\s+TI\\s+LAPTOP", "35W – 55W (tùy thiết kế máy)"),
		new KnownText("GTX\\s*1650\\s+LAPTOP", "35W – 50W (tùy thiết kế máy)"),
		new KnownText("\\bMX\\s*350\\b", "10W – 20W"),
		new KnownText("\\bMX\\s*450\\b", "12W – 28.5W"),
		new KnownText("\\bMX\\s*550\\b", "15W – 25W"),
		new KnownText("RX\\s*7600M\\s+XT", "75W – 120W (tùy thiết kế máy)"),
		new KnownText("RX\\s*6600M", "50W – 100W (tùy thiết kế máy)"),
		new KnownText("ARC\\s*A370M", "35W – 50W (tùy thiết kế máy)"),
		new KnownText("ARC\\s*A730M", "80W – 120W (tùy thiết kế máy)")
	};

	private static readonly KnownText[] KnownAiTops = new KnownText[11]
	{
		new KnownText("RTX\\s*4090\\s+LAPTOP", "Lên đến 686 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4080\\s+LAPTOP", "Lên đến 542 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4070\\s+LAPTOP", "Lên đến 321 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4060\\s+LAPTOP", "Lên đến 233 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4050\\s+LAPTOP", "Lên đến 194 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4090(?!\\s*(?:D\\b|LAPTOP|MOBILE))\\b", "Lên đến 1.321 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4080(?!\\s*(?:SUPER|LAPTOP|MOBILE))\\b", "Lên đến 780 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4070\\s+TI(?!\\s*SUPER)\\b", "Lên đến 641 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4070(?!\\s*(?:TI|SUPER|LAPTOP|MOBILE))\\b", "Lên đến 466 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4060\\s+TI\\b", "Lên đến 353 AI TOPS (NVIDIA công bố)"),
		new KnownText("RTX\\s*4060(?!\\s*(?:TI|LAPTOP|MOBILE))\\b", "Lên đến 242 AI TOPS (NVIDIA công bố)")
	};

	private static Builder Embedded => _embeddedLazy.Value;

	private static Snapshot State => _stateLazy.Value;

	public static Action<string>? ClipboardSetter { get; set; }

	public static IReadOnlyList<string> CachePaths => new string[2]
	{
		Path.Combine(AppPaths.Common, "gpu_specs.json"),
		Path.Combine(AppPaths.Local, "gpu_specs.json")
	};

	public static int JsonRecordCount => State.JsonCount;

	public static string? JsonVersion => State.JsonVersion;

	public static string? JsonSourcePath => State.JsonSource;

	public static event Action? Reloaded;

	private static CultureInfo ViCulture()
	{
		try
		{
			return CultureInfo.GetCultureInfo("vi-VN");
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}

	private static double? I8(int tensor, double? boostMhz)
	{
		if (tensor <= 0 || !boostMhz.HasValue || boostMhz.Value <= 0.0)
		{
			return null;
		}
		return Math.Round((double)tensor * 512.0 * boostMhz.Value / 1000000.0, 1);
	}

	private static string Tops(int tops)
	{
		return "Lên đến " + tops.ToString("N0", ViCulture()) + " AI TOPS (hãng công bố)";
	}

	private static GpuSpecRecord Family(string name, string codename, string arch, string process, string unitName, string unitLabel, string memType, string cc, bool laptop, string notes)
	{
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			ShaderUnitName = unitName,
			ShaderUnitLabel = unitLabel,
			MemoryType = memType,
			CudaComputeCapability = cc,
			IsLaptop = laptop,
			IsFamily = true,
			CountsKnown = false,
			Notes = (string.IsNullOrEmpty(notes) ? "Device ID dùng chung cho nhiều SKU khác số nhân / xung / bus - chỉ biết chắc die và kiến trúc. Tên thật do driver báo sẽ chọn đúng SKU." : (notes + " Device ID dùng chung cho nhiều SKU khác số nhân / xung / bus - chỉ biết chắc die và kiến trúc. Tên thật do driver báo sẽ chọn đúng SKU."))
		};
	}

	private static GpuSpecRecord Xe2(string name, string codename, string arch, string process, double? transistorsM, double? tdp, int xeCores, int? rops, double? boostMhz, string memType, int? busBits, double? bandwidth, double? int8Tops, bool laptop, string notes, params string[] aliases)
	{
		int value = xeCores * 128;
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			TransistorsMillion = transistorsM,
			TdpWatts = tdp,
			ShaderUnitName = "Shading Units",
			ShadersCount = value,
			RopsCount = rops,
			TmusCount = xeCores * 8,
			Fp32Tflops = Tflops(value, boostMhz),
			BoostClockMhz = boostMhz,
			MemoryType = memType,
			BusWidthBits = busBits,
			BandwidthGbps = bandwidth,
			RtCores = xeCores,
			TensorCores = xeCores * 16,
			TensorCoreGen = "XMX",
			EstimatedInt8Tops = int8Tops,
			CudaCores = xeCores,
			ShaderUnitLabel = "Xe Cores",
			IsLaptop = laptop,
			Notes = notes,
			Aliases = NormAliases(aliases)
		};
	}

	private static GpuSpecRecord AppleGpu(string name, string chip, string process, int gpuCores, double? fp32, string mem, int? bus, double? bandwidth, bool hwRt, params string[] aliases)
	{
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = chip,
			Architecture = "Apple GPU (Apple Silicon " + chip + ")",
			ProcessNm = process,
			ShaderUnitName = "ALUs (128 / nhân GPU)",
			ShadersCount = gpuCores * 128,
			Fp32Tflops = fp32,
			MemoryType = mem,
			BusWidthBits = bus,
			BandwidthGbps = bandwidth,
			RtCores = (hwRt ? gpuCores : 0),
			RtCoreGen = (hwRt ? "Apple Gen 1" : null),
			TensorCores = 0,
			CudaCores = gpuCores,
			ShaderUnitLabel = "GPU Cores",
			IsLaptop = true,
			Notes = "Cấu hình nhân GPU tối đa của chip " + chip + " (bản cắt nhân có ít hơn). Windows Boot Camp chỉ hỗ trợ Mac chip Intel. Trên Mac Apple Silicon, Windows chạy trong máy ảo nên GPU thường hiện dưới dạng card ảo; bản ghi này dùng khi tên GPU Apple xuất hiện.",
			Aliases = NormAliases(aliases)
		};
	}

	private static void AddIdsByNameDie(Builder b, uint vendor, string commercialName, string codename, params uint[] deviceIds)
	{
		foreach (KeyValuePair<uint, GpuSpecRecord> record in b.Records)
		{
			if (record.Key == vendor && string.Equals(record.Value.CommercialName, commercialName, StringComparison.Ordinal) && string.Equals(record.Value.Codename, codename, StringComparison.Ordinal))
			{
				AddIds(b, vendor, record.Value, deviceIds);
				break;
			}
		}
	}

	private static void AddExtendedCatalog(Builder t)
	{
		AddNvidiaPascal(t);
		AddNvidiaTuring(t);
		AddNvidiaAmpere(t);
		AddNvidiaAda(t);
		AddNvidiaBlackwell(t);
		AddAmd(t);
		AddIntel(t);
		AddQualcommApple(t);
	}

	private static void AddNvidiaPascal(Builder t)
	{
		Add(t, 4318u, Nv("NVIDIA GeForce MX150", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 25.0, 384, 24, 16, 1469.0, 1532.0, "GDDR5", 64, 48.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU dòng MX: TGP và xung thay đổi theo máy; dòng MX không có bộ mã hóa NVENC. Device ID 0x1C90 là biến thể dùng chip GP107.").Extend("10W – 25W (bản 10W xung thấp hơn)", "PCIe 3.0 x4"), 7440u, 7442u, 7312u);
		Add(t, 4318u, Nv("NVIDIA GeForce MX230", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 10.0, 256, 16, 8, 1519.0, 1531.0, "GDDR5", 64, 48.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU dòng MX: TGP và xung thay đổi theo máy; dòng MX không có bộ mã hóa NVENC.").Extend("~10W", "PCIe 3.0 x4"), 7441u);
		Add(t, 4318u, Nv("NVIDIA GeForce MX250", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 25.0, 384, 24, 16, 1518.0, 1582.0, "GDDR5", 64, 56.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU dòng MX: TGP và xung thay đổi theo máy; dòng MX không có bộ mã hóa NVENC.").Extend("10W – 25W", "PCIe 3.0 x4"), 7443u, 7506u);
		Add(t, 4318u, Nv("NVIDIA GeForce MX330", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 25.0, 384, 24, 16, 1531.0, 1594.0, "GDDR5", 64, 56.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU dòng MX: TGP và xung thay đổi theo máy; dòng MX không có bộ mã hóa NVENC.").Extend("10W – 25W", "PCIe 3.0 x4"), 7446u, 7510u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce MX350", 7316u, 7318u);
		Add(t, 4318u, Nv("NVIDIA GeForce GTX 1050 Laptop GPU", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 75.0, 640, 40, 32, 1354.0, 1493.0, "GDDR5", 128, 112.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.").Extend("40W – 75W (gồm bản Max-Q)", "PCIe 3.0 x16"), 7309u, 7314u, 7373u, 7313u, 7202u, 7266u);
		Add(t, 4318u, Nv("NVIDIA GeForce GTX 1050 Ti Laptop GPU", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 75.0, 768, 48, 32, 1493.0, 1620.0, "GDDR5", 128, 112.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.").Extend("40W – 75W (gồm bản Max-Q)", "PCIe 3.0 x16"), 7308u, 7311u, 7372u, 7201u, 7265u);
		Add(t, 4318u, Nv("NVIDIA GeForce GTX 1060 Laptop GPU", "GP106", "Pascal", "16nm (TSMC 16FF)", 4400.0, 80.0, 1280, 80, 48, 1404.0, 1670.0, "GDDR5", 192, 192.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.").Extend("60W – 80W (gồm bản Max-Q)", "PCIe 3.0 x16"), 7200u, 7203u, 7264u);
		Add(t, 4318u, Nv("NVIDIA GeForce GTX 1050 3GB", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 75.0, 768, 48, 24, 1392.0, 1518.0, "GDDR5", 96, 84.0, "6.1", 0, 0, null, null, laptop: false), 7299u);
		GpuSpecRecord gpuSpecRecord = Nv("NVIDIA GeForce GTX 1060 6GB", "GP106", "Pascal", "16nm (TSMC 16FF)", 4400.0, 120.0, 1280, 80, 48, 1506.0, 1708.0, "GDDR5", 192, 192.0, "6.1", 0, 0, null, null, laptop: false);
		double? vramGb = 6.0;
		Add(t, 4318u, gpuSpecRecord.Extend(null, null, null, null, null, null, vramGb), 7171u, 7174u);
		GpuSpecRecord gpuSpecRecord2 = Nv("NVIDIA GeForce GTX 1060 3GB", "GP106", "Pascal", "16nm (TSMC 16FF)", 4400.0, 120.0, 1152, 72, 48, 1506.0, 1708.0, "GDDR5", 192, 192.0, "6.1", 0, 0, null, null, laptop: false);
		vramGb = 3.0;
		Add(t, 4318u, gpuSpecRecord2.Extend(null, null, null, null, null, null, vramGb), 7170u);
		Add(t, 4318u, Nv("NVIDIA GeForce GT 1030", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 30.0, 384, 24, 16, 1228.0, 1468.0, "GDDR5", 64, 48.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, "PCIe 3.0 x4"), 7425u);
		Add(t, 4318u, Nv("NVIDIA Quadro P400", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 30.0, 256, 16, 16, 1228.0, 1252.0, "GDDR5", 64, 32.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 2.0), 7347u);
		Add(t, 4318u, Nv("NVIDIA Quadro P600", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 40.0, 384, 24, 16, 1329.0, 1557.0, "GDDR5", 128, 64.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 2.0), 7346u);
		Add(t, 4318u, Nv("NVIDIA Quadro P620", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 40.0, 512, 32, 16, 1266.0, 1354.0, "GDDR5", 128, 80.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 2.0), 7350u);
		Add(t, 4318u, Nv("NVIDIA Quadro P1000", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 47.0, 640, 40, 32, 1266.0, 1480.0, "GDDR5", 128, 80.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 4.0), 7345u, 7419u);
		Add(t, 4318u, Nv("NVIDIA Quadro P2000", "GP106", "Pascal", "16nm (TSMC 16FF)", 4400.0, 75.0, 1024, 64, 40, 1076.0, 1480.0, "GDDR5", 160, 140.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 5.0), 7216u, 7418u);
		Add(t, 4318u, Nv("NVIDIA Quadro P2200", "GP106", "Pascal", "16nm (TSMC 16FF)", 4400.0, 75.0, 1280, 80, 40, 1000.0, 1493.0, "GDDR5X", 160, 200.0, "6.1", 0, 0, null, null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 5.0), 7217u);
		Add(t, 4318u, Nv("NVIDIA Quadro P500 Mobile", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 18.0, 256, 16, 16, 1455.0, 1519.0, "GDDR5", 64, 40.0, "6.1", 0, 0, null, null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~18W", "PCIe 3.0 x4", null, workstation: true, ecc: false), 7475u);
		Add(t, 4318u, Nv("NVIDIA Quadro P520", "GP108", "Pascal", "14nm (Samsung 14LPP)", 1850.0, 18.0, 384, 24, 16, 1303.0, 1493.0, "GDDR5", 64, 48.0, "6.1", 0, 0, null, null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~18W", "PCIe 3.0 x4", null, workstation: true, ecc: false), 7476u);
		Add(t, 4318u, Nv("NVIDIA Quadro P600 Mobile", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 25.0, 384, 24, 16, 1430.0, 1620.0, "GDDR5", 128, 80.0, "6.1", 0, 0, null, null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~25W", null, null, workstation: true, ecc: false), 7356u);
		Add(t, 4318u, Nv("NVIDIA Quadro P1000 Mobile", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 40.0, 512, 32, 16, 1493.0, 1519.0, "GDDR5", 128, 96.0, "6.1", 0, 0, null, null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~40W", null, null, workstation: true, ecc: false), 7355u);
		Add(t, 4318u, Nv("NVIDIA Quadro P2000 Mobile", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 50.0, 768, 48, 32, 1557.0, 1607.0, "GDDR5", 128, 96.0, "6.1", 0, 0, null, null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~50W", null, null, workstation: true, ecc: false), 7354u);
	}

	private static void AddNvidiaTuring(Builder t)
	{
		Add(t, 4318u, Nv("NVIDIA T500", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 25.0, 896, 56, 32, 1365.0, 1695.0, "GDDR6", 64, 80.0, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV. Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("18W – 25W (tùy thiết kế máy)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8123u);
		Add(t, 4318u, Nv("NVIDIA T550 Laptop GPU", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 23.0, 1024, 64, 32, 1065.0, 1665.0, "GDDR6", 64, 112.0, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV. Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("~23W (tùy thiết kế máy)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8119u);
		Add(t, 4318u, Nv("NVIDIA T600 Laptop GPU", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 40.0, 896, 56, 32, 780.0, 1410.0, "GDDR6", 128, 160.0, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV. Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 40W (tùy thiết kế máy)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8118u, 8122u);
		Add(t, 4318u, Nv("NVIDIA T1200 Laptop GPU", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 35.0, 1024, 64, 32, 855.0, 1425.0, "GDDR6", 128, 160.0, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV. Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("18W – 35W (tùy thiết kế máy)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8124u);
		Add(t, 4318u, Nv("NVIDIA Quadro T1000 Mobile", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 50.0, 896, 56, 32, 1395.0, 1455.0, "GDDR5 / GDDR6", 128, null, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV. Băng thông phụ thuộc loại VRAM (GDDR5 128 GB/s hoặc GDDR6 160 GB/s).").Extend("40W – 50W (tùy thiết kế máy)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8112u, 8121u, 8185u);
		Add(t, 4318u, Nv("NVIDIA Quadro T2000 Mobile", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 60.0, 1024, 64, 32, 1575.0, 1785.0, "GDDR5", 128, 112.0, "7.5", 0, 0, null, null, laptop: true, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV.").Extend("40W – 60W (gồm bản Max-Q)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8120u);
		Add(t, 4318u, Nv("NVIDIA T400", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 30.0, 384, 24, 16, 420.0, 1425.0, "GDDR6", 64, 80.0, "7.5", 0, 0, null, null, laptop: false, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV.").Extend(null, "PCIe 3.0 x16", null, workstation: true, ecc: false), 8178u);
		Add(t, 4318u, Nv("NVIDIA T600", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 40.0, 640, 40, 32, 735.0, 1335.0, "GDDR6", 128, 160.0, "7.5", 0, 0, null, null, laptop: false, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV.").Extend(null, "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 8113u);
		Add(t, 4318u, Nv("NVIDIA T1000 8GB", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 50.0, 896, 56, 32, 1065.0, 1395.0, "GDDR6", 128, 160.0, "7.5", 0, 0, null, null, laptop: false, "Dòng NVIDIA T-series (Quadro) chip TU117: không có RT Core / Tensor Core, có NVENC thế hệ 6, driver RTX Enterprise chứng nhận ISV.").Extend(null, "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 8176u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce MX450", 8087u, 8088u, 8092u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce MX550", 8095u, 8096u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce GTX 1650", 8584u, 7946u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce GTX 1650 Laptop GPU", 8153u, 8157u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 2070 Laptop GPU", 7956u, 8016u);
		GpuSpecRecord gpuSpecRecord = Nv("NVIDIA GeForce GTX 1630", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 75.0, 512, 32, 16, 1740.0, 1785.0, "GDDR6", 64, 96.0, "7.5", 0, 0, null, null, laptop: false);
		double? vramGb = 4.0;
		Add(t, 4318u, gpuSpecRecord.Extend(null, "PCIe 3.0 x16", null, null, null, null, vramGb), 8067u);
		GpuSpecRecord gpuSpecRecord2 = Nv("NVIDIA GeForce GTX 1650 SUPER", "TU116", "Turing", "12nm (TSMC 12FFN)", 6600.0, 100.0, 1280, 80, 32, 1530.0, 1725.0, "GDDR6", 128, 192.0, "7.5", 0, 0, null, null, laptop: false);
		vramGb = 4.0;
		Add(t, 4318u, gpuSpecRecord2.Extend(null, null, null, null, null, null, vramGb), 8583u);
		GpuSpecRecord gpuSpecRecord3 = Nv("NVIDIA GeForce GTX 1660", "TU116", "Turing", "12nm (TSMC 12FFN)", 6600.0, 120.0, 1408, 88, 48, 1530.0, 1785.0, "GDDR5", 192, 192.0, "7.5", 0, 0, null, null, laptop: false);
		vramGb = 6.0;
		Add(t, 4318u, gpuSpecRecord3.Extend(null, null, null, null, null, null, vramGb), 8580u);
		GpuSpecRecord gpuSpecRecord4 = Nv("NVIDIA GeForce GTX 1660 SUPER", "TU116", "Turing", "12nm (TSMC 12FFN)", 6600.0, 125.0, 1408, 88, 48, 1530.0, 1785.0, "GDDR6", 192, 336.0, "7.5", 0, 0, null, null, laptop: false);
		vramGb = 6.0;
		Add(t, 4318u, gpuSpecRecord4.Extend(null, null, null, null, null, null, vramGb), 8644u, 7945u);
		GpuSpecRecord gpuSpecRecord5 = Nv("NVIDIA GeForce GTX 1660 Ti", "TU116", "Turing", "12nm (TSMC 12FFN)", 6600.0, 120.0, 1536, 96, 48, 1500.0, 1770.0, "GDDR6", 192, 288.0, "7.5", 0, 0, null, null, laptop: false);
		vramGb = 6.0;
		Add(t, 4318u, gpuSpecRecord5.Extend(null, null, null, null, null, null, vramGb), 8578u);
		GpuSpecRecord gpuSpecRecord6 = Nv("NVIDIA GeForce RTX 2060 SUPER", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 175.0, 2176, 136, 64, 1470.0, 1650.0, "GDDR6", 256, 448.0, "7.5", 34, 272, "Gen 2", null, laptop: false);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord6.Extend(null, null, null, null, null, null, vramGb), 7942u, 8002u, 8007u);
		GpuSpecRecord gpuSpecRecord7 = Nv("NVIDIA GeForce RTX 2060 12GB", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 184.0, 2176, 136, 48, 1470.0, 1650.0, "GDDR6", 192, 336.0, "7.5", 34, 272, "Gen 2", null, laptop: false);
		vramGb = 12.0;
		Add(t, 4318u, gpuSpecRecord7.Extend(null, null, null, null, null, null, vramGb), 7939u);
		GpuSpecRecord gpuSpecRecord8 = Nv("NVIDIA GeForce RTX 2070", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 175.0, 2304, 144, 64, 1410.0, 1620.0, "GDDR6", 256, 448.0, "7.5", 36, 288, "Gen 2", null, laptop: false);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord8.Extend(null, null, null, null, null, null, vramGb), 7938u, 7943u);
		GpuSpecRecord gpuSpecRecord9 = Nv("NVIDIA GeForce RTX 2070 SUPER", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 215.0, 2560, 160, 64, 1605.0, 1770.0, "GDDR6", 256, 448.0, "7.5", 40, 320, "Gen 2", null, laptop: false);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord9.Extend(null, null, null, null, null, null, vramGb), 7812u, 7874u, 7879u);
		GpuSpecRecord gpuSpecRecord10 = Nv("NVIDIA GeForce RTX 2080", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 215.0, 2944, 184, 64, 1515.0, 1710.0, "GDDR6", 256, 448.0, "7.5", 46, 368, "Gen 2", null, laptop: false);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord10.Extend(null, null, null, null, null, null, vramGb), 7810u, 7815u);
		GpuSpecRecord gpuSpecRecord11 = Nv("NVIDIA GeForce RTX 2080 SUPER", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 250.0, 3072, 192, 64, 1650.0, 1815.0, "GDDR6", 256, 496.0, "7.5", 48, 384, "Gen 2", null, laptop: false);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord11.Extend(null, null, null, null, null, null, vramGb), 7809u);
		GpuSpecRecord gpuSpecRecord12 = Nv("NVIDIA GeForce RTX 2080 Ti", "TU102", "Turing", "12nm (TSMC 12FFN)", 18600.0, 250.0, 4352, 272, 88, 1350.0, 1545.0, "GDDR6", 352, 616.0, "7.5", 68, 544, "Gen 2", null, laptop: false);
		vramGb = 11.0;
		Add(t, 4318u, gpuSpecRecord12.Extend(null, null, null, null, null, null, vramGb), 7684u, 7687u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 3000", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 80.0, 1920, 120, 48, null, 1380.0, "GDDR6", 192, 336.0, "7.5", 30, 240, "Gen 2", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("60W – 80W (gồm bản Max-Q)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 6.0), 7990u, 8054u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 4000 Mobile", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 110.0, 2560, 160, 64, null, 1560.0, "GDDR6", 256, 448.0, "7.5", 40, 320, "Gen 2", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 110W (gồm bản Max-Q)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 7862u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 5000 Mobile", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 110.0, 3072, 192, 64, null, 1530.0, "GDDR6", 256, 448.0, "7.5", 48, 384, "Gen 2", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 110W (gồm bản Max-Q)", "PCIe 3.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 16.0), 7861u, 7925u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 4000", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 160.0, 2304, 144, 64, 1005.0, 1545.0, "GDDR6", 256, 416.0, "7.5", 36, 288, "Gen 2", null, laptop: false).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 8.0), 7857u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 5000", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 230.0, 3072, 192, 64, 1620.0, 1815.0, "GDDR6 (ECC)", 256, 448.0, "7.5", 48, 384, "Gen 2", null, laptop: false).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: 16.0), 7856u);
		Add(t, 4318u, Nv("NVIDIA Quadro RTX 6000 / 8000", "TU102", "Turing", "12nm (TSMC 12FFN)", 18600.0, 295.0, 4608, 288, 96, 1440.0, 1770.0, "GDDR6 (ECC)", 384, 672.0, "7.5", 72, 576, "Gen 2", null, laptop: false, "RTX 6000 (24GB) và RTX 8000 (48GB) dùng chung cấu hình nhân.").Extend(null, null, null, workstation: true, ecc: true), 7728u, 7734u, 7800u);
	}

	private static void AddNvidiaAmpere(Builder t)
	{
		GpuSpecRecord gpuSpecRecord = Nv("NVIDIA GeForce RTX 3090", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 350.0, 10496, 328, 112, 1395.0, 1695.0, "GDDR6X", 384, 936.0, "8.6", 82, 328, "Gen 3", I8(328, 1695.0), laptop: false);
		double? vramGb = 24.0;
		Add(t, 4318u, gpuSpecRecord.Extend(null, null, null, null, null, null, vramGb), 8708u);
		GpuSpecRecord gpuSpecRecord2 = Nv("NVIDIA GeForce RTX 3090 Ti", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 450.0, 10752, 336, 112, 1560.0, 1860.0, "GDDR6X", 384, 1008.0, "8.6", 84, 336, "Gen 3", I8(336, 1860.0), laptop: false);
		vramGb = 24.0;
		Add(t, 4318u, gpuSpecRecord2.Extend(null, null, null, null, null, null, vramGb), 8707u);
		GpuSpecRecord gpuSpecRecord3 = Nv("NVIDIA GeForce RTX 3080 Ti", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 350.0, 10240, 320, 112, 1365.0, 1665.0, "GDDR6X", 384, 912.0, "8.6", 80, 320, "Gen 3", I8(320, 1665.0), laptop: false);
		vramGb = 12.0;
		Add(t, 4318u, gpuSpecRecord3.Extend(null, null, null, null, null, null, vramGb), 8712u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 3070 Ti", 8711u, 9356u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 3070", 9357u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 3060 Ti", 9358u, 9236u);
		AddIdsByNameDie(t, 4318u, "NVIDIA GeForce RTX 3060 12GB", "GA106", 9473u, 9540u);
		AddIdsByNameDie(t, 4318u, "NVIDIA GeForce RTX 3050 8GB", "GA106", 9480u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 3050 Laptop GPU", 9643u);
		GpuSpecRecord gpuSpecRecord4 = Nv("NVIDIA GeForce RTX 3050 6GB Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 95.0, 2560, 80, 32, null, null, "GDDR6", 96, 168.0, "8.6", 20, 80, "Gen 3", null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.");
		vramGb = 6.0;
		Add(t, 4318u, gpuSpecRecord4.Extend("35W – 95W (tùy thiết kế máy)", "PCIe 4.0 x8", null, null, null, null, vramGb), 9644u, 9708u);
		GpuSpecRecord gpuSpecRecord5 = Nv("NVIDIA GeForce RTX 2050", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 45.0, 2048, 64, 32, 1155.0, 1477.0, "GDDR6", 64, 112.0, "8.6", 16, 64, "Gen 3", I8(64, 1477.0), laptop: true, "Laptop GPU: tên RTX 20 nhưng dùng chip Ampere GA107 (bus 64-bit).");
		vramGb = 4.0;
		Add(t, 4318u, gpuSpecRecord5.Extend("30W – 45W", "PCIe 4.0 x8", null, null, null, null, vramGb), 9641u, 9645u, 9709u);
		Add(t, 4318u, Nv("NVIDIA RTX A500 Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 60.0, 2048, 64, 32, null, null, "GDDR6", 64, 112.0, "8.6", 16, 64, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("20W – 60W (tùy thiết kế máy)", "PCIe 4.0 x16 / x8 (tùy thiết kế máy)", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 9659u, 9661u);
		Add(t, 4318u, Nv("NVIDIA RTX A1000 Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 95.0, 2048, 64, 32, null, null, "GDDR6", 128, 224.0, "8.6", 16, 64, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 95W (tùy thiết kế máy)", "PCIe 4.0 x16 / x8 (tùy thiết kế máy)", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 9657u);
		Add(t, 4318u, Nv("NVIDIA RTX A1000 6GB Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 95.0, 2560, 80, null, null, null, "GDDR6", 96, 168.0, "8.6", 20, 80, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 95W (tùy thiết kế máy)", null, null, workstation: true, ecc: false, display: null, vramGb: 6.0), 9660u);
		Add(t, 4318u, Nv("NVIDIA RTX A2000 Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 95.0, 2560, 80, 32, null, null, "GDDR6", 128, 224.0, "8.6", 20, 80, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 95W (tùy thiết kế máy)", "PCIe 4.0 x16 / x8 (tùy thiết kế máy)", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 9656u);
		Add(t, 4318u, Nv("NVIDIA RTX A2000 8GB Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 95.0, 2560, 80, 32, null, null, "GDDR6", 128, 224.0, "8.6", 20, 80, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 95W (tùy thiết kế máy)", null, null, workstation: true, ecc: false, display: null, vramGb: 8.0), 9658u);
		Add(t, 4318u, Nv("NVIDIA RTX A3000 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 130.0, 4096, 128, null, null, null, "GDDR6", 192, 264.0, "8.6", 32, 128, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("60W – 130W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 6.0), 9400u, 9403u);
		Add(t, 4318u, Nv("NVIDIA RTX A3000 12GB Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 130.0, 4096, 128, null, null, null, "GDDR6", 192, null, "8.6", 32, 128, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("60W – 130W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 12.0), 9401u);
		Add(t, 4318u, Nv("NVIDIA RTX A4000 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 140.0, 5120, 160, null, null, null, "GDDR6", 256, 384.0, "8.6", 40, 160, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 140W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 9399u);
		Add(t, 4318u, Nv("NVIDIA RTX A4500 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 140.0, 5888, 184, null, null, null, "GDDR6", 256, 512.0, "8.6", 46, 184, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 140W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 16.0), 9402u);
		Add(t, 4318u, Nv("NVIDIA RTX A5000 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 165.0, 6144, 192, null, null, null, "GDDR6", 256, 448.0, "8.6", 48, 192, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 165W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 16.0), 9398u);
		Add(t, 4318u, Nv("NVIDIA RTX A5500 Laptop GPU", "GA103", "Ampere", "8nm (Samsung 8N)", 22000.0, 165.0, 7424, 232, null, null, null, "GDDR6", 256, 512.0, "8.6", 58, 232, "Gen 3", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 165W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 16.0), 9272u);
		Add(t, 4318u, Nv("NVIDIA RTX A400", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 50.0, 768, 24, 16, 727.0, 1762.0, "GDDR6", 64, 96.0, "8.6", 6, 24, "Gen 3", I8(24, 1762.0), laptop: false).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 9650u);
		Add(t, 4318u, Nv("NVIDIA RTX A1000", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 50.0, 2304, 72, 32, 727.0, 1462.0, "GDDR6", 128, 192.0, "8.6", 18, 72, "Gen 3", I8(72, 1462.0), laptop: false).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 9648u);
		Add(t, 4318u, Nv("NVIDIA RTX A4000", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 140.0, 6144, 192, 96, 735.0, 1560.0, "GDDR6 (ECC)", 256, 448.0, "8.6", 48, 192, "Gen 3", I8(192, 1560.0), laptop: false).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 16.0), 9392u, 9393u);
		Add(t, 4318u, Nv("NVIDIA RTX A4500", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 200.0, 7168, 224, 96, 1050.0, 1650.0, "GDDR6 (ECC)", 320, 640.0, "8.6", 56, 224, "Gen 3", I8(224, 1650.0), laptop: false).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: 20.0), 8754u);
		Add(t, 4318u, Nv("NVIDIA RTX A5000", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 230.0, 8192, 256, 96, 1170.0, 1695.0, "GDDR6 (ECC)", 384, 768.0, "8.6", 64, 256, "Gen 3", I8(256, 1695.0), laptop: false).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: 24.0), 8753u);
		Add(t, 4318u, Nv("NVIDIA RTX A5500", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 230.0, 10240, 320, 96, 1080.0, 1665.0, "GDDR6 (ECC)", 384, 768.0, "8.6", 80, 320, "Gen 3", I8(320, 1665.0), laptop: false).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: 24.0), 8755u);
		Add(t, 4318u, Nv("NVIDIA RTX A6000", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 300.0, 10752, 336, 112, 1410.0, 1800.0, "GDDR6 (ECC)", 384, 768.0, "8.6", 84, 336, "Gen 3", I8(336, 1800.0), laptop: false).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: 48.0), 8752u);
	}

	private static void AddNvidiaAda(Builder t)
	{
		GpuSpecRecord gpuSpecRecord = Nv("NVIDIA GeForce RTX 4090 D", "AD102", "Ada Lovelace", "4nm (TSMC 4N)", 76300.0, 425.0, 14592, 456, 176, 2280.0, 2520.0, "GDDR6X", 384, 1008.0, "8.9", 114, 456, "Gen 4", I8(456, 2520.0), laptop: false, "Phiên bản RTX 4090 cho thị trường Trung Quốc (cắt bớt nhân).");
		double? vramGb = 24.0;
		Add(t, 4318u, gpuSpecRecord.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb), 9861u);
		GpuSpecRecord gpuSpecRecord2 = Nv("NVIDIA GeForce RTX 4080 SUPER", "AD103", "Ada Lovelace", "4nm (TSMC 4N)", 45900.0, 320.0, 10240, 320, 112, 2295.0, 2550.0, "GDDR6X", 256, 736.0, "8.9", 80, 320, "Gen 4", I8(320, 2550.0), laptop: false);
		string aiTops = Tops(836);
		vramGb = 16.0;
		Add(t, 4318u, gpuSpecRecord2.Extend(null, "PCIe 4.0 x16", aiTops, null, null, null, vramGb), 9986u, 9987u);
		GpuSpecRecord gpuSpecRecord3 = Nv("NVIDIA GeForce RTX 4070 Ti SUPER", "AD103", "Ada Lovelace", "4nm (TSMC 4N)", 45900.0, 285.0, 8448, 264, 96, 2340.0, 2610.0, "GDDR6X", 256, 672.0, "8.9", 66, 264, "Gen 4", I8(264, 2610.0), laptop: false);
		string aiTops2 = Tops(706);
		vramGb = 16.0;
		Add(t, 4318u, gpuSpecRecord3.Extend(null, "PCIe 4.0 x16", aiTops2, null, null, null, vramGb), 9989u, 9865u);
		GpuSpecRecord gpuSpecRecord4 = Nv("NVIDIA GeForce RTX 4070 SUPER", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 220.0, 7168, 224, 80, 1980.0, 2475.0, "GDDR6X", 192, 504.0, "8.9", 56, 224, "Gen 4", I8(224, 2475.0), laptop: false);
		string aiTops3 = Tops(568);
		vramGb = 12.0;
		Add(t, 4318u, gpuSpecRecord4.Extend(null, "PCIe 4.0 x16", aiTops3, null, null, null, vramGb), 10115u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 4070", 9993u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 4060 Ti", 10120u);
		AddIdsByName(t, 4318u, "NVIDIA GeForce RTX 4060", 10248u);
		GpuSpecRecord gpuSpecRecord5 = Nv("NVIDIA GeForce RTX 3050 A Laptop GPU", "AD106 / AD107", "Ada Lovelace", "4nm (TSMC 4N)", null, 75.0, 2048, 64, 32, null, null, "GDDR6", 64, null, "8.9", 16, 64, "Gen 4", null, laptop: true, "Tên RTX 30 nhưng dùng chip Ada Lovelace (AD106 hoặc AD107 tùy lô), bus 64-bit. Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.");
		vramGb = 4.0;
		Add(t, 4318u, gpuSpecRecord5.Extend("35W – 75W (tùy thiết kế máy)", "PCIe 4.0 x8", null, null, null, null, vramGb), 10274u, 10403u, 10467u);
		Add(t, 4318u, Nv("NVIDIA RTX 500 Ada Generation Laptop GPU", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 60.0, 2048, 64, 32, null, null, "GDDR6", 64, 128.0, "8.9", 16, 64, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 60W (tùy thiết kế máy)", "PCIe 4.0 x8", workstation: true, ecc: false, aiTops: Tops(154), display: null, vramGb: 4.0), 10426u, 10427u);
		Add(t, 4318u, Nv("NVIDIA RTX 1000 Ada Generation Laptop GPU", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 140.0, 2560, 80, 32, null, null, "GDDR6", 96, 192.0, "8.9", 20, 80, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 140W (tùy thiết kế máy)", "PCIe 4.0 x8", workstation: true, ecc: false, aiTops: Tops(193), display: null, vramGb: 6.0), 10425u);
		Add(t, 4318u, Nv("NVIDIA RTX 2000 Ada Generation Laptop GPU", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 140.0, 3072, 96, 32, null, null, "GDDR6", 128, 256.0, "8.9", 24, 96, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 140W (tùy thiết kế máy)", "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 10424u);
		Add(t, 4318u, Nv("NVIDIA RTX 3000 Ada Generation Laptop GPU", "AD106", "Ada Lovelace", "4nm (TSMC 4N)", 22900.0, 140.0, 4608, 144, 48, null, null, "GDDR6", 128, 256.0, "8.9", 36, 144, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("35W – 140W (Dynamic Boost tùy thiết kế máy)", "PCIe 4.0 x8", workstation: true, ecc: false, aiTops: Tops(319), display: null, vramGb: 8.0), 10296u);
		Add(t, 4318u, Nv("NVIDIA RTX 3500 Ada Generation Laptop GPU", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 140.0, 5120, 160, 64, null, null, "GDDR6", 192, 432.0, "8.9", 40, 160, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("60W – 140W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 12.0), 10171u);
		Add(t, 4318u, Nv("NVIDIA RTX 4000 Ada Generation Laptop GPU", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 175.0, 7424, 232, 80, null, null, "GDDR6", 192, 432.0, "8.9", 58, 232, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("60W – 175W (tùy thiết kế máy)", "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 12.0), 10170u);
		Add(t, 4318u, Nv("NVIDIA RTX 5000 Ada Generation Laptop GPU", "AD103", "Ada Lovelace", "4nm (TSMC 4N)", 45900.0, 175.0, 9728, 304, 112, null, null, "GDDR6", 256, 576.0, "8.9", 76, 304, "Gen 4", null, laptop: true, "Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend("80W – 175W (tùy thiết kế máy)", "PCIe 4.0 x16", workstation: true, ecc: false, aiTops: Tops(682), display: null, vramGb: 16.0), 10032u);
		Add(t, 4318u, Nv("NVIDIA RTX 4000 Ada Generation", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 130.0, 6144, 192, 80, 1500.0, 2175.0, "GDDR6 (ECC)", 160, 360.0, "8.9", 48, 192, "Gen 4", I8(192, 2175.0), laptop: false).Extend(null, "PCIe 4.0 x16", workstation: true, ecc: true, aiTops: Tops(327), display: null, vramGb: 20.0), 10162u);
		Add(t, 4318u, Nv("NVIDIA RTX 4000 SFF Ada Generation", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 70.0, 6144, 192, 80, 720.0, 1565.0, "GDDR6 (ECC)", 160, 280.0, "8.9", 48, 192, "Gen 4", I8(192, 1565.0), laptop: false).Extend(null, "PCIe 4.0 x16", workstation: true, ecc: true, aiTops: Tops(307), display: null, vramGb: 20.0), 10160u);
		Add(t, 4318u, Nv("NVIDIA RTX 4500 Ada Generation", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 210.0, 7680, 240, 80, 2070.0, 2580.0, "GDDR6 (ECC)", 192, 432.0, "8.9", 60, 240, "Gen 4", I8(240, 2580.0), laptop: false).Extend(null, "PCIe 4.0 x16", workstation: true, ecc: true, aiTops: Tops(634), display: null, vramGb: 24.0), 10161u);
		Add(t, 4318u, Nv("NVIDIA RTX 5000 Ada Generation", "AD102", "Ada Lovelace", "4nm (TSMC 4N)", 76300.0, 250.0, 12800, 400, 160, 1155.0, 2550.0, "GDDR6 (ECC)", 256, 576.0, "8.9", 100, 400, "Gen 4", I8(400, 2550.0), laptop: false).Extend(null, "PCIe 4.0 x16", workstation: true, ecc: true, aiTops: Tops(1044), display: null, vramGb: 32.0), 9906u);
		Add(t, 4318u, Nv("NVIDIA RTX 6000 Ada Generation", "AD102", "Ada Lovelace", "4nm (TSMC 4N)", 76300.0, 300.0, 18176, 568, 192, 915.0, 2505.0, "GDDR6 (ECC)", 384, 960.0, "8.9", 142, 568, "Gen 4", I8(568, 2505.0), laptop: false).Extend(null, "PCIe 4.0 x16", workstation: true, ecc: true, aiTops: Tops(1457), display: null, vramGb: 48.0), 9905u);
	}

	private static void AddNvidiaBlackwell(Builder t)
	{
		GpuSpecRecord gpuSpecRecord = Nv("NVIDIA GeForce RTX 5090", "GB202", "Blackwell", "4nm (TSMC 4N)", 92200.0, 575.0, 21760, 680, 176, 2017.0, 2407.0, "GDDR7", 512, 1792.0, "12.0", 170, 680, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops = Tops(3352);
		double? vramGb = 32.0;
		Add(t, 4318u, gpuSpecRecord.Extend(null, "PCIe 5.0 x16", aiTops, null, null, null, vramGb), 11141u, 11143u, 11148u);
		GpuSpecRecord gpuSpecRecord2 = Nv("NVIDIA GeForce RTX 5080", "GB203", "Blackwell", "4nm (TSMC 4N)", 45600.0, 360.0, 10752, 336, 112, 2295.0, 2617.0, "GDDR7", 256, 960.0, "12.0", 84, 336, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops2 = Tops(1801);
		vramGb = 16.0;
		Add(t, 4318u, gpuSpecRecord2.Extend(null, "PCIe 5.0 x16", aiTops2, null, null, null, vramGb), 11266u);
		GpuSpecRecord gpuSpecRecord3 = Nv("NVIDIA GeForce RTX 5070 Ti", "GB203", "Blackwell", "4nm (TSMC 4N)", 45600.0, 300.0, 8960, 280, 96, 2295.0, 2452.0, "GDDR7", 256, 896.0, "12.0", 70, 280, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops3 = Tops(1406);
		vramGb = 16.0;
		Add(t, 4318u, gpuSpecRecord3.Extend(null, "PCIe 5.0 x16", aiTops3, null, null, null, vramGb), 11269u);
		GpuSpecRecord gpuSpecRecord4 = Nv("NVIDIA GeForce RTX 5070", "GB205", "Blackwell", "4nm (TSMC 4N)", 31100.0, 250.0, 6144, 192, null, 2325.0, 2512.0, "GDDR7", 192, 672.0, "12.0", 48, 192, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops4 = Tops(988);
		vramGb = 12.0;
		Add(t, 4318u, gpuSpecRecord4.Extend(null, "PCIe 5.0 x16", aiTops4, null, null, null, vramGb), 12036u, 11273u);
		Add(t, 4318u, Nv("NVIDIA GeForce RTX 5060 Ti", "GB206", "Blackwell", "4nm (TSMC 4N)", 21900.0, 180.0, 4608, 144, 48, 2407.0, 2572.0, "GDDR7", 128, 448.0, "12.0", 36, 144, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity). Có bản 8GB và 16GB cùng cấu hình nhân.").Extend(null, "PCIe 5.0 x8", Tops(759)), 11524u);
		GpuSpecRecord gpuSpecRecord5 = Nv("NVIDIA GeForce RTX 5060", "GB206", "Blackwell", "4nm (TSMC 4N)", 21900.0, 145.0, 3840, 120, 48, 2280.0, 2497.0, "GDDR7", 128, 448.0, "12.0", 30, 120, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops5 = Tops(614);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord5.Extend(null, "PCIe 5.0 x8", aiTops5, null, null, null, vramGb), 11525u, 12038u);
		GpuSpecRecord gpuSpecRecord6 = Nv("NVIDIA GeForce RTX 5050", "GB207", "Blackwell", "4nm (TSMC 4N)", 16900.0, 130.0, 2560, 80, 32, 2317.0, 2572.0, "GDDR6", 128, 320.0, "12.0", 20, 80, "Gen 5", null, laptop: false, "AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops6 = Tops(421);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord6.Extend(null, "PCIe 5.0 x8", aiTops6, null, null, null, vramGb), 11651u);
		GpuSpecRecord gpuSpecRecord7 = Nv("NVIDIA GeForce RTX 5090 Laptop GPU", "GB203", "Blackwell", "4nm (TSMC 4N)", 45600.0, 150.0, 10496, 328, null, null, null, "GDDR7", 256, 896.0, "12.0", 82, 328, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops7 = Tops(1824);
		vramGb = 24.0;
		Add(t, 4318u, gpuSpecRecord7.Extend("95W – 150W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x16", aiTops7, null, null, null, vramGb), 11288u, 11352u);
		GpuSpecRecord gpuSpecRecord8 = Nv("NVIDIA GeForce RTX 5080 Laptop GPU", "GB203", "Blackwell", "4nm (TSMC 4N)", 45600.0, 150.0, 7680, 240, null, null, null, "GDDR7", 256, 896.0, "12.0", 60, 240, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops8 = Tops(1334);
		vramGb = 16.0;
		Add(t, 4318u, gpuSpecRecord8.Extend("80W – 150W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x16", aiTops8, null, null, null, vramGb), 11289u, 11353u);
		GpuSpecRecord gpuSpecRecord9 = Nv("NVIDIA GeForce RTX 5070 Ti Laptop GPU", "GB205", "Blackwell", "4nm (TSMC 4N)", 31100.0, 115.0, 5888, 184, null, null, null, "GDDR7", 192, 672.0, "12.0", 46, 184, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops9 = Tops(992);
		vramGb = 12.0;
		Add(t, 4318u, gpuSpecRecord9.Extend("60W – 115W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x16 / x8 (tùy thiết kế máy)", aiTops9, null, null, null, vramGb), 12056u, 12120u);
		GpuSpecRecord gpuSpecRecord10 = Nv("NVIDIA GeForce RTX 5070 Laptop GPU", "GB206", "Blackwell", "4nm (TSMC 4N)", 21900.0, 100.0, 4608, 144, null, null, null, "GDDR7", 128, 384.0, "12.0", 36, 144, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops10 = Tops(798);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord10.Extend("50W – 100W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x8", aiTops10, null, null, null, vramGb), 11544u, 11608u);
		GpuSpecRecord gpuSpecRecord11 = Nv("NVIDIA GeForce RTX 5060 Laptop GPU", "GB206", "Blackwell", "4nm (TSMC 4N)", 21900.0, 100.0, 3328, 104, null, null, null, "GDDR7", 128, 384.0, "12.0", 26, 104, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops11 = Tops(572);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord11.Extend("45W – 100W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x8", aiTops11, null, null, null, vramGb), 11545u, 11609u);
		GpuSpecRecord gpuSpecRecord12 = Nv("NVIDIA GeForce RTX 5050 Laptop GPU", "GB207", "Blackwell", "4nm (TSMC 4N)", 16900.0, 100.0, 2560, 80, null, null, null, "GDDR7", 128, 384.0, "12.0", 20, 80, "Gen 5", null, laptop: true, "Laptop GPU Blackwell: NVIDIA chưa công bố xung cố định cho bản Laptop (phụ thuộc TGP), các ô xung để trống. AI TOPS là số NVIDIA công bố (FP4, có sparsity).");
		string aiTops12 = Tops(440);
		vramGb = 8.0;
		Add(t, 4318u, gpuSpecRecord12.Extend("45W – 100W (+ Dynamic Boost, tùy thiết kế máy)", "PCIe 5.0 x8", aiTops12, null, null, null, vramGb), 11672u, 11736u);
		string text = "Dòng NVIDIA RTX PRO Blackwell (Workstation, driver RTX Enterprise, chứng nhận ISV).";
		Add(t, 4318u, Family("NVIDIA RTX PRO 6000 Blackwell", "GB202", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7 (ECC)", "12.0", laptop: false, text).Extend(null, "PCIe 5.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 96.0), 11185u, 11188u, 11189u, 11186u, 11196u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 5000 Blackwell", "GB202", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7 (ECC)", "12.0", laptop: false, text).Extend(null, "PCIe 5.0 x16", null, workstation: true, ecc: true), 11187u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 4500 / 4000 Blackwell", "GB203", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7 (ECC)", "12.0", laptop: false, text).Extend(null, "PCIe 5.0 x16", null, workstation: true, ecc: true), 11313u, 11315u, 11316u, 11322u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 2000 Blackwell", "GB206", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7 (ECC)", "12.0", laptop: false, text).Extend(null, "PCIe 5.0 x8", null, workstation: true, ecc: true), 11568u);
		Add(t, 4318u, Family("NVIDIA RTX PRO Blackwell Generation Laptop GPU (GB203)", "GB203", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7", "12.0", laptop: true, text + " Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend(null, null, null, workstation: true, ecc: false), 11320u, 11321u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 3000 Blackwell Generation Laptop GPU", "GB205", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7", "12.0", laptop: true, text + " Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend(null, null, null, workstation: true, ecc: false), 12088u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 2000 Blackwell Generation Laptop GPU", "GB206", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7", "12.0", laptop: true, text + " Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend(null, null, null, workstation: true, ecc: false), 11577u);
		Add(t, 4318u, Family("NVIDIA RTX PRO 1000 / 500 Blackwell Generation Laptop GPU", "GB207", "Blackwell", "4nm (TSMC 4N)", "CUDA Cores", "CUDA Cores", "GDDR7", "12.0", laptop: true, text + " Dòng Workstation Laptop (driver NVIDIA RTX Enterprise): xung và TGP do hãng laptop cấu hình; bản Laptop không bật ECC cho VRAM.").Extend(null, null, null, workstation: true, ecc: false), 11704u, 11705u);
	}

	private static void AddAmd(Builder t)
	{
		Add(t, 4098u, Family("AMD Radeon RX 9070 Series (Navi 48)", "Navi 48", "RDNA 4", "4nm (TSMC N4P)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, "RX 9070 XT / 9070 / 9070 GRE."), 30032u);
		GpuSpecRecord gpuSpecRecord = Amd("AMD Radeon RX 9070 XT", "Navi 48", "RDNA 4", "4nm (TSMC N4P)", 53900.0, 304.0, 4096, 256, 128, 2400.0, 2970.0, "GDDR6", 256, 640.0, 64, 128, "AI Accelerator (RDNA 4)", laptop: false, null);
		double? vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord.Extend(null, "PCIe 5.0 x16", "Lên đến 1.557 AI TOPS (INT4 có sparsity, AMD công bố)", null, null, null, vramGb, "Gen 3"));
		GpuSpecRecord gpuSpecRecord2 = Amd("AMD Radeon RX 9070", "Navi 48", "RDNA 4", "4nm (TSMC N4P)", 53900.0, 220.0, 3584, 224, 128, 2070.0, 2520.0, "GDDR6", 256, 640.0, 56, 112, "AI Accelerator (RDNA 4)", laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord2.Extend(null, "PCIe 5.0 x16", "Lên đến 1.445 AI TOPS (INT4 có sparsity, AMD công bố)", null, null, null, vramGb, "Gen 3"));
		GpuSpecRecord gpuSpecRecord3 = Amd("AMD Radeon RX 9070 GRE", "Navi 48", "RDNA 4", "4nm (TSMC N4P)", 53900.0, 220.0, 3072, 192, 96, null, null, "GDDR6", 192, 576.0, 48, 96, "AI Accelerator (RDNA 4)", laptop: false, "Bản GRE: xung tham chiếu chưa thống nhất giữa các nguồn nên để trống.");
		vramGb = 12.0;
		Add(t, 4098u, gpuSpecRecord3.Extend(null, "PCIe 5.0 x16", null, null, null, null, vramGb, "Gen 3"));
		Add(t, 4098u, Family("AMD Radeon RX 9060 XT / 9050 (Navi 44)", "Navi 44", "RDNA 4", "4nm (TSMC N4P)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 30096u);
		Add(t, 4098u, Amd("AMD Radeon RX 9060 XT", "Navi 44", "RDNA 4", "4nm (TSMC N4P)", 29700.0, 160.0, 2048, 128, 64, 2530.0, 3130.0, "GDDR6", 128, 322.3, 32, 64, "AI Accelerator (RDNA 4)", laptop: false, "Có bản 8GB và 16GB cùng cấu hình nhân.").Extend(null, "PCIe 5.0 x16", "Lên đến 821 AI TOPS (INT4 có sparsity, AMD công bố)", null, null, null, null, "Gen 3"));
		Add(t, 4098u, Family("AMD Radeon RX 7900 Series (Navi 31)", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, "RX 7900 XTX / 7900 XT / 7900 GRE / 7900M."), 29772u);
		Add(t, 4098u, Family("AMD Radeon RX 7700 XT / 7800 XT (Navi 32)", "Navi 32", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29822u);
		GpuSpecRecord gpuSpecRecord4 = Amd("AMD Radeon RX 7800 XT", "Navi 32", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 28100.0, 263.0, 3840, 240, 96, 1295.0, 2430.0, "GDDR6", 256, 624.0, 60, 120, "WMMA AI Accelerator", laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord4.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord5 = Amd("AMD Radeon RX 7700 XT", "Navi 32", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 28100.0, 245.0, 3456, 216, 96, 1700.0, 2544.0, "GDDR6", 192, 432.0, 54, 108, "WMMA AI Accelerator", laptop: false, null);
		vramGb = 12.0;
		Add(t, 4098u, gpuSpecRecord5.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 7600 Series (Navi 33)", "Navi 33", "RDNA 3", "6nm (TSMC N6)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, "RX 7600 / 7600 XT / 7600M XT / 7600S / 7700S / PRO W7600."), 29824u);
		Add(t, 4098u, Family("AMD Radeon RX 7600M / 7600M XT (Navi 33)", "Navi 33", "RDNA 3", "6nm (TSMC N6)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: true, null), 29827u);
		Add(t, 4098u, Family("AMD Radeon RX 7400 / 7300 / PRO W7400 (Navi 33)", "Navi 33", "RDNA 3", "6nm (TSMC N6)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29849u);
		Add(t, 4098u, Family("AMD Radeon RX 6800 / 6800 XT / 6900 XT (Navi 21)", "Navi 21", "RDNA 2", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29631u);
		GpuSpecRecord gpuSpecRecord6 = Amd("AMD Radeon RX 6950 XT", "Navi 21", "RDNA 2", "7nm (TSMC N7)", 26800.0, 335.0, 5120, 320, 128, 1925.0, 2310.0, "GDDR6", 256, 576.0, 80, 0, null, laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord6.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb), 29605u);
		GpuSpecRecord gpuSpecRecord7 = Amd("AMD Radeon RX 6900 XT", "Navi 21", "RDNA 2", "7nm (TSMC N7)", 26800.0, 300.0, 5120, 320, 128, 1825.0, 2250.0, "GDDR6", 256, 512.0, 80, 0, null, laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord7.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb), 29615u);
		GpuSpecRecord gpuSpecRecord8 = Amd("AMD Radeon RX 6800 XT", "Navi 21", "RDNA 2", "7nm (TSMC N7)", 26800.0, 300.0, 4608, 288, 128, 1825.0, 2250.0, "GDDR6", 256, 512.0, 72, 0, null, laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord8.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord9 = Amd("AMD Radeon RX 6800", "Navi 21", "RDNA 2", "7nm (TSMC N7)", 26800.0, 250.0, 3840, 240, 96, 1700.0, 2105.0, "GDDR6", 256, 512.0, 60, 0, null, laptop: false, null);
		vramGb = 16.0;
		Add(t, 4098u, gpuSpecRecord9.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 6700 / 6700 XT / 6750 XT / 6800M / 6850M XT (Navi 22)", "Navi 22", "RDNA 2", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29663u);
		GpuSpecRecord gpuSpecRecord10 = Amd("AMD Radeon RX 6700 XT", "Navi 22", "RDNA 2", "7nm (TSMC N7)", 17200.0, 230.0, 2560, 160, 64, 2321.0, 2581.0, "GDDR6", 192, 384.0, 40, 0, null, laptop: false, null);
		vramGb = 12.0;
		Add(t, 4098u, gpuSpecRecord10.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord11 = Amd("AMD Radeon RX 6750 XT", "Navi 22", "RDNA 2", "7nm (TSMC N7)", 17200.0, 250.0, 2560, 160, 64, 2495.0, 2600.0, "GDDR6", 192, 432.0, 40, 0, null, laptop: false, null);
		vramGb = 12.0;
		Add(t, 4098u, gpuSpecRecord11.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord12 = Amd("AMD Radeon RX 6800M", "Navi 22", "RDNA 2", "7nm (TSMC N7)", 17200.0, 145.0, 2560, 160, 64, 2300.0, 2390.0, "GDDR6", 192, 384.0, 40, 0, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.");
		vramGb = 12.0;
		Add(t, 4098u, gpuSpecRecord12.Extend("145W+ (tùy thiết kế máy)", "PCIe 4.0 x16", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 6600 / 6600 XT / 6600M (Navi 23)", "Navi 23", "RDNA 2", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29695u);
		Add(t, 4098u, Family("AMD Radeon RX 6650 XT / 6700S / 6800S (Navi 23)", "Navi 23", "RDNA 2", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29679u);
		GpuSpecRecord gpuSpecRecord13 = Amd("AMD Radeon RX 6650 XT", "Navi 23", "RDNA 2", "7nm (TSMC N7)", 11060.0, 176.0, 2048, 128, 64, 2055.0, 2635.0, "GDDR6", 128, 280.0, 32, 0, null, laptop: false, null);
		vramGb = 8.0;
		Add(t, 4098u, gpuSpecRecord13.Extend(null, "PCIe 4.0 x8", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 6400 / 6500 XT / 6500M (Navi 24)", "Navi 24", "RDNA 2", "6nm (TSMC N6)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29759u);
		Add(t, 4098u, Amd("AMD Radeon RX 6500 XT", "Navi 24", "RDNA 2", "6nm (TSMC N6)", 5400.0, 107.0, 1024, 64, 32, 2310.0, 2815.0, "GDDR6", 64, 144.0, 16, 0, null, laptop: false, "Navi 24 không có bộ mã hóa video phần cứng.").Extend(null, "PCIe 4.0 x4"));
		GpuSpecRecord gpuSpecRecord14 = Amd("AMD Radeon RX 6400", "Navi 24", "RDNA 2", "6nm (TSMC N6)", 5400.0, 53.0, 768, 48, 32, 1923.0, 2321.0, "GDDR6", 64, 128.0, 12, 0, null, laptop: false, "Navi 24 không có bộ mã hóa video phần cứng.");
		vramGb = 4.0;
		Add(t, 4098u, gpuSpecRecord14.Extend(null, "PCIe 4.0 x4", null, null, null, null, vramGb));
		Add(t, 4098u, Amd("AMD Radeon RX 6500M", "Navi 24", "RDNA 2", "6nm (TSMC N6)", 5400.0, 50.0, 1024, 64, 32, null, null, "GDDR6", 64, null, 16, 0, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.").Extend("35W – 50W (tùy thiết kế máy)", "PCIe 4.0 x4"));
		Add(t, 4098u, Family("AMD Radeon RX 5600 XT / 5700 / 5700 XT (Navi 10)", "Navi 10", "RDNA 1", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29471u);
		GpuSpecRecord gpuSpecRecord15 = Amd("AMD Radeon RX 5700 XT", "Navi 10", "RDNA 1", "7nm (TSMC N7)", 10300.0, 225.0, 2560, 160, 64, 1605.0, 1905.0, "GDDR6", 256, 448.0, 0, 0, null, laptop: false, null);
		vramGb = 8.0;
		Add(t, 4098u, gpuSpecRecord15.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord16 = Amd("AMD Radeon RX 5700", "Navi 10", "RDNA 1", "7nm (TSMC N7)", 10300.0, 180.0, 2304, 144, 64, 1465.0, 1725.0, "GDDR6", 256, 448.0, 0, 0, null, laptop: false, null);
		vramGb = 8.0;
		Add(t, 4098u, gpuSpecRecord16.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord17 = Amd("AMD Radeon RX 5600 XT", "Navi 10", "RDNA 1", "7nm (TSMC N7)", 10300.0, 150.0, 2304, 144, 64, 1130.0, 1560.0, "GDDR6", 192, 288.0, 0, 0, null, laptop: false, null);
		vramGb = 6.0;
		Add(t, 4098u, gpuSpecRecord17.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		GpuSpecRecord gpuSpecRecord18 = Amd("AMD Radeon RX 5600M", "Navi 10", "RDNA 1", "7nm (TSMC N7)", 10300.0, 150.0, 2304, 144, 64, 1035.0, 1265.0, "GDDR6", 192, 288.0, 0, 0, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.");
		vramGb = 6.0;
		Add(t, 4098u, gpuSpecRecord18.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 5500 / 5500 XT / 5500M / Pro 5300M (Navi 14)", "Navi 14", "RDNA 1", "7nm (TSMC N7)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR6", null, laptop: false, null), 29504u);
		Add(t, 4098u, Amd("AMD Radeon RX 5500 XT", "Navi 14", "RDNA 1", "7nm (TSMC N7)", 6400.0, 130.0, 1408, 88, 32, 1607.0, 1845.0, "GDDR6", 128, 224.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x8"));
		GpuSpecRecord gpuSpecRecord19 = Amd("AMD Radeon RX 5500M", "Navi 14", "RDNA 1", "7nm (TSMC N7)", 6400.0, 85.0, 1408, 88, 32, 1327.0, 1645.0, "GDDR6", 128, 192.0, 0, 0, null, laptop: true, "Laptop GPU: TGP/xung thay đổi theo từng máy; số nào hãng không công bố cho bản Laptop được để trống thay vì đoán.");
		vramGb = 4.0;
		Add(t, 4098u, gpuSpecRecord19.Extend(null, "PCIe 4.0 x8", null, null, null, null, vramGb));
		Add(t, 4098u, Family("AMD Radeon RX 470 / 480 / 570 / 580 / 590 (Polaris)", "Polaris 10 / 20 / 30", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR5", null, laptop: false, null), 26591u);
		Add(t, 4098u, Amd("AMD Radeon RX 580", "Polaris 20", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 5700.0, 185.0, 2304, 144, 32, 1257.0, 1340.0, "GDDR5", 256, 256.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x16"));
		Add(t, 4098u, Amd("AMD Radeon RX 570", "Polaris 20", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 5700.0, 150.0, 2048, 128, 32, 1168.0, 1244.0, "GDDR5", 256, 224.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x16"));
		GpuSpecRecord gpuSpecRecord20 = Amd("AMD Radeon RX 590", "Polaris 30", "GCN 4 (Polaris)", "12nm (GlobalFoundries 12LP)", 5700.0, 175.0, 2304, 144, 32, 1469.0, 1545.0, "GDDR5", 256, 256.0, 0, 0, null, laptop: false, null);
		vramGb = 8.0;
		Add(t, 4098u, gpuSpecRecord20.Extend(null, "PCIe 3.0 x16", null, null, null, null, vramGb));
		Add(t, 4098u, Amd("AMD Radeon RX 480", "Polaris 10", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 5700.0, 150.0, 2304, 144, 32, 1120.0, 1266.0, "GDDR5", 256, 256.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x16"));
		Add(t, 4098u, Amd("AMD Radeon RX 470", "Polaris 10", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 5700.0, 120.0, 2048, 128, 32, 926.0, 1206.0, "GDDR5", 256, 211.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x16"));
		Add(t, 4098u, Amd("AMD Radeon RX 580 2048SP", "Polaris 20", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 5700.0, 150.0, 2048, 128, 32, null, 1284.0, "GDDR5", 256, 224.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x16"), 28639u);
		Add(t, 4098u, Family("AMD Radeon RX 460 / 560D / Pro 450-560X (Polaris 11)", "Polaris 11", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR5", null, laptop: false, null), 26607u);
		Add(t, 4098u, Family("AMD Radeon RX 550 640SP / RX 560 / 560X (Polaris 21)", "Polaris 21", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR5", null, laptop: false, null), 26623u);
		Add(t, 4098u, Amd("AMD Radeon RX 560", "Polaris 21", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 3000.0, 80.0, 1024, 64, 16, 1175.0, 1275.0, "GDDR5", 128, 112.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x8"));
		Add(t, 4098u, Amd("AMD Radeon RX 460", "Polaris 11", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 3000.0, 75.0, 896, 56, 16, 1090.0, 1200.0, "GDDR5", 128, 112.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x8"));
		Add(t, 4098u, Family("AMD Radeon 540 / 550 / RX 550 (Polaris 12 - Lexa)", "Polaris 12", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "GDDR5", null, laptop: false, null), 27039u);
		Add(t, 4098u, Amd("AMD Radeon RX 550", "Polaris 12", "GCN 4 (Polaris)", "14nm (GlobalFoundries 14LPP)", 2200.0, 50.0, 512, 32, 16, 1100.0, 1183.0, "GDDR5", 128, 112.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 3.0 x8"));
		Add(t, 4098u, Amd("AMD Radeon Pro W7900", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 57700.0, 295.0, 6144, 384, 192, 1855.0, 2495.0, "GDDR6 (ECC)", 384, 864.0, 96, 192, "WMMA AI Accelerator", laptop: false, null).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 48.0), 29768u, 29770u);
		Add(t, 4098u, Amd("AMD Radeon Pro W7800", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 57700.0, 260.0, 4480, 280, 128, 1855.0, 2499.0, "GDDR6 (ECC)", 256, 576.0, 70, 140, "WMMA AI Accelerator", laptop: false, null).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 32.0), 29790u, 29769u);
		Add(t, 4098u, Amd("AMD Radeon Pro W7700", "Navi 32", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 28100.0, 190.0, 3072, 192, 96, 1900.0, 2600.0, "GDDR6 (ECC)", 256, 576.0, 48, 96, "WMMA AI Accelerator", laptop: false, null).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 16.0), 29808u);
		Add(t, 4098u, Amd("AMD Radeon Pro W7600", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, 130.0, 2048, 128, 64, null, 2440.0, "GDDR6", 128, 288.0, 32, 64, "WMMA AI Accelerator", laptop: false, null).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0));
		Add(t, 4098u, Amd("AMD Radeon Pro W7500", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, 70.0, 1792, 112, 64, null, null, "GDDR6", 128, 172.0, 28, 56, "WMMA AI Accelerator", laptop: false, null).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 29833u);
		Add(t, 4098u, Amd("AMD Radeon Pro W6800", "Navi 21", "RDNA 2", "7nm (TSMC N7)", 26800.0, 250.0, 3840, 240, 96, 2075.0, 2320.0, "GDDR6 (ECC)", 256, 512.0, 60, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: true, display: null, vramGb: 32.0), 29603u);
		Add(t, 4098u, Amd("AMD Radeon Pro W6600", "Navi 23", "RDNA 2", "7nm (TSMC N7)", 11060.0, 100.0, 1792, 112, 64, 2331.0, 2903.0, "GDDR6", 128, 224.0, 28, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 29667u);
		Add(t, 4098u, Amd("AMD Radeon Pro W6400", "Navi 24", "RDNA 2", "6nm (TSMC N6)", 5400.0, 50.0, 768, 48, 32, 2039.0, 2331.0, "GDDR6", 64, 128.0, 12, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x4", null, workstation: true, ecc: false, display: null, vramGb: 4.0), 29730u);
		Add(t, 4098u, Amd("AMD Radeon Pro W5700", "Navi 10", "RDNA 1", "7nm (TSMC N7)", 10300.0, 205.0, 2304, 144, 64, null, 1930.0, "GDDR6", 256, 448.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x16", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 29458u);
		Add(t, 4098u, Amd("AMD Radeon Pro W5500", "Navi 14", "RDNA 1", "7nm (TSMC N7)", 6400.0, 125.0, 1408, 88, 32, null, 1743.0, "GDDR6", 128, 224.0, 0, 0, null, laptop: false, null).Extend(null, "PCIe 4.0 x8", null, workstation: true, ecc: false, display: null, vramGb: 8.0), 29505u);
		Add(t, 4098u, Amd("AMD Radeon 740M", "Phoenix2 / Hawk Point2", "RDNA 3", "4nm (TSMC N4)", null, null, 256, 16, 8, null, 2500.0, "Shared System Memory", null, null, 4, 8, "WMMA AI Accelerator", laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."), 5576u, 6401u);
		AddIdsByName(t, 4098u, "AMD Radeon 780M", 6400u);
		Add(t, 4098u, Amd("AMD Radeon 660M", "Rembrandt", "RDNA 2", "6nm (TSMC N6)", null, null, 384, 24, 8, null, 1900.0, "Shared System Memory", null, null, 6, 0, null, laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."));
		Add(t, 4098u, Amd("AMD Radeon 610M", "Raphael / Granite Ridge (I/O die)", "RDNA 2", "6nm (TSMC N6)", null, null, 128, 8, 4, null, 2200.0, "Shared System Memory", null, null, 2, 0, null, laptop: false, "iGPU 2 CU tích hợp trong I/O die của Ryzen 7000 / 9000 để bàn - đủ xuất hình, không dành cho game."), 5710u, 5056u);
		Add(t, 4098u, Amd("AMD Radeon 610M (Mendocino)", "Mendocino", "RDNA 2", "6nm (TSMC N6)", null, null, 128, 8, 4, null, 1900.0, "Shared System Memory", null, null, 2, 0, null, laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."), 5382u);
		Add(t, 4098u, Family("AMD Radeon 880M / 890M (Strix Point)", "Strix Point", "RDNA 3.5", "4nm (TSMC N4P)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "Shared System Memory", null, laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."), 5390u);
		Add(t, 4098u, Family("AMD Radeon 840M / 860M (Krackan Point)", "Krackan Point", "RDNA 3.5", "4nm (TSMC N4P)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "Shared System Memory", null, laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."), 6402u);
		Add(t, 4098u, Amd("AMD Radeon 860M", "Krackan Point", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 512, 32, null, null, 3000.0, "Shared System Memory", null, null, 8, 16, "WMMA AI Accelerator", laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."));
		Add(t, 4098u, Amd("AMD Radeon 840M", "Krackan Point", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 256, 16, null, null, 2900.0, "Shared System Memory", null, null, 4, 8, "WMMA AI Accelerator", laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."));
		Add(t, 4098u, Family("AMD Radeon 8040S / 8050S / 8060S (Strix Halo)", "Strix Halo", "RDNA 3.5", "4nm (TSMC N4P)", "Stream Processors (SPs) / Compute Units", "Stream Processors", "LPDDR5X (Shared, 256-bit)", null, laptop: true, "iGPU dùng chung RAM hệ thống (DDR5 / LPDDR5 / LPDDR5X); xung tối đa tùy SKU Ryzen."), 5510u);
		Add(t, 4098u, Amd("AMD Radeon 8050S", "Strix Halo", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 2048, 128, null, null, 2800.0, "Shared System Memory", null, null, 32, 64, "WMMA AI Accelerator", laptop: true, "iGPU 32 CU (Ryzen AI Max 385 / 390), dùng chung LPDDR5X 256-bit của hệ thống."));
		Add(t, 4098u, Amd("AMD Radeon 8040S", "Strix Halo", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 1024, 64, null, null, 2900.0, "Shared System Memory", null, null, 16, 32, "WMMA AI Accelerator", laptop: true, "iGPU 16 CU (Ryzen AI Max 380), dùng chung LPDDR5X 256-bit của hệ thống."));
		AddIdsByName(t, 4098u, "AMD Radeon(TM) Vega Graphics (Ryzen APU)", 5607u);
	}

	private static void AddIntel(Builder t)
	{
		Add(t, 32902u, Igpu("Intel HD Graphics 4000", "Ivy Bridge GT2", "Gen7 (Ivy Bridge)", "22nm", 16, 2, 16, 650.0, 1150.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 354u, 358u);
		Add(t, 32902u, Igpu("Intel Iris Pro Graphics 5200", "Crystal Well GT3e", "Gen7.5 (Haswell)", "22nm", 40, 4, 20, 200.0, 1300.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng. Có 128 MB eDRAM."), 3362u);
		Add(t, 32902u, Igpu("Intel HD Graphics 5500", "Broadwell-U GT2", "Gen8 (Broadwell)", "14nm", 24, 3, 24, 300.0, 950.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5654u);
		Add(t, 32902u, Igpu("Intel HD Graphics 5300", "Broadwell-Y GT2", "Gen8 (Broadwell)", "14nm", 24, 3, 24, 100.0, 900.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5662u);
		Add(t, 32902u, Igpu("Intel HD Graphics 5600", "Broadwell-H GT2", "Gen8 (Broadwell)", "14nm", 24, 3, 24, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5650u);
		Add(t, 32902u, Igpu("Intel HD Graphics 6000", "Broadwell-U GT3", "Gen8 (Broadwell)", "14nm", 48, 6, 48, 300.0, 1000.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5670u);
		Add(t, 32902u, Igpu("Intel Iris Graphics 6100", "Broadwell-U GT3", "Gen8 (Broadwell)", "14nm", 48, 6, 48, 300.0, 1100.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5675u);
		Add(t, 32902u, Igpu("Intel Iris Pro Graphics 6200", "Broadwell-H GT3e", "Gen8 (Broadwell)", "14nm", 48, 6, 48, 300.0, 1150.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 5666u);
		Add(t, 32902u, Igpu("Intel HD Graphics 510", "Skylake GT1", "Gen9", "14nm", 12, null, null, 300.0, 950.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 6402u, 6406u, 6411u);
		Add(t, 32902u, Igpu("Intel HD Graphics 515", "Skylake-Y GT2", "Gen9", "14nm", 24, 3, 24, 300.0, 1000.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 6430u);
		Add(t, 32902u, Igpu("Intel HD Graphics 520", "Skylake-U GT2", "Gen9", "14nm", 24, 3, 24, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 6422u, 6433u);
		Add(t, 32902u, Igpu("Intel HD Graphics 530", "Skylake-S / H GT2", "Gen9", "14nm", 24, 3, 24, 350.0, 1150.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 6418u, 6427u);
		Add(t, 32902u, Igpu("Intel Iris Graphics 540", "Skylake-U GT3e", "Gen9", "14nm", 48, 6, 48, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng. Có 64 MB eDRAM."), 6438u);
		Add(t, 32902u, Igpu("Intel Iris Graphics 550", "Skylake-U GT3e", "Gen9", "14nm", 48, 6, 48, 300.0, 1100.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng. Có 64 MB eDRAM."), 6439u);
		Add(t, 32902u, Igpu("Intel Iris Pro Graphics 580", "Skylake-H GT4e", "Gen9", "14nm", 72, 9, 72, 350.0, 1000.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng. Có 128 MB eDRAM."), 6459u, 6450u);
		Add(t, 32902u, Igpu("Intel HD Graphics 500", "Apollo Lake GT1", "Gen9", "14nm", 12, null, null, 200.0, 700.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 23173u);
		Add(t, 32902u, Igpu("Intel HD Graphics 505", "Apollo Lake GT1.5", "Gen9", "14nm", 18, null, null, 200.0, 750.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 23172u);
		Add(t, 32902u, Igpu("Intel HD Graphics 610", "Kaby Lake GT1", "Gen9.5", "14nm+", 12, null, null, 300.0, 950.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22786u, 22790u, 22795u);
		Add(t, 32902u, Igpu("Intel HD Graphics 615", "Kaby Lake-Y GT2", "Gen9.5", "14nm+", 24, 3, 24, 300.0, 900.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22814u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 615", "Amber Lake-Y GT2", "Gen9.5", "14nm+", 24, 3, 24, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22812u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 617", "Amber Lake-Y GT2", "Gen9.5", "14nm+", 24, 3, 24, 300.0, 1150.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 34752u, 34762u);
		Add(t, 32902u, Igpu("Intel HD Graphics 620", "Kaby Lake-U GT2", "Gen9.5", "14nm+", 24, 3, 24, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22806u, 22817u);
		Add(t, 32902u, Igpu("Intel HD Graphics 630", "Kaby Lake-S / H GT2", "Gen9.5", "14nm+", 24, 3, 24, 350.0, 1100.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22802u, 22811u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics 640", "Kaby Lake-U GT3e", "Gen9.5", "14nm+", 48, 6, 48, 300.0, 1000.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22822u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics 650", "Kaby Lake-U GT3e", "Gen9.5", "14nm+", 48, 6, 48, 300.0, 1100.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 22823u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 610", "Coffee / Comet Lake GT1", "Gen9.5", "14nm++", 12, null, null, 350.0, 1050.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16016u, 16019u, 16028u, 16033u, 39844u, 39848u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics 655", "Coffee Lake-U GT3e", "Gen9.5", "14nm++", 48, 6, 48, 300.0, 1200.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16037u, 16040u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics 645", "Coffee Lake-U GT3", "Gen9.5", "14nm++", 48, 6, 48, 300.0, 1150.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16038u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 600", "Gemini Lake GT1", "Gen9.5", "14nm", 12, null, null, 200.0, 700.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 12677u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 605", "Gemini Lake GT1.5", "Gen9.5", "14nm", 18, null, null, 200.0, 750.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 12676u);
		AddIdsByName(t, 32902u, "Intel UHD Graphics 620", 39745u);
		AddIdsByNameDie(t, 32902u, "Intel UHD Graphics 630", "Coffee Lake-H GT2", 39876u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics G7", "Ice Lake-U GT2", "Gen11", "10nm", 64, 16, 32, 300.0, 1100.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 35409u, 35410u, 35411u);
		Add(t, 32902u, Igpu("Intel Iris Plus Graphics G4", "Ice Lake-U GT2", "Gen11", "10nm", 48, 12, 24, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 35418u, 35420u);
		Add(t, 32902u, Igpu("Intel UHD Graphics G1", "Ice Lake-U GT1", "Gen11", "10nm", 32, 8, 16, 300.0, 1050.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 35414u, 35416u);
		Add(t, 32902u, Igpu("Intel UHD Graphics (Jasper Lake)", "Jasper Lake", "Gen11", "10nm", null, null, null, 350.0, null, laptop: true, "Pentium / Celeron Jasper Lake: 16 - 32 EU tùy SKU, xung tối đa 750 - 900 MHz. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 20053u, 20065u, 20081u);
		Add(t, 32902u, Igpu("Intel UHD Graphics (Tiger Lake-H GT1, 16 EU)", "Tiger Lake-H GT1", "Xe-LP (Gen12.1)", "10nm SuperFin", 16, 8, 16, 350.0, 1450.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 39520u, 39528u, 39536u);
		Add(t, 32902u, Igpu("Intel UHD Graphics (Tiger Lake, 48 EU)", "Tiger Lake-LP GT2", "Xe-LP (Gen12.1)", "10nm SuperFin", 48, 12, 24, 400.0, 1250.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 39544u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 750", "Rocket Lake-S GT1", "Xe-LP (Gen12.1)", "14nm", 32, 8, 16, 350.0, 1300.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 19594u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 730", "Alder Lake-S GT1", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", 24, 8, 12, 300.0, 1450.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18050u, 18066u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 730", "Rocket Lake-S GT1", "Xe-LP (Gen12.1)", "14nm", 24, 8, 12, 350.0, 1300.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 19595u);
		Add(t, 32902u, Igpu("Intel UHD Graphics 710", "Alder Lake-S GT1", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", 16, 4, 8, 300.0, 1300.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18067u);
		AddIdsByName(t, 32902u, "Intel UHD Graphics 770", 18048u, 18064u, 18056u, 42880u);
		AddIdsByName(t, 32902u, "Intel UHD / Iris Xe Graphics (Alder Lake / Raptor Lake)", 18080u, 18081u, 18083u, 18099u, 18112u, 18115u, 17958u, 17960u, 17962u, 17974u, 17976u, 17978u, 42784u, 42785u, 42920u, 42921u);
		Add(t, 32902u, Igpu("Intel UHD Graphics (Alder Lake-N)", "Alder Lake-N", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", null, null, null, null, null, laptop: true, "N100 / N200 / i3-N305: 24 - 32 EU tùy SKU, xung tối đa 750 - 1.250 MHz. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18128u, 18129u, 18130u);
		Add(t, 32902u, new GpuSpecRecord
		{
			CommercialName = "Intel Iris Xe MAX Graphics",
			Codename = "DG1",
			Architecture = "Xe-LP (Gen12.1)",
			ProcessNm = "10nm SuperFin",
			TdpWatts = 25.0,
			ShaderUnitName = "Shading Units",
			ShadersCount = 768,
			RopsCount = 24,
			TmusCount = 48,
			Fp32Tflops = Tflops(768, 1650.0),
			BaseClockMhz = 300.0,
			BoostClockMhz = 1650.0,
			MemoryType = "LPDDR4X",
			BusWidthBits = 128,
			BandwidthGbps = 68.0,
			CudaCores = 96,
			ShaderUnitLabel = "EUs",
			IsLaptop = true,
			TgpRange = "~25W",
			PcieInterface = "PCIe 4.0 x4",
			VramGb = 4.0,
			Notes = "Card rời đầu tiên của Intel (DG1, 96 EU) cho laptop mỏng nhẹ."
		}, 18693u, 18696u, 18697u);
		GpuSpecRecord gpuSpecRecord = Arc("Intel Arc A350M", "ACM-G11", 7200.0, 35.0, 6, 24, 48, 300.0, 1150.0, 64, 112.0, null, laptop: true, null);
		double? vramGb = 4.0;
		Add(t, 32902u, gpuSpecRecord.Extend("25W – 35W (tùy thiết kế máy)", "PCIe 4.0 x8", null, null, null, null, vramGb), 22164u);
		Add(t, 32902u, Arc("Intel Arc A530M", "ACM-G12", null, 65.0, 12, 48, 96, 300.0, 1300.0, null, null, null, laptop: true, "Bus / băng thông tùy SKU (4 - 8 GB).").Extend("65W – 95W (tùy thiết kế máy)", "PCIe 4.0 x8"), 22167u);
		GpuSpecRecord gpuSpecRecord2 = Arc("Intel Arc A550M", "ACM-G10", 21700.0, 80.0, 16, 64, 128, 300.0, 900.0, 128, 224.0, null, laptop: true, null);
		vramGb = 8.0;
		Add(t, 32902u, gpuSpecRecord2.Extend("60W – 80W (tùy thiết kế máy)", "PCIe 4.0 x16", null, null, null, null, vramGb), 22162u);
		GpuSpecRecord gpuSpecRecord3 = Arc("Intel Arc A570M", "ACM-G10", 21700.0, 95.0, 16, 64, 128, 300.0, 1300.0, 128, 224.0, null, laptop: true, null);
		vramGb = 8.0;
		Add(t, 32902u, gpuSpecRecord3.Extend("75W – 95W (tùy thiết kế máy)", "PCIe 4.0 x16", null, null, null, null, vramGb), 22166u);
		GpuSpecRecord gpuSpecRecord4 = Arc("Intel Arc A770M", "ACM-G10", 21700.0, 150.0, 32, 128, 256, 300.0, 1650.0, 256, 512.0, null, laptop: true, null);
		vramGb = 16.0;
		Add(t, 32902u, gpuSpecRecord4.Extend("120W – 150W (tùy thiết kế máy)", "PCIe 4.0 x16", null, null, null, null, vramGb), 22160u);
		GpuSpecRecord gpuSpecRecord5 = Arc("Intel Arc A580", "ACM-G10", 21700.0, 185.0, 24, 96, 192, 1700.0, 2000.0, 256, 512.0, null, laptop: false, null);
		vramGb = 8.0;
		Add(t, 32902u, gpuSpecRecord5.Extend(null, "PCIe 4.0 x16", null, null, null, null, vramGb), 22178u, 22207u);
		GpuSpecRecord gpuSpecRecord6 = Arc("Intel Arc A310", "ACM-G11", 7200.0, 75.0, 6, 24, 48, 2000.0, 2000.0, 64, 124.0, null, laptop: false, null);
		vramGb = 4.0;
		Add(t, 32902u, gpuSpecRecord6.Extend(null, "PCIe 4.0 x8", null, null, null, null, vramGb), 22182u, 22203u);
		AddIdsByName(t, 32902u, "Intel Arc A380", 22202u);
		AddIdsByName(t, 32902u, "Intel Arc A750", 22206u);
		AddIdsByName(t, 32902u, "Intel Arc A370M", 22204u);
		AddIdsByName(t, 32902u, "Intel Arc A350M", 22205u);
		Add(t, 32902u, Arc("Intel Arc Pro A30M", "ACM-G11", 7200.0, 50.0, 8, 32, 64, null, null, 64, null, null, laptop: true, null).Extend("35W – 50W (tùy thiết kế máy)", null, null, workstation: true, ecc: false, display: null, vramGb: 4.0), 22192u);
		Add(t, 32902u, Arc("Intel Arc Pro A40 / A50", "ACM-G11", 7200.0, 75.0, 8, 32, 64, null, null, 96, 192.0, null, laptop: false, "A40 (50W) và A50 (75W) dùng chung Device ID.").Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 6.0), 22193u);
		Add(t, 32902u, Arc("Intel Arc Pro A60M", "ACM-G12", null, 95.0, 16, 64, 128, null, null, 128, null, null, laptop: true, null).Extend("60W – 95W (tùy thiết kế máy)", null, null, workstation: true, ecc: false, display: null, vramGb: 8.0), 22194u);
		Add(t, 32902u, Arc("Intel Arc Pro A60", "ACM-G12", null, 130.0, 16, 64, 128, null, null, 192, 384.0, null, laptop: false, null).Extend(null, null, null, workstation: true, ecc: false, display: null, vramGb: 12.0), 22195u);
		GpuSpecRecord gpuSpecRecord7 = Xe2("Intel Arc B580 Graphics", "BMG-G21", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", 19600.0, 190.0, 20, 80, 2670.0, "GDDR6", 192, 456.0, 233.0, false, null);
		vramGb = 12.0;
		Add(t, 32902u, gpuSpecRecord7.Extend(null, "PCIe 4.0 x8", "Lên đến 233 AI TOPS (INT8, Intel công bố)", null, null, null, vramGb, "Gen 2"), 57867u);
		GpuSpecRecord gpuSpecRecord8 = Xe2("Intel Arc B570 Graphics", "BMG-G21", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", 19600.0, 150.0, 18, null, 2500.0, "GDDR6", 160, 380.0, 203.0, false, null);
		vramGb = 10.0;
		Add(t, 32902u, gpuSpecRecord8.Extend(null, "PCIe 4.0 x8", "Lên đến 203 AI TOPS (INT8, Intel công bố)", null, null, null, vramGb, "Gen 2"), 57868u);
		Add(t, 32902u, Xe2("Intel Arc Pro B60 Graphics", "BMG-G21", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", 19600.0, 200.0, 20, null, null, "GDDR6 (ECC)", 192, 456.0, null, false, null).Extend(null, "PCIe 5.0 x8", null, workstation: true, ecc: true, display: null, vramGb: 24.0, rtGen: "Gen 2"), 57873u);
		Add(t, 32902u, Xe2("Intel Arc Pro B50 Graphics", "BMG-G21", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", 19600.0, 70.0, 16, null, null, "GDDR6 (ECC)", 128, 224.0, null, false, null).Extend(null, "PCIe 5.0 x8", null, workstation: true, ecc: true, display: null, vramGb: 16.0, rtGen: "Gen 2"), 57874u);
		Add(t, 32902u, Family("Intel Graphics (Battlemage G21)", "BMG-G21", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", "Shading Units", "Xe Cores", "GDDR6", null, laptop: false, null).Extend(null, null, null, null, null, null, null, "Gen 2"), 57858u, 57869u, 57872u, 57877u, 57878u);
		Add(t, 32902u, Family("Intel Arc Pro B65 / B70 (Battlemage G31)", "BMG-G31", "Xe2-HPG (Battlemage)", "5nm (TSMC N5)", "Shading Units", "Xe Cores", "GDDR6 (ECC)", null, laptop: false, null).Extend(null, null, null, workstation: true, ecc: true, display: null, vramGb: null, rtGen: "Gen 2"), 57888u, 57889u, 57890u, 57891u);
		Add(t, 32902u, Family("Intel Arc Graphics (Meteor Lake)", "Meteor Lake (GPU tile)", "Xe-LPG", "5nm (TSMC N5, GPU tile)", "Shading Units", "Xe Cores", "Shared System Memory", null, laptop: true, "Core Ultra Series 1: 4 - 8 Xe-cores tùy SKU (bản 'Arc' cần RAM 2 kênh), xung tối đa 1.950 - 2.350 MHz. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.").Extend(null, null, null, null, null, null, null, "Gen 1"), 32085u);
		Add(t, 32902u, Family("Intel Arc 130T / 140T GPU (Arrow Lake)", "Arrow Lake (GPU tile)", "Xe-LPG+", "5nm (TSMC N5P, GPU tile)", "Shading Units", "Xe Cores", "Shared System Memory", null, laptop: true, "Core Ultra 200H: 7 - 8 Xe-cores có XMX. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.").Extend(null, null, null, null, null, null, null, "Gen 1"), 32081u);
		Add(t, 32902u, Family("Intel Arc 130V / 140V GPU (Lunar Lake)", "Lunar Lake", "Xe2-LPG", "3nm (TSMC N3B)", "Shading Units", "Xe Cores", "LPDDR5X (on-package, Shared)", null, laptop: true, null).Extend(null, null, null, null, null, null, null, "Gen 2"), 25760u);
		Add(t, 32902u, Xe2("Intel Arc 140V GPU", "Lunar Lake", "Xe2-LPG", "3nm (TSMC N3B)", null, null, 8, null, 2050.0, "LPDDR5X (on-package, Shared)", null, null, 67.0, true, "Core Ultra 200V (Lunar Lake). iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.", "ARC 140V").Extend(null, null, "Lên đến 67 AI TOPS (INT8, Intel công bố)", null, null, null, null, "Gen 2"));
		Add(t, 32902u, Xe2("Intel Arc 130V GPU", "Lunar Lake", "Xe2-LPG", "3nm (TSMC N3B)", null, null, 7, null, 1850.0, "LPDDR5X (on-package, Shared)", null, null, 60.0, true, "Core Ultra 200V (Lunar Lake). iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.", "ARC 130V").Extend(null, null, "Lên đến 60 AI TOPS (INT8, Intel công bố)", null, null, null, null, "Gen 2"));
		Add(t, 32902u, Family("Intel Arc B370 / B390 GPU (Panther Lake)", "Panther Lake (GPU tile)", "Xe3", "3nm (TSMC N3E, GPU tile)", "Shading Units", "Xe Cores", "Shared System Memory", null, laptop: true, "Core Ultra Series 3 (Panther Lake): B390 12 Xe3-cores, B370 10 Xe3-cores. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.").Extend(null, null, null, null, null, null, null, "Gen 3"), 45184u, 45185u, 45186u, 45187u);
		GpuSpecRecord gpuSpecRecord9 = Family("Intel Arc Pro B370 / B390 GPU (Panther Lake)", "Panther Lake (GPU tile)", "Xe3", "3nm (TSMC N3E, GPU tile)", "Shading Units", "Xe Cores", "Shared System Memory", null, laptop: true, null);
		bool? workstation = true;
		Add(t, 32902u, gpuSpecRecord9.Extend(null, null, null, null, workstation, null, null, "Gen 3"), 45188u, 45189u, 45190u, 45191u);
	}

	private static void AddQualcommApple(Builder t)
	{
		Add(t, 20803u, Adreno("Qualcomm Adreno X1-85 GPU (Snapdragon X Elite)", "Adreno X1", "Adreno X1", "4nm (TSMC N4P)", null, null, null, 1500.0, 4.6, true, "Snapdragon X Elite X1E-84 / X1E-80 / X1E-78: tối đa 4.6 TFLOPS FP32 (X1E-84, xung 1.500 MHz). GPU nằm trong SoC, dùng chung LPDDR5X 135 GB/s.", "SNAPDRAGON X ELITE"));
		Add(t, 4203u, AppleGpu("Apple M1 GPU", "M1", "5nm (TSMC N5)", 8, 2.6, "LPDDR4X Unified Memory", 128, 68.25, false, "APPLE M1"));
		Add(t, 4203u, AppleGpu("Apple M1 Pro GPU", "M1 Pro", "5nm (TSMC N5)", 16, 5.3, "LPDDR5 Unified Memory", 256, 200.0, false, "APPLE M1 PRO"));
		Add(t, 4203u, AppleGpu("Apple M1 Max GPU", "M1 Max", "5nm (TSMC N5)", 32, 10.6, "LPDDR5 Unified Memory", 512, 400.0, false, "APPLE M1 MAX"));
		Add(t, 4203u, AppleGpu("Apple M1 Ultra GPU", "M1 Ultra", "5nm (TSMC N5)", 64, 21.2, "LPDDR5 Unified Memory", 1024, 800.0, false, "APPLE M1 ULTRA"));
		Add(t, 4203u, AppleGpu("Apple M2 GPU", "M2", "5nm (TSMC N5P)", 10, 3.6, "LPDDR5 Unified Memory", 128, 100.0, false, "APPLE M2"));
		Add(t, 4203u, AppleGpu("Apple M2 Pro GPU", "M2 Pro", "5nm (TSMC N5P)", 19, 6.8, "LPDDR5 Unified Memory", 256, 200.0, false, "APPLE M2 PRO"));
		Add(t, 4203u, AppleGpu("Apple M2 Max GPU", "M2 Max", "5nm (TSMC N5P)", 38, 13.6, "LPDDR5 Unified Memory", 512, 400.0, false, "APPLE M2 MAX"));
		Add(t, 4203u, AppleGpu("Apple M2 Ultra GPU", "M2 Ultra", "5nm (TSMC N5P)", 76, 27.2, "LPDDR5 Unified Memory", 1024, 800.0, false, "APPLE M2 ULTRA"));
		Add(t, 4203u, AppleGpu("Apple M3 GPU", "M3", "3nm (TSMC N3B)", 10, null, "LPDDR5 Unified Memory", 128, 100.0, true, "APPLE M3"));
		Add(t, 4203u, AppleGpu("Apple M3 Pro GPU", "M3 Pro", "3nm (TSMC N3B)", 18, null, "LPDDR5 Unified Memory", 192, 150.0, true, "APPLE M3 PRO"));
		Add(t, 4203u, AppleGpu("Apple M3 Max GPU", "M3 Max", "3nm (TSMC N3B)", 40, null, "LPDDR5 Unified Memory", 512, 400.0, true, "APPLE M3 MAX"));
		Add(t, 4203u, AppleGpu("Apple M4 GPU", "M4", "3nm (TSMC N3E)", 10, null, "LPDDR5X Unified Memory", 128, 120.0, true, "APPLE M4"));
		Add(t, 4203u, AppleGpu("Apple M4 Pro GPU", "M4 Pro", "3nm (TSMC N3E)", 20, null, "LPDDR5X Unified Memory", 256, 273.0, true, "APPLE M4 PRO"));
		Add(t, 4203u, AppleGpu("Apple M4 Max GPU", "M4 Max", "3nm (TSMC N3E)", 40, null, "LPDDR5X Unified Memory", 512, 546.0, true, "APPLE M4 MAX"));
	}

	public static GpuSpecRecord? FindByPciId(uint vendorId, uint deviceId)
	{
		if (!State.Table.TryGetValue((vendorId, deviceId), out GpuSpecRecord value))
		{
			return null;
		}
		return value;
	}

	public static GpuSpecRecord? FindByPciIdString(string? pciId, uint defaultVendorId = 0u)
	{
		string text = ExtractDeviceId(pciId)?.ToUpperInvariant();
		if (text == null)
		{
			return null;
		}
		string text2 = ExtractVendorId(pciId)?.ToUpperInvariant();
		uint num = defaultVendorId;
		if (text2 != null && uint.TryParse(text2, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result))
		{
			num = result;
		}
		if (!uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result2))
		{
			return null;
		}
		if (num != 0)
		{
			return FindByPciId(num, result2);
		}
		uint[] array = new uint[5] { 4318u, 4098u, 32902u, 20803u, 4203u };
		for (int i = 0; i < array.Length; i++)
		{
			GpuSpecRecord gpuSpecRecord = FindByPciId(array[i], result2);
			if (gpuSpecRecord != null)
			{
				return gpuSpecRecord;
			}
		}
		return null;
	}

	public static string? ExtractDeviceId(string? pciId)
	{
		if (string.IsNullOrWhiteSpace(pciId))
		{
			return null;
		}
		Match match = PciDevTagRegex.Match(pciId);
		if (match.Success)
		{
			return match.Groups["d"].Value.ToUpperInvariant();
		}
		match = PciPairRegex.Match(pciId);
		if (match.Success)
		{
			return match.Groups["d"].Value.ToUpperInvariant();
		}
		match = PciBareRegex.Match(pciId);
		if (!match.Success)
		{
			return null;
		}
		return match.Groups["d"].Value.ToUpperInvariant();
	}

	public static string? ExtractVendorId(string? pciId)
	{
		if (string.IsNullOrWhiteSpace(pciId))
		{
			return null;
		}
		Match match = PciVenTagRegex.Match(pciId);
		if (match.Success)
		{
			return match.Groups["v"].Value.ToUpperInvariant();
		}
		match = PciPairRegex.Match(pciId);
		if (match.Success)
		{
			return match.Groups["v"].Value.ToUpperInvariant();
		}
		return null;
	}

	public static GpuSpecRecord FindSpecs(uint vendorId, uint deviceId, string? deviceName)
	{
		Snapshot state = State;
		string text = ((deviceName == null) ? string.Empty : deviceName.Trim());
		string norm = NormalizeName(text);
		state.Table.TryGetValue((vendorId, deviceId), out GpuSpecRecord value);
		if (value != null && !value.IsFamily && !NameConflicts(value, norm))
		{
			return value.WithTier(1, null);
		}
		string text2 = ((text.Length == 0) ? "(không có tên)" : ("\"" + text + "\""));
		GpuSpecRecord gpuSpecRecord = FindByName(state, vendorId, norm);
		if (gpuSpecRecord != null)
		{
			return gpuSpecRecord.AsApproximate((value == null) ? ("Khớp theo tên mẫu " + text2 + " (Device ID chưa có trong bảng).") : ("Device ID khớp bản ghi khác với tên " + text2 + ", đã ưu tiên khớp theo tên."));
		}
		GpuSpecRecord gpuSpecRecord2 = MatchByPattern(state, vendorId, norm);
		if (gpuSpecRecord2 != null)
		{
			return gpuSpecRecord2.AsApproximate("Khớp theo mẫu Regex của tên " + text2 + ".");
		}
		if (value != null)
		{
			return value.WithTier(1, value.IsFamily ? null : ("Tên " + text2 + " không khớp hẳn bản ghi theo Device ID; giữ bản ghi theo ID."));
		}
		return InferReference(vendorId, deviceId, text);
	}

	public static string TierLabel(int tier)
	{
		return tier switch
		{
			1 => "Tầng 1 · Khớp PCI Device ID", 
			2 => "Tầng 2 · Khớp tên mẫu (Regex)", 
			3 => "[N/A - Chưa có trong CSDL]", 
			_ => string.Empty, 
		};
	}

	public static bool NeedsAiLookup(GpuSpecRecord? rec)
	{
		if (rec == null || rec.MatchTier >= 3)
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(rec.Architecture) && rec.ShadersCount.HasValue && rec.TmusCount.HasValue)
		{
			return !rec.RopsCount.HasValue;
		}
		return true;
	}

	public static string BuildPciToken(uint vendorId, uint deviceId, uint subSysId)
	{
		string text = string.Format(CultureInfo.InvariantCulture, "VEN_{0:X4}&DEV_{1:X4}", vendorId, deviceId);
		if (subSysId != 0)
		{
			text += string.Format(CultureInfo.InvariantCulture, "&SUBSYS_{0:X8}", subSysId);
		}
		return text;
	}

	public static string BuildGoogleSearchUrl(string? gpuName, string? pciId)
	{
		string text = CleanToken(gpuName);
		string text2 = ((text.Length > 0) ? (SpecSearch.CleanDevice(text) + " specs TGP VRAM techpowerup") : (CleanToken(pciId) + " GPU specs TGP VRAM techpowerup"));
		string[] array = SpaceRegex.Split(text2.Trim());
		StringBuilder stringBuilder = new StringBuilder("https://www.google.com/search?q=");
		bool flag = true;
		string[] array2 = array;
		foreach (string text3 in array2)
		{
			if (text3.Length != 0)
			{
				if (!flag)
				{
					stringBuilder.Append('+');
				}
				stringBuilder.Append(Uri.EscapeDataString(text3));
				flag = false;
			}
		}
		return stringBuilder.ToString();
	}

	public static string BuildGeminiPrompt(string? gpuName, string? pciId)
	{
		return "Hãy phân tích chi tiết thông số kỹ thuật của card đồ họa " + CleanToken(gpuName) + " (Mã PCI: " + CleanToken(pciId) + "): Kiến trúc vi mô & mã die, Tiến trình nm, Số nhân Shading/CUDA, Tensor/RT Cores, TMUs, ROPs, Xung nhịp Base/Boost, FP32 TFLOPS, VRAM & bus, ECC, TGP, PCIe, AI TOPS, codec video, chuẩn xuất hình và chứng chỉ ISV.";
	}

	public static bool OpenGoogleSearch(string gpuName, string pciId)
	{
		return OpenUrlSafe(BuildGoogleSearchUrl(gpuName, pciId));
	}

	public static bool OpenGeminiAi(string gpuName, string pciId)
	{
		TryCopyToClipboard(BuildGeminiPrompt(gpuName, pciId));
		return OpenUrlSafe("https://gemini.google.com/app");
	}

	private static string CleanToken(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return string.Empty;
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (char.IsLetterOrDigit(c) || c == ' ' || c == '(' || c == ')' || c == '-' || c == '_' || c == '.' || c == '&' || c == '/' || c == '+' || c == ',' || c == '[' || c == ']')
			{
				stringBuilder.Append(c);
			}
			if (stringBuilder.Length >= 120)
			{
				break;
			}
		}
		return SpaceRegex.Replace(stringBuilder.ToString(), " ").Trim();
	}

	private static bool OpenUrlSafe(string url)
	{
		try
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || result == null || !string.Equals(result.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || (!string.Equals(result.Host, "www.google.com", StringComparison.OrdinalIgnoreCase) && !string.Equals(result.Host, "gemini.google.com", StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			using (Process.Start(new ProcessStartInfo
			{
				FileName = result.AbsoluteUri,
				UseShellExecute = true
			}))
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Không mở được trình duyệt để tra cứu GPU", ex);
			return false;
		}
	}

	private static bool TryCopyToClipboard(string text)
	{
		try
		{
			if (ClipboardSetter != null)
			{
				ClipboardSetter(text);
				return true;
			}
			Type? type = Type.GetType("System.Windows.Application, PresentationFramework");
			Type type2 = Type.GetType("System.Windows.Clipboard, PresentationFramework");
			object obj = type?.GetProperty("Current")?.GetValue(null);
			object obj2 = obj?.GetType().GetProperty("Dispatcher")?.GetValue(obj);
			MethodInfo setDataObj = type2?.GetMethod("SetDataObject", new Type[2]
			{
				typeof(object),
				typeof(bool)
			});
			if (setDataObj != null)
			{
				Action action = () =>
				{
					setDataObj.Invoke(null, new object[2] { text, true });
				};
				if (obj2 != null)
				{
					MethodInfo method = obj2.GetType().GetMethod("CheckAccess", Type.EmptyTypes);
					if (!(method != null) || !(bool)(method.Invoke(obj2, null) ?? ((object)true)))
					{
						obj2.GetType().GetMethod("Invoke", new Type[1] { typeof(Action) })?.Invoke(obj2, new object[1] { action });
						return true;
					}
				}
				action();
				return true;
			}
			return false;
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Info", "Không copy được prompt vào Clipboard", ex);
			return false;
		}
	}

	private static string NormalizeName(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return string.Empty;
		}
		string input = s.ToUpperInvariant().Replace("(R)", " ").Replace("(TM)", " ")
			.Replace("®", " ")
			.Replace("™", " ");
		return SpaceRegex.Replace(input, " ").Trim();
	}

	private static bool HasFlag(Regex rx, string norm)
	{
		return rx.IsMatch(norm);
	}

	private static string? ModelCode(Match m)
	{
		if (!m.Success)
		{
			return null;
		}
		if (m.Groups[1].Success && m.Groups[1].Value.Length > 0)
		{
			return m.Groups[1].Value;
		}
		if (m.Groups[2].Success && m.Groups[2].Value.Length > 0)
		{
			return m.Groups[2].Value;
		}
		return null;
	}

	private static IndexedRecord MakeIndexed(uint vendor, GpuSpecRecord rec)
	{
		string text = NormalizeName(rec.CommercialName);
		return new IndexedRecord
		{
			Vendor = vendor,
			Rec = rec,
			NormName = text,
			Code = ModelCode(ModelRegex.Match(text)),
			Ti = HasFlag(TiRegex, text),
			Super = HasFlag(SuperRegex, text),
			Xt = HasFlag(XtRegex, text),
			Xtx = HasFlag(XtxRegex, text),
			Ada = HasFlag(AdaRegex, text),
			Quadro = HasFlag(QuadroRegex, text),
			AVariant = HasFlag(AVariantRegex, text),
			Gre = HasFlag(GreRegex, text),
			Laptop = (rec.IsLaptop || LaptopRegex.IsMatch(text))
		};
	}

	private static List<IndexedRecord> BuildIndex(List<KeyValuePair<uint, GpuSpecRecord>> records)
	{
		List<IndexedRecord> list = new List<IndexedRecord>();
		foreach (KeyValuePair<uint, GpuSpecRecord> record in records)
		{
			list.Add(MakeIndexed(record.Key, record.Value));
		}
		return list;
	}

	private static GpuSpecRecord? FindByName(Snapshot s, uint vendorId, string norm)
	{
		if (norm.Length == 0)
		{
			return null;
		}
		GpuSpecRecord gpuSpecRecord = FindByModelCode(s, vendorId, norm);
		if (gpuSpecRecord != null)
		{
			return gpuSpecRecord;
		}
		return FindByAlias(s, vendorId, norm);
	}

	private static GpuSpecRecord? FindByModelCode(Snapshot s, uint vendorId, string norm)
	{
		string text = ModelCode(ModelRegex.Match(norm));
		if (text == null)
		{
			return null;
		}
		bool flag = HasFlag(TiRegex, norm);
		bool flag2 = HasFlag(SuperRegex, norm);
		bool flag3 = HasFlag(XtRegex, norm);
		bool flag4 = HasFlag(XtxRegex, norm);
		bool flag5 = HasFlag(AdaRegex, norm);
		bool flag6 = HasFlag(QuadroRegex, norm);
		bool flag7 = HasFlag(AVariantRegex, norm);
		bool flag8 = HasFlag(GreRegex, norm);
		bool flag9 = LaptopRegex.IsMatch(norm);
		Match match = CapacityRegex.Match(norm);
		string text2 = (match.Success ? (match.Groups[1].Value + "GB") : string.Empty);
		IndexedRecord indexedRecord = null;
		int num = -1;
		foreach (IndexedRecord item in s.Index)
		{
			if ((vendorId == 0 || item.Vendor == vendorId) && !item.Rec.IsFamily && item.Code != null && string.Equals(item.Code, text, StringComparison.Ordinal) && item.Ti == flag && item.Super == flag2 && item.Xt == flag3 && item.Xtx == flag4 && item.Ada == flag5 && item.AVariant == flag7 && item.Gre == flag8)
			{
				int num2 = 0;
				if (item.Laptop == flag9)
				{
					num2 += 4;
				}
				if (item.Quadro == flag6)
				{
					num2++;
				}
				if (text2.Length > 0 && item.NormName.Replace(" ", string.Empty).Contains(text2))
				{
					num2 += 2;
				}
				if (num2 > num)
				{
					indexedRecord = item;
					num = num2;
				}
			}
		}
		return indexedRecord?.Rec;
	}

	private static GpuSpecRecord? FindByAlias(Snapshot s, uint vendorId, string norm)
	{
		IndexedRecord indexedRecord = null;
		int num = 0;
		foreach (IndexedRecord item in s.Index)
		{
			if ((vendorId != 0 && item.Vendor != vendorId) || item.Rec.IsFamily)
			{
				continue;
			}
			IReadOnlyList<string> aliases = item.Rec.Aliases;
			for (int i = 0; i < aliases.Count; i++)
			{
				string text = aliases[i];
				if (text.Length > num && norm.Contains(text))
				{
					indexedRecord = item;
					num = text.Length;
				}
			}
		}
		return indexedRecord?.Rec;
	}

	private static GpuSpecRecord? FindByCommercialName(Snapshot s, uint vendorId, string commercialName)
	{
		string b = NormalizeName(commercialName);
		foreach (IndexedRecord item in s.Index)
		{
			if ((vendorId == 0 || item.Vendor == vendorId) && string.Equals(item.NormName, b, StringComparison.Ordinal))
			{
				return item.Rec;
			}
		}
		return null;
	}

	private static bool NameConflicts(GpuSpecRecord rec, string norm)
	{
		if (norm.Length == 0)
		{
			return false;
		}
		string text = NormalizeName(rec.CommercialName);
		string text2 = ModelCode(ModelRegex.Match(norm));
		string text3 = ModelCode(ModelRegex.Match(text));
		if (text2 != null && text3 != null)
		{
			if (!string.Equals(text2, text3, StringComparison.Ordinal))
			{
				return true;
			}
			if (HasFlag(TiRegex, norm) != HasFlag(TiRegex, text) || HasFlag(SuperRegex, norm) != HasFlag(SuperRegex, text) || HasFlag(XtRegex, norm) != HasFlag(XtRegex, text) || HasFlag(XtxRegex, norm) != HasFlag(XtxRegex, text) || HasFlag(AdaRegex, norm) != HasFlag(AdaRegex, text) || HasFlag(AVariantRegex, norm) != HasFlag(AVariantRegex, text))
			{
				return true;
			}
			return false;
		}
		if (text2 != null && text3 == null && text.Contains("INTEL"))
		{
			return true;
		}
		if (text2 == null && norm.Contains("UHD") && text.Contains("IRIS XE"))
		{
			return false;
		}
		if (norm.Contains("IRIS") && !text.Contains("IRIS"))
		{
			return true;
		}
		if (norm.Contains("UHD") && !text.Contains("UHD"))
		{
			return true;
		}
		if (norm.Contains("ARC") && text.Contains("INTEL") && !text.Contains("ARC") && (text.Contains("UHD") || text.Contains("IRIS")))
		{
			return true;
		}
		return false;
	}

	private static double? Tflops(int? shaders, double? boostMhz, double multiplier = 1.0)
	{
		if (!shaders.HasValue || !boostMhz.HasValue)
		{
			return null;
		}
		return Math.Round((double)shaders.Value * 2.0 * boostMhz.Value * multiplier / 1000000.0, 2);
	}

	private static GpuSpecRecord Nv(string name, string codename, string arch, string process, double? transistorsM, double? tdp, int cores, int? tmus, int? rops, double? baseMhz, double? boostMhz, string memType, int? busBits, double? bandwidth, string computeCap, int rt, int tensor, string? tensorGen, double? int8Tops, bool laptop, string? notes = null)
	{
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			TransistorsMillion = transistorsM,
			TdpWatts = tdp,
			ShaderUnitName = "CUDA Cores",
			ShadersCount = cores,
			RopsCount = rops,
			TmusCount = tmus,
			Fp32Tflops = Tflops(cores, boostMhz),
			BaseClockMhz = baseMhz,
			BoostClockMhz = boostMhz,
			MemoryType = memType,
			BusWidthBits = busBits,
			BandwidthGbps = bandwidth,
			CudaComputeCapability = computeCap,
			RtCores = rt,
			TensorCores = tensor,
			TensorCoreGen = tensorGen,
			EstimatedInt8Tops = int8Tops,
			CudaCores = cores,
			ShaderUnitLabel = "CUDA Cores",
			IsLaptop = laptop,
			Notes = notes
		};
	}

	private static GpuSpecRecord Igpu(string name, string codename, string arch, string process, int? eus, int? rops, int? tmus, double? baseMhz, double? boostMhz, bool laptop, string? notes)
	{
		int? num = (eus.HasValue ? new int?(eus.Value * 8) : ((int?)null));
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			ShaderUnitName = "Shading Units",
			ShadersCount = num,
			RopsCount = rops,
			TmusCount = tmus,
			Fp32Tflops = Tflops(num, boostMhz),
			BaseClockMhz = baseMhz,
			BoostClockMhz = boostMhz,
			MemoryType = "Shared System Memory",
			TensorCores = 0,
			RtCores = 0,
			CudaCores = eus,
			ShaderUnitLabel = "EUs",
			IsLaptop = laptop,
			Notes = notes
		};
	}

	private static GpuSpecRecord Arc(string name, string codename, double? transistorsM, double? tdp, int xeCores, int? rops, int? tmus, double? baseMhz, double? boostMhz, int? busBits, double? bandwidth, double? int8Tops, bool laptop, string? notes)
	{
		int value = xeCores * 128;
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = "Xe-HPG (Alchemist)",
			ProcessNm = "6nm (TSMC N6)",
			TransistorsMillion = transistorsM,
			TdpWatts = tdp,
			ShaderUnitName = "Shading Units",
			ShadersCount = value,
			RopsCount = rops,
			TmusCount = tmus,
			Fp32Tflops = Tflops(value, boostMhz),
			BaseClockMhz = baseMhz,
			BoostClockMhz = boostMhz,
			MemoryType = "GDDR6",
			BusWidthBits = busBits,
			BandwidthGbps = bandwidth,
			RtCores = xeCores,
			TensorCores = xeCores * 16,
			TensorCoreGen = "XMX",
			EstimatedInt8Tops = int8Tops,
			CudaCores = xeCores,
			ShaderUnitLabel = "Xe Cores",
			IsLaptop = laptop,
			Notes = notes
		};
	}

	private static GpuSpecRecord Amd(string name, string codename, string arch, string process, double? transistorsM, double? tdp, int sp, int? tmus, int? rops, double? baseMhz, double? boostMhz, string memType, int? busBits, double? bandwidth, int rt, int ai, string? aiGen, bool laptop, string? notes)
	{
		double multiplier = ((arch.StartsWith("RDNA 3", StringComparison.Ordinal) || arch.StartsWith("RDNA 4", StringComparison.Ordinal)) ? 2.0 : 1.0);
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			TransistorsMillion = transistorsM,
			TdpWatts = tdp,
			ShaderUnitName = "Stream Processors (SPs) / Compute Units",
			ShadersCount = sp,
			RopsCount = rops,
			TmusCount = tmus,
			Fp32Tflops = Tflops(sp, boostMhz, multiplier),
			BaseClockMhz = baseMhz,
			BoostClockMhz = boostMhz,
			MemoryType = memType,
			BusWidthBits = busBits,
			BandwidthGbps = bandwidth,
			RtCores = rt,
			TensorCores = ai,
			TensorCoreGen = aiGen,
			CudaCores = sp,
			ShaderUnitLabel = "Stream Processors",
			IsLaptop = laptop,
			Notes = notes
		};
	}

	private static GpuSpecRecord Adreno(string name, string codename, string arch, string process, int? computeUnits, double? tdp, double? baseMhz, double? boostMhz, double? fp32Tflops, bool laptop, string? notes, params string[] aliases)
	{
		return new GpuSpecRecord
		{
			CommercialName = name,
			Codename = codename,
			Architecture = arch,
			ProcessNm = process,
			TdpWatts = tdp,
			ShaderUnitName = "Adreno Compute Units",
			ShadersCount = computeUnits,
			Fp32Tflops = fp32Tflops,
			BaseClockMhz = baseMhz,
			BoostClockMhz = boostMhz,
			MemoryType = "Shared System Memory",
			TensorCores = 0,
			RtCores = 0,
			CudaCores = computeUnits,
			ShaderUnitLabel = "Adreno Compute Units",
			IsLaptop = laptop,
			Notes = notes,
			Aliases = NormAliases(aliases)
		};
	}

	private static IReadOnlyList<string> NormAliases(params string[] aliases)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < aliases.Length; i++)
		{
			string text = NormalizeName(aliases[i]);
			if (text.Length > 0)
			{
				list.Add(text);
			}
		}
		return list;
	}

	private static GpuSpecRecord Add(Builder b, uint vendor, GpuSpecRecord record, params uint[] deviceIds)
	{
		b.Records.Add(new KeyValuePair<uint, GpuSpecRecord>(vendor, record));
		AddIds(b, vendor, record, deviceIds);
		return record;
	}

	private static void AddIds(Builder b, uint vendor, GpuSpecRecord record, params uint[] deviceIds)
	{
		foreach (uint item in deviceIds)
		{
			b.Table.TryAdd((vendor, item), record);
		}
	}

	private static void AddIdsByName(Builder b, uint vendor, string commercialName, params uint[] deviceIds)
	{
		foreach (KeyValuePair<uint, GpuSpecRecord> record in b.Records)
		{
			if (record.Key == vendor && string.Equals(record.Value.CommercialName, commercialName, StringComparison.Ordinal))
			{
				AddIds(b, vendor, record.Value, deviceIds);
				break;
			}
		}
	}

	private static Builder BuildEmbedded()
	{
		Builder builder = new Builder();
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4090 Laptop GPU", "AD103", "Ada Lovelace", "4nm (TSMC 4N)", 45900.0, 150.0, 9728, 304, 112, 1455.0, 2040.0, "GDDR6", 256, 576.0, "8.9", 76, 304, "Gen 4", 317.5, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 10007u, 10071u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4080 Laptop GPU", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 150.0, 7424, 232, 80, 1350.0, 2280.0, "GDDR6", 192, 432.0, "8.9", 58, 232, "Gen 4", 270.8, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 10144u, 10208u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4070 Laptop GPU", "AD106", "Ada Lovelace", "4nm (TSMC 4N)", 22900.0, 115.0, 4608, 144, 48, 1230.0, 2175.0, "GDDR6", 128, 256.0, "8.9", 36, 144, "Gen 4", 160.4, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 10272u, 10336u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4060 Laptop GPU", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 115.0, 3072, 96, 32, 1545.0, 2370.0, "GDDR6", 128, 256.0, "8.9", 24, 96, "Gen 4", 116.5, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 10400u, 10464u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4050 Laptop GPU", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 115.0, 2560, 80, 32, 1140.0, 2370.0, "GDDR6", 96, 192.0, "8.9", 20, 80, "Gen 4", 97.1, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 10401u, 10465u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4090", "AD102", "Ada Lovelace", "4nm (TSMC 4N)", 76300.0, 450.0, 16384, 512, 176, 2235.0, 2520.0, "GDDR6X", 384, 1008.0, "8.9", 128, 512, "Gen 4", 660.6, laptop: false), 9860u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4080", "AD103", "Ada Lovelace", "4nm (TSMC 4N)", 45900.0, 320.0, 9728, 304, 112, 2210.0, 2505.0, "GDDR6X", 256, 716.8, "8.9", 76, 304, "Gen 4", 389.9, laptop: false), 9988u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4070 Ti", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 285.0, 7680, 240, 80, 2310.0, 2610.0, "GDDR6X", 192, 504.0, "8.9", 60, 240, "Gen 4", 320.7, laptop: false), 10114u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4070", "AD104", "Ada Lovelace", "4nm (TSMC 4N)", 35800.0, 200.0, 5888, 184, 64, 1920.0, 2475.0, "GDDR6X", 192, 504.0, "8.9", 46, 184, "Gen 4", 233.2, laptop: false), 10118u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4060 Ti", "AD106", "Ada Lovelace", "4nm (TSMC 4N)", 22900.0, 160.0, 4352, 136, 48, 2310.0, 2535.0, "GDDR6", 128, 288.0, "8.9", 34, 136, "Gen 4", 176.5, laptop: false, "Gồm cả bản 8GB (0x2803) và 16GB (0x2805), cùng bus và băng thông."), 10243u, 10245u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 4060", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 115.0, 3072, 96, 48, 1830.0, 2460.0, "GDDR6", 128, 272.0, "8.9", 24, 96, "Gen 4", 120.9, laptop: false), 10370u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3080 Ti Laptop GPU", "GA103", "Ampere", "8nm (Samsung 8N)", 22000.0, 150.0, 7424, 232, 96, 1125.0, 1590.0, "GDDR6", 256, 448.0, "8.6", 58, 232, "Gen 3", 188.9, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9248u, 9312u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3080 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 150.0, 6144, 192, 96, 1245.0, 1710.0, "GDDR6", 256, 448.0, "8.6", 48, 192, "Gen 3", 168.1, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất. Gồm bản 8GB và 16GB (cùng số nhân, bus 256-bit)."), 9372u, 9436u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3070 Ti Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 125.0, 5888, 184, 96, 1035.0, 1485.0, "GDDR6", 256, 448.0, "8.6", 46, 184, "Gen 3", 139.9, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9376u, 9440u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3070 Laptop GPU", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 125.0, 5120, 160, 80, 1290.0, 1620.0, "GDDR6", 256, 448.0, "8.6", 40, 160, "Gen 3", 132.7, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9373u, 9437u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3060 Laptop GPU", "GA106", "Ampere", "8nm (Samsung 8N)", 12000.0, 115.0, 3840, 120, 48, 1283.0, 1703.0, "GDDR6", 192, 336.0, "8.6", 30, 120, "Gen 3", 104.6, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9504u, 9505u, 9568u, 9569u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3050 Ti Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 80.0, 2560, 80, 32, 1035.0, 1695.0, "GDDR6", 128, 224.0, "8.6", 20, 80, "Gen 3", 69.4, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9507u, 9571u, 9632u, 9696u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3050 Laptop GPU", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 80.0, 2048, 64, 32, 1237.0, 1740.0, "GDDR6", 128, 224.0, "8.6", 16, 64, "Gen 3", 57.0, laptop: true, "Laptop GPU: TGP/xung boost thay đổi theo từng máy (TDP = TGP tối đa, Base = đầu dưới dải xung); TOPS/TFLOPS là ước tính tại xung boost tối đa theo spec nhà sản xuất."), 9634u, 9637u, 9698u, 9701u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3080 10GB", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 320.0, 8704, 272, 96, 1440.0, 1710.0, "GDDR6X", 320, 760.0, "8.6", 68, 272, "Gen 3", 238.1, laptop: false, "Gồm cả bản LHR (0x2216)."), 8710u, 8726u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3080 12GB", "GA102", "Ampere", "8nm (Samsung 8N)", 28300.0, 350.0, 8960, 280, 96, 1260.0, 1710.0, "GDDR6X", 384, 912.0, "8.6", 70, 280, "Gen 3", 245.1, laptop: false), 8714u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3070 Ti", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 290.0, 6144, 192, 96, 1575.0, 1770.0, "GDDR6X", 256, 608.0, "8.6", 48, 192, "Gen 3", 174.0, laptop: false), 9346u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3070", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 220.0, 5888, 184, 96, 1500.0, 1725.0, "GDDR6", 256, 448.0, "8.6", 46, 184, "Gen 3", 162.5, laptop: false, "Gồm cả bản LHR (0x2488)."), 9348u, 9352u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3060 Ti", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 200.0, 4864, 152, 80, 1410.0, 1665.0, "GDDR6", 256, 448.0, "8.6", 38, 152, "Gen 3", 129.6, laptop: false, "Gồm cả bản LHR (0x2489)."), 9350u, 9353u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3060 12GB", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 170.0, 3584, 112, 48, 1320.0, 1777.0, "GDDR6", 192, 360.0, "8.6", 28, 112, "Gen 3", 101.9, laptop: false, "Biến thể GA104 LHR (0x2487)."), 9351u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3060 12GB", "GA106", "Ampere", "8nm (Samsung 8N)", 12000.0, 170.0, 3584, 112, 48, 1320.0, 1777.0, "GDDR6", 192, 360.0, "8.6", 28, 112, "Gen 3", 101.9, laptop: false, "Gồm các biến thể GA106 và LHR (0x2503, 0x2504, 0x2509)."), 9475u, 9476u, 9481u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3060 8GB", "GA104", "Ampere", "8nm (Samsung 8N)", 17400.0, 170.0, 3584, 112, 48, 1320.0, 1777.0, "GDDR6", 128, 240.0, "8.6", 28, 112, "Gen 3", 101.9, laptop: false), 9415u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3050 8GB", "GA106", "Ampere", "8nm (Samsung 8N)", 12000.0, 130.0, 2560, 80, 32, 1550.0, 1777.0, "GDDR6", 128, 224.0, "8.6", 20, 80, "Gen 3", 72.8, laptop: false), 9479u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3050 8GB", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 130.0, 2560, 80, 32, 1550.0, 1777.0, "GDDR6", 128, 224.0, "8.6", 20, 80, "Gen 3", 72.8, laptop: false), 9602u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 3050 6GB", "GA107", "Ampere", "8nm (Samsung 8N)", 8700.0, 70.0, 2304, 72, 32, 1042.0, 1470.0, "GDDR6", 96, 168.0, "8.6", 18, 72, "Gen 3", 54.2, laptop: false), 9604u);
		Add(builder, 4318u, Nv("NVIDIA RTX A2000", "GA106", "Ampere", "8nm (Samsung 8N)", 12000.0, 70.0, 3328, 104, 48, 562.0, 1200.0, "GDDR6 (ECC)", 192, 288.0, "8.6", 26, 104, "Gen 3", 63.9, laptop: false, "Gồm bản 6GB (0x2531) và 12GB (0x2571), cùng số nhân, bus và băng thông."), 9521u, 9585u);
		Add(builder, 4318u, Nv("NVIDIA RTX 2000 Ada Generation", "AD107", "Ada Lovelace", "4nm (TSMC 4N)", 18900.0, 70.0, 2816, 88, 48, null, 2130.0, "GDDR6 (ECC)", 128, 224.0, "8.9", 22, 88, "Gen 4", 96.0, laptop: false, "NVIDIA không công bố xung cơ bản; xung boost suy ra từ công bố 12 TFLOPS FP32."), 10416u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2060 Laptop GPU", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 115.0, 1920, 120, 48, 960.0, 1200.0, "GDDR6", 192, 336.0, "7.5", 30, 240, "Gen 2", null, laptop: true, "Laptop GPU (gồm biến thể Max-Q cùng Device ID): xung boost thay đổi theo máy nên không ước tính INT8 TOPS."), 7953u, 7954u, 7957u, 8017u, 8021u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2070 Laptop GPU", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 115.0, 2304, 144, 64, null, null, "GDDR6", 256, 448.0, "7.5", 36, 288, "Gen 2", null, laptop: true, "Laptop GPU (gồm biến thể Max-Q cùng Device ID): xung boost thay đổi theo máy nên không ước tính INT8 TOPS."), 7952u, 8020u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2070 SUPER Laptop GPU", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 115.0, 2560, 160, 64, null, null, "GDDR6", 256, 448.0, "7.5", 40, 320, "Gen 2", null, laptop: true, "Laptop GPU (gồm biến thể Max-Q cùng Device ID): xung boost thay đổi theo máy nên không ước tính INT8 TOPS."), 7825u, 7889u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2080 Laptop GPU", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 150.0, 2944, 184, 64, null, null, "GDDR6", 256, 448.0, "7.5", 46, 368, "Gen 2", null, laptop: true, "Laptop GPU (gồm biến thể Max-Q cùng Device ID): xung boost thay đổi theo máy nên không ước tính INT8 TOPS."), 7824u, 7888u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2080 SUPER Laptop GPU", "TU104", "Turing", "12nm (TSMC 12FFN)", 13600.0, 150.0, 3072, 192, 64, null, null, "GDDR6", 256, 448.0, "7.5", 48, 384, "Gen 2", null, laptop: true, "Laptop GPU (gồm biến thể Max-Q cùng Device ID): xung boost thay đổi theo máy nên không ước tính INT8 TOPS."), 7827u, 7891u);
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1650 Laptop GPU", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 50.0, 896, 56, 32, 1395.0, 1560.0, "GDDR5 / GDDR6", 128, null, "7.5", 0, 0, null, null, laptop: true, "Băng thông phụ thuộc loại VRAM: 128 GB/s (GDDR5) hoặc 192 GB/s (GDDR6), cùng Device ID nên để trống."), 8081u, 8082u, 8084u, 8086u, 8089u, 8093u);
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1650 Ti Laptop GPU", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 50.0, 1024, 64, 32, 1350.0, 1485.0, "GDDR6", 128, 192.0, "7.5", 0, 0, null, null, laptop: true), 8085u, 8594u);
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1660 Ti Laptop GPU", "TU116", "Turing", "12nm (TSMC 12FFN)", 6600.0, 80.0, 1536, 96, 48, 1455.0, 1590.0, "GDDR6", 192, 288.0, "7.5", 0, 0, null, null, laptop: true), 8593u, 8657u);
		Add(builder, 4098u, Amd("AMD Radeon RX 7600M XT", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, 120.0, 2048, 128, 64, null, null, "GDDR6", 128, 288.0, 32, 64, "WMMA AI Accelerator", laptop: true, "RT Cores = Ray Accelerators (1/CU); Tensor Cores = AI Accelerators (2/CU). Không công bố INT8 TOPS chính thức; xung phụ thuộc TGP của từng máy."), 29680u);
		Add(builder, 4098u, Amd("AMD Radeon 680M", "Rembrandt", "RDNA 2", "6nm (TSMC N6)", 13100.0, null, 768, 48, 8, null, 2200.0, "Shared System Memory", null, null, 12, 0, null, laptop: true, "iGPU 12 CU dùng chung RAM hệ thống (DDR5/LPDDR5); xung tối đa 2200-2400 MHz tùy SKU Ryzen. Device ID 0x1681 cũng được dùng cho Radeon 660M."), 5761u);
		Add(builder, 4098u, Amd("AMD Radeon 780M", "Phoenix", "RDNA 3", "4nm (TSMC N4)", 25000.0, null, 768, 48, 8, null, 2700.0, "Shared System Memory", null, null, 12, 24, "WMMA AI Accelerator", laptop: true, "iGPU 12 CU dùng chung RAM hệ thống (DDR5/LPDDR5). Device ID 0x15BF cũng được dùng cho Radeon 760M."), 5567u);
		Add(builder, 4098u, Amd("AMD Radeon 760M", "Phoenix", "RDNA 3", "4nm (TSMC N4)", 25000.0, null, 512, 32, 8, null, 2600.0, "Shared System Memory", null, null, 8, 16, "WMMA AI Accelerator", laptop: true, "iGPU 8 CU dùng chung RAM hệ thống. Chỉ khớp theo tên vì dùng chung Device ID với Radeon 780M."));
		Add(builder, 4098u, Amd("AMD Radeon RX 6600M", "Navi 23", "RDNA 2", "7nm (TSMC N7)", 11060.0, 100.0, 1792, 112, 64, null, 2177.0, "GDDR6", 128, 224.0, 28, 0, null, laptop: true, "Chỉ khớp theo tên vì Device ID 0x73FF dùng chung với RX 6600 / 6600 XT. Xung boost theo spec AMD (Game Clock thấp hơn)."));
		Add(builder, 4098u, Amd("AMD Radeon 880M", "Strix Point", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 768, 48, null, null, 2900.0, "Shared System Memory", null, null, 12, 24, "WMMA AI Accelerator", laptop: true, "iGPU 12 CU dùng chung RAM hệ thống (LPDDR5X/DDR5). Chỉ khớp theo tên vì Radeon 880M và 890M thường dùng chung Device ID. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 4098u, Amd("AMD Radeon 890M", "Strix Point", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 1024, 64, null, null, 2900.0, "Shared System Memory", null, null, 16, 32, "WMMA AI Accelerator", laptop: true, "iGPU 16 CU dùng chung RAM hệ thống (LPDDR5X/DDR5). Chỉ khớp theo tên vì Radeon 880M và 890M thường dùng chung Device ID. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 4098u, Amd("AMD Radeon 8060S", "Strix Halo", "RDNA 3.5", "4nm (TSMC N4P)", null, null, 2560, 160, null, null, 2900.0, "Shared System Memory", null, null, 40, 80, "WMMA AI Accelerator", laptop: true, "iGPU 40 CU (dòng Ryzen AI Max), dùng chung bộ nhớ LPDDR5X của hệ thống nên không có bus/băng thông VRAM riêng. Chỉ khớp theo tên. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7600M", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, null, 1792, 112, 64, null, null, "GDDR6", 128, null, 28, 56, "WMMA AI Accelerator", laptop: true, "Chỉ khớp theo tên vì Device ID dùng chung với RX 7600M XT / 7600S. TGP, xung và băng thông phụ thuộc từng máy nên để trống."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7900 XTX", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 57700.0, 355.0, 6144, 384, 192, null, 2500.0, "GDDR6", 384, 960.0, 96, 192, "WMMA AI Accelerator", laptop: false, "Chỉ khớp theo tên vì RX 7900 XTX / XT / GRE dùng chung Device ID. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7900 XT", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 57700.0, 315.0, 5376, 336, 192, null, 2400.0, "GDDR6", 320, 800.0, 84, 168, "WMMA AI Accelerator", laptop: false, "Chỉ khớp theo tên vì RX 7900 XTX / XT / GRE dùng chung Device ID. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7900 GRE", "Navi 31", "RDNA 3", "5nm (TSMC N5, GCD) + 6nm (TSMC N6, MCD)", 57700.0, 260.0, 5120, 320, null, null, 2245.0, "GDDR6", 256, 576.0, 80, 160, "WMMA AI Accelerator", laptop: false, "Chỉ khớp theo tên vì RX 7900 XTX / XT / GRE dùng chung Device ID. FP32 tính theo cách AMD công bố (RDNA 3/3.5 có dual-issue nên gấp đôi Shaders x 2 x xung)."));
		Add(builder, 20803u, Adreno("Qualcomm Adreno X1-85 GPU", "Adreno X1", "Adreno X1", "4nm (TSMC N4P)", null, null, null, null, null, true, "GPU tích hợp trong SoC Snapdragon X Elite / X Plus (Windows on ARM), dùng chung LPDDR5X của hệ thống. Qualcomm công bố tối đa 4.6 TFLOPS FP32 nhưng một số SKU thấp hơn, đồng thời không công bố số ALU/xung nên các ô này để trống. NPU Hexagon là khối riêng, không tính vào GPU. Chưa có Device ID xác nhận nên chỉ khớp theo tên (có thể bổ sung Device ID qua gpu_specs.json).", "ADRENO X1-85"));
		Add(builder, 20803u, Adreno("Qualcomm Adreno X1-45 GPU", "Adreno X1", "Adreno X1", "4nm (TSMC N4P)", null, null, null, null, null, true, "GPU tích hợp trong SoC Snapdragon X Plus 8 nhân (Windows on ARM), dùng chung LPDDR5X của hệ thống. Qualcomm công bố khoảng 1.7 TFLOPS FP32, không công bố số ALU/xung nên các ô này để trống. Chưa có Device ID xác nhận nên chỉ khớp theo tên (có thể bổ sung Device ID qua gpu_specs.json).", "ADRENO X1-45"));
		GpuSpecRecord gpuSpecRecord = Igpu("Intel UHD Graphics (Raptor Lake GT1)", "Raptor Lake", "Xe-LP (Gen12.2)", "10nm (Intel 7)", 24, 8, 16, 300.0, 1500.0, laptop: false, "24 EU = 192 shader, tối đa khoảng 0.58 TFLOPS FP32. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.");
		Add(builder, 32902u, gpuSpecRecord, 42888u);
		builder.FamilyIntelUhd = gpuSpecRecord;
		Add(builder, 32902u, Igpu("Intel UHD Graphics 770", "Raptor Lake-S / Alder Lake-S", "Xe-LP (Gen12.2)", "10nm (Intel 7)", 32, 8, 16, 300.0, 1550.0, laptop: false, "Xung boost tối đa 1550 MHz (Alder Lake) hoặc 1650 MHz (Raptor Lake). iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."));
		Add(builder, 32902u, Igpu("Intel UHD Graphics 620", "Kaby Lake-R / Whiskey Lake-U GT2", "Gen9.5", "14nm", 24, 3, 24, 300.0, 1150.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16032u, 16041u, 22807u, 39713u);
		Add(builder, 32902u, Igpu("Intel UHD Graphics 630", "Coffee Lake-H GT2", "Gen9.5", "14nm", 24, 3, 24, 350.0, 1150.0, laptop: true, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16027u);
		Add(builder, 32902u, Igpu("Intel UHD Graphics 630", "Coffee Lake-S / Comet Lake-S GT2", "Gen9.5", "14nm", 24, 3, 24, 350.0, 1150.0, laptop: false, "iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 16017u, 16018u, 16024u, 39877u, 39880u);
		GpuSpecRecord gpuSpecRecord2 = Igpu("Intel Iris Xe Graphics (Tiger Lake, 96 EU)", "Tiger Lake-LP GT2", "Xe-LP (Gen12.1)", "10nm SuperFin", 96, 24, 48, 400.0, 1300.0, laptop: true, "Cấu hình 96 EU (Core i7-1165G7...). Cùng Device ID có SKU 80 EU (Core i5-1135G7...). iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.");
		Add(builder, 32902u, gpuSpecRecord2, 39497u);
		builder.FamilyIrisXe = gpuSpecRecord2;
		Add(builder, 32902u, Igpu("Intel Iris Xe Graphics (Tiger Lake, 80 EU)", "Tiger Lake-LP GT2", "Xe-LP (Gen12.1)", "10nm SuperFin", 80, 20, 40, 400.0, 1300.0, laptop: true, "Cấu hình 80 EU (Core i5-1135G7...). Cùng Device ID có SKU 96 EU. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 39488u);
		Add(builder, 32902u, Igpu("Intel UHD / Iris Xe Graphics (Alder Lake-P GT2, 96 EU)", "Alder Lake-P GT2", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", 96, 24, 48, 300.0, 1400.0, laptop: true, "Cấu hình 96 EU (Core i7-12xxP/H). Một số SKU thấp hơn dùng ít EU hơn trên cùng Device ID. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18086u);
		Add(builder, 32902u, Igpu("Intel UHD / Iris Xe Graphics (Alder Lake-P GT2, 80 EU)", "Alder Lake-P GT2", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", 80, 20, 40, 300.0, 1300.0, laptop: true, "Cấu hình 80 EU (Core i5-12xxP/U). Một số SKU khác dùng ít EU hơn trên cùng Device ID (UHD 64 EU...). iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18088u);
		Add(builder, 32902u, Igpu("Intel UHD / Iris Xe Graphics (Alder Lake / Raptor Lake)", "Alder Lake / Raptor Lake", "Xe-LP (Gen12.2)", "Intel 7 (10nm ESF)", null, null, null, 300.0, null, laptop: true, "Số EU phụ thuộc SKU CPU (64 / 80 / 96 EU) nhưng dùng chung Device ID nên không xác định được. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng."), 18090u, 18096u, 18097u, 18102u, 18104u, 18106u, 18113u, 42912u, 42913u);
		Add(builder, 32902u, Arc("Intel Arc A370M", "ACM-G11", 7200.0, 50.0, 8, 32, 64, 300.0, 1550.0, 64, 112.0, 50.8, laptop: true, "Tensor Cores = XMX Engines (16/Xe-core). INT8 TOPS ước tính = XMX x 256 ops/clk x xung đồ họa 1550 MHz."), 22163u);
		Add(builder, 32902u, Arc("Intel Arc A730M", "ACM-G10", 21700.0, 120.0, 24, 96, 192, 300.0, 1100.0, 192, 336.0, 108.1, laptop: true, "Tensor Cores = XMX Engines (16/Xe-core). INT8 TOPS ước tính = XMX x 256 ops/clk x xung đồ họa 1100 MHz."), 22161u);
		Add(builder, 32902u, Arc("Intel Arc A770", "ACM-G10", 21700.0, 225.0, 32, 128, 256, 2100.0, 2400.0, 256, null, 262.0, laptop: false, "Băng thông: 560 GB/s (bản 16GB, 17.5 Gbps) hoặc 512 GB/s (bản 8GB, 16 Gbps) - cùng Device ID nên để trống. Tensor Cores = XMX Engines."), 22176u);
		Add(builder, 4318u, Nv("NVIDIA GeForce MX350", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 20.0, 640, 40, 16, 1354.0, 1468.0, "GDDR5", 64, 56.0, "6.1", 0, 0, null, null, laptop: true, "Laptop GPU: Device ID dùng chung/khác nhau theo SKU nên chỉ khớp theo tên. Thông số theo Technical City / TechPowerUp (xung và TGP thay đổi theo từng máy)."));
		Add(builder, 4318u, Nv("NVIDIA GeForce MX450", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 25.0, 896, 56, 16, 1395.0, 1575.0, "GDDR5 / GDDR6", 64, null, "7.5", 0, 0, null, null, laptop: true, "Laptop GPU: Device ID dùng chung/khác nhau theo SKU nên chỉ khớp theo tên. Thông số theo Technical City / TechPowerUp (xung và TGP thay đổi theo từng máy). Băng thông phụ thuộc loại VRAM (GDDR5 hoặc GDDR6) nên để trống."));
		Add(builder, 4318u, Nv("NVIDIA GeForce MX550", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 25.0, 1024, 64, 16, 1320.0, 1665.0, "GDDR6", 64, 96.0, "7.5", 0, 0, null, null, laptop: true, "Laptop GPU: Device ID dùng chung/khác nhau theo SKU nên chỉ khớp theo tên. Thông số theo Technical City / TechPowerUp (xung và TGP thay đổi theo từng máy)."));
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1050", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 75.0, 640, 40, 32, 1354.0, 1455.0, "GDDR5", 128, 112.0, "6.1", 0, 0, null, null, laptop: false, "Bản laptop có TGP/xung khác bản desktop."), 7297u);
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1050 Ti", "GP107", "Pascal", "14nm (Samsung 14LPP)", 3300.0, 75.0, 768, 48, 32, 1290.0, 1392.0, "GDDR5", 128, 112.0, "6.1", 0, 0, null, null, laptop: false, "Bản laptop có TGP/xung khác bản desktop."), 7298u);
		Add(builder, 4318u, Nv("NVIDIA GeForce GTX 1650", "TU117", "Turing", "12nm (TSMC 12FFN)", 4700.0, 75.0, 896, 56, 32, 1485.0, 1665.0, "GDDR5 / GDDR6", 128, null, "7.5", 0, 0, null, null, laptop: false, "Băng thông: 128 GB/s (GDDR5) hoặc 192 GB/s (GDDR6) tùy phiên bản nên để trống."), 8066u);
		Add(builder, 4318u, Nv("NVIDIA GeForce RTX 2060", "TU106", "Turing", "12nm (TSMC 12FFN)", 10800.0, 160.0, 1920, 120, 48, 1365.0, 1680.0, "GDDR6", 192, 336.0, "7.5", 30, 240, "Gen 2", null, laptop: false, "Bản RTX 2060 12GB dùng cấu hình cao hơn (2176 CUDA Cores)."), 7944u, 7817u);
		Add(builder, 4098u, Amd("AMD Radeon RX 6600", "Navi 23", "RDNA 2", "7nm (TSMC N7)", 11060.0, 132.0, 1792, 112, 64, 1626.0, 2491.0, "GDDR6", 128, 224.0, 28, 0, null, laptop: false, "Chỉ khớp theo tên vì Device ID 0x73FF dùng chung với RX 6600 XT / 6600M."));
		Add(builder, 4098u, Amd("AMD Radeon RX 6600 XT", "Navi 23", "RDNA 2", "7nm (TSMC N7)", 11060.0, 160.0, 2048, 128, 64, 1968.0, 2589.0, "GDDR6", 128, 256.0, 32, 0, null, laptop: false, "Chỉ khớp theo tên vì Device ID 0x73FF dùng chung với RX 6600 / 6600M."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7600", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, 165.0, 2048, 128, 64, 1720.0, 2655.0, "GDDR6", 128, 288.0, 32, 64, "WMMA AI Accelerator", laptop: false, "Chỉ khớp theo tên vì Device ID 0x7480 dùng chung với RX 7600 XT / 7600M XT / PRO W7600. FP32 theo cách AMD công bố (dual-issue)."));
		Add(builder, 4098u, Amd("AMD Radeon RX 7600 XT", "Navi 33", "RDNA 3", "6nm (TSMC N6)", 13300.0, 190.0, 2048, 128, 64, null, 2755.0, "GDDR6", 128, 288.0, 32, 64, "WMMA AI Accelerator", laptop: false, "Chỉ khớp theo tên vì Device ID 0x7480 dùng chung với RX 7600. FP32 theo cách AMD công bố (dual-issue)."));
		Add(builder, 4098u, new GpuSpecRecord
		{
			CommercialName = "AMD Radeon(TM) Vega Graphics (Ryzen APU)",
			Codename = "Raven Ridge / Picasso / Renoir / Cezanne",
			Architecture = "GCN 5 (Vega)",
			ShaderUnitName = "Stream Processors (SPs) / Compute Units",
			MemoryType = "Shared System Memory",
			ShaderUnitLabel = "Stream Processors",
			IsLaptop = true,
			Notes = "Radeon Vega 3 - Vega 11: số CU, tiến trình (14nm/12nm/7nm) và xung phụ thuộc SKU Ryzen nhưng dùng chung Device ID nên để trống. iGPU dùng chung RAM hệ thống nên không có bus/băng thông VRAM riêng.",
			Aliases = new string[1] { NormalizeName("Radeon Vega") }
		}, 5597u, 5592u, 5686u, 5688u, 5708u);
		Add(builder, 32902u, Arc("Intel Arc A380", "ACM-G11", 7200.0, 75.0, 8, 32, 64, 2000.0, 2450.0, 96, 186.0, null, laptop: false, "Tensor Cores = XMX Engines (16/Xe-core). Không công bố INT8 TOPS chính thức nên để trống."), 22181u);
		Add(builder, 32902u, Arc("Intel Arc A750", "ACM-G10", 21700.0, 225.0, 28, 112, 224, 2050.0, 2400.0, 256, 512.0, null, laptop: false, "Tensor Cores = XMX Engines (16/Xe-core). Không công bố INT8 TOPS chính thức nên để trống."), 22177u);
		AddExtendedCatalog(builder);
		return builder;
	}

	public static int Reload()
	{
		Snapshot next;
		try
		{
			List<JsonEntry> json = ReadBestCache(out string version, out string source);
			next = Compose(Embedded, json, version, source);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuSpecsDb.Reload", ex);
			return -1;
		}
		_stateLazy = new Lazy<Snapshot>(() => next, isThreadSafe: true);
		RaiseReloaded();
		return next.JsonCount;
	}

	public static bool Validate(string json, out int recordCount, out string? version, out string? error)
	{
		bool flag = TryParse(json, out List<JsonEntry> entries, out version, out error);
		recordCount = (flag ? entries.Count : 0);
		return flag;
	}

	public static int LoadRemoteSpecsFromJson(string json, string? sourceLabel = "memory")
	{
		try
		{
			if (!TryParse(json, out List<JsonEntry> entries, out string version, out string error) || entries.Count == 0)
			{
				Diag.Silent("GpuSpecsDb.LoadRemoteSpecsFromJson invalid: " + error);
				return -1;
			}
			Snapshot next = Compose(Embedded, entries, version, sourceLabel);
			_stateLazy = new Lazy<Snapshot>(() => next, isThreadSafe: true);
			RaiseReloaded();
			return next.JsonCount;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuSpecsDb.LoadRemoteSpecsFromJson", ex);
			return -1;
		}
	}

	private static void RaiseReloaded()
	{
		Action reloaded = Reloaded;
		if (reloaded == null)
		{
			return;
		}
		Delegate[] invocationList = reloaded.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action)obj)();
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuSpecsDb.Reloaded", ex);
			}
		}
	}

	private static Snapshot LoadInitial()
	{
		try
		{
			List<JsonEntry> json = ReadBestCache(out string version, out string source);
			return Compose(Embedded, json, version, source);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuSpecsDb.LoadInitial", ex);
			return Compose(Embedded, null, null, null);
		}
	}

	private static Snapshot Compose(Builder embedded, List<JsonEntry>? json, string? version, string? source)
	{
		Dictionary<(uint, uint), GpuSpecRecord> dictionary = new Dictionary<(uint, uint), GpuSpecRecord>(embedded.Table);
		List<KeyValuePair<uint, GpuSpecRecord>> list = new List<KeyValuePair<uint, GpuSpecRecord>>();
		if (json != null)
		{
			HashSet<(uint, uint)> hashSet = new HashSet<(uint, uint)>();
			foreach (JsonEntry item2 in json)
			{
				list.Add(new KeyValuePair<uint, GpuSpecRecord>(item2.Vendor, item2.Rec));
				uint[] ids = item2.Ids;
				foreach (uint item in ids)
				{
					if (hashSet.Add((item2.Vendor, item)))
					{
						dictionary[(item2.Vendor, item)] = item2.Rec;
					}
				}
			}
		}
		list.AddRange(embedded.Records);
		return new Snapshot
		{
			Table = dictionary,
			Index = BuildIndex(list),
			FamilyIrisXe = embedded.FamilyIrisXe,
			FamilyIntelUhd = embedded.FamilyIntelUhd,
			JsonCount = (json?.Count ?? 0),
			JsonVersion = ((json == null) ? null : version),
			JsonSource = ((json == null) ? null : source)
		};
	}

	private static List<JsonEntry>? ReadBestCache(out string? version, out string? source)
	{
		version = null;
		source = null;
		List<JsonEntry> list = null;
		DateTime dateTime = DateTime.MinValue;
		foreach (string cachePath in CachePaths)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(cachePath);
				if (!fileInfo.Exists || fileInfo.Length == 0L || fileInfo.Length > 4194304)
				{
					continue;
				}
				string text = File.ReadAllText(cachePath, Encoding.UTF8);
				string path = cachePath + ".meta";
				if (File.Exists(path))
				{
					try
					{
						string[] array = File.ReadAllLines(path, Encoding.UTF8);
						if (array.Length > 2 && !string.IsNullOrWhiteSpace(array[2]))
						{
							string signatureHex = array[2].Trim();
							string s = text.TrimStart('\ufeff');
							if (!ApiSigner.VerifyDataSignature(Encoding.UTF8.GetBytes(s), signatureHex))
							{
								Diag.Log("GPU", "Warn", "Bỏ qua " + cachePath + ": chữ ký HMAC trong .meta không khớp.");
								continue;
							}
							goto end_IL_0079;
						}
						end_IL_0079:;
					}
					catch (Exception ex)
					{
						Diag.Silent("GpuSpecsDb.VerifyCacheHmac", ex);
					}
				}
				if (!TryParse(text, out List<JsonEntry> entries, out string version2, out string error))
				{
					Diag.Silent("GpuSpecsDb: " + cachePath + " không hợp lệ: " + error);
					continue;
				}
				DateTime lastWriteTimeUtc = fileInfo.LastWriteTimeUtc;
				if (list == null || lastWriteTimeUtc > dateTime)
				{
					list = entries;
					dateTime = lastWriteTimeUtc;
					version = version2;
					source = cachePath;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("GpuSpecsDb.ReadCache", ex2);
			}
		}
		return list;
	}

	private static bool TryParse(string json, out List<JsonEntry> entries, out string? version, out string? error)
	{
		entries = new List<JsonEntry>();
		version = null;
		error = null;
		if (string.IsNullOrWhiteSpace(json))
		{
			error = "Nội dung rỗng.";
			return false;
		}
		try
		{
			JsonDocumentOptions options = new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip,
				MaxDepth = 16
			};
			using (JsonDocument jsonDocument = JsonDocument.Parse(json.TrimStart('\ufeff'), options))
			{
				JsonElement rootElement = jsonDocument.RootElement;
				JsonElement value = default;
				if (rootElement.ValueKind == JsonValueKind.Array)
				{
					value = rootElement;
				}
				else
				{
					if (rootElement.ValueKind != JsonValueKind.Object)
					{
						error = "Gốc JSON phải là object hoặc mảng.";
						return false;
					}
					version = GetString(rootElement, "version");
					if (!rootElement.TryGetProperty("gpus", out value) || value.ValueKind != JsonValueKind.Array)
					{
						error = "Thiếu mảng \"gpus\".";
						return false;
					}
				}
				int num = 0;
				foreach (JsonElement item in value.EnumerateArray())
				{
					num++;
					if (num <= 5000)
					{
						JsonEntry jsonEntry = ParseEntry(item, out string why);
						if (jsonEntry == null)
						{
							Diag.Silent("GpuSpecsDb: bỏ qua bản ghi JSON #" + num + ": " + why);
						}
						else
						{
							entries.Add(jsonEntry);
						}
						continue;
					}
					break;
				}
			}
			return true;
		}
		catch (JsonException ex)
		{
			error = ex.Message;
			return false;
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			return false;
		}
	}

	private static JsonEntry? ParseEntry(JsonElement el, out string why)
	{
		why = string.Empty;
		if (el.ValueKind != JsonValueKind.Object)
		{
			why = "không phải object";
			return null;
		}
		if (!TryParseVendor(el, out var vendor))
		{
			why = "vendor_id thiếu hoặc không hợp lệ";
			return null;
		}
		string text = GetString(el, "name") ?? string.Empty;
		if (text.Length == 0 || text.Length > 160)
		{
			why = "name thiếu hoặc quá dài";
			return null;
		}
		List<uint> list = new List<uint>();
		if (el.TryGetProperty("device_ids", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (list.Count < 256 && TryParseId(item, out var id))
				{
					list.Add(id);
				}
			}
		}
		List<string> list2 = new List<string>();
		if (el.TryGetProperty("aliases", out var value2) && value2.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value2.EnumerateArray())
			{
				if (item2.ValueKind == JsonValueKind.String && list2.Count < 16)
				{
					string text2 = NormalizeName(item2.GetString());
					if (text2.Length >= 4)
					{
						list2.Add(text2);
					}
				}
			}
		}
		int? num = GetInt(el, "shaders");
		int? cudaCores = GetInt(el, "unit_count") ?? num;
		double? number = GetNumber(el, "boost_clock_mhz");
		double? fp32Tflops = GetNumber(el, "fp32_tflops") ?? Tflops(num, number);
		GpuSpecRecord rec = new GpuSpecRecord
		{
			CommercialName = text,
			Codename = (GetString(el, "codename") ?? string.Empty),
			Architecture = (GetString(el, "architecture") ?? string.Empty),
			ProcessNm = (GetString(el, "process") ?? string.Empty),
			TransistorsMillion = GetNumber(el, "transistors_million"),
			TdpWatts = GetNumber(el, "tdp_watts"),
			ShaderUnitName = (GetString(el, "shader_unit_name") ?? DefaultUnitName(vendor)),
			ShadersCount = num,
			RopsCount = GetInt(el, "rops"),
			TmusCount = GetInt(el, "tmus"),
			Fp32Tflops = fp32Tflops,
			BaseClockMhz = GetNumber(el, "base_clock_mhz"),
			BoostClockMhz = number,
			MemoryType = (GetString(el, "memory_type") ?? string.Empty),
			BusWidthBits = GetInt(el, "bus_width_bits"),
			BandwidthGbps = GetNumber(el, "bandwidth_gbps"),
			CudaComputeCapability = GetString(el, "cuda_compute_capability"),
			TensorCores = GetInt(el, "tensor_cores").GetValueOrDefault(),
			RtCores = GetInt(el, "rt_cores").GetValueOrDefault(),
			EstimatedInt8Tops = GetNumber(el, "int8_tops"),
			CudaCores = cudaCores,
			ShaderUnitLabel = (GetString(el, "shader_unit_label") ?? DefaultUnitLabel(vendor)),
			TensorCoreGen = GetString(el, "tensor_core_gen"),
			IsLaptop = GetBool(el, "is_laptop", def: false),
			Notes = GetString(el, "notes"),
			Aliases = list2,
			Origin = "json",
			RtCoreGen = GetString(el, "rt_core_gen"),
			EccSupported = GetNullableBool(el, "ecc"),
			TgpRange = GetString(el, "tgp_range"),
			PcieInterface = GetString(el, "pcie_interface"),
			AiTopsText = GetString(el, "ai_tops"),
			DisplayOutputs = GetString(el, "display_outputs"),
			IsWorkstation = GetBool(el, "is_workstation", def: false),
			VramGb = GetNumber(el, "vram_gb")
		};
		return new JsonEntry
		{
			Vendor = vendor,
			Rec = rec,
			Ids = list.ToArray()
		};
	}

	private static string DefaultUnitName(uint vendor)
	{
		return vendor switch
		{
			4318u => "CUDA Cores", 
			4098u => "Stream Processors (SPs) / Compute Units", 
			32902u => "Shading Units", 
			20803u => "Adreno Compute Units", 
			_ => "Shader Units", 
		};
	}

	private static string DefaultUnitLabel(uint vendor)
	{
		return vendor switch
		{
			4318u => "CUDA Cores", 
			4098u => "Stream Processors", 
			32902u => "EUs", 
			20803u => "Adreno Compute Units", 
			_ => "Shader Units", 
		};
	}

	private static bool TryParseVendor(JsonElement o, out uint vendor)
	{
		vendor = 0u;
		if (!o.TryGetProperty("vendor_id", out var value) && !o.TryGetProperty("vendor", out value))
		{
			return false;
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			switch ((value.GetString() ?? string.Empty).Trim().ToLowerInvariant())
			{
			case "nvidia":
				vendor = 4318u;
				return true;
			case "amd":
			case "ati":
				vendor = 4098u;
				return true;
			case "intel":
				vendor = 32902u;
				return true;
			case "qualcomm":
				vendor = 20803u;
				return true;
			}
		}
		if (TryParseId(value, out vendor))
		{
			return vendor != 0;
		}
		return false;
	}

	private static bool TryParseId(JsonElement v, out uint id)
	{
		id = 0u;
		if (v.ValueKind == JsonValueKind.Number)
		{
			return v.TryGetUInt32(out id);
		}
		if (v.ValueKind != JsonValueKind.String)
		{
			return false;
		}
		string text = (v.GetString() ?? string.Empty).Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(2);
		}
		if (text.Length > 0 && text.Length <= 8)
		{
			return uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out id);
		}
		return false;
	}

	private static string? GetString(JsonElement o, string prop)
	{
		if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty(prop, out var value))
		{
			return null;
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			string text = value.GetString();
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text.Trim();
			}
			return null;
		}
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.GetRawText();
		}
		return null;
	}

	private static double? GetNumber(JsonElement o, string prop)
	{
		if (!o.TryGetProperty(prop, out var value))
		{
			return null;
		}
		double result;
		if (value.ValueKind == JsonValueKind.Number)
		{
			if (!value.TryGetDouble(out result))
			{
				return null;
			}
		}
		else
		{
			if (value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			if (!double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result))
			{
				return null;
			}
		}
		if (double.IsNaN(result) || double.IsInfinity(result) || result < 0.0 || result > 1000000000.0)
		{
			return null;
		}
		return result;
	}

	private static int? GetInt(JsonElement o, string prop)
	{
		double? number = GetNumber(o, prop);
		if (!number.HasValue || number.Value > 10000000.0)
		{
			return null;
		}
		return (int)Math.Round(number.Value);
	}

	private static bool? GetNullableBool(JsonElement o, string prop)
	{
		if (!o.TryGetProperty(prop, out var value) || value.ValueKind == JsonValueKind.Null)
		{
			return null;
		}
		bool flag = GetBool(o, prop, def: true);
		bool flag2 = GetBool(o, prop, def: false);
		if (flag != flag2)
		{
			return null;
		}
		return flag;
	}

	private static bool GetBool(JsonElement o, string prop, bool def)
	{
		if (!o.TryGetProperty(prop, out var value))
		{
			return def;
		}
		switch (value.ValueKind)
		{
		case JsonValueKind.True:
			return true;
		case JsonValueKind.False:
			return false;
		case JsonValueKind.Number:
		{
			if (!value.TryGetInt32(out var value2))
			{
				return def;
			}
			return value2 != 0;
		}
		case JsonValueKind.String:
		{
			string a = value.GetString();
			if (string.Equals(a, "1", StringComparison.Ordinal) || string.Equals(a, "true", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (string.Equals(a, "0", StringComparison.Ordinal) || string.Equals(a, "false", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			return def;
		}
		default:
			return def;
		}
	}

	private static GpuSpecRecord MatchByPattern(Snapshot s, uint vendorId, string norm)
	{
		if (string.IsNullOrEmpty(norm))
		{
			return null;
		}
		bool flag = PatLaptopWord.IsMatch(norm);
		bool num = vendorId == 0 || vendorId == 4318;
		bool flag2 = vendorId == 0 || vendorId == 4098 || vendorId == 4130;
		bool flag3 = vendorId == 0 || vendorId == 32902;
		if (num)
		{
			if (PatT1200.IsMatch(norm))
			{
				GpuSpecRecord gpuSpecRecord = FindByCommercialName(s, 4318u, "NVIDIA T1200 Laptop GPU");
				if (gpuSpecRecord != null)
				{
					return gpuSpecRecord;
				}
			}
			Match match = PatTSeries.Match(norm);
			if (match.Success)
			{
				GpuSpecRecord gpuSpecRecord2 = FindTSeries(s, match.Groups[1].Value, flag, norm);
				if (gpuSpecRecord2 != null)
				{
					return gpuSpecRecord2;
				}
			}
			Match match2 = PatRtxA.Match(norm);
			if (match2.Success)
			{
				GpuSpecRecord gpuSpecRecord3 = FindRtxA(s, match2.Groups[1].Value, flag, norm);
				if (gpuSpecRecord3 != null)
				{
					return gpuSpecRecord3;
				}
			}
			Match match3 = PatRtxAda.Match(norm);
			if (match3.Success)
			{
				string value = match3.Groups[1].Value;
				bool flag4 = norm.Contains(" SFF ");
				string commercialName;
				if (flag)
				{
					commercialName = "NVIDIA RTX " + value + " Ada Generation Laptop GPU";
				}
				else
				{
					commercialName = (flag4 ? ("NVIDIA RTX " + value + " SFF Ada Generation") : ("NVIDIA RTX " + value + " Ada Generation"));
				}
				GpuSpecRecord gpuSpecRecord4 = FindByCommercialName(s, 4318u, commercialName);
				if (gpuSpecRecord4 != null)
				{
					return gpuSpecRecord4;
				}
			}
		}
		if (flag2)
		{
			Match match4 = PatRadeonPro.Match(norm);
			if (match4.Success)
			{
				GpuSpecRecord gpuSpecRecord5 = FindByCommercialName(s, 4098u, "AMD Radeon Pro " + match4.Groups[1].Value);
				if (gpuSpecRecord5 != null)
				{
					return gpuSpecRecord5;
				}
			}
			Match match5 = PatRadeonMobile.Match(norm);
			if (match5.Success)
			{
				string value2 = match5.Groups[1].Value;
				GpuSpecRecord gpuSpecRecord6 = FindByCommercialName(s, 4098u, "AMD Radeon " + value2) ?? FindByCommercialName(s, 4098u, "AMD Radeon RX " + value2);
				if (gpuSpecRecord6 != null)
				{
					return gpuSpecRecord6;
				}
			}
		}
		if (flag3)
		{
			Match match6 = PatArc.Match(norm);
			if (match6.Success)
			{
				string value3 = match6.Groups[1].Value;
				string text = (norm.Contains("ARC PRO") ? ("Intel Arc Pro " + value3) : ("Intel Arc " + value3));
				GpuSpecRecord gpuSpecRecord7 = FindByCommercialName(s, 32902u, text) ?? FindByCommercialName(s, 32902u, text + " Graphics") ?? FindByCommercialName(s, 32902u, text + " GPU");
				if (gpuSpecRecord7 != null)
				{
					return gpuSpecRecord7;
				}
			}
		}
		if (vendorId == 0 || vendorId == 20803)
		{
			Match match7 = PatAdreno.Match(norm);
			if (match7.Success)
			{
				string text2 = ((match7.Groups[1].Success && match7.Groups[1].Value.Length > 0) ? match7.Groups[1].Value : match7.Groups[2].Value);
				GpuSpecRecord gpuSpecRecord8 = FindByCommercialName(s, 20803u, "Qualcomm Adreno X1-" + text2 + " GPU");
				if (gpuSpecRecord8 != null)
				{
					return gpuSpecRecord8;
				}
			}
			Match match8 = PatSnapdragon.Match(norm);
			if (match8.Success)
			{
				GpuSpecRecord gpuSpecRecord9 = (string.Equals(match8.Groups[1].Value, "ELITE", StringComparison.OrdinalIgnoreCase) ? FindByCommercialName(s, 20803u, "Qualcomm Adreno X1-85 GPU") : null);
				if (gpuSpecRecord9 != null)
				{
					return gpuSpecRecord9;
				}
			}
		}
		if (vendorId == 0 || vendorId == 4203)
		{
			Match match9 = PatApple.Match(norm);
			if (match9.Success)
			{
				string value4 = match9.Groups[1].Value;
				string text3 = ((match9.Groups[2].Success && match9.Groups[2].Value.Length > 0) ? (" " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(match9.Groups[2].Value.ToLowerInvariant())) : string.Empty);
				GpuSpecRecord gpuSpecRecord10 = FindByCommercialName(s, 4203u, "Apple M" + value4 + text3 + " GPU");
				if (gpuSpecRecord10 != null)
				{
					return gpuSpecRecord10;
				}
			}
		}
		return null;
	}

	private static GpuSpecRecord FindTSeries(Snapshot s, string num, bool laptop, string norm)
	{
		bool flag = norm.Contains("QUADRO");
		List<string> list = new List<string>();
		switch (num)
		{
		case "500":
			list.Add("NVIDIA T500");
			break;
		case "550":
			list.Add("NVIDIA T550 Laptop GPU");
			break;
		case "600":
			if (laptop)
			{
				list.Add("NVIDIA T600 Laptop GPU");
				list.Add("NVIDIA T600");
			}
			else
			{
				list.Add("NVIDIA T600");
				list.Add("NVIDIA T600 Laptop GPU");
			}
			break;
		case "1000":
			if (laptop | flag)
			{
				list.Add("NVIDIA Quadro T1000 Mobile");
				list.Add("NVIDIA T1000 8GB");
			}
			else
			{
				list.Add("NVIDIA T1000 8GB");
				list.Add("NVIDIA Quadro T1000 Mobile");
			}
			break;
		case "2000":
			list.Add("NVIDIA Quadro T2000 Mobile");
			break;
		case "400":
			list.Add("NVIDIA T400");
			break;
		}
		foreach (string item in list)
		{
			GpuSpecRecord gpuSpecRecord = FindByCommercialName(s, 4318u, item);
			if (gpuSpecRecord != null)
			{
				return gpuSpecRecord;
			}
		}
		return null;
	}

	private static GpuSpecRecord FindRtxA(Snapshot s, string num, bool laptop, string norm)
	{
		Match match = CapacityRegex.Match(norm);
		string text = (match.Success ? (" " + match.Groups[1].Value + "GB") : string.Empty);
		List<string> list = new List<string>();
		if (laptop)
		{
			if (text.Length > 0)
			{
				list.Add("NVIDIA RTX A" + num + text + " Laptop GPU");
			}
			list.Add("NVIDIA RTX A" + num + " Laptop GPU");
			list.Add("NVIDIA RTX A" + num);
		}
		else
		{
			list.Add("NVIDIA RTX A" + num);
			list.Add("NVIDIA RTX A" + num + " Laptop GPU");
		}
		foreach (string item in list)
		{
			GpuSpecRecord gpuSpecRecord = FindByCommercialName(s, 4318u, item);
			if (gpuSpecRecord != null)
			{
				return gpuSpecRecord;
			}
		}
		return null;
	}

	private static GpuArchProfile P(string key, uint vendor, string arch, string die, string process, string cc, int tensorGen, string tensorLabel, int rtGen, string rtLabel, string dx, string vk, string gl, string cl, string display, string engine, string codecs, string dgpuMem, string dgpuPcie, string aiFw, bool integrated)
	{
		return new GpuArchProfile
		{
			Key = key,
			Vendor = vendor,
			Architecture = arch,
			Die = die,
			Process = process,
			ComputeCapability = cc,
			TensorGen = tensorGen,
			TensorLabel = tensorLabel,
			RtGen = rtGen,
			RtLabel = rtLabel,
			DirectX = dx,
			Vulkan = vk,
			OpenGl = gl,
			OpenCl = cl,
			Display = display,
			VideoEngine = engine,
			Codecs = codecs,
			DgpuMemory = dgpuMem,
			DgpuPcie = dgpuPcie,
			AiFrameworks = aiFw,
			IntegratedByDefault = integrated
		};
	}

	private static Dictionary<string, GpuArchProfile> BuildProfiles()
	{
		Dictionary<string, GpuArchProfile> d = new Dictionary<string, GpuArchProfile>(StringComparer.Ordinal);
		Action<GpuArchProfile> action = (GpuArchProfile p) =>
		{
			d[p.Key] = p;
		};
		action(P("NV-BW", 4318u, "Blackwell", "GB20x", "4nm (TSMC 4N)", "12.0", 5, "Tensor Cores", 4, "RT Cores", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 2.1b (UHBR20) • HDMI 2.1b", "NVIDIA NVENC thế hệ 9 / NVDEC thế hệ 6", "NVENC/NVDEC thế hệ mới (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit 4:2:2, AVC H.264 4:2:2)", "GDDR7", "PCIe 5.0 x16 / x8", "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible", integrated: false));
		action(P("NV-ADA", 4318u, "Ada Lovelace", "AD10x", "4nm (TSMC 4N)", "8.9", 4, "Tensor Cores", 3, "RT Cores", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 1.4a • HDMI 2.1", "NVIDIA NVENC thế hệ 8 / NVDEC thế hệ 5", "NVENC/NVDEC thế hệ mới (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264)", "GDDR6", "PCIe 4.0 x16 / x8", "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible", integrated: false));
		action(P("NV-AMP", 4318u, "Ampere", "GA10x", "8nm (Samsung 8N)", "8.6", 3, "Tensor Cores", 2, "RT Cores", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 1.4a • HDMI 2.1", "NVIDIA NVENC thế hệ 7 / NVDEC thế hệ 5", "NVENC (HEVC 10-bit, AVC H.264) • NVDEC (Hỗ trợ AV1 Decode, HEVC 10-bit, VP9)", "GDDR6", "PCIe 4.0 x16", "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible", integrated: false));
		action(P("NV-TUR", 4318u, "Turing", "TU10x", "12nm (TSMC 12FFN)", "7.5", 2, "Tensor Cores", 1, "RT Cores", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 1.4a • HDMI 2.0b", "NVIDIA NVENC thế hệ 7 / NVDEC thế hệ 4", "NVENC (HEVC 10-bit, AVC H.264) • NVDEC (HEVC 10-bit, VP9)", "GDDR6", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible", integrated: false));
		action(P("NV-TUR16", 4318u, "Turing", "TU116 / TU117", "12nm (TSMC 12FFN)", "7.5", 0, "Tensor Cores", 0, "RT Cores", "DirectX 12 (FL 12_1)", "1.4", "4.6", "3.0", "DisplayPort 1.4a • HDMI 2.0b", "NVIDIA NVENC thế hệ 6 - 7 / NVDEC thế hệ 4", "NVENC (HEVC, AVC H.264) • NVDEC (HEVC 10-bit, VP9)", "GDDR6", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime • CUDA Compatible (không có Tensor Core - TensorRT chạy trên nhân CUDA)", integrated: false));
		action(P("NV-VOLTA", 4318u, "Volta", "GV100", "12nm (TSMC 12FFN)", "7.0", 1, "Tensor Cores", 0, "RT Cores", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.4 • HDMI 2.0b", "NVIDIA NVENC thế hệ 6 / NVDEC thế hệ 3", "NVENC (HEVC, AVC H.264) • NVDEC (HEVC 10-bit, VP9)", "HBM2", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible", integrated: false));
		action(P("NV-PAS", 4318u, "Pascal", "GP10x", "14nm (Samsung 14LPP) / 16nm (TSMC 16FF)", "6.1", 0, "Tensor Cores", 0, "RT Cores", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.4 • HDMI 2.0b", "NVIDIA NVENC thế hệ 6 / NVDEC thế hệ 3", "NVENC (HEVC 10-bit, AVC H.264) • NVDEC (HEVC 10-bit, VP9)", "GDDR5", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime • CUDA Compatible (không có Tensor Core - TensorRT chạy trên nhân CUDA)", integrated: false));
		action(P("NV-MAX", 4318u, "Maxwell", "GM10x / GM20x", "28nm (TSMC 28HP)", "5.2", 0, "Tensor Cores", 0, "RT Cores", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.2 • HDMI 2.0", "NVIDIA NVENC thế hệ 5 / NVDEC thế hệ 2", "NVENC (AVC H.264, HEVC tùy chip) • NVDEC (AVC H.264, HEVC tùy chip)", "GDDR5", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime • CUDA Compatible (không có Tensor Core - TensorRT chạy trên nhân CUDA)", integrated: false));
		action(P("AMD-R4", 4098u, "RDNA 4", "Navi 4x", "4nm (TSMC N4P)", null, 2, "AI Accelerators", 3, "Ray Accelerators", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "2.0", "DisplayPort 2.1a (UHBR13.5) • HDMI 2.1b", "AMD Video Core Next (VCN 5.0)", "VCN 5 (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9 Decode)", "GDDR6", "PCIe 5.0 x16", "DirectML Available • ONNX Runtime • AMD ROCm / HIP SDK (tùy dòng)", integrated: false));
		action(P("AMD-R35", 4098u, "RDNA 3.5", "Strix / Krackan / Strix Halo", "4nm (TSMC N4P)", null, 1, "AI Accelerators", 2, "Ray Accelerators", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "2.0", "DisplayPort 2.1 (UHBR10) • HDMI 2.1", "AMD Video Core Next (VCN 4.0)", "VCN 4 (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9 Decode)", "LPDDR5X (Shared)", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • AMD ROCm / HIP SDK (tùy dòng)", integrated: true));
		action(P("AMD-R3", 4098u, "RDNA 3", "Navi 3x / Phoenix", "5nm + 6nm (TSMC, chiplet) / 4nm (Phoenix)", null, 1, "AI Accelerators", 2, "Ray Accelerators", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "2.0", "DisplayPort 2.1 (UHBR13.5) • HDMI 2.1", "AMD Video Core Next (VCN 4.0)", "VCN 4 (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9 Decode)", "GDDR6", "PCIe 4.0 x16 / x8", "DirectML Available • ONNX Runtime • AMD ROCm / HIP SDK (tùy dòng)", integrated: false));
		action(P("AMD-R2", 4098u, "RDNA 2", "Navi 2x / Rembrandt", "7nm (TSMC N7) / 6nm (TSMC N6)", null, 0, "AI Accelerators", 1, "Ray Accelerators", "DirectX 12 Ultimate (FL 12_2)", "1.3", "4.6", "2.0", "DisplayPort 1.4a • HDMI 2.1", "AMD Video Core Next (VCN 3.0)", "VCN 3 (Hỗ trợ AV1 Decode, HEVC 10-bit, AVC H.264, VP9 Decode)", "GDDR6", "PCIe 4.0 x16 / x8 / x4", "DirectML Available • ONNX Runtime", integrated: false));
		action(P("AMD-R1", 4098u, "RDNA 1", "Navi 1x", "7nm (TSMC N7)", null, 0, "AI Accelerators", 0, "Ray Accelerators", "DirectX 12 (FL 12_1)", "1.3", "4.6", "2.0", "DisplayPort 1.4 (DSC) • HDMI 2.0b", "AMD Video Core Next (VCN 2.0)", "VCN 2 (HEVC 10-bit, AVC H.264, VP9 Decode)", "GDDR6", "PCIe 4.0 x16 / x8", "DirectML Available • ONNX Runtime", integrated: false));
		action(P("AMD-GCN5", 4098u, "GCN 5 (Vega)", "Vega 10 / Raven / Renoir / Cezanne", "14nm / 12nm / 7nm (tùy chip)", null, 0, "AI Accelerators", 0, "Ray Accelerators", "DirectX 12 (FL 12_1)", "1.3", "4.6", "2.0", "DisplayPort 1.4 • HDMI 2.0b", "AMD Video Core Next (VCN 1.0 / 2.x)", "HEVC 10-bit, AVC H.264, VP9 Decode", "HBM2", "PCIe 3.0 x16", "DirectML Available • ONNX Runtime", integrated: true));
		action(P("AMD-GCN4", 4098u, "GCN 4 (Polaris)", "Polaris 1x / 2x / 30", "14nm (GlobalFoundries 14LPP)", null, 0, "AI Accelerators", 0, "Ray Accelerators", "DirectX 12 (FL 12_0)", "1.3", "4.6", "2.0", "DisplayPort 1.4 • HDMI 2.0b", "AMD UVD 6.3 / VCE 3.4", "HEVC 10-bit Decode, AVC H.264 Encode/Decode, HEVC Encode", "GDDR5", "PCIe 3.0 x16 / x8", "DirectML Available • ONNX Runtime", integrated: false));
		action(P("AMD-GCN", 4098u, "GCN 1 - 3", "Southern / Sea / Volcanic Islands", "28nm (TSMC)", null, 0, "AI Accelerators", 0, "Ray Accelerators", "DirectX 12 (FL 11_1 / 12_0)", "1.2", "4.5", "2.0", "DisplayPort 1.2 • HDMI 1.4", "AMD UVD / VCE", "AVC H.264 Encode/Decode", "GDDR5", "PCIe 3.0 x16", "DirectML (hạn chế) • ONNX Runtime", integrated: false));
		action(P("INT-XE3", 32902u, "Xe3 (Panther Lake)", "Panther Lake (GPU tile)", "3nm (TSMC N3E, GPU tile)", null, 3, "XMX Engines", 3, "RT Units", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 2.1 (UHBR20) • HDMI 2.1", "Intel Quick Sync Video (Xe Media Engine)", "Quick Sync (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9, VVC Decode)", "LPDDR5X (Shared)", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO • oneAPI / SYCL", integrated: true));
		action(P("INT-XE2HPG", 32902u, "Xe2-HPG (Battlemage)", "BMG-G21 / G31", "5nm (TSMC N5)", null, 2, "XMX Engines", 2, "RT Units", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 2.1 (UHBR13.5) • HDMI 2.1a", "Intel Quick Sync Video (Xe2 Media Engine)", "Quick Sync (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9)", "GDDR6", "PCIe 4.0 x8", "DirectML Available • ONNX Runtime • OpenVINO • oneAPI / SYCL", integrated: false));
		action(P("INT-XE2LPG", 32902u, "Xe2-LPG (Lunar Lake)", "Lunar Lake", "3nm (TSMC N3B)", null, 2, "XMX Engines", 2, "RT Units", "DirectX 12 Ultimate (FL 12_2)", "1.4", "4.6", "3.0", "DisplayPort 2.1 (UHBR20) • HDMI 2.1", "Intel Quick Sync Video (Xe2 Media Engine)", "Quick Sync (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9, VVC Decode)", "LPDDR5X (on-package, Shared)", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO • oneAPI / SYCL", integrated: true));
		action(P("INT-XEHPG", 32902u, "Xe-HPG (Alchemist)", "ACM-G10 / G11 / G12", "6nm (TSMC N6)", null, 1, "XMX Engines", 1, "RT Units", "DirectX 12 Ultimate (FL 12_2)", "1.3", "4.6", "3.0", "DisplayPort 2.0 (UHBR10) • HDMI 2.1", "Intel Quick Sync Video (Xe Media Engine)", "Quick Sync (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9)", "GDDR6", "PCIe 4.0 x16 / x8", "DirectML Available • ONNX Runtime • OpenVINO • oneAPI / SYCL", integrated: false));
		action(P("INT-XELPG", 32902u, "Xe-LPG (Meteor Lake / Arrow Lake)", "Meteor Lake / Arrow Lake (GPU tile)", "5nm (TSMC N5, GPU tile)", null, 0, "XMX Engines", 1, "RT Units", "DirectX 12 Ultimate (FL 12_2)", "1.3", "4.6", "3.0", "DisplayPort 2.1 (UHBR20) • HDMI 2.1", "Intel Quick Sync Video (Xe Media Engine)", "Quick Sync (Hỗ trợ AV1 Encode/Decode, HEVC 10-bit, AVC H.264, VP9)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO • oneAPI / SYCL", integrated: true));
		action(P("INT-XELP", 32902u, "Xe-LP (Gen12)", "Tiger / Rocket / Alder / Raptor Lake", "10nm SuperFin / Intel 7 (10nm ESF)", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.4a • HDMI 2.0b (HDMI 2.1 qua bộ chuyển LSPCON, tùy máy)", "Intel Quick Sync Video (Gen12)", "Quick Sync (Hỗ trợ AV1 Decode, HEVC 10-bit, AVC H.264, VP9)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO", integrated: true));
		action(P("INT-GEN11", 32902u, "Gen11 (Ice Lake)", "Ice Lake / Jasper Lake", "10nm", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.4 • HDMI 2.0b", "Intel Quick Sync Video (Gen11)", "Quick Sync (HEVC 10-bit, AVC H.264, VP9 10-bit Decode)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO", integrated: true));
		action(P("INT-GEN95", 32902u, "Gen9.5 (Kaby / Coffee / Comet Lake)", "Kaby / Coffee / Whiskey / Comet Lake", "14nm+ / 14nm++", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.2 • HDMI 1.4 (HDMI 2.0 qua LSPCON, tùy máy)", "Intel Quick Sync Video (Gen9.5)", "Quick Sync (HEVC 10-bit, AVC H.264, VP9 Decode)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO", integrated: true));
		action(P("INT-GEN9", 32902u, "Gen9 (Skylake)", "Skylake / Apollo Lake", "14nm", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 12_1)", "1.3", "4.6", "3.0", "DisplayPort 1.2 • HDMI 1.4", "Intel Quick Sync Video (Gen9)", "Quick Sync (HEVC 8-bit, AVC H.264, VP9 Decode một phần)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime • OpenVINO", integrated: true));
		action(P("INT-GEN8", 32902u, "Gen8 (Broadwell)", "Broadwell", "14nm", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 11_1)", "Không hỗ trợ (driver Windows)", "4.4", "2.0", "DisplayPort 1.2 • HDMI 1.4", "Intel Quick Sync Video (Gen8)", "Quick Sync (AVC H.264; HEVC Decode lai GPU)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML (hạn chế) • ONNX Runtime", integrated: true));
		action(P("INT-GEN75", 32902u, "Gen7.5 (Haswell)", "Haswell", "22nm", null, 0, "XMX Engines", 0, "RT Units", "DirectX 12 (FL 11_1)", "Không hỗ trợ (driver Windows)", "4.3", "1.2", "DisplayPort 1.2 • HDMI 1.4", "Intel Quick Sync Video (Gen7.5)", "Quick Sync (AVC H.264, MPEG-2)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML (hạn chế) • ONNX Runtime", integrated: true));
		action(P("INT-GEN7", 32902u, "Gen7 (Ivy Bridge)", "Ivy Bridge", "22nm", null, 0, "XMX Engines", 0, "RT Units", "DirectX 11 (FL 11_0)", "Không hỗ trợ (driver Windows)", "4.0", "1.2", "DisplayPort 1.2 • HDMI 1.4", "Intel Quick Sync Video (Gen7)", "Quick Sync (AVC H.264, MPEG-2)", "Shared System Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "Không hỗ trợ DirectML (cần DirectX 12) • ONNX Runtime trên CPU", integrated: true));
		action(P("QC-ADRENO", 20803u, "Adreno X1", "Snapdragon X Elite / X Plus", "4nm (TSMC N4P)", null, 0, "AI Accelerators", 0, "RT Units", "DirectX 12 (FL 12_1)", "1.3", "4.6 (qua lớp tương thích GLOn12)", "3.0", "DisplayPort 1.4a (USB4 / Type-C) • HDMI 2.1 (tùy máy)", "Qualcomm Adreno Video Processing Unit", "AV1 Decode, HEVC 10-bit, AVC H.264, VP9 (Encode AVC / HEVC)", "LPDDR5X (Shared)", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "DirectML Available • ONNX Runtime (QNN Execution Provider cho NPU Hexagon)", integrated: true));
		action(P("APPLE", 4203u, "Apple GPU (Apple Silicon)", "M-series", "5nm / 3nm (TSMC)", null, 0, "AI Accelerators", 0, "RT Units", "Không có driver DirectX gốc (Windows chạy trong máy ảo)", "Không (Metal 3 trên macOS)", "4.1 (macOS)", "1.2 (macOS, đã ngừng phát triển)", "Thunderbolt / USB4 (DisplayPort Alt Mode) • HDMI (tùy máy)", "Apple Media Engine", "HEVC, AVC H.264, ProRes (M1 Pro / Max trở lên), AV1 Decode (M3 trở lên)", "Unified Memory", "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", "Core ML / Metal Performance Shaders (macOS) - không có DirectML gốc trên Windows", integrated: true));
		action(P("GENERIC", 0u, "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", null, 0, "AI Accelerators", 0, "RT Units", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", "N/A - chưa có trong CSDL, bấm Google để tra", integrated: false));
		return d;
	}

	private static string DetectProfileKey(uint vendorId, uint deviceId, string architecture, string name, out string evidence)
	{
		string arch = (architecture ?? string.Empty).ToUpperInvariant();
		string text = NormalizeName(name);
		string text2 = KeyFromArchitecture(vendorId, arch, text);
		if (text2 != null)
		{
			evidence = "kiến trúc " + architecture;
			return text2;
		}
		uint num = vendorId;
		if (num == 0)
		{
			if (text.Contains("NVIDIA") || text.Contains("GEFORCE") || text.Contains("QUADRO"))
			{
				num = 4318u;
			}
			else if (text.Contains("RADEON") || text.Contains("AMD"))
			{
				num = 4098u;
			}
			else if (text.Contains("INTEL") || text.Contains("IRIS") || text.Contains(" ARC"))
			{
				num = 32902u;
			}
			else if (text.Contains("ADRENO") || text.Contains("SNAPDRAGON") || text.Contains("QUALCOMM"))
			{
				num = 20803u;
			}
			else if (text.Contains("APPLE"))
			{
				num = 4203u;
			}
		}
		string text3 = KeyFromName(num, text);
		if (text3 != null)
		{
			evidence = "từ khóa trong tên \"" + (name ?? string.Empty).Trim() + "\"";
			return text3;
		}
		string text4 = KeyFromDeviceId(num, deviceId);
		if (text4 != null)
		{
			evidence = string.Format(CultureInfo.InvariantCulture, "dải PCI Device ID 0x{0:X4}", deviceId);
			return text4;
		}
		evidence = "hãng " + GpuCollectorVendorName(num);
		return num switch
		{
			20803u => "QC-ADRENO", 
			4203u => "APPLE", 
			_ => "GENERIC", 
		};
	}

	private static string GpuCollectorVendorName(uint v)
	{
		switch (v)
		{
		case 4318u:
			return "NVIDIA";
		case 4098u:
		case 4130u:
			return "AMD";
		case 32902u:
			return "Intel";
		case 20803u:
			return "Qualcomm";
		case 4203u:
			return "Apple";
		default:
			return string.Format(CultureInfo.InvariantCulture, "0x{0:X4}", v);
		}
	}

	private static string KeyFromArchitecture(uint vendorId, string arch, string norm)
	{
		if (arch.Length == 0)
		{
			return null;
		}
		if (arch.Contains("BLACKWELL"))
		{
			return "NV-BW";
		}
		if (arch.Contains("ADA"))
		{
			return "NV-ADA";
		}
		if (arch.Contains("AMPERE"))
		{
			return "NV-AMP";
		}
		if (arch.Contains("TURING"))
		{
			if (!Regex.IsMatch(norm, "\\bGTX\\b|\\bMX\\s*\\d{3}\\b|\\bT\\d{3,4}\\b|QUADRO\\s+T\\d", RegexOptions.CultureInvariant) || norm.Contains("RTX"))
			{
				return "NV-TUR";
			}
			return "NV-TUR16";
		}
		if (arch.Contains("VOLTA"))
		{
			return "NV-VOLTA";
		}
		if (arch.Contains("PASCAL"))
		{
			return "NV-PAS";
		}
		if (arch.Contains("MAXWELL"))
		{
			return "NV-MAX";
		}
		if (arch.Contains("RDNA 4") || arch.Contains("RDNA4"))
		{
			return "AMD-R4";
		}
		if (arch.Contains("RDNA 3.5") || arch.Contains("RDNA3.5"))
		{
			return "AMD-R35";
		}
		if (arch.Contains("RDNA 3") || arch.Contains("RDNA3"))
		{
			return "AMD-R3";
		}
		if (arch.Contains("RDNA 2") || arch.Contains("RDNA2"))
		{
			return "AMD-R2";
		}
		if (arch.Contains("RDNA"))
		{
			return "AMD-R1";
		}
		if (arch.Contains("VEGA") || arch.Contains("GCN 5"))
		{
			return "AMD-GCN5";
		}
		if (arch.Contains("POLARIS") || arch.Contains("GCN 4"))
		{
			return "AMD-GCN4";
		}
		if (arch.Contains("GCN"))
		{
			return "AMD-GCN";
		}
		if (arch.Contains("XE3"))
		{
			return "INT-XE3";
		}
		if (arch.Contains("XE2-HPG") || arch.Contains("BATTLEMAGE"))
		{
			return "INT-XE2HPG";
		}
		if (arch.Contains("XE2"))
		{
			return "INT-XE2LPG";
		}
		if (arch.Contains("XE-HPG") || arch.Contains("ALCHEMIST"))
		{
			return "INT-XEHPG";
		}
		if (arch.Contains("XE-LPG"))
		{
			return "INT-XELPG";
		}
		if (arch.Contains("XE-LP") || arch.Contains("GEN12"))
		{
			return "INT-XELP";
		}
		if (arch.Contains("GEN11"))
		{
			return "INT-GEN11";
		}
		if (arch.Contains("GEN9.5"))
		{
			return "INT-GEN95";
		}
		if (arch.Contains("GEN9"))
		{
			return "INT-GEN9";
		}
		if (arch.Contains("GEN8"))
		{
			return "INT-GEN8";
		}
		if (arch.Contains("GEN7.5"))
		{
			return "INT-GEN75";
		}
		if (arch.Contains("GEN7"))
		{
			return "INT-GEN7";
		}
		if (arch.Contains("ADRENO"))
		{
			return "QC-ADRENO";
		}
		if (arch.Contains("APPLE"))
		{
			return "APPLE";
		}
		return null;
	}

	private static string KeyFromName(uint vendorId, string norm)
	{
		if (norm.Length == 0)
		{
			return null;
		}
		Regex[] array = null;
		string[] array2 = null;
		switch (vendorId)
		{
		case 4318u:
			array = NvNameRules;
			array2 = NvNameKeys;
			break;
		case 4098u:
		case 4130u:
			array = AmdNameRules;
			array2 = AmdNameKeys;
			break;
		case 32902u:
			array = IntelNameRules;
			array2 = IntelNameKeys;
			break;
		case 20803u:
			if (!norm.Contains("ADRENO") && !norm.Contains("SNAPDRAGON"))
			{
				return null;
			}
			return "QC-ADRENO";
		case 4203u:
			return "APPLE";
		}
		if (array == null)
		{
			return null;
		}
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].IsMatch(norm))
			{
				return array2[i];
			}
		}
		return null;
	}

	private static string KeyFromDeviceId(uint vendorId, uint id)
	{
		if (id == 0)
		{
			return null;
		}
		switch (vendorId)
		{
		case 4318u:
			if (id >= 11008 && id <= 12287)
			{
				return "NV-BW";
			}
			if (id >= 9856 && id <= 10495)
			{
				return "NV-ADA";
			}
			if (id >= 8704 && id <= 9727)
			{
				return "NV-AMP";
			}
			if ((id >= 8064 && id <= 8191) || (id >= 8576 && id <= 8703))
			{
				return "NV-TUR16";
			}
			if (id >= 7680 && id <= 8063)
			{
				return "NV-TUR";
			}
			if (id >= 7552 && id <= 7679)
			{
				return "NV-VOLTA";
			}
			if (id >= 5504 && id <= 7551)
			{
				return "NV-PAS";
			}
			if (id >= 4928 && id <= 6143)
			{
				return "NV-MAX";
			}
			return null;
		case 4098u:
		case 4130u:
			if (id >= 30032 && id <= 30207)
			{
				return "AMD-R4";
			}
			if (id == 5390 || id == 5510 || id == 6402)
			{
				return "AMD-R35";
			}
			if ((id >= 29760 && id <= 29951) || id == 29680 || id == 5567 || id == 5576 || id == 6400 || id == 6401)
			{
				return "AMD-R3";
			}
			if (id < 29600 || id > 29759)
			{
				switch (id)
				{
				case 5056u:
				case 5382u:
				case 5709u:
				case 5710u:
				case 5761u:
					break;
				case 29456u:
				case 29457u:
				case 29458u:
				case 29459u:
				case 29460u:
				case 29461u:
				case 29462u:
				case 29463u:
				case 29464u:
				case 29465u:
				case 29466u:
				case 29467u:
				case 29468u:
				case 29469u:
				case 29470u:
				case 29471u:
				case 29472u:
				case 29473u:
				case 29474u:
				case 29475u:
				case 29476u:
				case 29477u:
				case 29478u:
				case 29479u:
				case 29480u:
				case 29481u:
				case 29482u:
				case 29483u:
				case 29484u:
				case 29485u:
				case 29486u:
				case 29487u:
				case 29488u:
				case 29489u:
				case 29490u:
				case 29491u:
				case 29492u:
				case 29493u:
				case 29494u:
				case 29495u:
				case 29496u:
				case 29497u:
				case 29498u:
				case 29499u:
				case 29500u:
				case 29501u:
				case 29502u:
				case 29503u:
				case 29504u:
				case 29505u:
				case 29506u:
				case 29507u:
				case 29508u:
				case 29509u:
				case 29510u:
				case 29511u:
				case 29512u:
				case 29513u:
				case 29514u:
				case 29515u:
				case 29516u:
				case 29517u:
				case 29518u:
				case 29519u:
				case 29520u:
				case 29521u:
				case 29522u:
				case 29523u:
				case 29524u:
				case 29525u:
				case 29526u:
				case 29527u:
				case 29528u:
				case 29529u:
				case 29530u:
				case 29531u:
				case 29532u:
				case 29533u:
				case 29534u:
				case 29535u:
				case 29536u:
				case 29537u:
				case 29538u:
				case 29539u:
				case 29540u:
				case 29541u:
				case 29542u:
				case 29543u:
				case 29544u:
				case 29545u:
				case 29546u:
				case 29547u:
				case 29548u:
				case 29549u:
				case 29550u:
				case 29551u:
					return "AMD-R1";
				default:
					switch (id)
					{
					default:
						if (id < 26272 || id > 26287)
						{
							break;
						}
						goto case 5592u;
					case 5592u:
					case 5597u:
					case 5607u:
					case 5686u:
					case 5688u:
					case 5708u:
					case 26720u:
					case 26721u:
					case 26722u:
					case 26723u:
					case 26724u:
					case 26725u:
					case 26726u:
					case 26727u:
					case 26728u:
					case 26729u:
					case 26730u:
					case 26731u:
					case 26732u:
					case 26733u:
					case 26734u:
					case 26735u:
					case 26736u:
					case 26737u:
					case 26738u:
					case 26739u:
					case 26740u:
					case 26741u:
					case 26742u:
					case 26743u:
					case 26744u:
					case 26745u:
					case 26746u:
					case 26747u:
					case 26748u:
					case 26749u:
					case 26750u:
					case 26751u:
						return "AMD-GCN5";
					}
					if ((id < 26560 || id > 26623) && (id < 27008 || id > 27039))
					{
						switch (id)
						{
						case 26956u:
						case 26957u:
						case 26958u:
						case 26959u:
						case 28639u:
							break;
						default:
							if ((id >= 26112 && id <= 26559) || (id >= 26624 && id <= 26943) || (id >= 4864 && id <= 4895) || (id >= 38960 && id <= 39151))
							{
								return "AMD-GCN";
							}
							return null;
						}
					}
					return "AMD-GCN4";
				}
			}
			return "AMD-R2";
		case 32902u:
			if (id >= 45184 && id <= 45199)
			{
				return "INT-XE3";
			}
			if (id >= 57856 && id <= 58111)
			{
				return "INT-XE2HPG";
			}
			if (id == 25760 || id == 25632)
			{
				return "INT-XE2LPG";
			}
			if ((id >= 22160 && id <= 22271) || (id >= 20352 && id <= 20367))
			{
				return "INT-XEHPG";
			}
			if (id >= 32064 && id <= 32255)
			{
				return "INT-XELPG";
			}
			if ((id >= 17920 && id <= 18175) || (id >= 42752 && id <= 43007) || (id >= 39488 && id <= 39679) || (id >= 19584 && id <= 19711) || (id >= 18688 && id <= 18703))
			{
				return "INT-XELP";
			}
			if ((id >= 35408 && id <= 35423) || (id >= 20048 && id <= 20095) || (id >= 17744 && id <= 17791))
			{
				return "INT-GEN11";
			}
			if ((id >= 16016 && id <= 16047) || (id >= 39680 && id <= 39935) || (id >= 22784 && id <= 22847) || (id >= 34752 && id <= 34767) || (id >= 12672 && id <= 12687))
			{
				return "INT-GEN95";
			}
			if ((id >= 6400 && id <= 6463) || (id >= 23168 && id <= 23183))
			{
				return "INT-GEN9";
			}
			if (id >= 5632 && id <= 5695)
			{
				return "INT-GEN8";
			}
			if ((id >= 1024 && id <= 1279) || (id >= 2560 && id <= 2815) || (id >= 3072 && id <= 3583))
			{
				return "INT-GEN75";
			}
			if (id >= 336 && id <= 367)
			{
				return "INT-GEN7";
			}
			return null;
		case 20803u:
			return "QC-ADRENO";
		case 4203u:
			return "APPLE";
		default:
			return null;
		}
	}

	public static GpuArchProfile ProfileFor(uint vendorId, uint deviceId, string architecture, string name)
	{
		string key = DetectProfileKey(vendorId, deviceId, architecture, name, out var _);
		if (!Profiles.TryGetValue(key, out var value))
		{
			return Profiles["GENERIC"];
		}
		return value;
	}

	private static GpuSpecRecord InferReference(uint vendorId, uint deviceId, string name)
	{
		string input = NormalizeName(name);
		string text = (string.IsNullOrWhiteSpace(name) ? PciIdsDb.DeviceName(vendorId, deviceId) : null);
		string commercialName;
		if (string.IsNullOrWhiteSpace(name))
		{
			commercialName = ((text != null) ? (text + " (theo pci.ids)") : (GpuCollectorVendorName(vendorId) + " GPU [DEV_" + deviceId.ToString("X4", CultureInfo.InvariantCulture) + "]"));
		}
		else
		{
			commercialName = name.Trim();
		}
		string notes = "[N/A - Chưa có trong CSDL] GPU này chưa có trong CSDL thông số (khớp PCI Device ID hoặc tên mẫu): kiến trúc, tiến trình, số nhân / TMU / ROP / xung / bus để N/A - KHÔNG suy đoán theo dải Device ID hay từ khóa tên. Bấm nút Google để tra thông số chính hãng.";
		return new GpuSpecRecord
		{
			CommercialName = commercialName,
			IsLaptop = LaptopRegex.IsMatch(input),
			IsWorkstation = WorkstationRegex.IsMatch(input),
			IsApproximate = true,
			CountsKnown = false,
			MatchTier = 3,
			Origin = "not-in-database",
			Notes = notes
		};
	}

	private static string FindKnown(KnownText[] table, string norm)
	{
		foreach (KnownText knownText in table)
		{
			if (knownText.Pattern.IsMatch(norm))
			{
				return knownText.Text;
			}
		}
		return null;
	}

	private static int? GenOf(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		Match match = GenNumberRegex.Match(text);
		if (!match.Success || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	public static GpuPillarInfo DescribePillars(GpuInfo g, GpuSpecRecord rec)
	{
		GpuPillarInfo gpuPillarInfo = new GpuPillarInfo();
		if (g == null)
		{
			return gpuPillarInfo;
		}
		string text = g.Name ?? string.Empty;
		string text2 = NormalizeName(text);
		bool flag = (rec != null && rec.MatchTier < 3) || (g.ArchitectureSource == DataSource.DriverReport && !string.IsNullOrWhiteSpace(g.Architecture));
		string text3 = (flag ? DetectProfileKey(g.VendorId, g.DeviceId, g.Architecture, text, out var _) : "GENERIC");
		if (!Profiles.TryGetValue(text3, out var value))
		{
			value = Profiles["GENERIC"];
		}
		gpuPillarInfo.ProfileKey = text3;
		bool isDedicatedGpu = g.IsDedicatedGpu;
		bool flag2 = (rec != null && rec.IsLaptop) || LaptopRegex.IsMatch(text2);
		bool flag3 = (gpuPillarInfo.IsWorkstation = (rec != null && rec.IsWorkstation) || WorkstationRegex.IsMatch(text2));
		ref string chipDie = ref gpuPillarInfo.ChipDie;
		string text4;
		if (string.IsNullOrWhiteSpace(g.Codename))
		{
			text4 = ((rec != null && !string.IsNullOrWhiteSpace(rec.Codename)) ? rec.Codename : value.Die);
		}
		else
		{
			text4 = g.Codename.Trim();
		}
		chipDie = text4;
		ref string processText = ref gpuPillarInfo.ProcessText;
		string text5;
		if (rec != null && !string.IsNullOrWhiteSpace(rec.ProcessNm))
		{
			text5 = rec.ProcessNm;
		}
		else
		{
			text5 = (g.ProcessNm.HasValue ? (g.ProcessNm.Value.ToString(CultureInfo.InvariantCulture) + "nm") : value.Process);
		}
		processText = text5;
		if (g.VendorId == 4318)
		{
			ref string computeCapability = ref gpuPillarInfo.ComputeCapability;
			string text6;
			if (string.IsNullOrWhiteSpace(g.CudaComputeCapability))
			{
				text6 = ((rec != null && !string.IsNullOrWhiteSpace(rec.CudaComputeCapability)) ? rec.CudaComputeCapability : (value.ComputeCapability ?? string.Empty));
			}
			else
			{
				text6 = g.CudaComputeCapability;
			}
			computeCapability = text6;
		}
		int? tensorGen = g.TensorCoreGen ?? GenOf(rec?.TensorCoreGen);
		if (!tensorGen.HasValue && value.TensorGen > 0 && (!g.TensorCoresCount.HasValue || g.TensorCoresCount.Value > 0 || (rec != null && !rec.CountsKnown)))
		{
			tensorGen = value.TensorGen;
		}
		gpuPillarInfo.TensorGen = tensorGen;
		int? rtGen = GenOf(rec?.RtCoreGen);
		if (!rtGen.HasValue && value.RtGen > 0 && (!g.RayTracingCoresCount.HasValue || g.RayTracingCoresCount.Value > 0 || (rec != null && !rec.CountsKnown)))
		{
			rtGen = value.RtGen;
		}
		gpuPillarInfo.RtGen = rtGen;
		gpuPillarInfo.ShaderUnitLabel = ((rec != null && !string.IsNullOrWhiteSpace(rec.ShaderUnitLabel)) ? rec.ShaderUnitLabel : string.Empty);
		bool? flag4 = rec?.EccSupported;
		string text7 = g.MemoryType ?? string.Empty;
		if (!flag4.HasValue && text7.IndexOf("ECC", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			flag4 = true;
		}
		if (!flag4.HasValue & isDedicatedGpu)
		{
			gpuPillarInfo.EccText = "N/A - chưa có trong CSDL, bấm Google để tra";
		}
		else if (flag4.HasValue && flag4.Value)
		{
			gpuPillarInfo.EccText = "Hỗ trợ bộ nhớ sửa lỗi ECC (Tăng độ ổn định render/tính toán)";
		}
		else if (!isDedicatedGpu)
		{
			gpuPillarInfo.EccText = "Non-ECC (đồ họa tích hợp dùng chung RAM hệ thống - chỉ có ECC nếu RAM & bo mạch hỗ trợ)";
		}
		else if (flag3 & flag2)
		{
			gpuPillarInfo.EccText = "Non-ECC (bản Laptop Workstation không bật ECC cho VRAM)";
		}
		else
		{
			gpuPillarInfo.EccText = "Non-ECC";
		}
		string text8 = rec?.TgpRange;
		if (string.IsNullOrEmpty(text8))
		{
			text8 = FindKnown(KnownTgp, text2);
		}
		if (string.IsNullOrEmpty(text8))
		{
			double? num = ((rec != null && rec.TdpWatts.HasValue) ? rec.TdpWatts : g.TdpWatts);
			if (isDedicatedGpu)
			{
				if (!num.HasValue || !(num.Value > 0.0))
				{
					text8 = (flag2 ? "Theo thiết kế máy (xem giới hạn công suất đang áp dụng)" : "Theo nhà sản xuất card");
				}
				else
				{
					text8 = (flag2 ? ("Tối đa ~" + num.Value.ToString("0", CultureInfo.InvariantCulture) + "W (Dynamic Boost tùy thiết kế máy)") : ("TBP " + num.Value.ToString("0", CultureInfo.InvariantCulture) + "W (card để bàn)"));
				}
			}
			else
			{
				text8 = "Không có TGP riêng - dùng chung giới hạn công suất của CPU / SoC";
			}
		}
		gpuPillarInfo.TgpText = text8;
		gpuPillarInfo.PcieText = PcieFor(g, rec, value, text2, isDedicatedGpu, flag2);
		string text9 = rec?.AiTopsText;
		if (string.IsNullOrEmpty(text9))
		{
			text9 = FindKnown(KnownAiTops, text2);
		}
		if (string.IsNullOrEmpty(text9))
		{
			int num2 = (g.TensorCoresCount.HasValue ? g.TensorCoresCount.Value : 0);
			if (num2 > 0)
			{
				text9 = num2.ToString("N0", CultureInfo.InvariantCulture) + " " + value.TensorLabel + (tensorGen.HasValue ? (" (Gen " + tensorGen.Value.ToString(CultureInfo.InvariantCulture) + ")") : string.Empty) + " - hãng chưa công bố TOPS cho SKU này (không tự tính / ước lượng)";
			}
			else if (flag)
			{
				text9 = ((value.TensorGen <= 0) ? "Không có nhân AI chuyên dụng - suy luận AI chạy trên nhân đổ bóng qua DirectML" : ("Có " + value.TensorLabel + " (Gen " + value.TensorGen.ToString(CultureInfo.InvariantCulture) + ") - hãng chưa công bố TOPS cho SKU này"));
			}
			else
			{
				text9 = "N/A - chưa có trong CSDL, bấm Google để tra";
			}
		}
		gpuPillarInfo.AiTopsText = text9;
		string engine = "N/A - chưa có trong CSDL, bấm Google để tra";
		string codecs = "N/A - chưa có trong CSDL, bấm Google để tra";
		if (flag)
		{
			DescribeMedia(g.VendorId, g.DeviceId, g.Architecture, text, out engine, out codecs);
		}
		gpuPillarInfo.VideoEngine = engine;
		gpuPillarInfo.Codecs = codecs;
		string text10 = rec?.DisplayOutputs;
		if (string.IsNullOrEmpty(text10))
		{
			text10 = value.Display;
			if (flag)
			{
				if (flag2 & isDedicatedGpu)
				{
					text10 += " (cổng thực tế do hãng laptop đi dây - thường qua iGPU / MUX)";
				}
				else if (flag2 || !isDedicatedGpu)
				{
					text10 += " (cổng thực tế tùy thiết kế máy)";
				}
			}
		}
		gpuPillarInfo.Display = text10;
		gpuPillarInfo.DirectX = value.DirectX;
		gpuPillarInfo.Vulkan = value.Vulkan;
		gpuPillarInfo.OpenGl = value.OpenGl;
		gpuPillarInfo.OpenCl = value.OpenCl;
		gpuPillarInfo.AiFrameworks = value.AiFrameworks;
		if (g.VendorId == 4318 && g.TensorCoresCount.HasValue && g.TensorCoresCount.Value > 0 && !value.AiFrameworks.Contains("TensorRT"))
		{
			gpuPillarInfo.AiFrameworks = "DirectML Available • ONNX Runtime • CUDA / TensorRT Compatible";
		}
		if (flag3)
		{
			string text11;
			switch (g.VendorId)
			{
			case 4318u:
				text11 = " (driver NVIDIA RTX Enterprise / Quadro)";
				break;
			case 4098u:
			case 4130u:
				text11 = " (driver AMD Radeon PRO)";
				break;
			case 32902u:
				text11 = " (driver Intel Arc Pro)";
				break;
			default:
				text11 = string.Empty;
				break;
			}
			gpuPillarInfo.IsvText = "Đạt chuẩn tối ưu ISV cho AutoCAD, SolidWorks, Maya, Blender, Adobe Premiere" + text11;
		}
		else if (!isDedicatedGpu)
		{
			gpuPillarInfo.IsvText = "Không áp dụng (đồ họa tích hợp - không thuộc chương trình chứng nhận ISV)";
		}
		else
		{
			gpuPillarInfo.IsvText = "Không thuộc dòng Workstation - driver Game Ready / Studio / Adrenalin vẫn chạy tốt phần mềm đồ họa nhưng không có chứng nhận ISV";
		}
		return gpuPillarInfo;
	}

	private static string PcieFor(GpuInfo g, GpuSpecRecord rec, GpuArchProfile p, string norm, bool dedicated, bool laptop)
	{
		if (rec != null && !string.IsNullOrEmpty(rec.PcieInterface))
		{
			return rec.PcieInterface;
		}
		if (!dedicated)
		{
			return "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)";
		}
		string text = ((g.Codename ?? string.Empty) + " " + ((rec != null) ? rec.Codename : string.Empty)).ToUpperInvariant();
		string text2 = (laptop ? " (Laptop: tùy thiết kế máy)" : string.Empty);
		if (Regex.IsMatch(norm, "\\bMX\\s*[45]\\d0\\b", RegexOptions.CultureInvariant))
		{
			return "PCIe 4.0 x4";
		}
		if (Regex.IsMatch(norm, "\\bMX\\s*[123]\\d0\\b", RegexOptions.CultureInvariant))
		{
			return "PCIe 3.0 x4";
		}
		if (text.Contains("GB202") || text.Contains("GB203") || text.Contains("GB205"))
		{
			return "PCIe 5.0 x16" + text2;
		}
		if (text.Contains("GB206") || text.Contains("GB207"))
		{
			return "PCIe 5.0 x8" + text2;
		}
		if (text.Contains("AD106") || text.Contains("AD107"))
		{
			return "PCIe 4.0 x8" + text2;
		}
		if (text.Contains("AD10"))
		{
			return "PCIe 4.0 x16" + text2;
		}
		if (text.Contains("GA107"))
		{
			if (!laptop)
			{
				return "PCIe 4.0 x8";
			}
			return "PCIe 4.0 x16 / x8 (tùy thiết kế máy)";
		}
		if (text.Contains("GA10"))
		{
			return "PCIe 4.0 x16" + text2;
		}
		if (text.Contains("TU1"))
		{
			return "PCIe 3.0 x16" + text2;
		}
		if (text.Contains("GP108"))
		{
			return "PCIe 3.0 x4";
		}
		if (text.Contains("GP10"))
		{
			return "PCIe 3.0 x16" + text2;
		}
		if (text.Contains("NAVI 4"))
		{
			return "PCIe 5.0 x16" + text2;
		}
		if (text.Contains("NAVI 24"))
		{
			return "PCIe 4.0 x4" + text2;
		}
		if (text.Contains("NAVI 23") || text.Contains("NAVI 33") || text.Contains("NAVI 14"))
		{
			return "PCIe 4.0 x8" + text2;
		}
		if (text.Contains("NAVI"))
		{
			return "PCIe 4.0 x16" + text2;
		}
		if (text.Contains("POLARIS 11") || text.Contains("POLARIS 12") || text.Contains("POLARIS 21"))
		{
			return "PCIe 3.0 x8" + text2;
		}
		if (text.Contains("POLARIS"))
		{
			return "PCIe 3.0 x16" + text2;
		}
		if (text.Contains("ACM-G10"))
		{
			return "PCIe 4.0 x16" + text2;
		}
		if (text.Contains("ACM-G11") || text.Contains("ACM-G12") || text.Contains("BMG"))
		{
			return "PCIe 4.0 x8" + text2;
		}
		if (!string.IsNullOrEmpty(p.DgpuPcie) && !string.Equals(p.DgpuPcie, "SoC Bus nội bộ (Ring Bus / Infinity Fabric - không qua khe PCIe)", StringComparison.Ordinal))
		{
			return p.DgpuPcie + text2;
		}
		return "N/A - chưa có trong CSDL, bấm Google để tra";
	}

	public static void DescribeMedia(uint vendorId, uint deviceId, string architecture, string name, out string engine, out string codecs)
	{
		GpuArchProfile gpuArchProfile = ProfileFor(vendorId, deviceId, architecture, name);
		string text = NormalizeName(name);
		engine = gpuArchProfile.VideoEngine;
		codecs = gpuArchProfile.Codecs;
		if (vendorId == 4318 && Regex.IsMatch(text, "\\bMX\\s*\\d{3}\\b", RegexOptions.CultureInvariant))
		{
			engine = "NVIDIA NVDEC (dòng MX không có NVENC)";
			codecs = "Chỉ giải mã phần cứng NVDEC (HEVC 10-bit, AVC H.264, VP9) - dòng MX không có bộ mã hóa NVENC";
		}
		else if (vendorId == 4318 && Regex.IsMatch(text, "\\bGTX\\s*1650\\b(?!\\s*SUPER)|\\bGTX\\s*1630\\b|\\bT(?:400|500|550|600|1000|1200|2000)\\b", RegexOptions.CultureInvariant) && !text.Contains("1650 TI"))
		{
			engine = "NVIDIA NVENC thế hệ 6 (Volta) / NVDEC thế hệ 4";
			codecs = "NVENC (HEVC, AVC H.264) • NVDEC (HEVC 10-bit, VP9)";
		}
		else if ((vendorId == 4098 || vendorId == 4130) && Regex.IsMatch(text, "\\bRX\\s*6[45]00\\b|\\bRX\\s*6500M\\b|\\bW6[34]00\\b", RegexOptions.CultureInvariant))
		{
			engine = "AMD Video Core Next (VCN 3.0, Navi 24 - chỉ giải mã)";
			codecs = "Chỉ giải mã H.264 / HEVC / VP9 - Navi 24 không có bộ mã hóa video phần cứng, không giải mã AV1";
		}
	}
}
