using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class CatalogSourcePicker
{
	public const int MaxTriesPerSource = 2;

	public static readonly TimeSpan RetryDelayMax = TimeSpan.FromSeconds(2L);

	public static readonly TimeSpan DownMin = TimeSpan.FromMinutes(1L);

	public static readonly TimeSpan DownMax = TimeSpan.FromMinutes(15L);

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, (int Fails, long Until)> _down = new Dictionary<string, (int, long)>(StringComparer.Ordinal);

	public Func<double> Random01 = () => Random.Shared.NextDouble();

	public Func<TimeSpan, Task> Delay = (TimeSpan d) => Task.Delay(d);

	private static int s_userRetry;

	public static List<CatalogSource> Ordered(string pagesBaseUrl, string cpanelCatalogUrl, string cpanelFreshnessUrl)
	{
		List<CatalogSource> list = new List<CatalogSource>();
		string text = (pagesBaseUrl ?? "").Trim().TrimEnd('/');
		if (SoftwareCatalogParser.IsHttps(text + "/"))
		{
			list.Add(new CatalogSource
			{
				Name = "pages",
				CatalogUrl = text + "/catalog.json",
				FreshnessUrl = (SoftwareCatalogParser.IsHttps(cpanelFreshnessUrl) ? (text + "/freshness.json") : "")
			});
		}
		if (SoftwareCatalogParser.IsHttps(cpanelCatalogUrl))
		{
			list.Add(new CatalogSource
			{
				Name = "cpanel",
				CatalogUrl = cpanelCatalogUrl,
				FreshnessUrl = (SoftwareCatalogParser.IsHttps(cpanelFreshnessUrl) ? cpanelFreshnessUrl : "")
			});
		}
		return list;
	}

	public bool IsDown(string source, long nowUnix)
	{
		if (_down.TryGetValue(source, out (int, long) value))
		{
			return nowUnix < value.Item2;
		}
		return false;
	}

	public static void RequestUserRetry()
	{
		Interlocked.Exchange(ref s_userRetry, 1);
	}

	private void MarkDown(string source, long nowUnix, int retryAfterSec)
	{
		int num;
		if (_down.TryGetValue(source, out (int, long) value))
		{
			(num, _) = value;
		}
		else
		{
			num = 0;
		}
		int num2 = num + 1;
		double val = Math.Min(DownMax.TotalSeconds, DownMin.TotalSeconds * Math.Pow(2.0, Math.Min(num2 - 1, 10))) * (0.75 + 0.25 * Random01());
		val = Math.Min(DownMax.TotalSeconds, Math.Max(val, retryAfterSec));
		_down[source] = (num2, nowUnix + (long)Math.Ceiling(val));
	}

	private TimeSpan RetryDelay(int attempt)
	{
		return TimeSpan.FromMilliseconds(Math.Min(RetryDelayMax.TotalMilliseconds, 500.0 * Math.Pow(2.0, attempt)) * (0.5 + 0.5 * Random01()));
	}

	public async Task<PairOutcome> LoadAsync(IReadOnlyList<CatalogSource> sources, CatalogMeta meta, bool hasCache, Func<long> nowUnix, Func<CatalogLoadResult> quick, Func<CatalogSource, string, Task<PairFetch>> fetch, Func<string, string, string, CatalogLoadResult> load, bool ignoreBackoff = false)
	{
		await _gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			bool force = ignoreBackoff | (Interlocked.Exchange(ref s_userRetry, 0) == 1);
			CatalogLoadResult catalogLoadResult = (force ? null : quick?.Invoke());
			if (catalogLoadResult != null)
			{
				return new PairOutcome
				{
					Result = catalogLoadResult
				};
			}
			if (meta == null)
			{
				meta = new CatalogMeta();
			}
			List<string> errors = new List<string>();
			CatalogLoadResult rejected = null;
			foreach (CatalogSource s in sources)
			{
				if (!force && IsDown(s.Name, nowUnix()))
				{
					errors.Add(s.Name + ": skipped (failed recently)");
					continue;
				}
				bool useEtag = hasCache && meta.Etag.Length > 0 && meta.Source == s.Name;
				bool retried304 = false;
				int retryAfter = 0;
				for (int t = 0; t < 2; t++)
				{
					PairFetch pairFetch = (await fetch(s, useEtag ? meta.Etag : "").ConfigureAwait(continueOnCapturedContext: false)) ?? new PairFetch
					{
						Error = "no response"
					};
					bool flag = s.FreshnessUrl.Length > 0 && string.IsNullOrWhiteSpace(pairFetch.Freshness);
					if (pairFetch.Status == 304 && !flag)
					{
						CatalogLoadResult catalogLoadResult2 = load(null, "", pairFetch.Freshness);
						if (catalogLoadResult2 != null && catalogLoadResult2.Trust?.Ok == true && catalogLoadResult2.FromCache)
						{
							_down.Remove(s.Name);
							return new PairOutcome
							{
								Result = catalogLoadResult2,
								Source = s.Name,
								NewMeta = meta
							};
						}
						if (!retried304)
						{
							retried304 = true;
							useEtag = false;
							t--;
							continue;
						}
						errors.Add(s.Name + ": 304 without usable cache");
						break;
					}
					if (pairFetch.Status == 200 && !string.IsNullOrWhiteSpace(pairFetch.Catalog) && !flag)
					{
						CatalogLoadResult catalogLoadResult3 = load(pairFetch.Catalog, "", pairFetch.Freshness);
						if (catalogLoadResult3 != null && catalogLoadResult3.Committed)
						{
							_down.Remove(s.Name);
							return new PairOutcome
							{
								Result = catalogLoadResult3,
								Source = s.Name,
								NewMeta = new CatalogMeta
								{
									Source = s.Name,
									Etag = (pairFetch.Etag ?? "")
								}
							};
						}
						rejected = catalogLoadResult3;
						errors.Add(s.Name + ": " + (catalogLoadResult3?.OnlineError ?? "rejected"));
						break;
					}
					string text;
					bool flag2;
					if (pairFetch.Status == 0)
					{
						text = pairFetch.Error;
					}
					else
					{
						int status = pairFetch.Status;
						flag2 = ((status == 200 || status == 304) ? true : false);
						text = (flag2 ? "freshness missing (incomplete pair)" : ("HTTP " + pairFetch.Status));
					}
					string text2 = text;
					errors.Add(s.Name + ": " + text2);
					if (pairFetch.Status == 429)
					{
						retryAfter = pairFetch.RetryAfterSec;
						break;
					}
					flag2 = pairFetch.Status == 0 || pairFetch.Status >= 500;
					if (!flag2)
					{
						int status = pairFetch.Status;
						bool flag3 = ((status == 200 || status == 304) ? true : false);
						flag2 = flag3;
					}
					if (!flag2 || t + 1 >= 2)
					{
						break;
					}
					await Delay(RetryDelay(t)).ConfigureAwait(continueOnCapturedContext: false);
				}
				MarkDown(s.Name, nowUnix(), retryAfter);
			}
			return new PairOutcome
			{
				Result = (rejected ?? load(null, string.Join("; ", errors), null))
			};
		}
		finally
		{
			_gate.Release();
		}
	}
}
