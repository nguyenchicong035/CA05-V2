using System;

namespace SysInfoWpf.Services.NewPc;

public interface IVnTimeEnv
{
	bool IsAdmin { get; }

	DateTime UtcNow { get; }

	string LiveTimeZoneId();

	string RegistryTimeZoneId();

	bool AutoTimeZoneOn();

	bool DisableAutoTimeZone();

	bool SetTimeZoneApi(string id);

	bool SetTimeZoneTzutil(string id);

	bool SetTimeZoneRegistry(string id);

	void EnsureTimeService();

	(DateTime Utc, string Source)? NetworkUtc();

	bool SetSystemUtc(DateTime utc);
}
