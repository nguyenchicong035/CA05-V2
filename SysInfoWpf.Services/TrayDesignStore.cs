using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class TrayDesignStore
{
	public const string FileExtension = ".qa98tray";

	private const string FormatId = "qa98-tray-design";

	private const int FormatVersion = 1;

	private const int ImageSide = 128;

	private const long MaxSourceBytes = 8388608L;

	private const long MaxDesignBytes = 12582912L;

	private static readonly object Gate = new object();

	private static readonly Dictionary<string, (DateTime Stamp, Bitmap Image)> Cache = new Dictionary<string, (DateTime, Bitmap)>(StringComparer.OrdinalIgnoreCase);

	public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "TrayDesigns");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string FullPath(string name)
	{
		string text = TrayIconSlot.SafeFileName(name);
		if (text.Length != 0)
		{
			return Path.Combine(Folder, text);
		}
		return null;
	}

	public static Bitmap GetImage(string name)
	{
		string text = FullPath(name);
		if (text == null)
		{
			return null;
		}
		lock (Gate)
		{
			try
			{
				if (!File.Exists(text))
				{
					Evict(name);
					return null;
				}
				DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(text);
				if (Cache.TryGetValue(name, out (DateTime, Bitmap) value) && value.Item1 == lastWriteTimeUtc)
				{
					return value.Item2;
				}
				Evict(name);
				Bitmap bitmap;
				using (FileStream stream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				{
					using Image original = Image.FromStream(stream);
					bitmap = new Bitmap(original);
				}
				Cache[name] = (lastWriteTimeUtc, bitmap);
				return bitmap;
			}
			catch (Exception ex)
			{
				Diag.Silent("TrayDesignStore.GetImage", ex);
				return null;
			}
		}
	}

	private static void Evict(string name)
	{
		if (Cache.TryGetValue(name, out (DateTime, Bitmap) value))
		{
			Cache.Remove(name);
			try
			{
				value.Item2?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("TrayDesignStore.Catch", ex);
			}
		}
	}

	public static void DisposeCache()
	{
		lock (Gate)
		{
			foreach (var value in Cache.Values)
			{
				try
				{
					value.Image?.Dispose();
				}
				catch (Exception ex)
				{
					Diag.Silent("TrayDesignStore.Catch", ex);
				}
			}
			Cache.Clear();
		}
	}

	private static Bitmap Normalize(Image src)
	{
		if (src.Width < 8 || src.Height < 8)
		{
			throw new InvalidDataException(L("Ảnh quá nhỏ (tối thiểu 8 x 8 px).", "Image too small (min 8 x 8 px)."));
		}
		int num = Math.Min(src.Width, src.Height);
		Rectangle srcRect = new Rectangle((src.Width - num) / 2, (src.Height - num) / 2, num, num);
		Bitmap bitmap = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
		bitmap.SetResolution(96f, 96f);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.Clear(Color.Transparent);
		graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.CompositingQuality = CompositingQuality.HighQuality;
		graphics.DrawImage(src, new Rectangle(0, 0, 128, 128), srcRect, GraphicsUnit.Pixel);
		return bitmap;
	}

	private static string NewName(int slotIndex)
	{
		return "icon" + (slotIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ".png";
	}

	private static string SaveNormalized(Image src, string name)
	{
		Directory.CreateDirectory(Folder);
		using Bitmap bitmap = Normalize(src);
		bitmap.Save(Path.Combine(Folder, name), ImageFormat.Png);
		return name;
	}

	public static byte[] NormalizePng(byte[] data)
	{
		try
		{
			if (data == null || data.Length == 0 || (long)data.Length > 8388608L)
			{
				return null;
			}
			using MemoryStream stream = new MemoryStream(data);
			using Image src = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
			using Bitmap bitmap = Normalize(src);
			using MemoryStream memoryStream = new MemoryStream();
			bitmap.Save(memoryStream, ImageFormat.Png);
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			Diag.Silent("TrayDesignStore.NormalizePng", ex);
			return null;
		}
	}

	public static string ImportImage(int slotIndex, string sourcePath, out string error)
	{
		error = null;
		try
		{
			FileInfo fileInfo = new FileInfo(sourcePath ?? "");
			if (!fileInfo.Exists)
			{
				error = L("Không tìm thấy tệp ảnh.", "Image file not found.");
				return null;
			}
			if (fileInfo.Length > 8388608)
			{
				error = L("Ảnh lớn hơn 8 MB.", "Image is larger than 8 MB.");
				return null;
			}
			if (fileInfo.Extension.ToLowerInvariant() == ".ico")
			{
				using (Icon icon = new Icon(fileInfo.FullName, 256, 256))
				{
					using Bitmap src = icon.ToBitmap();
					return SaveNormalized(src, NewName(slotIndex));
				}
			}
			using FileStream stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
			using Image src2 = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
			return SaveNormalized(src2, NewName(slotIndex));
		}
		catch (Exception ex)
		{
			Diag.Silent("TrayDesignStore.ImportImage", ex);
			error = ((ex is InvalidDataException) ? ex.Message : L("Tệp không phải ảnh hợp lệ (PNG, JPG, BMP, GIF, ICO).", "Not a valid image (PNG, JPG, BMP, GIF, ICO)."));
			return null;
		}
	}

	public static void CleanupUnused()
	{
		try
		{
			if (!Directory.Exists(Folder))
			{
				return;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < 6; i++)
			{
				string customImage = AppSettings.GetTrayIcon(i).CustomImage;
				if (!string.IsNullOrEmpty(customImage))
				{
					hashSet.Add(customImage);
				}
			}
			string[] files = Directory.GetFiles(Folder, "*.png");
			foreach (string path in files)
			{
				string fileName = Path.GetFileName(path);
				if (!hashSet.Contains(fileName))
				{
					lock (Gate)
					{
						Evict(fileName);
					}
					try
					{
						File.Delete(path);
					}
					catch (Exception ex)
					{
						Diag.Silent("TrayDesignStore.Catch", ex);
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("TrayDesignStore.Cleanup", ex2);
		}
	}

	public static bool Export(string path, out string error)
	{
		error = null;
		try
		{
			Dictionary<string, string> dictionary = AppSettings.ExportTrayKeys();
			Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < 6; i++)
			{
				string customImage = AppSettings.GetTrayIcon(i).CustomImage;
				string text = FullPath(customImage);
				if (text != null && !dictionary2.ContainsKey(customImage) && File.Exists(text))
				{
					dictionary2[customImage] = Convert.ToBase64String(File.ReadAllBytes(text));
				}
			}
			using (MemoryStream memoryStream = new MemoryStream())
			{
				using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream, new JsonWriterOptions
				{
					Indented = true
				}))
				{
					utf8JsonWriter.WriteStartObject();
					utf8JsonWriter.WriteString("format", "qa98-tray-design");
					utf8JsonWriter.WriteNumber("version", 1);
					utf8JsonWriter.WriteString("app", "CA05 " + AppTelemetryService.AppVersion());
					utf8JsonWriter.WriteString("created", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
					utf8JsonWriter.WriteStartObject("settings");
					foreach (KeyValuePair<string, string> item in dictionary)
					{
						utf8JsonWriter.WriteString(item.Key, item.Value);
					}
					utf8JsonWriter.WriteEndObject();
					utf8JsonWriter.WriteStartObject("images");
					foreach (KeyValuePair<string, string> item2 in dictionary2)
					{
						utf8JsonWriter.WriteString(item2.Key, item2.Value);
					}
					utf8JsonWriter.WriteEndObject();
					utf8JsonWriter.WriteEndObject();
				}
				File.WriteAllBytes(path, memoryStream.ToArray());
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("TrayDesignStore.Export", ex);
			error = ex.Message;
			return false;
		}
	}

	public static bool Import(string path, out string error)
	{
		error = null;
		try
		{
			FileInfo fileInfo = new FileInfo(path ?? "");
			if (!fileInfo.Exists)
			{
				error = L("Không tìm thấy tệp.", "File not found.");
				return false;
			}
			if (fileInfo.Length > 12582912)
			{
				error = L("Tệp thiết kế quá lớn.", "Design file is too large.");
				return false;
			}
			using (JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(fileInfo.FullName)))
			{
				JsonElement rootElement = jsonDocument.RootElement;
				if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("format", out var value) || value.ValueKind != JsonValueKind.String || value.GetString() != "qa98-tray-design" || !rootElement.TryGetProperty("settings", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					error = L("Đây không phải tệp thiết kế khay của CA05.", "This is not a CA05 tray design file.");
					return false;
				}
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (rootElement.TryGetProperty("images", out var value3) && value3.ValueKind == JsonValueKind.Object)
				{
					int num = 0;
					foreach (JsonProperty item in value3.EnumerateObject())
					{
						if (num >= 12 || item.Value.ValueKind != JsonValueKind.String)
						{
							continue;
						}
						string text = TrayIconSlot.SafeFileName(item.Name);
						if (text.Length == 0)
						{
							continue;
						}
						try
						{
							byte[] array = Convert.FromBase64String(item.Value.GetString() ?? "");
							if (array.Length == 0 || (long)array.Length > 8388608L)
							{
								continue;
							}
							using (MemoryStream stream = new MemoryStream(array))
							{
								using Image src = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
								dictionary[text] = SaveNormalized(src, NewName(num));
							}
							num++;
						}
						catch (Exception ex)
						{
							Diag.Silent("TrayDesignStore.ImportImageData", ex);
						}
					}
				}
				Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
				foreach (JsonProperty item2 in value2.EnumerateObject())
				{
					if (item2.Value.ValueKind != JsonValueKind.String)
					{
						continue;
					}
					string text2 = item2.Value.GetString() ?? "";
					if (item2.Name.StartsWith("TrayIcon", StringComparison.Ordinal))
					{
						TrayIconSlot trayIconSlot = TrayIconSlot.Parse(text2);
						if (trayIconSlot == null)
						{
							continue;
						}
						trayIconSlot.CustomImage = ((!string.IsNullOrEmpty(trayIconSlot.CustomImage) && dictionary.TryGetValue(trayIconSlot.CustomImage, out var value4)) ? value4 : "");
						text2 = trayIconSlot.Serialize();
					}
					dictionary2[item2.Name] = text2;
				}
				if (AppSettings.ImportTrayKeys(dictionary2) == 0)
				{
					error = L("Tệp thiết kế không có cài đặt khay nào.", "The design file has no tray settings.");
					return false;
				}
			}
			CleanupUnused();
			return true;
		}
		catch (JsonException)
		{
			error = L("Tệp thiết kế bị hỏng (không đọc được JSON).", "The design file is corrupted (invalid JSON).");
			return false;
		}
		catch (Exception ex3)
		{
			Diag.Silent("TrayDesignStore.Import", ex3);
			error = ex3.Message;
			return false;
		}
	}
}
