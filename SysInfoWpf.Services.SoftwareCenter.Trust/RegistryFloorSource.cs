using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

[SupportedOSPlatform("windows")]
public sealed class RegistryFloorSource : ICatalogFloorSource
{
	public const string KeyPath = "SOFTWARE\\HNQA\\CA05";

	public const string ValueName = "CatalogFloor";

	private readonly byte[] _key;

	private readonly string _value;

	public string Name => "HKLM\\SOFTWARE\\HNQA\\CA05\\" + _value;

	public RegistryFloorSource(byte[] key, string valueName = "CatalogFloor")
	{
		_key = key;
		_value = valueName;
	}

	public CatalogFloor Read()
	{
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\HNQA\\CA05");
		return (registryKey2?.GetValue(_value) is string raw) ? CatalogFloor.Deserialize(raw, _key) : null;
	}

	public void Write(CatalogFloor f)
	{
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\HNQA\\CA05", writable: true);
		registryKey2.SetValue(_value, CatalogFloor.Serialize(f, _key), RegistryValueKind.String);
	}
}
