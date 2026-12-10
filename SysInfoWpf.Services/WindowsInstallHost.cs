using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services;

internal sealed class WindowsInstallHost : ISoftwareInstallHost
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WINTRUST_FILE_INFO
	{
		public uint cbStruct;

		public string pcwszFilePath;

		public nint hFile;

		public nint pgKnownSubject;
	}

	private struct WINTRUST_DATA
	{
		public uint cbStruct;

		public nint pPolicyCallbackData;

		public nint pSIPClientData;

		public uint dwUIChoice;

		public uint fdwRevocationChecks;

		public uint dwUnionChoice;

		public nint pFile;

		public uint dwStateAction;

		public nint hWVTStateData;

		public nint pwszURLReference;

		public uint dwProvFlags;

		public uint dwUIContext;

		public nint pSignatureSettings;
	}

	private const int ErrorCancelled = 1223;

	private static volatile bool _triedRegister;

	private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

	public CpuArch MachineArch => RuntimeInformation.OSArchitecture switch
	{
		Architecture.X86 => CpuArch.X86, 
		Architecture.X64 => CpuArch.X64, 
		Architecture.Arm64 => CpuArch.Arm64, 
		_ => CpuArch.Unknown, 
	};

	public string FindWinget()
	{
		string text = WingetLocator.Find();
		if (text.Length > 0 || _triedRegister)
		{
			return text;
		}
		_triedRegister = true;
		try
		{
			AppCenterService.TryRegister();
		}
		catch (Exception ex)
		{
			Diag.Silent("SoftwareInstall.wgReg", ex);
		}
		return WingetLocator.Find();
	}

	public long? FreeBytes(string dir)
	{
		try
		{
			return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;
		}
		catch
		{
			return null;
		}
	}

	public SignatureCheck CheckSignature(string path)
	{
		try
		{
			int num = WinVerifyTrustCode(path);
			SignatureFailure signatureFailure = AuthenticodeStatus.Classify(num);
			if (signatureFailure == SignatureFailure.NoSignature)
			{
				return new SignatureCheck
				{
					Trusted = false,
					Failure = signatureFailure
				};
			}
			using X509Certificate certificate = X509Certificate.CreateFromSignedFile(path);
			using X509Certificate2 x509Certificate = new X509Certificate2(certificate);
			if (signatureFailure == SignatureFailure.None && IsRevokedOnline(x509Certificate))
			{
				signatureFailure = SignatureFailure.Revoked;
			}
			if (signatureFailure != SignatureFailure.None)
			{
				Diag.Log("SoftwareInstall", "Warn", $"chu ky {Path.GetFileName(path)}: {signatureFailure} 0x{num:X8}");
			}
			return new SignatureCheck
			{
				Trusted = (signatureFailure == SignatureFailure.None),
				Failure = signatureFailure,
				Subject = x509Certificate.Subject,
				Thumbprint = (x509Certificate.Thumbprint ?? "")
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("SoftwareInstall.CheckSignature", ex);
			return new SignatureCheck
			{
				Trusted = false,
				Failure = SignatureFailure.ChainError
			};
		}
	}

	private static bool IsRevokedOnline(X509Certificate2 cert)
	{
		try
		{
			using X509Chain x509Chain = new X509Chain();
			x509Chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
			x509Chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
			x509Chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(5L);
			x509Chain.Build(cert);
			X509ChainStatus[] chainStatus = x509Chain.ChainStatus;
			foreach (X509ChainStatus x509ChainStatus in chainStatus)
			{
				if ((x509ChainStatus.Status & X509ChainStatusFlags.Revoked) != 0)
				{
					return true;
				}
			}
			return false;
		}
		catch (Exception ex)
		{
			Diag.Silent("SoftwareInstall.Revocation", ex);
			return false;
		}
	}

	[DllImport("wintrust.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);

	private static int WinVerifyTrustCode(string path)
	{
		WINTRUST_FILE_INFO structure = new WINTRUST_FILE_INFO
		{
			cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
			pcwszFilePath = path
		};
		nint num = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
		try
		{
			Marshal.StructureToPtr(structure, num, fDeleteOld: false);
			WINTRUST_DATA data = new WINTRUST_DATA
			{
				cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
				dwUIChoice = 2u,
				fdwRevocationChecks = 0u,
				dwUnionChoice = 1u,
				pFile = num,
				dwProvFlags = 128u
			};
			return WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
		}
		finally
		{
			Marshal.DestroyStructure<WINTRUST_FILE_INFO>(num);
			Marshal.FreeHGlobal(num);
		}
	}

	public async Task<InstallRunOutcome> RunAsync(InstallCommand cmd, CancellationToken ct = default(CancellationToken))
	{
		string exe;
		switch (cmd.Tool)
		{
		case InstallTool.Msiexec:
			exe = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
			break;
		case InstallTool.Installer:
		case InstallTool.Winget:
			exe = cmd.FilePath;
			break;
		default:
			return new InstallRunOutcome
			{
				Error = "tool not allowed"
			};
		}
		if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe))
		{
			return new InstallRunOutcome
			{
				Error = "missing " + exe
			};
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			UseShellExecute = true
		};
		foreach (string arg in cmd.Args)
		{
			processStartInfo.ArgumentList.Add(arg);
		}
		processStartInfo.WorkingDirectory = (Directory.Exists(cmd.WorkingDir) ? cmd.WorkingDir : Environment.SystemDirectory);
		try
		{
			using Process p = Process.Start(processStartInfo);
			if (p == null)
			{
				return new InstallRunOutcome
				{
					Error = "process not started"
				};
			}
			try
			{
				cmd.Started?.Invoke(p.Id);
			}
			catch (Exception ex)
			{
				Diag.Silent("SoftwareInstall.Started", ex);
			}
			try
			{
				await p.WaitForExitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				try
				{
					p.Kill(entireProcessTree: true);
					p.WaitForExit(15000);
					Diag.Log("SoftwareInstall", "Warn", "da diet cay tien trinh trinh cai " + Path.GetFileName(exe));
				}
				catch (Exception ex3)
				{
					Diag.Log("SoftwareInstall", "Warn", "khong diet duoc trinh cai " + Path.GetFileName(exe), ex3);
				}
				return new InstallRunOutcome
				{
					Cancelled = true,
					Error = "killed"
				};
			}
			return new InstallRunOutcome
			{
				ExitCode = p.ExitCode
			};
		}
		catch (Win32Exception ex4) when (ex4.NativeErrorCode == 1223)
		{
			return new InstallRunOutcome
			{
				UacDeclined = true,
				Error = "uac declined"
			};
		}
		catch (Exception ex5)
		{
			Diag.Silent("SoftwareInstall.Run", ex5);
			return new InstallRunOutcome
			{
				Error = ex5.Message
			};
		}
	}
}
