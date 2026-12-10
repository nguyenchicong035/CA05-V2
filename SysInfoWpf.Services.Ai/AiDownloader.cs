using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Ai;

internal static class AiDownloader
{
	private static readonly HttpClient Http = CreateHttp();

	private const int StallSeconds = 90;

	private static HttpClient CreateHttp()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AutomaticDecompression = DecompressionMethods.None,
			AllowAutoRedirect = true,
			MaxAutomaticRedirections = 8
		});
		httpClient.Timeout = Timeout.InfiniteTimeSpan;
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05/3 (ai-search)");
		return httpClient;
	}

	public static async Task DownloadAllAsync(Action<long, long> progress, CancellationToken ct)
	{
		Directory.CreateDirectory(AiModelManifest.ModelDir);
		long total = AiModelManifest.DownloadBytes;
		long before = 0L;
		foreach (AiModelManifest.FileSpec f in AiModelManifest.ModelFiles.OrderBy((AiModelManifest.FileSpec fileSpec) => fileSpec.Size))
		{
			string text = Path.Combine(AiModelManifest.ModelDir, f.Name);
			if (!Ok(text, f))
			{
				long b0 = before;
				await FetchAsync(f, text, (long n) =>
				{
					progress?.Invoke(b0 + n, total);
				}, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			before += f.Size;
			progress?.Invoke(before, total);
		}
	}

	private static bool Ok(string path, AiModelManifest.FileSpec f)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists && fileInfo.Length == f.Size;
		}
		catch (Exception)
		{
			return false;
		}
	}

	internal static async Task FetchAsync(AiModelManifest.FileSpec f, string dest, Action<long> progress, CancellationToken ct)
	{
		string[] urls = f.Urls;
		int i = 0;
		while (true)
		{
			try
			{
				await FetchFromAsync(f, urls[i], dest, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				break;
			}
			catch (Exception ex) when (i < urls.Length - 1 && !ct.IsCancellationRequested)
			{
				Diag.Log("AiSearch", "Warn", $"tải {f.Name} từ {new Uri(urls[i]).Host} lỗi, thử nguồn sau: " + Diag.Reason(ex), ex);
			}
			i++;
		}
	}

	private static async Task FetchFromAsync(AiModelManifest.FileSpec f, string url, string dest, Action<long> progress, CancellationToken ct)
	{
		string part = dest + ".part";
		long num = (File.Exists(part) ? new FileInfo(part).Length : 0);
		if (num > f.Size)
		{
			File.Delete(part);
			num = 0L;
		}
		if (num < f.Size)
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			if (num > 0)
			{
				req.Headers.Range = new RangeHeaderValue(num, null);
			}
			using CancellationTokenSource stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
			stall.CancelAfter(TimeSpan.FromSeconds(90L));
			try
			{
				await ReceiveAsync(f, req, part, num, progress, stall).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (!ct.IsCancellationRequested)
			{
				throw new IOException(f.Name + ": download stalled");
			}
		}
		if (new FileInfo(part).Length != f.Size)
		{
			throw new IOException(f.Name + ": incomplete download");
		}
		if (!(await HashOkAsync(part, f.Sha256, ct).ConfigureAwait(continueOnCapturedContext: false)))
		{
			File.Delete(part);
			throw new InvalidDataException(f.Name + ": SHA-256 mismatch");
		}
		File.Move(part, dest, overwrite: true);
	}

	private static async Task ReceiveAsync(AiModelManifest.FileSpec f, HttpRequestMessage req, string part, long have, Action<long> progress, CancellationTokenSource stall)
	{
		CancellationToken ct = stall.Token;
		using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (have > 0 && resp.StatusCode != HttpStatusCode.PartialContent)
		{
			have = 0L;
		}
		resp.EnsureSuccessStatusCode();
		using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		using FileStream fs = new FileStream(part, (have > 0) ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
		byte[] buf = new byte[65536];
		long done = have;
		long lastTick = 0L;
		while (true)
		{
			int num;
			int n = (num = await src.ReadAsync(buf, ct).ConfigureAwait(continueOnCapturedContext: false));
			if (num > 0)
			{
				if (done + n > f.Size)
				{
					throw new InvalidDataException(f.Name + ": too large");
				}
				await fs.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(continueOnCapturedContext: false);
				done += n;
				stall.CancelAfter(TimeSpan.FromSeconds(90L));
				if (done - lastTick > 1048576)
				{
					lastTick = done;
					progress?.Invoke(done);
				}
				continue;
			}
			break;
		}
	}

	private static async Task<bool> HashOkAsync(string path, string sha, CancellationToken ct)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
		return string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(continueOnCapturedContext: false)), sha, StringComparison.OrdinalIgnoreCase);
	}
}
