namespace SysInfoWpf.Services.SoftwareCenter;

public interface ISoftwareDetector
{
	SoftwareDetectResult Detect(SoftwarePackage package, SoftwareVersion version);
}
