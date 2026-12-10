using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.Printers;

public static class PrinterDriverCatalogService
{
	public const string CatalogUrl = "https://hoangngocquanganh.com/qa98/api/v1/printers/catalog.php";

	private static readonly HttpClient Http = new HttpClient(new HttpClientHandler
	{
		AllowAutoRedirect = false,
		AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli)
	})
	{
		Timeout = TimeSpan.FromSeconds(20L),
		MaxResponseContentBufferSize = 11188906L
	};

	private static readonly string[] VirtualQueues = new string[10] { "Microsoft Print to PDF", "Microsoft XPS Document Writer", "OneNote", "Fax", "Send To OneNote", "Adobe PDF", "Foxit", "PDF24", "AnyDesk Printer", "CutePDF" };

	public static IReadOnlyList<PrinterFixRule> Fixes { get; private set; } = Array.Empty<PrinterFixRule>();

	private static string StorePath => Path.Combine(AppPaths.Local, "printers", "catalog.envelope");

	public static string MachineOs => PrinterDriverCatalog.OsKey(Environment.OSVersion.Version.Build);

	public static string MachineArch => PrinterDriverCatalog.ArchKey(RuntimeInformation.OSArchitecture);

	public static async Task<PrinterDriverCatalogStore.Result> LoadAsync()
	{
		string fetched = null;
		string err = "";
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://hoangngocquanganh.com/qa98/api/v1/printers/catalog.php");
			req.Headers.UserAgent.ParseAdd("CA05-Printers/1");
			using HttpResponseMessage resp = await Http.SendAsync(req).ConfigureAwait(continueOnCapturedContext: false);
			if (resp.IsSuccessStatusCode)
			{
				fetched = await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			else
			{
				err = "HTTP " + (int)resp.StatusCode;
			}
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException)
		{
			err = ex.Message;
		}
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		PrinterDriverCatalogStore.Result result = await Task.Run(() => new PrinterDriverCatalogStore(StorePath)
		{
			Durable = CatalogFloorStores.ForPrinters(),
			MinIssuedAt = BuildStamp.FloorUnix
		}.Load(fetched, err, SoftwareCatalogKeys.Ring(), now)).ConfigureAwait(continueOnCapturedContext: false);
		if (result.OnlineError.Length > 0)
		{
			Diag.Log("PrinterDriver", "Warn", "catalog online: " + result.OnlineError);
		}
		if (result.Catalog != null)
		{
			Fixes = result.Catalog.Fixes;
		}
		return result;
	}

	public static Task<List<DetectedPrinter>> DetectAsync()
	{
		return Task.Run(() =>
		{
			List<DetectedPrinter> list = new List<DetectedPrinter>();
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, Manufacturer, PNPClass, ConfigManagerErrorCode, HardwareID, CompatibleID FROM Win32_PnPEntity WHERE PNPClass = 'Printer' OR ConfigManagerErrorCode = 28");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					using (item)
					{
						List<string> list2 = ((item["HardwareID"] as string[]) ?? Array.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x)).ToList();
						bool flag = list2.Any((string x) => x.StartsWith("USBPRINT\\", StringComparison.OrdinalIgnoreCase));
						bool flag2 = list2.Any((string x) => x.StartsWith("WSDPRINT\\", StringComparison.OrdinalIgnoreCase));
						if (flag || flag2)
						{
							string text = (item["Name"] as string) ?? "";
							string text2 = (item["Manufacturer"] as string) ?? "";
							string text3 = PrinterNetScanLogic.CanonicalManufacturer((PrinterNetScanLogic.ManufacturerFromText(text).Length > 0) ? PrinterNetScanLogic.ManufacturerFromText(text) : text2);
							if (text3.StartsWith("(", StringComparison.Ordinal) || text3.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
							{
								text3 = PrinterNetScanLogic.ManufacturerFromText(list2[0]);
							}
							string text4 = PrinterNetScanLogic.CleanModel(text3, text);
							int num = Convert.ToInt32(item["ConfigManagerErrorCode"] ?? ((object)0));
							list.Add(new DetectedPrinter
							{
								Source = ((!flag) ? DetectedPrinter.Origin.Wsd : DetectedPrinter.Origin.Usb),
								Brand = text3,
								Model = ((text4.Length > 0) ? text4 : text),
								Name = text,
								HardwareIds = list2,
								NeedsDriver = (num == 28)
							});
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("PrinterDriver", "Warn", "PnP read failed: " + Diag.Reason(ex));
			}
			try
			{
				using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT Name, DriverName, PortName FROM Win32_Printer");
				using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
				foreach (ManagementObject item2 in managementObjectCollection2)
				{
					using (item2)
					{
						string name = (item2["Name"] as string) ?? "";
						string text5 = (item2["DriverName"] as string) ?? "";
						string portName = (item2["PortName"] as string) ?? "";
						if (name.Length != 0 && !name.StartsWith("\\\\", StringComparison.Ordinal) && !VirtualQueues.Any((string v) => name.StartsWith(v, StringComparison.OrdinalIgnoreCase)))
						{
							string text6 = PrinterNetScanLogic.ManufacturerFromText(name + " " + text5);
							string model = PrinterNetScanLogic.CleanModel(text6, name);
							if (model.Length == 0)
							{
								model = PrinterNetScanLogic.CleanModel(text6, text5);
							}
							DetectedPrinter detectedPrinter = list.FirstOrDefault((DetectedPrinter p) => p.QueueName.Length == 0 && model.Length > 0 && PrinterDriverCatalog.NormName(p.Model) == PrinterDriverCatalog.NormName(model));
							bool needsDriver = text5.Length == 0 || text5.StartsWith("Generic", StringComparison.OrdinalIgnoreCase) || text5 == "Microsoft IPP Class Driver" || text5.StartsWith("Microsoft IPP", StringComparison.OrdinalIgnoreCase);
							if (detectedPrinter != null)
							{
								detectedPrinter.QueueName = name;
								detectedPrinter.PortName = portName;
								detectedPrinter.CurrentDriver = text5;
							}
							else
							{
								list.Add(new DetectedPrinter
								{
									Source = DetectedPrinter.Origin.Queue,
									Brand = text6,
									Model = ((model.Length > 0) ? model : name),
									Name = name,
									QueueName = name,
									PortName = portName,
									CurrentDriver = text5,
									NeedsDriver = needsDriver
								});
							}
						}
					}
				}
			}
			catch (Exception ex2)
			{
				Diag.Log("PrinterDriver", "Warn", "Win32_Printer read failed: " + Diag.Reason(ex2));
			}
			return list;
		});
	}

	public static Task<List<DetectedPrinter>> DetectScannersAsync()
	{
		return Task.Run(() =>
		{
			List<DetectedPrinter> list = new List<DetectedPrinter>();
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT DeviceID, Name, Manufacturer, PNPClass, Service, ConfigManagerErrorCode, HardwareID, CompatibleID FROM Win32_PnPEntity WHERE PNPClass = 'Image' OR ConfigManagerErrorCode <> 0");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					using (item)
					{
						List<string> hardwareIds = ((item["HardwareID"] as string[]) ?? Array.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x)).ToList();
						string text = (item["Name"] as string) ?? "";
						string text2 = (item["Manufacturer"] as string) ?? "";
						int num = Convert.ToInt32(item["ConfigManagerErrorCode"] ?? ((object)0));
						if (PrinterDriverAutoPlan.IsScannerDevice(item["PNPClass"] as string, text, item["Service"] as string, hardwareIds, item["CompatibleID"] as string[], num))
						{
							string text3 = PrinterNetScanLogic.ManufacturerFromText(text);
							if (text3.Length == 0 && !text2.StartsWith("(", StringComparison.Ordinal) && !text2.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
							{
								text3 = PrinterNetScanLogic.CanonicalManufacturer(text2);
							}
							string text4 = PrinterNetScanLogic.CleanModel(text3, text);
							list.Add(new DetectedPrinter
							{
								Source = DetectedPrinter.Origin.Usb,
								Scanner = true,
								Brand = text3,
								Model = ((text4.Length > 0) ? text4 : text),
								Name = text,
								HardwareIds = hardwareIds,
								NeedsDriver = (num == 28),
								ErrorCode = num,
								PnpId = ((item["DeviceID"] as string) ?? "")
							});
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("PrinterDriver", "Warn", "scanner PnP read failed: " + Diag.Reason(ex));
			}
			return list;
		});
	}

	public static DetectedPrinter FromNetwork(PrinterNetScanner.FoundPrinter f)
	{
		return new DetectedPrinter
		{
			Source = DetectedPrinter.Origin.Network,
			Brand = f.Manufacturer,
			Model = f.Model,
			Name = (f.Manufacturer + " " + f.Model).Trim(),
			Ip = f.Ip,
			Raw9100 = f.Raw9100,
			Ipp631 = f.Ipp631,
			Lpd515 = f.Lpd515,
			Wsd = f.Wsd,
			IppPath = f.IppPath,
			NeedsDriver = true
		};
	}
}
