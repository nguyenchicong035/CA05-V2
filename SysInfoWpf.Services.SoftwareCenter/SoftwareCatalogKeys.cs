using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareCatalogKeys
{
	public static readonly string[] PublicKeyPems = new string[2] { "-----BEGIN PUBLIC KEY-----\r\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAESkAtgtsKvOx6XsiZJUtrZoiNUkI0\r\nBDfycgohGVNtz0JUysbZs5ZJhOr/vbnnwfuADVYva4Q6H7uBgZK7m/S6pw==\r\n-----END PUBLIC KEY-----", "-----BEGIN PUBLIC KEY-----\r\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1sfmCYp2b2gxCpPpYRDZSW6tt5EZ\r\npTTAE1grrQVcrt3dJ3a5u9s6oD0Mmz02iDUcTdGdUV2xndwMgcOaJVZGAA==\r\n-----END PUBLIC KEY-----" };

	public static LicenseKeyRing Ring()
	{
		if (!CatalogRootKeys.Provisioned)
		{
			return CatalogRootChain.RingOf(PublicKeyPems);
		}
		RootChainResult rootChainResult = CatalogRootChain.Resolve(CatalogRootKeys.PinnedRootPems, CatalogRootKeys.BundledRootChain);
		if (rootChainResult.Ok)
		{
			return rootChainResult.CatalogRing;
		}
		Diag.Log("SoftwareCenter", "Error", "root.json khong hop le, khong nap danh muc: " + rootChainResult.Error);
		return new LicenseKeyRing();
	}
}
