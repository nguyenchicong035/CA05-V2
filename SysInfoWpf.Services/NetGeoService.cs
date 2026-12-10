using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NetGeoService
{
	private static readonly object _gate = new object();

	private static volatile GeoDb _db;

	private static Task<GeoDb> _loading;

	private static DateTime _triedAt = DateTime.MinValue;

	private static string Dir => Path.Combine(AppPaths.Local, "NetMonitor");

	private static string BinPath => Path.Combine(Dir, "geo_country.bin");

	public static GeoDb Current => _db;

	public static Task<GeoDb> EnsureAsync()
	{
		lock (_gate)
		{
			return _loading ?? (_loading = Task.Run((Func<GeoDb>)LoadAndUpdate));
		}
	}

	private static GeoDb LoadAndUpdate()
	{
		try
		{
			if (_db == null && File.Exists(BinPath))
			{
				using FileStream s = File.OpenRead(BinPath);
				_db = NetGeoLogic.Read(s);
			}
			DateTime dateTime = ((_db != null && File.Exists(BinPath)) ? File.GetLastWriteTime(BinPath) : DateTime.MinValue);
			if (_triedAt > dateTime)
			{
				dateTime = _triedAt;
			}
			if (NetGeoLogic.NeedUpdate(_db?.Month, dateTime, DateTime.Now))
			{
				_triedAt = DateTime.Now;
				GeoDb geoDb = Download();
				if (geoDb != null)
				{
					_db = geoDb;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("NetMonitor", "Warn", "Bảng quốc gia DB-IP lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			lock (_gate)
			{
				_loading = null;
			}
		}
		return _db;
	}

	private static GeoDb Download()
	{
		CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromMinutes(5L));
		try
		{
			HttpClient http = new HttpClient
			{
				Timeout = Timeout.InfiniteTimeSpan
			};
			try
			{
				http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
				GeoDb geoDb = NetGeoLogic.Fetch((string month) =>
				{
					HttpResponseMessage result = http.GetAsync(NetGeoLogic.DownloadUrl(month), HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult();
					if (!result.IsSuccessStatusCode)
					{
						result.Dispose();
						return (Stream)null;
					}
					return result.Content.ReadAsStream(cts.Token);
				}, NetGeoLogic.MonthsToTry(DateTime.Now), _db?.Month, (string month, Exception ex) =>
				{
					Diag.Log("NetMonitor", "Warn", "Tải DB-IP " + month + " lỗi: " + Diag.Reason(ex), ex);
				}, 1000, cts.Token);
				if (cts.IsCancellationRequested)
				{
					return null;
				}
				if (geoDb == null)
				{
					return null;
				}
				Directory.CreateDirectory(Dir);
				string text = BinPath + ".tmp";
				using (FileStream s = File.Create(text))
				{
					NetGeoLogic.Write(geoDb, s);
				}
				File.Move(text, BinPath, overwrite: true);
				return geoDb;
			}
			finally
			{
				if (http != null)
				{
					((IDisposable)http).Dispose();
				}
			}
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}
}
