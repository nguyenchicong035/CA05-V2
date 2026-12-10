using System;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Ai;

public static class AiModelManifest
{
	public sealed class FileSpec
	{
		public string Name;

		public string Url;

		public string MirrorUrl;

		public string Sha256;

		public long Size;

		public string[] Urls
		{
			get
			{
				if (string.IsNullOrEmpty(MirrorUrl))
				{
					return new string[1] { Url };
				}
				return new string[2] { MirrorUrl, Url };
			}
		}
	}

	public const string ModelId = "bge-m3-int8@4de1325";

	public const string Revision = "4de13258303883538bd53b696b452bf8099f0858";

	private const string HfBase = "https://huggingface.co/Xenova/bge-m3/resolve/4de13258303883538bd53b696b452bf8099f0858/";

	private const string R2Base = "https://dl.hoangngocquanganh.com/ai-bge-m3/4de1325/";

	public static readonly FileSpec[] ModelFiles = new FileSpec[3]
	{
		new FileSpec
		{
			Name = "model_int8.onnx",
			Url = "https://huggingface.co/Xenova/bge-m3/resolve/4de13258303883538bd53b696b452bf8099f0858/onnx/model_int8.onnx",
			MirrorUrl = "https://dl.hoangngocquanganh.com/ai-bge-m3/4de1325/model_int8.onnx",
			Size = 568456694L,
			Sha256 = "a206e10e995aa2a833924bcd725ba5dd6c3425cd34bac3cf2b5677cd2a1c51d6"
		},
		new FileSpec
		{
			Name = "sentencepiece.bpe.model",
			Url = "https://huggingface.co/Xenova/bge-m3/resolve/4de13258303883538bd53b696b452bf8099f0858/sentencepiece.bpe.model",
			MirrorUrl = "https://dl.hoangngocquanganh.com/ai-bge-m3/4de1325/sentencepiece.bpe.model",
			Size = 5069051L,
			Sha256 = "cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865"
		},
		new FileSpec
		{
			Name = "config.json",
			Url = "https://huggingface.co/Xenova/bge-m3/resolve/4de13258303883538bd53b696b452bf8099f0858/config.json",
			MirrorUrl = "https://dl.hoangngocquanganh.com/ai-bge-m3/4de1325/config.json",
			Size = 770L,
			Sha256 = "734a79bf12d388c1467a4e3ab625f45de7f6906cffcfb93a1eca1787504bed95"
		}
	};

	public static long DownloadBytes => ModelFiles.Sum((FileSpec f) => f.Size);

	public static string Root => Path.Combine(AppPaths.Local, "ai");

	public static string ModelDir => Path.Combine(Root, "model");

	public static bool Installed()
	{
		try
		{
			return ModelFiles.All((FileSpec f) =>
			{
				FileInfo fileInfo = new FileInfo(Path.Combine(ModelDir, f.Name));
				return fileInfo.Exists && fileInfo.Length == f.Size;
			});
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static long DiskBytes()
	{
		try
		{
			return Directory.Exists(Root) ? new DirectoryInfo(Root).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length) : 0;
		}
		catch (Exception)
		{
			return 0L;
		}
	}
}
