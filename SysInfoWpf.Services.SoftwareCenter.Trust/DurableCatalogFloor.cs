using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class DurableCatalogFloor
{
	private readonly ICatalogFloorSource[] _sources;

	private readonly long _builtIn;

	public DurableCatalogFloor(long builtInMinRevision, params ICatalogFloorSource[] sources)
	{
		_builtIn = builtInMinRevision;
		_sources = (sources ?? Array.Empty<ICatalogFloorSource>()).Where((ICatalogFloorSource s) => s != null).ToArray();
	}

	public CatalogFloor Read()
	{
		List<CatalogFloor> got = new List<CatalogFloor>();
		ICatalogFloorSource[] sources = _sources;
		foreach (ICatalogFloorSource catalogFloorSource in sources)
		{
			try
			{
				CatalogFloor catalogFloor = catalogFloorSource.Read();
				if (catalogFloor != null)
				{
					got.Add(catalogFloor);
				}
			}
			catch (Exception ex)
			{
				Diag.Log("SoftwareCenter", "Warn", "doc san danh muc " + catalogFloorSource.Name, ex);
			}
		}
		CatalogFloor catalogFloor2 = got.Aggregate(new CatalogFloor(), CatalogFloor.Max);
		if (got.Count > 1 && got.Any((CatalogFloor f) => !f.SameAs(got[0])))
		{
			Diag.Log("SoftwareCenter", "Warn", "san danh muc lech giua cac noi luu: " + string.Join(", ", got.Select((CatalogFloor f) => f.Revision)) + " => dung " + catalogFloor2.Revision);
		}
		if (catalogFloor2.Revision < _builtIn)
		{
			catalogFloor2.Revision = _builtIn;
		}
		return catalogFloor2;
	}

	public void Raise(CatalogFloor candidate)
	{
		CatalogFloor catalogFloor = CatalogFloor.Max(Read(), candidate);
		ICatalogFloorSource[] sources = _sources;
		foreach (ICatalogFloorSource catalogFloorSource in sources)
		{
			try
			{
				CatalogFloor catalogFloor2 = catalogFloorSource.Read();
				if (catalogFloor2 == null || !catalogFloor2.SameAs(catalogFloor))
				{
					catalogFloorSource.Write(catalogFloor);
				}
			}
			catch (Exception ex)
			{
				Diag.Log("SoftwareCenter", "Warn", "ghi san danh muc " + catalogFloorSource.Name + " (bo qua)", ex);
			}
		}
	}
}
