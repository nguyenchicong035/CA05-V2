using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class RemoteConfig
{
	public LegalBundle Legal { get; set; }

	public RemoteAdConfig Ad { get; set; } = new RemoteAdConfig();

	public RemoteUpdateInfo Update { get; set; } = new RemoteUpdateInfo();

	public RemoteNotice Notice { get; set; } = new RemoteNotice();

	public RemoteAppInfo App { get; set; }

	public TelemetryMode? Mode { get; set; }

	public int HeartbeatSec { get; set; }

	public int SyncIntervalSec { get; set; }

	public string Hash { get; set; }

	public string LicenseTier { get; set; } = "free";

	public Dictionary<string, bool> FeatureFlags { get; set; } = new Dictionary<string, bool>(StringComparer.Ordinal);
}
