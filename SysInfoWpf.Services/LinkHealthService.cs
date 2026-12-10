using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Health;

namespace SysInfoWpf.Services;

internal static class LinkHealthService
{
	public const string Url = "https://hoangngocquanganh.com/qa98/api/v1/software/availability.php";

	private static readonly HttpClient Http = MakeHttp();

	private static readonly object Gate = new object();

	private static string _fetched;

	private static string _lastLogged = "";

	private static Task<string> _inflight;

	private static (long Rev, AvailabilityContext Ctx) _ctx;

	private static string CachePath => Path.Combine(AppPaths.Local, "availability.json");

	private static string SeqPath => Path.Combine(AppPaths.Local, "availability.seq");

	private static string LastPath => Path.Combine(AppPaths.Local, "availability.last");

	private static string MetaPath => LastPath + ".meta";

	private static bool On => AvailabilityKeys.PublicKeyPems.Length != 0;

	private static HttpClient MakeHttp()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate)
		});
		httpClient.Timeout = TimeSpan.FromSeconds(4L);
		httpClient.MaxResponseContentBufferSize = 524288L;
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05-SoftwareCenter/1");
		return httpClient;
	}

	public static Task<string> RefreshAsync()
	{
		if (!On || "https://hoangngocquanganh.com/qa98/api/v1/software/availability.php".Length == 0)
		{
			return Task.FromResult<string>(null);
		}
		lock (Gate)
		{
			return _inflight ?? (_inflight = Task.Run(async () =>
			{
				try
				{
					return await RefreshCoreAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
				finally
				{
					lock (Gate)
					{
						_inflight = null;
					}
				}
			}));
		}
	}

	private static async Task<string> RefreshCoreAsync()
	{
		_ = 1;
		try
		{
			(string Etag, long At, int WaitSec, int Fails) m = AvailabilityFetchPolicy.ParseMeta(ReadText(MetaPath));
			string last = ReadText(LastPath);
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			if (!AvailabilityFetchPolicy.Due(now, m.At, m.WaitSec))
			{
				return Keep(last);
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://hoangngocquanganh.com/qa98/api/v1/software/availability.php");
			if (last.Length > 0 && EntityTagHeaderValue.TryParse(m.Etag, out EntityTagHeaderValue parsedValue))
			{
				req.Headers.IfNoneMatch.Add(parsedValue);
			}
			int status = 0;
			int retryAfter = 0;
			string text = null;
			var (etag, _, _, _) = m;
			try
			{
				using HttpResponseMessage resp = await Http.SendAsync(req).ConfigureAwait(continueOnCapturedContext: false);
				status = (int)resp.StatusCode;
				RetryConditionHeaderValue retryAfter2 = resp.Headers.RetryAfter;
				double? num = retryAfter2?.Delta?.TotalSeconds;
				double value;
				if (!num.HasValue)
				{
					DateTimeOffset? dateTimeOffset = retryAfter2?.Date;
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
					value = num.GetValueOrDefault();
				}
				retryAfter = (int)Math.Clamp(value, 0.0, 3600.0);
				if (status == 200)
				{
					text = (await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false)).Trim();
					if (text.Length == 0 || text.Length > 524288)
					{
						text = null;
						status = 0;
					}
					else
					{
						etag = resp.Headers.ETag?.ToString() ?? "";
					}
				}
			}
			catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException)
			{
				Diag.Silent("Availability.Refresh", ex);
			}
			int num2 = status switch
			{
				304 => (last.Length > 0) ? 1 : 0, 
				200 => 1, 
				_ => 0, 
			};
			int fails = ((num2 == 0) ? (m.Fails + 1) : 0);
			if (text != null && text != last)
			{
				WriteText(LastPath, text);
			}
			WriteText(MetaPath, AvailabilityFetchPolicy.FormatMeta(etag, now, AvailabilityFetchPolicy.WaitSec(fails, retryAfter, Random.Shared.Next(0, 61)), fails));
			return (num2 != 0) ? Keep(text ?? last) : null;
		}
		catch (Exception ex2)
		{
			Diag.Silent("Availability.Refresh", ex2);
			return null;
		}
	}

	private static string Keep(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		lock (Gate)
		{
			_fetched = text;
			return text;
		}
	}

	public static HashSet<CatalogApp> HiddenApps(IReadOnlyCollection<CatalogApp> apps, string fetched = null)
	{
		if (fetched != null)
		{
			lock (Gate)
			{
				_fetched = fetched;
			}
		}
		AvailabilityDoc doc = Active((apps?.FirstOrDefault()?.Revision).GetValueOrDefault());
		return new HashSet<CatalogApp>(AvailabilityList.Hidden(apps, doc, KeyOf));
	}

	public static bool IsHidden(CatalogApp app, out string reason)
	{
		reason = "";
		if (app == null)
		{
			return false;
		}
		AvailabilityEntry availabilityEntry = AvailabilityList.Find(Active(app.Revision), KeyOf(app));
		if (availabilityEntry == null)
		{
			return false;
		}
		reason = availabilityEntry.Reason;
		return true;
	}

	private static (string, string, string, string) KeyOf(CatalogApp a)
	{
		return (a.Id ?? "", a.DirectPackage?.Slug ?? "", a.ApprovedVersion ?? "", (a.DirectVersion ?? a.Detection)?.Sha256 ?? "");
	}

	private static AvailabilityDoc Active(long rev)
	{
		if (!On || rev <= 0)
		{
			return null;
		}
		lock (Gate)
		{
			AvailabilityContext availabilityContext = Context(rev);
			if (availabilityContext == null)
			{
				return null;
			}
			long nowUnix = ApiSigner.UnixNow();
			long num = ReadSeq();
			string text = ReadText(CachePath);
			var (availabilityResult, flag, availabilityResult2) = AvailabilityList.Pick(_fetched, text, AvailabilityKeys.PublicKeyPems, availabilityContext, nowUnix, num);
			if (availabilityResult2 != null)
			{
				Report(availabilityResult2);
			}
			if (availabilityResult == null)
			{
				return null;
			}
			if (availabilityResult.Doc.Sequence > num)
			{
				WriteText(SeqPath, availabilityResult.Doc.Sequence.ToString(CultureInfo.InvariantCulture));
			}
			if (flag && _fetched.Trim() != text)
			{
				WriteText(CachePath, _fetched.Trim());
			}
			return availabilityResult.Doc;
		}
	}

	private static void Report(AvailabilityResult r)
	{
		string text = r.Error.ToString() + "|" + r.Detail;
		if (!(text == _lastLogged))
		{
			_lastLogged = text;
			Diag.Log("Availability", (r.Error == AvailabilityError.AdminDisabled) ? "Info" : "Warn", "availability.json bi tu choi: " + r.Error.ToString() + " " + r.Detail + " - hien moi goi");
		}
	}

	private static AvailabilityContext Context(long rev)
	{
		if (_ctx.Ctx != null && _ctx.Rev == rev)
		{
			return _ctx.Ctx;
		}
		CatalogLoadResult catalogLoadResult = SoftwareCenterService.LoadCachedCatalog();
		CatalogTrustResult trust = catalogLoadResult.Trust;
		SoftwareCatalog softwareCatalog = ((trust != null && trust.Ok) ? catalogLoadResult.Trust.Catalog : null);
		if (softwareCatalog == null || softwareCatalog.Revision != rev)
		{
			return null;
		}
		AvailabilityContext availabilityContext = new AvailabilityContext
		{
			CatalogRevision = softwareCatalog.Revision,
			CatalogSha256 = catalogLoadResult.Trust.PayloadSha256,
			PackageCount = softwareCatalog.Packages.Count,
			Disabled = softwareCatalog.AvailabilityDisabled,
			RevokedKids = softwareCatalog.AvailabilityRevokedKids
		};
		_ctx = (Rev: rev, Ctx: availabilityContext);
		return availabilityContext;
	}

	private static long ReadSeq()
	{
		if (!long.TryParse(ReadText(SeqPath), out var result) || result <= 0)
		{
			return 0L;
		}
		return result;
	}

	private static string ReadText(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : "";
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			return "";
		}
	}

	private static void WriteText(string path, string text)
	{
		string text2 = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(text2, text, Encoding.UTF8);
			File.Move(text2, path, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Diag.Silent("Availability.Write", ex);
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
}
