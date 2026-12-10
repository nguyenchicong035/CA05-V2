using System;

namespace SysInfoWpf.Services;

public sealed class NpuDevice
{
	public string Name = "";

	public string Manufacturer = "";

	public string PnpClass = "";

	public string DeviceId = "";

	public string Status = "";

	public string DriverVersion = "";

	public string DriverDate = "";

	public int ErrorCode;

	public long Luid;

	public bool? D3D12UmdRegistered;

	public bool LevelZeroRegistered;

	public string LevelZeroDriverPath = "";

	public string InfSection = "";

	public string InfPath = "";

	public bool Working
	{
		get
		{
			if (ErrorCode == 0)
			{
				if (Status.Length != 0)
				{
					return Status.Equals("OK", StringComparison.OrdinalIgnoreCase);
				}
				return true;
			}
			return false;
		}
	}
}
