using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallJob
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Slug { get; set; } = "";

	public string WingetId { get; set; } = "";

	public string Name { get; set; } = "";

	public string Action { get; set; } = "";

	public string TargetVersion { get; set; } = "";

	public string FromVersion { get; set; } = "";

	public string Source { get; set; } = "";

	public JobState State { get; set; }

	public JobState Phase { get; set; }

	public double? Percent { get; set; }

	public string TempPath { get; set; } = "";

	public string ETag { get; set; } = "";

	public string LastModified { get; set; } = "";

	public long ContentLength { get; set; }

	public string ErrorCode { get; set; } = "";

	public string MessageVi { get; set; } = "";

	public string MessageEn { get; set; } = "";

	public string DownloadHost { get; set; } = "";

	public bool PendingReboot { get; set; }

	public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

	public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

	public int Pid { get; set; }

	public DateTime HeartbeatUtc { get; set; }

	[JsonIgnore]
	public bool Finished => InstallJobStore.IsFinished(State);

	public InstallJob Clone()
	{
		return (InstallJob)MemberwiseClone();
	}
}
