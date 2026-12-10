namespace SysInfoWpf.Services.SoftwareCenter.Install;

public interface IInstallEnvironment
{
	bool MsiBusy();

	bool RebootPending();

	long LogBytes(string logPath);

	string LogTail(string logPath);

	long ChildSignature(int pid);
}
