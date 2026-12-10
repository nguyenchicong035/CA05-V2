using System;
using System.IO;
using System.Text;
using System.Text.Json;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services;

public sealed class SponsorCardState
{
	private sealed class Data
	{
		public bool Compact { get; set; }
	}

	private readonly string _path;

	private readonly bool _prefs;

	public bool Compact { get; private set; }

	public SponsorCardState(string path = null)
	{
		_prefs = path == null;
		_path = path ?? Path.Combine(AppPaths.Local, "ad_state.json");
		if (_prefs)
		{
			try
			{
				Compact = UserPrefs.Current.Get("ui.sponsor_collapsed", fallback: false);
				return;
			}
			catch (Exception ex)
			{
				Diag.Silent("SponsorCardState.prefs", ex);
				return;
			}
		}
		try
		{
			if (File.Exists(_path))
			{
				Compact = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path, Encoding.UTF8))?.Compact ?? false;
			}
		}
		catch (Exception)
		{
			Compact = false;
		}
	}

	public void SetCompact(bool compact)
	{
		Compact = compact;
		if (_prefs)
		{
			try
			{
				UserPrefs.Current.Set("ui.sponsor_collapsed", compact);
				return;
			}
			catch (Exception ex)
			{
				Diag.Silent("SponsorCardState.prefs", ex);
				return;
			}
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path));
			File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(new Data
			{
				Compact = compact
			}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(_path + ".tmp", _path, overwrite: true);
		}
		catch (Exception ex2)
		{
			Diag.Silent("AdDisplayPolicy.Catch", ex2);
		}
	}
}
