namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public interface ICatalogFloorSource
{
	string Name { get; }

	CatalogFloor Read();

	void Write(CatalogFloor f);
}
