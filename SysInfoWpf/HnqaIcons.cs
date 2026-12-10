namespace SysInfoWpf;

public static class HnqaIcons
{
	public static string For(string key)
	{
		string text = (key ?? string.Empty).ToLowerInvariant();
		if (text.Contains("temp") || text.Contains("tjmax"))
		{
			return "\ud83c\udf21";
		}
		if (text.Contains("vram") || text.Contains("mem") || text.Contains("cache"))
		{
			return "\ud83e\udde0";
		}
		if (text.Contains("clock") || text.Contains("freq"))
		{
			return "⏱";
		}
		if (text.Contains("power") || text.Contains("tdp") || text.Contains("watt"))
		{
			return "⚡";
		}
		if (text.Contains("fp32") || text.Contains("shader") || text.Contains("core") || text.Contains("tmu") || text.Contains("rop"))
		{
			return "⚙";
		}
		if (text.Contains("codec") || text.Contains("video") || text.Contains("decode"))
		{
			return "\ud83c\udfac";
		}
		if (text.Contains("directml") || text.Contains("npu"))
		{
			return "\ud83e\udd16";
		}
		if (text.Contains("process") || text.Contains("isa") || text.Contains("socket"))
		{
			return "\ud83d\udd2c";
		}
		if (text.Contains("name") || text.Contains("cpuid"))
		{
			return "\ud83d\udcbb";
		}
		return "\ud83d\udd39";
	}
}
