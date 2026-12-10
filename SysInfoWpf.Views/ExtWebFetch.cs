using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SysInfoWpf.Services;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Views;

internal static class ExtWebFetch
{
	private static readonly HttpClient ApiHttp = MakeApi();

	private static readonly HttpClient StoreHttp = MakeStore();

	private static readonly ExtWebCache Cache = new ExtWebCache();

	private static readonly ConcurrentDictionary<string, int> Hidden = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);

	private static readonly ConcurrentDictionary<string, ImageSource> Icons = new ConcurrentDictionary<string, ImageSource>(StringComparer.Ordinal);

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	private static DateTime _lastCall = DateTime.MinValue;

	private const long MaxIconBytes = 262144L;

	private static string HiddenKey(string q, bool english)
	{
		return (english ? "en|" : "vi|") + (q ?? "").ToLowerInvariant();
	}

	public static int ServerHidden(string normalizedQuery, bool english)
	{
		if (!Hidden.TryGetValue(HiddenKey(normalizedQuery, english), out var value))
		{
			return 0;
		}
		return value;
	}

	private static HttpClient MakeApi()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			ConnectTimeout = TimeSpan.FromSeconds(10L),
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L)
		})
		{
			Timeout = TimeSpan.FromSeconds(15L),
			MaxResponseContentBufferSize = 1048576L
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05");
		}
		catch (FormatException)
		{
		}
		return httpClient;
	}

	private static HttpClient MakeStore()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			ConnectTimeout = TimeSpan.FromSeconds(8L),
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L),
			AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli)
		})
		{
			Timeout = TimeSpan.FromSeconds(10L),
			MaxResponseContentBufferSize = 6291456L
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
			httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd(LanguageManager.IsEnglish ? "en" : "vi,en;q=0.8");
		}
		catch (FormatException)
		{
		}
		return httpClient;
	}

	public static async Task<(List<ExtWebItem> Items, ExtWebError Error)> SearchAsync(BrowserExtSearchConfig cfg, string normalizedQuery, bool english, CancellationToken ct)
	{
		if (normalizedQuery == null || cfg == null || cfg.Mode == ExtSearchMode.Off)
		{
			return (Items: new List<ExtWebItem>(), Error: ExtWebError.None);
		}
		if (Cache.TryGet(normalizedQuery, english, out var items))
		{
			return (Items: items, Error: ExtWebError.None);
		}
		List<ExtWebItem> items2 = new List<ExtWebItem>();
		ExtWebError err = ExtWebError.None;
		int hidden = 0;
		bool flag = default;
		foreach (var (url, store) in ExtWebSearchLogic.Sources(cfg, normalizedQuery, english))
		{
			await Gate.WaitAsync(ct);
			try
			{
				TimeSpan timeSpan = _lastCall + TimeSpan.FromSeconds(1L) - DateTime.UtcNow;
				if (timeSpan > TimeSpan.Zero)
				{
					await Task.Delay(timeSpan, ct);
				}
				_lastCall = DateTime.UtcNow;
			}
			finally
			{
				Gate.Release();
			}
			try
			{
				using HttpResponseMessage resp = await (store ? StoreHttp : ApiHttp).GetAsync(url, ct);
				err = ExtWebSearchLogic.ErrorOf((int)resp.StatusCode);
				if (err == ExtWebError.None)
				{
					string text = await resp.Content.ReadAsStringAsync(ct);
					items2 = (store ? ExtWebSearchLogic.ParseStoreHtml(text) : ExtWebSearchLogic.Parse(text));
					hidden = ((!store) ? ExtWebSearchLogic.HiddenCount(0, ExtWebSearchLogic.ParseTotal(text), items2.Count) : 0);
				}
			}
			catch (Exception ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				flag = !ct.IsCancellationRequested;
				if (flag)
				{
					flag = ((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException || ex is InvalidOperationException) ? true : false);
				}
				return flag;
			}).Invoke())
			{
				err = ExtWebError.Network;
				Diag.Silent("ExtWebFetch", ex);
			}
			ct.ThrowIfCancellationRequested();
			if (err != ExtWebError.None || items2.Count <= 0)
			{
				if (store && err != ExtWebError.None)
				{
					err = ExtWebError.Network;
				}
				continue;
			}
			break;
		}
		if (err == ExtWebError.None)
		{
			Cache.Put(normalizedQuery, english, items2);
			Hidden[HiddenKey(normalizedQuery, english)] = hidden;
		}
		return (Items: items2, Error: err);
	}

	public static Border Icon(string url, double size)
	{
		Border border = InstallHubWindow.ExtIcon(null, size);
		Image im;
		if (ExtWebSearchLogic.IsStoreIcon(url))
		{
			UIElement child = border.Child;
			im = child as Image;
			if (im != null)
			{
				if (Icons.TryGetValue(url, out var value))
				{
					if (value != null)
					{
						im.Source = value;
					}
					return border;
				}
				Load();
				return border;
			}
		}
		return border;
		async Task Load()
		{
			ImageSource img = null;
			try
			{
				using HttpResponseMessage resp = await ApiHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
				if (resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength.GetValueOrDefault() <= 262144)
				{
					using Stream s = await resp.Content.ReadAsStreamAsync();
					MemoryStream ms = new MemoryStream();
					byte[] buf = new byte[16384];
					long total = 0L;
					int num;
					while ((num = await s.ReadAsync(buf)) > 0)
					{
						total += num;
						if (total > 262144)
						{
							ms = null;
							break;
						}
						ms.Write(buf, 0, num);
					}
					if (ms != null)
					{
						ms.Position = 0L;
						img = await Task.Run((Func<ImageSource>)(() =>
						{
							BitmapImage bitmapImage = new BitmapImage();
							bitmapImage.BeginInit();
							bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
							bitmapImage.DecodePixelWidth = 48;
							bitmapImage.StreamSource = ms;
							bitmapImage.EndInit();
							bitmapImage.Freeze();
							return bitmapImage;
						}));
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("ExtWebFetch.icon", ex);
			}
			if (Icons.Count < 512)
			{
				Icons[url] = img;
			}
			if (img != null)
			{
				im.Source = img;
			}
		}
	}
}
