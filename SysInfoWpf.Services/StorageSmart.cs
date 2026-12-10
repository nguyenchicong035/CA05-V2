using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class StorageSmart
{
	public string Name;

	public string Id;

	public List<StorageSensor> Sensors = new List<StorageSensor>();
}
