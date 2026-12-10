using System;
using System.Globalization;
using System.IO;
using System.Text;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.Printers;

public sealed class PrinterDriverCatalogStore
{
	public sealed class Result
	{
		public PrinterCatalogError Error = PrinterCatalogError.NoCatalog;

		public string Detail = "";

		public PrinterDriverCatalogData Catalog;

		public bool FromCache;

		public string OnlineError = "";
	}

	private readonly string _path;

	private readonly string _floorPath;

	public DurableCatalogFloor Durable { get; set; }

	public long MinIssuedAt { get; set; }

	public PrinterDriverCatalogStore(string path)
	{
		_path = path;
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(path));
		_floorPath = Path.Combine(Path.GetDirectoryName(directoryName) ?? directoryName, Path.GetFileName(directoryName) + "-" + Path.GetFileName(path) + ".floor");
	}

	private long StoredFloor()
	{
		return Math.Max(ReadFloor(), Durable?.Read().Revision ?? 0);
	}

	private void RaiseFloor(long revision)
	{
		if (revision > ReadFloor())
		{
			WriteAtomic(_floorPath, revision.ToString(CultureInfo.InvariantCulture));
		}
		Durable?.Raise(new CatalogFloor
		{
			Revision = revision
		});
	}

	public long ReadFloor()
	{
		try
		{
			long result;
			return (File.Exists(_floorPath) && long.TryParse(File.ReadAllText(_floorPath).Trim(), out result) && result > 0) ? result : 0;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			return 0L;
		}
	}

	private static void WriteAtomic(string path, string text)
	{
		string text2 = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(text2, text, Encoding.ASCII);
			File.Move(text2, path, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
		}
		finally
		{
			try
			{
				File.Delete(text2);
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
			{
			}
		}
	}

	public Result Load(string fetched, string fetchError, LicenseKeyRing ring, long nowUnix)
	{
		Result result = new Result();
		long num = StoredFloor();
		string text = "";
		try
		{
			if (File.Exists(_path))
			{
				text = File.ReadAllText(_path, Encoding.ASCII);
			}
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
		}
		PrinterDriverCatalogData data = null;
		PrinterCatalogError printerCatalogError = PrinterCatalogError.NoCatalog;
		string detail = "";
		if (text.Length > 0)
		{
			printerCatalogError = PrinterDriverCatalog.Verify(text, ring, nowUnix, num, out data, out detail);
			if (printerCatalogError == PrinterCatalogError.Expired && PrinterDriverCatalog.Verify(text, ring, nowUnix, num, out var data2, out var _, allowExpired: true) == PrinterCatalogError.None)
			{
				num = Math.Max(num, data2.Revision);
			}
			if (data != null)
			{
				num = Math.Max(num, data.Revision);
			}
		}
		if (fetched != null)
		{
			PrinterCatalogError printerCatalogError2 = PrinterDriverCatalog.Verify(fetched, ring, nowUnix, num, out var data3, out var detail3);
			if (printerCatalogError2 == PrinterCatalogError.None && data3.IssuedAt < MinIssuedAt)
			{
				printerCatalogError2 = PrinterCatalogError.Rollback;
				detail3 = $"issued_at {data3.IssuedAt} < {MinIssuedAt}";
			}
			if (printerCatalogError2 == PrinterCatalogError.None)
			{
				WriteAtomic(_path, CatalogPublishLogic.UnwrapEnvelope(fetched));
				RaiseFloor(data3.Revision);
				result.Error = PrinterCatalogError.None;
				result.Catalog = data3;
				return result;
			}
			result.OnlineError = printerCatalogError2.ToString() + ": " + detail3;
			result.Error = printerCatalogError2;
			result.Detail = detail3;
		}
		else
		{
			result.OnlineError = fetchError ?? "";
		}
		if (data != null)
		{
			RaiseFloor(data.Revision);
			result.Error = PrinterCatalogError.None;
			result.Catalog = data;
			result.FromCache = true;
			result.Detail = "";
			return result;
		}
		if (fetched == null)
		{
			result.Error = ((text.Length > 0) ? printerCatalogError : PrinterCatalogError.NoCatalog);
			result.Detail = ((text.Length > 0) ? detail : result.OnlineError);
		}
		return result;
	}
}
