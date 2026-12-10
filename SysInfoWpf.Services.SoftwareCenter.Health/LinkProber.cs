using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class LinkProber
{
	private sealed class Head
	{
		public ProbeOutcome? Fail;

		public string Reason = "";

		public string Note = "";

		public string Fingerprint = "";

		public long? Total;

		public bool TooBig;
	}

	private sealed class Source
	{
		public string Url = "";

		public string Sha256 = "";

		public long Size;

		public Head H;
	}

	private readonly HttpMessageInvoker _http;

	private readonly ConcurrentDictionary<string, SemaphoreSlim> _hosts = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

	public int PerHost = 2;

	public TimeSpan HeaderTimeout = TimeSpan.FromSeconds(30L);

	public TimeSpan DownloadTimeout = TimeSpan.FromMinutes(20L);

	public TimeSpan MaxRetryWait = TimeSpan.FromSeconds(60L);

	public TimeSpan RetryDelay = TimeSpan.FromSeconds(5L);

	public long MaxFileBytes = 2147483648L;

	public string UserAgent = "CA05-CatalogWatch/1";

	public string GithubToken = "";

	public LinkProber(HttpMessageInvoker http)
	{
		_http = http;
	}

	public async Task<ProbeResult> ProbeAsync(IReadOnlyList<ProbeTarget> group, VariantState state, DateTime nowUtc, CancellationToken ct)
	{
		ProbeResult res = new ProbeResult();
		List<(ProbeTarget T, List<Source> Alive, ProbeOutcome? Fail, string Reason, string Note)> perTarget = new List<(ProbeTarget, List<Source>, ProbeOutcome?, string, string)>();
		foreach (ProbeTarget t in group)
		{
			List<Source> sources = new List<Source>();
			if (t.IsWinget)
			{
				string murl = LinkProbeLogic.WingetManifestUrl(t.ManifestId, t.Version);
				res.Tried.Add(LinkProbeLogic.PublicUrl(murl));
				var (yaml, item, text) = await GetTextAsync(murl, ct);
				if (item.HasValue)
				{
					perTarget.Add((t, null, item, (text == "HTTP 404") ? "winget manifest missing" : ("winget manifest " + text), murl));
					continue;
				}
				List<WingetInstaller> list = LinkProbeLogic.PickInstallers(LinkProbeLogic.ParseInstallerYaml(yaml), t.Arch);
				if (list.Count == 0)
				{
					perTarget.Add((t, null, ProbeOutcome.Broken, "winget manifest has no installers", murl));
					continue;
				}
				sources.AddRange(list.Select((WingetInstaller i) => new Source
				{
					Url = i.Url,
					Sha256 = i.Sha256
				}));
			}
			else
			{
				sources.Add(new Source
				{
					Url = t.Url,
					Sha256 = t.Sha256,
					Size = t.SizeBytes
				});
				sources.AddRange(t.Fallbacks.Select((string f) => new Source
				{
					Url = f,
					Sha256 = t.Sha256,
					Size = t.SizeBytes
				}));
			}
			foreach (Source item3 in sources)
			{
				res.Tried.Add(LinkProbeLogic.PublicUrl(item3.Url));
				Source source = item3;
				source.H = await HeadAsync(item3.Url, item3.Size, ct);
			}
			List<Source> list2 = sources.Where((Source s) => !s.H.Fail.HasValue).ToList();
			if (list2.Count > 0)
			{
				perTarget.Add((t, list2, null, "", ""));
				continue;
			}
			Source source2 = sources.FirstOrDefault((Source s) => s.H.Fail == ProbeOutcome.Transient) ?? sources[0];
			perTarget.Add((t, null, source2.H.Fail, source2.H.Reason, LinkProbeLogic.PublicUrl(source2.Url) + " " + source2.H.Note));
		}
		res.Fingerprint = string.Join(";", from s in perTarget.Where(((ProbeTarget T, List<Source> Alive, ProbeOutcome? Fail, string Reason, string Note) p) => p.Alive != null).SelectMany(((ProbeTarget T, List<Source> Alive, ProbeOutcome? Fail, string Reason, string Note) p) => p.Alive)
			select s.H.Fingerprint);
		bool full = perTarget.All(((ProbeTarget T, List<Source> Alive, ProbeOutcome? Fail, string Reason, string Note) p) => p.Alive != null) && LinkHealthLogic.NeedsFullHash(state, res.Fingerprint, nowUtc);
		List<(ProbeOutcome O, string Reason, string Note)> done = new List<(ProbeOutcome, string, string)>();
		bool skipped = false;
		foreach (var item4 in perTarget)
		{
			if (item4.Alive == null)
			{
				done.Add((item4.Fail.Value, item4.Reason, item4.Note));
				continue;
			}
			if (!full)
			{
				done.Add((ProbeOutcome.Ok, "", ""));
				continue;
			}
			(ProbeOutcome O, string Reason, string Note)? best = null;
			foreach (Source item5 in item4.Alive.Where((Source s) => !s.H.TooBig))
			{
				var (probeOutcome, item2, text2) = await HashAsync(item5.Url, item5.Sha256, item5.Size, ct);
				if (probeOutcome.HasValue)
				{
					if (probeOutcome == ProbeOutcome.Ok)
					{
						best = (probeOutcome.Value, "", "");
						break;
					}
					if (!best.HasValue || best.Value.O != ProbeOutcome.Transient)
					{
						best = (probeOutcome.Value, item2, LinkProbeLogic.PublicUrl(item5.Url) + " " + text2);
					}
				}
			}
			if (!best.HasValue)
			{
				skipped = true;
			}
			else
			{
				done.Add(best.Value);
			}
		}
		res.Outcome = LinkProbeLogic.Worst(done.Select(((ProbeOutcome O, string Reason, string Note) d) => d.O));
		res.Skipped = skipped && res.Outcome == ProbeOutcome.Ok;
		res.Hashed = full && !skipped && res.Outcome == ProbeOutcome.Ok;
		if (res.Outcome != ProbeOutcome.Ok)
		{
			(ProbeOutcome, string, string) tuple3 = done.First(((ProbeOutcome O, string Reason, string Note) d) => d.O == res.Outcome);
			res.Reason = tuple3.Item2;
			res.Note = tuple3.Item3.Trim();
		}
		else if (res.Skipped)
		{
			res.Note = "file larger than download limit for this run";
		}
		return res;
	}

	public async Task<Discovery> DiscoverAsync(ProbeTarget t, CancellationToken ct)
	{
		Discovery d = new Discovery();
		if (!SoftwareCatalogParser.IsSafeWingetId(t.ManifestId) || t.Version.Length == 0)
		{
			return d;
		}
		string murl = LinkProbeLogic.WingetManifestUrl(t.ManifestId, t.Version);
		var (yaml, probeOutcome, _) = await GetTextAsync(murl, ct);
		if (!probeOutcome.HasValue)
		{
			List<WingetInstaller> inst = LinkProbeLogic.PickInstallers(LinkProbeLogic.ParseInstallerYaml(yaml), t.Arch);
			d.ManifestUrl = murl;
			if (t.IsWinget || t.Sha256.Length != 64)
			{
				d.Kind = "needs_review";
				d.Note = "winget manifest exists but installer does not serve the expected file";
				return d;
			}
			foreach (WingetInstaller i in inst.Where((WingetInstaller wingetInstaller) => string.Equals(wingetInstaller.Sha256, t.Sha256, StringComparison.OrdinalIgnoreCase) && LinkProbeLogic.PublicUrl(wingetInstaller.Url) != LinkProbeLogic.PublicUrl(t.Url)))
			{
				if ((await HashAsync(i.Url, t.Sha256, t.SizeBytes, ct)).Item1 == ProbeOutcome.Ok)
				{
					d.Kind = "same_artifact";
					d.CandidateVersion = t.Version;
					d.CandidateUrl = LinkProbeLogic.PublicUrl(i.Url);
					d.CandidateSha256 = t.Sha256;
					d.Note = "same sha256 verified by download" + ((LinkProbeLogic.PublicUrl(i.Url) != i.Url) ? "; query removed from url" : "");
					return d;
				}
			}
			if (inst.Count > 0 && inst.All((WingetInstaller wingetInstaller) => !string.Equals(wingetInstaller.Sha256, t.Sha256, StringComparison.OrdinalIgnoreCase)))
			{
				d.Kind = "needs_review";
				d.Note = "winget has same version with different sha256";
				d.CandidateSha256 = inst[0].Sha256;
				d.CandidateUrl = LinkProbeLogic.PublicUrl(inst[0].Url);
			}
			return d;
		}
		if (probeOutcome != ProbeOutcome.Broken)
		{
			return d;
		}
		string api = LinkProbeLogic.WingetDirApiUrl(t.ManifestId);
		var (json, probeOutcome2, text) = await GetTextAsync(api, ct);
		if (probeOutcome2 == ProbeOutcome.Broken && text == "HTTP 404")
		{
			d.Kind = "retire_candidate";
			d.Note = "package folder missing from winget-pkgs";
			d.ManifestUrl = api;
			return d;
		}
		if (probeOutcome2.HasValue)
		{
			return d;
		}
		(string Name, string Path, string Sha) newer = (from v in LinkProbeLogic.ParseGithubDirListing(json)
			where LinkProbeLogic.CompareVersions(v.Name, t.Version) > 0
			select v).OrderByDescending(((string Name, string Path, string Sha) v) => v.Name, Comparer<string>.Create(LinkProbeLogic.CompareVersions)).FirstOrDefault();
		if (newer.Name == null)
		{
			d.Kind = "needs_review";
			d.Note = "approved version missing from winget-pkgs, no newer version";
			return d;
		}
		string nurl = LinkProbeLogic.WingetManifestUrl(t.ManifestId, newer.Name);
		(string, ProbeOutcome?, string) tuple3 = await GetTextAsync(nurl, ct);
		string item = tuple3.Item1;
		ProbeOutcome? item2 = tuple3.Item2;
		List<WingetInstaller> list = ((!item2.HasValue) ? LinkProbeLogic.PickInstallers(LinkProbeLogic.ParseInstallerYaml(item), t.Arch) : new List<WingetInstaller>());
		d.Kind = "new_artifact";
		d.CandidateVersion = newer.Name;
		d.ManifestUrl = nurl;
		d.ManifestRef = newer.Path + "@" + newer.Sha;
		if (list.Count > 0)
		{
			d.CandidateUrl = LinkProbeLogic.PublicUrl(list[0].Url);
			d.CandidateSha256 = list[0].Sha256;
		}
		d.Note = "approved version missing from winget-pkgs; newer manifest found (needs review, not downloaded)";
		return d;
	}

	private async Task<(HttpResponseMessage R, ProbeOutcome? Fail, string Reason)> SendAsync(string url, bool range, CancellationToken ct)
	{
		for (int hop = 0; hop <= 5; hop++)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri u) || u.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo))
			{
				return (R: null, Fail: ProbeOutcome.Broken, Reason: (hop == 0) ? "url is not https" : "redirect to non-https");
			}
			if ((u.HostNameType == UriHostNameType.IPv4 || u.HostNameType == UriHostNameType.IPv6) && LinkProbeLogic.IsBlockedAddress(IPAddress.Parse(u.DnsSafeHost)))
			{
				return (R: null, Fail: ProbeOutcome.Broken, Reason: "private address");
			}
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, u);
			httpRequestMessage.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
			if (u.Host == "api.github.com")
			{
				httpRequestMessage.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
				if (GithubToken.Length > 0)
				{
					httpRequestMessage.Headers.TryAddWithoutValidation("Authorization", "Bearer " + GithubToken);
				}
			}
			if (range)
			{
				httpRequestMessage.Headers.Range = new RangeHeaderValue(0L, 63L);
			}
			HttpResponseMessage httpResponseMessage;
			try
			{
				httpResponseMessage = await _http.SendAsync(httpRequestMessage, ct);
			}
			catch (OperationCanceledException) when (!ct.IsCancellationRequested)
			{
				return (R: null, Fail: ProbeOutcome.Transient, Reason: "timeout");
			}
			catch (HttpRequestException ex2) when (ex2.InnerException is BlockedAddressException || ex2.InnerException?.InnerException is BlockedAddressException)
			{
				return (R: null, Fail: ProbeOutcome.Broken, Reason: "private address");
			}
			catch (HttpRequestException ex3)
			{
				return (R: null, Fail: ProbeOutcome.Transient, Reason: "network error: " + ex3.Message);
			}
			int statusCode = (int)httpResponseMessage.StatusCode;
			if (statusCode >= 300 && statusCode < 400 && httpResponseMessage.Headers.Location != null)
			{
				url = new Uri(u, httpResponseMessage.Headers.Location).ToString();
				httpResponseMessage.Dispose();
				continue;
			}
			return (R: httpResponseMessage, Fail: null, Reason: "");
		}
		return (R: null, Fail: ProbeOutcome.Broken, Reason: "too many redirects");
	}

	private async Task<(HttpResponseMessage R, ProbeOutcome? Fail, string Reason)> SendRetryAsync(string url, bool range, CancellationToken ct)
	{
		(HttpResponseMessage R, ProbeOutcome? Fail, string Reason) last = default;
		for (int attempt = 0; attempt < 2; attempt++)
		{
			last = await SendAsync(url, range, ct);
			if (last.R == null && last.Fail != ProbeOutcome.Transient)
			{
				return last;
			}
			int num = (int)((last.R != null) ? last.R.StatusCode : ((HttpStatusCode)0));
			ProbeOutcome? probeOutcome = ((last.R == null) ? last.Fail : LinkProbeLogic.ClassifyStatus(num));
			if (!probeOutcome.HasValue || (probeOutcome == ProbeOutcome.Broken && num != 401 && num != 403))
			{
				return last;
			}
			if (attempt == 1)
			{
				break;
			}
			TimeSpan timeSpan = RetryDelay;
			RetryConditionHeaderValue retryConditionHeaderValue = last.R?.Headers.RetryAfter;
			if (retryConditionHeaderValue != null)
			{
				TimeSpan timeSpan2 = retryConditionHeaderValue.Delta ?? (retryConditionHeaderValue.Date.HasValue ? (retryConditionHeaderValue.Date.Value - DateTimeOffset.UtcNow) : TimeSpan.Zero);
				if (timeSpan2 > MaxRetryWait)
				{
					break;
				}
				if (timeSpan2 > timeSpan)
				{
					timeSpan = timeSpan2;
				}
			}
			last.R?.Dispose();
			await Task.Delay(timeSpan, ct);
		}
		return last;
	}

	private static string StatusReason(HttpResponseMessage r)
	{
		int statusCode = (int)r.StatusCode;
		if (statusCode == 401 || statusCode == 403)
		{
			return $"HTTP {statusCode} (repeated)";
		}
		return "HTTP " + statusCode.ToString(CultureInfo.InvariantCulture);
	}

	private SemaphoreSlim Gate(string url)
	{
		Uri result;
		return _hosts.GetOrAdd(Uri.TryCreate(url, UriKind.Absolute, out result) ? result.Host : "", (string _) => new SemaphoreSlim(PerHost));
	}

	private async Task<(string Text, ProbeOutcome? Fail, string Reason)> GetTextAsync(string url, CancellationToken ct)
	{
		SemaphoreSlim gate = Gate(url);
		await gate.WaitAsync(ct);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(HeaderTimeout);
		try
		{
			var (httpResponseMessage, item, item2) = await SendRetryAsync(url, range: false, cts.Token);
			if (httpResponseMessage == null)
			{
				return (Text: null, Fail: item, Reason: item2);
			}
			using (httpResponseMessage)
			{
				ProbeOutcome? item3 = LinkProbeLogic.ClassifyStatus((int)httpResponseMessage.StatusCode);
				if (item3.HasValue)
				{
					return (Text: null, Fail: item3, Reason: StatusReason(httpResponseMessage));
				}
				using Stream s = await httpResponseMessage.Content.ReadAsStreamAsync(cts.Token);
				byte[] buf = new byte[1048577];
				int n = 0;
				int k = default;
				while (true)
				{
					bool flag = n < buf.Length;
					if (flag)
					{
						int num;
						k = (num = await s.ReadAsync(buf.AsMemory(n), cts.Token));
						flag = num > 0;
					}
					if (!flag)
					{
						break;
					}
					n += k;
				}
				if (n > 1048576)
				{
					return (Text: null, Fail: ProbeOutcome.Broken, Reason: "manifest too large");
				}
				return (Text: Encoding.UTF8.GetString(buf, 0, n), Fail: null, Reason: "");
			}
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return (Text: null, Fail: ProbeOutcome.Transient, Reason: "timeout");
		}
		catch (Exception ex2) when (ex2 is HttpRequestException || ex2 is IOException)
		{
			return (Text: null, Fail: ProbeOutcome.Transient, Reason: "network error: " + ex2.Message);
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task<Head> HeadAsync(string url, long size, CancellationToken ct)
	{
		Head h = new Head();
		SemaphoreSlim gate = Gate(url);
		await gate.WaitAsync(ct);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(HeaderTimeout);
		try
		{
			var (r, fail, reason) = await SendRetryAsync(url, range: true, cts.Token);
			if (r == null)
			{
				h.Fail = fail;
				h.Reason = reason;
				return h;
			}
			using (r)
			{
				int statusCode = (int)r.StatusCode;
				ProbeOutcome? fail2 = LinkProbeLogic.ClassifyStatus(statusCode);
				if (fail2.HasValue)
				{
					h.Fail = fail2;
					h.Reason = StatusReason(r);
					return h;
				}
				HttpContentHeaders ch = r.Content.Headers;
				if (LinkProbeLogic.IsHtmlContentType(ch.ContentType?.MediaType))
				{
					h.Fail = ProbeOutcome.Broken;
					h.Reason = "HTML page";
					h.Note = "content-type " + ch.ContentType.MediaType;
					return h;
				}
				h.Total = ((statusCode != 206) ? ch.ContentLength : ch.ContentRange?.Length);
				byte[] buf = new byte[64];
				int n = 0;
				using (Stream s = await r.Content.ReadAsStreamAsync(cts.Token))
				{
					int k = default;
					while (true)
					{
						bool flag = n < buf.Length;
						if (flag)
						{
							int num;
							k = (num = await s.ReadAsync(buf.AsMemory(n), cts.Token));
							flag = num > 0;
						}
						if (flag)
						{
							n += k;
							continue;
						}
						break;
					}
				}
				if (LinkProbeLogic.LooksLikeHtml(buf, n))
				{
					h.Fail = ProbeOutcome.Broken;
					h.Reason = "HTML page";
					return h;
				}
				if (LinkProbeLogic.SizeMismatch(size, h.Total))
				{
					h.Fail = ProbeOutcome.HashMismatch;
					h.Reason = "size mismatch";
					h.Note = $"expected {size} got {h.Total}";
					return h;
				}
				h.Fingerprint = LinkProbeLogic.Fingerprint(r.Headers.ETag?.Tag, ch.LastModified?.ToString("R", CultureInfo.InvariantCulture), h.Total);
				h.TooBig = (h.Total ?? size) > MaxFileBytes;
				return h;
			}
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			h.Fail = ProbeOutcome.Transient;
			h.Reason = "timeout";
			return h;
		}
		catch (Exception ex2) when (ex2 is HttpRequestException || ex2 is IOException)
		{
			h.Fail = ProbeOutcome.Transient;
			h.Reason = "network error";
			h.Note = ex2.Message;
			return h;
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task<(ProbeOutcome? O, string Reason, string Note)> HashAsync(string url, string sha256, long size, CancellationToken ct)
	{
		SemaphoreSlim gate = Gate(url);
		await gate.WaitAsync(ct);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(DownloadTimeout);
		try
		{
			var (httpResponseMessage, probeOutcome, item) = await SendRetryAsync(url, range: false, cts.Token);
			if (httpResponseMessage == null)
			{
				return (O: probeOutcome.Value, Reason: item, Note: "");
			}
			using (httpResponseMessage)
			{
				ProbeOutcome? probeOutcome2 = LinkProbeLogic.ClassifyStatus((int)httpResponseMessage.StatusCode);
				if (probeOutcome2.HasValue)
				{
					return (O: probeOutcome2.Value, Reason: StatusReason(httpResponseMessage), Note: "");
				}
				long limit = ((size > 0) ? LinkProbeLogic.ByteLimit(size) : Math.Min(MaxFileBytes, 2147483648L));
				using IncrementalHash sha257 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				byte[] buf = new byte[81920];
				long total = 0L;
				using (Stream s = await httpResponseMessage.Content.ReadAsStreamAsync(cts.Token))
				{
					int num;
					while ((num = await s.ReadAsync(buf, cts.Token)) > 0)
					{
						total += num;
						if (total > limit)
						{
							return (size > 0) ? (O: ProbeOutcome.HashMismatch, Reason: "size mismatch", Note: $"more than {size} bytes") : (O: default(ProbeOutcome), Reason: "", Note: "");
						}
						sha257.AppendData(buf, 0, num);
					}
				}
				if (LinkProbeLogic.SizeMismatch(size, total))
				{
					return (O: ProbeOutcome.HashMismatch, Reason: "size mismatch", Note: $"expected {size} got {total}");
				}
				string text = Convert.ToHexString(sha257.GetHashAndReset()).ToLowerInvariant();
				if (sha256.Length == 64 && !string.Equals(text, sha256, StringComparison.OrdinalIgnoreCase))
				{
					return (O: ProbeOutcome.HashMismatch, Reason: "sha256 mismatch", Note: "expected " + sha256 + " got " + text);
				}
				if (sha256.Length != 64)
				{
					return (O: ProbeOutcome.Broken, Reason: "no sha256 to compare", Note: "");
				}
				return (O: ProbeOutcome.Ok, Reason: "", Note: "");
			}
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return (O: ProbeOutcome.Transient, Reason: "timeout", Note: "");
		}
		catch (Exception ex2) when (ex2 is HttpRequestException || ex2 is IOException)
		{
			return (O: ProbeOutcome.Transient, Reason: "network error", Note: ex2.Message);
		}
		finally
		{
			gate.Release();
		}
	}
}
