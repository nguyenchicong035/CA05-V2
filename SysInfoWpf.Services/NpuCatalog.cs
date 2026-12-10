using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NpuCatalog
{
	public sealed class NpuAdapterInfo
	{
		public long Luid;

		public int VendorId;

		public int DeviceId;

		public string Description = "";

		public bool Graphics;

		public bool Compute;

		public bool Ml;
	}

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex RxVen = new Regex("VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxDev = new Regex("DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxRev = new Regex("REV_([0-9A-F]{2})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static readonly int[] DmlLevels = new int[15]
	{
		4096, 8192, 8448, 12288, 12544, 16384, 16640, 20480, 20736, 20992,
		24576, 24832, 25088, 25344, 25600
	};

	public static (int Ven, int Dev, int Rev) ParsePci(string pnpId)
	{
		string s = pnpId ?? "";
		return (Ven: P(RxVen), Dev: P(RxDev), Rev: P(RxRev));
		int P(Regex r)
		{
			Match match = r.Match(s);
			if (!match.Success)
			{
				return 0;
			}
			return int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, Inv);
		}
	}

	public static NpuArch Identify(int ven, int dev, string name)
	{
		string text = name ?? "";
		if (ven == 32902)
		{
			switch (dev)
			{
			case 32029:
				return A("Intel", "Intel AI Boost", "NPU 3720", "Core Ultra Series 1 - Meteor Lake", 10, 11, "2 Neural Compute Engines", "INT8 · FP16", "DirectML · ONNX Runtime · OpenVINO");
			case 44317:
				return A("Intel", "Intel AI Boost", "NPU 3720", "Core Ultra 200S / 200H - Arrow Lake", 13, 13, "2 Neural Compute Engines (Xung cao)", "INT8 · FP16", "DirectML · ONNX Runtime · OpenVINO");
			case 25662:
				return A("Intel", "Intel AI Boost", "NPU 4", "Core Ultra 200V - Lunar Lake", 40, 48, "6 Neural Compute Engines (SHAVE DSP + MAC)", "INT8 · FP16 · INT4", "DirectML · ONNX Runtime · OpenVINO · Copilot+");
			case 45118:
			case 64830:
				return A("Intel", "Intel AI Boost", "NPU 5", "Core Ultra Series 3 - Panther Lake", 50, 50, "Thế hệ NPU 5 (Kiến trúc mở rộng)", "INT8 · FP16 · BF16 · INT4", "DirectML · ONNX Runtime · OpenVINO · Copilot+");
			}
			if (text.IndexOf("AI Boost", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return A("Intel", "Intel AI Boost", "", "", 0, 0, "Neural Compute Engine", "INT8 · FP16", "DirectML · ONNX Runtime · OpenVINO");
			}
		}
		if (ven == 4130)
		{
			switch (dev)
			{
			case 5378:
				return A("AMD", "AMD Ryzen AI", "XDNA (NPU1)", "Ryzen 7040 / 8040 - Phoenix / Hawk Point", 10, 16, "20 AI Engine Tiles", "INT8 · BF16", "DirectML · ONNX Runtime · Ryzen AI Software");
			case 5390:
			case 6128:
			case 6129:
				return A("AMD", "AMD Ryzen AI", "XDNA 2", "Ryzen AI 300 - Strix / Krackan Point", 45, 55, "32 AI Engine Tiles", "Block FP16 · INT8 · INT4", "DirectML · ONNX Runtime · Ryzen AI · Copilot+");
			}
		}
		if (text.IndexOf("Hexagon", StringComparison.OrdinalIgnoreCase) >= 0 || (text.IndexOf("Qualcomm", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("NPU", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			return A("Qualcomm", "Qualcomm Hexagon NPU", "", "Snapdragon X", 45, 45, "Hexagon Tensor Accelerator (HMX)", "INT8 · INT16 · FP16 · INT4", "DirectML · ONNX Runtime · Qualcomm QNN · Copilot+");
		}
		if (text.IndexOf("XDNA", StringComparison.OrdinalIgnoreCase) >= 0 || text.StartsWith("AMD IPU", StringComparison.OrdinalIgnoreCase))
		{
			return A("AMD", "AMD Ryzen AI", "XDNA", "", 0, 0, "AMD XDNA AI Engine", "INT8 · BF16", "DirectML · ONNX Runtime · Ryzen AI Software");
		}
		if (text.IndexOf("AI Boost", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return A("Intel", "Intel AI Boost", "", "", 0, 0, "Neural Compute Engine", "INT8 · FP16", "DirectML · ONNX Runtime · OpenVINO");
		}
		return null;
	}

	private static NpuArch A(string v, string f, string g, string p, int lo, int hi, string eng = "", string prec = "INT8 · FP16", string fw = "DirectML · ONNX Runtime")
	{
		return new NpuArch
		{
			Vendor = v,
			Family = f,
			Generation = g,
			Platform = p,
			TopsMin = lo,
			TopsMax = hi,
			Engines = eng,
			Precision = prec,
			Frameworks = fw
		};
	}

	public static bool IsNpuCandidate(NpuAdapterInfo a)
	{
		if (a != null)
		{
			return IsNpuCandidate(a.Ml, a.Graphics, a.Compute, a.VendorId, a.DeviceId, a.Description);
		}
		return false;
	}

	public static bool IsNpuCandidate(bool ml, bool graphics, bool compute, int vendorId, int deviceId, string description)
	{
		if (!ml)
		{
			if (!graphics)
			{
				return Identify(vendorId, deviceId, description) != null;
			}
			return false;
		}
		if (!graphics && !compute)
		{
			return true;
		}
		return Identify(vendorId, deviceId, description) != null;
	}

	public static bool NameSimilar(string a, string b)
	{
		if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
		{
			return false;
		}
		string text = Norm(a);
		string text2 = Norm(b);
		if (!text.Contains(text2) && !text2.Contains(text))
		{
			if (text.Length > 6 && text2.Length > 6)
			{
				return text.Substring(0, 6) == text2.Substring(0, 6);
			}
			return false;
		}
		return true;
	}

	private static string Norm(string s)
	{
		List<char> list = new List<char>(s.Length);
		string text = s.ToLowerInvariant();
		foreach (char c in text)
		{
			if (char.IsLetterOrDigit(c) && c != 'r')
			{
				list.Add(c);
			}
		}
		return new string(list.ToArray());
	}

	public static NpuAdapterInfo MatchNpuAdapter(IList<NpuAdapterInfo> adapters, long luid, int vendorId, int deviceId, string npuName, bool allowSingleFallback)
	{
		if (adapters == null)
		{
			return null;
		}
		List<NpuAdapterInfo> list = new List<NpuAdapterInfo>();
		foreach (NpuAdapterInfo adapter in adapters)
		{
			if (IsNpuCandidate(adapter))
			{
				list.Add(adapter);
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		if (luid != 0L)
		{
			foreach (NpuAdapterInfo item in list)
			{
				if (item.Luid == luid)
				{
					return item;
				}
			}
		}
		if (vendorId != 0 || deviceId != 0)
		{
			NpuAdapterInfo result = null;
			int num = 0;
			foreach (NpuAdapterInfo item2 in list)
			{
				if (item2.VendorId == vendorId && item2.DeviceId == deviceId)
				{
					result = item2;
					num++;
				}
			}
			if (num == 1)
			{
				return result;
			}
			if (num > 1)
			{
				foreach (NpuAdapterInfo item3 in list)
				{
					if (item3.VendorId == vendorId && item3.DeviceId == deviceId && NameSimilar(item3.Description, npuName))
					{
						return item3;
					}
				}
			}
		}
		foreach (NpuAdapterInfo item4 in list)
		{
			if (NameSimilar(item4.Description, npuName))
			{
				return item4;
			}
		}
		if (allowSingleFallback && list.Count == 1)
		{
			return list[0];
		}
		return null;
	}

	public static string DescribeDxCoreAdapters(IList<NpuAdapterInfo> adapters)
	{
		if (adapters == null)
		{
			return "Không gọi được DXCore để liệt kê adapter.";
		}
		if (adapters.Count == 0)
		{
			return "DXCore trả về 0 adapter có thuộc tính ML.";
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("DXCore trả về ").Append(adapters.Count).Append(" adapter có thuộc tính ML: ");
		for (int i = 0; i < adapters.Count; i++)
		{
			NpuAdapterInfo npuAdapterInfo = adapters[i];
			if (i > 0)
			{
				stringBuilder.Append("; ");
			}
			stringBuilder.Append("[").Append(i).Append("] \"")
				.Append(npuAdapterInfo.Description)
				.Append("\" (Graphics=")
				.Append(npuAdapterInfo.Graphics ? "Có" : "Không")
				.Append(", Compute=")
				.Append(npuAdapterInfo.Compute ? "Có" : "Không")
				.Append(", ML=")
				.Append(npuAdapterInfo.Ml ? "Có" : "Không")
				.Append(", VEN_")
				.Append(npuAdapterInfo.VendorId.ToString("X4"))
				.Append("&DEV_")
				.Append(npuAdapterInfo.DeviceId.ToString("X4"))
				.Append(", LUID=")
				.Append(npuAdapterInfo.Luid)
				.Append(")");
		}
		return stringBuilder.ToString();
	}

	public static string DxCoreNoMatchMessage(int windowsBuild, bool dxCoreQueried, int adapterCount)
	{
		if (!dxCoreQueried)
		{
			return "Không gọi được DXCore để liệt kê adapter — máy có thể thiếu dxcore.dll hoặc Windows quá cũ (cần Windows 10 2004 trở lên).";
		}
		if (adapterCount <= 0)
		{
			if (windowsBuild >= 19041)
			{
				return "DXCore không trả về adapter ML nào — kiểm tra driver MCDM / NPU có bật trong BIOS không.";
			}
			return "Windows quá cũ (cần Windows 10 2004 trở lên để có DXCore / Windows ML).";
		}
		return "DXCore thấy " + adapterCount + " adapter nhưng không ghép được với NPU này (xem chi tiết bên dưới).";
	}

	public static string KmdModelText(uint v, bool computeOnly)
	{
		if (v < 1000 || v > 9900)
		{
			return "";
		}
		string text = (v / 1000).ToString(Inv) + "." + (v % 1000 / 100).ToString(Inv);
		if (!computeOnly)
		{
			return "WDDM " + text;
		}
		return "MCDM " + text + " (driver chỉ tính toán, khung WDDM " + text + ")";
	}

	public static string DriverVersionText(ulong v)
	{
		if (v != 0L)
		{
			InlineArray4<object> buffer = default;
			buffer[0] = (v >> 48) & 0xFFFF;
			buffer[1] = (v >> 32) & 0xFFFF;
			buffer[2] = (v >> 16) & 0xFFFF;
			buffer[3] = v & 0xFFFF;
			return string.Join(".", (ReadOnlySpan<object?>)buffer);
		}
		return "";
	}

	public static string DmlLevelText(int fl)
	{
		if (fl > 0)
		{
			return ((fl >> 12) & 0xF).ToString(Inv) + "." + ((fl >> 8) & 0xF).ToString(Inv);
		}
		return "";
	}

	public static string Bytes(ulong b)
	{
		if (b == 0L)
		{
			return "0";
		}
		double num = (double)b / 1073741824.0;
		if (!(num >= 1.0))
		{
			return ((double)b / 1048576.0).ToString("0", Inv) + " MB";
		}
		return num.ToString((num >= 10.0) ? "0" : "0.#", Inv) + " GB";
	}

	public static (HelpLevel Level, string Title, string Text) Summarize(IReadOnlyList<NpuCheck> checks)
	{
		if (checks == null || checks.Count == 0)
		{
			return (Level: HelpLevel.None, Title: "Chưa kiểm tra", Text: "");
		}
		List<NpuCheck> list = checks.Where((NpuCheck c) => c.Critical && c.State == NpuCheckState.Fail).ToList();
		int num = Enumerable.Count(checks, (NpuCheck c) => c.State == NpuCheckState.Pass);
		int num2 = Enumerable.Count(checks, (NpuCheck c) => c.State != NpuCheckState.Skip && c.State != NpuCheckState.Info);
		if (list.Count > 0)
		{
			return (Level: HelpLevel.Bad, Title: "NPU chưa dùng được", Text: "Dừng ở bước: " + list[0].Title + ((list[0].Detail.Length > 0) ? (" - " + list[0].Detail) : "") + ". Phần mềm AI sẽ chạy bằng CPU / GPU thay cho NPU.");
		}
		List<NpuCheck> list2 = checks.Where((NpuCheck c) => c.State == NpuCheckState.Warn || c.State == NpuCheckState.Fail).ToList();
		if (list2.Count > 0)
		{
			return (Level: HelpLevel.Warn, Title: "NPU hoạt động, có điểm cần xem", Text: num + "/" + num2 + " bước đạt. Cần xem: " + string.Join("; ", list2.Select((NpuCheck w) => w.Title)) + ".");
		}
		return (Level: HelpLevel.Ok, Title: "NPU hoạt động tốt", Text: num + "/" + num2 + " bước đạt: driver, Windows, DirectX 12, bộ nhớ, hàng lệnh và DirectML đều nhận và thực thi lệnh trên NPU ổn định - phần mềm AI hỗ trợ NPU dùng được ngay.");
	}
}
