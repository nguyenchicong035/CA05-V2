using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareVersion
{
	public string Version = "";

	public string MinClientVersion = "";

	public CpuArch Arch;

	public string ArchRaw = "";

	public InstallerType Type;

	public string TypeRaw = "";

	public string Url = "";

	public string Sha256 = "";

	public long Size;

	public string SignerSubject = "";

	public List<string> AllowedHosts = new List<string>();

	public string WingetId = "";

	public string Scope = "";

	public DetectRule Detect = new DetectRule();

	public SourceStatus Status;

	public List<FallbackSource> Fallbacks = new List<FallbackSource>();

	public string Invalid = "";

	public InstallerKind Kind;

	public string KindRaw = "";

	public SilentLevel Silent;

	public bool NoReboot = true;

	public bool? PerMachine;

	public List<DetectionSignal> Detection = new List<DetectionSignal>();

	public List<string> ChunkSha256 = new List<string>();

	private bool _needsUserClick;

	public List<string> SilentArgs = new List<string>();

	public bool? DownloadOnly;

	public string SignerThumbprint = "";

	public List<string> WingetSilent = new List<string>();

	public List<string> WingetSilentWithProgress = new List<string>();

	public List<string> WingetCustom = new List<string>();

	public List<string> HwVendor = new List<string>();

	public bool NeedsUserClick
	{
		get
		{
			if (_needsUserClick)
			{
				return !UsesSilentArgs;
			}
			return false;
		}
		set
		{
			_needsUserClick = value;
		}
	}

	public bool UsesSilentArgs
	{
		get
		{
			if (Type == InstallerType.ExeInteractive && SilentArgs != null)
			{
				return SilentArgs.Count > 0;
			}
			return false;
		}
	}

	public SoftwareVersion AsInstaller(InstallerType type)
	{
		SoftwareVersion softwareVersion = (SoftwareVersion)MemberwiseClone();
		softwareVersion.Type = type;
		softwareVersion.Kind = InstallerKind.None;
		return softwareVersion;
	}
}
