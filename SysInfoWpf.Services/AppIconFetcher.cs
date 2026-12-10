using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services;

internal static class AppIconFetcher
{
	private sealed class Entry
	{
		public string Name = "";

		public string NormalizedName = "";

		public string Version = "";

		public string Icon = "";

		public string Location = "";

		public string Uninstall = "";

		public string Publisher = "";

		public bool PerUser;
	}

	private static List<Entry> _entries;

	private static readonly object Gate = new object();

	private static readonly object CatalogCacheGate = new object();

	private static readonly SemaphoreSlim Net = new SemaphoreSlim(4);

	private static readonly HttpClient Http = MakeHttp();

	private static readonly HttpClient CatalogHttp = new HttpClient(new HttpClientHandler
	{
		AllowAutoRedirect = false
	});

	private const long MaxHtml = 786432L;

	private const long MaxIcon = 524288L;

	private const int MaxCatalogIcons = 2048;

	private const string SvgNamespace = "http://www.w3.org/2000/svg";

	private static readonly HashSet<string> SvgElements = new HashSet<string>(StringComparer.Ordinal)
	{
		"svg", "g", "defs", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon",
		"linearGradient", "radialGradient", "stop", "title", "desc"
	};

	private static readonly HashSet<string> SvgAttributes = new HashSet<string>(StringComparer.Ordinal)
	{
		"id", "viewBox", "width", "height", "version", "preserveAspectRatio", "transform", "d", "x", "y",
		"x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "fx",
		"fy", "fr", "points", "fill", "fill-rule", "fill-opacity", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap",
		"stroke-linejoin", "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "opacity", "color", "gradientUnits", "gradientTransform", "spreadMethod", "offset",
		"stop-color", "stop-opacity"
	};

	private static string CacheDir => Path.Combine(AppPaths.Local, "icons");

	private static string CatalogCacheDir => Path.Combine(CacheDir, "catalog");

	public static (string Name, string Version) FindInstalled(string displayName, string alternateName, string publisher = "")
	{
		Entry entry = FindEntry(displayName, publisher) ?? FindEntry(alternateName, publisher);
		if (entry != null)
		{
			return (Name: entry.Name, Version: entry.Version);
		}
		return default;
	}

	public static bool FindInstalledPerUser(string displayName, string alternateName, string publisher = "")
	{
		return (FindEntry(displayName, publisher) ?? FindEntry(alternateName, publisher))?.PerUser ?? false;
	}

	public static string FindSameProduct(string displayName, string alternateName, string publisher = "")
	{
		return Entries().FirstOrDefault((Entry x) => SoftwareDetectLogic.PublishersCompatible(publisher, x.Publisher) && (HubListLogic.SameProductFamily(displayName, x.Name) || HubListLogic.SameProductFamily(alternateName, x.Name)))?.Name;
	}

	public static string FindUninstall(string displayName, string alternateName, string publisher = "")
	{
		return (FindEntry(displayName, publisher) ?? FindEntry(alternateName, publisher))?.Uninstall ?? "";
	}

	public static ImageSource Installed(string displayName, string publisher = "")
	{
		Entry entry = FindEntry(displayName, publisher);
		if (entry != null)
		{
			return AppIconResolver.FromWin32(entry.Icon, entry.Location, entry.Uninstall);
		}
		return null;
	}

	private static Entry FindEntry(string displayName, string publisher)
	{
		if (!string.IsNullOrWhiteSpace(displayName))
		{
			return Pick(Entries(), displayName, publisher);
		}
		return null;
	}

	private static Entry Pick(IReadOnlyList<Entry> all, string displayName, string publisher)
	{
		return SoftwareDetectLogic.PickInstalled(all, (Entry x) => x.Name, (Entry x) => x.Publisher, displayName, publisher);
	}

	public static ImageSource Bundled(string id)
	{
		if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, "\\A[A-Za-z0-9._+-]+\\z"))
		{
			return null;
		}
		try
		{
			return LoadPng("pack://application:,,,/CA05;component/Assets/SoftwareIcons/" + id + ".png");
		}
		catch (IOException)
		{
			return null;
		}
	}

	public static async Task<ImageSource> FromCatalogCacheAsync(string iconUrl, long revision)
	{
		if (!SoftwareCatalogParser.IsCatalogIconUrl(iconUrl) || revision <= 0)
		{
			return null;
		}
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppIconHostLogic.CatalogCacheSeed(iconUrl, revision))));
		string text2 = Path.Combine(CatalogCacheDir, text + ".cache");
		try
		{
			if (File.Exists(text2) && new FileInfo(text2).Length <= 524288)
			{
				return DecodeCatalog(await File.ReadAllBytesAsync(text2).ConfigureAwait(continueOnCapturedContext: false), iconUrl.EndsWith(".svg", StringComparison.Ordinal));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppIconFetcher.catalog-cache", ex);
		}
		return null;
	}

	public static async Task<ImageSource> FromCatalogAsync(string iconUrl, long revision)
	{
		if (!SoftwareCatalogParser.IsCatalogIconUrl(iconUrl) || revision <= 0)
		{
			return null;
		}
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppIconHostLogic.CatalogCacheSeed(iconUrl, revision))));
		string file = Path.Combine(CatalogCacheDir, text + ".cache");
		bool svg = iconUrl.EndsWith(".svg", StringComparison.Ordinal);
		ImageSource imageSource = await FromCatalogCacheAsync(iconUrl, revision).ConfigureAwait(continueOnCapturedContext: false);
		if (imageSource != null)
		{
			return imageSource;
		}
		await Net.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12L));
			using HttpResponseMessage response = await CatalogHttp.GetAsync(iconUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
			if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 524288)
			{
				return null;
			}
			byte[] array = await ReadLimited(response, 524289L, deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
			if ((long)array.Length > 524288L)
			{
				return null;
			}
			ImageSource imageSource2 = DecodeCatalog(array, svg);
			if (imageSource2 == null)
			{
				return null;
			}
			try
			{
				SaveCatalogCache(file, array);
			}
			catch (Exception ex)
			{
				Diag.Silent("AppIconFetcher.catalog-cache", ex);
			}
			return imageSource2;
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppIconFetcher.catalog", ex2);
			return null;
		}
		finally
		{
			Net.Release();
		}
	}

	private static void SaveCatalogCache(string file, byte[] bytes)
	{
		lock (CatalogCacheGate)
		{
			Directory.CreateDirectory(CatalogCacheDir);
			string text = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				File.WriteAllBytes(text, bytes);
				File.Move(text, file, overwrite: true);
			}
			finally
			{
				File.Delete(text);
			}
			foreach (FileInfo item in (from x in new DirectoryInfo(CatalogCacheDir).EnumerateFiles("*.cache")
				orderby x.LastWriteTimeUtc descending
				select x).Skip(2048))
			{
				item.Delete();
			}
		}
	}

	internal static ImageSource DecodeCatalog(byte[] bytes, bool svg)
	{
		try
		{
			if ((long)bytes.Length > 524288L)
			{
				return null;
			}
			if (!svg)
			{
				if (bytes.Length < 33 || !((ReadOnlySpan<byte>)bytes.AsSpan(0, 8)).SequenceEqual((ReadOnlySpan<byte>)new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 }) || !((ReadOnlySpan<byte>)bytes.AsSpan(12, 4)).SequenceEqual("IHDR"u8))
				{
					return null;
				}
				int num = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
				int num2 = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
				return (num >= 16 && num <= 1024 && num2 >= 16 && num2 <= 1024) ? Decode(bytes) : null;
			}
			using MemoryStream memoryStream = new MemoryStream(bytes, writable: false);
			XmlReaderSettings settings = new XmlReaderSettings
			{
				DtdProcessing = DtdProcessing.Prohibit,
				XmlResolver = null,
				MaxCharactersInDocument = 524288L
			};
			using (XmlReader xmlReader = XmlReader.Create(memoryStream, settings))
			{
				int num3 = 0;
				while (xmlReader.Read())
				{
					if (xmlReader.NodeType == XmlNodeType.ProcessingInstruction)
					{
						return null;
					}
					if (xmlReader.NodeType != XmlNodeType.Element)
					{
						continue;
					}
					if (++num3 > 1024 || xmlReader.Depth > 32 || xmlReader.NamespaceURI != "http://www.w3.org/2000/svg" || !SvgElements.Contains(xmlReader.LocalName) || xmlReader.Depth == 0 != (xmlReader.LocalName == "svg"))
					{
						return null;
					}
					while (xmlReader.MoveToNextAttribute())
					{
						if (xmlReader.Name == "xmlns" && xmlReader.Value == "http://www.w3.org/2000/svg")
						{
							continue;
						}
						if (xmlReader.NamespaceURI.Length != 0 || !SvgAttributes.Contains(xmlReader.LocalName))
						{
							return null;
						}
						bool flag;
						switch (xmlReader.LocalName)
						{
						case "fill":
						case "stroke":
						case "color":
						case "stop-color":
							flag = true;
							break;
						default:
							flag = false;
							break;
						}
						if (flag && !Regex.IsMatch(xmlReader.Value, "\\A(?:#[A-Fa-f0-9]{3,8}|[A-Za-z]+|(?:rgba?|hsla?)\\([0-9.,% +\\-]+\\))\\z"))
						{
							string localName = xmlReader.LocalName;
							flag = ((localName == "fill" || localName == "stroke") ? true : false);
							if (!flag || !Regex.IsMatch(xmlReader.Value, "\\Aurl\\(#[A-Za-z_][A-Za-z0-9_.-]*\\)\\z"))
							{
								return null;
							}
						}
					}
					xmlReader.MoveToElement();
				}
				if (num3 == 0)
				{
					return null;
				}
			}
			memoryStream.Position = 0L;
			using XmlReader svgXmlReader = XmlReader.Create(memoryStream, settings);
			DrawingGroup drawingGroup = new FileSvgReader(new WpfDrawingSettings
			{
				IncludeRuntime = false,
				TextAsGeometry = true
			}).Read(svgXmlReader);
			if (drawingGroup == null || !drawingGroup.CanFreeze)
			{
				return null;
			}
			Rect bounds = drawingGroup.Bounds;
			if (bounds.IsEmpty || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
			{
				return null;
			}
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return drawingImage;
		}
		catch (Exception ex)
		{
			Diag.Silent("AppIconFetcher.catalog-image", ex);
			return null;
		}
	}

	public static async Task<ImageSource> FromWebAsync(string key, string pageUrl)
	{
		if (string.IsNullOrWhiteSpace(pageUrl) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri page) || page.Scheme != Uri.UriSchemeHttps)
		{
			return null;
		}
		if (AppIconHostLogic.IsSharedHost(page))
		{
			return null;
		}
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key + "\n" + page.AbsoluteUri)));
		string file = Path.Combine(CacheDir, "web-" + text + ".png");
		string miss = file + ".miss";
		try
		{
			if (File.Exists(file))
			{
				return LoadPng(file);
			}
			if (File.Exists(miss) && DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) < TimeSpan.FromDays(7))
			{
				return null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppIconFetcher.cache", ex);
		}
		await Net.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12L));
			foreach (Uri item in await CandidatesAsync(page, deadline.Token).ConfigureAwait(continueOnCapturedContext: false))
			{
				BitmapSource bitmapSource = await DownloadImageAsync(item, deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (bitmapSource != null)
				{
					Directory.CreateDirectory(CacheDir);
					PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
					pngBitmapEncoder.Frames.Add(BitmapFrame.Create(bitmapSource));
					using (FileStream stream = File.Create(file))
					{
						pngBitmapEncoder.Save(stream);
					}
					return bitmapSource;
				}
			}
			Directory.CreateDirectory(CacheDir);
			File.WriteAllText(miss, "");
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppIconFetcher.web", ex2);
		}
		finally
		{
			Net.Release();
		}
		return null;
	}

	private static async Task<List<Uri>> CandidatesAsync(Uri page, CancellationToken ct)
	{
		List<(Uri u, int score)> list = new List<(Uri, int)>();
		using HttpResponseMessage response = await Http.GetAsync(page, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		Uri uri = response.RequestMessage?.RequestUri;
		if ((object)uri == null || !(uri.Scheme == "https") || AppIconHostLogic.IsSharedHost(uri))
		{
			return new List<Uri>();
		}
		page = uri;
		if (response.IsSuccessStatusCode)
		{
			byte[] bytes = await ReadLimited(response, 786432L, ct).ConfigureAwait(continueOnCapturedContext: false);
			foreach (Match item in Regex.Matches(Encoding.UTF8.GetString(bytes) ?? "", "<link\\b[^>]*>", RegexOptions.IgnoreCase))
			{
				string value = item.Value;
				string text = Attr(value, "rel").ToLowerInvariant();
				string text2 = WebUtility.HtmlDecode(Attr(value, "href"));
				if (text.Contains("icon") && !text.Contains("mask") && text2.Length != 0 && !text2.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(page, text2, out Uri result) && !(result.Scheme != Uri.UriSchemeHttps) && !AppIconHostLogic.IsSharedHost(result))
				{
					Match match = Regex.Match(Attr(value, "sizes"), "(\\d+)x\\d+");
					int num;
					if (match.Success && int.TryParse(match.Groups[1].Value, out var result2))
					{
						num = result2;
					}
					else
					{
						num = (text.Contains("apple") ? 180 : 32);
					}
					list.Add((result, (num > 256) ? 100 : Math.Min(num, 192)));
				}
			}
		}
		List<Uri> list2 = (from x in list
			orderby x.score descending
			select x.u).ToList();
		list2.Add(new Uri(page, "/apple-touch-icon.png"));
		list2.Add(new Uri(page, "/favicon.ico"));
		return list2.Distinct().Take(6).ToList();
	}

	private static async Task<BitmapSource> DownloadImageAsync(Uri url, CancellationToken ct)
	{
		using HttpResponseMessage resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (resp.IsSuccessStatusCode)
		{
			Uri uri = resp.RequestMessage?.RequestUri;
			if ((object)uri != null && uri.Scheme == "https" && !AppIconHostLogic.IsSharedHost(uri) && !(resp.Content.Headers.ContentLength > 524288))
			{
				byte[] array = await ReadLimited(resp, 524289L, ct).ConfigureAwait(continueOnCapturedContext: false);
				return (array.Length >= 16 && array.LongLength <= 524288) ? Decode(array) : null;
			}
		}
		return null;
	}

	private static BitmapSource Decode(byte[] bytes)
	{
		try
		{
			using MemoryStream bitmapStream = new MemoryStream(bytes);
			BitmapFrame bitmapFrame = BitmapDecoder.Create(bitmapStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.OrderByDescending((BitmapFrame f) => f.PixelWidth).FirstOrDefault();
			if (bitmapFrame == null || bitmapFrame.PixelWidth < 16)
			{
				return null;
			}
			BitmapSource source = bitmapFrame;
			if (bitmapFrame.PixelWidth > 64)
			{
				double num = 64.0 / (double)bitmapFrame.PixelWidth;
				source = new TransformedBitmap(bitmapFrame, new ScaleTransform(num, num));
			}
			WriteableBitmap writeableBitmap = new WriteableBitmap(source);
			writeableBitmap.Freeze();
			return writeableBitmap;
		}
		catch
		{
			return null;
		}
	}

	private static ImageSource LoadPng(string file)
	{
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.UriSource = new Uri(file);
		bitmapImage.EndInit();
		bitmapImage.Freeze();
		return bitmapImage;
	}

	private static async Task<byte[]> ReadLimited(HttpResponseMessage resp, long max, CancellationToken ct = default(CancellationToken))
	{
		using Stream s = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		using MemoryStream ms = new MemoryStream();
		byte[] buf = new byte[16384];
		while (ms.Length < max)
		{
			int length = (int)Math.Min(buf.Length, max - ms.Length);
			int num = await s.ReadAsync(buf.AsMemory(0, length), ct).ConfigureAwait(continueOnCapturedContext: false);
			if (num == 0)
			{
				break;
			}
			ms.Write(buf, 0, num);
		}
		return ms.ToArray();
	}

	private static List<Entry> Entries()
	{
		lock (Gate)
		{
			if (_entries != null)
			{
				return _entries;
			}
			List<Entry> list = new List<Entry>();
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			(RegistryHive, RegistryView)[] array = new (RegistryHive, RegistryView)[4]
			{
				(RegistryHive.LocalMachine, RegistryView.Registry64),
				(RegistryHive.LocalMachine, RegistryView.Registry32),
				(RegistryHive.CurrentUser, RegistryView.Registry64),
				(RegistryHive.CurrentUser, RegistryView.Registry32)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (registryHive, view) = array[i];
				try
				{
					using RegistryKey registryKey = RegistryKey.OpenBaseKey(registryHive, view);
					using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: false);
					if (registryKey2 == null)
					{
						continue;
					}
					string[] subKeyNames = registryKey2.GetSubKeyNames();
					foreach (string name in subKeyNames)
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(name, writable: false);
						string text = registryKey3?.GetValue("DisplayName") as string;
						if (!string.IsNullOrWhiteSpace(text))
						{
							list.Add(new Entry
							{
								Name = text,
								NormalizedName = NormalizeName(text),
								Version = ((registryKey3.GetValue("DisplayVersion") as string) ?? ""),
								Icon = ((registryKey3.GetValue("DisplayIcon") as string) ?? ""),
								Location = ((registryKey3.GetValue("InstallLocation") as string) ?? ""),
								Uninstall = ((registryKey3.GetValue("UninstallString") as string) ?? ""),
								Publisher = ((registryKey3.GetValue("Publisher") as string) ?? ""),
								PerUser = HubListLogic.IsPerUserInstall(registryHive == RegistryHive.CurrentUser, registryKey3.GetValue("InstallLocation") as string, folderPath)
							});
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("AppIconFetcher.registry", ex);
				}
			}
			return _entries = list;
		}
	}

	public static void ResetInstalled()
	{
		lock (Gate)
		{
			_entries = null;
		}
	}

	private static string NormalizeName(string name)
	{
		return Regex.Replace(name.Trim(), "\\s+", " ");
	}

	private static string Attr(string tag, string name)
	{
		Match match = Regex.Match(tag, name + "\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			if (!match.Groups[2].Success)
			{
				if (!match.Groups[3].Success)
				{
					return match.Groups[4].Value;
				}
				return match.Groups[3].Value;
			}
			return match.Groups[2].Value;
		}
		return "";
	}

	private static HttpClient MakeHttp()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = true,
			MaxAutomaticRedirections = 4
		});
		httpClient.Timeout = TimeSpan.FromSeconds(12L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CA05-InstallApps/1");
		return httpClient;
	}
}
