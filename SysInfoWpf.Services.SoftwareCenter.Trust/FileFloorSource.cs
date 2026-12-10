using System;
using System.IO;
using System.Text;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class FileFloorSource : ICatalogFloorSource
{
	private readonly string _path;

	private readonly byte[] _key;

	public string Name => _path;

	public FileFloorSource(string path, byte[] key)
	{
		_path = path;
		_key = key;
	}

	public CatalogFloor Read()
	{
		if (!File.Exists(_path))
		{
			return null;
		}
		return CatalogFloor.Deserialize(File.ReadAllText(_path, Encoding.ASCII), _key);
	}

	public void Write(CatalogFloor f)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_path));
		string text = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllText(text, CatalogFloor.Serialize(f, _key), Encoding.ASCII);
			File.Move(text, _path, overwrite: true);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
			}
		}
	}
}
