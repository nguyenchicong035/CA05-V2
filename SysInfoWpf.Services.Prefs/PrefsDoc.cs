using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefsDoc
{
	public const int CurrentSchema = 2;

	public int Schema;

	public string Account = "";

	public long ServerRev;

	public string Device = "";

	public Dictionary<string, PrefItem> Items = new Dictionary<string, PrefItem>(StringComparer.Ordinal);

	public PrefsDoc Clone()
	{
		PrefsDoc prefsDoc = new PrefsDoc
		{
			Schema = Schema,
			Account = Account,
			ServerRev = ServerRev,
			Device = Device
		};
		foreach (KeyValuePair<string, PrefItem> item in Items)
		{
			prefsDoc.Items[item.Key] = item.Value.Clone();
		}
		return prefsDoc;
	}
}
