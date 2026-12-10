using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace SysInfoWpf.Services;

public static class SoundLibrary
{
	public const double MaxSeconds = 30.0;

	public static readonly string[] Extensions = new string[8] { ".wav", ".mp3", ".m4a", ".wma", ".aac", ".flac", ".ogg", ".mp4" };

	private static readonly Dictionary<string, (DateTime Stamp, byte[] Data)> _cache = new Dictionary<string, (DateTime, byte[])>(StringComparer.OrdinalIgnoreCase);

	public static string Dir => Path.Combine(AppPaths.Local, "sounds");

	public static string[] List()
	{
		try
		{
			return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.wav").Select(Path.GetFileName).OrderBy((string x) => x, StringComparer.CurrentCultureIgnoreCase)
				.ToArray() : Array.Empty<string>();
		}
		catch (Exception ex)
		{
			Diag.Silent("SoundLibrary.List", ex);
			return Array.Empty<string>();
		}
	}

	public static byte[] Load(string fileName)
	{
		try
		{
			string text = Path.Combine(Dir, Path.GetFileName(fileName));
			if (!File.Exists(text))
			{
				return null;
			}
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(text);
			if (_cache.TryGetValue(text, out (DateTime, byte[]) value) && value.Item1 == lastWriteTimeUtc)
			{
				return value.Item2;
			}
			byte[] array = File.ReadAllBytes(text);
			_cache[text] = (lastWriteTimeUtc, array);
			return array;
		}
		catch (Exception ex)
		{
			Diag.Silent("SoundLibrary.Load", ex);
			return null;
		}
	}

	public static string UniqueName(string title)
	{
		string text = string.Concat(from ch in (title ?? "").Trim()
			select (!Path.GetInvalidFileNameChars().Contains(ch)) ? ch : '_');
		if (text.Length == 0)
		{
			text = "sound";
		}
		if (text.Length > 60)
		{
			text = text.Substring(0, 60);
		}
		string text2 = text + ".wav";
		int num = 2;
		while (File.Exists(Path.Combine(Dir, text2)))
		{
			text2 = $"{text} ({num}).wav";
			num++;
		}
		return text2;
	}

	public static string Save(string title, byte[] wav)
	{
		Directory.CreateDirectory(Dir);
		string text = UniqueName(title);
		File.WriteAllBytes(Path.Combine(Dir, text), wav);
		return text;
	}

	public static bool Delete(string fileName)
	{
		try
		{
			File.Delete(Path.Combine(Dir, Path.GetFileName(fileName)));
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("SoundLibrary.Delete", ex);
			return false;
		}
	}

	public static async Task<byte[]> DecodeAsync(string path)
	{
		byte[] array = await Task.Run(() => File.ReadAllBytes(path));
		if (HealthSound.ReadWav(array).HasValue)
		{
			return array;
		}
		string tmp = Path.Combine(Path.GetTempPath(), "qa98_sound_" + Guid.NewGuid().ToString("N") + ".wav");
		try
		{
			StorageFile src = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
			File.WriteAllBytes(tmp, Array.Empty<byte>());
			StorageFile destination = await StorageFile.GetFileFromPathAsync(tmp);
			MediaEncodingProfile mediaEncodingProfile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Medium);
			mediaEncodingProfile.Audio = AudioEncodingProperties.CreatePcm(44100u, 2u, 16u);
			PrepareTranscodeResult prepareTranscodeResult = await new MediaTranscoder().PrepareFileTranscodeAsync(src, destination, mediaEncodingProfile);
			if (!prepareTranscodeResult.CanTranscode)
			{
				return null;
			}
			await prepareTranscodeResult.TranscodeAsync();
			byte[] array2 = File.ReadAllBytes(tmp);
			return HealthSound.ReadWav(array2).HasValue ? array2 : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("SoundLibrary.Decode", ex);
			return null;
		}
		finally
		{
			try
			{
				File.Delete(tmp);
			}
			catch (Exception)
			{
			}
		}
	}
}
