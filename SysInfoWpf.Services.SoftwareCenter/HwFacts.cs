using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class HwFacts
{
	public HashSet<string> Gpu { get; } = new HashSet<string>(StringComparer.Ordinal);

	public string Cpu { get; init; } = "";

	public string Oem { get; init; } = "";

	public bool Known
	{
		get
		{
			if (Gpu.Count <= 0 && Cpu.Length <= 0)
			{
				return Oem.Length > 0;
			}
			return true;
		}
	}

	public bool Has(string kind, string vendor)
	{
		return kind switch
		{
			"gpu" => Gpu.Contains(vendor), 
			"cpu" => Cpu == vendor, 
			"oem" => Oem == vendor, 
			_ => false, 
		};
	}
}
