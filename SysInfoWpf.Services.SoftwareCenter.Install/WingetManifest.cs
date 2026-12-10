using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class WingetManifest
{
	public WingetManifestState State;

	public List<WingetInstaller> Installers = new List<WingetInstaller>();

	public static WingetManifest Of(WingetManifestState s)
	{
		return new WingetManifest
		{
			State = s
		};
	}
}
