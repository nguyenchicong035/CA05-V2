using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class BlVolume
{
	public string Drive = "";

	public string DeviceId = "";

	public string Label = "";

	public double SizeGb;

	public int VolumeType = -1;

	public int Protection = -1;

	public int Conversion = -1;

	public double Percent = -1.0;

	public int Lock = -1;

	public bool AutoUnlock;

	public List<string> RecoveryKeys = new List<string>();

	public List<BitLockerProtectors.Kind> Protectors;
}
