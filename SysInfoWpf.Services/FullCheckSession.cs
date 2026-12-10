using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public sealed class FullCheckSession
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.Now;

	public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;

	public string DeviceLabel { get; set; } = "Laptop / PC";

	public string Technician { get; set; } = "";

	public BatteryHealthRecord BatteryHealth { get; set; }

	public List<FullCheckStep> Steps { get; set; } = new List<FullCheckStep>();

	[JsonIgnore]
	public int Passed => Enumerable.Count(Steps, (FullCheckStep s) => s.Verdict == CheckVerdict.Passed);

	[JsonIgnore]
	public int Failed => Enumerable.Count(Steps, (FullCheckStep s) => s.Verdict == CheckVerdict.Failed);

	[JsonIgnore]
	public int Finished => Enumerable.Count(Steps, (FullCheckStep s) => s.Verdict != CheckVerdict.Pending);

	[JsonIgnore]
	public string DisplayTitle => StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm") + " · " + DeviceLabel;

	public override string ToString()
	{
		return DisplayTitle;
	}
}
