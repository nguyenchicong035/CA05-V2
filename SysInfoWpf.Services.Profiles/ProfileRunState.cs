using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileRunState
{
	public static string DefaultPath => Path.Combine(AppPaths.Local, "profile_run.json");

	[JsonPropertyName("version")]
	public int Version { get; set; } = 1;

	[JsonPropertyName("profile_name")]
	public string ProfileName { get; set; } = "";

	[JsonPropertyName("profile_path")]
	public string ProfilePath { get; set; } = "";

	[JsonPropertyName("content_sha256")]
	public string ContentSha256 { get; set; } = "";

	[JsonPropertyName("started_utc")]
	public DateTime StartedUtc { get; set; }

	[JsonPropertyName("unattended")]
	public bool Unattended { get; set; }

	public bool Matches(Profile p)
	{
		if (p != null && ContentSha256.Length > 0)
		{
			return string.Equals(ContentSha256, ProfileFormat.ContentSha256(p), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, new JsonSerializerOptions
		{
			WriteIndented = true
		});
	}

	public static ProfileRunState FromJson(string json)
	{
		try
		{
			ProfileRunState profileRunState = JsonSerializer.Deserialize<ProfileRunState>(json ?? "");
			if (profileRunState == null || profileRunState.Version != 1)
			{
				return null;
			}
			ProfileRunState profileRunState2 = profileRunState;
			if (profileRunState2.ProfileName == null)
			{
				string text = (profileRunState2.ProfileName = "");
			}
			profileRunState2 = profileRunState;
			if (profileRunState2.ProfilePath == null)
			{
				string text = (profileRunState2.ProfilePath = "");
			}
			profileRunState2 = profileRunState;
			if (profileRunState2.ContentSha256 == null)
			{
				string text = (profileRunState2.ContentSha256 = "");
			}
			return (profileRunState.ContentSha256.Length == 0) ? null : profileRunState;
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.run.parse", ex);
			return null;
		}
	}

	public static ProfileRunState Load(string path)
	{
		try
		{
			return File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.run.load", ex);
			return null;
		}
	}

	public void Save(string path)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, ToJson());
			File.Move(text, path, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.run.save", ex);
		}
	}

	public static void Clear(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.run.clear", ex);
		}
	}
}
