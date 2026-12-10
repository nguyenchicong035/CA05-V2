using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace SysInfoWpf.Services;

public static class AppIconResolver
{
	private static readonly ConcurrentDictionary<string, ImageSource> Cache = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	public static ImageSource FromAppx(string installLocation)
	{
		if (string.IsNullOrWhiteSpace(installLocation))
		{
			return null;
		}
		return Cache.GetOrAdd("appx:" + installLocation, (string _) => LoadAppx(installLocation));
	}

	private static ImageSource LoadAppx(string dir)
	{
		try
		{
			string text = Path.Combine(dir, "AppxManifest.xml");
			if (!File.Exists(text))
			{
				return null;
			}
			XDocument xDocument = XDocument.Load(text);
			string text2 = (from e in xDocument.Descendants()
				where e.Name.LocalName == "VisualElements"
				select (string?)e.Attributes().FirstOrDefault((XAttribute a) => a.Name.LocalName == "Square44x44Logo")).FirstOrDefault((string v) => !string.IsNullOrEmpty(v)) ?? (from e in xDocument.Descendants()
				where e.Name.LocalName == "Logo" && e.Parent != null && e.Parent.Name.LocalName == "Properties"
				select e.Value).FirstOrDefault();
			if (string.IsNullOrWhiteSpace(text2))
			{
				return null;
			}
			string text3 = ResolveScaledAsset(Path.Combine(dir, text2.Replace('/', '\\')));
			return (text3 == null) ? null : LoadBitmap(text3, 48);
		}
		catch
		{
			return null;
		}
	}

	private static string ResolveScaledAsset(string declared)
	{
		if (File.Exists(declared))
		{
			return declared;
		}
		string directoryName = Path.GetDirectoryName(declared);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(declared);
		string extension = Path.GetExtension(declared);
		if (directoryName == null || !Directory.Exists(directoryName))
		{
			return null;
		}
		return (from f in Directory.GetFiles(directoryName, fileNameWithoutExtension + "*" + extension)
			where f.IndexOf("contrast", StringComparison.OrdinalIgnoreCase) < 0
			select new
			{
				f = f,
				score = Score(Path.GetFileName(f))
			} into x
			orderby x.score
			select x.f).ToList().FirstOrDefault();
	}

	private static int Score(string file)
	{
		Match match = Regex.Match(file, "targetsize-(\\d+)", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			return Math.Abs(int.Parse(match.Groups[1].Value) - 48) + ((file.IndexOf("altform-unplated", StringComparison.OrdinalIgnoreCase) < 0) ? 2 : 0);
		}
		match = Regex.Match(file, "scale-(\\d+)", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			int num = int.Parse(match.Groups[1].Value);
			return 10 + Math.Abs(num - 200) / 25;
		}
		return 50;
	}

	private static ImageSource LoadBitmap(string path, int decodePx)
	{
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.DecodePixelWidth = decodePx;
			bitmapImage.UriSource = new Uri(path, UriKind.Absolute);
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			return bitmapImage;
		}
		catch
		{
			return null;
		}
	}

	public static ImageSource FromIconPath(string displayIcon)
	{
		if (string.IsNullOrWhiteSpace(displayIcon))
		{
			return null;
		}
		return Cache.GetOrAdd("ico:" + displayIcon, (string _) => LoadIconPath(displayIcon));
	}

	private static ImageSource LoadIconPath(string raw)
	{
		try
		{
			string text = Environment.ExpandEnvironmentVariables(raw.Trim());
			int result = 0;
			Match match = Regex.Match(text, "^\"?(.+?)\"?\\s*,\\s*(-?\\d+)\\s*$");
			if (match.Success)
			{
				text = match.Groups[1].Value;
				int.TryParse(match.Groups[2].Value, out result);
			}
			text = text.Trim('"');
			if (!File.Exists(text))
			{
				return null;
			}
			if (text.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			{
				return LoadBitmap(text, 48);
			}
			nint[] array = new nint[1];
			if (ExtractIconEx(text, result, array, null, 1u) != 0 && array[0] != IntPtr.Zero)
			{
				try
				{
					BitmapSource bitmapSource = Imaging.CreateBitmapSourceFromHIcon(array[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
					bitmapSource.Freeze();
					return bitmapSource;
				}
				finally
				{
					DestroyIcon(array[0]);
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static ImageSource FromWin32(string displayIcon, string installLocation, string uninstallString)
	{
		ImageSource imageSource = FromIconPath(displayIcon);
		if (imageSource != null)
		{
			return imageSource;
		}
		try
		{
			if (!string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation.Trim('"')))
			{
				string text = (from f in Directory.GetFiles(installLocation.Trim('"'), "*.exe", SearchOption.TopDirectoryOnly)
					where !Regex.IsMatch(Path.GetFileName(f), "unins|uninst|setup|update|helper|crash", RegexOptions.IgnoreCase)
					orderby new FileInfo(f).Length descending
					select f).FirstOrDefault();
				if (text != null)
				{
					imageSource = FromIconPath(text);
					if (imageSource != null)
					{
						return imageSource;
					}
				}
			}
			if (!string.IsNullOrWhiteSpace(uninstallString))
			{
				Match match = Regex.Match(uninstallString, "(\"[^\"]+\\.exe\"|[A-Za-z]:\\\\[^\"]+?\\.exe)", RegexOptions.IgnoreCase);
				if (match.Success && !uninstallString.TrimStart().StartsWith("MsiExec", StringComparison.OrdinalIgnoreCase))
				{
					return FromIconPath(match.Value.Trim('"'));
				}
			}
		}
		catch
		{
		}
		return null;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern uint ExtractIconEx(string file, int index, nint[] large, nint[] small, uint n);

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(nint h);
}
