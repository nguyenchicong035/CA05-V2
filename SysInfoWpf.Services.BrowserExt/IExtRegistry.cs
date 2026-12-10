namespace SysInfoWpf.Services.BrowserExt;

public interface IExtRegistry
{
	bool KeyExists(string path);

	string GetString(string path, string name);

	void SetString(string path, string name, string value);

	void DeleteKey(string path);
}
