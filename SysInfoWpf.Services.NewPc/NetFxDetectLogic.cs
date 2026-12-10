namespace SysInfoWpf.Services.NewPc;

public static class NetFxDetectLogic
{
	public const int Release48 = 528040;

	public const int Release481 = 533320;

	public const int StandaloneNetFx35Build = 28000;

	public const string Runtime48WingetId = "Microsoft.DotNet.Framework.Runtime";

	public static NewPcState Classify48(int? release)
	{
		if (!(release >= 528040))
		{
			return NewPcState.NeedsAction;
		}
		return NewPcState.Present;
	}

	public static string VersionName(int? release)
	{
		if (release.HasValue)
		{
			int valueOrDefault = release.GetValueOrDefault();
			if (valueOrDefault < 533320)
			{
				if (valueOrDefault < 528040)
				{
					if (valueOrDefault < 461808)
					{
						if (valueOrDefault < 461308)
						{
							if (valueOrDefault < 460798)
							{
								if (valueOrDefault < 394802)
								{
									if (valueOrDefault < 394254)
									{
										if (valueOrDefault < 393295)
										{
											if (valueOrDefault < 379893)
											{
												if (valueOrDefault < 378675)
												{
													if (valueOrDefault < 378389)
													{
														return "";
													}
													return "4.5";
												}
												return "4.5.1";
											}
											return "4.5.2";
										}
										return "4.6";
									}
									return "4.6.1";
								}
								return "4.6.2";
							}
							return "4.7";
						}
						return "4.7.1";
					}
					return "4.7.2";
				}
				return "4.8";
			}
			return "4.8.1";
		}
		return "";
	}

	public static bool Install48ViaHub(int? release, bool catalogInstallable)
	{
		return (Classify48(release) != NewPcState.Present) & catalogInstallable;
	}

	public static NewPcResult After48Install(NewPcResult hub, int? releaseAfter)
	{
		NewPcState state = hub.State;
		if ((state != NewPcState.Present && (uint)(state - 4) > 1u) || 1 == 0)
		{
			return hub;
		}
		if (hub.State == NewPcState.NeedsReboot)
		{
			return hub;
		}
		if (Classify48(releaseAfter) != NewPcState.Present)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại registry chưa thấy .NET Framework 4.8 sau khi cài", "Registry read-back does not show .NET Framework 4.8 after installing");
		}
		return new NewPcResult(NewPcState.Success, "Đã đọc lại: .NET Framework " + VersionName(releaseAfter), "Read back: .NET Framework " + VersionName(releaseAfter));
	}

	public static NetFx35Path Classify35(int? install, int osBuild)
	{
		if (install != 1)
		{
			if (osBuild < 28000)
			{
				return NetFx35Path.WindowsFeature;
			}
			return NetFx35Path.StandaloneInstaller;
		}
		return NetFx35Path.Present;
	}
}
