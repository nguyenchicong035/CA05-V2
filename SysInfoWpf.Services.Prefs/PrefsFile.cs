using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public static class PrefsFile
{
	public static string Dir
	{
		get
		{
			string text = Environment.GetEnvironmentVariable("APPDATA");
			if (string.IsNullOrWhiteSpace(text))
			{
				text = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			}
			return Path.Combine(text, "SysInfo");
		}
	}

	public static string DefaultPath => Path.Combine(Dir, "prefs.json");

	public static string BackupPathFor(string path)
	{
		return Path.Combine(Path.GetDirectoryName(path) ?? "", "prefs.bak.json");
	}

	public static PrefsDoc Read(string path)
	{
		if (!File.Exists(path))
		{
			return new PrefsDoc();
		}
		string json = File.ReadAllText(path, Encoding.UTF8);
		try
		{
			return Parse(json);
		}
		catch (Exception ex) when (!(ex is IOException))
		{
			Diag.Silent("Prefs.read", ex);
			try
			{
				File.Move(path, path + ".bad", overwrite: true);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Prefs.bad", ex2);
			}
			return new PrefsDoc();
		}
	}

	public static PrefsDoc Parse(string json)
	{
		JsonObject jsonObject = (JsonNode.Parse(json) as JsonObject) ?? throw new FormatException("root");
		PrefsDoc prefsDoc = new PrefsDoc
		{
			Schema = (int)(jsonObject["schema"]?.GetValue<long>() ?? 0),
			Account = (jsonObject["account"]?.GetValue<string>() ?? ""),
			ServerRev = (jsonObject["server_rev"]?.GetValue<long>() ?? 0),
			Device = (jsonObject["device"]?.GetValue<string>() ?? "")
		};
		if (jsonObject["items"] is JsonObject jsonObject2)
		{
			foreach (KeyValuePair<string, JsonNode> item in jsonObject2)
			{
				try
				{
					JsonObject jsonObject3 = (JsonObject)item.Value;
					prefsDoc.Items[item.Key] = new PrefItem
					{
						V = jsonObject3["v"]?.DeepClone(),
						T = (jsonObject3["t"]?.GetValue<long>() ?? 0),
						Rev = (jsonObject3["rev"]?.GetValue<long>() ?? 0),
						Dirty = (jsonObject3["dirty"]?.GetValue<bool>() ?? false),
						Blocked = (jsonObject3["blocked"]?.GetValue<bool>() ?? false)
					};
				}
				catch (Exception ex) when ((ex is InvalidCastException || ex is InvalidOperationException || ex is FormatException) ? true : false)
				{
					Diag.Silent("Prefs.item " + item.Key, ex);
				}
			}
		}
		return prefsDoc;
	}

	public static string Serialize(PrefsDoc d)
	{
		JsonObject jsonObject = new JsonObject();
		foreach (KeyValuePair<string, PrefItem> item in d.Items.OrderBy((KeyValuePair<string, PrefItem> k) => k.Key, StringComparer.Ordinal))
		{
			JsonObject jsonObject2 = new JsonObject
			{
				["v"] = item.Value.V?.DeepClone(),
				["t"] = item.Value.T,
				["rev"] = item.Value.Rev,
				["dirty"] = item.Value.Dirty
			};
			if (item.Value.Blocked)
			{
				jsonObject2["blocked"] = true;
			}
			jsonObject[item.Key] = jsonObject2;
		}
		return new JsonObject
		{
			["schema"] = d.Schema,
			["account"] = d.Account ?? "",
			["server_rev"] = d.ServerRev,
			["device"] = d.Device ?? "",
			["items"] = jsonObject
		}.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		});
	}

	public static void Write(string path, PrefsDoc d)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, Serialize(d), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(text, path, overwrite: true);
	}
}
