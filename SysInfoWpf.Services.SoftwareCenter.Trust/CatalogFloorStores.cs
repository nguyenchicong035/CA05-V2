using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

[SupportedOSPlatform("windows")]
public static class CatalogFloorStores
{
	public static DurableCatalogFloor ForMachine()
	{
		return Build(359L, "catalog-floor.dat", "CatalogFloor");
	}

	public static DurableCatalogFloor ForPrinters()
	{
		return Build(0L, "printer-catalog-floor.dat", "PrinterCatalogFloor");
	}

	private static DurableCatalogFloor Build(long builtIn, string fileName, string regValue)
	{
		RegistryFloorSource registryFloorSource = new RegistryFloorSource(MachineKey(), regValue);
		string text = SecureDirs.Ensure("trust");
		byte[] array = ((text == null) ? null : SecureDirs.DerivedKey("HNQA-CATFLOOR-FILE"));
		if (array != null)
		{
			return new DurableCatalogFloor(builtIn, new FileFloorSource(Path.Combine(text, fileName), array), registryFloorSource);
		}
		return new DurableCatalogFloor(builtIn, registryFloorSource);
	}

	private static byte[] MachineKey()
	{
		string text = "";
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
			text = (registryKey2?.GetValue("MachineGuid") as string) ?? "";
		}
		catch (Exception ex)
		{
			Diag.Log("SoftwareCenter", "Warn", "doc MachineGuid", ex);
		}
		return SHA256.HashData(Encoding.UTF8.GetBytes("HNQA-CATFLOOR|" + text));
	}
}
