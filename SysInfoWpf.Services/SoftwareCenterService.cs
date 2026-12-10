using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services;

internal static class SoftwareCenterService
{
	public const string CatalogUrl = "https://hoangngocquanganh.com/qa98/api/v1/software/catalog.php";

	public static readonly TimeSpan RecheckEvery = TimeSpan.FromMinutes(2L);

	public const string PagesBaseUrl = "https://qa98-catalog-watch.pages.dev";

	public const string CpanelFreshnessUrl = "";

	private static readonly CatalogSourcePicker Picker = new CatalogSourcePicker();

	private static readonly HttpClient Http = NewHttp();

	private static string StorePath => Path.Combine(AppPaths.Local, "software", "catalog.envelope");

	public static string WorkRoot => AdminWorkDir.Under("software-run");

	public static string PortableRoot => AdminWorkDir.Under("software-portable");

	public static CpuArch MachineArch => RuntimeInformation.OSArchitecture switch
	{
		Architecture.X64 => CpuArch.X64, 
		Architecture.Arm64 => CpuArch.Arm64, 
		Architecture.X86 => CpuArch.X86, 
		_ => CpuArch.Unknown, 
	};

	private static string MetaPath => StorePath + ".meta";

	public static string LastSource => ReadMeta().Meta.Source;

	public static DateTime LastAskedUtc
	{
		get
		{
			long item = ReadMeta().At;
			if (item <= 0)
			{
				return default;
			}
			return DateTimeOffset.FromUnixTimeSeconds(item).UtcDateTime;
		}
	}

	public static int CleanupStaleWork()
	{
		int num = SoftwareInstallEngine.CleanupStaleWorkDirs(WorkRoot);
		if (!SoftwareInstallService.KeepInstallers)
		{
			num += InstallerCache.PurgeOlderThan(SoftwareInstallService.CacheRoot, SoftwareInstallEngine.StaleWorkDirAge, DateTime.UtcNow);
		}
		return num;
	}

	private static HttpClient NewHttp()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = false,
			AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli)
		});
		httpClient.Timeout = TimeSpan.FromSeconds(20L);
		httpClient.MaxResponseContentBufferSize = 5596501L;
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05-SoftwareCenter/1");
		return httpClient;
	}

	private static (CatalogMeta Meta, long At) ReadMeta()
	{
		try
		{
			string[] array = File.ReadAllLines(MetaPath);
			long result;
			return (Meta: new CatalogMeta
			{
				Etag = ((array.Length != 0) ? array[0].Trim() : ""),
				Source = ((array.Length > 2) ? array[2].Trim() : "")
			}, At: (array.Length > 1 && long.TryParse(array[1], out result)) ? result : 0);
		}
		catch (Exception)
		{
			return (Meta: new CatalogMeta(), At: 0L);
		}
	}

	private static void WriteMeta(CatalogMeta m)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(MetaPath));
			File.WriteAllLines(MetaPath, new string[3]
			{
				m.Etag ?? "",
				DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
				m.Source ?? ""
			});
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
		}
	}

	public static async Task<CatalogLoadResult> LoadCatalogAsync(bool force = false)
	{
		SoftwareCatalogStore store = NewStore();
		PairOutcome pairOutcome = await Picker.LoadAsync(Enumerable.Reverse(CatalogSourcePicker.Ordered("https://qa98-catalog-watch.pages.dev", "https://hoangngocquanganh.com/qa98/api/v1/software/catalog.php", "")).ToList(), ReadMeta().Meta, store.ReadCached().Length > 0, () => DateTimeOffset.UtcNow.ToUnixTimeSeconds(), () =>
		{
			long item = ReadMeta().At;
			long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			if (force || item <= 0 || num - item < 0 || num - item >= (long)RecheckEvery.TotalSeconds)
			{
				return (CatalogLoadResult)null;
			}
			CatalogLoadResult catalogLoadResult = SafeLoad(store, null, "", null);
			CatalogTrustResult trust = catalogLoadResult.Trust;
			return (trust == null || !trust.Ok) ? null : catalogLoadResult;
		}, FetchPairAsync, (string env, string err, string fr) => SafeLoad(store, env, err, fr)).ConfigureAwait(continueOnCapturedContext: false);
		if (pairOutcome.NewMeta != null)
		{
			WriteMeta(pairOutcome.NewMeta);
		}
		return pairOutcome.Result;
	}

	private static async Task<PairFetch> FetchPairAsync(CatalogSource s, string etag)
	{
		PairFetch f = new PairFetch();
		try
		{
			HttpClient http = Http;
			using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, s.CatalogUrl))
			{
				if (etag.Length > 0 && EntityTagHeaderValue.TryParse(etag, out EntityTagHeaderValue parsedValue))
				{
					req.Headers.IfNoneMatch.Add(parsedValue);
				}
				using HttpResponseMessage resp = await http.SendAsync(req).ConfigureAwait(continueOnCapturedContext: false);
				long num = (s.TrustedClock ? ApiSigner.ServerUnixFrom(resp.Headers.TryGetValues("X-HNQA-Time", out IEnumerable<string> values) ? string.Join("", values) : null, resp.Headers.Date) : 0);
				if (num > 0)
				{
					ApiSigner.LearnServerTime(num, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
				}
				f.Status = (int)resp.StatusCode;
				RetryConditionHeaderValue retryAfter = resp.Headers.RetryAfter;
				double? num2 = retryAfter?.Delta?.TotalSeconds;
				double value;
				if (!num2.HasValue)
				{
					DateTimeOffset? dateTimeOffset = retryAfter?.Date;
					if (dateTimeOffset.HasValue)
					{
						DateTimeOffset valueOrDefault = dateTimeOffset.GetValueOrDefault();
						value = (valueOrDefault - DateTimeOffset.UtcNow).TotalSeconds;
					}
					else
					{
						value = 0.0;
					}
				}
				else
				{
					value = num2.GetValueOrDefault();
				}
				f.RetryAfterSec = (int)Math.Clamp(value, 0.0, 3600.0);
				if (resp.StatusCode == HttpStatusCode.OK)
				{
					string text = CatalogPublishLogic.UnwrapEnvelope(await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false));
					if (text.Length > 0)
					{
						f.Catalog = text;
						f.Etag = resp.Headers.ETag?.ToString() ?? "";
					}
					else
					{
						f.Status = 0;
						f.Error = "no envelope";
					}
				}
			}
			if ((f.Status == 200 || f.Status == 304) && s.FreshnessUrl.Length > 0)
			{
				using HttpResponseMessage resp = await http.GetAsync(s.FreshnessUrl).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.IsSuccessStatusCode)
				{
					string text2 = CatalogPublishLogic.UnwrapEnvelope(await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false));
					if (text2.Length > 0)
					{
						f.Freshness = text2;
					}
				}
			}
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException || ex is InvalidOperationException)
		{
			f.Status = 0;
			f.Error = ex.Message;
		}
		return f;
	}

	public static CatalogLoadResult LoadCachedCatalog()
	{
		return SafeLoad(NewStore(), null, "", null);
	}

	private static SoftwareCatalogStore NewStore()
	{
		return new SoftwareCatalogStore(StorePath)
		{
			Durable = CatalogFloorStores.ForMachine(),
			MinIssuedAt = BuildStamp.FloorUnix
		};
	}

	private static CatalogLoadResult SafeLoad(SoftwareCatalogStore store, string env, string err, string freshness)
	{
		try
		{
			return store.Load(env, err, SoftwareCatalogKeys.Ring(), ApiSigner.UnixNow(), freshness);
		}
		catch (Exception ex)
		{
			Diag.Log("SoftwareCenter", "Error", "load catalog", ex);
			return new CatalogLoadResult
			{
				Trust = new CatalogTrustResult
				{
					Error = CatalogTrustError.BadEnvelope,
					Detail = ex.Message
				},
				OnlineError = err
			};
		}
	}

	public static void OpenUrl(string url)
	{
		if (SoftwareCatalogParser.IsHttps(url))
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			})?.Dispose();
		}
	}
}
