using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Printers;

public static class PrinterDriverAutoPlan
{
	public sealed class Item
	{
		public DetectedPrinter P;

		public PrinterModel M;

		public PrinterMatchKind Kind;

		public PrinterDriver D;

		public PrinterDriver Scan;
	}

	public enum ScannerFix
	{
		ResetDevice,
		InstallCatalog,
		WindowsUpdate,
		Manual
	}

	private static readonly string[] NonScannerUsbClasses = new string[7] { "USB\\CLASS_01", "USB\\CLASS_03", "USB\\CLASS_07", "USB\\CLASS_08", "USB\\CLASS_09", "USB\\CLASS_0E", "USB\\CLASS_E0" };

	private static (PrinterModel, PrinterMatchKind) MatchModel(PrinterDriverCatalogData cat, DetectedPrinter p, bool scanner)
	{
		var (printerModel, item) = PrinterDriverCatalog.MatchModel(cat, p.HardwareIds, p.Mdl, p.Brand, (p.Model.Length > 0) ? p.Model : p.Name, scanner);
		if (printerModel == null && p.Name.Length > 0)
		{
			(printerModel, item) = PrinterDriverCatalog.MatchModel(cat, null, "", p.Brand, p.Name, scanner);
		}
		return (printerModel, item);
	}

	public static Item Match(PrinterDriverCatalogData cat, DetectedPrinter p, string os, string arch)
	{
		var (printerModel, kind) = MatchModel(cat, p, p.Scanner);
		if (!p.Scanner)
		{
			return new Item
			{
				P = p,
				M = printerModel,
				Kind = kind,
				D = PrinterDriverCatalog.PickDriver(cat, printerModel, os, arch, false),
				Scan = PrinterDriverCatalog.PickDriver(cat, printerModel, os, arch, true)
			};
		}
		PrinterDriver d = PrinterDriverCatalog.PickDriver(cat, printerModel, os, arch);
		if (printerModel == null && cat != null)
		{
			(PrinterModel, PrinterMatchKind) tuple2 = MatchModel(cat, p, scanner: false);
			PrinterModel item = tuple2.Item1;
			PrinterMatchKind item2 = tuple2.Item2;
			PrinterDriver printerDriver = PrinterDriverCatalog.PickDriver(cat, item, os, arch, true);
			if (printerDriver != null)
			{
				printerModel = item;
				kind = item2;
				d = printerDriver;
			}
		}
		return new Item
		{
			P = p,
			M = printerModel,
			Kind = kind,
			D = d
		};
	}

	public static bool IsPackageFailure(PrinterDriverError e)
	{
		if ((uint)(e - 1) <= 11u || e == PrinterDriverError.Unsupported)
		{
			return true;
		}
		return false;
	}

	public static bool ShouldTryWu(DetectedPrinter p, bool hadCatalogDriver, PrinterDriverError e, bool verifyFailed)
	{
		if (!CanTryWu(p))
		{
			return false;
		}
		if (!hadCatalogDriver)
		{
			return true;
		}
		if (e == PrinterDriverError.None || e == PrinterDriverError.Cancelled || e == PrinterDriverError.NotElevated)
		{
			return false;
		}
		if (!verifyFailed && !IsPackageFailure(e))
		{
			if (p.Scanner)
			{
				return e == PrinterDriverError.InstallFailed;
			}
			return false;
		}
		return true;
	}

	public static bool WuHwidMatches(IEnumerable<string> printerIds, string wuHwid)
	{
		string w = PrinterDriverCatalog.NormHwid(wuHwid);
		if (w.Length >= 6)
		{
			return (printerIds ?? Enumerable.Empty<string>()).Any((string x) => PrinterDriverCatalog.NormHwid(x) == w);
		}
		return false;
	}

	public static bool CanTryWu(DetectedPrinter p)
	{
		if (p != null)
		{
			return p.HardwareIds.Count > 0;
		}
		return false;
	}

	public static bool ForScanner(PrinterDriver d, DetectedPrinter p)
	{
		if (d == null || !d.Scanner)
		{
			return p?.Scanner ?? false;
		}
		return true;
	}

	public static bool AttachesQueue(PrinterDriver d, DetectedPrinter p)
	{
		if (d != null && !ForScanner(d, p))
		{
			return d.InfDriverNames.Count > 0;
		}
		return false;
	}

	public static bool IsScannerDevice(string pnpClass, string name, string service, IEnumerable<string> hardwareIds, IEnumerable<string> compatibleIds, int errorCode)
	{
		List<string> list = (hardwareIds ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x)).ToList();
		string text = name ?? "";
		if (string.Equals(pnpClass, "Camera", StringComparison.OrdinalIgnoreCase) || string.Equals(service, "usbvideo", StringComparison.OrdinalIgnoreCase) || text.IndexOf("camera", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("webcam", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return false;
		}
		if (list.Any((string x) => x.StartsWith("USBPRINT\\", StringComparison.OrdinalIgnoreCase) || x.StartsWith("WSDPRINT\\", StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		if (string.Equals(pnpClass, "Image", StringComparison.OrdinalIgnoreCase))
		{
			return list.Count > 0;
		}
		if (errorCode != 28 || !list.Any((string x) => x.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		return !(compatibleIds ?? Enumerable.Empty<string>()).Any((string c) => NonScannerUsbClasses.Any((string k) => (c ?? "").StartsWith(k, StringComparison.OrdinalIgnoreCase)));
	}

	public static List<ScannerFix> ScannerDeviceFixes(DetectedPrinter p, PrinterDriver catalogDriver)
	{
		List<ScannerFix> list = new List<ScannerFix>();
		if (p == null || !p.Scanner || p.ErrorCode == 0)
		{
			return list;
		}
		if (p.ErrorCode == 28)
		{
			list.Add((catalogDriver != null) ? ScannerFix.InstallCatalog : (CanTryWu(p) ? ScannerFix.WindowsUpdate : ScannerFix.Manual));
		}
		else if (string.IsNullOrEmpty(p.PnpId))
		{
			list.Add(ScannerFix.Manual);
		}
		else
		{
			list.Add(ScannerFix.ResetDevice);
			if (catalogDriver != null)
			{
				list.Add(ScannerFix.InstallCatalog);
			}
		}
		return list;
	}

	public static bool NeedsInstall(DetectedPrinter p)
	{
		if (p == null || !p.NeedsDriver)
		{
			return false;
		}
		if (p.Source == DetectedPrinter.Origin.Usb || p.Source == DetectedPrinter.Origin.Wsd || p.Source == DetectedPrinter.Origin.Network)
		{
			return true;
		}
		if (p.Source != DetectedPrinter.Origin.Queue)
		{
			return false;
		}
		string text = p.CurrentDriver ?? "";
		if (text.Length != 0)
		{
			return text.StartsWith("Generic", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static (List<Item> Install, List<Item> NotFound) Decide(IEnumerable<DetectedPrinter> found, PrinterDriverCatalogData cat, string os, string arch)
	{
		List<Item> list = new List<Item>();
		List<Item> list2 = new List<Item>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (DetectedPrinter item2 in (found ?? Enumerable.Empty<DetectedPrinter>()).Where(NeedsInstall))
		{
			Item item = ((cat == null) ? new Item
			{
				P = item2
			} : Match(cat, item2, os, arch));
			if (item.D == null)
			{
				list2.Add(item);
			}
			else if (item2.QueueName.Length != 0 || item2.Ip.Length != 0 || hashSet.Add(item.D.Id))
			{
				list.Add(item);
				if (item.Scan != null && hashSet.Add(item.Scan.Id))
				{
					list.Add(new Item
					{
						P = item2,
						M = item.M,
						Kind = item.Kind,
						D = item.Scan
					});
				}
			}
		}
		return (Install: list, NotFound: list2);
	}
}
