using System;
using System.IO;
using System.Management;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

internal sealed class RealSymptomHost : ISymptomHost
{
	private const long MaxDownload = 419430400L;

	public IProcRunner Runner { get; } = new RealProcRunner();

	public bool IsAdmin => Native.IsAdmin();

	public bool Is64BitOs => Environment.Is64BitOperatingSystem;

	public string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

	public DateTime Now => DateTime.Now;

	public string TempDir
	{
		get
		{
			if (ElevationService.IsElevated)
			{
				return SecureDirs.Ensure("redist") ?? throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Could not prepare a protected folder for the installer." : "Không chuẩn bị được thư mục an toàn cho trình cài.");
			}
			string text = Path.Combine(Path.GetTempPath(), "CA05", "redist");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	public SvcInfo Service(string name)
	{
		int startType;
		using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
		{
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + name);
			if (registryKey2 == null)
			{
				return SvcInfo.Missing;
			}
			startType = ((registryKey2.GetValue("Start") is int num) ? num : (-1));
		}
		string state = "";
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT State FROM Win32_Service WHERE Name='" + name.Replace("'", "") + "'");
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					state = Convert.ToString(item["State"]) ?? "";
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SymptomRepair.Service", ex);
		}
		return new SvcInfo
		{
			Exists = true,
			StartType = startType,
			State = state
		};
	}

	public WuLockInfo ReadWuLock()
	{
		try
		{
			WindowsUpdateControlService.Snapshot snapshot = WindowsUpdateControlService.Read();
			return new WuLockInfo
			{
				ReadOk = true,
				Blocked = snapshot.Blocked,
				HardPartial = snapshot.HardPartial,
				SoftPaused = snapshot.SoftPaused,
				HardBackup = snapshot.HardBackup,
				SoftBackup = snapshot.SoftBackup,
				GuardEnabled = snapshot.GuardEnabled,
				WuauservDisabled = snapshot.ServiceDisabled,
				BitsDisabled = snapshot.BitsDisabled,
				StoreAllowed = snapshot.StoreAllowed
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("SymptomRepair.ReadWuLock", ex);
			return new WuLockInfo
			{
				ReadOk = false
			};
		}
	}

	public bool DirectoryExists(string path)
	{
		return Directory.Exists(path);
	}

	public bool FileExists(string path)
	{
		return File.Exists(path);
	}

	public bool Rename(string path, string newName, out string error)
	{
		try
		{
			Directory.Move(path, Path.Combine(Path.GetDirectoryName(path), newName));
			error = "";
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return false;
		}
	}

	public void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex)
		{
			Diag.Silent("SymptomRepair.TryDelete", ex);
		}
	}

	public int? ReadHklmDword(string key, string value, bool view32)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view32 ? RegistryView.Registry32 : RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(key);
			return (registryKey2?.GetValue(value) is int value2) ? new int?(value2) : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	public DownloadResult Download(string url, string destPath)
	{
		try
		{
			using HttpClient httpClient = new HttpClient(new HttpClientHandler
			{
				AllowAutoRedirect = false
			})
			{
				Timeout = TimeSpan.FromMinutes(10L)
			};
			string text = url;
			for (int i = 0; i < 6; i++)
			{
				if (!SymptomEngine.IsAllowedInstallerUrl(text))
				{
					return new DownloadResult
					{
						Error = "redirect: " + text,
						FinalUrl = text
					};
				}
				using HttpResponseMessage httpResponseMessage = httpClient.GetAsync(text, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
				int statusCode = (int)httpResponseMessage.StatusCode;
				if (statusCode >= 300 && statusCode < 400 && httpResponseMessage.Headers.Location != null)
				{
					text = new Uri(new Uri(text), httpResponseMessage.Headers.Location).AbsoluteUri;
					continue;
				}
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					return new DownloadResult
					{
						Error = "HTTP " + statusCode,
						FinalUrl = text
					};
				}
				if (httpResponseMessage.Content.Headers.ContentLength > 419430400)
				{
					return new DownloadResult
					{
						Error = "too large",
						FinalUrl = text
					};
				}
				if (File.Exists(destPath))
				{
					File.Delete(destPath);
				}
				using (Stream stream = httpResponseMessage.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
				{
					using FileStream fileStream = new FileStream(destPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
					byte[] array = new byte[81920];
					long num = 0L;
					int num2;
					while ((num2 = stream.Read(array, 0, array.Length)) > 0)
					{
						num += num2;
						if (num > 419430400)
						{
							throw new IOException("too large");
						}
						fileStream.Write(array, 0, num2);
					}
				}
				return new DownloadResult
				{
					Ok = true,
					FinalUrl = text
				};
			}
			return new DownloadResult
			{
				Error = "too many redirects",
				FinalUrl = text
			};
		}
		catch (Exception ex)
		{
			TryDelete(destPath);
			return new DownloadResult
			{
				Error = ex.Message
			};
		}
	}

	public SignatureInfo Signature(string path)
	{
		try
		{
			bool trusted = UpdateSignature.IsTrustedFile(path);
			using X509Certificate certificate = X509Certificate.CreateFromSignedFile(path);
			using X509Certificate2 x509Certificate = new X509Certificate2(certificate);
			return new SignatureInfo
			{
				Trusted = trusted,
				Subject = x509Certificate.Subject
			};
		}
		catch (Exception ex)
		{
			return new SignatureInfo
			{
				Trusted = false,
				Subject = ex.Message
			};
		}
	}
}
