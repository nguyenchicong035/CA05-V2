namespace SysInfoWpf.Services;

public static class HwDbReportKinds
{
	public const string GpuSpecs = "gpu_specs";

	public static string DatasetOf(string kind)
	{
		return kind switch
		{
			"panel" => "panel", 
			"disk" => "disk", 
			"rampart" => "rampart", 
			"cpu" => "cpu", 
			"cpufield" => "cpu", 
			"gpu" => "gpu_specs", 
			"ram" => "jep106", 
			"pnp" => "pnp", 
			_ => kind, 
		};
	}
}
