using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.NewPc;

public sealed class NewPcCheckpoint
{
	public sealed class Item
	{
		public string Id { get; set; } = "";

		public NewPcState State { get; set; }

		public string ReasonVi { get; set; } = "";

		public string ReasonEn { get; set; } = "";

		public string Approved { get; set; } = "";

		public Dictionary<string, string> Options { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private static readonly Regex Sensitive = new Regex("pass|pwd|secret|token|recovery|key", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	public static string DefaultPath => Path.Combine(AppPaths.Local, "newpc_checkpoint.json");

	public int Version { get; set; } = 1;

	public DateTime SavedUtc { get; set; }

	public List<Item> Items { get; set; } = new List<Item>();

	public bool HasPending => Items.Any((Item i) => NewPcRunLogic.IsPending(i.State));

	public static NewPcCheckpoint From(IEnumerable<NewPcTask> job, ISet<string> cancelled = null)
	{
		return new NewPcCheckpoint
		{
			SavedUtc = DateTime.UtcNow,
			Items = (from t in job
				where !t.IsGroup
				select new Item
				{
					Id = t.Id,
					ReasonVi = t.ReasonVi,
					ReasonEn = t.ReasonEn,
					Approved = t.Approved,
					State = ((t.State != NewPcState.Skipped || cancelled == null || !cancelled.Contains(t.Id)) ? t.State : NewPcState.Pending),
					Options = t.Options.Where((KeyValuePair<string, string> o) => !Sensitive.IsMatch(o.Key)).ToDictionary((KeyValuePair<string, string> o) => o.Key, (KeyValuePair<string, string> o) => o.Value, StringComparer.OrdinalIgnoreCase)
				}).ToList()
		};
	}

	public Item Find(string id)
	{
		return Items.FirstOrDefault((Item i) => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public void RestoreApproved(NewPcTask t, bool keepCurrentVersion = false)
	{
		Item item = Find(t.Id);
		if (item == null)
		{
			return;
		}
		if (item.Approved.Length > 0 && (!keepCurrentVersion || t.Approved.Length <= 0))
		{
			t.Approved = item.Approved;
		}
		t.Options.Clear();
		foreach (KeyValuePair<string, string> option in item.Options)
		{
			t.Options[option.Key] = option.Value;
		}
	}

	public void ApplyTo(IEnumerable<NewPcTask> tasks)
	{
		foreach (NewPcTask item2 in tasks.Where((NewPcTask t) => !t.IsGroup))
		{
			Item item = Find(item2.Id);
			if (item == null)
			{
				item2.Selected = false;
				continue;
			}
			bool flag = NewPcRunLogic.IsDone(item.State);
			item2.Selected = !flag || !item2.Toggle;
			RestoreApproved(item2, keepCurrentVersion: true);
			if (flag)
			{
				item2.Set(item.State, item.ReasonVi, item.ReasonEn);
			}
		}
	}

	public bool Invalidate(NewPcTask t)
	{
		Item item = ((t == null) ? null : Find(t.Id));
		if (item == null || !NewPcRunLogic.IsDone(item.State) || NewPcRunLogic.SameChoice(t, item))
		{
			return false;
		}
		item.State = NewPcState.Pending;
		item.ReasonVi = "";
		item.ReasonEn = "";
		item.Options = t.Options.Where((KeyValuePair<string, string> o) => !Sensitive.IsMatch(o.Key)).ToDictionary((KeyValuePair<string, string> o) => o.Key, (KeyValuePair<string, string> o) => o.Value, StringComparer.OrdinalIgnoreCase);
		return true;
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static NewPcCheckpoint FromJson(string json)
	{
		try
		{
			NewPcCheckpoint newPcCheckpoint = JsonSerializer.Deserialize<NewPcCheckpoint>(json ?? "", Json);
			if (newPcCheckpoint?.Items == null)
			{
				return null;
			}
			newPcCheckpoint.Items.RemoveAll((Item i) => i == null || string.IsNullOrWhiteSpace(i.Id));
			foreach (Item item2 in newPcCheckpoint.Items)
			{
				Item current;
				Item item = (current = item2);
				if (current.ReasonVi == null)
				{
					string text = (current.ReasonVi = "");
				}
				current = item;
				if (current.ReasonEn == null)
				{
					string text = (current.ReasonEn = "");
				}
				current = item;
				if (current.Approved == null)
				{
					string text = (current.Approved = "");
				}
				current = item;
				if (current.Options == null)
				{
					Dictionary<string, string> dictionary = (current.Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
				}
			}
			return newPcCheckpoint;
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.checkpoint.parse", ex);
			return null;
		}
	}

	public static NewPcCheckpoint Load(string path)
	{
		try
		{
			return File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.checkpoint.load", ex);
			return null;
		}
	}

	public void Save(string path)
	{
		try
		{
			SavedUtc = DateTime.UtcNow;
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, ToJson());
			File.Move(text, path, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.checkpoint.save", ex);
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
			Diag.Silent("NewPc.checkpoint.clear", ex);
		}
	}
}
