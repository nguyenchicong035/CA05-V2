using System;
using System.Management;
using System.Threading.Tasks;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services;

public static class HardwareFactsService
{
	private static readonly Lazy<Task<HwFacts>> _task = new Lazy<Task<HwFacts>>(() => Task.Run((Func<HwFacts>)Read));

	public static HwFacts Current
	{
		get
		{
			if (!_task.IsValueCreated || !_task.Value.IsCompletedSuccessfully)
			{
				return null;
			}
			return _task.Value.Result;
		}
	}

	public static Task<HwFacts> GetAsync()
	{
		return _task.Value;
	}

	private static HwFacts Read()
	{
		string text = "";
		string text2 = "";
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_Processor");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				using (item)
				{
					if (text.Length == 0)
					{
						text = HwVendorLogic.NormalizeCpu(item["Manufacturer"] as string);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwFacts.cpu", ex);
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher2 = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_ComputerSystem");
			using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
			foreach (ManagementObject item2 in managementObjectCollection2)
			{
				using (item2)
				{
					if (text2.Length == 0)
					{
						text2 = HwVendorLogic.NormalizeOem(item2["Manufacturer"] as string);
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("HwFacts.oem", ex2);
		}
		HwFacts hwFacts = new HwFacts
		{
			Cpu = text,
			Oem = text2
		};
		try
		{
			using ManagementObjectSearcher managementObjectSearcher3 = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility FROM Win32_VideoController");
			using ManagementObjectCollection managementObjectCollection3 = managementObjectSearcher3.Get();
			foreach (ManagementObject item3 in managementObjectCollection3)
			{
				using (item3)
				{
					string text3 = HwVendorLogic.NormalizeGpu(item3["Name"] as string, item3["AdapterCompatibility"] as string);
					if (text3.Length > 0)
					{
						hwFacts.Gpu.Add(text3);
					}
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("HwFacts.gpu", ex3);
		}
		Diag.Log("HwFacts", "Info", $"cpu={hwFacts.Cpu} oem={hwFacts.Oem} gpu={string.Join(",", hwFacts.Gpu)}");
		return hwFacts;
	}
}
