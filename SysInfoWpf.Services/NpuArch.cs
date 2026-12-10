namespace SysInfoWpf.Services;

public sealed class NpuArch
{
	public string Vendor = "";

	public string Family = "";

	public string Generation = "";

	public string Platform = "";

	public int TopsMin;

	public int TopsMax;

	public string Engines = "";

	public string Precision = "INT8 · FP16";

	public string Frameworks = "DirectML · ONNX Runtime";

	public bool CopilotPlus => TopsMax >= 40;

	public string TopsText
	{
		get
		{
			if (TopsMin > 0)
			{
				if (TopsMin != TopsMax)
				{
					return TopsMin + "–" + TopsMax + " TOPS";
				}
				return TopsMin + " TOPS";
			}
			return "";
		}
	}

	public string Display => (Family + ((Generation.Length > 0) ? (" · " + Generation) : "") + ((Platform.Length > 0) ? (" (" + Platform + ")") : "")).Trim();
}
