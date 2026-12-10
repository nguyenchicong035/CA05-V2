using System;
using System.Collections.Generic;
using SysInfoWpf.Models.RamDeepTest;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.RamDeepTest;

public static class RamDeepBootService
{
	public const string ResumeArg = "--ram-deep-resume";

	public static (bool CanReboot, string Reason) EvaluateRebootReadiness(IList<RamDeepPreflightItem> preflight)
	{
		if (!ShopLicenseService.Instance.IsAllowed("ram.deep_boot", out var message))
		{
			return (CanReboot: false, Reason: message);
		}
		if (preflight == null)
		{
			return (CanReboot: false, Reason: "Chưa chạy preflight.");
		}
		foreach (RamDeepPreflightItem item in preflight)
		{
			if (item.Status == RamDeepPreflightStatus.Fail)
			{
				return (CanReboot: false, Reason: "Preflight chưa đạt: " + item.Title + ".");
			}
		}
		RamDeepArtifactService.ArtifactStatus artifactStatus = RamDeepArtifactService.Status();
		if (!artifactStatus.Available)
		{
			return (CanReboot: false, Reason: artifactStatus.Reason);
		}
		return (CanReboot: false, Reason: "Cơ chế one-time boot chưa kiểm chứng — không cho phép reboot để test.");
	}

	public static void RequestReboot()
	{
		throw new InvalidOperationException("Không tự reboot: engine UEFI chưa triển khai, nút reboot luôn bị khóa.");
	}
}
