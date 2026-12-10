using System;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Inventory;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services;

public sealed class SoftwareDetectService : ISoftwareDetector
{
	private static readonly IDeclaredDetectionProbe Probe = new WindowsDeclaredDetectionProbe();

	public SoftwareDetectResult Detect(SoftwarePackage package, SoftwareVersion version)
	{
		try
		{
			return SoftwareDetectLogic.MergeDeclared(SoftwareDetectLogic.Evaluate(version, InventoryService.Get()), version, () => DeclaredDetection.Evaluate(version.Detection, version.Version, Probe));
		}
		catch (Exception ex)
		{
			return new SoftwareDetectResult
			{
				TechLine = ex.GetType().Name + ": " + ex.Message
			};
		}
	}

	public void Invalidate()
	{
		InventoryService.Invalidate();
	}
}
