using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class HelpCatalog
{
	private sealed class Rule
	{
		public string Page;

		public Regex Rx;

		public string Key;
	}

	public const string SrcAuto = "";

	public const string SrcLive = "LIVE";

	public const string SrcOs = "OS";

	public const string SrcRef = "REF";

	public const string SrcCalc = "CALC";

	public const string SrcEst = "EST";

	public const string SrcSoc = "SOC";

	private static readonly CultureInfo Inv;

	private static readonly Dictionary<string, Bi> UiText;

	private static readonly Dictionary<string, HelpEntry> _entries;

	private static readonly List<string> _dups;

	private static readonly Dictionary<string, string[]> _gpuText;

	private static readonly Bi CpuSrc;

	private static readonly List<Rule> _rules;

	private static readonly ConcurrentDictionary<string, string> _keyCache;

	public static readonly HashSet<string> GpuDashboardDotKeys;

	private const string ToolsSrcVi = "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.";

	private const string ToolsSrcEn = "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.";

	public static IEnumerable<KeyValuePair<string, Bi>> UiEntries => UiText;

	public static IReadOnlyCollection<HelpEntry> Entries => _entries.Values;

	public static IReadOnlyList<string> DuplicateKeys => _dups;

	public static IReadOnlyDictionary<string, string[]> GpuTexts => _gpuText;

	public static IEnumerable<(string Page, string Pattern, string Key)> Rules
	{
		get
		{
			foreach (Rule rule in _rules)
			{
				yield return (Page: rule.Page, Pattern: rule.Rx.ToString(), Key: rule.Key);
			}
		}
	}

	private static Bi B(string vi, string en)
	{
		return new Bi(vi, en);
	}

	public static string Ui(string id, bool en)
	{
		if (!UiText.TryGetValue(id ?? "", out var value))
		{
			return "";
		}
		return value.Get(en);
	}

	public static string LevelText(HelpLevel l, bool en)
	{
		return l switch
		{
			HelpLevel.Bad => Ui("lv.bad", en), 
			HelpLevel.Warn => Ui("lv.warn", en), 
			HelpLevel.Ok => Ui("lv.ok", en), 
			_ => "", 
		};
	}

	static HelpCatalog()
	{
		Inv = CultureInfo.InvariantCulture;
		UiText = new Dictionary<string, Bi>(StringComparer.Ordinal)
		{
			["tier1"] = B("Ý NGHĨA KỸ THUẬT & TÁC DỤNG THỰC TẾ", "TECHNICAL MEANING & REAL-WORLD ROLE"),
			["tier2"] = B("GIẢI THÍCH DỄ HIỂU (VÍ VON ĐỜI THƯỜNG)", "PLAIN-LANGUAGE EXPLANATION (EVERYDAY ANALOGY)"),
			["source"] = B("MINH BẠCH NGUỒN GỐC", "DATA PROVENANCE"),
			["value"] = B("CON SỐ TRÊN MÁY NÀY", "THE NUMBER ON THIS PC"),
			["meaning"] = B("CON SỐ NÀY NGHĨA LÀ", "WHAT THIS NUMBER MEANS"),
			["guess"] = B("SỐ LIỆU PHỎNG ĐOÁN / ƯỚC LƯỢNG", "ESTIMATED / APPROXIMATE VALUE"),
			["lv.ok"] = B("Bình thường", "Normal"),
			["lv.warn"] = B("Cần lưu ý", "Worth noting"),
			["lv.bad"] = B("Nên kiểm tra", "Should be checked"),
			["dot.tip"] = B("Bấm để xem giải thích", "Click for explanation"),
			["lookup"] = B("Tra cứu trực tuyến để đối chiếu thông số chuẩn", "Look up the official specs online"),
			["tag.guess"] = B("PHỎNG ĐOÁN / ƯỚC CHỪNG", "ESTIMATE / APPROXIMATE"),
			["tag.guess.tip"] = B("Số liệu do AI/dữ liệu web ƯỚC TÍNH, chưa xác thực từ cảm biến phần cứng — CÓ THỂ KHÔNG CHÍNH XÁC, nên đối chiếu thêm (tra cứu trực tuyến) để chắc chắn.", "Estimated by AI/web data, not verified by hardware sensors — MAY BE INACCURATE, please cross-check (look it up online) to be sure."),
			["tag.hw"] = B("ĐO TRÊN MÁY NÀY", "MEASURED ON THIS PC"),
			["tag.hw.tip"] = B("Số đọc thẳng từ linh kiện trong máy này - đúng với máy đang kiểm tra.", "Read straight from the parts inside this PC - true for the PC being checked."),
			["tag.db"] = B("THÔNG SỐ HÃNG", "MAKER SPEC"),
			["tag.db.tip"] = B("Thông số hãng sản xuất công bố cho đúng mẫu linh kiện này (tra theo mã máy đọc được). Đúng với mẫu này, nhưng không phải số đo của riêng máy.", "The maker's published spec for this exact part model (looked up by the part ID read from the PC). Right for the model, but not measured on this PC.")
		};
		_entries = new Dictionary<string, HelpEntry>(StringComparer.Ordinal);
		_dups = new List<string>();
		_gpuText = new Dictionary<string, string[]>(StringComparer.Ordinal);
		CpuSrc = B("Theo từng dòng: Windows (WMI Win32_Processor), đọc trực tiếp từ CPU (CPUID / MSR) hoặc CSDL thông số hãng (Intel ARK / AMD).", "Per row: Windows (WMI Win32_Processor), read directly from the CPU (CPUID / MSR) or the maker's spec database (Intel ARK / AMD).");
		_rules = BuildRules();
		_keyCache = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
		GpuDashboardDotKeys = new HashSet<string>(StringComparer.Ordinal) { "vramcap", "tgp", "clocks", "arch", "memtype" };
		BuildEntries();
		foreach (KeyValuePair<string, string[]> item in BuildGpuTextList())
		{
			if (_gpuText.ContainsKey(item.Key))
			{
				_dups.Add("gputext:" + item.Key);
			}
			_gpuText[item.Key] = item.Value;
		}
	}

	private static void Add(HelpEntry e)
	{
		if (_entries.ContainsKey(e.Key))
		{
			_dups.Add(e.Key);
		}
		_entries[e.Key] = e;
	}

	public static HelpEntry Get(string key)
	{
		if (key == null || !_entries.TryGetValue(key, out var value))
		{
			return null;
		}
		return value;
	}

	public static string GpuText(string key, bool en)
	{
		if (key == null || !_gpuText.TryGetValue(key, out var value))
		{
			return "";
		}
		if (!en)
		{
			return value[0];
		}
		return value[1];
	}

	public static HelpVerdict Judge(string key, string value)
	{
		return Judge(key, value, null);
	}

	public static HelpVerdict Judge(string key, string value, string field)
	{
		HelpEntry helpEntry = Get(key);
		if (helpEntry == null || string.IsNullOrWhiteSpace(value))
		{
			return null;
		}
		try
		{
			if (helpEntry.Strength != null)
			{
				return helpEntry.Strength(field ?? "", value);
			}
			return helpEntry.Judge?.Invoke(value);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string Icon(string k)
	{
		return IconOf(k);
	}

	private static string IconOf(string k)
	{
		k = (k ?? "").ToLowerInvariant();
		if (k.Contains("temp") || k.Contains("tjmax"))
		{
			return "\ud83c\udf21";
		}
		if (k.Contains("bat") || k.Contains("wear") || k.Contains("cycle") || k.Contains("cap") || k.Contains("eta"))
		{
			return "\ud83d\udd0b";
		}
		if (k.Contains("clock") || k.Contains("bus") || k.Contains("refresh"))
		{
			return "⏱";
		}
		if (k.Contains("power") || k.Contains("adapter"))
		{
			return "⚡";
		}
		if (k.Contains("cores") || k.Contains("cache") || k.Contains("isa") || k.Contains("socket") || k.Contains("process"))
		{
			return "⚙";
		}
		if (k.Contains("name") || k.Contains("cpuid"))
		{
			return "\ud83d\udcbb";
		}
		return "\ud83d\udd39";
	}

	private static void BuildEntries()
	{
		Add(new HelpEntry("cpu.name", Icon("name"), B("Tên CPU & Kiến trúc", "CPU name & Architecture"), "CPU · Architecture", B("Bộ vi xử lý trung tâm (Central Processing Unit) điều khiển, phân luồng và thực thi tập lệnh logic cho toàn bộ hệ điều hành và phần mềm. Kiến trúc vi mô (microarchitecture, ví dụ Raptor Lake) quyết định chỉ số hiệu năng trên mỗi xung nhịp (IPC - Instructions Per Cycle).", "The Central Processing Unit controls, schedules and executes the logic instruction set for the whole operating system and all software. The microarchitecture (for example Raptor Lake) sets the performance per clock (IPC - Instructions Per Cycle)."), B("CPU chính là \"bộ não\" tổng chỉ huy của cả chiếc máy tính. Mọi thao tác click chuột, mở file, gõ phím đều do CPU tính toán và ra lệnh.", "The CPU is the \"brain\" that commands the whole computer. Every mouse click, file you open and key you press is calculated and ordered by the CPU."), "", CpuSrc));
		Add(new HelpEntry("cpu.cores", Icon("cores"), B("Số nhân & Số luồng", "Cores & Threads"), "Cores · Threads · P/E-core", B("Số lượng nhân vật lý (Cores) và đơn vị luồng logic xử lý song song (Threads). Trên các chip kiến trúc lai (Hybrid), nhân hiệu năng cao (P-core) xử lý tác vụ đơn nhân nặng, nhân tiết kiệm điện (E-core) xử lý tác vụ nền đa nhiệm. Siêu phân luồng (HT / SMT) cho mỗi nhân chạy 2 luồng.", "The number of physical cores (Cores) and logical parallel execution units (Threads). On hybrid chips, performance cores (P-core) handle heavy single-thread work while efficiency cores (E-core) handle background multitasking. Hyper-Threading / SMT lets each core run 2 threads."), B("Số nhân như số \"đầu người\" làm việc, số luồng như số \"cánh tay\". Càng nhiều nhân nhiều luồng thì máy càng mở được nhiều ứng dụng cùng lúc mà không bị treo giật.", "Cores are like the number of \"people\" working, threads like the number of \"arms\". The more cores and threads, the more apps the PC can open at once without freezing."), "", CpuSrc));
		Add(new HelpEntry("cpu.clock", Icon("clock"), B("Xung nhịp Base Clock & Max Turbo Boost", "Base Clock & Max Turbo Boost"), "GHz · Base · Turbo", B("Tốc độ chu kỳ xung nhịp thực thi lệnh của các bóng bán dẫn. Xung nhịp đơn nhân Turbo cao quyết định độ phản hồi tức thì của ứng dụng và tốc độ khung hình trong game. Xung Turbo chỉ đạt được trong thời gian ngắn, tùy giới hạn công suất và nhiệt độ của laptop.", "The cycle rate at which the transistors execute instructions. A high single-core Turbo clock decides the instant responsiveness of apps and the frame rate in games. Turbo is only sustained briefly, depending on the laptop's power and thermal limits."), B("Tốc độ chạy của từng người trong bộ não. Khi nghỉ ngơi chạy bước chậm để tiết kiệm điện, khi cần giải quyết việc khẩn cấp sẽ bứt tốc tối đa.", "How fast each person in the brain runs. At rest they walk slowly to save power; when something urgent comes up they sprint at full speed."), "", CpuSrc));
		Add(new HelpEntry("cpu.cache", Icon("cache"), B("Bộ nhớ đệm Cache L1 / L2 / L3", "Cache memory L1 / L2 / L3"), "Cache · SRAM · L1/L2/L3", B("Bộ nhớ tĩnh (SRAM) tốc độ siêu cao được tích hợp trực tiếp ngay trên đế silicon CPU với băng thông hàng terabyte/giây, lưu trữ các lệnh và dữ liệu lặp lại để hạn chế việc CPU phải đợi dữ liệu nạp từ thanh RAM ngoài. L1 nhỏ nhất và nhanh nhất (riêng từng nhân), L3 lớn nhất và dùng chung.", "Ultra-fast static memory (SRAM) built directly on the CPU silicon die with terabyte-per-second bandwidth, storing repeated instructions and data so the CPU does not wait for data from the external RAM. L1 is the smallest and fastest (per core); L3 is the largest and shared."), B("Như chiếc \"túi áo\" của người làm việc. Đồ hay dùng nhét ngay vào túi áo lấy ra dùng liền, không cần phải chạy lại kệ tủ (RAM) để lục tìm.", "Like the worker's \"shirt pocket\". Things used often go straight in the pocket and come out instantly, with no need to run back to the cupboard (RAM) to search."), "", CpuSrc));
		Add(new HelpEntry("cpu.power", Icon("power"), B("Mức điện tiêu thụ (TDP / Base & Turbo Power)", "Power draw (TDP / Base & Turbo Power)"), "TDP · PL1 · PL2", B("Lượng điện chip được phép tiêu thụ (W) và lượng nhiệt tương ứng phải tản ra. Hãng laptop đặt mức này trong BIOS / firmware.", "The power the chip is allowed to draw (W) and the matching heat that must be removed. The laptop maker sets it in BIOS / firmware."), B("Lượng \"xăng\" CPU được phép đốt mỗi giây.", "How much \"fuel\" the CPU may burn per second."), "", CpuSrc));
		Add(new HelpEntry("cpu.process", Icon("process"), B("Tiến trình sản xuất (Lithography)", "Manufacturing process (Lithography)"), "Lithography · nm", B("Kích thước vật lý của các cổng bán dẫn (Transistor) khắc trên đế silicon. Tiến trình nm càng nhỏ cho phép nhồi nhét nhiều bóng bán dẫn hơn, giảm tiêu hao rò rỉ điện năng và tăng hiệu suất năng lượng.", "The physical size of the transistor gates etched on the silicon die. A smaller nm process packs in more transistors, reduces leakage power and raises energy efficiency."), B("Độ tinh xảo khi đúc chip. Kỹ thuật khắc càng nhỏ thì chip càng mát, ăn ít điện và nhét được nhiều linh kiện thông minh hơn.", "How finely the chip is cast. The smaller the engraving, the cooler the chip, the less power it eats and the more smart parts it can hold."), "", CpuSrc));
		Add(new HelpEntry("cpu.isa", Icon("isa"), B("Tập lệnh mở rộng (x86-64, AVX2, VT-x / AMD-V)", "Extended instructions (x86-64, AVX2, VT-x / AMD-V)"), "ISA · SIMD · Virtualization", B("Tập hợp các chỉ dẫn phần cứng bổ sung (SIMD) cho phép CPU tính toán đồng thời nhiều phép toán số học ma trận, tăng tốc mã hóa bảo mật và hỗ trợ phân chia tài nguyên chạy máy ảo (Hypervisor). SLAT (EPT / NPT) giúp máy ảo ánh xạ bộ nhớ nhanh hơn.", "A set of additional hardware instructions (SIMD) that let the CPU run many matrix arithmetic operations at once, speed up security encryption and support resource partitioning for virtual machines (Hypervisor). SLAT (EPT / NPT) makes memory mapping in virtual machines faster."), B("Các \"ngón nghề đặc biệt\" của bộ não, giúp máy tính xem phim nét, nén file nhanh và cài đặt được các máy ảo giả lập Android/Linux mượt mà.", "The brain's \"special tricks\" that help the PC play sharp movies, compress files fast and run Android/Linux virtual machines smoothly."), "", CpuSrc));
		Add(new HelpEntry("cpu.tjmax", Icon("tjmax"), B("Nhiệt độ tối đa (TjMax)", "Maximum temperature (TjMax)"), "TjMax · °C", B("Junction Temperature Max: ngưỡng nhiệt tối đa trên die mà CPU cho phép. Khi chạm ngưỡng này, CPU tự giảm xung và điện áp (thermal throttling) để bảo vệ chip, khiến hiệu năng sụt.", "Junction Temperature Max: the highest die temperature the CPU allows. On reaching it the CPU lowers its clock and voltage (thermal throttling) to protect the chip, which cuts performance."), B("Mức \"sốt\" cao nhất mà bộ não chịu được. Gần tới mức này thì chip tự chạy chậm lại cho đỡ nóng.", "The highest \"fever\" the brain can take. Near this level the chip slows itself down to cool off."), "", CpuSrc));
		Add(new HelpEntry("cpu.security", Icon("security"), B("DEP / NX - Chống chạy mã trong vùng dữ liệu", "DEP / NX - No code in data areas"), "DEP · NX", B("Data Execution Prevention / No-eXecute: bit phần cứng đánh dấu vùng nhớ chỉ chứa dữ liệu, CPU từ chối thực thi lệnh trong đó. Chặn nhiều kiểu tấn công tràn bộ đệm.", "Data Execution Prevention / No-eXecute: a hardware bit marking memory that only holds data, where the CPU refuses to execute instructions. It blocks many buffer-overflow attacks."), B("Như \"khóa cửa\" ngăn mã độc giấu trong vùng chứa dữ liệu rồi tự chạy.", "Like a \"door lock\" that stops malware hidden in data areas from running by itself."), "", CpuSrc));
		Add(new HelpEntry("cpu.socket", Icon("socket"), B("Socket (đế cắm CPU)", "Socket (CPU mount)"), "Socket · BGA · LGA", B("Kiểu đóng gói / đế cắm vật lý của CPU trên bo mạch. Laptop thường dùng BGA hàn chết lên main (không nâng cấp được); PC để bàn dùng LGA / PGA có thể thay CPU.", "The physical package / mount of the CPU on the board. Laptops usually use BGA soldered to the mainboard (not upgradable); desktops use LGA / PGA where the CPU can be swapped."), B("Là \"ổ cắm\" để gắn bộ não vào bo mạch. Laptop thường hàn chết nên không thay CPU được.", "The \"socket\" that holds the brain on the board. Laptops are usually soldered, so the CPU cannot be replaced."), "", CpuSrc));
		Add(new HelpEntry("cpu.cpuid", Icon("cpuid"), B("Mã nhận diện CPUID (Family / Model / Stepping)", "CPUID identity (Family / Model / Stepping)"), "CPUID · Family · Model", B("Thanh ghi định danh do chính CPU báo qua lệnh CPUID. Family / Model / Stepping xác định dòng chip, đời chip và bản sửa silicon, dùng để tra vi kiến trúc, microcode và lỗi errata.", "The identity register the CPU itself reports through the CPUID instruction. Family / Model / Stepping identify the chip line, generation and silicon revision, used to look up microarchitecture, microcode and errata."), B("Như \"số căn cước\" của con chip: cho biết chính xác nó thuộc dòng nào, đời nào, bản sửa lỗi thứ mấy.", "Like the chip's \"ID card number\": it tells exactly which line, generation and revision it is."), "", CpuSrc));
		Add(new HelpEntry("cpu.temp", "\ud83c\udf21", B("Nhiệt độ CPU khi chạy tải", "CPU temperature under load"), "Package · Core · Throttling", B("Nhiệt độ đo bằng cảm biến số (DTS) trong chip, đọc qua thanh ghi MSR. Khi chạm TjMax, CPU tự hạ xung và điện áp (thermal throttling).", "Temperature from the chip's digital thermal sensors (DTS), read through MSR registers. On reaching TjMax the CPU lowers clock and voltage (thermal throttling)."), B("Như nhiệt kế gắn sẵn trong chip.", "Like a thermometer built into the chip."), "LIVE", B("Đọc trực tiếp cảm biến trong CPU (LibreHardwareMonitor / MSR IA32_THERM_STATUS).", "Read directly from the CPU sensors (LibreHardwareMonitor / MSR IA32_THERM_STATUS).")));
		Add(new HelpEntry("stress.clock", "⏱", B("Xung CPU cao nhất khi chạy tải", "Highest CPU clock under load"), "GHz · Turbo · Throttling", B("Xung thực tế cao nhất trong các nhân ở thời điểm đo, giới hạn bởi PL1 / PL2 và nhiệt độ.", "The highest real clock among the cores at the moment of reading, limited by PL1 / PL2 and temperature."), B("Tốc độ nhân chạy nhanh nhất đang chạy ngay lúc này.", "How fast the fastest core is running right now."), "LIVE", B("Đọc trực tiếp từ CPU (LibreHardwareMonitor: hệ số nhân × BCLK).", "Read directly from the CPU (LibreHardwareMonitor: multiplier × BCLK).")));
		Add(new HelpEntry("stress.power", "⚡", B("Công suất CPU (Package Power)", "CPU package power"), "W · PL1 · PL2", B("Điện năng cả gói CPU đang tiêu thụ, đo bằng bộ đếm năng lượng RAPL (Intel) / SMU (AMD).", "Power drawn by the whole CPU package, measured by the RAPL (Intel) / SMU (AMD) energy counters."), B("Lượng \"xăng\" CPU đang đốt mỗi giây.", "How much \"fuel\" the CPU is burning per second."), "LIVE", B("Bộ đếm năng lượng trong CPU (RAPL / SMU) qua LibreHardwareMonitor. Số ước tính của phần mềm sẽ ghi rõ là ước lượng.", "In-CPU energy counters (RAPL / SMU) via LibreHardwareMonitor. Software estimates are labelled as such.")));
		Add(new HelpEntry("gpu.kind", "\ud83c\udfae", B("Card đồ họa tích hợp hay rời", "Integrated or discrete graphics"), "iGPU · dGPU · Optimus", B("GPU tích hợp (onboard) nằm chung chip với CPU và dùng chung RAM hệ thống; card rời có chip và bộ nhớ VRAM riêng. Laptop 2 GPU tự chuyển giữa hai GPU theo ứng dụng.", "An integrated (onboard) GPU shares the chip with the CPU and uses system RAM; a discrete card has its own chip and VRAM. Dual-GPU laptops switch between them per application."), B("Card tích hợp như bếp chung trong nhà; card rời như một bếp riêng.", "Integrated graphics are like the shared home kitchen; a discrete card is a separate kitchen."), "OS", B("Windows / driver báo tên card; phân loại tích hợp / rời do CA05 suy ra từ tên và bộ nhớ riêng / dùng chung.", "Windows / the driver report the card name; the integrated / discrete label is inferred by CA05 from the name and dedicated / shared memory.")));
		Add(new HelpEntry("gpu.vram", "\ud83e\udde0", B("Bộ nhớ đồ họa (VRAM)", "Graphics memory (VRAM)"), "VRAM · GB", B("Bộ nhớ riêng chứa texture, khung hình và mô hình AI của GPU. Với GPU tích hợp, con số này là phần RAM hệ thống được chia cho đồ họa.", "Dedicated memory holding the GPU's textures, frames and AI models. For an integrated GPU this is system RAM reserved for graphics."), B("Như mặt bàn làm việc riêng của card đồ họa.", "Like the graphics card's own desk space."), "OS", B("Windows báo (WMI AdapterRAM, sửa bằng registry qwMemorySize vì WMI giới hạn 4 GB).", "Reported by Windows (WMI AdapterRAM, corrected from registry qwMemorySize because WMI caps at 4 GB).")));
		Add(new HelpEntry("gpu.clock", "⏱", B("Xung GPU Base / Boost", "GPU Base / Boost clock"), "MHz · Base · Boost", B("Boost là mức xung tối đa khi còn dư điện và nhiệt; Base là mức sàn đảm bảo. Cùng tên card, xung Boost phụ thuộc mức TGP hãng laptop đặt.", "Boost is the top clock while power and thermal headroom remain; Base is the guaranteed floor. For the same card name, Boost depends on the TGP set by the laptop maker."), B("Base là tốc độ luôn giữ được, Boost là tốc độ tối đa khi còn sức.", "Base is the pace always held; Boost is top speed while energy remains."), "OS", B("Driver báo (NVML / Windows) hoặc tra CSDL tham chiếu theo mã card.", "Reported by the driver (NVML / Windows) or looked up in the reference database by card ID.")));
		Add(new HelpEntry("gpu.temp", "\ud83c\udf21", B("Nhiệt độ GPU", "GPU temperature"), "°C · Hotspot · Throttling", B("Nhiệt độ lõi GPU đọc từ driver. Với GPU tích hợp, con số là nhiệt độ chung của cả chip SoC.", "GPU core temperature read from the driver. For an integrated GPU it is the whole SoC temperature."), B("Như nhiệt kế gắn sẵn trong card đồ họa.", "Like a thermometer built into the graphics chip."), "LIVE", B("Driver GPU (NVML / ADLX / D3DKMT) hoặc cảm biến SoC qua LibreHardwareMonitor.", "GPU driver (NVML / ADLX / D3DKMT) or the SoC sensor via LibreHardwareMonitor.")));
		Add(new HelpEntry("ram.bus", "⏱", B("Tốc độ RAM (MT/s và MHz)", "RAM speed (MT/s vs MHz)"), "MT/s · MHz · DDR", B("RAM DDR truyền 2 lần mỗi chu kỳ xung nên số hãng ghi (MT/s, hay gọi nhầm là \"MHz\") gấp đôi xung thật: DDR4-3200 = 1600 MHz thật. Tốc độ đang chạy do CPU / bo mạch đặt, có thể khác số danh định của thanh.", "DDR RAM transfers twice per clock, so the advertised number (MT/s, often loosely called \"MHz\") is double the real clock: DDR4-3200 = 1600 MHz real. The running speed is set by the CPU / board and may differ from the module rating."), B("Như xe buýt chạy 2 chuyến mỗi vòng: hãng ghi số chuyến (MT/s), số vòng thật (MHz) bằng một nửa.", "Like a bus making 2 trips per lap: the maker quotes trips (MT/s), real laps (MHz) are half."), "OS", B("SMBIOS Type 17 qua WMI Win32_PhysicalMemory (Speed = danh định, ConfiguredClockSpeed = đang chạy).", "SMBIOS Type 17 via WMI Win32_PhysicalMemory (Speed = rated, ConfiguredClockSpeed = running).")));
		Add(new HelpEntry("ram.channel", "\ud83e\udde0", B("Kênh bộ nhớ (Single / Dual-channel)", "Memory channels (single / dual)"), "Single · Dual-channel", B("Mỗi kênh bộ nhớ là một đường dữ liệu riêng giữa CPU và RAM; RAM ở 2 kênh (Dual-channel) cho băng thông tối đa (lý thuyết) gấp đôi 1 kênh. Số kênh ở đây đọc theo nhãn khe trong BIOS.", "Each memory channel is a separate data path between CPU and RAM; RAM on 2 channels (dual-channel) doubles the bandwidth of one. The count here comes from BIOS slot labels."), B("Như đường 2 làn so với 1 làn.", "Like a two-lane road versus one lane."), "OS", B("Nhãn DeviceLocator / BankLabel trong SMBIOS (Win32_PhysicalMemory). Windows không công bố chế độ kênh thực tế; xác nhận bằng CPU-Z (tab Memory).", "DeviceLocator / BankLabel in SMBIOS (Win32_PhysicalMemory). Windows does not publish the actual channel mode; confirm with CPU-Z (Memory tab).")));
		Add(new HelpEntry("ram.slots", "\ud83e\udde9", B("Số khe RAM & khả năng nâng cấp", "RAM slots & upgradability"), "SMBIOS Type 16 / 17", B("Số khe vật lý do BIOS khai báo (SMBIOS Type 16) so với số thanh đang cắm (Type 17). RAM hàn trên bo không thay được. BIOS khai báo mâu thuẫn thì phần mềm ghi N/A thay vì đoán.", "Physical slots declared by the BIOS (SMBIOS Type 16) versus installed modules (Type 17). Soldered RAM cannot be replaced. If the BIOS data is inconsistent the app shows N/A instead of guessing."), B("Như số chỗ đỗ xe trong nhà và số xe đang đỗ.", "Like parking spaces at home and the cars parked in them."), "OS", B("SMBIOS Type 16 (Win32_PhysicalMemoryArray.MemoryDevices) + Type 17 (Win32_PhysicalMemory).", "SMBIOS Type 16 (Win32_PhysicalMemoryArray.MemoryDevices) + Type 17 (Win32_PhysicalMemory).")));
		Add(new HelpEntry("ram.upgrade", "\ud83e\udde9", B("Kiểu cắm RAM (SO-DIMM / hàn chết)", "RAM mounting (SO-DIMM / soldered)"), "SO-DIMM · Onboard · LPDDR", B("SO-DIMM là thanh rời cắm khe, thay được. RAM onboard / LPDDR được hàn thẳng lên bo mạch để mỏng nhẹ, tiết kiệm điện nhưng không nâng cấp được. Có máy kết hợp: một phần hàn + một khe rời.", "SO-DIMM is a removable module in a slot and can be replaced. Onboard / LPDDR RAM is soldered to the board for thinness and efficiency but cannot be upgraded. Some laptops mix both: part soldered plus one free slot."), B("Thanh cắm khe như bóng đèn vặn - thay dễ. RAM hàn như đèn đúc liền trần - muốn đổi phải thay cả trần.", "Slotted RAM is like a screw-in bulb - easy to swap. Soldered RAM is like a light cast into the ceiling - changing it means changing the ceiling."), "OS", B("SMBIOS Type 17 FormFactor (Win32_PhysicalMemory).", "SMBIOS Type 17 FormFactor (Win32_PhysicalMemory).")));
		Add(new HelpEntry("ram.usable", "\ud83e\udde0", B("RAM Windows dùng được", "RAM usable by Windows"), "Usable · Hardware reserved", B("Nhỏ hơn tổng RAM gắn trên máy vì một phần được giữ cho phần cứng (firmware, thiết bị PCIe) và cho GPU tích hợp làm bộ nhớ đồ họa.", "Less than the installed total because part is reserved for hardware (firmware, PCIe devices) and for the integrated GPU as graphics memory."), B("Như lương nhận về sau khi trừ các khoản cố định.", "Like take-home pay after fixed deductions."), "OS", B("Windows báo (Win32_OperatingSystem.TotalVisibleMemorySize).", "Reported by Windows (Win32_OperatingSystem.TotalVisibleMemorySize).")));
		Add(new HelpEntry("ram.part", "\ud83e\udde9", B("Thông số thanh RAM theo Part Number", "Module spec by part number"), "Timing · CL · Rank · V", B("Timing (CL-tRCD-tRP-tRAS) là độ trễ tính theo chu kỳ xung; Rank là số nhóm chip nhớ trên thanh. Các số này tra theo mã thanh, không đọc từ chip SPD.", "Timings (CL-tRCD-tRP-tRAS) are latencies in clock cycles; rank is the number of chip groups on the module. These are looked up by part number, not read from the SPD chip."), B("Tốc độ là xe chạy nhanh cỡ nào, timing là thời gian chờ ở mỗi ngã tư.", "Speed is how fast the car drives; timing is the wait at each crossing."), "EST", B("Dữ liệu web CA05 (bộ rampart) theo Part Number - phỏng đoán.", "CA05 web data (rampart set) by part number - estimate.")));
		Add(new HelpEntry("sto.capacity", "\ud83d\udcbd", B("Dung lượng ổ: GB hãng ghi và GB Windows hiện", "Drive size: maker GB vs Windows GB"), "GB · GiB", B("Hãng ổ tính 1 GB = 1.000.000.000 byte; Windows tính theo GiB (1.073.741.824 byte) nhưng vẫn ghi \"GB\". Vì vậy ổ 512 GB hiện khoảng 476 GB, ổ 1 TB hiện khoảng 931 GB - không phải bị thiếu.", "Drive makers count 1 GB = 1,000,000,000 bytes; Windows counts in GiB (1,073,741,824 bytes) but still writes \"GB\". So a 512 GB drive shows about 476 GB and a 1 TB drive about 931 GB - nothing is missing."), B("Như cân bằng 2 loại thước khác nhau: cùng một bao gạo nhưng đơn vị khác nên con số khác.", "Like weighing with two different scales: the same bag of rice, different units, different numbers."), "OS", B("Windows báo dung lượng theo byte (Win32_DiskDrive.Size); CA05 quy đổi.", "Windows reports size in bytes (Win32_DiskDrive.Size); CA05 converts it.")));
		Add(new HelpEntry("sto.health", "\ud83d\udcbd", B("Sức khỏe ổ cứng", "Drive health"), "S.M.A.R.T · Good / Caution / Bad", B("Trạng thái tổng hợp từ S.M.A.R.T (bộ tự theo dõi của ổ): NVMe dựa trên Percentage Used, Available Spare và Critical Warning; SATA dựa trên các thuộc tính sector lỗi (05, C5, C6) và ngưỡng của hãng ghi trong ổ.", "Summary status from S.M.A.R.T (the drive's self-monitoring): NVMe uses Percentage Used, Available Spare and Critical Warning; SATA uses the bad-sector attributes (05, C5, C6) and the vendor thresholds stored in the drive."), B("Như dòng kết luận của phiếu khám tổng quát.", "Like the summary line of a check-up report."), "LIVE", B("Đọc S.M.A.R.T trực tiếp từ ổ (IOCTL NVMe / ATA, LibreHardwareMonitor) và trạng thái Windows (MSFT_PhysicalDisk).", "S.M.A.R.T read directly from the drive (NVMe / ATA IOCTL, LibreHardwareMonitor) plus Windows status (MSFT_PhysicalDisk).")));
		Add(new HelpEntry("sto.wear", "\ud83d\udcbd", B("Độ mòn SSD (Percentage Used)", "SSD wear (Percentage Used)"), "NVMe 05 · % used", B("Phần trăm độ bền ghi đã dùng so với mức thiết kế (TBW) của hãng, do chính ổ tính và báo; có thể vượt 100 %. 100 % là đã dùng hết mức BẢO HÀNH theo dung lượng ghi, KHÔNG có nghĩa ổ hỏng hay ngừng chạy: ổ vẫn hoạt động, tình trạng thật xem kèm Vùng dự phòng và Lỗi dữ liệu.", "Percentage of the maker's rated write endurance (TBW) used, computed and reported by the drive itself; it can exceed 100 %. 100 % means the write-based WARRANTY is used up, NOT that the drive has failed or stops: it keeps working; read it together with Available Spare and Media Errors."), B("Như số km trên đồng hồ xe so với mốc thiết kế.", "Like the odometer compared with the design mileage."), "LIVE", B("S.M.A.R.T của ổ (NVMe Health Log, byte 5 Percentage Used).", "Drive S.M.A.R.T (NVMe Health Log, byte 5 Percentage Used).")));
		Add(new HelpEntry("sto.temp", "\ud83c\udf21", B("Nhiệt độ ổ cứng", "Drive temperature"), "°C · Thermal throttling", B("Nhiệt độ do chính ổ báo qua S.M.A.R.T (NVMe Composite Temperature / ATA C2). Ổ có ngưỡng tự giảm tốc (throttle) riêng do hãng đặt.", "Temperature reported by the drive via S.M.A.R.T (NVMe Composite Temperature / ATA C2). Each drive has its own vendor-set throttle threshold."), B("Như nhiệt kế gắn sẵn trong ổ.", "Like a thermometer built into the drive."), "LIVE", B("S.M.A.R.T của ổ (NVMe Composite Temperature / ATA thuộc tính C2).", "Drive S.M.A.R.T (NVMe Composite Temperature / ATA attribute C2).")));
		Add(new HelpEntry("sto.poh", "⏱", B("Thời gian ổ đã chạy (Power On Hours)", "Power On Hours"), "S.M.A.R.T 09 · giờ", B("Tổng số giờ ổ được cấp điện từ khi xuất xưởng, do bộ điều khiển ổ tự đếm.", "Total hours the drive has been powered since manufacture, counted by the drive controller."), B("Như số giờ bay của máy bay.", "Like an aircraft's flight hours."), "LIVE", B("S.M.A.R.T của ổ (NVMe Power On Hours / ATA thuộc tính 09).", "Drive S.M.A.R.T (NVMe Power On Hours / ATA attribute 09).")));
		Add(new HelpEntry("sto.tbw", "\ud83d\udcbd", B("Tổng dữ liệu đã đọc / ghi (Host Reads / Writes)", "Total host reads / writes"), "TBW · TB written", B("Hai số dạng \"đã đọc / đã ghi\": tổng dữ liệu máy đã đọc từ ổ và đã ghi xuống ổ từ khi xuất xưởng, do ổ tự đếm. Chỉ số ĐÃ GHI mới liên quan độ bền. TBW hãng công bố (VD 600 TBW cho nhiều ổ 1 TB) là MỨC BẢO HÀNH tối thiểu hãng cam kết, KHÔNG phải giới hạn ổ ngừng chạy: vượt TBW ổ vẫn đọc ghi như trước, chỉ hết điều kiện bảo hành theo dung lượng ghi. Các thử nghiệm độc lập cho thấy nhiều SSD ghi được gấp nhiều lần TBW. Tình trạng thật của ổ xem ở Sức khỏe, Độ mòn (Percentage Used), Vùng dự phòng và Lỗi dữ liệu.", "Shown as \"read / written\": total data the PC has read from and written to the drive since manufacture, counted by the drive. Only the WRITTEN figure relates to endurance. The maker's TBW rating (e.g. 600 TBW for many 1 TB drives) is the minimum WARRANTY commitment, NOT the point where the drive stops: past TBW the drive keeps reading and writing normally, only the write-based warranty ends. Independent tests show many SSDs write several times their TBW. The drive's real condition is in Health, Wear (Percentage Used), Available Spare and Media Errors."), B("Như số km bảo hành của xe: hết 100 000 km bảo hành xe vẫn chạy tiếp như trước, chỉ là hãng không còn bảo hành theo số km.", "Like a car's warranty mileage: after the warranty kilometres the car keeps running normally; only the mileage-based warranty ends."), "LIVE", B("S.M.A.R.T của ổ (NVMe Data Units Read / Written × 512 KB; ATA thuộc tính F1 / F2).", "Drive S.M.A.R.T (NVMe Data Units Read / Written × 512 KB; ATA attributes F1 / F2).")));
		Add(new HelpEntry("sto.link", "\ud83d\udcbd", B("Chuẩn truyền tải đang chạy / tối đa", "Current / maximum link"), "PCIe Gen · x lanes · SATA", B("Dạng \"đang chạy | tối đa\" (số trước: đang chạy, số sau: tối đa ổ hỗ trợ). Băng thông lý thuyết: PCIe 3.0 x4 ≈ 3,9 GB/s, PCIe 4.0 x4 ≈ 7,9 GB/s, SATA III ≈ 0,6 GB/s. Đời PCIe đang chạy phụ thuộc cả ổ lẫn khe M.2 của máy, và có thể hạ khi ổ ở chế độ tiết kiệm điện.", "Shown as \"current | maximum\" (first: current, second: maximum supported). Theoretical bandwidth: PCIe 3.0 x4 ≈ 3.9 GB/s, PCIe 4.0 x4 ≈ 7.9 GB/s, SATA III ≈ 0.6 GB/s. The running generation depends on both the drive and the laptop's M.2 slot, and may drop in power-saving states."), B("Như xe chạy trên cao tốc: tốc độ thực tế theo xe và theo đường.", "Like a car on a highway: real speed depends on both car and road."), "LIVE", B("Đọc trực tiếp từ ổ / bộ điều khiển (IOCTL_STORAGE, thông tin link PCIe / SATA).", "Read directly from the drive / controller (IOCTL_STORAGE, PCIe / SATA link info).")));
		Add(new HelpEntry("sto.form", "\ud83d\udccf", B("Kích thước ổ (Form factor)", "Drive form factor"), "M.2 2230 / 2242 / 2280 · 2.5\"", B("Kích thước vật lý: M.2 2280 dài 80 mm, 2242 dài 42 mm, 2230 dài 30 mm; 2.5\" là ổ SATA dạng hộp. Windows không báo kích thước này nên phải suy theo model ổ.", "Physical size: M.2 2280 is 80 mm long, 2242 is 42 mm, 2230 is 30 mm; 2.5\" is a boxed SATA drive. Windows does not report it, so it is inferred from the drive model."), B("Như cỡ giày của ổ.", "Like the drive's shoe size."), "EST", B("Suy theo model ổ (CSDL / dữ liệu web CA05). Muốn chắc: xem nhãn trên ổ hoặc sách hướng dẫn máy.", "Inferred from the drive model (CA05 database / web data). To be sure, check the drive label or the laptop manual.")));
		Add(new HelpEntry("sto.realloc", "\ud83d\udee0", B("Sector đã thay thế (Reallocated, ATA 05)", "Reallocated sectors (ATA 05)"), "S.M.A.R.T 05 · Raw", B("Số sector hỏng ổ đã tự chuyển sang vùng dự phòng (giá trị Raw), do ổ tự đếm.", "Bad sectors the drive has remapped to spare areas (Raw value), counted by the drive."), B("Như số ổ gà đã được vá trên đường.", "Like the number of potholes already patched."), "LIVE", B("S.M.A.R.T ATA thuộc tính 05 (Raw).", "S.M.A.R.T ATA attribute 05 (Raw).")));
		Add(new HelpEntry("sto.pending", "\ud83d\udee0", B("Sector chờ xử lý (Pending, ATA C5)", "Pending sectors (ATA C5)"), "S.M.A.R.T C5 · Raw", B("Số sector đọc không ổn định đang chờ ổ quyết định thay thế (giá trị Raw).", "Unstable sectors waiting for the drive to decide on remapping (Raw value)."), B("Như các trang nhòe mực đang chờ chép lại.", "Like smudged pages waiting to be copied out."), "LIVE", B("S.M.A.R.T ATA thuộc tính C5 (Raw).", "S.M.A.R.T ATA attribute C5 (Raw).")));
		Add(new HelpEntry("sto.uncorrect", "\ud83d\udee0", B("Sector không sửa được (ATA C6)", "Uncorrectable sectors (ATA C6)"), "S.M.A.R.T C6 · Raw", B("Số sector ổ phát hiện lỗi mà không sửa được khi tự quét (giá trị Raw).", "Sectors the drive found errors in and could not correct during self-scans (Raw value)."), B("Như các trang sách bị rách mất chữ.", "Like torn pages with missing words."), "LIVE", B("S.M.A.R.T ATA thuộc tính C6 (Raw).", "S.M.A.R.T ATA attribute C6 (Raw).")));
		Add(new HelpEntry("sto.mediaerr", "\ud83d\udee0", B("Lỗi toàn vẹn dữ liệu (NVMe 0E)", "Media & data integrity errors (NVMe 0E)"), "NVMe 0E · Media Errors", B("Số lần bộ điều khiển SSD gặp lỗi dữ liệu không sửa được (ECC thất bại), do ổ tự đếm.", "Times the SSD controller met unrecoverable data errors (ECC failed), counted by the drive."), B("Như sổ ghi số lần thủ thư làm thất lạc sách.", "Like the log of books a librarian has lost."), "LIVE", B("S.M.A.R.T NVMe Health Log (Media and Data Integrity Errors).", "NVMe S.M.A.R.T Health Log (Media and Data Integrity Errors).")));
		Add(new HelpEntry("sto.spare", "\ud83d\udee0", B("Vùng dự phòng còn lại (Available Spare)", "Available spare"), "NVMe 03 · %", B("Phần trăm khối nhớ dự phòng còn lại để thay khối hỏng; ổ có ngưỡng riêng (Available Spare Threshold) để bật cảnh báo.", "Percentage of spare blocks left to replace worn ones; the drive has its own threshold (Available Spare Threshold) for raising a warning."), B("Như số lốp dự phòng còn trong cốp xe.", "Like the spare tyres left in the boot."), "LIVE", B("S.M.A.R.T NVMe Health Log (Available Spare / Threshold).", "NVMe S.M.A.R.T Health Log (Available Spare / Threshold).")));
		Add(new HelpEntry("sto.critical", "\ud83d\udea8", B("Cảnh báo nghiêm trọng (NVMe Critical Warning)", "NVMe critical warning"), "NVMe 01 · bit flags", B("Các cờ do chính SSD bật khi có sự cố: hết vùng dự phòng, quá nhiệt, độ tin cậy giảm, chuyển sang chỉ đọc hoặc lỗi bộ nhớ đệm. 0x00 = không có cờ nào.", "Flags the SSD raises itself: spare exhausted, over-temperature, reliability degraded, read-only mode or volatile-memory backup failure. 0x00 = no flag set."), B("Như các đèn báo trên bảng đồng hồ xe.", "Like the warning lights on a car dashboard."), "LIVE", B("S.M.A.R.T NVMe Health Log (byte 0 Critical Warning).", "NVMe S.M.A.R.T Health Log (byte 0 Critical Warning).")));
		Add(new HelpEntry("disp.nits", "☀", B("Độ sáng tối đa (nits)", "Peak brightness (nits)"), "cd/m² · nits", B("Độ sáng tối đa của tấm nền, đơn vị nits (cd/m²). Chỉ màn hình có khai báo HDR mới báo số này cho Windows (DXGI MaxLuminance) hoặc ghi trong EDID (khối HDR Static Metadata); phần lớn màn hình laptop SDR không khai báo nên phải tra CSDL màn hình theo khóa nhận dạng.", "The panel's peak brightness in nits (cd/m²). Only screens that declare HDR report it to Windows (DXGI MaxLuminance) or store it in the EDID (HDR Static Metadata block); most SDR laptop screens do not, so it is looked up in the display database by the screen's identity key."), B("Như công suất của bóng đèn.", "Like the power of a light bulb."), "EST", B("Thứ tự: Windows (DXGI) → EDID HDR → CSDL màn hình CA05 theo khóa nhận dạng (admin kiểm duyệt; \"Đã xác thực\" = theo datasheet, còn lại ghi Phỏng đoán) → datasheet theo mã tấm nền. Máy chủ có số mới là app tự tải về lưu offline.", "Order: Windows (DXGI) → EDID HDR → CA05 display database by identity key (admin-reviewed; \"Verified\" = per datasheet, otherwise marked Estimate) → datasheet by panel code. When the server gets a new figure the app downloads it and keeps it offline.")));
		Add(new HelpEntry("disp.panel", "\ud83d\udda5", B("Loại tấm nền (IPS / OLED / VA / TN)", "Panel type (IPS / OLED / VA / TN)"), "IPS · OLED · VA · TN", B("Công nghệ tinh thể lỏng / phát sáng của tấm nền: IPS, VA, TN (LCD) hoặc OLED (tự phát sáng từng điểm ảnh).", "The panel's liquid-crystal / emissive technology: IPS, VA, TN (LCD) or OLED (each pixel emits its own light)."), B("Như chất liệu của màn ảnh.", "Like the material of a screen."), "EST", B("Không có lệnh nào đọc loại tấm nền: tra CSDL màn hình CA05 theo khóa nhận dạng (EDID) rồi datasheet theo mã tấm nền; không có thì ghi \"Cần tra cứu đối chiếu\".", "No command reads the panel type: looked up in the CA05 display database by the (EDID) identity key, then the datasheet by panel code; otherwise shown as \"needs cross-checking\".")));
		Add(new HelpEntry("disp.gamut", "\ud83c\udfa8", B("Dải màu / Độ phủ màu", "Colour gamut / coverage"), "sRGB · DCI-P3 · Adobe RGB", B("Tỷ lệ không gian màu chuẩn (sRGB / DCI-P3 / Adobe RGB) mà tấm nền hiển thị được. Số ở đây tính từ tọa độ màu trong EDID hoặc tra theo mã tấm nền, không phải số đo bằng máy đo màu.", "The share of a standard colour space (sRGB / DCI-P3 / Adobe RGB) the panel can show. The figure is computed from EDID colour coordinates or looked up by panel code, not measured with a colorimeter."), B("Như số màu trong hộp bút màu.", "Like the number of colours in a crayon box."), "CALC", B("Tính diện tích giao tam giác màu (CIE 1931 xy) từ tọa độ R/G/B trong EDID; hoặc dữ liệu web CA05 theo mã tấm nền (phỏng đoán).", "Triangle-overlap area (CIE 1931 xy) computed from the EDID R/G/B coordinates; or CA05 web data by panel code (estimate).")));
		Add(new HelpEntry("disp.refresh", "⏱", B("Tần số quét (Hz)", "Refresh rate (Hz)"), "Hz · VRR", B("Số lần màn hình vẽ lại hình mỗi giây (Hz). Tần số hỗ trợ đọc từ EDID; tần số đang dùng do Windows đặt, có thể thấp hơn tần số hỗ trợ.", "How many times per second the screen redraws (Hz). Supported rates come from EDID; the current rate is set by Windows and can be lower than supported."), B("Như số trang lật mỗi giây của cuốn sách lật hình.", "Like the pages per second of a flip book."), "OS", B("EDID của màn hình (dải tần số / các chế độ khai báo) và Windows (Win32_VideoController).", "Monitor EDID (range limits / declared modes) and Windows (Win32_VideoController).")));
		Add(new HelpEntry("disp.depth", "\ud83c\udfa8", B("Độ sâu màu (bit)", "Colour depth (bits)"), "6-bit · 8-bit · 10-bit · FRC", B("Số bit cho mỗi kênh màu: 6 bit ≈ 262 nghìn màu (có thể kèm FRC), 8 bit ≈ 16,7 triệu màu, 10 bit ≈ 1,07 tỷ màu.", "Bits per colour channel: 6-bit ≈ 262 thousand colours (possibly with FRC), 8-bit ≈ 16.7 million, 10-bit ≈ 1.07 billion."), B("Như số bậc của cầu thang màu.", "Like the steps of a colour staircase."), "OS", B("EDID (Video Input Definition) và Windows DXGI (BitsPerColor) - lấy mức cao hơn.", "EDID (Video Input Definition) and Windows DXGI (BitsPerColor) - the higher of the two.")));
		Add(new HelpEntry("pwr.wear", "\ud83d\udd0b", B("Độ chai pin", "Battery wear level"), "Design vs Full Charge", B("Độ chai = 1 - Dung lượng sạc đầy / Dung lượng thiết kế, tính từ 2 số firmware pin báo.", "Wear = 1 - Full Charge Capacity / Design Capacity, computed from the two values the battery firmware reports."), B("Như chai nước bị móp: vẫn là chai 1 lít nhưng chứa được ít hơn.", "Like a dented bottle: still a 1-litre bottle, but holding less."), "OS", B("Firmware pin báo qua Windows (BatteryStaticData / BatteryFullChargedCapacity, Battery Report).", "Battery firmware via Windows (BatteryStaticData / BatteryFullChargedCapacity, Battery Report).")));
		Add(new HelpEntry("pwr.fullcap", "\ud83d\udd0b", B("Dung lượng sạc đầy so với thiết kế", "Full charge vs design capacity"), "mWh · Wh", B("Design Capacity là dung lượng lúc xuất xưởng; Full Charge Capacity là lượng pin chứa được hiện nay. Cả hai do firmware pin báo.", "Design Capacity is the factory capacity; Full Charge Capacity is what the battery holds today. Both are reported by the battery firmware."), B("Thiết kế là thể tích bình xăng theo catalogue, sạc đầy là lượng xăng đổ vừa hiện nay.", "Design is the tank size in the brochure; full charge is what fits now."), "OS", B("Firmware pin báo qua Windows (WMI BatteryStaticData / BatteryFullChargedCapacity).", "Battery firmware via Windows (WMI BatteryStaticData / BatteryFullChargedCapacity).")));
		Add(new HelpEntry("pwr.cycles", "\ud83d\udd0b", B("Số chu kỳ sạc / xả", "Charge cycle count"), "Cycle count", B("Một chu kỳ = tổng lượng xả bằng 100 % dung lượng (ví dụ 2 lần xả 50 %). Số do firmware pin đếm; một số pin / BIOS không báo.", "One cycle = discharges adding up to 100 % of capacity (e.g. two 50 % discharges). Counted by the battery firmware; some batteries / BIOSes do not report it."), B("Như số km đã chạy của đôi giày.", "Like the kilometres on a pair of shoes."), "OS", B("Firmware pin (BatteryCycleCount qua Windows).", "Battery firmware (BatteryCycleCount via Windows).")));
		Add(new HelpEntry("pwr.adapter", "⚡", B("Công suất củ sạc", "Charger (AC adapter) power"), "W · USB-C PD", B("Công suất tối đa củ sạc cấp được (W), đọc từ firmware / USB-C PD hoặc tính từ công suất nạp đo được.", "Maximum power the charger can deliver (W), read from firmware / USB-C PD or calculated from measured charge power."), B("Như cỡ vòi nước đổ vào bể.", "Like the size of the tap filling a tank."), "OS", B("Windows / firmware báo (Battery IOCTL, USB-C PD) hoặc ước tính từ công suất nạp đo được.", "Reported by Windows / firmware (battery IOCTL, USB-C PD) or estimated from measured charge power.")));
		Add(new HelpEntry("pwr.turboboost", "⚡", B("Tắt tăng tốc CPU (Turbo Boost) khi dùng pin", "Disable CPU Turbo Boost on battery"), "Processor performance boost mode", B("Tùy chọn Processor performance boost mode (GUID be337238-0d82-4146-a960-4f3749d470c7) điều khiển việc CPU tự đẩy xung nhịp vượt qua xung cơ bản (Base Clock). Mặc định Windows ẩn mục này trong Power Options (Attributes = 1) và đặt ở mức Aggressive (2). Khi bật tính năng tắt Turbo trên pin, phần mềm tự động cài khóa Registry (Attributes = 2) và đặt chế độ khi dùng pin (On battery) về Disabled (0), giữ CPU chạy ở xung cơ bản mát mẻ.", "Processor performance boost mode (GUID be337238-0d82-4146-a960-4f3749d470c7) controls whether the CPU boosts above its base clock. By default Windows hides this setting (Attributes = 1) and sets it to Aggressive (2). Turning this option on unlocks the Registry key (Attributes = 2) and sets On battery to Disabled (0), keeping the CPU at its cool base clock on battery power."), B("Giống như chạy xe ở tốc độ đều đặn thay vì liên tục thốc ga: các việc lướt web, văn phòng, xem phim vẫn mượt mà nhưng máy mát hơn và pin lâu hơn.", "Like cruising at a steady speed instead of flooring the throttle: web browsing, office work and videos stay smooth while the laptop runs cooler and lasts longer on battery."), "OS", B("Registry HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7 và Windows PowrProf API.", "Registry HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerSettings\\54533251-82be-4824-96c1-47b60b740d00\\be337238-0d82-4146-a960-4f3749d470c7 and Windows PowrProf API.")));
		Add(new HelpEntry("pwr.energysaver", "\ud83d\udd0b", B("Tự động bật chế độ Tiết kiệm pin (Energy Saver)", "Automatic Windows Energy Saver"), "Energy Saver · % Pin", B("Thiết lập mốc phần trăm pin (GUID e69653ca-cf7f-4f05-aa73-cb833fa90ad4) để Windows tự động kích hoạt chế độ Tiết kiệm pin (Energy Saver / Battery Saver): tạm dừng đồng bộ đám mây chạy nền, giảm hiệu ứng trong suốt và hạ nhẹ độ sáng màn hình. Chọn 100% (Luôn luôn) sẽ bật tiết kiệm pin ngay khi rút sạc.", "Sets the battery percentage threshold (GUID e69653ca-cf7f-4f05-aa73-cb833fa90ad4) at which Windows automatically turns on Energy Saver: pausing background cloud sync, reducing transparency effects and slightly dimming the screen. Selecting 100% (Always) turns it on as soon as you unplug the charger."), B("Như tự động tắt bớt đèn trang trí và thiết bị phụ trong nhà ngay khi chuyển sang dùng điện dự phòng để dành điện cho việc chính.", "Like automatically turning off decorative lights and secondary appliances when running on backup power so the main devices last longer."), "OS", B("Windows PowrProf API (Subgroup Energy Saver DE830923-A562-41AF-A086-E3A2C6BAD2DA).", "Windows PowrProf API (Energy Saver Subgroup DE830923-A562-41AF-A086-E3A2C6BAD2DA).")));
		Add(new HelpEntry("pwr.lowbatprotect", "\ud83d\udee1", B("Báo pin yếu sớm (25%) & Tự lưu dữ liệu tắt máy an toàn (20%)", "Early low-battery alert (25%) & Safe Hibernate protection (20%)"), "Low 25% · Hibernate 20%", B("Mặc định Windows chờ pin còn 10% mới báo pin yếu và 5% mới tắt máy. Với pin Lithium-ion, xả sâu xuống dưới 15% làm điện áp sụt nhanh, gây nóng cell pin, nhanh chai phồng hoặc sập nguồn đột ngột mất dữ liệu đang mở. Khi bật tính năng này, máy sẽ hiện thông báo nhắc cắm sạc sớm ở 25%, bật mức dự trữ ở 24%, và khi chạm 20% sẽ tự động lưu toàn bộ công việc đang mở vào ổ cứng rồi tắt máy an toàn (Ngủ đông / Hibernate).", "By default Windows waits until 10% to warn and 5% to hibernate. Discharging a Lithium-ion battery below 15% causes rapid voltage drop, accelerating cell wear or causing sudden power loss. Enabling this option warns you early at 25%, sets reserve at 24%, and automatically saves all open work to disk and hibernates safely at 20%."), B("Như đèn báo xăng sớm trên ô tô: nhắc bạn đổ xăng từ khi bình còn 1/4 (25%), và nếu xuống tới 20% thì tự động đỗ xe an toàn thay vì chạy cạn sạch làm chết máy giữa đường.", "Like an early fuel warning light: reminding you at a quarter tank (25%), and safely parking at 20% instead of running the tank bone-dry and stalling on the road."), "OS", B("Windows Power Policy Registry (HKLM\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings) và Windows PowrProf API.", "Windows Power Policy Registry (HKLM\\SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings) and Windows PowrProf API.")));
		Add(new HelpEntry("pwr.eta", "⏳", B("Thời gian còn lại / sạc đầy (ước tính)", "Remaining / time-to-full (estimate)"), "ETA · mWh / mW", B("Tính từ dung lượng hiện tại chia cho tốc độ xả (hoặc nạp) đang đo; thay đổi theo tải, độ sáng và chế độ nguồn.", "Calculated from current capacity divided by the measured discharge (or charge) rate; it changes with load, brightness and power mode."), B("Như GPS tính giờ đến theo tốc độ hiện tại.", "Like a GPS computing arrival from current speed."), "CALC", B("CA05 tự tính từ số liệu pin Windows báo (dung lượng, tốc độ nạp / xả).", "Calculated by CA05 from Windows battery data (capacity, charge / discharge rate).")));
		Add(new HelpEntry("bt.eta", "⏳", B("Dự kiến chạm mốc pin", "Projected time to battery threshold"), "Test pin · ước lượng", B("Trong bài test pin, thời gian dự kiến được ngoại suy từ tốc độ xả đo được trong vài phút gần nhất. Tải thay đổi, độ sáng hoặc chế độ nguồn khác thì con số đổi theo.", "During the battery test, the projected time is extrapolated from the discharge rate measured over the last few minutes. Changing load, brightness or power mode changes the figure."), B("Như đoán giờ về đích của người chạy bộ dựa trên tốc độ vài km gần nhất.", "Like predicting a runner's finish time from their pace over the last few kilometres."), "CALC", B("CA05 tự tính từ chuỗi số đo dung lượng pin trong bài test.", "Calculated by CA05 from the battery capacity readings during the test.")));
		Add(new HelpEntry("os.secureboot", "\ud83d\udd12", B("Secure Boot", "Secure Boot"), "UEFI · Secure Boot", B("Tính năng UEFI chỉ cho nạp bộ khởi động có chữ ký số tin cậy, chặn mã độc cấy vào giai đoạn khởi động (bootkit). Windows 11 yêu cầu máy có khả năng Secure Boot.", "A UEFI feature that only loads boot code with a trusted digital signature, blocking boot-stage malware (bootkits). Windows 11 requires Secure Boot capability."), B("Như bảo vệ soát thẻ ở cổng trước khi Windows khởi động.", "Like a guard checking IDs at the gate before Windows starts."), "OS", B("Registry SecureBoot\\State (UEFISecureBootEnabled).", "Registry SecureBoot\\State (UEFISecureBootEnabled).")));
		Add(new HelpEntry("os.tpm", "\ud83d\udd12", B("Chip bảo mật TPM", "TPM security chip"), "TPM 2.0 · fTPM / PTT", B("Trusted Platform Module lưu khóa mã hóa (BitLocker, Windows Hello) trong phần cứng. Windows 11 yêu cầu TPM 2.0; laptop đời mới thường dùng TPM tích hợp trong CPU (Intel PTT / AMD fTPM).", "The Trusted Platform Module keeps encryption keys (BitLocker, Windows Hello) in hardware. Windows 11 requires TPM 2.0; recent laptops usually use a TPM built into the CPU (Intel PTT / AMD fTPM)."), B("Như két sắt nhỏ gắn liền trong máy để cất chìa khóa quan trọng.", "Like a small safe built into the PC for important keys."), "OS", B("WMI Win32_Tpm (cần quyền Admin).", "WMI Win32_Tpm (needs administrator rights).")));
		Add(new HelpEntry("os.activation", "\ud83d\udd11", B("Tình trạng kích hoạt Windows", "Windows activation status"), "Licensed · Notification", B("Trạng thái giấy phép Windows (LicenseStatus). Chưa kích hoạt thì Windows khóa phần cá nhân hóa và hiện nhắc nhở.", "The Windows licence state (LicenseStatus). Unactivated Windows locks personalisation and shows reminders."), B("Như giấy đăng ký xe.", "Like a vehicle registration."), "OS", B("WMI SoftwareLicensingProduct (LicenseStatus).", "WMI SoftwareLicensingProduct (LicenseStatus).")));
		Add(new HelpEntry("os.licchannel", "\ud83d\udd11", B("Loại bản quyền Windows", "Windows licence channel"), "OEM · Retail · Volume", B("OEM:DM = key gắn sẵn trong BIOS của máy (chuẩn với laptop bán kèm Windows). Retail = key mua lẻ, chuyển được sang máy khác. Volume (GVLK / MAK) dành cho doanh nghiệp, kích hoạt qua máy chủ KMS hoặc key số lượng lớn.", "OEM:DM = key embedded in the machine's BIOS (standard for laptops sold with Windows). Retail = a separately bought key that can move to another PC. Volume (GVLK / MAK) is for organisations, activated via a KMS server or a multiple-activation key."), B("OEM như vé đi kèm xe, Retail như vé mua riêng mang đi được, Volume như vé tập thể của công ty.", "OEM is like a ticket that comes with the car, Retail a ticket you bought and can carry, Volume a company group ticket."), "OS", B("WMI SoftwareLicensingProduct (ProductKeyChannel).", "WMI SoftwareLicensingProduct (ProductKeyChannel).")));
		Add(new HelpEntry("os.bitlocker", "\ud83d\udd12", B("BitLocker (mã hóa ổ đĩa)", "BitLocker (drive encryption)"), "BitLocker · Recovery key", B("BitLocker mã hóa toàn bộ ổ, khóa giải mã gắn với TPM. Khi cập nhật BIOS, thay mainboard / TPM hoặc tháo ổ sang máy khác, Windows sẽ đòi Recovery key 48 chữ số - không có khóa này thì mất dữ liệu.", "BitLocker encrypts the whole drive with the key bound to the TPM. After a BIOS update, mainboard / TPM change or moving the drive, Windows asks for the 48-digit recovery key - without it the data is lost."), B("Như két sắt có chìa dự phòng: phải cất chìa dự phòng (Recovery key) ở nơi an toàn trước khi sửa máy.", "Like a safe with a spare key: keep the spare (recovery key) somewhere safe before any repair."), "OS", B("WMI Win32_EncryptableVolume / manage-bde.", "WMI Win32_EncryptableVolume / manage-bde.")));
		Add(new HelpEntry("net.wifistd", "\ud83d\udcf6", B("Chuẩn Wi-Fi", "Wi-Fi standard"), "802.11 n / ac / ax / be", B("Chuẩn Wi-Fi card mạng đang kết nối: Wi-Fi 4 (802.11n), Wi-Fi 5 (ac), Wi-Fi 6 / 6E (ax), Wi-Fi 7 (be); 6E / 7 dùng thêm băng 6 GHz.", "The Wi-Fi standard of the current connection: Wi-Fi 4 (802.11n), Wi-Fi 5 (ac), Wi-Fi 6 / 6E (ax), Wi-Fi 7 (be); 6E / 7 add the 6 GHz band."), B("Như thế hệ của đường cao tốc.", "Like generations of motorways."), "OS", B("Windows WLAN API (dot11PhyType) hoặc netsh wlan.", "Windows WLAN API (dot11PhyType) or netsh wlan.")));
		Add(new HelpEntry("net.signal", "\ud83d\udcf6", B("Cường độ sóng Wi-Fi", "Wi-Fi signal strength"), "% · dBm", B("Chất lượng tín hiệu Windows quy đổi ra phần trăm (100 % ≈ -50 dBm, 0 % ≈ -100 dBm).", "Signal quality converted by Windows to a percentage (100 % ≈ -50 dBm, 0 % ≈ -100 dBm)."), B("Như độ to của tiếng nói nghe từ phòng bên.", "Like how loud a voice sounds from the next room."), "LIVE", B("Windows WLAN API (wlanSignalQuality).", "Windows WLAN API (wlanSignalQuality).")));
		Add(new HelpEntry("net.linkrate", "\ud83d\udcf6", B("Tốc độ liên kết Wi-Fi", "Wi-Fi link rate"), "Mbps · PHY rate", B("Tốc độ kết nối vô tuyến giữa máy và router (tốc độ lớp vật lý), không phải tốc độ internet thực tế.", "The radio link speed between the PC and the router (physical-layer rate), not your real internet speed."), B("Như độ rộng cánh cổng nhà bạn, không phải độ thông thoáng của đường phố.", "Like the width of your gate, not how clear the street is."), "LIVE", B("Windows WLAN API (Rx / Tx rate) hoặc netsh wlan.", "Windows WLAN API (Rx / Tx rate) or netsh wlan.")));
		Add(new HelpEntry("per.fan", "\ud83c\udf00", B("Quạt tản nhiệt", "Cooling fan"), "RPM · EC", B("Tốc độ quay quạt (vòng / phút). Trên laptop, quạt do chip điều khiển nhúng (EC) tự điều tốc theo nhiệt độ; 0 RPM nghĩa là quạt đang dừng. Nhiều máy không công bố RPM cho Windows.", "Fan speed in revolutions per minute. On laptops the embedded controller (EC) sets it from temperature; 0 RPM means the fan is stopped. Many laptops do not expose RPM to Windows."), B("Như quạt trần tự đổi số theo độ nóng của phòng.", "Like a ceiling fan that changes speed with room temperature."), "LIVE", B("Cảm biến bo mạch qua LibreHardwareMonitor / WMI của hãng (Dell, HP, Lenovo...).", "Board sensors via LibreHardwareMonitor / vendor WMI (Dell, HP, Lenovo...).")));
		Add(new HelpEntry("ai.npu", "\ud83e\udde0", B("NPU - bộ xử lý AI", "NPU - AI processor"), "NPU · Intel AI Boost · AMD XDNA · Hexagon", B("Khối xử lý chuyên cho phép tính mạng nơ-ron (nhân ma trận INT8 / FP16) nằm trong chip CPU đời mới. Windows xếp NPU vào lớp thiết bị \"Compute Accelerator\"; NPU chỉ chạy khi driver của hãng đã cài và thiết bị không báo lỗi.", "A block dedicated to neural-network maths (INT8 / FP16 matrix multiply) inside recent CPU chips. Windows lists the NPU under the \"Compute Accelerator\" device class; it only works with the vendor driver installed and no device error."), B("Như một người phụ việc chỉ chuyên làm một loại toán, làm nhanh và tốn ít điện.", "Like an assistant who only does one kind of maths, quickly and on little power."), "LIVE", B("Windows PnP (Win32_PnPEntity: tên, lớp, mã lỗi Device Manager) + Win32_PnPSignedDriver (phiên bản, ngày driver).", "Windows PnP (Win32_PnPEntity: name, class, Device Manager error code) + Win32_PnPSignedDriver (driver version, date).")));
		Add(new HelpEntry("ai.npuload", "\ud83e\udde0", B("Tải NPU", "NPU load"), "% · GPU Engine counter", B("Phần trăm thời gian NPU đang bận, lấy từ bộ đếm hiệu năng \"GPU Engine\" của Windows - cùng nguồn với cột NPU trong Task Manager. Driver cũ có thể không công bố số này.", "Percentage of time the NPU is busy, from the Windows \"GPU Engine\" performance counters - the same source as the NPU column in Task Manager. Older drivers may not publish it."), B("Như đồng hồ đo mức bận rộn của người phụ việc AI.", "Like a gauge of how busy the AI assistant is."), "LIVE", B("Bộ đếm hiệu năng Windows (PDH \\GPU Engine(*)\\Utilization Percentage), ghép theo LUID của NPU trong DXCore.", "Windows performance counters (PDH \\GPU Engine(*)\\Utilization Percentage), matched by the NPU's DXCore LUID.")));
		Add(new HelpEntry("ai.directml", "\ud83e\udde0", B("Thiết bị AI Windows ML / DirectML thấy", "AI devices visible to Windows ML / DirectML"), "DXCore · Generic ML", B("Danh sách adapter mà Windows ML / DirectML (nền tảng AI của Windows) dùng được: GPU và NPU. NPU có trong Device Manager nhưng không có ở đây thì phần mềm AI trên Windows chưa dùng được NPU đó.", "Adapters Windows ML / DirectML (the Windows AI platform) can use: GPUs and NPUs. An NPU present in Device Manager but missing here cannot yet be used by Windows AI software."), B("Như danh sách người trong nhóm mà quản lý (Windows) giao việc được.", "Like the list of team members the manager (Windows) can assign work to."), "LIVE", B("DXCore (DXCoreCreateAdapterFactory, thuộc tính D3D12_GENERIC_ML / GRAPHICS / CORE_COMPUTE).", "DXCore (DXCoreCreateAdapterFactory, attributes D3D12_GENERIC_ML / GRAPHICS / CORE_COMPUTE).")));
		Add(new HelpEntry("ai.cpuisa", "⚙", B("Tăng tốc AI trên CPU", "AI acceleration on the CPU"), "AVX-VNNI · AVX-512 VNNI · AMX · DotProd", B("Tập lệnh giúp CPU tự nhân - cộng số nguyên 8 bit (INT8) nhanh hơn: VNNI gộp nhân và cộng trong một lệnh, AMX có bộ nhân ma trận riêng, ARM có lệnh DotProd. Bài đo INT8 chạy trên mọi luồng CPU và báo số phép tính thật mỗi giây (GOPS) của máy này.", "Instructions that let the CPU multiply-add 8-bit integers (INT8) faster: VNNI fuses multiply and add, AMX adds a matrix unit, ARM has DotProd. The INT8 test runs on every CPU thread and reports this PC's real operations per second (GOPS)."), B("Như máy tính bỏ túi có thêm phím tắt cho phép tính hay dùng.", "Like a calculator with a shortcut key for a common operation."), "LIVE", B("Đọc trực tiếp CPUID (leaf 7) và cờ hệ điều hành qua .NET; bài đo do CA05 chạy trên máy.", "Read directly from CPUID (leaf 7) and OS flags via .NET; the benchmark is run by CA05 on this PC.")));
		Add(new HelpEntry("ai.tops", "\ud83e\udde0", B("Hiệu năng AI theo hãng (TOPS)", "Vendor AI performance (TOPS)"), "TOPS · INT8", B("TOPS = nghìn tỷ phép tính mỗi giây ở độ chính xác INT8, số hãng công bố cho NPU / GPU / cả chip. Máy không tự báo con số này, nên lấy từ thông số hãng.", "TOPS = trillions of operations per second at INT8 precision, as published by the vendor for the NPU / GPU / whole chip. PCs do not report it, so it comes from vendor specs."), B("Như công suất ghi trên nhãn động cơ.", "Like the rated power on an engine plate."), "REF", B("CSDL thông số hãng (Intel ARK / AMD Product Specs); thiếu thì dữ liệu web CA05 (phỏng đoán).", "Vendor spec database (Intel ARK / AMD Product Specs); if missing, CA05 web data (estimate).")));
		Add(new HelpEntry("ai.copilot", "\ud83e\udde0", B("Yêu cầu phần cứng Copilot+ PC", "Copilot+ PC hardware requirements"), "NPU 40 TOPS · 16 GB · 256 GB", B("Microsoft yêu cầu Copilot+ PC có NPU từ 40 TOPS, RAM từ 16 GB và ổ từ 256 GB để chạy các tính năng AI trên máy (Recall, Studio Effects, Live Captions dịch...). Dòng này đối chiếu yêu cầu đó với số thật của máy.", "Microsoft requires a Copilot+ PC to have an NPU of 40 TOPS or more, 16 GB RAM or more and 256 GB storage or more for on-device AI features (Recall, Studio Effects, translated Live Captions...). This row compares those requirements with the PC's real figures."), B("Như đối chiếu giấy tờ xe với điều kiện đăng kiểm.", "Like checking a car's papers against inspection rules."), "CALC", B("RAM: tổng dung lượng các thanh (SMBIOS); ổ: tổng dung lượng ổ (Win32_DiskDrive); NPU: thiết bị PnP + số TOPS hãng.", "RAM: sum of module capacities (SMBIOS); storage: total drive size (Win32_DiskDrive); NPU: PnP device + vendor TOPS.")));
		Add(new HelpEntry("ai.npuarch", "\ud83e\udde0", B("Kiến trúc NPU", "NPU architecture"), "PCI VEN / DEV · NPU 3720 / 4 / 5 · XDNA / XDNA 2 · Hexagon", B("Thế hệ khối NPU nhận ra từ mã phần cứng PCI (VEN = hãng, DEV = mẫu thiết bị) - cùng mã mà driver của hãng dùng để nhận thiết bị. VD Intel DEV_7D1D = NPU 3720 của Core Ultra Series 1 (Meteor Lake), DEV_643E = NPU 4 của Lunar Lake; AMD DEV_1502 = XDNA (Ryzen 7040 / 8040), DEV_17F0 = XDNA 2 (Ryzen AI 300).", "The NPU generation recognised from its PCI hardware ID (VEN = vendor, DEV = device model) - the same ID the vendor driver uses to claim the device. E.g. Intel DEV_7D1D = NPU 3720 in Core Ultra Series 1 (Meteor Lake), DEV_643E = NPU 4 in Lunar Lake; AMD DEV_1502 = XDNA (Ryzen 7040 / 8040), DEV_17F0 = XDNA 2 (Ryzen AI 300)."), B("Như số khung của xe: nhìn mã là biết đời máy.", "Like a vehicle's chassis number: the code tells you the model generation."), "OS", B("Device Manager (PNPDeviceID) + DXCore HardwareID; bảng mã theo driver mã nguồn mở của Intel (ivpu) và AMD (amdxdna).", "Device Manager (PNPDeviceID) + DXCore HardwareID; ID table from Intel's (ivpu) and AMD's (amdxdna) open-source drivers.")));
		Add(new HelpEntry("ai.npudrv", "\ud83e\udde0", B("Driver NPU và mô hình driver", "NPU driver and driver model"), "MCDM · WDDM 3.x · DriverVersion", B("Phiên bản và ngày của driver NPU do hãng cung cấp. NPU dùng mô hình driver MCDM (Microsoft Compute Driver Model) - bản rút gọn chỉ-tính-toán của WDDM, số phiên bản đi theo WDDM (3.1, 3.2...). Windows chỉ giao việc AI cho NPU khi driver MCDM đã nạp.", "Version and date of the vendor's NPU driver. NPUs use the MCDM driver model (Microsoft Compute Driver Model) - a compute-only subset of WDDM whose version follows WDDM (3.1, 3.2...). Windows only hands AI work to the NPU once the MCDM driver is loaded."), B("Như giấy phép hành nghề của người phụ việc AI: có giấy thì Windows mới giao việc.", "Like the AI assistant's work permit: Windows only assigns work once it is in place."), "OS", B("Win32_PnPSignedDriver (phiên bản, ngày) + DXCore (DriverVersion, KmdModelVersion).", "Win32_PnPSignedDriver (version, date) + DXCore (DriverVersion, KmdModelVersion).")));
		Add(new HelpEntry("ai.npumem", "\ud83e\udde0", B("Bộ nhớ NPU dùng", "Memory used by the NPU"), "Shared / Dedicated System Memory", B("NPU tích hợp trong chip không có bộ nhớ riêng: nó đọc ghi mô hình AI trực tiếp trên RAM máy. \"Dùng chung\" là phần RAM tối đa Windows cho phép NPU dùng; \"Dành riêng\" là phần RAM giữ sẵn cho NPU lúc khởi động (thường 0).", "An NPU built into the chip has no memory of its own: it reads and writes AI models directly in system RAM. \"Shared\" is the maximum RAM Windows lets the NPU use; \"Dedicated\" is RAM reserved for the NPU at boot (usually 0)."), B("Như người phụ việc không có bàn riêng, dùng chung bàn lớn của cả nhóm.", "Like an assistant with no desk of their own, sharing the team's big table."), "OS", B("DXCore: SharedSystemMemory, DedicatedSystemMemory, DedicatedAdapterMemory.", "DXCore: SharedSystemMemory, DedicatedSystemMemory, DedicatedAdapterMemory.")));
		Add(new HelpEntry("ai.npucheck", "\ud83e\udde0", B("Kiểm tra tổng thể NPU", "NPU end-to-end check"), "PnP → Driver → DXCore → D3D12 → DirectML → PDH", B("Bài kiểm tra đi đúng con đường phần mềm AI trên Windows dùng để chạy trên NPU và thử từng mắt xích bằng lệnh thật: thiết bị không lỗi, driver hãng, DXCore thấy NPU, mở thiết bị DirectX 12 trên NPU (D3D12CreateDevice mức 1_0_GENERIC / 1_0_CORE), tạo hàng lệnh tính toán, mở DirectML trên NPU, đọc bộ đếm tải. Mắt xích bắt buộc hỏng thì phần mềm AI chạy bằng CPU / GPU thay cho NPU.", "The check follows the exact path Windows AI software uses to run on the NPU and tries each link with real calls: device without error, vendor driver, DXCore sees the NPU, open a DirectX 12 device on the NPU (D3D12CreateDevice at 1_0_GENERIC / 1_0_CORE), create a compute queue, open DirectML on the NPU, read the load counter. If a required link fails, AI software runs on the CPU / GPU instead of the NPU."), B("Như thử nổ máy, vào số, chạy thử một vòng chứ không chỉ nhìn xe.", "Like starting the engine, shifting gear and driving a lap rather than just looking at the car."), "LIVE", B("Lệnh thật trên máy: Win32_PnPEntity, DXCore, d3d12.dll, DirectML.dll, bộ đếm PDH GPU Engine. Không ghi gì vào máy.", "Real calls on this PC: Win32_PnPEntity, DXCore, d3d12.dll, DirectML.dll, PDH GPU Engine counters. Nothing is written to the PC.")));
		Add(new HelpEntry("ai.dmlver", "\ud83e\udde0", B("DirectML của Windows", "Windows DirectML"), "DirectML.dll · System32", B("Phiên bản thư viện DirectML Windows cài sẵn. NPU cần DirectML từ bản 1.13; phần lớn phần mềm AI (ONNX Runtime, Windows ML, ứng dụng của hãng) tự kèm bản DirectML mới hơn nên con số này chỉ để tham khảo.", "Version of the DirectML library shipped with Windows. NPUs need DirectML 1.13 or later; most AI software (ONNX Runtime, Windows ML, vendor apps) ships its own newer DirectML, so this figure is for reference."), B("Như phiên bản từ điển có sẵn trong máy; ứng dụng thường mang theo cuốn mới hơn.", "Like the dictionary edition built into the PC; apps often bring a newer one."), "OS", B("Thông tin phiên bản tệp System32\\DirectML.dll.", "File version of System32\\DirectML.dll.")));
		Add(new HelpEntry("ai.studio", "\ud83e\udde0", B("Windows Studio Effects", "Windows Studio Effects"), "Camera AI trên NPU", B("Gói hiệu ứng camera / micro chạy trên NPU do hãng máy cài kèm: làm mờ nền, giao tiếp bằng mắt, khung hình tự động, lọc giọng. Có thiết bị này nghĩa là NPU đang được Windows dùng hằng ngày.", "A camera / microphone effects package that runs on the NPU, installed by the PC maker: background blur, eye contact, automatic framing, voice focus. Its presence means Windows uses the NPU every day."), B("Như máy quay có sẵn bộ lọc đẹp, chạy bằng NPU nên CPU vẫn rảnh.", "Like a camera with built-in filters, powered by the NPU so the CPU stays free."), "OS", B("Win32_PnPEntity (thiết bị \"Windows Studio Effects\").", "Win32_PnPEntity (\"Windows Studio Effects\" device).")));
		Add(new HelpEntry("ram.spd", "⏱", B("Timing RAM theo chip SPD", "RAM timings from the SPD chip"), "CL · tRCD · tRP · tRAS · JEDEC", B("Mỗi thanh RAM có chip SPD ghi thời gian trễ tối thiểu (ns) và chu kỳ xung nhỏ nhất. Phần mềm đọc chip này qua SMBus rồi quy ra số chu kỳ theo thuật toán làm tròn của JEDEC: CL (độ trễ đọc), tRCD, tRP, tRAS. Đây là timing chuẩn JEDEC của thanh; timing đang chạy có thể khác nếu BIOS bật XMP / EXPO.", "Each RAM module has an SPD chip storing minimum latencies (ns) and the minimum clock period. The app reads it over SMBus and converts to clock cycles with the JEDEC rounding rule: CL (read latency), tRCD, tRP, tRAS. These are the module's JEDEC timings; running timings can differ if the BIOS enables XMP / EXPO."), B("Như thời gian phản hồi của thủ kho: tốc độ chạy (MT/s) là xe nhanh cỡ nào, timing là phải chờ bao nhiêu nhịp mới lấy được hàng.", "Like a storekeeper's response time: speed (MT/s) is how fast the van drives, timings are how many beats you wait for the goods."), "LIVE", B("Đọc trực tiếp chip SPD qua SMBus (LibreHardwareMonitor + RAMSPDToolkit, driver PawnIO). RAM hàn LPDDR không có SPD truy cập được.", "Read directly from the SPD chip over SMBus (LibreHardwareMonitor + RAMSPDToolkit, PawnIO driver). Soldered LPDDR has no accessible SPD.")));
		Add(new HelpEntry("gpu.boardvendor", "\ud83c\udfed", B("Hãng sản xuất card (Subsystem Vendor)", "Board manufacturer (Subsystem Vendor)"), "PCI SUBSYS", B("Mã PCI của card gồm hãng chip (VEN) và hãng làm bo mạch / máy (Subsystem Vendor, 4 số cuối của SUBSYS). Cùng một chip, mỗi hãng làm bo mạch, tản nhiệt và BIOS card riêng.", "A card's PCI ID holds the chip maker (VEN) and the board / system maker (Subsystem Vendor, last 4 digits of SUBSYS). For the same chip each maker builds its own board, cooler and card BIOS."), B("Như chiếc xe: động cơ của một hãng, khung xe và nội thất do hãng khác lắp ráp.", "Like a car: one maker's engine, another's body and interior."), "OS", B("Mã PnP Windows (Win32_VideoController.PNPDeviceID) + bảng PCI Subsystem Vendor ID.", "Windows PnP ID (Win32_VideoController.PNPDeviceID) + the PCI Subsystem Vendor ID list.")));
		Add(new HelpEntry("gpu.vbios", "\ud83d\udcbe", B("Phiên bản BIOS card đồ họa (VBIOS)", "Video BIOS version (VBIOS)"), "VBIOS", B("Phần mềm điều khiển nằm trong chip nhớ của card, đặt xung, điện áp, quạt và giới hạn công suất.", "Firmware on the card's flash chip that sets clocks, voltages, fans and power limits."), B("Như \"bộ não khởi động\" riêng của card, chạy trước cả driver.", "Like the card's own \"boot brain\", running before the driver."), "OS", B("NVIDIA: NVML / nvidia-smi; card khác: registry driver Windows (HardwareInformation.BiosString).", "NVIDIA: NVML / nvidia-smi; other cards: Windows driver registry (HardwareInformation.BiosString).")));
		SetHint("pwr.wear", "Pin đã mất bao nhiêu phần trăm sức chứa so với lúc mới. VD 20 % nghĩa là pin giờ chỉ còn giữ được khoảng 80 % lượng điện như hồi mới mua.", "How much capacity the battery has lost since new. E.g. 20 % means it now holds about 80 % of its original charge.");
		SetHint("pwr.fullcap", "Lượng điện pin chứa được khi sạc đầy hiện nay, so với con số thiết kế lúc xuất xưởng. Hai số càng gần nhau thì pin càng giống mới.", "How much energy the battery holds when full today, compared with its factory design value. The closer the two, the more like new.");
		SetHint("pwr.cycles", "Số lần pin đã được dùng hết một vòng sạc - xả (cộng dồn). VD xả 50 % hai lần tính là 1 chu kỳ.", "How many full charge-discharge rounds the battery has done (added up). E.g. two 50 % drains count as one cycle.");
		SetHint("pwr.adapter", "Sức cấp điện tối đa của củ sạc đang cắm (W).", "The maximum power the plugged-in charger can supply (W).");
		SetHint("pwr.turboboost", "Trạng thái bật hoặc tắt ép xung Turbo Boost của CPU khi máy rút sạc chạy bằng pin.", "Whether CPU Turbo Boost is enabled or disabled when running on battery power.");
		SetHint("pwr.energysaver", "Mốc phần trăm pin mà tại đó Windows tự động bật chế độ Tiết kiệm pin.", "The battery percentage at which Windows automatically turns on Energy Saver.");
		SetHint("pwr.lowbatprotect", "Mốc phần trăm pin máy sẽ hiện thông báo nhắc cắm sạc (25%) và mốc tự động lưu dữ liệu tắt máy an toàn (20%).", "The battery percentages at which the PC warns you to plug in (25%) and safely saves your work and hibernates (20%).");
		SetHint("pwr.eta", "Thời gian ước tính đến khi sạc đầy / hết pin nếu máy cứ dùng như lúc này.", "Estimated time until full / empty if the PC keeps being used like right now.");
		SetHint("disp.nits", "Mức sáng lớn nhất màn hình có thể đạt. Số càng lớn, màn hình càng dễ nhìn ở chỗ nhiều ánh sáng.", "The brightest the screen can get. A bigger number is easier to see in bright places.");
		SetHint("disp.panel", "Loại công nghệ của tấm màn hình - ảnh hưởng màu sắc và góc nhìn.", "The screen panel technology - it affects colours and viewing angles.");
		SetHint("disp.gamut", "Màn hình hiển thị được bao nhiêu phần của một bảng màu chuẩn. % càng cao, màu càng đầy đủ, tươi và đúng.", "How much of a standard colour range the screen can show. A higher % means fuller, richer and more accurate colours.");
		SetHint("disp.refresh", "Số lần màn hình vẽ lại hình mỗi giây. Số càng cao, chuyển động (cuộn trang, chơi game) càng mượt.", "How many times per second the screen redraws. Higher means smoother motion (scrolling, gaming).");
		SetHint("disp.depth", "Số mức sắc độ cho mỗi màu. 8 bit ≈ 16,7 triệu màu, 10 bit ≈ 1 tỷ màu.", "Shades per colour channel. 8-bit ≈ 16.7 million colours, 10-bit ≈ 1 billion.");
		SetHint("sto.capacity", "Dung lượng ổ. Windows hiện số nhỏ hơn hãng ghi vì cách tính khác nhau (1 TB hãng ≈ 931 GB trên Windows) - không bị thiếu.", "Drive size. Windows shows less than the box because it counts differently (1 TB ≈ 931 GB in Windows) - nothing is missing.");
		SetHint("sto.health", "Kết luận chung của chính ổ cứng về tình trạng của nó, cùng % còn lại.", "The drive's own overall verdict on its condition, with the remaining %.");
		SetHint("sto.wear", "Phần trăm độ bền ghi đã dùng hết. 0 % là mới tinh, càng cao là ổ đã ghi càng nhiều.", "Percentage of write endurance used. 0 % is brand new; higher means more data has been written.");
		SetHint("sto.temp", "Nhiệt độ hiện tại của ổ cứng do chính ổ đo.", "The drive's current temperature, measured by the drive itself.");
		SetHint("sto.poh", "Tổng số giờ ổ đã được bật từ lúc xuất xưởng - cho biết ổ đã dùng nhiều hay ít.", "Total hours the drive has been on since manufacture - shows how much it has been used.");
		SetHint("sto.tbw", "Số trước: tổng dữ liệu đã ĐỌC; số sau: tổng dữ liệu đã GHI từ lúc xuất xưởng. Chỉ số ghi liên quan độ bền.", "First: total data READ; second: total data WRITTEN since manufacture. Only the written figure relates to endurance.");
		SetHint("sto.link", "Số trước: chuẩn kết nối ổ đang chạy; số sau: chuẩn cao nhất ổ hỗ trợ. Hai số giống nhau là ổ đang chạy hết tốc độ cho phép.", "First: the link the drive is running at; second: the best it supports. Equal means it runs at full allowed speed.");
		SetHint("sto.form", "Kích thước vật lý của ổ - cần biết khi mua ổ thay thế cho vừa máy.", "The drive's physical size - needed when buying a replacement that fits.");
		SetHint("ram.bus", "Tốc độ RAM đang chạy (MT/s). Số càng cao, dữ liệu qua lại giữa RAM và CPU càng nhanh.", "The speed the RAM is running at (MT/s). Higher means data moves between RAM and CPU faster.");
		SetHint("ram.channel", "Số đường dữ liệu RAM đang dùng. 2 kênh (Dual-channel) gấp đôi băng thông tối đa của 1 kênh - rõ nhất khi chơi game bằng card tích hợp.", "How many RAM data paths are in use. Two channels (dual) double the peak bandwidth of one - most noticeable when gaming on integrated graphics.");
		SetHint("ram.slots", "Máy có bao nhiêu khe cắm RAM và đang dùng mấy khe - còn khe trống thì gắn thêm được.", "How many RAM slots the PC has and how many are used - a free slot means you can add RAM.");
		SetHint("ram.usable", "Lượng RAM Windows thực sự dùng được (một phần được giữ lại cho card đồ họa / phần cứng).", "How much RAM Windows can actually use (part is reserved for graphics / hardware).");
		SetHint("ram.upgrade", "Cho biết RAM là thanh cắm rời (thay được) hay hàn chết trên bo mạch (không thay được).", "Tells whether the RAM is a removable stick (replaceable) or soldered to the board (not replaceable).");
		SetHint("ram.spd", "Độ trễ của thanh RAM, đọc từ chip trên thanh. Số CL nhỏ hơn ở cùng tốc độ là RAM phản hồi nhanh hơn.", "The RAM's latencies, read from the chip on the stick. A smaller CL at the same speed means a quicker response.");
		SetHint("gpu.vram", "Bộ nhớ riêng của card đồ họa. Càng nhiều, càng chạy được game / đồ họa ở mức chi tiết cao.", "The graphics card's own memory. More lets games / graphics run at higher detail.");
		SetHint("gpu.kind", "Card rời là card đồ họa riêng, mạnh; card tích hợp nằm chung trong CPU, tiết kiệm điện.", "A discrete card is a separate, powerful graphics chip; integrated graphics sit inside the CPU and save power.");
		SetHint("gpu.clock", "Tốc độ chạy của chip đồ họa (MHz) - Boost là mức cao nhất khi chạy nặng.", "How fast the graphics chip runs (MHz) - Boost is the top speed under load.");
		SetHint("os.secureboot", "Lớp bảo vệ khi bật máy, chặn phần mềm độc hại chạy trước Windows. 'Đang bật' là đang được bảo vệ.", "Start-up protection that blocks malware from running before Windows. 'On' means protected.");
		SetHint("os.tpm", "Con chip bảo mật trong máy. Windows 11 cần chip này phiên bản 2.0.", "The security chip in the PC. Windows 11 needs version 2.0.");
		SetHint("os.activation", "Windows đã có bản quyền hợp lệ hay chưa.", "Whether Windows has a valid licence.");
		SetHint("os.bitlocker", "Ổ cứng có đang được mã hóa (khóa dữ liệu) hay không. Nếu đang bật, cần giữ mã khôi phục.", "Whether the drive is encrypted (data locked). If on, keep the recovery key safe.");
		SetHint("net.wifistd", "Thế hệ Wi-Fi đang kết nối. Số càng mới (Wi-Fi 6, 7) càng nhanh và ổn định.", "The Wi-Fi generation in use. Newer (Wi-Fi 6, 7) is faster and steadier.");
		SetHint("net.signal", "Độ mạnh sóng Wi-Fi máy nhận được (%). Càng cao, mạng càng ổn định.", "How strong the Wi-Fi signal is (%). Higher means a steadier connection.");
		SetHint("net.linkrate", "Tốc độ kết nối giữa máy và cục phát Wi-Fi - không phải tốc độ internet thật.", "The speed between the PC and the Wi-Fi router - not your real internet speed.");
		SetHint("ai.npu", "Máy có bộ xử lý AI riêng (NPU) hay không và nó có đang hoạt động không.", "Whether the PC has a dedicated AI processor (NPU) and whether it is working.");
		SetHint("ai.npuarch", "Đời NPU nhận ra từ mã phần cứng - cho biết NPU thuộc dòng chip nào.", "The NPU generation recognised from its hardware ID - tells you which chip family it belongs to.");
		SetHint("ai.npudrv", "Driver của hãng cho NPU; có driver thì Windows mới giao việc AI cho NPU.", "The vendor's NPU driver; Windows only hands AI work to the NPU once it is installed.");
		SetHint("ai.npumem", "NPU dùng chung RAM của máy, không có bộ nhớ riêng.", "The NPU shares the PC's RAM and has no memory of its own.");
		SetHint("ai.npucheck", "Bấm để thử NPU từ đầu đến cuối bằng lệnh thật, xem phần mềm AI có dùng được NPU không.", "Click to try the NPU end to end with real calls and see whether AI software can use it.");
		SetHint("ai.dmlver", "Bản DirectML có sẵn trong Windows; phần mềm AI thường kèm bản mới hơn.", "The DirectML version built into Windows; AI apps usually bring a newer one.");
		SetHint("ai.studio", "Hiệu ứng camera / micro AI chạy trên NPU (làm mờ nền, giao tiếp bằng mắt...).", "AI camera / mic effects running on the NPU (background blur, eye contact...).");
		SetHint("cpu.name", "Tên đầy đủ của bộ xử lý và đời kiến trúc - dùng để tra đúng thông số của hãng.", "The processor's full name and architecture generation - used to look up the exact vendor specs.");
		SetHint("cpu.cores", "Nhân là số \"người làm việc\" thật; luồng là số việc CPU nhận cùng lúc. Nhiều nhân / luồng thì làm nhiều việc song song tốt hơn.", "Cores are the real \"workers\"; threads are how many jobs the CPU takes at once. More of both handles parallel work better.");
		SetHint("cpu.clock", "Base là tốc độ CPU luôn giữ được; Turbo là tốc độ cao nhất khi cần và máy còn mát.", "Base is the speed the CPU can always hold; Turbo is the top speed when needed and the PC is cool enough.");
		SetHint("cpu.cache", "Bộ nhớ siêu nhanh nằm ngay trong CPU, giữ dữ liệu hay dùng để khỏi phải chờ RAM.", "Ultra-fast memory inside the CPU that keeps frequently used data so it does not wait for RAM.");
		SetHint("cpu.power", "Mức điện CPU được thiết kế để tiêu thụ (W). Số lớn hơn thường mạnh hơn nhưng nóng và tốn pin hơn.", "How much power the CPU is designed to draw (W). Higher usually means faster but hotter and harder on the battery.");
		SetHint("cpu.process", "Kích thước công nghệ chế tạo chip (nm). Số nhỏ hơn thường mát và tiết kiệm điện hơn.", "The chip manufacturing process size (nm). Smaller usually means cooler and more efficient.");
		SetHint("cpu.isa", "Các bộ lệnh đặc biệt CPU hiểu - phần mềm (chỉnh video, máy ảo, AI) dùng chúng để chạy nhanh hơn.", "Special instruction sets the CPU understands - software (video editing, virtual machines, AI) uses them to run faster.");
		SetHint("cpu.tjmax", "Nhiệt độ cao nhất CPU được phép chạy; chạm mốc này CPU tự giảm tốc để bảo vệ.", "The highest temperature the CPU may run at; at this point it slows itself down for protection.");
		SetHint("cpu.security", "Tính năng phần cứng chặn mã độc chạy trong vùng nhớ chỉ dành cho dữ liệu.", "A hardware feature that stops malicious code from running in memory meant only for data.");
		SetHint("cpu.socket", "Kiểu chân / đế gắn CPU lên bo mạch. Laptop thường là loại hàn (BGA), không thay được.", "The pin / mount type that attaches the CPU to the board. Laptops usually use soldered BGA, which cannot be swapped.");
		SetHint("cpu.cpuid", "Mã nhận diện bên trong chip (Family / Model / Stepping) - kỹ thuật viên dùng để biết chính xác đời và bản sửa của CPU.", "The chip's internal ID (Family / Model / Stepping) - technicians use it to know the exact generation and revision.");
		SetHint("cpu.temp", "Nhiệt độ CPU lúc này. Khi chạy nặng tăng lên là chuyện tự nhiên; chạm TjMax thì CPU tự giảm tốc.", "The CPU temperature right now. It naturally rises under load; at TjMax the CPU slows itself down.");
		SetHint("stress.clock", "Tốc độ CPU cao nhất đo được trong lúc chạy tải nặng - cho biết CPU giữ xung tốt đến đâu.", "The highest CPU speed measured under heavy load - shows how well the CPU holds its clock.");
		SetHint("stress.power", "Điện năng cả gói CPU đang tiêu thụ (W) trong lúc chạy tải.", "How much power the whole CPU package is drawing (W) during the load.");
		SetHint("gpu.temp", "Nhiệt độ chip đồ họa lúc này, do chính card đo.", "The graphics chip temperature right now, measured by the card itself.");
		SetHint("ram.part", "Mã linh kiện của thanh RAM - dùng để tra đúng thông số hoặc mua thêm thanh giống hệt.", "The RAM stick's part number - used to look up its exact specs or buy an identical stick.");
		SetHint("sto.realloc", "Số vùng hỏng ổ đã tự thay bằng vùng dự phòng. Ổ khỏe thường là 0.", "How many bad areas the drive has swapped for spare ones. 0 on a healthy drive.");
		SetHint("sto.pending", "Số vùng ổ đọc không ổn định, đang chờ kiểm tra lại. Số khác 0 cần theo dõi và sao lưu dữ liệu.", "Unstable areas waiting to be rechecked. Anything above 0 should be watched and data backed up.");
		SetHint("sto.uncorrect", "Số vùng ổ không đọc / sửa được dữ liệu. Số khác 0 là dấu hiệu nên sao lưu ngay.", "Areas whose data could not be read or fixed. Anything above 0 is a sign to back up now.");
		SetHint("sto.mediaerr", "Số lần ổ NVMe gặp lỗi toàn vẹn dữ liệu không tự sửa được.", "How many times the NVMe drive hit data-integrity errors it could not fix itself.");
		SetHint("sto.spare", "Phần trăm vùng dự phòng còn lại để thay vùng hỏng. 100 % là còn nguyên.", "The percentage of spare area left for replacing worn blocks. 100 % means untouched.");
		SetHint("sto.critical", "Cờ cảnh báo nghiêm trọng do chính ổ NVMe bật (nhiệt, dự phòng, chỉ đọc...). 0 là không có cảnh báo.", "A critical warning flag set by the NVMe drive itself (heat, spare, read-only...). 0 means no warning.");
		SetHint("bt.eta", "Thời gian ước tính đến khi pin chạm mốc dừng của bài test, tính theo tốc độ xả hiện tại.", "Estimated time until the battery reaches the test's stop level, at the current drain rate.");
		SetHint("os.licchannel", "Kiểu bản quyền Windows: OEM (theo máy), Retail (mua lẻ, chuyển máy được) hay Volume (doanh nghiệp).", "The Windows licence type: OEM (tied to the PC), Retail (bought separately, transferable) or Volume (business).");
		SetHint("per.fan", "Tốc độ quạt tản nhiệt (vòng / phút). Máy nóng lên thì quạt tự quay nhanh hơn.", "The cooling fan speed (RPM). It spins faster on its own when the PC heats up.");
		SetHint("ai.npuload", "Phần trăm thời gian NPU đang bận - cùng con số cột NPU trong Task Manager.", "How busy the NPU is (%) - the same figure as Task Manager's NPU column.");
		SetHint("ai.directml", "Danh sách chip (GPU / NPU) mà phần mềm AI trên Windows dùng được.", "The chips (GPU / NPU) that Windows AI software can use.");
		SetHint("ai.cpuisa", "Lệnh đặc biệt giúp CPU tự tính AI nhanh hơn khi không có NPU / GPU.", "Special instructions that help the CPU run AI faster on its own when there is no NPU / GPU.");
		SetHint("ai.tops", "Sức tính AI hãng công bố (nghìn tỷ phép tính / giây). Copilot+ PC cần NPU từ 40 TOPS.", "The vendor's rated AI power (trillions of operations / second). Copilot+ PCs need an NPU of 40 TOPS.");
		SetHint("gpu.boardvendor", "Hãng làm ra tấm card / bo mạch (có thể khác hãng làm chip đồ họa).", "The company that built the card / board (may differ from the graphics chip maker).");
		SetHint("gpu.vbios", "Phiên bản phần mềm gốc nạp trong card đồ họa - dùng khi tra lỗi hoặc cập nhật card.", "The firmware version stored in the graphics card - used when troubleshooting or updating the card.");
		SetHint("ai.copilot", "So máy với điều kiện Microsoft đặt ra để chạy các tính năng AI mới của Windows (Copilot+).", "Compares the PC with Microsoft's requirements for new Windows AI features (Copilot+).");
		SetStrength("cpu.cores", (string f, string v) =>
		{
			double num = FirstNum(v);
			if (Has(f, "P-core"))
			{
				if (double.IsNaN(num))
				{
					return (HelpVerdict)null;
				}
				if (num >= 8.0)
				{
					return S("Rất mạnh", "Very strong", $"{num:0} nhân hiệu năng cao: đa nhiệm, dựng phim, biên dịch, render rất nhanh.", $"{num:0} performance cores: very fast multitasking, video editing, compiling and rendering.");
				}
				if (num >= 6.0)
				{
					return S("Mạnh", "Strong", $"{num:0} nhân hiệu năng cao: chạy mượt game và phần mềm nặng.", $"{num:0} performance cores: smooth for games and heavy software.");
				}
				if (num >= 4.0)
				{
					return S("Khá", "Good", $"{num:0} nhân hiệu năng cao: đáp ứng tốt học tập, văn phòng, đồ họa vừa.", $"{num:0} performance cores: handles study, office and moderate graphics well.");
				}
				return S("Gọn nhẹ", "Efficient", "Thiết kế gọn, mát và tiết kiệm điện cho công việc hằng ngày.", "A compact, cool and efficient design for everyday work.");
			}
			if (Has(f, "E-core") && !double.IsNaN(num) && num > 0.0)
			{
				return S("Tiết kiệm điện", "Efficient", $"{num:0} nhân tiết kiệm điện gánh việc chạy nền: máy mượt hơn và pin bền hơn.", $"{num:0} efficiency cores handle background work: smoother system and longer battery life.");
			}
			if (Has(f, "Siêu phân luồng"))
			{
				if (!Has(v, "^\\s*Có|^\\s*Yes"))
				{
					return (HelpVerdict)null;
				}
				return S("Đa luồng", "Multi-threaded", "Mỗi nhân chạy 2 luồng: đa nhiệm và render nhanh hơn ở tác vụ chia nhỏ được.", "Each core runs 2 threads: faster multitasking and rendering for work that can be split.");
			}
			if (Has(f, "luồng") && !double.IsNaN(num))
			{
				if (num > 24.0)
				{
					return S("Rất mạnh", "Very strong", $"{num:0} luồng: mức workstation, render / mô phỏng / máy ảo quy mô lớn.", $"{num:0} threads: workstation class for rendering, simulation and many VMs.");
				}
				if (num > 16.0)
				{
					return S("Mạnh", "Strong", $"{num:0} luồng: dựng video, render 3D, biên dịch code và nhiều máy ảo đều nhanh.", $"{num:0} threads: fast video editing, 3D rendering, compiling and VMs.");
				}
				if (num > 8.0)
				{
					return S("Khá - tốt", "Good", $"{num:0} luồng: đa nhiệm mượt, chơi game, dựng video cơ bản.", $"{num:0} threads: smooth multitasking, gaming and basic video editing.");
				}
				if (num > 4.0)
				{
					return S("Phổ thông", "Mainstream", $"{num:0} luồng: văn phòng, học tập, đa nhiệm vừa phải thoải mái.", $"{num:0} threads: comfortable for office, study and moderate multitasking.");
				}
				return S("Gọn nhẹ", "Compact", $"{num:0} luồng: đáp ứng văn phòng nhẹ, xem phim, học online.", $"{num:0} threads: handles light office work, movies and online classes.");
			}
			if (Has(f, "^(Số nhân|Số lõi|Tổng số lõi)") && !double.IsNaN(num))
			{
				if (num > 12.0)
				{
					return S("Rất mạnh", "Very strong", $"{num:0} nhân: mức rất cao, xử lý song song cực lớn.", $"{num:0} cores: very high parallel processing power.");
				}
				if (num > 8.0)
				{
					return S("Mạnh", "Strong", $"{num:0} nhân: dựng video, render 3D, biên dịch code đều nhanh.", $"{num:0} cores: fast video editing, 3D rendering and compiling.");
				}
				if (num > 4.0)
				{
					return S("Khá - tốt", "Good", $"{num:0} nhân: đa nhiệm mượt, chơi game tốt.", $"{num:0} cores: smooth multitasking and good gaming.");
				}
				if (num > 2.0)
				{
					return S("Phổ thông", "Mainstream", $"{num:0} nhân: văn phòng, học tập thoải mái.", $"{num:0} cores: comfortable for office and study.");
				}
				return S("Gọn nhẹ", "Compact", $"{num:0} nhân: gọn, mát, tiết kiệm điện.", $"{num:0} cores: compact, cool and efficient.");
			}
			return (Has(f, "Kiểu nhân") && Has(v, "P-core|lai|hybrid")) ? S("Kiến trúc lai", "Hybrid", "Kết hợp nhân hiệu năng cao và nhân tiết kiệm điện: vừa mạnh vừa mát.", "Combines performance and efficiency cores: strong yet cool.") : null;
		});
		SetStrength("cpu.clock", (string f, string v) =>
		{
			if (!Has(f, "tối đa|Turbo|Max"))
			{
				return (HelpVerdict)null;
			}
			double num = Ghz(v);
			if (double.IsNaN(num))
			{
				return (HelpVerdict)null;
			}
			if (num >= 5.0)
			{
				return S("Rất nhanh", "Very fast", $"Xung tối đa {num:0.0#} GHz: thuộc nhóm CPU có xung cao nhất hiện nay.", $"{num:0.0#} GHz max clock: among the highest-clocked CPUs today.");
			}
			if (num >= 4.0)
			{
				return S("Nhanh", "Fast", $"Xung tối đa {num:0.0#} GHz: phản hồi nhanh, mở ứng dụng và chơi game tốt.", $"{num:0.0#} GHz max clock: snappy response, good for apps and games.");
			}
			return (num >= 3.0) ? S("Khá", "Good", $"Xung tối đa {num:0.0#} GHz: đáp ứng tốt công việc hằng ngày.", $"{num:0.0#} GHz max clock: handles everyday work well.") : S("Tiết kiệm điện", "Efficient", $"Xung tối đa {num:0.0#} GHz: chip thiên về mát và bền pin.", $"{num:0.0#} GHz max clock: tuned for cool running and battery life.");
		});
		SetStrength("gpu.kind", (string f, string v) => (!Has(v, "rời|discrete|dedicated|RTX|GTX|Radeon RX|Arc A")) ? S("Tiết kiệm điện", "Efficient", "Đồ họa tích hợp: mát, tiết kiệm pin, xem phim 4K và làm việc văn phòng mượt.", "Integrated graphics: cool, battery-friendly, smooth 4K video and office work.") : S("Card rời", "Discrete GPU", "Có card đồ họa rời: mạnh cho game, đồ họa 3D, dựng phim và AI.", "Has a discrete graphics card: strong for games, 3D, video editing and AI."));
		SetStrength("gpu.vram", (string f, string v) =>
		{
			if (Has(v, "dùng chung|shared"))
			{
				return (HelpVerdict)null;
			}
			double num = Gb(v);
			if (double.IsNaN(num) || num <= 0.0)
			{
				return (HelpVerdict)null;
			}
			if (num >= 12.0)
			{
				return S("Rất mạnh", "Very strong", $"{num:0.#} GB VRAM: thoải mái game 2K / 4K, dựng 3D và chạy mô hình AI lớn.", $"{num:0.#} GB VRAM: ample for 1440p / 4K games, 3D and large AI models.");
			}
			if (num >= 8.0)
			{
				return S("Mạnh", "Strong", $"{num:0.#} GB VRAM: chơi tốt game mới ở Full HD / 2K, đồ họa và AI.", $"{num:0.#} GB VRAM: great for new games at 1080p / 1440p, graphics and AI.");
			}
			return (num >= 4.0) ? S("Khá", "Good", $"{num:0.#} GB VRAM: chơi game Full HD và đồ họa phổ thông tốt.", $"{num:0.#} GB VRAM: good for 1080p gaming and mainstream graphics.") : S("Gọn nhẹ", "Compact", $"{num:0.#} GB VRAM: mượt cho văn phòng, video và game nhẹ.", $"{num:0.#} GB VRAM: smooth for office, video and light games.");
		});
		SetStrength("ram.usable", (string f, string v) =>
		{
			double num = Gb(v);
			if (double.IsNaN(num) || num <= 0.0)
			{
				return (HelpVerdict)null;
			}
			if (num >= 31.0)
			{
				return S("Rất dư dả", "Plentiful", "Dung lượng RAM rất lớn: mở hàng chục ứng dụng, máy ảo, dựng phim thoải mái.", "Very large RAM: dozens of apps, virtual machines and video editing with ease.");
			}
			if (num >= 15.0)
			{
				return S("Mạnh", "Strong", "Dung lượng RAM lớn: đa nhiệm mượt, chơi game và đồ họa tốt.", "Large RAM: smooth multitasking, gaming and graphics.");
			}
			return (num >= 7.0) ? S("Đủ dùng tốt", "Comfortable", "Dung lượng RAM đáp ứng tốt văn phòng, học tập, lướt web nhiều tab.", "Enough RAM for office, study and many browser tabs.") : S("Gọn nhẹ", "Compact", "Dung lượng RAM gọn, phù hợp tác vụ cơ bản.", "Compact RAM, suited to basic tasks.");
		});
		SetStrength("ram.bus", (string f, string v) =>
		{
			double num = FirstNum(v);
			if (double.IsNaN(num) || num < 400.0)
			{
				return (HelpVerdict)null;
			}
			if (num >= 5600.0)
			{
				return S("Rất nhanh", "Very fast", $"{num:0} MT/s: thuộc nhóm RAM nhanh nhất hiện nay.", $"{num:0} MT/s: among the fastest RAM today.");
			}
			if (num >= 4800.0)
			{
				return S("Nhanh", "Fast", $"{num:0} MT/s: băng thông cao, có lợi cho GPU tích hợp và game.", $"{num:0} MT/s: high bandwidth, good for integrated graphics and games.");
			}
			return (num >= 3200.0) ? S("Khá", "Good", $"{num:0} MT/s: tốc độ tốt cho đa số công việc.", $"{num:0} MT/s: good speed for most work.") : S("Ổn định", "Solid", $"{num:0} MT/s: chạy ổn định cho công việc hằng ngày.", $"{num:0} MT/s: steady for everyday work.");
		});
		SetStrength("ram.channel", (string f, string v) =>
		{
			double num = FirstNum(v);
			return (double.IsNaN(num) || !(num >= 2.0)) ? null : S("Dual-channel", "Dual-channel", "RAM chạy nhiều kênh: băng thông gấp đôi, GPU tích hợp và game được lợi rõ.", "RAM on multiple channels: double bandwidth, a clear boost for integrated graphics and games.");
		});
		SetStrength("sto.link", (string f, string v) =>
		{
			string s = (v ?? "").Split('|')[0];
			if (Has(s, "PCIe\\s*5"))
			{
				return S("Rất nhanh", "Very fast", "Chuẩn PCIe 5.0: thế hệ SSD nhanh nhất hiện nay.", "PCIe 5.0: the fastest SSD generation today.");
			}
			if (Has(s, "PCIe\\s*4"))
			{
				return S("Rất nhanh", "Very fast", "Chuẩn PCIe 4.0: mở máy, mở ứng dụng và chép file rất nhanh.", "PCIe 4.0: very fast boot, app launch and file copy.");
			}
			if (Has(s, "PCIe\\s*3"))
			{
				return S("Nhanh", "Fast", "Chuẩn PCIe 3.0: nhanh hơn nhiều lần ổ SATA, máy phản hồi tốt.", "PCIe 3.0: several times faster than SATA, responsive system.");
			}
			return Has(s, "SATA") ? S("Ổn định", "Solid", "Chuẩn SATA: bền bỉ, ổn định cho công việc hằng ngày.", "SATA: dependable and steady for everyday work.") : null;
		});
		SetStrength("sto.capacity", (string f, string v) =>
		{
			double num = Gb(v);
			if (double.IsNaN(num) || num <= 0.0)
			{
				return (HelpVerdict)null;
			}
			if (num >= 1000.0)
			{
				return S("Rộng rãi", "Spacious", "Dung lượng lớn: thoải mái lưu game, phim, dự án.", "Large capacity: plenty of room for games, videos and projects.");
			}
			if (num >= 500.0)
			{
				return S("Thoải mái", "Comfortable", "Dung lượng thoải mái cho phần mềm và tài liệu.", "Comfortable capacity for software and documents.");
			}
			return (num >= 240.0) ? S("Đủ dùng", "Sufficient", "Dung lượng đủ cho hệ điều hành, phần mềm văn phòng và học tập.", "Enough room for the OS, office and study software.") : S("Gọn nhẹ", "Compact", "Dung lượng gọn, phù hợp tác vụ cơ bản.", "Compact capacity, suited to basic tasks.");
		});
		Add(new HelpEntry("cpu.vid", "⚡", B("Điện áp CPU: VID và Vcore", "CPU voltage: VID and Vcore"), "VID · Vcore · V", B("VID là điện áp CPU YÊU CẦU bộ nguồn bo mạch cấp cho từng nhân theo xung đang chạy; Vcore là điện áp bộ nguồn THỰC SỰ cấp, đo bởi chip giám sát trên bo mạch. Xung cao thì điện áp cao hơn; nhàn rỗi điện áp giảm để tiết kiệm điện.", "VID is the voltage the CPU REQUESTS from the board's power stage for each core at its current clock; Vcore is the voltage ACTUALLY delivered, measured by the board's monitoring chip. Higher clocks need more voltage; at idle it drops to save power."), B("Như lượng xăng xe xin bơm (VID) và lượng xăng thật sự được bơm (Vcore).", "Like the fuel a car asks for (VID) and the fuel actually pumped (Vcore)."), "LIVE", B("Thanh ghi MSR của CPU (VID) và chip Super I/O / EC (Vcore) qua LibreHardwareMonitor.", "CPU MSR registers (VID) and the Super I/O / EC chip (Vcore) via LibreHardwareMonitor.")));
		Add(new HelpEntry("stress.gpufps", "\ud83c\udfae", B("Khung tải GPU mỗi giây", "GPU load frames per second"), "khung/s · ms/khung", B("Mỗi \"khung\" là một lượt GPU chạy xong bài tính nặng (524.288 luồng shader). Số khung mỗi giây cho biết card đang làm được bao nhiêu việc; khi card nóng hoặc chạm giới hạn điện, số này giảm xuống. Thời gian mỗi khung tăng là dấu hiệu card đang tự hạ xung.", "Each \"frame\" is one completed heavy GPU workload (524,288 shader threads). Frames per second show how much work the card gets done; it drops when the card gets hot or hits its power limit. Rising frame time means the card is clocking itself down."), B("Như số vòng chạy được mỗi phút của vận động viên: mệt (nóng) thì số vòng giảm.", "Like laps per minute for a runner: when tired (hot), the laps drop."), "LIVE", B("Đo trực tiếp thời gian GPU hoàn tất từng lô việc (bộ đếm D3D11 Query) trong lúc Stress Test.", "Measured directly from when the GPU finishes each batch (D3D11 queries) during the stress test.")));
		Add(new HelpEntry("gen.sum", "\ud83d\udd39", B("Thông tin tổng quan của máy", "Machine overview"), "", B("Dòng tóm tắt một phần cứng / phần mềm chính của máy, gom từ các trang chi tiết để xem nhanh.", "A summary line for one main part of the PC, gathered from the detail pages for a quick look."), B("Như trang đầu của sổ khám bệnh: ghi các thông tin chính.", "Like the first page of a medical record: the key facts."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.dmi", "\ud83d\udd39", B("Thông tin BIOS / nhận dạng máy", "BIOS / machine identity"), "", B("Thông tin hãng máy ghi sẵn trong chip BIOS (bảng SMBIOS): tên máy, số serial, phiên bản BIOS... dùng để nhận dạng đúng máy và tra bảo hành, driver.", "Data the maker stores in the BIOS chip (SMBIOS tables): model, serial, BIOS version... used to identify the PC and look up warranty and drivers."), B("Như giấy khai sinh của máy.", "Like the PC's birth certificate."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.mb", "\ud83d\udd39", B("Thông tin bo mạch chủ", "Mainboard information"), "", B("Thông tin của tấm mạch chính nối mọi linh kiện với nhau (hãng, mẫu, chipset, BIOS).", "Information about the main board that connects every part (maker, model, chipset, BIOS)."), B("Như khung xương của máy: mọi linh kiện đều gắn lên đó.", "Like the PC's skeleton: every part attaches to it."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.pwr", "\ud83d\udd39", B("Thông tin pin và nguồn điện", "Battery and power"), "", B("Thông tin pin (dung lượng, mức sạc, độ chai) và cách máy đang dùng điện, do firmware pin và Windows báo.", "Battery details (capacity, charge, wear) and how the PC is using power, reported by the battery firmware and Windows."), B("Như đồng hồ xăng và tình trạng bình xăng của xe.", "Like a car's fuel gauge and tank condition."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.cpu", "\ud83d\udd39", B("Thông tin bộ xử lý (CPU)", "Processor (CPU) information"), "", B("Thông số của bộ xử lý - “bộ não” làm mọi phép tính của máy.", "A specification of the processor - the “brain” that does all the PC's calculations."), B("Như bộ não của máy tính.", "Like the computer's brain."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.ai", "\ud83d\udd39", B("Thông tin tăng tốc AI", "AI acceleration"), "", B("Thông tin về phần cứng giúp máy chạy tính năng trí tuệ nhân tạo (AI) nhanh và tiết kiệm điện.", "Information about the hardware that runs AI features fast and efficiently."), B("Như người phụ việc chuyên làm phép tính AI.", "Like an assistant who specialises in AI maths."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.gpu", "\ud83d\udd39", B("Thông tin card đồ họa", "Graphics card information"), "", B("Thông số của chip lo phần hình ảnh: hiển thị màn hình, chơi game, dựng video, chạy AI.", "A specification of the chip that handles images: the display, games, video editing, AI."), B("Như họa sĩ vẽ mọi thứ bạn thấy trên màn hình.", "Like the painter who draws everything you see on screen."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.ram", "\ud83d\udd39", B("Thông tin bộ nhớ RAM", "Memory (RAM) information"), "", B("Thông số của bộ nhớ tạm - nơi máy để các ứng dụng đang mở. RAM nhiều và nhanh thì mở nhiều ứng dụng cùng lúc mượt hơn.", "A specification of the working memory where open apps live. More and faster RAM keeps many apps smooth."), B("Như mặt bàn làm việc: bàn càng rộng càng bày được nhiều việc.", "Like a desk: the bigger it is, the more work you can spread out."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.sto", "\ud83d\udd39", B("Thông tin ổ cứng", "Drive information"), "", B("Thông số của ổ lưu dữ liệu (SSD / HDD): dung lượng, tốc độ, tình trạng sức khỏe do chính ổ báo.", "A specification of the storage drive (SSD / HDD): size, speed and health reported by the drive itself."), B("Như tủ hồ sơ của máy.", "Like the PC's filing cabinet."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.disp", "\ud83d\udd39", B("Thông tin màn hình", "Display information"), "", B("Thông số của màn hình: kích thước, độ phân giải, tần số quét, màu sắc - đọc từ chip nhận dạng EDID của màn hình.", "A specification of the screen: size, resolution, refresh rate, colours - read from the screen's EDID chip."), B("Như cửa sổ để bạn nhìn vào máy.", "Like the window you look into the PC through."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.os", "\ud83d\udd39", B("Thông tin hệ điều hành", "Operating system"), "", B("Thông tin về Windows đang cài: phiên bản, bản quyền, bảo mật.", "Information about the installed Windows: version, licence, security."), B("Như người quản lý điều phối mọi thứ trong máy.", "Like the manager who coordinates everything in the PC."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.mm", "\ud83d\udd39", B("Thông tin âm thanh", "Audio information"), "", B("Thiết bị phát âm thanh (loa, tai nghe) và thu âm (micro) Windows đang thấy.", "Sound output (speakers, headphones) and input (microphones) devices Windows can see."), B("Như cái miệng và đôi tai của máy.", "Like the PC's mouth and ears."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.net", "\ud83d\udd39", B("Thông tin mạng", "Network information"), "", B("Thông tin card mạng (Wi-Fi, dây LAN) và kết nối: tốc độ, địa chỉ, tín hiệu.", "Network adapters (Wi-Fi, LAN) and connections: speed, addresses, signal."), B("Như đường dây điện thoại nối máy ra bên ngoài.", "Like the phone line connecting the PC to the outside."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.per", "\ud83d\udd39", B("Thông tin cổng cắm và thiết bị ngoài", "Ports and peripherals"), "", B("Các cổng (USB, HDMI...), bàn phím, chuột, webcam, quạt và thiết bị gắn thêm Windows nhận được.", "Ports (USB, HDMI...), keyboard, mouse, webcam, fans and add-on devices Windows detects."), B("Như các ổ cắm điện trong nhà.", "Like the sockets around a house."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.diag", "\ud83d\udd39", B("Thông tin kiểm tra lỗi", "Diagnostics"), "", B("Nhật ký và kết quả tự kiểm tra của phần mềm / Windows.", "Logs and self-test results from the app / Windows."), B("Như sổ ghi chép của thợ sửa máy.", "Like a technician's notebook."), "OS", B("Đọc trên máy này (Windows / phần cứng); nguồn chi tiết ghi ở dòng nếu có.", "Read on this PC (Windows / hardware); the row shows its exact source when available.")));
		Add(new HelpEntry("gen.sw", "\ud83d\udd39", B("Phần mềm đã cài", "Installed software"), "", B("Danh sách phần mềm Windows ghi nhận đã cài (mục Gỡ cài đặt chương trình) và các chương trình tự chạy cùng Windows - giúp kiểm tra máy có phần mềm lạ, bản dùng thử hay phần mềm làm chậm lúc khởi động.", "Software Windows records as installed (the Uninstall list) and programs that start with Windows - helps spot unknown apps, trials or start-up slowdowns."), B("Như danh mục đồ đạc trong nhà.", "Like an inventory of what is in the house."), "OS", B("Registry Uninstall (HKLM / HKCU, 32 và 64 bit) + WMI Win32_StartupCommand (chương trình tự chạy).", "Uninstall registry keys (HKLM / HKCU, 32- and 64-bit) + WMI Win32_StartupCommand (start-up programs).")));
		Add(new HelpEntry("state.warn", "⚠", B("Giá trị đang bị đánh dấu cần lưu ý", "Value flagged for attention"), "Warn · Error", B("CA05 đánh dấu dòng này vì dữ liệu đọc được mâu thuẫn với dữ liệu khác của máy hoặc thiết bị báo lỗi. Thẻ \"Con số trên máy này\" ghi chi tiết do bộ thu thập phát hiện.", "CA05 flags this row because the data read contradicts other data from the PC or the device reports an error. The \"number on this PC\" card gives the details found by the collector."), B("Như đèn vàng: có điều cần xem kỹ.", "Like an amber light: something to look at closely."), "OS", B("Theo nguồn của chính dòng này.", "Per this row's own source.")));
		BuildToolsEntries();
		SetHint("cpu.vid", "VID là điện áp CPU yêu cầu; Vcore là điện áp thực bo mạch cấp. Hai số xấp xỉ nhau là bình ổn.", "VID is the voltage the CPU asks for; Vcore is what the board actually supplies. Close values mean a stable supply.");
		SetHint("stress.gpufps", "Số lô việc nặng card đồ họa làm xong mỗi giây trong Stress Test; giảm dần là card đang nóng / chạm giới hạn điện.", "How many heavy work batches the graphics card finishes per second in the stress test; a steady drop means it is hot / power-limited.");
	}

	private static void SetStrength(string key, Func<string, string, HelpVerdict> f)
	{
		HelpEntry helpEntry = Get(key);
		if (helpEntry != null)
		{
			helpEntry.Strength = f;
		}
	}

	private static void SetHint(string key, string vi, string en)
	{
		HelpEntry helpEntry = Get(key);
		if (helpEntry != null)
		{
			helpEntry.Hint = new Bi(vi, en);
		}
	}

	private static HelpVerdict S(string lvi, string len, string vi, string en)
	{
		return new HelpVerdict(HelpLevel.Ok, lvi, len, vi, en);
	}

	private static bool Has(string s, string pattern)
	{
		return Regex.IsMatch(s ?? "", pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	private static double ParseNum(string n)
	{
		n = (n ?? "").Replace(" ", "");
		n = ((!Regex.IsMatch(n, "^\\d{1,3}(,\\d{3})+(\\.\\d+)?$")) ? n.Replace(',', '.') : n.Replace(",", ""));
		if (!double.TryParse(n, NumberStyles.Float, Inv, out var result))
		{
			return double.NaN;
		}
		return result;
	}

	private static double FirstNum(string s)
	{
		Match match = Regex.Match(s ?? "", "(\\d[\\d,.]*)");
		if (!match.Success)
		{
			return double.NaN;
		}
		return ParseNum(match.Groups[1].Value);
	}

	private static double Ghz(string s)
	{
		Match match = Regex.Match(s ?? "", "(\\d+(?:[.,]\\d+)?)\\s*GHz", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			return ParseNum(match.Groups[1].Value);
		}
		match = Regex.Match(s ?? "", "(\\d{3,5})\\s*MHz", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return double.NaN;
		}
		return ParseNum(match.Groups[1].Value) / 1000.0;
	}

	private static double Gb(string s)
	{
		Match match = Regex.Match(s ?? "", "(\\d+(?:[.,]\\d+)?)\\s*(TB|GB)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return double.NaN;
		}
		double num = ParseNum(match.Groups[1].Value);
		if (!match.Groups[2].Value.Equals("TB", StringComparison.OrdinalIgnoreCase))
		{
			return num;
		}
		return num * 1000.0;
	}

	private static List<Rule> BuildRules()
	{
		List<Rule> l = new List<Rule>();
		R("sum", "^Tình trạng pin$", "pwr.wear");
		R("sum", "^Card đồ họa$", "gpu.kind");
		R("sum", "^Ổ đĩa$", "sto.capacity");
		R("pwr", "^Độ chai pin", "pwr.wear");
		R("pwr", "^Dung lượng sạc đầy", "pwr.fullcap");
		R("pwr", "^Số chu kỳ sạc", "pwr.cycles");
		R("pwr", "^Công suất củ sạc", "pwr.adapter");
		R("pwr", "^(Thời gian sạc đầy|Thời lượng pin)", "pwr.eta");
		R("cpu", "^(Số P-core|Số E-core|Kiểu nhân|Số nhân|Số luồng|Số lõi|Tổng số lõi|Tổng số luồng|Siêu phân luồng)", "cpu.cores");
		R("cpu", "^(Xung nhịp cơ bản|Xung cơ bản \\(Base\\)|Xung nhịp tối đa|Xung tối đa \\(|Turbo theo loại nhân|Intel Turbo Boost Max)", "cpu.clock");
		R("cpu", "^(Công suất cơ bản|Công suất mặc định|Giới hạn công suất|Processor Base Power|Maximum Turbo Power|Default TDP|Configurable TDP|AMD Configurable TDP)", "cpu.power");
		R("cpu", "^(Nhiệt độ tối đa|T junction|Max\\.? Operating Temperature)", "cpu.tjmax");
		R("cpu", "^Ảo hóa", "cpu.isa");
		R("cpu", "^Tập lệnh \\(CPUID\\)", "cpu.isa");
		R("cpu", "^Cache L[123].*\\(chi tiết\\)", "cpu.cache");
		R("cpu", "^Cấu trúc nhân", "cpu.cores");
		R("cpu", "^Xung từng loại nhân", "cpu.clock");
		R("cpu", "^Định danh CPUID", "cpu.cpuid");
		R("cpu", "^Điện áp VID", "cpu.vid");
		R("cpu", "^(Tên đầy đủ|Dòng / Thế hệ|Hãng sản xuất|Kiến trúc|Vi kiến trúc|Tên sản phẩm|Dòng sản phẩm|Tên mã|Phân khúc|Ngày ra mắt|Tình trạng)", "cpu.name");
		R("cpu", "^(Tổng số lõi|Tổng số luồng)", "cpu.cores");
		R("cpu", "^(Xung nhịp|Bus tham chiếu|All Core Boost|Hệ số nhân)", "cpu.clock");
		R("cpu", "^(Cache|Tổng cache)", "cpu.cache");
		R("cpu", "^(Công suất|TDP|Minimum Assured|Default TDP)", "cpu.power");
		R("cpu", "^(T case|Max\\.? Operating)", "cpu.tjmax");
		R("cpu", "(Tiến trình|Lithography)", "cpu.process");
		R("cpu", "^(Tập lệnh|SLAT)", "cpu.isa");
		R("cpu", "^(DEP|Bảo mật)", "cpu.security");
		R("cpu", "^(Processor ID|CPUID|Family|Model|Stepping|Revision)", "cpu.cpuid");
		R("cpu", "^Socket", "cpu.socket");
		R("gpu", "^Bộ nhớ video", "gpu.vram");
		R("gpu", "^Hãng sản xuất card", "gpu.boardvendor");
		R("gpu", "^VBIOS", "gpu.vbios");
		R("gpu", "^Loại card", "gpu.kind");
		R("gpu", "^Xung nhịp (GPU )?tối đa \\(Boost\\)", "gpu.clock");
		R("ram", "^Windows dùng được", "ram.usable");
		R("ram", "^Tổng số khe RAM", "ram.slots");
		R("ram", "^Kiểu cắm / Khả năng nâng cấp", "ram.upgrade");
		R("ram", "^Kiểu / dạng chân", "ram.upgrade");
		R("ram", "^Kênh bộ nhớ", "ram.channel");
		R("ram", "^Bus \\(tốc độ\\)", "ram.bus");
		R("ram", "^Thông số theo Part Number", "ram.part");
		R("ram", "^Timing", "ram.spd");
		R("sto", "^Dung lượng$", "sto.capacity");
		R("sto", "^Tình trạng sức khỏe", "sto.health");
		R("sto", "^Độ mòn", "sto.wear");
		R("sto", "^Nhiệt độ$", "sto.temp");
		R("sto", "^Thời gian bật", "sto.poh");
		R("sto", "^Tổng dữ liệu đã ghi", "sto.tbw");
		R("sto", "^Chế độ truyền", "sto.link");
		R("sto", "^Dung lượng dự phòng", "sto.spare");
		R("sto", "^Cảnh báo nghiêm trọng", "sto.critical");
		R("sto", "^05\\s+Reallocated", "sto.realloc");
		R("sto", "^C5\\s", "sto.pending");
		R("sto", "^C6\\s", "sto.uncorrect");
		R("sto", "^0E\\s", "sto.mediaerr");
		R("stoview", "^Chuẩn truyền tải", "sto.link");
		R("stoview", "^(Total Host Reads / Writes|Tổng đọc / ghi)", "sto.tbw");
		R("stoview", "^(Power On Hours|Thời gian hoạt động)", "sto.poh");
		R("stoview", "^Kích thước ổ", "sto.form");
		R("disp", "^Độ sáng tối đa", "disp.nits");
		R("disp", "^Loại tấm nền", "disp.panel");
		R("disp", "^(Dải màu|Độ phủ màu sRGB)", "disp.gamut");
		R("disp", "^Tần số quét (tối đa|hỗ trợ)", "disp.refresh");
		R("disp", "^Độ sâu màu", "disp.depth");
		R("os", "^Secure Boot", "os.secureboot");
		R("os", "^TPM$", "os.tpm");
		R("os", "^Tình trạng kích hoạt", "os.activation");
		R("os", "^Loại bản quyền", "os.licchannel");
		R("os", "^BitLocker", "os.bitlocker");
		R("net", "^Chuẩn Wi-Fi", "net.wifistd");
		R("net", "^Cường độ sóng", "net.signal");
		R("net", "^Tốc độ nhận / truyền", "net.linkrate");
		R("ai", "^(NPU \\(bộ xử lý AI\\)|Trạng thái NPU|Phát hiện bất thường \\(NPU\\))", "ai.npu");
		R("ai", "^Tải NPU", "ai.npuload");
		R("ai", "^(Kiến trúc NPU|Mã phần cứng NPU)", "ai.npuarch");
		R("ai", "^(Driver NPU|Mô hình driver NPU)", "ai.npudrv");
		R("ai", "^Bộ nhớ NPU", "ai.npumem");
		R("ai", "^Kiểm tra tổng thể NPU", "ai.npucheck");
		R("ai", "^DirectML của Windows", "ai.dmlver");
		R("ai", "^Windows Studio Effects", "ai.studio");
		R("ai", "^(Windows ML / DirectML|Phát hiện bất thường \\(DirectML\\))", "ai.directml");
		R("ai", "^(Tập lệnh AI trên CPU|Đo tốc độ AI trên CPU)", "ai.cpuisa");
		R("cpu", "^(NPU \\(TOPS|GPU \\(TOPS|Tổng hiệu năng AI)", "ai.tops");
		R("ai", "^(NPU \\(TOPS|GPU \\(TOPS|Tổng hiệu năng AI)", "ai.tops");
		R("ai", "^Yêu cầu phần cứng Copilot", "ai.copilot");
		R("per", "^Quạt #\\d+", "per.fan");
		return l;
		void R(string page, string pattern, string key)
		{
			l.Add(new Rule
			{
				Page = page,
				Rx = new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant),
				Key = key
			});
		}
	}

	public static string KeyFor(string page, string field)
	{
		if (string.IsNullOrEmpty(page) || string.IsNullOrWhiteSpace(field))
		{
			return null;
		}
		string key = page + "\n" + field;
		if (_keyCache.TryGetValue(key, out var value))
		{
			if (value.Length != 0)
			{
				return value;
			}
			return null;
		}
		string text = null;
		string input = field.Trim();
		foreach (Rule rule in _rules)
		{
			if (string.Equals(rule.Page, page, StringComparison.Ordinal) && rule.Rx.IsMatch(input))
			{
				text = rule.Key;
				break;
			}
		}
		if (text == null && _entries.ContainsKey("gen." + page))
		{
			text = "gen." + page;
		}
		if (text == null && page == "stoview")
		{
			text = "gen.sto";
		}
		if (_keyCache.Count < 4096)
		{
			_keyCache[key] = text ?? "";
		}
		return text;
	}

	public static string SpecKey(string label)
	{
		return KeyFor("stoview", label);
	}

	public static string SmartKey(string id, string name)
	{
		string text = (id ?? "").Trim().ToUpperInvariant();
		string text2 = name ?? "";
		if (text == "05" && text2.IndexOf("Reallocat", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "sto.realloc";
		}
		if (text == "05" && text2.IndexOf("Percentage", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "sto.wear";
		}
		switch (text)
		{
		case "C5":
			return "sto.pending";
		case "C6":
			return "sto.uncorrect";
		case "01":
			if (text2.IndexOf("Critical", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return "sto.critical";
			}
			break;
		}
		if (text == "03" && text2.IndexOf("Available Spare", StringComparison.OrdinalIgnoreCase) >= 0 && text2.IndexOf("Threshold", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return "sto.spare";
		}
		if (text == "0E" && text2.IndexOf("Media", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "sto.mediaerr";
		}
		return null;
	}

	public static bool IsGuessValue(string value, string effectiveState)
	{
		if (string.Equals(effectiveState, "Est", StringComparison.Ordinal))
		{
			return true;
		}
		string text = value ?? "";
		if (text.IndexOf("phỏng đoán", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text.IndexOf("estimated guess", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static bool HasHelp(string page, string field, string value, string effectiveState)
	{
		if (page != null && page.StartsWith("_", StringComparison.Ordinal))
		{
			return false;
		}
		if (KeyFor(page, field) == null && !IsGuessValue(value, effectiveState) && !string.Equals(effectiveState, "Warn", StringComparison.Ordinal))
		{
			return string.Equals(effectiveState, "Error", StringComparison.Ordinal);
		}
		return true;
	}

	private static List<KeyValuePair<string, string[]>> BuildGpuTextList()
	{
		List<KeyValuePair<string, string[]>> list = new List<KeyValuePair<string, string[]>>();
		Action<string, string, string> action = (string k, string vi, string en) =>
		{
			list.Add(new KeyValuePair<string, string[]>(k, new string[2] { vi, en }));
		};
		action("sec.explain", "DỄ HIỂU LÀ GÌ?", "IN PLAIN WORDS");
		action("sec.meaning", "Ý NGHĨA VỚI MÁY BẠN", "WHAT IT MEANS FOR YOUR PC");
		action("sec.value", "Con số trên máy:", "On your PC:");
		action("sec.tier1", "Ý NGHĨA KỸ THUẬT & TÁC DỤNG THỰC TẾ", "TECHNICAL MEANING & REAL-WORLD ROLE");
		action("sec.tier2", "GIẢI THÍCH DỄ HIỂU (VÍ VON ĐỜI THƯỜNG)", "PLAIN-LANGUAGE EXPLANATION (EVERYDAY ANALOGY)");
		action("sec.source", "MINH BẠCH NGUỒN GỐC", "DATA PROVENANCE");
		action("srctext.live", "Đọc trực tiếp từ driver và hệ thống theo thời gian thực.", "Read directly from the driver and the system in real time.");
		action("srctext.os", "Thông tin do Windows API và Driver chính thức của máy cung cấp.", "Information provided by the Windows API and the PC's official driver.");
		action("srctext.soc", "Đọc gián tiếp từ cảm biến nhiệt SoC (Package của CPU), không phải cảm biến GPU độc lập.", "Read indirectly from the SoC thermal sensor (CPU Package), not from an independent GPU sensor.");
		action("srctext.ref", "Tra cứu theo tài liệu kỹ thuật của hãng dựa trên mã chip (PCI Device ID). Driver Windows không hỗ trợ đọc trực tiếp thông số vật lý này từ phần cứng.", "Looked up in the maker's technical documents by chip ID (PCI Device ID). The Windows driver cannot read this physical specification directly from the hardware.");
		action("srctext.calc", "Giá trị tính theo công thức lý thuyết (số nhân × xung Boost × 2). ĐÂY LÀ THÔNG LƯỢNG LÝ THUYẾT TỐI ĐA, KHÔNG PHẢI ĐIỂM SỐ BENCHMARK ĐO ĐẠC THỰC TẾ.", "A value from the theoretical formula (cores × Boost clock × 2). THIS IS THE MAXIMUM THEORETICAL THROUGHPUT, NOT A MEASURED BENCHMARK SCORE.");
		action("srctext.type", "Phân loại card rời / tích hợp do ứng dụng suy ra từ thông tin bộ nhớ riêng / dùng chung mà Windows báo.", "The discrete / integrated classification is inferred by the app from the dedicated / shared memory information that Windows reports.");
		action("srctext.clockpkg", "Riêng công suất: iGPU hiển thị công suất của cả gói SoC (Package), đọc gián tiếp - không phải công suất riêng của GPU.", "Power only: an iGPU shows the power of the whole SoC package, read indirectly - not the GPU's own power.");
		action("src.hw", "Đọc trực tiếp từ phần cứng máy bạn [HW]", "Read directly from your PC hardware [HW]");
		action("src.drv", "Do driver hoặc Windows báo cáo [DRV]", "Reported by the driver or Windows [DRV]");
		action("src.ref", "Tra từ bảng thông số của hãng theo mã card - không đo trực tiếp [REF]", "Looked up from the maker's spec table by card ID - not measured directly [REF]");
		action("src.none", "Card không công bố hoặc không áp dụng mục này", "Not published by the vendor or not applicable to this card");
		action("shaders.title", "Số nhân xử lý", "Processing cores");
		action("shaders.abbr", "Shading Units · CUDA · Stream Processors", "Shading Units · CUDA · Stream Processors");
		action("shaders.explain", "Giống như số lượng \"công nhân\" cùng vẽ tranh trong một xưởng. Càng nhiều công nhân thì thời gian hoàn thành bức tranh càng nhanh. (Số nhân của các hãng hoặc các đời máy khác nhau không so sánh trực tiếp được.)", "Like the number of \"workers\" painting together in one workshop. The more workers, the sooner the picture is finished. (Core counts of different brands or generations cannot be compared directly.)");
		action("shaders.tech", "Các đơn vị số học dấu phẩy động (ALU) tính toán song song khối lượng lớn. Quyết định trực tiếp tốc độ đổ bóng, tính toán hình học 3D và thông lượng khung hình (FPS).", "Floating-point arithmetic units (ALUs) that run huge amounts of computation in parallel. They directly decide shading speed, 3D geometry processing and frame throughput (FPS).");
		action("tmurop.title", "Đơn vị TMU | ROP", "TMU | ROP units");
		action("tmurop.abbr", "TMU · ROP", "TMU · ROP");
		action("tmurop.explain", "Khung cảnh 3D sau khi dựng khung dây sẽ cần \"thợ TMU\" dán màu da, cỏ cây, hoa văn lên; sau đó \"thợ ROP\" sẽ chấm từng hạt pixel mịn màng lên màn hình. Ít ROP thì chơi game ở độ phân giải 2K/4K sẽ bị tụt khung hình.", "After the 3D scene is built as a wireframe, \"TMU workers\" paste skin, grass and patterns onto it; then \"ROP workers\" dot every pixel smoothly onto the screen. With few ROPs, gaming at 2K/4K resolution will drop frames.");
		action("tmurop.tech", "TMU (Texture Mapping Unit): khối phần cứng lấy mẫu và phủ vân bề mặt (texture) lên khung lưới 3D, lọc khử mờ (Anisotropic Filtering).\nROP (Render Output Unit): khối xử lý điểm ảnh cuối cùng (khử răng cưa, trộn màu, kiểm tra độ sâu Z-buffer) và ghi trực tiếp vào bộ đệm khung hình (Frame Buffer). Quyết định giới hạn độ phân giải màn hình mà GPU chịu tải được.", "TMU (Texture Mapping Unit): hardware that samples textures and wraps them onto the 3D mesh, with de-blurring filters (Anisotropic Filtering).\nROP (Render Output Unit): the final pixel stage (anti-aliasing, color blending, Z-buffer depth test) that writes straight into the Frame Buffer. It sets the screen resolution the GPU can sustain.");
		action("fp32.title", "Hiệu suất FP32 (TFLOPS lý thuyết)", "FP32 performance (theoretical TFLOPS)");
		action("fp32.abbr", "FP32 · TFLOPS", "FP32 · TFLOPS");
		action("fp32.explain", "Tương tự như \"dung tích xi-lanh / mã lực\" của động cơ xe. Con số càng lớn thì xe chạy càng bốc, xử lý tác vụ nặng càng khỏe.", "Like the \"engine size / horsepower\" of a car. The bigger the number, the more powerful the car feels and the better it handles heavy jobs.");
		action("fp32.tech", "Thước đo thông lượng tính toán số học dấu phẩy động 32-bit tối đa trong 1 giây (Peak Theoretical Compute Throughput). Dùng để đánh giá sức mạnh tính toán thô của kiến trúc chip. Đây là con số lý thuyết (số nhân × xung nhịp × 2), không phải FPS thực tế.", "The maximum 32-bit floating-point throughput per second (Peak Theoretical Compute Throughput). Used to judge the raw compute power of the chip architecture. It is a theoretical figure (cores × clock × 2), not real-world FPS.");
		action("arch.title", "Thế hệ chip & Độ nhỏ chip (nm)", "Chip generation & chip size (nm)");
		action("arch.abbr", "Arch · nm", "Arch · nm");
		action("arch.explain", "Thế hệ chip là \"bản thiết kế\": đời càng mới thường càng nhanh. Số nm càng nhỏ thì chip càng mát và càng tiết kiệm điện.", "The chip generation is its \"blueprint\": a newer one is usually faster. The smaller the nm number, the cooler and more power-saving the chip.");
		action("arch.tech", "Kiến trúc (microarchitecture) là bản thiết kế khối nhân GPU: cách tổ chức đơn vị đổ bóng, bộ nhớ đệm và bộ lập lịch; quyết định hiệu năng trên mỗi xung nhịp và các tính năng hỗ trợ (Ray Tracing, AI...). Tiến trình (nm) là công nghệ khắc silicon của nhà máy, ảnh hưởng mật độ bóng bán dẫn, điện năng tiêu thụ và xung nhịp tối đa.", "The architecture (microarchitecture) is the blueprint of the GPU core: how shader units, caches and schedulers are organized; it sets performance per clock and supported features (Ray Tracing, AI...). The process node (nm) is the foundry's silicon technology, which affects transistor density, power draw and peak clock.");
		action("clocks.title", "Xung nhịp Base ~ Boost", "Clock speed Base ~ Boost");
		action("clocks.abbr", "MHz", "MHz");
		action("clocks.explain", "Nhịp tim của card đồ họa. Khi lướt web đọc báo thì tim đập chậm (ví dụ 300 MHz) để tiết kiệm pin; khi làm đồ họa nặng tim đập tối đa (ví dụ 1.500 MHz) để xử lý nhanh nhất.", "The heartbeat of the graphics card. While browsing the news the heart beats slowly (for example 300 MHz) to save battery; under heavy graphics work it beats at its maximum (for example 1,500 MHz) to work as fast as possible.");
		action("clocks.tech", "Tần số dao động xung nhịp của khối nhân đồ họa. Xung Base là mức sàn đảm bảo ổn định dưới giới hạn TDP cơ sở; xung Boost là mức trần đẩy hiệu năng tức thời, phụ thuộc vào mức điện áp và ngưỡng nhiệt độ tản nhiệt.", "The oscillation frequency of the graphics core. Base clock is the guaranteed floor that stays stable under the base TDP limit; Boost clock is the instantaneous performance ceiling, which depends on voltage and the thermal headroom of the cooler.");
		action("bus.title", "Đường truyền dữ liệu", "Data connection");
		action("bus.abbr", "PCIe", "PCIe");
		action("bus.explain", "Con đường truyền dữ liệu giữa card đồ họa và phần còn lại của máy. Card tích hợp nằm ngay trong chip chính nên không cần khe cắm; card rời cắm qua khe PCIe, số x càng lớn đường càng rộng.", "The road that carries data between the graphics card and the rest of the PC. Integrated graphics sit inside the main chip and need no slot; a separate card plugs into a PCIe slot, and the bigger the x number, the wider the road.");
		action("bus.tech", "Liên kết PCI Express giữa GPU và CPU / chipset (thế hệ Gen3 / 4 / 5 × số làn x4 / x8 / x16). Băng thông bus quyết định tốc độ nạp dữ liệu từ RAM hệ thống vào VRAM. Card tích hợp nằm trong cùng SoC nên không đi qua khe PCIe; liên kết có thể tự hạ tốc độ khi nhàn rỗi để tiết kiệm điện.", "The PCI Express link between GPU and CPU / chipset (Gen3 / 4 / 5 × x4 / x8 / x16 lanes). Bus bandwidth sets how fast data moves from system RAM into VRAM. Integrated graphics sit in the same SoC and use no PCIe slot; the link may drop its speed when idle to save power.");
		action("tdp.title", "Mức điện thiết kế (TDP)", "Designed power (TDP)");
		action("tdp.abbr", "TDP · Watt", "TDP · Watt");
		action("tdp.explain", "Mức điện (Watt) hãng thiết kế cho card khi chạy nặng, cũng gần bằng lượng nhiệt cần tản. Số càng cao card càng mạnh nhưng càng nóng và tốn pin.", "The electrical power (Watts) the maker designed the card for under heavy work, which is also roughly the heat to be cooled. A higher number means a stronger card, but also more heat and faster battery drain.");
		action("tdp.tech", "Thermal Design Power: công suất nhiệt tối đa (Watt) mà hệ thống tản nhiệt phải giải phóng khi GPU chạy ở tải thiết kế. Là mốc để hãng laptop đặt giới hạn công suất (power limit): cùng tên card nhưng TDP khác nhau cho hiệu năng khác nhau.", "Thermal Design Power: the maximum heat (in Watts) the cooling system must dissipate when the GPU runs at its design load. It is the anchor laptop makers use for the power limit: the same card name with a different TDP delivers different performance.");
		action("transistors.title", "Số bóng bán dẫn", "Transistor count");
		action("transistors.abbr", "Transistors", "Transistors");
		action("transistors.explain", "Bóng bán dẫn là những công tắc cực nhỏ tạo nên con chip. Càng nhiều công tắc thì chip càng chứa được nhiều tính năng và càng mạnh.", "Transistors are tiny switches that make up the chip. The more switches, the more features the chip can hold and the stronger it is.");
		action("transistors.tech", "Số lượng công tắc bán dẫn (tính bằng triệu / tỷ) trên die GPU. Phản ánh độ phức tạp và quy mô chip (số nhân, bộ nhớ đệm, khối chuyên dụng) nhưng không tự suy ra hiệu năng, vì còn phụ thuộc kiến trúc và xung nhịp.", "The number of semiconductor switches (millions / billions) on the GPU die. It reflects the complexity and scale of the chip (cores, caches, dedicated blocks) but does not by itself give performance, which also depends on architecture and clock.");
		action("memtype.title", "Loại bộ nhớ & Tốc độ truyền", "Memory type & transfer speed");
		action("memtype.abbr", "Shared RAM · GDDR", "Shared RAM · GDDR");
		action("memtype.explain", "Card tích hợp không có bộ nhớ riêng nên sẽ \"mượn tạm\" RAM của máy tính khi cần. Card rời có bộ nhớ riêng, nhanh hơn. Tốc độ truyền (GB/s) là độ rộng đường chuyển dữ liệu của bộ nhớ.", "Integrated graphics have no memory of their own, so they \"borrow\" the PC's RAM when needed. A separate card has its own, faster memory. Transfer speed (GB/s) is how wide the memory's data road is.");
		action("memtype.tech", "Loại bộ nhớ (GDDR6 / GDDR6X / LPDDR5 / DDR5 dùng chung), độ rộng bus nhớ (bit) và tốc độ truyền quyết định băng thông (GB/s): thông lượng đưa texture và frame buffer tới nhân GPU. Băng thông thấp là nút thắt cổ chai khi chơi ở độ phân giải cao.", "The memory type (GDDR6 / GDDR6X / LPDDR5 / shared DDR5), the memory bus width (bits) and the transfer rate set the bandwidth (GB/s): the throughput that feeds textures and the frame buffer to the GPU cores. Low bandwidth becomes a bottleneck at high resolutions.");
		action("vramcap.title", "Bộ nhớ VRAM", "VRAM memory");
		action("vramcap.abbr", "Shared System Memory · Dedicated VRAM", "Shared System Memory · Dedicated VRAM");
		action("vramcap.explain", "Như một chiếc \"kho chứa màu vẽ\" nằm sát bên cạnh thợ vẽ. Card tích hợp không có kho riêng nên mượn tạm mặt bằng nhà kho (RAM) của cả hệ thống.", "Like a \"paint storeroom\" right next to the painter. Integrated graphics have no storeroom of their own, so they borrow space in the whole system's warehouse (RAM).");
		action("vramcap.tech", "Không gian lưu trữ dữ liệu vân bề mặt (textures), vùng đệm khung hình và tập lệnh đồ họa để nhân GPU truy xuất với độ trễ cực thấp. Với iGPU, bộ nhớ được cấp phát động từ RAM hệ thống thông qua bộ điều khiển bộ nhớ (IMC).", "Storage for textures, frame buffers and graphics command data so the GPU cores can reach them with very low latency. For an iGPU, the memory is allocated dynamically from system RAM through the integrated memory controller (IMC).");
		action("video.title", "Tăng tốc Video", "Video acceleration");
		action("video.abbr", "Intel Quick Sync · NVENC", "Intel Quick Sync · NVENC");
		action("video.explain", "Một chiếc \"đầu đĩa phim riêng biệt\" hàn chết trong chip. Khi bạn xem YouTube 4K/8K hay xuất video ngắn, máy chỉ dùng con chip này để chạy, giúp máy mát và pin bền hơn rất nhiều.", "A \"separate movie player\" soldered into the chip. When you watch 4K/8K YouTube or export a short video, the PC uses only this little chip, which keeps it cool and makes the battery last much longer.");
		action("video.tech", "ASIC chuyên dụng (mạch tích hợp phần cứng độc lập) giải mã (Decode) và mã hóa (Encode) các luồng video nén chuẩn AV1, HEVC 10-bit, AVC H.264 mà không tiêu tốn chu kỳ tính toán của nhân đồ họa 3D hay CPU.", "A dedicated ASIC (an independent hardware circuit) that decodes and encodes compressed video streams such as AV1, HEVC 10-bit and AVC H.264 without spending cycles of the 3D graphics cores or the CPU.");
		action("ai.title", "Năng lực trí tuệ nhân tạo", "Artificial-intelligence capability");
		action("ai.abbr", "DirectML", "DirectML");
		action("ai.explain", "Cầu nối giúp phần mềm chuyển việc xử lý AI (như xóa phông webcam, khử tiếng ồn micro, làm nét video, tính năng AI của Windows) cho card đồ họa gánh hộ CPU để máy không bị đơ.", "A bridge that lets software hand AI work (webcam background removal, microphone noise cancelling, video sharpening, Windows AI features) to the graphics card so the CPU is relieved and the PC does not freeze.");
		action("ai.tech", "Giao diện lập trình phần cứng cấp thấp (Low-level API) của Windows DirectX, phân bổ các phép toán ma trận của mạng nơ-ron AI sang tập lệnh tăng tốc của GPU.", "A low-level hardware API of Windows DirectX that dispatches the matrix operations of AI neural networks to the GPU's acceleration instructions.");
		action("driver.title", "Driver & Ngày phát hành", "Driver & release date");
		action("driver.abbr", "Driver", "Driver");
		action("driver.explain", "Driver là phần mềm \"phiên dịch\" giữa Windows, game và card đồ họa. Driver mới thường sửa lỗi, chạy game mới tốt hơn và an toàn hơn.", "The driver is the \"interpreter\" software between Windows, games and the graphics card. A newer driver usually fixes bugs, runs new games better and is safer.");
		action("driver.tech", "Lớp phần mềm (driver WDDM) cho phép Windows và ứng dụng ra lệnh cho GPU qua DirectX / Vulkan / OpenGL. Phiên bản và ngày phát hành cho biết mức hỗ trợ tính năng mới, bản vá lỗi và tối ưu cho game.", "The software layer (WDDM driver) that lets Windows and applications command the GPU through DirectX / Vulkan / OpenGL. Its version and release date show the level of new-feature support, bug fixes and game optimizations.");
		action("directx.title", "DirectX & Shader", "DirectX & Shader");
		action("directx.abbr", "DirectX", "DirectX");
		action("directx.explain", "DirectX là bộ chuẩn đồ họa của Windows để game \"nói chuyện\" với card. Con số càng cao thì card chạy được càng nhiều game và hiệu ứng mới.", "DirectX is the Windows graphics standard that lets games \"talk\" to the card. The higher the number, the more new games and effects the card can run.");
		action("directx.tech", "DirectX Feature Level / Shader Model là mức tính năng đồ họa mà phần cứng đáp ứng với API DirectX 12 (ví dụ FL 12_1, SM 6.x); WDDM là mô hình driver của Windows. Quyết định game có bật được các hiệu ứng như Ray Tracing, Mesh Shader, Variable Rate Shading hay không.", "DirectX Feature Level / Shader Model is the graphics feature level the hardware meets for the DirectX 12 API (for example FL 12_1, SM 6.x); WDDM is the Windows driver model. It decides whether a game can enable effects such as Ray Tracing, Mesh Shaders or Variable Rate Shading.");
		action("raytracing.title", "Nhân dò tia sáng (Ray Tracing)", "Light-tracing cores (Ray Tracing)");
		action("raytracing.abbr", "Ray Tracing", "Ray Tracing");
		action("raytracing.explain", "Tính đường đi của ánh sáng thật để tạo phản chiếu và bóng đổ chân thực trong game. Việc này rất nặng nên cần nhân chuyên dụng mới chạy mượt.", "Works out how real light travels to create lifelike reflections and shadows in games. It is very heavy, so it needs dedicated cores to run smoothly.");
		action("raytracing.tech", "Nhân RT (RT Core / Ray Accelerator) tăng tốc phép giao tia - tam giác và duyệt cấu trúc BVH để tính phản chiếu, bóng đổ, chiếu sáng toàn cục theo đường đi của tia sáng. Càng nhiều nhân RT thì bật Ray Tracing càng ít tụt FPS; card không có nhân RT phải chạy bằng shader nên rất chậm.", "RT cores (RT Core / Ray Accelerator) speed up ray-triangle intersection and BVH traversal to compute reflections, shadows and global illumination along light paths. More RT cores mean fewer FPS lost with Ray Tracing on; a card without them must use shaders and is very slow.");
		action("cuda.title", "Chuẩn tính toán CUDA", "CUDA computing level");
		action("cuda.abbr", "CUDA", "CUDA");
		action("cuda.explain", "Số phiên bản \"năng lực tính toán\" của card NVIDIA. Số càng cao, các phần mềm dựng video, render và AI dùng được càng nhiều tính năng. Chỉ có ở card NVIDIA.", "The \"computing level\" version number of an NVIDIA card. The higher it is, the more features video-editing, rendering and AI software can use. NVIDIA cards only.");
		action("cuda.tech", "Compute Capability (SM x.y) là phiên bản tập lệnh và tính năng tính toán của GPU NVIDIA. Quyết định thư viện CUDA, cuDNN, TensorRT và phần mềm render / AI nào chạy được trên card, và dùng được tính năng nào.", "Compute Capability (SM x.y) is the compute instruction-set and feature version of an NVIDIA GPU. It decides which CUDA, cuDNN, TensorRT and render / AI software runs on the card and which features it can use.");
		action("load.title", "Tải card đồ họa", "GPU load");
		action("load.abbr", "Tải GPU", "GPU Load");
		action("load.explain", "Phần trăm sức làm việc của card đang được dùng ngay lúc này: 0 % là đang rảnh, 100 % là đang dùng hết công suất.", "How much of the card's capacity is being used right now: 0 % is idle, 100 % is fully busy.");
		action("load.tech", "Phần trăm thời gian các engine của GPU (3D, Compute, Copy, Video) bận xử lý, đo theo thời gian thực qua bộ đếm PDH / NVML. Giúp tìm nút thắt: GPU 95-100% khi chơi game nghĩa là GPU là giới hạn; GPU thấp mà FPS thấp nghĩa là nghẽn ở CPU hoặc RAM.", "The percentage of time the GPU engines (3D, Compute, Copy, Video) are busy, measured live through PDH / NVML counters. Helps find the bottleneck: GPU at 95-100% in a game means the GPU is the limit; low GPU with low FPS means the CPU or RAM is the bottleneck.");
		action("vramuse.title", "Bộ nhớ đồ họa đang dùng", "Graphics memory in use");
		action("vramuse.abbr", "VRAM đang dùng", "VRAM Usage");
		action("vramuse.explain", "Lượng bộ nhớ đồ họa đang bị chiếm so với tổng dung lượng. Dùng gần đầy thì game dễ giật; hạ độ phân giải hoặc chất lượng hình sẽ giảm mức dùng.", "How much graphics memory is occupied compared with the total. When nearly full, games may stutter; lowering resolution or picture quality reduces usage.");
		action("vramuse.tech", "Dung lượng bộ nhớ đồ họa đang bị chiếm (texture, frame buffer, shader cache) so với tổng dung lượng. Khi đầy, dữ liệu tràn sang RAM hệ thống qua PCIe chậm hơn nhiều, gây giật khung (stutter). Với iGPU đây là phần RAM hệ thống đang dùng cho đồ họa.", "The graphics memory currently occupied (textures, frame buffers, shader caches) versus the total. When full, data spills into system RAM over PCIe, which is much slower and causes stutter. For an iGPU this is the part of system RAM used for graphics.");
		action("temp.title", "Nhiệt độ chip đồ họa (GPU Temperature)", "Graphics chip temperature (GPU Temperature)");
		action("temp.abbr", "°C", "°C");
		action("temp.tech", "Nhiệt độ lõi GPU đọc từ cảm biến nhiệt riêng của GPU trên die. Khi gần ngưỡng nhiệt hoặc chạm giới hạn công suất, firmware có thể hạ xung (throttling) làm hiệu năng sụt; ngưỡng cụ thể tùy từng card và hãng laptop. Phản ánh hiệu quả tản nhiệt của máy.", "The GPU core temperature read from the GPU's own on-die thermal sensor. Near the thermal threshold or at the power limit the firmware may lower the clock (throttling), which cuts performance; exact thresholds depend on the card and the laptop maker. It reflects how well the PC is cooled.");
		action("temp.explain", "Độ nóng của chip đồ họa, đọc từ cảm biến. Khi chạm ngưỡng của hãng, card tự giảm xung nhịp để bảo vệ chip.", "How hot the graphics chip is, read from its sensor. On reaching the vendor limit, the card lowers its clock to protect itself.");
		action("temp.soc.title", "Nhiệt độ chip đồ họa (GPU Temperature)", "Graphics chip temperature (GPU Temperature)");
		action("temp.soc.abbr", "CHIA SẺ SoC / GIÁN TIẾP", "SHARED SoC / INDIRECT");
		action("temp.soc.tech", "iGPU Intel thường không có cảm biến nhiệt riêng: số hiển thị là nhiệt độ chung của cả chip (CPU / SoC Package), đọc gián tiếp. iGPU không tự giảm xung ở 80 °C - ngưỡng ngắt nhiệt Intel thường là 100 °C (TjMax); sụt xung phần lớn do giới hạn điện năng chung PL1 / PL2 khi CPU và GPU cùng tải nặng.", "Intel iGPUs usually have no separate temperature sensor: the number shown is the shared temperature of the whole chip (CPU / SoC Package), read indirectly. The iGPU does not lower its clock on its own at 80 °C - the Intel thermal cut-off is usually 100 °C (TjMax); clock drops mostly come from the shared PL1 / PL2 power limit when CPU and GPU are both under heavy load.");
		action("temp.soc.explain", "Card tích hợp ở chung chip với CPU nên dùng chung nhiệt kế: số hiển thị là nhiệt độ của cả chip. Khi chạm ngưỡng của hãng, chip tự hạ tốc độ để bảo vệ linh kiện.", "Integrated graphics share the chip with the CPU, so they share the thermometer: the figure is the whole chip's temperature. On reaching the vendor limit, the chip slows down to protect itself.");
		action("temp.soc.x.title", "Nhiệt độ chip đồ họa (GPU Temperature)", "Graphics chip temperature (GPU Temperature)");
		action("temp.soc.x.abbr", "CHIA SẺ SoC / GIÁN TIẾP", "SHARED SoC / INDIRECT");
		action("temp.soc.x.tech", "iGPU nằm chung đế silicon với CPU, ứng dụng không đọc được cảm biến riêng nên số hiển thị là nhiệt độ chung của cả chip (CPU / SoC Package), đọc gián tiếp. iGPU không tự giảm xung theo con số này - chip chỉ hạ xung khi chạm ngưỡng bảo vệ của hãng CPU (tùy dòng, thường quanh 95-105 °C) hoặc giới hạn điện năng chung (Power Limit).", "The iGPU shares one silicon die with the CPU and the app cannot read a separate sensor, so the number is the shared temperature of the whole chip (CPU / SoC Package), read indirectly. The iGPU does not lower its clock on its own because of this number - the chip only throttles at the CPU maker's protection threshold (depending on the chip, usually around 95-105 °C) or at the shared power limit.");
		action("temp.soc.x.explain", "Card tích hợp ở chung chip với CPU nên dùng chung nhiệt kế: số hiển thị là nhiệt độ của cả chip. Khi chạm ngưỡng của hãng, chip tự hạ tốc độ để bảo vệ linh kiện.", "Integrated graphics share the chip with the CPU, so they share the thermometer: the figure is the whole chip's temperature. On reaching the vendor limit, the chip slows down to protect itself.");
		action("clock.title", "Xung nhịp & Công suất", "Clock & power");
		action("clock.abbr", "MHz · W", "MHz · W");
		action("clock.explain", "Nhịp tim hiện tại của card và lượng điện đang tiêu thụ. Khi nhẹ việc card tự chạy chậm để tiết kiệm điện; khi nặng việc card tăng tốc và tốn điện hơn.", "The card's current heartbeat and the electricity it is using. When work is light it slows down to save power; when work is heavy it speeds up and uses more.");
		action("clock.tech", "Xung nhịp đồ họa tức thời (MHz) và công suất tiêu thụ (W) đang đọc từ cảm biến. Cả hai thay đổi liên tục theo tải, điện áp, nhiệt độ và giới hạn công suất (power limit) do hãng laptop đặt.", "The instantaneous graphics clock (MHz) and power draw (W) read from sensors. Both change constantly with load, voltage, temperature and the power limit set by the laptop maker.");
		action("source.title", "Nguồn dữ liệu", "Data sources");
		action("source.abbr", "5 CẤP NGUỒN", "5 SOURCE LEVELS");
		action("source.explain", "Mỗi mục trong thẻ này có một nhãn nguồn ở dòng cuối của khung chú thích: [LIVE] đọc trực tiếp khi máy chạy; [OS] do Windows / driver cung cấp; [DERIVED · SoC] đọc gián tiếp từ cảm biến dùng chung với CPU; [REF] tra bảng thông số theo mã chip; [DERIVED] tính bằng công thức, không phải số đo thật. Rê chuột vào từng dòng để biết dòng đó thuộc cấp nào. Chữ nghiêng mờ nghĩa là không có dữ liệu cho mục đó.", "Every item on this card has a source label on the last line of its tooltip: [LIVE] read directly while the PC runs; [OS] provided by Windows / the driver; [DERIVED · SoC] read indirectly from a sensor shared with the CPU; [REF] looked up in a spec table by chip ID; [DERIVED] computed with a formula, not a real measurement. Hover a row to see which level it belongs to. Dimmed italic text means there is no data for that item.");
		action("source.tech", "Hệ thống 5 cấp nguồn: [LIVE] = cảm biến / bộ đếm đọc trực tiếp (tải GPU, VRAM đang dùng...); [OS] = Windows API và driver (tên GPU, phiên bản driver, DirectX, DirectML...); [DERIVED · SoC] = đọc gián tiếp từ cảm biến chung với CPU (nhiệt độ iGPU); [REF] = tra theo tài liệu của hãng dựa trên mã chip (số nhân, TMU, ROP, xung Base / Boost); [DERIVED] = suy ra bằng công thức (FP32 TFLOPS). Giúp kỹ thuật viên phân biệt số nào đo thật, số nào chỉ là tra cứu hay tính lý thuyết.", "The 5-level source system: [LIVE] = sensors / counters read directly (GPU load, VRAM in use...); [OS] = Windows API and driver (GPU name, driver version, DirectX, DirectML...); [DERIVED · SoC] = read indirectly from a sensor shared with the CPU (iGPU temperature); [REF] = looked up in the maker's documents by chip ID (cores, TMUs, ROPs, Base / Boost clock); [DERIVED] = derived with a formula (FP32 TFLOPS). It lets a technician tell measured numbers from looked-up or theoretical ones.");
		action("codename.title", "Mã nhân chip", "Chip codename");
		action("codename.abbr", "Codename", "Codename");
		action("codename.explain", "Tên mã mà hãng đặt cho con chip lúc thiết kế (ví dụ AD107, Navi 33). Các card khác tên bán hàng nhưng cùng mã chip thường mạnh gần bằng nhau.", "The internal name the maker gave the chip while designing it (for example AD107, Navi 33). Cards sold under different names but with the same chip usually perform about the same.");
		action("codename.tech", "Tên mã die / chip (ví dụ AD107, Navi 33): mã silicon thực dùng chung giữa nhiều SKU thương mại. Cho biết chip gốc, qua đó suy ra số nhân tối đa, bus nhớ, tiến trình và thế hệ.", "The die / chip codename (for example AD107, Navi 33): the real silicon shared by several commercial SKUs. It identifies the base chip, from which the maximum cores, memory bus, process and generation follow.");
		action("type.title", "Loại card đồ họa", "Graphics card type");
		action("type.abbr", "iGPU · dGPU", "iGPU · dGPU");
		action("type.explain", "iGPU là card tích hợp, nằm sẵn trong chip chính: tiết kiệm điện, máy mỏng nhẹ nhưng dùng chung RAM. dGPU là card rời, có chip và bộ nhớ riêng: mạnh hơn nhiều cho game và đồ họa nặng nhưng tốn điện và nóng hơn.", "An iGPU is integrated graphics built into the main chip: power-saving and slim but sharing the PC's RAM. A dGPU is a separate card with its own chip and memory: much stronger for games and heavy graphics, but it uses more power and runs hotter.");
		action("type.tech", "iGPU: nhân đồ họa tích hợp trong cùng SoC / CPU, dùng chung RAM hệ thống và ngân sách nhiệt với CPU. dGPU: GPU rời có die, VRAM và mạch cấp nguồn riêng, thường có công suất và hiệu năng cao hơn rõ rệt.", "iGPU: graphics cores integrated in the same SoC / CPU, sharing system RAM and the thermal budget with the CPU. dGPU: a discrete GPU with its own die, VRAM and power circuitry, usually with clearly higher power and performance.");
		action("pstate.title", "Trạng thái hoạt động", "Operating state");
		action("pstate.abbr", "P-State", "P-State");
		action("pstate.explain", "Mức năng lượng mà card đang chạy (P0 là hiệu năng tối đa, số càng lớn càng tiết kiệm điện). Khi không có việc nặng, card tự xuống P-State thấp để mát và đỡ tốn pin.", "The power level the card is running at (P0 is maximum performance, higher numbers save more power). With no heavy work, the card drops to a lower P-State to stay cool and save battery.");
		action("pstate.tech", "Performance State (P-State): mức hoạt động điện năng của GPU, từ P0 (cao nhất) đến P8 / P12 (nhàn rỗi). Driver và firmware tự chuyển trạng thái theo tải để cân bằng hiệu năng và điện năng.", "Performance State (P-State): the power operating level of the GPU, from P0 (highest) to P8 / P12 (idle). The driver and firmware switch states automatically with load to balance performance and power.");
		action("suspended.title", "Card đang nghỉ", "Card is suspended");
		action("suspended.abbr", "Suspended", "Suspended");
		action("suspended.explain", "Windows đang cho card rời \"ngủ\" để tiết kiệm pin. Ứng dụng tạm ngừng đọc cảm biến để không đánh thức card; khi bạn mở game hoặc phần mềm đồ họa, card sẽ tự thức dậy.", "Windows has put the separate card to \"sleep\" to save battery. The app pauses reading sensors so it does not wake the card; when you open a game or graphics app, the card wakes up by itself.");
		action("suspended.tech", "Runtime D3 (D3cold): Windows ngắt điện dGPU khi không có tác vụ đồ họa (Optimus / Advanced Optimus). Ứng dụng tạm ngưng đọc telemetry để tránh đánh thức card, giữ pin và nhiệt độ thấp.", "Runtime D3 (D3cold): Windows cuts power to the dGPU when there is no graphics work (Optimus / Advanced Optimus). The app pauses telemetry so it does not wake the card, keeping battery use and temperature low.");
		action("lbl.shaders", "\ud83e\udde9 Số nhân xử lý", "\ud83e\udde9 Processing cores");
		action("lbl.tmurop", "\ud83c\udfa8 TMUs | ROPs", "\ud83c\udfa8 TMUs | ROPs");
		action("lbl.fp32", "\ud83e\uddee Hiệu suất FP32", "\ud83e\uddee FP32 performance");
		action("lbl.arch", "\ud83c\udfd7\ufe0f Kiến trúc & Tiến trình", "\ud83c\udfd7\ufe0f Architecture & Process");
		action("lbl.clocks", "⏱\ufe0f Xung nhịp Base | Boost", "⏱\ufe0f Clock Base | Boost");
		action("lbl.bus", "\ud83d\udd17 Giao tiếp bus kết nối", "\ud83d\udd17 Connection bus");
		action("lbl.tdp", "\ud83d\udd0b TDP thiết kế", "\ud83d\udd0b Design TDP");
		action("lbl.transistors", "\ud83d\udd2c Số bóng bán dẫn", "\ud83d\udd2c Transistor count");
		action("lbl.memtype", "\ud83d\udcbe Loại VRAM & Băng thông", "\ud83d\udcbe VRAM type & Bandwidth");
		action("lbl.vramcap", "\ud83d\udce6 Dung lượng bộ nhớ", "\ud83d\udce6 Memory capacity");
		action("lbl.video", "\ud83c\udfac Tăng tốc Video", "\ud83c\udfac Video acceleration");
		action("lbl.ai", "\ud83e\udde0 Năng lực AI", "\ud83e\udde0 AI capability");
		action("lbl.driver", "\ud83d\udcc0 Driver & Ngày phát hành", "\ud83d\udcc0 Driver & Release date");
		action("lbl.directx", "\ud83e\ude9f DirectX • Shader", "\ud83e\ude9f DirectX • Shader");
		action("lbl.raytracing", "✨ Nhân Ray Tracing", "✨ Ray Tracing cores");
		action("lbl.cuda", "⚙\ufe0f CUDA Compute Capability", "⚙\ufe0f CUDA Compute Capability");
		action("sec.live", "CHỈ SỐ THỜI GIAN THỰC", "LIVE METRICS");
		action("sec.details", "THÔNG SỐ CHI TIẾT", "DETAILED SPECIFICATIONS");
		action("blk.compute", "VI XỬ LÝ, SILICON & NHÂN ĐỒ HỌA", "COMPUTE, SILICON & GRAPHICS CORES");
		action("blk.memory", "BỘ NHỚ, BĂNG THÔNG & ĐIỆN NĂNG", "MEMORY, BANDWIDTH & POWER");
		action("hud.load", "⚡ Tải GPU", "⚡ GPU Load");
		action("hud.vram", "\ud83d\udcbe VRAM đang dùng", "\ud83d\udcbe VRAM Usage");
		action("hud.temp", "\ud83c\udf21\ufe0f Nhiệt độ Core", "\ud83c\udf21\ufe0f Core temperature");
		action("hud.clock", "⏱\ufe0f Xung nhịp & Công suất", "⏱\ufe0f Clock & Power");
		action("hud.loadsub", "Tổng tải mọi engine", "Total load across all engines");
		action("type.igpu", "iGPU - Card tích hợp", "iGPU - Integrated graphics");
		action("type.dgpu", "dGPU - Card rời", "dGPU - Discrete graphics");
		action("susp.text", "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)", "\ud83d\udca4 Sleeping (power saving)");
		action("src.badge", "ⓘ Nguồn dữ liệu", "ⓘ Data sources");
		action("btn.google", "Tra cứu trên Google để đối chiếu thông số chuẩn", "Search on Google to verify the standard specs");
		action("btn.google.tip", "Bấm vào đây để mở Google tìm kiếm và đối chiếu thông số kỹ thuật chuẩn xác từ các nguồn uy tín trên web", "Click here to open Google and cross-check the exact technical specifications from reputable sources on the web");
		action("fmt.vendor", "Hãng: {0}", "Vendor: {0}");
		action("fmt.pci", "PCI ID: {0}", "PCI ID: {0}");
		action("fmt.state", "● {0}", "● {0}");
		action("fmt.power", "⚡ {0}", "⚡ {0}");
		action("fb.name", "Card đồ họa chưa nhận diện tên", "Graphics card name not recognized");
		action("fb.notreported", "Chưa báo cáo", "Not reported");
		action("fb.vendor", "Hãng chưa nhận diện", "Vendor not recognized");
		action("fb.pciunread", "chưa đọc được", "unreadable");
		action("fb.noreading", "Chưa có số đo", "No reading yet");
		action("fb.undetermined", "Hãng chưa công bố - bấm \ud83d\udd0d Google để đối chiếu", "Not published - use \ud83d\udd0d Google to verify");
		action("fb.syncing", "Đang đồng bộ cảm biến", "Syncing sensors");
		action("fb.syncingshort", "Đang đồng bộ", "Syncing");
		action("fb.boost", "Tăng tốc động", "Dynamic Boost");
		action("block.compute.title", "Vi xử lý, Silicon & Nhân đồ họa", "Compute, Silicon & Graphics cores");
		action("block.compute.abbr", "Compute · Architecture", "Compute · Architecture");
		action("block.compute.explain", "Nhóm thông số về \"bộ não\" của card đồ họa: số nhân, TMU / ROP, sức mạnh tính toán, thế hệ chip, xung nhịp, đường truyền, mức điện và số bóng bán dẫn. Đây là phần quyết định card mạnh hay yếu. Rê chuột vào từng dòng bên dưới để xem giải thích.", "The group of specs about the graphics card's \"brain\": cores, TMUs / ROPs, computing power, chip generation, clock speed, data connection, power level and transistor count. This decides whether the card is strong or weak. Hover over each row below for an explanation.");
		action("block.compute.tech", "Nhóm thông số kiến trúc silicon quyết định năng lực tính toán thô của GPU: ALU, TMU / ROP, FP32, kiến trúc và tiến trình, xung nhịp, bus, TDP, số bóng bán dẫn.", "The group of silicon-architecture specs that decide the raw compute power of the GPU: ALUs, TMU / ROP, FP32, architecture and process, clocks, bus, TDP and transistor count.");
		action("block.memory.title", "Bộ nhớ, Băng thông & Điện năng", "Memory, Bandwidth & Power");
		action("block.memory.abbr", "VRAM · ECC · Bus · TGP · PCIe", "VRAM · ECC · Bus · TGP · PCIe");
		action("block.memory.explain", "Nhóm thông số về \"kho chứa\" và \"đường ống\" của card đồ họa: loại và dung lượng bộ nhớ, khả năng sửa lỗi ECC, độ rộng đường truyền, mức điện năng (TGP) và khe kết nối PCIe. Rê chuột vào từng dòng bên dưới để xem giải thích.", "The group of specs about the card's \"warehouse\" and \"pipes\": memory type and size, ECC error correction, bus width, power level (TGP) and the PCIe link. Hover over each row below for an explanation.");
		action("block.memory.tech", "Nhóm thông số hệ thống bộ nhớ và cấp nguồn: loại / dung lượng VRAM, ECC, bus và băng thông lý thuyết, dải TGP, giao tiếp PCIe.", "The memory-subsystem and power-delivery group: VRAM type / capacity, ECC, bus and theoretical bandwidth, TGP range, PCIe interface.");
		action("blk.ai", "AI, MEDIA CODEC & CHỨNG CHỈ ISV", "AI, MEDIA CODECS & ISV CERTIFICATION");
		action("block.ai.title", "AI, Media Codec & Chứng chỉ ISV", "AI, Media Codecs & ISV certification");
		action("block.ai.abbr", "AI TOPS · NVENC / QSV / VCN · API · ISV", "AI TOPS · NVENC / QSV / VCN · API · ISV");
		action("block.ai.explain", "Nhóm thông số về \"kỹ năng đặc biệt\" của card: sức mạnh AI, bộ mã hóa / giải mã video, cổng xuất hình, các thư viện đồ họa và AI hỗ trợ, cùng chứng chỉ phần mềm chuyên nghiệp. Rê chuột vào từng dòng để xem giải thích.", "The group of specs about the card's \"special skills\": AI power, video encoders / decoders, display outputs, supported graphics and AI libraries, and professional software certification. Hover over each row for an explanation.");
		action("block.ai.tech", "Năng lực tăng tốc chuyên dụng: AI TOPS (INT8 / FP8 sparse theo hãng công bố), engine media phần cứng, chuẩn hiển thị, API đồ họa (DirectX / Vulkan / OpenGL / OpenCL), Compute Capability CUDA, framework AI và chứng nhận ISV.", "Dedicated acceleration: AI TOPS (INT8 / FP8 sparse as published), hardware media engines, display standards, graphics APIs (DirectX / Vulkan / OpenGL / OpenCL), CUDA Compute Capability, AI frameworks and ISV certification.");
		action("lbl.tensor", "Nhân AI (Tensor)", "AI cores (Tensor)");
		action("lbl.membw", "Bus | Băng thông", "Bus | Bandwidth");
		action("lbl.ecc", "Sửa lỗi ECC", "ECC error correction");
		action("lbl.tgp", "Dải điện năng TGP", "TGP power range");
		action("lbl.display", "Xuất hình", "Display outputs");
		action("lbl.aifw", "Framework AI", "AI frameworks");
		action("lbl.isv", "Chứng chỉ ISV", "ISV certification");
		action("ws.badge", "\ud83c\udfc5 WORKSTATION · ISV", "\ud83c\udfc5 WORKSTATION · ISV");
		action("drv.missing.sub", "Cài driver chính hãng (NVIDIA / AMD / Intel) để mở khóa đầy đủ thông số trực tiếp, xung nhịp và tăng tốc phần cứng.", "Install the official driver (NVIDIA / AMD / Intel) to unlock live specs, clocks and hardware acceleration.");
		action("btn.lookup", "Tra cứu trực tuyến để đối chiếu thông số chuẩn", "Look up the official specs online");
		action("tensor.title", "Nhân AI chuyên dụng (Tensor / XMX / AI Accelerator)", "Dedicated AI cores (Tensor / XMX / AI Accelerator)");
		action("tensor.abbr", "Tensor Cores · XMX · AI Accelerators", "Tensor Cores · XMX · AI Accelerators");
		action("tensor.explain", "Giống một tổ \"thợ tính nhẩm siêu tốc\" chỉ chuyên làm phép nhân bảng lớn. Nhờ họ, máy có thể làm nét ảnh game (DLSS / XeSS), lọc tiếng ồn micro, xóa phông camera hay chạy AI tạo ảnh mà không làm chậm phần còn lại.", "Like a team of \"lightning-fast mental-math workers\" who only multiply big tables. Thanks to them the PC can sharpen game images (DLSS / XeSS), clean microphone noise, blur the webcam background or run image-generating AI without slowing everything else.");
		action("tensor.tech", "Khối nhân ma trận (Matrix Multiply-Accumulate) chuyên dụng, xử lý FP16 / BF16 / INT8 / FP8 với thông lượng gấp nhiều lần ALU thường. Thế hệ (Gen) quyết định định dạng số hỗ trợ: Gen 3 (Ampere) thêm TF32 / Sparsity, Gen 4 (Ada) thêm FP8, Gen 5 (Blackwell) thêm FP4.", "Dedicated matrix multiply-accumulate units for FP16 / BF16 / INT8 / FP8 at many times the throughput of regular ALUs. The generation decides supported number formats: Gen 3 (Ampere) adds TF32 / sparsity, Gen 4 (Ada) adds FP8, Gen 5 (Blackwell) adds FP4.");
		action("membw.title", "Độ rộng Bus & Băng thông bộ nhớ", "Memory bus width & bandwidth");
		action("membw.abbr", "Memory Bus · Bandwidth (GB/s)", "Memory Bus · Bandwidth (GB/s)");
		action("membw.explain", "Như một xa lộ nối nhà kho (VRAM) với xưởng (nhân GPU). Bus là số làn xe, băng thông là tổng số xe chạy qua mỗi giây. Đường càng rộng thì texture 4K và mô hình AI càng ít bị \"kẹt xe\".", "Like a highway between the warehouse (VRAM) and the workshop (GPU cores). Bus width is the number of lanes, bandwidth is how many cars pass each second. The wider the road, the less 4K textures and AI models get \"stuck in traffic\".");
		action("membw.tech", "Băng thông lý thuyết = (độ rộng bus ÷ 8) × tốc độ dữ liệu hiệu dụng (Gbps). Quyết định tốc độ nạp texture, bộ đệm khung hình và trọng số mô hình AI; bus hẹp bù bằng bộ đệm L2 / Infinity Cache lớn.", "Theoretical bandwidth = (bus width ÷ 8) × effective data rate (Gbps). It sets how fast textures, frame buffers and AI model weights stream in; narrow buses are offset by large L2 / Infinity Cache.");
		action("ecc.title", "Bộ nhớ sửa lỗi ECC", "ECC error-correcting memory");
		action("ecc.abbr", "ECC · Error Correction Code", "ECC · Error Correction Code");
		action("ecc.explain", "Như một người soát chính tả luôn đọc lại từng trang trước khi in. Bộ nhớ ECC tự phát hiện và sửa các lỗi bit nhỏ, nên file render dài hàng giờ hay phép tính khoa học không bị hỏng giữa chừng. Card chơi game thường không cần.", "Like a proofreader who rereads every page before printing. ECC memory detects and fixes tiny bit errors, so hours-long renders or scientific calculations don't get corrupted halfway. Gaming cards usually don't need it.");
		action("ecc.tech", "Mã sửa lỗi (SECDED) trên VRAM: phát hiện 2 bit, sửa 1 bit sai do nhiễu / tia vũ trụ. Có trên card Workstation / Data Center (bật trong NVIDIA Control Panel, đổi lại mất ~6% dung lượng hoặc băng thông). GDDR6 / GDDR6X còn có EDR (phát hiện lỗi đường truyền) nhưng không phải ECC đầy đủ.", "SECDED error-correcting code on VRAM: detects 2-bit and corrects 1-bit errors from noise / cosmic rays. Present on Workstation / Data Center cards (enabled in NVIDIA Control Panel, costing ~6% capacity or bandwidth). GDDR6 / GDDR6X also have EDR (link error detection) but that is not full ECC.");
		action("tgp.title", "Dải điện năng TGP", "TGP power range");
		action("tgp.abbr", "TGP · Tổng công suất đồ họa · Tăng tốc động", "TGP · Total Graphics Power · Dynamic Boost");
		action("tgp.explain", "Giống \"định mức xăng\" mà hãng laptop cấp cho card đồ họa. Cùng một tên card, mỗi mẫu máy có thể đặt TGP khác nhau nên xung và sức tính thực tế khác nhau.", "Like the \"fuel allowance\" the laptop maker gives the graphics card. The same card name can have a different TGP in each laptop model, so real clocks and performance differ.");
		action("tgp.tech", "Total Graphics Power: tổng công suất cấp cho GPU + VRAM. Trên laptop, nhà sản xuất chọn mức TGP trong dải hãng GPU cho phép; Dynamic Boost chuyển thêm điện từ CPU sang GPU khi chơi game. Mức đang áp dụng đọc được qua NVML (NVIDIA) khi driver có.", "Total Graphics Power: total power delivered to GPU + VRAM. On laptops the OEM picks a TGP within the GPU vendor's allowed range; Dynamic Boost shifts extra power from CPU to GPU in games. The active limit is read via NVML (NVIDIA) when the driver is present.");
		action("display.title", "Chuẩn xuất hình", "Display output standards");
		action("display.abbr", "DisplayPort · HDMI", "DisplayPort · HDMI");
		action("display.explain", "Như \"cỡ ống nước\" dẫn hình ảnh ra màn hình. Chuẩn càng mới thì càng chở được màn hình độ phân giải cao, tần số quét cao (4K 144Hz, 8K) mà không phải nén hình.", "Like the \"pipe size\" carrying images to the screen. Newer standards carry higher resolutions and refresh rates (4K 144Hz, 8K) without compressing the picture.");
		action("display.tech", "Chuẩn tối đa mà bộ điều khiển hiển thị của GPU hỗ trợ (DP 1.4a HBR3 32.4 Gbps, DP 2.1 UHBR tới 80 Gbps, HDMI 2.1 FRL 48 Gbps). Cổng thực tế trên laptop do nhà sản xuất nối dây (có thể qua iGPU khi chạy Optimus).", "Maximum standard supported by the GPU display controller (DP 1.4a HBR3 32.4 Gbps, DP 2.1 UHBR up to 80 Gbps, HDMI 2.1 FRL 48 Gbps). Physical ports on a laptop depend on OEM wiring (may route through the iGPU under Optimus).");
		action("aifw.title", "Framework AI hỗ trợ", "Supported AI frameworks");
		action("aifw.abbr", "DirectML · ONNX Runtime · CUDA / TensorRT · OpenVINO · ROCm", "DirectML · ONNX Runtime · CUDA / TensorRT · OpenVINO · ROCm");
		action("aifw.explain", "Giống như các \"ngôn ngữ\" mà phần mềm AI dùng để ra lệnh cho card. Card hiểu càng nhiều ngôn ngữ thì càng nhiều ứng dụng AI (Stable Diffusion, Copilot, Topaz, DaVinci...) tận dụng được nó.", "Like the \"languages\" AI software uses to give orders to the card. The more languages the card understands, the more AI apps (Stable Diffusion, Copilot, Topaz, DaVinci...) can use it.");
		action("aifw.tech", "DirectML (DirectX 12) là lớp AI chung của Windows; ONNX Runtime chạy mô hình qua DirectML / CUDA / OpenVINO; CUDA / cuDNN / TensorRT chỉ có trên NVIDIA; OpenVINO tối ưu cho Intel; ROCm / HIP cho AMD (giới hạn theo dòng card).", "DirectML (DirectX 12) is Windows' common AI layer; ONNX Runtime runs models via DirectML / CUDA / OpenVINO; CUDA / cuDNN / TensorRT are NVIDIA-only; OpenVINO targets Intel; ROCm / HIP targets AMD (limited by card family).");
		action("isv.title", "Chứng chỉ phần mềm chuyên nghiệp (ISV)", "Professional software certification (ISV)");
		action("isv.abbr", "ISV · Independent Software Vendor Certification", "ISV · Independent Software Vendor Certification");
		action("isv.explain", "Như \"tem kiểm định\" mà các hãng phần mềm kỹ thuật (Autodesk, Dassault, Adobe...) dán lên card sau khi thử nghiệm kỹ. Có tem này thì phần mềm thiết kế chạy ổn định, ít lỗi hiển thị và được hãng hỗ trợ khi có sự cố.", "Like a \"quality seal\" that engineering software makers (Autodesk, Dassault, Adobe...) put on a card after thorough testing. With it, design software runs stably with fewer display glitches and the vendor supports you when issues arise.");
		action("isv.tech", "Card Workstation (Quadro / T-series / RTX A / RTX Ada / Radeon Pro) dùng driver Studio / Enterprise được kiểm định với từng phiên bản phần mềm ISV, hỗ trợ OpenGL chuyên dụng, 10-bit color, ECC (tùy dòng). Card GeForce / Radeon RX không có chứng chỉ này.", "Workstation cards (Quadro / T-series / RTX A / RTX Ada / Radeon Pro) use Studio / Enterprise drivers validated against each ISV software release, with professional OpenGL, 10-bit color and ECC (model-dependent). GeForce / Radeon RX cards lack this certification.");
		action("tier.title", "Tầng tra cứu thông số", "Spec lookup tier");
		action("tier.abbr", "Tầng 1 PCI ID · Tầng 2 Regex · Tầng 3 Tham chiếu", "Tier 1 PCI ID · Tier 2 Regex · Tier 3 Reference");
		action("tier.explain", "Cho biết phần mềm nhận ra card của bạn bằng cách nào: Tầng 1 là khớp đúng \"số căn cước\" của chip (chính xác nhất); Tầng 2 là nhận theo tên; Tầng 3 là ước lượng theo đời kiến trúc - các con số khi đó là danh định, nên bấm \ud83d\udd0d Google để đối chiếu.", "Shows how the app recognized your card: Tier 1 matches the chip's \"ID card\" exactly (most accurate); Tier 2 matches by name; Tier 3 estimates from the architecture generation - numbers are then nominal, so use \ud83d\udd0d Google to verify.");
		action("tier.tech", "Tầng 1: tra PCI Vendor/Device ID (không phân biệt hoa thường) trong cơ sở dữ liệu nhúng. Tầng 2: bộ khớp Regex tên thương mại (T1200, RTX A####, Ada, Radeon ###M, Arc, Adreno X1, Apple M). Tầng 3: suy diễn hồ sơ kiến trúc từ dải Device ID / từ khóa, gắn cờ [REF - Tham chiếu danh định].", "Tier 1: PCI Vendor/Device ID lookup (case-insensitive) in the embedded database. Tier 2: commercial-name Regex matcher (T1200, RTX A####, Ada, Radeon ###M, Arc, Adreno X1, Apple M). Tier 3: architecture-profile inference from Device ID ranges / keywords, flagged [REF - Nominal reference].");
		action("isvbadge.title", "Card đồ họa Workstation", "Workstation graphics card");
		action("isvbadge.abbr", "Workstation · ISV Certified", "Workstation · ISV Certified");
		action("isvbadge.explain", "Card này thuộc dòng chuyên nghiệp dành cho kỹ sư, kiến trúc sư, dựng phim: ưu tiên ổn định và chính xác hơn tốc độ chơi game.", "This card belongs to the professional line for engineers, architects and video editors: it values stability and accuracy over gaming speed.");
		action("isvbadge.tech", "Nhận diện theo PCI ID / tên (Quadro, T-series, RTX A, RTX Ada, Radeon Pro). Đi kèm driver Enterprise, chứng chỉ ISV, hỗ trợ ECC / 10-bit / Mosaic tùy dòng.", "Identified by PCI ID / name (Quadro, T-series, RTX A, RTX Ada, Radeon Pro). Comes with Enterprise drivers, ISV certification and ECC / 10-bit / Mosaic support depending on model.");
		action("drvmissing.title", "Chưa cài driver đồ họa", "Graphics driver not installed");
		action("drvmissing.abbr", "Microsoft Basic Display Adapter · PnP", "Microsoft Basic Display Adapter · PnP");
		action("drvmissing.explain", "Card vẫn có trong máy nhưng Windows chỉ đang dùng \"tài xế tạm\" để hiện hình cơ bản. Giống như chiếc xe đua chỉ được chạy số 1: không tăng tốc video, không chơi game mượt, không đọc được xung nhịp hay nhiệt độ. Hãy cài driver chính hãng.", "The card is in the PC but Windows only uses a \"temporary driver\" to show a basic picture. Like a race car stuck in first gear: no video acceleration, no smooth gaming, no clock or temperature readings. Install the official driver.");
		action("drvmissing.tech", "Thiết bị được tìm thấy qua quét PnP (Win32_PnPEntity, lớp Display) bằng PCI Vendor/Device ID nhưng chưa nạp driver WDDM của hãng - Windows dùng Microsoft Basic Display Adapter (không có D3D12 phần cứng, NVML, ADLX, Quick Sync). Thông số hiển thị lấy từ cơ sở dữ liệu theo PCI ID.", "The device was found by a PnP scan (Win32_PnPEntity, Display class) by PCI Vendor/Device ID but the vendor WDDM driver is not loaded - Windows uses Microsoft Basic Display Adapter (no hardware D3D12, NVML, ADLX, Quick Sync). Displayed specs come from the database by PCI ID.");
		action("lbl.boardvendor", "Hãng sản xuất card", "Board manufacturer");
		action("lbl.vbios", "BIOS card (VBIOS)", "Video BIOS (VBIOS)");
		action("boardvendor.title", "Hãng sản xuất card (Subsystem Vendor)", "Board manufacturer (Subsystem Vendor)");
		action("boardvendor.abbr", "PCI SUBSYS", "PCI SUBSYS");
		action("boardvendor.tech", "Mã PCI của card gồm hãng chip (VEN) và hãng làm bo mạch / máy (Subsystem Vendor, 4 số cuối của SUBSYS). Cùng một chip NVIDIA / AMD / Intel, mỗi hãng (Dell, ASUS, MSI...) làm bo mạch, tản nhiệt và BIOS card riêng.", "A card's PCI ID holds the chip maker (VEN) and the board / system maker (Subsystem Vendor, last 4 digits of SUBSYS). For the same NVIDIA / AMD / Intel chip, each maker (Dell, ASUS, MSI...) builds its own board, cooler and card BIOS.");
		action("boardvendor.explain", "Như chiếc xe: động cơ của một hãng, còn khung xe và nội thất do hãng khác lắp ráp.", "Like a car: the engine comes from one maker, the body and interior are built by another.");
		action("vbios.title", "Phiên bản BIOS card đồ họa (VBIOS)", "Video BIOS version (VBIOS)");
		action("vbios.abbr", "VBIOS", "VBIOS");
		action("vbios.tech", "Phần mềm điều khiển nằm sẵn trong chip nhớ của card, đặt xung, điện áp, quạt và giới hạn công suất. Chuỗi phiên bản đọc từ thông tin driver Windows lưu cho thiết bị (giống GPU-Z hiển thị).", "Firmware stored on the card's own flash chip that sets clocks, voltages, fans and power limits. The version string is read from the information Windows keeps for the device driver (as GPU-Z shows).");
		action("vbios.explain", "Như \"bộ não khởi động\" riêng của card, chạy trước cả driver.", "Like the card's own \"boot brain\", running even before the driver.");
		action("lbl.vrammaker", "Hãng chip nhớ VRAM", "VRAM memory vendor");
		action("vrammaker.title", "Hãng sản xuất chip nhớ của card", "Graphics memory chip vendor");
		action("vrammaker.abbr", "Memory Vendor · NvAPI", "Memory Vendor · NvAPI");
		action("vrammaker.tech", "Các chip nhớ GDDR gắn trên card do hãng khác làm (Samsung, Micron, SK Hynix...). Cùng một mẫu card có thể dùng chip của hãng khác nhau; driver NVIDIA đọc được hãng thật của card trong máy này.", "The GDDR memory chips on the card are made by another company (Samsung, Micron, SK Hynix...). The same card model may use different vendors; the NVIDIA driver reports the real one on this card.");
		action("vrammaker.explain", "Như hãng sản xuất lốp xe gắn trên một mẫu ô tô.", "Like the tyre brand fitted to a car model.");
		action("lbl.throttle", "Lý do hạ xung (thời gian thực)", "Throttle reason (live)");
		action("throttle.title", "Lý do hạ xung - PerfCap Reason", "Throttle reason - PerfCap Reason");
		action("throttle.abbr", "NVML · Clocks Event Reasons", "NVML · Clocks Event Reasons");
		action("throttle.tech", "Driver NVIDIA báo vì sao card đang chạy dưới xung tối đa: Power = chạm giới hạn công suất (TGP), Thermal = chạm ngưỡng nhiệt, HW Slowdown = phần cứng chủ động hạ, Idle = card đang nghỉ.", "The NVIDIA driver reports why the card runs below its maximum clock: Power = power limit (TGP) reached, Thermal = temperature limit reached, HW Slowdown = hardware-initiated slowdown, Idle = the card is idle.");
		action("throttle.explain", "Như đèn báo trên xe cho biết vì sao xe đang tự giảm tốc.", "Like a dashboard light telling you why the car is slowing itself down.");
		return list;
	}

	private static void E(string key, string icon, string titleVi, string titleEn, string abbr, string techVi, string techEn, string plainVi, string plainEn, string srcVi, string srcEn, string hintVi, string hintEn)
	{
		Add(new HelpEntry(key, icon, B(titleVi, titleEn), abbr, B(techVi, techEn), B(plainVi, plainEn), "OS", B(srcVi, srcEn)));
		SetHint(key, hintVi, hintEn);
	}

	private static void BuildToolsEntries()
	{
		E("tools.reset", "↺", "Đặt lại trạng thái kiểm tra", "Reset test status", "Reset", "Xóa các dấu ✓ / cảnh báo của 6 hạng mục và đưa bộ đếm tiến độ về 0 / 6. Không thay đổi bất kỳ cài đặt nào của máy.\nCách dùng: bấm khi muốn bắt đầu một máy mới hoặc kiểm tra lại từ đầu.", "Clears the ✓ / warning marks of the 6 items and sets the progress counter back to 0 / 6. It changes no setting on the PC.\nHow to use: click it when starting on a new machine or when you want to test again from scratch.", "Như xóa bảng điểm để chấm lại từ đầu.", "Like wiping the scoreboard to score again from zero.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chỉ xóa kết quả hiển thị trong phiên này.", "Only clears the results shown in this session.");
		E("tools.screen", "\ud83d\udda5", "Test màn hình toàn màn hình", "Full-screen display test", "Dead pixel · Backlight", "Phủ kín màn hình bằng một màu thuần (Đen, Trắng, Đỏ, Xanh lá, Xanh dương, Vàng, Xám) và không vẽ chữ hay khung nào, để lộ điểm chết, điểm kẹt sáng, sọc, ố màu và hở sáng viền.\nCách dùng: bấm một ô màu tròn để mở thẳng màu đó, hoặc bấm \"Bắt đầu test toàn màn hình\" → bấm phím 1–7 hoặc chuột trái / phải để đổi màu → Esc để thoát. Soi nền Đen để tìm hở sáng, nền Trắng và Xám để tìm điểm chết.", "Fills the whole screen with one solid colour (Black, White, Red, Green, Blue, Yellow, Grey) and draws no text or frame, exposing dead pixels, stuck pixels, streaks, tints and edge backlight bleed.\nHow to use: click a round colour dot to open that colour, or click \"Start full-screen test\" → press keys 1–7 or left / right mouse button to change colour → Esc to exit. Check Black for backlight bleed, White and Grey for dead pixels.", "Như đưa tờ giấy trắng / đen sát mắt để tìm vết bẩn: màn hình càng trơn một màu thì lỗi càng lộ rõ.", "Like holding a plain white or black sheet close to your eyes to find stains: the plainer the colour, the clearer a defect shows.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Bấm ô màu để soi từng màu; Esc để thoát.", "Click a colour to inspect it; Esc exits.");
		E("tools.keyboard", "⌨", "Test bàn phím (Full 104 phím)", "Keyboard test (full 104 keys)", "Full · NKRO", "Hiện sơ đồ bàn phím đầy đủ 3 cụm (chính, điều hướng, phím số). Mỗi phím bấm được ghi nhận sẽ đổi sang xanh lá; phân biệt Enter chính với Enter phím số. Ô đếm cho biết số phím nhận được và số phím bấm giữ đồng thời tối đa (NKRO / rollover).\nCách dùng: bấm \"Mở kiểm tra bàn phím\" → bấm lần lượt từng phím từ F1–F12 xuống hàng Space → phím nào còn trắng ở danh sách \"chưa nhận\" là phím có thể liệt. Bàn phím laptop không có cụm phím số thì các phím đó sẽ không sáng.", "Shows the full keyboard map in 3 clusters (main, navigation, numpad). Every key press that is registered turns green; the main Enter is told apart from the numpad Enter. The counters show how many keys were received and the maximum number held down at once (NKRO / rollover).\nHow to use: click \"Open keyboard test\" → press every key from F1–F12 down to the Space row → any key still listed as \"not received\" may be dead. A laptop without a numpad will simply not light those keys.", "Như điểm danh cả lớp: ai được gọi tên (bấm phím) mà không trả lời thì phím đó có vấn đề.", "Like a class roll call: any key that is called (pressed) but does not answer may be faulty.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Một chế độ duy nhất: bấm đủ phím trên máy, phím chưa nhận sẽ được liệt kê.", "One single mode: press every key; the keys not yet received are listed.");
		E("tools.mouse", "\ud83d\uddb1", "Test chuột & Touchpad", "Mouse & touchpad test", "Drag · Right-click · Scroll", "Gồm 3 bài thử: kéo khối xanh vào ô đích (kiểm tra nút trái và độ mượt con trỏ), bấm chuột phải vào ô vàng, cuộn 2 chiều. Đồng thời tự phát hiện công tắc \"dội nút\" (hai lần nhấn cách nhau dưới 80 ms).\nCách dùng: bấm \"Mở kiểm tra Chuột & Touchpad\" → hoàn thành lần lượt 3 bài → nếu hiện cảnh báo dội nút thì công tắc chuột hoặc phím touchpad có thể đã mòn.", "Three tasks: drag the blue block to the target (tests the left button and pointer smoothness), right-click the yellow box, scroll both ways. It also detects switch \"chatter\" (two clicks less than 80 ms apart).\nHow to use: click \"Open mouse & touchpad test\" → complete the 3 tasks → a chatter warning suggests a worn mouse switch or touchpad button.", "Như thử một cây bút: viết, gạch, tô — nếu nét bị đứt quãng hoặc ra hai nét khi chỉ chạm một lần thì bút có vấn đề.", "Like trying a pen: write, underline, colour — if lines break up or double when you tap once, the pen has a problem.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "3 bài thử + tự phát hiện nháy đúp do công tắc mòn.", "3 tasks + automatic detection of double-clicks from a worn switch.");
		E("tools.speaker", "\ud83d\udd0a", "Test loa Stereo", "Stereo speaker test", "L / R / L+R", "Phát đoạn âm thanh mẫu riêng cho loa trái, loa phải rồi cả hai loa để kiểm tra đúng kênh, cân bằng âm lượng và tiếng có rè không.\nCách dùng: đặt âm lượng dưới 70% → bấm Loa trái / Loa phải / Cả hai → nghe tiếng có ra đúng bên, hai bên có to đều và có rè không → bấm Dừng để tắt.", "Plays a sample sound on the left speaker, the right speaker, then both, to check the channels, the volume balance and any crackling.\nHow to use: keep the volume below 70% → click Left / Right / Both → listen for the correct side, an even level and no crackle → click Stop to end.", "Như thử đàn từng dây một: dây nào kêu rè hoặc lệch tông là dây đó hỏng.", "Like trying a guitar string by string: a string that buzzes or sounds off is the faulty one.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Phát thử từng bên loa rồi cả hai loa để nghe đúng bên và không rè.", "Play each side, then both, to hear the correct side and no crackle.");
		E("tools.mic", "\ud83c\udfa4", "Test Micro (VU meter & nghe lại)", "Microphone test (VU meter & playback)", "VU · Record", "Thu âm ngắn ngay trong bộ nhớ RAM (không lưu thành tệp), hiện thanh mức tín hiệu 28 vạch, tự xác nhận khi bắt được giọng nói rõ (trên 8%) và phát lại để nghe độ trong, độ ồn nền.\nCách dùng: bấm \"Ghi âm & nghe lại\" → nói vài câu gần micro → xem thanh tín hiệu nhảy → nghe lại bản thu. Nút \"Sound Settings\" mở cài đặt âm thanh của Windows để chọn đúng micro.", "Records a short clip in RAM only (no file is saved), shows a 28-bar signal meter, confirms automatically when clear speech is picked up (above 8%) and plays it back so you can judge clarity and background noise.\nHow to use: click \"Record & play back\" → speak a few sentences near the mic → watch the meter jump → listen to the playback. \"Sound Settings\" opens the Windows sound settings to pick the right microphone.", "Như nói vào máy ghi âm rồi bấm nghe lại ngay: nghe được rõ giọng mình thì micro tốt.", "Like speaking into a voice recorder and playing it straight back: if your voice is clear, the microphone is fine.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Bản thu chỉ nằm trong RAM và mất khi đóng cửa sổ.", "The recording lives only in RAM and is gone when the window closes.");
		E("tools.camera", "\ud83d\udcf7", "Test Camera / Webcam", "Camera / webcam test", "Camera · Privacy", "Mở ứng dụng Camera của Windows để xem hình thật (độ nét, màu, sọc, đốm). Nút \"Quyền Camera\" mở cài đặt quyền riêng tư để bật / tắt quyền truy cập camera cho ứng dụng.\nCách dùng: bấm \"Mở Windows Camera\" → nhìn hình trực tiếp → nếu đen hoặc báo lỗi, bấm \"Quyền Camera\" kiểm tra xem camera có bị tắt không.", "Opens the Windows Camera app to see the real picture (sharpness, colour, streaks, speckles). \"Camera privacy\" opens the privacy settings to switch camera access on or off for apps.\nHow to use: click \"Open Windows Camera\" → look at the live picture → if it is black or shows an error, click \"Camera privacy\" to check whether the camera is blocked.", "Như soi gương: nhìn hình có rõ, đúng màu, không vết bẩn là được.", "Like looking in a mirror: the picture should be sharp, true in colour and free of marks.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Dùng ứng dụng Camera có sẵn của Windows để xem hình.", "Uses the built-in Windows Camera app to view the picture.");
		E("tools.disk.map", "\ud83d\uddfa", "Bản đồ dung lượng ổ đĩa", "Disk space map", "Treemap", "Quét ổ đĩa hoặc thư mục rồi vẽ mỗi thư mục / tệp thành một khối, diện tích khối tỷ lệ với dung lượng nó chiếm. Khối to nhất chính là thứ đang chiếm nhiều chỗ nhất. Chỉ tính phần ĐÃ DÙNG, không vẽ vùng trống.\nCách dùng: chọn thẻ ổ đĩa (hoặc \"Chọn thư mục\") → bấm Quét → nhìn khối lớn nhất → nhấp đúp để phóng to vào trong, bấm chuột phải để mở thư mục trong Explorer hoặc chuyển vào Thùng rác (có hỏi xác nhận). Quét chạy ở mức ưu tiên thấp nên không làm chậm máy.", "Scans a drive or folder and draws every folder / file as a block whose area matches the space it uses. The biggest block is what takes the most space. Only USED space is counted; free space is not drawn.\nHow to use: pick a drive card (or \"Choose folder\") → click Scan → look at the biggest blocks → double-click to zoom in, right-click to open the folder in Explorer or send it to the Recycle Bin (with confirmation). The scan runs at low priority so it does not slow the PC.", "Như xếp tất cả đồ trong nhà thành các hộp: hộp nào to nhất là món đang chiếm nhiều chỗ nhất.", "Like packing everything in your house into boxes: the biggest box is what takes the most room.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Khối càng lớn càng chiếm nhiều dung lượng; nhấp đúp để xem bên trong.", "The bigger the block, the more space it uses; double-click to look inside.");
		E("tools.disk.drive", "\ud83d\udcbe", "Thẻ chọn ổ đĩa", "Drive cards", "C: · D: · USB", "Mỗi thẻ là một ổ đĩa của máy, hiện dung lượng trống / tổng và thanh mức đã dùng (xanh ít, vàng từ 80%, đỏ từ 90%).\nCách dùng: bấm vào thẻ để quét ngay ổ đĩa đó.", "Each card is one drive of the PC, showing free / total space and a usage bar (green low, amber from 80%, red from 90%).\nHow to use: click a card to scan that drive straight away.", "Như các tủ lưu trữ trong nhà: bấm vào tủ nào là mở tủ đó ra xem.", "Like the cupboards in your house: click one to open and look inside.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Bấm một thẻ để quét ngay ổ đó.", "Click a card to scan that drive immediately.");
		E("tools.disk.nav", "⇆", "Thanh điều hướng & đường dẫn", "Navigation & path bar", "Back · Up · Home", "Các nút ◀ ▶ đi lại giữa những nhánh đã xem, \"Lên 1 cấp\" về thư mục cha, \"Về gốc\" quay lại thư mục đã quét ban đầu. Ô đường dẫn hiện nhánh đang xem; \"Chọn thư mục\" để quét một thư mục bất kỳ; \"Dừng\" ngắt lần quét đang chạy; \"Mở thư mục\" mở mục đang chọn trong Explorer.\nCách dùng: sau khi phóng to vào một khối, dùng các nút này để quay ra mà không phải quét lại.", "The ◀ ▶ buttons move between branches you have viewed, \"Up one level\" goes to the parent folder, \"Home\" returns to the originally scanned folder. The path box shows the branch being viewed; \"Choose folder\" scans any folder; \"Stop\" interrupts a running scan; \"Open folder\" opens the selected item in Explorer.\nHow to use: after zooming into a block, use these buttons to go back without scanning again.", "Như nút Back / Lên / Trang chủ của trình duyệt khi lục tìm trong các thư mục.", "Like the Back / Up / Home buttons of a browser while digging through folders.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Quay lại, lên cấp hoặc về gốc mà không cần quét lại.", "Go back, up or home without rescanning.");
		E("tools.disk.filter", "\ud83d\udd0d", "Bộ lọc bản đồ", "Map filter", "*.mp4 · >1GB", "Chỉ hiện các tệp khớp điều kiện: đuôi tệp (*.mp4; *.iso), kích thước (>100MB; >1GB) hoặc từ khóa trong tên. Có thể ghép nhiều điều kiện bằng dấu chấm phẩy. Các nút nhanh: > 100 MB, > 1 GB, Video / Ảnh, ISO / Nén / EXE.\nCách dùng: gõ điều kiện rồi bấm Lọc (hoặc Enter); bấm \"Xóa lọc\" để trở lại toàn bộ.", "Shows only files that match: extension (*.mp4; *.iso), size (>100MB; >1GB) or a keyword in the name. Combine several conditions with semicolons. Quick buttons: > 100 MB, > 1 GB, Video / Images, ISO / Archives / EXE.\nHow to use: type a condition and click Filter (or press Enter); click \"Clear filter\" to see everything again.", "Như lọc đồ trong tủ theo loại: chỉ lấy ra các món \"nặng\" hoặc chỉ các món \"phim ảnh\".", "Like sorting a wardrobe by type: pull out only the heavy items or only the videos and photos.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Dùng nút nhanh \"> 1 GB\" để tìm ngay các tệp lớn nhất.", "Use the quick \"> 1 GB\" button to find the largest files at once.");
		E("tools.disk.depth", "☰", "Độ sâu bản đồ", "Map depth", "1–5 cấp", "Số tầng thư mục lồng nhau được vẽ trong một khối. 1 cấp chỉ hiện thư mục ngoài cùng; tăng lên để thấy cả thư mục con ngay trên bản đồ.\nCách dùng: bấm − để đơn giản hơn, bấm + để chi tiết hơn.", "How many levels of nested folders are drawn inside a block. 1 level shows only the outermost folders; raise it to see subfolders right on the map.\nHow to use: click − for a simpler map, + for more detail.", "Như độ phóng to của bản đồ: càng cao càng thấy nhiều ngõ ngách.", "Like the zoom of a map: the higher it is, the more side streets you see.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Mặc định 3 cấp là vừa đủ để thấy thư mục lớn.", "The default of 3 levels is enough to spot large folders.");
		E("tools.disk.table", "\ud83d\udccb", "Bảng thư mục / tệp lớn nhất", "Largest folders / files table", "Size · Share", "Liệt kê các mục trong nhánh đang xem, xếp từ lớn đến nhỏ: dung lượng, tỷ lệ so với cả nhánh (thanh + phần trăm), số tệp và đường dẫn. Kéo thanh chia giữa bản đồ và bảng để đổi chiều cao.\nCách dùng: nhìn các dòng đầu bảng để biết mục nào ngốn nhiều nhất; nhấp đúp vào thư mục để phóng to, nhấp đúp vào tệp để mở vị trí của nó.", "Lists the items of the branch being viewed from largest to smallest: size, share of the whole branch (bar + percent), file count and path. Drag the splitter between map and table to change the height.\nHow to use: look at the first rows to see what uses the most; double-click a folder to zoom in, double-click a file to open its location.", "Như bảng xếp hạng: đứng đầu bảng là món chiếm nhiều chỗ nhất.", "Like a leaderboard: the top row is what takes the most room.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Dòng trên cùng là mục chiếm nhiều dung lượng nhất.", "The top row is the item using the most space.");
		E("tools.clean.temp", "\ud83e\uddf9", "Dọn tệp tạm & bộ nhớ đệm", "Clean temp files & caches", "Temp · Cache", "Quét các nơi chứa tệp tạm an toàn: %TEMP%, Windows\\Temp, CrashDumps, báo cáo lỗi (WER) và bộ nhớ đệm đồ họa (D3DSCache). Bước 1 chỉ LIỆT KÊ, không xóa. Bước 2 chỉ xóa đúng danh sách đã quét, bỏ qua tệp đang được ứng dụng khác mở, không đụng dữ liệu cá nhân, không đi theo liên kết.\nCách dùng: chọn chế độ tuổi tệp → bấm \"1. Quét rác\" → xem kết quả theo nhóm → bấm \"2. Xóa tệp đã duyệt\" và xác nhận. Việc quét và xóa chạy ở mức ưu tiên nền nên máy vẫn dùng mượt.", "Scans the safe places that hold temporary files: %TEMP%, Windows\\Temp, CrashDumps, error reports (WER) and the graphics cache (D3DSCache). Step 1 only LISTS, it deletes nothing. Step 2 deletes exactly the scanned list, skipping files other apps have open, never touching personal data and never following links.\nHow to use: pick an age mode → click \"1. Scan junk\" → read the grouped results → click \"2. Delete reviewed files\" and confirm. Scanning and deleting run at background priority so the PC stays smooth.", "Như dọn rác trong nhà: trước hết gom lại xem có gì, rồi mới đem đi bỏ đúng những thứ đã xem.", "Like clearing household rubbish: first gather it and look, then throw out exactly what you looked at.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Quét trước, xem kết quả, rồi mới xóa; không tự xóa gì.", "Scan first, review, then delete; nothing is deleted automatically.");
		E("tools.clean.mode", "⏳", "Chế độ lọc tuổi tệp", "File-age mode", "1 giờ · Tất cả · 7 ngày", "An toàn: chỉ lấy tệp sửa đổi cách đây hơn 1 giờ. Tất cả tệp tạm không bị khóa: lấy cả tệp mới hơn (ứng dụng đang chạy có thể tạo lại). Chỉ tệp cũ hơn 7 ngày: dọn thận trọng, tệp lâu không chạm tới.\nCách dùng: dùng \"An toàn\" cho lần thường xuyên; chọn \"Chỉ tệp cũ hơn 7 ngày\" nếu muốn giữ lại nhiều nhất.", "Safe: only files modified more than 1 hour ago. All unlocked temp files: also newer files (running apps may recreate them). Only files older than 7 days: a cautious clean of files untouched for a long time.\nHow to use: use \"Safe\" for regular cleaning; pick \"Only files older than 7 days\" to keep the most.", "Như chỉ vứt đồ đã để ngoài sân lâu ngày, không động đến đồ vừa mới đặt xuống.", "Like throwing away only what has sat in the yard for a while and not what was just put down.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Mặc định \"An toàn\" là lựa chọn cẩn thận nhất cho dùng hằng ngày.", "The default \"Safe\" is the most careful choice for everyday use.");
		E("tools.clean.zalo", "\ud83d\udcac", "Quản lý dung lượng Zalo", "Zalo storage manager", "Zalo", "Quét sâu mọi ổ cứng (C:, D:, E:...), kết hợp tiến trình Zalo đang chạy và danh sách chương trình đã cài, để biết Zalo nằm ở đâu và thư mục con nào nặng nhất. Chỉ thư mục \"Zalo Received Files\" (tệp đã nhận) mới được chuyển vào Thùng rác, qua 2 bước xác nhận. Dữ liệu tin nhắn không bao giờ bị xóa.\nCách dùng: bấm \"Quét sâu Zalo (mọi ổ)\" → chọn một dòng → \"Mở vị trí\" để xem bằng Explorer, hoặc \"Đưa tệp đã nhận vào Thùng rác\" (nên đóng Zalo và sao lưu tệp cần giữ trước).", "Finds Zalo data folders on every drive and shows the size of each. Only the \"Zalo Received Files\" folder can be sent to the Recycle Bin, with a 2-step confirmation. Message data is never deleted.\nHow to use: click \"Scan Zalo folders\" → select a row → \"Open location\" to view it in Explorer, or \"Send received files to Recycle Bin\" (close Zalo and back up what you need first).", "Như xem tủ đồ Zalo chiếm bao nhiêu chỗ rồi chỉ dọn ngăn \"đồ được tặng\", không đụng ngăn \"thư từ\".", "Like checking how much room the Zalo cupboard takes and clearing only the \"gifts received\" shelf, not the \"letters\" shelf.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chỉ dọn tệp đã nhận, không động đến tin nhắn.", "Only received files are cleaned, never messages.");
		E("tools.clean.bin", "\ud83d\uddd1", "Thùng rác & Storage Sense", "Recycle Bin & Storage Sense", "Recycle Bin", "\"Làm trống Thùng rác Windows\" xóa vĩnh viễn mọi mục trong Thùng rác trên mọi ổ (có hỏi xác nhận). \"Storage Sense\" mở cài đặt dọn dẹp tự động của Windows.\nCách dùng: kiểm tra Thùng rác trước, rồi bấm làm trống để lấy lại dung lượng ngay.", "\"Empty Windows Recycle Bin\" permanently deletes everything in the Recycle Bin on every drive (with confirmation). \"Storage Sense\" opens Windows' automatic clean-up settings.\nHow to use: check the Recycle Bin first, then empty it to regain space immediately.", "Như đổ thùng rác ngoài cổng sau khi đã nhìn lần cuối xem có nhầm món gì không.", "Like emptying the bin outside after one last look for anything thrown away by mistake.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Xóa vĩnh viễn, không khôi phục được.", "Permanent deletion; it cannot be undone.");
		E("tools.update.switch", "\ud83d\udee1", "Công tắc chặn Windows Update", "Block Windows Update switch", "Policy · Services · Guard", "Một công tắc duy nhất: bật = chặn cập nhật Windows bằng nhiều lớp (chính sách nhóm, MDM, khóa dịch vụ, tắt 8 tác vụ nền, tác vụ Guard 30 phút tự áp lại). Tắt = khôi phục đúng cấu hình CA05 đã sao lưu. Công tắc luôn phản ánh trạng thái thật đọc từ Registry, dịch vụ và tác vụ.\nCách dùng: chạy CA05 bằng quyền Administrator → gạt công tắc → đợi thanh trạng thái báo xong → xem các viên kiểm tra chéo bên dưới.", "One single switch: on = Windows updates are blocked in several layers (group policy, MDM, locked services, 8 background tasks disabled, a 30-minute Guard task that re-applies it). Off = the configuration CA05 backed up is restored exactly. The switch always shows the real state read from the Registry, services and tasks.\nHow to use: run CA05 as Administrator → flip the switch → wait for the status bar to finish → read the cross-check chips below.", "Như khóa cửa nhiều lớp: gạt bật là khóa tất cả, gạt tắt là mở lại đúng như trước.", "Like a multi-layer door lock: on locks everything, off opens it exactly as before.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Cần quyền Administrator; mọi thay đổi đều có sao lưu để hoàn tác.", "Needs Administrator rights; every change is backed up so it can be undone.");
		E("tools.update.store", "\ud83d\uded2", "Vẫn cho Microsoft Store cập nhật", "Keep Microsoft Store updating", "Store · Defender", "Khi BẬT: chặn cập nhật Windows nhưng giữ cho Microsoft Store và định nghĩa Windows Defender hoạt động. Khi TẮT: chặn cứng toàn bộ, Store cũng không tải được. Đổi tùy chọn lúc đang chặn sẽ tự áp lại đúng chế độ.\nCách dùng: để BẬT nếu cần cài ứng dụng từ Store; TẮT nếu muốn chặn tuyệt đối.", "ON: Windows updates are blocked but the Microsoft Store and Windows Defender definitions keep working. OFF: a hard block of everything, the Store cannot download either. Changing the option while blocking re-applies the right mode automatically.\nHow to use: keep it ON if you need Store apps; turn it OFF for an absolute block.", "Như chặn xe tải vào khu phố nhưng vẫn cho xe giao hàng đi qua.", "Like banning lorries from a street while still letting delivery vans through.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "BẬT = chặn Windows Update nhưng Store vẫn tải được.", "ON = Windows Update blocked but the Store still downloads.");
		E("tools.update.check", "✅", "Kiểm tra chéo trạng thái chặn", "Block status cross-check", "Registry · Service · Task", "Các viên màu đối chiếu 6 lớp: Chính sách, Điều phối, Tác vụ nền, Store, Guard, Sao lưu. \"Kiểm tra lại\" đọc lại thực tế; \"Áp dụng lại chặn\" xuất hiện khi có lớp bị Windows bật lại; \"Chi tiết kỹ thuật\" hiện bản ghi từng giá trị.\nCách dùng: sau khi bật công tắc, mở \"Chi tiết kỹ thuật\" nếu muốn biết chính xác lớp nào đã áp dụng.", "The coloured chips cross-check 6 layers: Policy, Orchestration, Background tasks, Store, Guard, Backup. \"Re-check\" reads the real state again; \"Re-apply block\" appears when Windows switched a layer back on; \"Technical details\" shows each value.\nHow to use: after flipping the switch, open \"Technical details\" if you want to know exactly which layers were applied.", "Như bảng kiểm tra cuối ca: từng cửa đã khóa chưa, từng đèn đã tắt chưa.", "Like an end-of-shift checklist: has each door been locked and each light switched off?", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Xanh nghĩa là lớp đó đã áp dụng đúng.", "Green means that layer is applied correctly.");
		E("tools.version.lock", "\ud83d\udd12", "Khóa phiên bản Windows", "Windows version lock", "Target Release", "Giữ Windows ở một bản phát hành cố định (23H2, 24H2, 25H2, 26H2) để không bị nâng cấp lên bản lớn hơn. Ghi đồng thời vào Group Policy và MDM PolicyManager để có hiệu lực cả trên bản Home.\nCách dùng: bấm \"Khóa đúng bản hiện tại\" để giữ nguyên bản đang dùng, hoặc chọn một bản cụ thể; gạt công tắc để bật / tắt khóa.", "Pins Windows to a fixed release (23H2, 24H2, 25H2, 26H2) so it is not upgraded to a newer major version. It writes to both Group Policy and MDM PolicyManager so it works on Home editions too.\nHow to use: click \"Lock current version\" to keep the one in use, or choose a specific release; flip the switch to turn the lock on or off.", "Như dán nhãn \"giữ nguyên đời xe này\" để garage không tự đổi sang đời mới.", "Like a note saying \"keep this model year\" so the garage does not swap it for a newer one.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chỉ khóa nâng cấp bản lớn, không chặn bản vá nhỏ.", "Locks only major upgrades, not small patches.");
		E("tools.version.verify", "\ud83d\udd0e", "Kiểm tra thực tế bằng reg.exe", "Real check with reg.exe", "reg query · gpupdate", "Chạy chính công cụ reg.exe của Windows để đọc lại giá trị khóa ở Registry 64-bit và MDM, tránh tình trạng \"chặn ảo\" (giao diện báo khóa nhưng hệ thống không áp dụng). \"Ép nạp Policy\" chạy gpupdate; \"Chép lệnh CMD\" chép lệnh kiểm tra để tự chạy.\nCách dùng: bấm \"Kiểm tra thực tế ngay\" và đọc banner kết quả.", "Runs Windows' own reg.exe to re-read the lock values in the 64-bit Registry and MDM, avoiding a \"fake block\" (the UI says locked but the system did not apply it). \"Force policy refresh\" runs gpupdate; \"Copy CMD\" copies the check command to run yourself.\nHow to use: click \"Check now\" and read the result banner.", "Như gọi điện hỏi lại nhà máy xem lệnh đã thực sự được thi hành chưa, thay vì tin vào tờ giấy ghi nhận.", "Like phoning the factory to confirm the order was actually carried out instead of trusting the paperwork.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Đối chiếu giá trị thật trong hệ thống.", "Compares against the real values in the system.");
		E("tools.startup", "⚡", "Ứng dụng khởi động cùng Windows", "Windows startup applications", "Startup · Impact", "Quét các mục khởi động từ Registry Run và thư mục Startup; bật hoặc tắt mà không xóa cấu hình gốc theo chuẩn StartupApproved của Task Manager. Đánh giá mức độ ảnh hưởng (Cao, Trung bình, Thấp) đến thời gian bật máy.\nCách dùng: gạt công tắc để tắt các ứng dụng nặng không cần thiết giúp máy khởi động nhanh hơn.", "Scans startup items from Registry Run and Startup folders; enables or disables them cleanly via the Task Manager StartupApproved standard without deleting original commands. Estimates impact (High, Medium, Low) on boot time.\nHow to use: toggle off unnecessary heavy apps to speed up system boot.", "Như chọn hành lý cần mang theo ngay khi bước ra khỏi nhà, để túi không bị nặng.", "Like choosing what to carry right when leaving home so your bag is not heavy.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Tắt các ứng dụng ảnh hưởng Cao để máy mở nhanh hơn.", "Disable High-impact apps for faster Windows boot.");
		E("tools.bloatware", "\ud83e\uddf9", "Gỡ ứng dụng rác & phần mềm cài sẵn", "Bloatware & preinstalled app removal", "Bloatware · Clean", "Quét và gỡ bỏ các ứng dụng rác, bản dùng thử diệt virus (McAfee, Norton), game quảng cáo và tiện ích phụ của nhà sản xuất (OEM) thường cài sẵn trên laptop mới mua. Hỗ trợ gỡ êm trong nền cho cả gói UWP và Win32, kèm tính năng hoàn tác tải lại nếu lỡ xóa nhầm.\nCách dùng: bấm \"Quét ứng dụng\", chọn các mục đề xuất an toàn rồi bấm \"Gỡ các mục đã chọn\".", "Scans and uninstalls bloatware, trial antivirus software (McAfee, Norton), sponsored games and OEM manufacturer extras commonly bundled on newly purchased PCs. Supports quiet background uninstallation for both UWP and Win32, plus undo/reinstall support.\nHow to use: click \"Scan apps\", select recommended safe items and click \"Uninstall selected\".", "Như dọn dẹp các món đồ thừa trong nhà mới nhận bàn giao.", "Like clearing out promotional clutter from a newly furnished apartment.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Nên gỡ các bản diệt virus dùng thử để máy mượt hơn.", "Remove trial antivirus suites to keep Windows smooth.");
		E("tools.duplicate", "\ud83d\udd0d", "Tìm tệp trùng lặp và tệp lớn lâu không dùng", "Duplicate & stale large files finder", "Duplicate · Stale", "Tìm tệp trùng lặp nội dung 100% bằng cơ chế băm 3 tầng siêu tốc (kích thước -> băm cạnh -> SHA-256) và tìm các tệp dung lượng lớn (>100MB) không sửa đổi hay mở trong thời gian dài (>90 ngày). Hỗ trợ đưa vào Thùng rác an toàn.\nCách dùng: chọn thư mục -> bấm \"Quét\" -> chọn tự động giữ bản mới nhất -> xóa bản sao thừa.", "Finds 100% identical duplicate files using three-stage hashing (size match -> edge hash -> SHA-256) and locates large files (>100MB) unused or unmodified for a long time (>90 days). Deletes safely to Recycle Bin.\nHow to use: pick a folder -> click \"Scan\" -> choose auto-keep newest -> delete redundant copies.", "Như gom những món đồ mua thừa hoặc đồ để quên trong kho lâu ngày.", "Like finding duplicate household items or forgotten bulky boxes in storage.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Tệp được đưa vào Thùng rác, có thể khôi phục lại.", "Files are moved to Recycle Bin and can be restored.");
		E("tools.driverblock", "\ud83d\udee1", "Ngăn chặn driver tự cập nhật", "Prevent driver auto-updates", "Driver · Hardware ID", "Ngăn chặn Windows Update tự ý tải hoặc cài đè driver mới gây lỗi card đồ họa, âm thanh hay touchpad. Cho phép chặn toàn bộ driver qua Windows Update hoặc mở trình giả lập Device Manager để chặn TỪNG driver cụ thể theo mã phần cứng (Hardware ID) mà không làm ngắt thiết bị đang dùng.\nCách dùng: gạt công tắc để chặn tất cả, hoặc mở Device Manager Chặn Driver rồi bấm phải / nhấp đúp vào thiết bị cần khóa.", "Prevents Windows Update from automatically downloading or overwriting drivers that might break graphics, sound, or touchpads. Allows blocking all driver updates or opening the Device Manager simulator to block SPECIFIC drivers by Hardware ID without disabling working hardware.\nHow to use: toggle the master switch to block all, or open the Device Manager simulator and right-click/double-click any device to block.", "Như khóa không cho thợ tự ý thay linh kiện xe máy khi chưa hỏi ý kiến bạn.", "Like forbidding mechanics from swapping parts on your bike without asking first.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Nên chặn driver GPU hoặc âm thanh nếu Windows Update hay làm lỗi.", "Recommended for GPU or sound drivers if Windows Update causes issues.");
		E("tools.firewall", "\ud83e\uddf1", "Chặn ứng dụng truy cập mạng (Firewall)", "Block apps with Windows Firewall", "Outbound · Inbound · WhiteList", "Tạo quy tắc Windows Firewall (nhóm \"CA05 App Blocker\") để chặn hoặc cho phép từng tệp .exe kết nối mạng, theo chiều đi (Outbound) hoặc chiều đến (Inbound), cho cả 3 hồ sơ Domain/Private/Public. Chỉ hiển thị và sửa quy tắc do CA05 tạo. Chế độ danh sách trắng đặt mặc định chặn mọi kết nối chiều đi — chỉ ứng dụng có quy tắc \"Cho phép\" mới vào mạng; tắt chế độ sẽ khôi phục cài đặt gốc đã sao lưu.\nCách dùng: chọn tab chiều đi/chiều đến → bấm \"Thêm ứng dụng...\" (hoặc kéo thả .exe vào danh sách) → dùng các nút Bật/Tắt, Cho phép/Chặn, Xóa cho các dòng đã tích.", "Creates Windows Firewall rules (group \"CA05 App Blocker\") to block or allow individual .exe files from using the network, outbound or inbound, on all Domain/Private/Public profiles. Only rules created by CA05 are shown or changed. WhiteList mode sets the default outbound action to Block so only apps with an \"Allow\" rule can connect; turning it off restores the backed-up original settings.\nHow to use: pick the Outbound/Inbound tab → click \"Add application...\" (or drag .exe files onto the list) → use Enable/Disable, Allow/Block and Remove on the ticked rows.", "Như dặn bảo vệ tòa nhà: người có tên trong danh sách đen thì không cho ra cổng; bật danh sách trắng thì chỉ ai có thẻ mới được đi.", "Like telling the building guard who may not leave; with a whitelist, only people holding a pass may go out.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chặn phần mềm tự cập nhật / gửi dữ liệu mà không cần cài thêm gì.", "Stop apps from auto-updating or phoning home without extra software.");
		E("tools.printer.netscan", "\ud83d\udda8", "Tự tìm & cài máy in trong mạng (mọi hãng)", "Find & install network printers (any brand)", "9100 · IPP · LPR · WSD · mDNS", "Quét các mạng LAN / Wi-Fi đang kết nối (bỏ card ảo, VPN; mạng lớn chỉ quét dải /24 chứa máy này, tối đa 254 địa chỉ) tìm thiết bị mở cổng in 9100 (RAW/JetDirect), 631 (IPP), 515 (LPD), kèm máy in tự quảng bá qua WSD và mDNS. Hãng + model đọc qua SNMP (community public, chỉ đọc) và IPP; thiết bị không phải máy in bị loại; máy in đã có hàng đợi cùng IP được đánh dấu \"Đã cài\". Khi cài: tạo cổng Standard TCP/IP \"IP_<ip>\" (RAW 9100, hoặc LPR khi chỉ có 515) với driver đã có khớp model hoặc driver sẵn trong Windows; máy in hỗ trợ IPP mà không có driver thì dùng Microsoft IPP Class Driver. Không có driver phù hợp → báo \"cần driver của hãng\" kèm nút tìm driver, không cài driver chung chung.\nCách dùng: bấm \"Quét mạng\" → xem bảng (có thể bấm Dừng) → tích các máy in cần cài → \"Cài mục đã chọn\" hoặc \"Cài tất cả\" → xác nhận. Tùy chọn: bấm 1 dòng + tích \"Đặt làm mặc định\", \"In trang test sau khi cài\".", "Scans the connected LAN / Wi-Fi networks (virtual and VPN adapters are skipped; large networks only scan the /24 range containing this PC, up to 254 addresses) for devices with printing ports 9100 (RAW/JetDirect), 631 (IPP) or 515 (LPD), plus printers announcing themselves over WSD and mDNS. Brand and model are read through SNMP (community public, read-only) and IPP; non-printers are dropped; printers that already have a queue with the same IP are marked \"Installed\". Installing creates a Standard TCP/IP port \"IP_<ip>\" (RAW 9100, or LPR when only 515 is open) with an installed driver that matches the model or a driver already present in Windows; IPP-capable printers without a driver use the Microsoft IPP Class Driver. Without a suitable driver it reports \"vendor driver needed\" with a driver search button and never installs a generic driver.\nHow to use: click \"Scan network\" → review the table (Stop is available) → tick the printers to add → \"Install selected\" or \"Install all\" → confirm. Optional: click one row + tick \"Set as default\", \"Print a test page after installing\".", "Như đi một vòng quanh văn phòng xem có những máy in nào, ghi lại hãng và đời máy, rồi cắm sẵn cho máy tính từng cái bạn chọn.", "Like walking around the office to list every printer with its brand and model, then hooking up the ones you pick to this PC.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Tìm mọi máy in trong mạng và cài các máy bạn chọn; máy đã cài được bỏ qua.", "Finds every printer on the network and installs the ones you choose; already-installed ones are skipped.");
		E("tools.saver", "\ud83d\udd0b", "Tiết kiệm pin & Bảo vệ pin thông minh", "Smart battery saver & protection", "Turbo · Energy Saver · Low-Bat", "Các chế độ nguồn 1 chạm ngay trên trang (không cần mở popup): tắt Turbo Boost khi dùng pin để máy mát hơn và pin lâu hơn, tự bật Windows Energy Saver và đặt mốc báo pin yếu sớm (25% báo / 20% ngủ đông an toàn).\nCách dùng: chọn 1 trong 4 chế độ 1 chạm ở đầu trang hoặc gạt chỉnh chi tiết từng mục bên dưới.", "1-click power presets right on the page: turns off CPU Turbo Boost on battery so the laptop runs cooler and lasts longer, enables Windows Energy Saver, and sets early low-battery alerts (25% warn / 20% safe hibernate).\nHow to use: click one of the 1-click presets at the top or fine-tune each section below.", "Như điều chỉnh ga xe máy vừa đủ khi đi trong phố để máy êm, mát và tiết kiệm xăng.", "Like cruising smoothly in the city to keep the engine cool and save fuel.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chọn \"Tối ưu toàn diện 1-Click\" để áp dụng ngay cấu hình mát và bền pin nhất.", "Choose \"1-Click Comprehensive Optimization\" for the coolest and longest-lasting battery setup.");
		E("tools.saver.rec", "⚡", "Chế độ Tối ưu (khuyên dùng) làm gì?", "What does Optimized mode do?", "Turbo · Energy Saver · 25/24/20%", "Mát và bền pin khi rút sạc, cắm sạc vẫn chạy mạnh.\nKhi dùng pin: máy chạy êm, tự tiết kiệm pin, màn hình dịu hơn một chút.\nKhi cắm sạc: chạy hết tốc độ.\nPin còn 20%: máy tự lưu công việc rồi tạm nghỉ.\nHợp với: đa số người dùng.", "Cool and battery-friendly unplugged, full power when plugged in.\nOn battery: runs quietly, saves battery, slightly dimmer screen.\nPlugged in: full speed.\nAt 20%: saves your work and hibernates.\nBest for: most people.", "Như xe tay ga tự về số tiết kiệm khi đi phố, lên dốc (cắm sạc) mới vặn hết ga.", "Like a scooter that cruises in eco mode and only goes full throttle when needed.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Chọn chế độ này nếu bạn không chắc nên chọn gì.", "Pick this if unsure.");
		E("tools.saver.eco", "\ud83d\udd0b", "Chế độ Siêu tiết kiệm làm gì?", "What does Max Saver mode do?", "Turbo OFF · Saver 100% · 30/28/25%", "Mát nhất và pin lâu nhất, đổi lại máy chậm hơn khi làm việc nặng.\nKhi dùng pin: máy chạy êm, luôn tiết kiệm pin, màn hình dịu hơn một chút.\nKhi cắm sạc: vẫn chạy êm và mát, không tăng tốc.\nPin còn 25%: máy tự lưu công việc rồi tạm nghỉ (sớm hơn các chế độ khác).\nHợp với: pin đã chai, cả ngày không có ổ cắm, máy hay nóng.", "Coolest and longest battery, but slower under heavy work.\nOn battery: runs quietly, always saves battery, slightly dimmer screen.\nPlugged in: still quiet and cool, no speed boost.\nAt 25%: saves your work and hibernates (earlier than other modes).\nBest for: worn batteries, a day without an outlet, laptops that run hot.", "Như xe chỉ đi số 1–2: chậm hơn nhưng cực tiết kiệm và máy luôn mát.", "Like driving only in low gears: slower but very economical and cool.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Không nên dùng khi chơi game / render — hãy chuyển sang Hiệu năng.", "Avoid for gaming/rendering.");
		E("tools.saver.bal", "⚖", "Chế độ Cân bằng làm gì?", "What does Balanced mode do?", "Efficient · Saver ≤30% · 25/24/20%", "Vừa nhanh vừa đủ pin cho việc hằng ngày.\nKhi dùng pin: chạy vừa phải; còn 30% thì tự tiết kiệm pin, màn hình dịu hơn một chút.\nKhi cắm sạc: chạy hết tốc độ.\nPin còn 20%: máy tự lưu công việc rồi tạm nghỉ.\nHợp với: văn phòng, học tập, duyệt web, họp online.", "Fast enough with enough battery for everyday work.\nOn battery: moderate speed; at 30% it starts saving battery with a slightly dimmer screen.\nPlugged in: full speed.\nAt 20%: saves your work and hibernates.\nBest for: office, study, browsing, online meetings.", "Như đi xe số tự động: tự cân giữa êm và nhanh.", "Like an automatic gearbox balancing comfort and speed.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Giống chế độ mặc định của Windows nhưng báo pin yếu sớm hơn.", "Like Windows defaults but with earlier low-battery alerts.");
		E("tools.saver.perf", "\ud83d\ude80", "Chế độ Hiệu năng làm gì?", "What does Performance mode do?", "Turbo max · Saver OFF · 20/18/15%", "Mạnh nhất, đổi lại máy nóng hơn và hao pin nhanh hơn: nên cắm sạc.\nKhi dùng pin và khi cắm sạc: luôn chạy hết tốc độ, không tự tiết kiệm pin.\nPin còn 15%: máy tự lưu công việc rồi tạm nghỉ.\nHợp với: chơi game, đồ họa, dựng video, lập trình nặng.", "Most powerful, but hotter and drains faster: keep it plugged in.\nOn battery and plugged in: always full speed, never saves battery.\nAt 15%: saves your work and hibernates.\nBest for: gaming, graphics, video editing, heavy coding.", "Như luôn chạy hết ga: nhanh nhất nhưng tốn xăng và nóng máy.", "Like full throttle all the time: fastest, but hot and thirsty.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Dùng xong nên chuyển về Tối ưu để pin bền hơn.", "Switch back to Optimized afterwards.");
		E("tools.repair", "\ud83d\udd27", "Mạng, DNS & Sửa lỗi hệ thống Windows", "Network, DNS & Windows repair toolkit", "DNS · Wi-Fi · RAM · SFC", "Bộ công cụ cứu hộ và tối ưu nhanh cho kỹ thuật viên & người dùng: đổi DNS 1 chạm (Cloudflare 1.1.1.1, Google 8.8.8.8, AdGuard, DHCP), làm mới toàn bộ kết nối mạng (Flush DNS, Reset Winsock/TCP-IP), xem lại mật khẩu Wi-Fi đã lưu trên máy, giải phóng bộ nhớ RAM đang chờ (Working Set), làm mới bộ nhớ đệm Icon/Thumbnail + khởi động lại Explorer, và kiểm tra tệp hệ thống Windows (DISM / SFC).\nCách dùng: bấm trực tiếp vào công cụ cần chạy và xem kết quả chi tiết ngay bên dưới.", "All-in-one network and system rescue toolkit: 1-click DNS switcher (Cloudflare 1.1.1.1, Google 8.8.8.8, AdGuard, DHCP), full network stack reset (Flush DNS, Winsock/TCP-IP), saved Wi-Fi password viewer, RAM working-set trimmer, icon cache rebuild & Explorer restart, and DISM/SFC system health check.\nHow to use: click the desired action button and review the live log output below.", "Như hộp đồ nghề sửa chữa nhanh trong nhà: mạng chậm, quên mật khẩu Wi-Fi hay lỗi vặt giao diện đều xử lý ngay trong 1 cú nhấp.", "Like a home repair kit: fix slow DNS, recover saved Wi-Fi passwords, or refresh a sluggish desktop in one click.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Đổi DNS Cloudflare 1.1.1.1 giúp vào web nhanh và ổn định hơn.", "Switching to Cloudflare 1.1.1.1 DNS improves web browsing speed and stability.");
		E("tools.kbwin", "⌨", "Cách dùng bài test bàn phím", "How the keyboard test works", "Full 104", "Bấm từng phím thật trên bàn phím: phím đang giữ sáng xanh dương, thả ra chuyển xanh lá (đã nhận). Dòng \"Đang giữ\" cho biết số phím nhấn đồng thời tối đa. Phím Win, PrtSc, Menu có thể do Windows giữ lại nên chỉ báo khi nhả phím. Nút \"Toàn màn hình\" mở rộng sơ đồ; \"Làm lại\" xóa kết quả; \"Đóng\" lưu số phím đã nhận về trang chính.", "Press every real key: a held key glows blue, a released one turns green (received). The \"Holding\" line shows the maximum number of simultaneous keys. Win, PrtSc and Menu may be captured by Windows and only report on release. \"Full screen\" enlarges the map; \"Redo\" clears results; \"Close\" saves the received count back to the main page.", "Như chơi đàn piano: bấm phím nào thì phím đó phải kêu.", "Like a piano: whichever key you press should sound.", "Chức năng của CA05 Tools, chạy ngay trên máy này; không gửi dữ liệu cá nhân đi đâu.", "A CA05 Tools function that runs on this PC only; no personal data is sent anywhere.", "Bấm đủ phím rồi đóng cửa sổ để lưu kết quả.", "Press every key, then close the window to save the result.");
	}
}
