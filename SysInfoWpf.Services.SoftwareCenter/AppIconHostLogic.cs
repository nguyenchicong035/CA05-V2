using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

internal static class AppIconHostLogic
{
	private static readonly string[] SharedHosts = new string[7] { "github.com", "gitlab.com", "bitbucket.org", "sourceforge.net", "codeberg.org", "apps.microsoft.com", "learn.microsoft.com" };

	private static readonly Regex ContentNamed = new Regex("-[0-9a-f]{8}\\.(png|svg)\\z", RegexOptions.CultureInvariant);

	internal static bool IsSharedHost(Uri page)
	{
		return SharedHosts.Any((string h) => page.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || page.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
	}

	internal static string CatalogCacheSeed(string iconUrl, long revision)
	{
		string input = (Uri.TryCreate(iconUrl, UriKind.Absolute, out Uri result) ? result.AbsolutePath : (iconUrl ?? ""));
		if (!ContentNamed.IsMatch(input))
		{
			return revision.ToString(CultureInfo.InvariantCulture) + "\n" + iconUrl;
		}
		return iconUrl;
	}
}
