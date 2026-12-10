using SysInfoWpf.Services;

namespace SysInfoWpf;

public static class HnqaSource
{
	public const string Live = "LIVE";

	public const string Os = "OS";

	public const string Soc = "SOC";

	public const string Ref = "REF";

	public const string Calc = "CALC";

	public const string Est = "EST";

	public static string Label(string code)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		switch (code)
		{
		case "LIVE":
			if (!isEnglish)
			{
				return "ĐO TRỰC TIẾP TRÊN MÁY NÀY";
			}
			return "MEASURED ON THIS PC (LIVE)";
		case "OS":
			if (!isEnglish)
			{
				return "DO WINDOWS / DRIVER BÁO";
			}
			return "REPORTED BY WINDOWS / DRIVER";
		case "SOC":
			if (!isEnglish)
			{
				return "ĐO CHUNG CẢ CHIP (CPU + CARD)";
			}
			return "MEASURED ON THE SHARED CHIP";
		case "REF":
			if (!isEnglish)
			{
				return "THÔNG SỐ HÃNG CÔNG BỐ";
			}
			return "MANUFACTURER SPEC";
		case "CALC":
			if (!isEnglish)
			{
				return "PHẦN MỀM TỰ TÍNH RA";
			}
			return "CALCULATED BY THE APP";
		case "EST":
			if (!isEnglish)
			{
				return "ƯỚC CHỪNG - KHÔNG ĐO ĐƯỢC";
			}
			return "ESTIMATE - NOT MEASURED";
		default:
			return string.Empty;
		}
	}
}
