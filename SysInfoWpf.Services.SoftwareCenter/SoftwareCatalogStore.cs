using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareCatalogStore
{
	private sealed class FreshnessEval
	{
		public FreshnessState State;

		public string Detail = "";

		public FreshnessDoc Best;

		public string BestFetchedEnv;

		public List<FreshnessBlock> Blocked = new List<FreshnessBlock>();
	}

	private readonly string _path;

	private readonly string _floorPath;

	public DurableCatalogFloor Durable { get; set; }

	public long MinIssuedAt { get; set; }

	private string FreshnessPath => _path + ".freshness";

	public SoftwareCatalogStore(string path)
		: this(path, DefaultFloorPath(path))
	{
	}

	public SoftwareCatalogStore(string path, string floorPath)
	{
		_path = path;
		_floorPath = floorPath;
	}

	private static string DefaultFloorPath(string path)
	{
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(path));
		return Path.Combine(Path.GetDirectoryName(directoryName) ?? directoryName, Path.GetFileName(directoryName) + "-" + Path.GetFileName(path) + ".floor");
	}

	public long ReadFloor()
	{
		try
		{
			long result;
			return (File.Exists(_floorPath) && long.TryParse(File.ReadAllText(_floorPath, Encoding.ASCII).Trim(), out result) && result > 0) ? result : 0;
		}
		catch (IOException)
		{
			return 0L;
		}
		catch (UnauthorizedAccessException)
		{
			return 0L;
		}
	}

	private void RaiseFloor(long revision)
	{
		if (revision <= ReadFloor())
		{
			return;
		}
		string text = _floorPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_floorPath));
			File.WriteAllText(text, revision.ToString(CultureInfo.InvariantCulture), Encoding.ASCII);
			File.Move(text, _floorPath, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
			{
			}
		}
	}

	public string ReadCached()
	{
		try
		{
			return File.Exists(_path) ? File.ReadAllText(_path, Encoding.ASCII) : "";
		}
		catch (IOException)
		{
			return "";
		}
		catch (UnauthorizedAccessException)
		{
			return "";
		}
	}

	public void Save(string envelope)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_path));
		string text = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllText(text, envelope, Encoding.ASCII);
			File.Move(text, _path, overwrite: true);
		}
		finally
		{
			File.Delete(text);
		}
	}

	public CatalogLoadResult Load(string fetched, string fetchError, LicenseKeyRing ring, long nowUnix)
	{
		return Load(fetched, fetchError, ring, nowUnix, null);
	}

	public CatalogLoadResult Load(string fetched, string fetchError, LicenseKeyRing ring, long nowUnix, string fetchedFreshness)
	{
		CatalogFloor catalogFloor = Durable?.Read();
		string text = ReadCached();
		CatalogTrustResult catalogTrustResult = ((text.Length > 0) ? SoftwareCatalogTrust.Verify(text, ring, nowUnix, 0L) : null);
		long num = (catalogTrustResult?.Catalog?.Revision).GetValueOrDefault();
		if (catalogTrustResult != null && catalogTrustResult.Error == CatalogTrustError.Expired)
		{
			num = SoftwareCatalogTrust.CachedRevision(text, ring, nowUnix);
		}
		long num2 = Math.Max(ReadFloor(), catalogFloor?.Revision ?? 0);
		long num3 = catalogFloor?.CatalogIssuedAt ?? 0;
		if (catalogTrustResult != null && catalogTrustResult.Ok && (catalogTrustResult.Catalog.Revision < num2 || catalogTrustResult.Catalog.IssuedAt < num3))
		{
			catalogTrustResult = new CatalogTrustResult
			{
				Error = CatalogTrustError.Rollback,
				Detail = $"cached revision {catalogTrustResult.Catalog.Revision} < {num2}"
			};
		}
		if (num > num2)
		{
			RaiseFloor(num);
		}
		num = Math.Max(num, num2);
		if (catalogTrustResult != null && catalogTrustResult.Ok)
		{
			Durable?.Raise(new CatalogFloor
			{
				Revision = catalogTrustResult.Catalog.Revision,
				CatalogIssuedAt = catalogTrustResult.Catalog.IssuedAt
			});
		}
		CatalogLoadResult catalogLoadResult = new CatalogLoadResult();
		CatalogTrustResult catalogTrustResult2 = null;
		FreshnessEval ev = null;
		if (fetched != null)
		{
			CatalogTrustResult catalogTrustResult3 = SoftwareCatalogTrust.Verify(fetched, ring, nowUnix, num);
			long num4 = Math.Max(num3, MinIssuedAt);
			if (catalogTrustResult3.Ok && catalogTrustResult3.Catalog.IssuedAt < num4)
			{
				catalogTrustResult3 = new CatalogTrustResult
				{
					Error = CatalogTrustError.Rollback,
					Detail = $"issued_at {catalogTrustResult3.Catalog.IssuedAt} < {num4}"
				};
			}
			if (catalogTrustResult3.Ok)
			{
				FreshnessEval freshnessEval = EvalFreshness(catalogTrustResult3, fetchedFreshness, ring, nowUnix, catalogFloor);
				if (freshnessEval.State == FreshnessState.Ok || freshnessEval.State == FreshnessState.Transition)
				{
					RaiseFloor(catalogTrustResult3.Catalog.Revision);
					Durable?.Raise(new CatalogFloor
					{
						Revision = catalogTrustResult3.Catalog.Revision,
						CatalogIssuedAt = catalogTrustResult3.Catalog.IssuedAt
					});
					try
					{
						Save(fetched.Trim());
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
					{
					}
					catalogLoadResult.Trust = catalogTrustResult3;
					catalogLoadResult.Committed = true;
					FinishFreshness(catalogLoadResult, freshnessEval, commit: true);
					return catalogLoadResult;
				}
				catalogTrustResult2 = catalogTrustResult3;
				ev = freshnessEval;
				catalogLoadResult.OnlineError = "freshness " + freshnessEval.State.ToString() + ": " + freshnessEval.Detail;
			}
			else
			{
				catalogLoadResult.OnlineTrustError = catalogTrustResult3.Error;
				catalogLoadResult.OnlineError = catalogTrustResult3.Error.ToString() + ": " + catalogTrustResult3.Detail;
			}
		}
		else
		{
			catalogLoadResult.OnlineError = fetchError ?? "";
		}
		if (catalogTrustResult != null && catalogTrustResult.Ok)
		{
			catalogLoadResult.Trust = catalogTrustResult;
			catalogLoadResult.FromCache = true;
			FinishFreshness(catalogLoadResult, EvalFreshness(catalogTrustResult, fetchedFreshness, ring, nowUnix, catalogFloor), commit: true);
			return catalogLoadResult;
		}
		if (catalogTrustResult2 != null)
		{
			catalogLoadResult.Trust = catalogTrustResult2;
			FinishFreshness(catalogLoadResult, ev, commit: false);
			return catalogLoadResult;
		}
		catalogLoadResult.Trust = ((fetched != null) ? new CatalogTrustResult
		{
			Error = catalogLoadResult.OnlineTrustError,
			Detail = catalogLoadResult.OnlineError
		} : (catalogTrustResult ?? new CatalogTrustResult
		{
			Error = CatalogTrustError.BadEnvelope,
			Detail = catalogLoadResult.OnlineError
		}));
		catalogLoadResult.FromCache = fetched == null && catalogTrustResult != null;
		return catalogLoadResult;
	}

	private FreshnessEval EvalFreshness(CatalogTrustResult trust, string fetchedFreshness, LicenseKeyRing ring, long nowUnix, CatalogFloor durable)
	{
		SoftwareCatalog catalog = trust.Catalog;
		if (durable == null)
		{
			durable = new CatalogFloor();
		}
		FreshnessEval freshnessEval = new FreshnessEval();
		List<(string, bool)> list = new List<(string, bool)>();
		if (!string.IsNullOrWhiteSpace(fetchedFreshness))
		{
			list.Add((fetchedFreshness.Trim(), true));
		}
		string text = ReadText(FreshnessPath);
		if (text.Length > 0)
		{
			list.Add((text, false));
		}
		bool flag = false;
		List<string> list2 = new List<string>();
		foreach (var item3 in list)
		{
			string item = item3.Item1;
			bool item2 = item3.Item2;
			FreshnessResult freshnessResult = CatalogFreshness.Verify(item, ring, nowUnix, Math.Max(durable.Revision, catalog.Revision), durable.FreshnessIssuedAt);
			if (!freshnessResult.Ok)
			{
				list2.Add(freshnessResult.Error.ToString() + ": " + freshnessResult.Detail);
				continue;
			}
			flag = true;
			freshnessEval.Blocked.AddRange(freshnessResult.Doc.Blocked);
			if (freshnessEval.Best != null)
			{
				continue;
			}
			if (freshnessResult.Doc.CatalogRevision != catalog.Revision || !string.Equals(freshnessResult.Doc.CatalogSha256, trust.PayloadSha256, StringComparison.Ordinal))
			{
				list2.Add($"freshness does not match catalog (revision {freshnessResult.Doc.CatalogRevision} vs {catalog.Revision} / sha256)");
			}
			else
			{
				freshnessEval.Best = freshnessResult.Doc;
				if (item2)
				{
					freshnessEval.BestFetchedEnv = item;
				}
			}
		}
		freshnessEval.Detail = string.Join("; ", list2);
		bool flag2 = (catalog.RequiresFreshness || durable.FreshnessSeen) | flag;
		if (freshnessEval.Best != null)
		{
			freshnessEval.State = ((nowUnix < freshnessEval.Best.ExpiresAt) ? FreshnessState.Ok : FreshnessState.Expired);
		}
		else
		{
			freshnessEval.State = (flag2 ? ((list.Count == 0) ? FreshnessState.Missing : FreshnessState.Invalid) : FreshnessState.Transition);
		}
		return freshnessEval;
	}

	private void FinishFreshness(CatalogLoadResult res, FreshnessEval ev, bool commit)
	{
		SoftwareCatalog catalog = res.Trust.Catalog;
		res.Freshness = ev.State;
		res.FreshnessDetail = ev.Detail;
		if (commit && ev.Best != null)
		{
			if (ev.BestFetchedEnv != null)
			{
				WriteText(FreshnessPath, ev.BestFetchedEnv);
			}
			Durable?.Raise(new CatalogFloor
			{
				Revision = catalog.Revision,
				FreshnessIssuedAt = ev.Best.IssuedAt,
				FreshnessSeen = true
			});
		}
		if (ev.Blocked.Count > 0)
		{
			res.Blocked = ev.Blocked;
			CatalogFreshness.ApplyBlocked(catalog, ev.Blocked);
		}
		if (res.Freshness != FreshnessState.Transition && res.Freshness != FreshnessState.Ok)
		{
			CatalogFreshness.FreezeInstalls(catalog);
			Diag.Log("SoftwareCenter", "Warn", "danh muc: freshness " + res.Freshness.ToString() + " => dung cai moi. " + res.FreshnessDetail);
		}
	}

	private static string ReadText(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path, Encoding.ASCII).Trim() : "";
		}
		catch (IOException)
		{
			return "";
		}
		catch (UnauthorizedAccessException)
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
}
