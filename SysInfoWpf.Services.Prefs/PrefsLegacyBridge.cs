using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefsLegacyBridge
{
	public sealed class Legacy
	{
		public Func<IDictionary<string, string>> ExportIni;

		public Action<IDictionary<string, string>> ImportIni;

		public Func<string> GetTheme;

		public Action<string> ApplyTheme;

		public Func<string> GetLanguage;

		public Action<string> SaveLanguage;

		public Func<string, bool> LegacyWins;
	}

	private static readonly Dictionary<string, string> PrefToIni = PrefsMigrations.IniMap.ToDictionary((KeyValuePair<string, string> kv) => kv.Value, (KeyValuePair<string, string> kv) => kv.Key, StringComparer.Ordinal);

	private const string ThemeKey = "ui.theme";

	private const string LangKey = "ui.language";

	private readonly UserPrefs _prefs;

	private readonly Legacy _l;

	private readonly object _gate = new object();

	private bool _applying;

	public PrefsLegacyBridge(UserPrefs prefs, Legacy legacy)
	{
		_prefs = prefs ?? throw new ArgumentNullException("prefs");
		_l = legacy ?? throw new ArgumentNullException("legacy");
	}

	private static PrefDef Bridged(string key, bool device)
	{
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef == null || (prefDef.Scope != PrefScope.Sync && (!device || !PrefCatalog.IsPortable(key))))
		{
			return null;
		}
		return prefDef;
	}

	private static bool IsIcon(string iniKey)
	{
		return iniKey.StartsWith("TrayIcon", StringComparison.Ordinal);
	}

	internal static string WithImage(string slot, string image)
	{
		string[] array = (slot ?? "").Split('|');
		if (array.Length < 5)
		{
			return slot;
		}
		return string.Join("|", array.Take(5)) + "|" + image;
	}

	private static string ImageOf(string slot)
	{
		string[] array = (slot ?? "").Split('|');
		if (array.Length <= 5)
		{
			return "";
		}
		return array[5];
	}

	public void PushIni()
	{
		lock (_gate)
		{
			if (_applying)
			{
				return;
			}
			try
			{
				foreach (KeyValuePair<string, string> item in _l.ExportIni())
				{
					if (!PrefsMigrations.IniMap.TryGetValue(item.Key, out var value))
					{
						continue;
					}
					PrefDef prefDef = Bridged(value, device: true);
					if (prefDef != null)
					{
						JsonNode jsonNode = PrefsMigrations.FromIni(prefDef, IsIcon(item.Key) ? WithImage(item.Value, "") : item.Value);
						if (jsonNode != null && prefDef.Accepts(jsonNode))
						{
							_prefs.Set(value, jsonNode);
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("PrefsBridge.pushIni", ex);
			}
		}
	}

	public void PushTheme()
	{
		PushText("ui.theme", _l.GetTheme?.Invoke()?.ToLowerInvariant());
	}

	public void PushLanguage(string lang)
	{
		PushText("ui.language", lang);
	}

	private void PushText(string key, string v)
	{
		lock (_gate)
		{
			if (!_applying && v != null)
			{
				_prefs.Set(key, v);
			}
		}
	}

	public void Apply(string key)
	{
		Apply(key, device: false);
	}

	private void Apply(string key, bool device)
	{
		PrefDef prefDef = Bridged(key, device);
		if (prefDef == null)
		{
			return;
		}
		lock (_gate)
		{
			if (_applying || !_prefs.Has(key))
			{
				return;
			}
			try
			{
				JsonNode jsonNode = _prefs.Get<JsonNode>(key);
				if (jsonNode == null || !prefDef.Accepts(jsonNode))
				{
					return;
				}
				_applying = true;
				string value2;
				if (key == "ui.theme")
				{
					string value = jsonNode.GetValue<string>();
					if (!string.Equals(value, _l.GetTheme?.Invoke(), StringComparison.OrdinalIgnoreCase))
					{
						_l.ApplyTheme?.Invoke(value);
					}
				}
				else if (key == "ui.language")
				{
					_l.SaveLanguage?.Invoke(jsonNode.GetValue<string>());
				}
				else if (PrefToIni.TryGetValue(key, out value2))
				{
					string text = PrefsMigrations.ToIni(prefDef, jsonNode);
					_l.ExportIni().TryGetValue(value2, out var value3);
					if (IsIcon(value2))
					{
						text = WithImage(text, ImageOf(value3));
					}
					if (text != null && !string.Equals(text, value3, StringComparison.Ordinal))
					{
						_l.ImportIni(new Dictionary<string, string>(StringComparer.Ordinal) { [value2] = text });
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("PrefsBridge.apply " + key, ex);
			}
			finally
			{
				_applying = false;
			}
		}
	}

	public void Reconcile()
	{
		foreach (KeyValuePair<string, string> item in PrefToIni)
		{
			bool flag = false;
			try
			{
				flag = _l.LegacyWins?.Invoke(item.Value) ?? false;
			}
			catch (Exception ex)
			{
				Diag.Silent("PrefsBridge.legacyWins", ex);
			}
			if (!flag)
			{
				Apply(item.Key, _prefs.Rehomed);
			}
		}
		Apply("ui.theme");
		bool flag2 = _prefs.Has("ui.language");
		Apply("ui.language");
		PushIni();
		PushTheme();
		if (!flag2)
		{
			PushLanguage(_l.GetLanguage?.Invoke());
		}
	}
}
