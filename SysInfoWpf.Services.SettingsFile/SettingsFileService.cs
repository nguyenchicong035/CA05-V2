using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsFileService : IDisposable
{
	public const int KeepBackups = 10;

	private const int MaxImageBytes = 1048576;

	private static readonly Regex SafeImage = new Regex("^[A-Za-z0-9_.\\-]{1,96}\\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex SafeLibrary = new Regex("^[A-Za-z0-9_.\\-]{1,96}\\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] PathKeys = new string[2] { "office.cache_dir", "tech.shared_cache_dir" };

	private Timer _autoTimer;

	private int _autoFails;

	private bool _disposed;

	private readonly object _gate = new object();

	public static SettingsFileService Current { get; set; }

	public UserPrefs Prefs { get; }

	public string Machine { get; }

	public string BackupDir { get; }

	public string TrayImageDir { get; set; }

	public string LibraryDir { get; set; }

	public string AppVersion { get; set; } = "";

	public Func<long> Clock { get; set; } = UserPrefs.DefaultClock;

	public Func<IDictionary<string, string>> TrayIcons { get; set; }

	public Action<IDictionary<string, string>> ApplyTrayIcons { get; set; }

	public Func<byte[], byte[]> NormalizeImage { get; set; }

	public Func<string, bool, bool> ApplyExternal { get; set; }

	public Func<string, bool> DirectoryExists { get; set; } = Directory.Exists;

	public Func<long, long, bool> PointOnScreen { get; set; }

	public string SeedPath { get; set; }

	public string AutoSaveNoteVi { get; private set; } = "";

	public string AutoSaveNoteEn { get; private set; } = "";

	public string AutoSaveNote => L(AutoSaveNoteVi, AutoSaveNoteEn);

	public DateTime? LastAutoSaveLocal { get; private set; }

	public DateTime? LastApplyLocal { get; private set; }

	public string LastApplyLabel { get; private set; } = "";

	public SeedOutcome LastSeed { get; private set; }

	public string LastSeedErrorVi { get; private set; } = "";

	public string LastSeedErrorEn { get; private set; } = "";

	public bool AutoSaveOn => Prefs.Get("settingsfile.autosave", fallback: false);

	public string AutoSavePath => Prefs.Get("settingsfile.path", "");

	public event Action AutoSaveChanged;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public SettingsFileService(UserPrefs prefs, string machine, string backupDir)
	{
		Prefs = prefs ?? throw new ArgumentNullException("prefs");
		Machine = machine ?? "";
		BackupDir = backupDir;
	}

	public SettingsFileModel Capture(string label = "")
	{
		IDictionary<string, string> dictionary = SafeCall(TrayIcons);
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (dictionary != null && !string.IsNullOrEmpty(TrayImageDir))
		{
			foreach (string value in dictionary.Values)
			{
				string text = SettingsFileFormat.ImageOf(value);
				if (text.Length == 0 || dictionary2.ContainsKey(text) || !SafeImage.IsMatch(text))
				{
					continue;
				}
				try
				{
					string path = Path.Combine(TrayImageDir, text);
					if (File.Exists(path))
					{
						dictionary2[text] = File.ReadAllBytes(path);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("SettingsFile.image", ex);
				}
			}
		}
		PrefsDoc prefsDoc = Prefs.Snapshot();
		return SettingsFileFormat.Build(prefsDoc, Machine, AppVersion, label, DateTime.UtcNow, dictionary, dictionary2, ReadLibrary(prefsDoc));
	}

	private Dictionary<string, string> ReadLibrary(PrefsDoc snap)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(LibraryDir) || !Directory.Exists(LibraryDir))
		{
			return dictionary;
		}
		try
		{
			string[] files = Directory.GetFiles(LibraryDir, "*.json");
			foreach (string path in files)
			{
				string fileName = Path.GetFileName(path);
				if (SafeLibrary.IsMatch(fileName))
				{
					string text = File.ReadAllText(path, Encoding.UTF8);
					ProfileOpenResult profileOpenResult = ProfileFormat.Parse(text);
					if (profileOpenResult.Profile != null && profileOpenResult.Status != ProfileOpenStatus.Rejected && (!snap.Items.TryGetValue(ProfileSync.KeyFor(profileOpenResult.Profile.Name), out var value) || value.V == null))
					{
						dictionary[fileName] = text;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.library", ex);
		}
		return dictionary;
	}

	public (string Vi, string En)? Save(string path, string label = "")
	{
		return Write(path, Capture(label));
	}

	public static (string Vi, string En)? WriteFile(string path, SettingsFileModel m)
	{
		return Write(path, m);
	}

	private static (string Vi, string En)? Write(string path, SettingsFileModel m)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
			string text = path + ".tmp";
			File.WriteAllText(text, SettingsFileFormat.Serialize(m), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(text, path, overwrite: true);
			return null;
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.write", ex);
			return ("Không ghi được tệp: " + ex.Message, "Could not write the file: " + ex.Message);
		}
	}

	public static SettingsFileOpen Open(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path ?? "");
			if (!fileInfo.Exists)
			{
				return new SettingsFileOpen
				{
					Status = SettingsOpenStatus.Rejected,
					ReasonVi = "Không tìm thấy tệp.",
					ReasonEn = "File not found."
				};
			}
			if (fileInfo.Length > 2097152)
			{
				return new SettingsFileOpen
				{
					Status = SettingsOpenStatus.Rejected,
					ReasonVi = "Tệp lớn hơn 2 MB, không phải hồ sơ cài đặt.",
					ReasonEn = "The file is larger than 2 MB and is not a settings profile."
				};
			}
			return SettingsFileFormat.Parse(File.ReadAllText(fileInfo.FullName, Encoding.UTF8));
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.open", ex);
			return new SettingsFileOpen
			{
				Status = SettingsOpenStatus.Rejected,
				ReasonVi = "Không đọc được tệp: " + ex.Message,
				ReasonEn = "Could not read the file: " + ex.Message
			};
		}
	}

	private static JsonNode Strip(string key, JsonNode v)
	{
		if (v == null || !key.StartsWith("tray.icon", StringComparison.Ordinal) || !v.AsValue().TryGetValue<string>(out string value))
		{
			return v;
		}
		string[] array = value.Split('|');
		if (array.Length >= 5)
		{
			return JsonValue.Create(string.Join("|", array.Take(5)) + "|");
		}
		return v;
	}

	public SettingsPreview Preview(SettingsFileModel m, SettingsSource source, Func<string, bool> keyFilter = null)
	{
		PrefsDoc prefsDoc = Prefs.Snapshot();
		bool flag = (uint)(source - 3) <= 1u;
		bool flag2 = flag || (m.Device.Length > 0 && m.Device == Machine);
		SettingsPreview settingsPreview = new SettingsPreview
		{
			Model = m,
			Source = source,
			SameMachine = flag2
		};
		IDictionary<string, string> dictionary = SafeCall(TrayIcons);
		SettingsKeyRule settingsKeyRule2 = default;
		foreach (SettingsGroup group in SettingsGroups.Groups)
		{
			if (source == SettingsSource.Account && group.Id == "machine")
			{
				continue;
			}
			PreviewGroup previewGroup = new PreviewGroup
			{
				Group = group,
				Damaged = m.BadGroups.Contains(group.Id)
			};
			JsonObject jsonObject = m.PrefsOf(group.Id) ?? new JsonObject();
			previewGroup.Images = (m.Groups[group.Id]?["images"] as JsonObject)?.Count ?? 0;
			previewGroup.Library = (m.Groups[group.Id]?["library"] as JsonObject)?.Count ?? 0;
			SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
			foreach (KeyValuePair<string, JsonNode> item in jsonObject)
			{
				SettingsKeyRule settingsKeyRule = SettingsGroups.Rule(item.Key);
				flag = settingsKeyRule == null;
				if (!flag)
				{
					SettingClass settingClass = settingsKeyRule.Class;
					bool flag3 = (uint)(settingClass - 2) <= 1u;
					flag = flag3;
				}
				if (flag || settingsKeyRule.Group != group.Id)
				{
					settingsPreview.Unsupported++;
				}
				else if (keyFilter == null || keyFilter(item.Key))
				{
					if (!PrefCatalog.Find(item.Key).Accepts(item.Value))
					{
						settingsPreview.Invalid++;
					}
					else
					{
						sortedSet.Add(item.Key);
					}
				}
			}
			foreach (KeyValuePair<string, PrefItem> item2 in prefsDoc.Items)
			{
				flag = item2.Value.V != null;
				bool flag3;
				if (flag)
				{
					settingsKeyRule2 = SettingsGroups.Rule(item2.Key);
					if (settingsKeyRule2 != null)
					{
						SettingClass settingClass = settingsKeyRule2.Class;
						if ((uint)settingClass <= 1u)
						{
							flag3 = true;
							goto IL_029c;
						}
					}
					flag3 = false;
					goto IL_029c;
				}
				goto IL_02a0;
				IL_029c:
				flag = flag3;
				goto IL_02a0;
				IL_02a0:
				if (flag && settingsKeyRule2.Group == group.Id && (keyFilter == null || keyFilter(item2.Key)) && !jsonObject.ContainsKey(item2.Key))
				{
					sortedSet.Add(item2.Key);
				}
			}
			foreach (string item3 in sortedSet)
			{
				JsonNode jsonNode = jsonObject[item3]?.DeepClone();
				JsonNode jsonNode2 = ((!prefsDoc.Items.TryGetValue(item3, out var value)) ? null : value.V?.DeepClone());
				bool flag4 = JsonNode.DeepEquals(jsonNode2, Strip(item3, jsonNode));
				if (flag4 && item3.StartsWith("tray.icon", StringComparison.Ordinal))
				{
					string text = SettingsFileFormat.ImageOf((string?)jsonNode);
					if (text != null && text.Length > 0 && dictionary != null && (!dictionary.TryGetValue(item3, out var value2) || SettingsFileFormat.ImageOf(value2) != text))
					{
						flag4 = false;
					}
				}
				PreviewItem previewItem = new PreviewItem
				{
					Key = item3,
					Label = SettingsGroups.LabelOf(item3),
					Current = jsonNode2,
					New = jsonNode,
					State = ((!flag4) ? PreviewItemState.Change : PreviewItemState.Same)
				};
				if (previewItem.State == PreviewItemState.Change && !flag2 && group.Id == "machine")
				{
					Block(previewItem, jsonObject);
				}
				previewGroup.Items.Add(previewItem);
			}
			previewGroup.DefaultChecked = !previewGroup.Damaged && previewGroup.Changes > 0 && ((group.Id != "machine") | flag2);
			if (previewGroup.Items.Count > 0 || previewGroup.Images > 0 || previewGroup.Library > 0 || previewGroup.Damaged)
			{
				settingsPreview.Groups.Add(previewGroup);
			}
		}
		return settingsPreview;
	}

	private void Block(PreviewItem item, JsonObject filePrefs)
	{
		string key = item.Key;
		bool value2 = default;
		if (PathKeys.Contains(key) && item.New is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value) && value.Length > 0)
		{
			bool flag;
			try
			{
				flag = DirectoryExists(value);
			}
			catch (Exception)
			{
				flag = false;
			}
			if (!flag)
			{
				No("Thư mục " + value + " không có trên máy này", "Folder " + value + " does not exist on this PC");
			}
		}
		else if ((key == "autoupd.enabled" && item.New is JsonValue jsonValue2 && jsonValue2.TryGetValue<bool>(out value2)) & value2)
		{
			No("Máy này phải tự bật và đồng ý tự cập nhật", "Turn on and agree to auto-update on this PC yourself");
		}
		else if (PointOnScreen != null && key.StartsWith("tray.", StringComparison.Ordinal) && (key.EndsWith("_x", StringComparison.Ordinal) || key.EndsWith("_y", StringComparison.Ordinal)))
		{
			string text = key.Substring(0, key.Length - 2);
			long? num = (long?)filePrefs[text + "_x"];
			long? num2 = (long?)filePrefs[text + "_y"];
			if (num.HasValue && num2.HasValue && !PointOnScreen(num.Value, num2.Value))
			{
				No("Vị trí nằm ngoài màn hình của máy này", "The position is off this PC's screen");
			}
		}
		void No(string vi, string en)
		{
			item.State = PreviewItemState.Blocked;
			item.BlockVi = vi;
			item.BlockEn = en;
		}
	}

	public ApplyResult Apply(SettingsFileModel m, IEnumerable<string> groups, SettingsSource source, string label = "")
	{
		lock (_gate)
		{
			ApplyResult res = new ApplyResult();
			SettingsPreview settingsPreview = Preview(m, source);
			HashSet<string> chosen = new HashSet<string>(groups ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
			List<PreviewGroup> source2 = settingsPreview.Groups.Where((PreviewGroup g) => chosen.Contains(g.Group.Id) && !g.Damaged).ToList();
			res.BackupPath = Backup();
			if (res.BackupPath == null)
			{
				res.ErrorVi = "Không tạo được bản sao lưu cài đặt hiện tại nên chưa áp gì.";
				res.ErrorEn = "Could not back up the current settings, so nothing was applied.";
				return res;
			}
			HashSet<string> badImages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (source2.Any((PreviewGroup g) => g.Group.Id == "tray"))
			{
				WriteImages(m, badImages);
			}
			if (source2.Any((PreviewGroup g) => g.Group.Id == "newpc"))
			{
				WriteLibrary(m);
			}
			List<PreviewItem> items = (from i in source2.SelectMany((PreviewGroup g) => g.Items)
				where i.State == PreviewItemState.Change
				select i).ToList();
			bool value = default;
			foreach (PreviewItem item in items.Where((PreviewItem i) =>
			{
				string key = i.Key;
				return (key == "ui.start_with_windows" || key == "autoupd.enabled") ? true : false;
			}).ToList())
			{
				bool arg = (item.New is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) & value;
				bool flag;
				try
				{
					flag = ApplyExternal == null || ApplyExternal(item.Key, arg);
				}
				catch (Exception ex)
				{
					Diag.Silent("SettingsFile.external " + item.Key, ex);
					flag = false;
				}
				if (!flag)
				{
					items.Remove(item);
					res.NotApplied.Add(item.Key);
				}
			}
			Dictionary<string, string> fullIcons = new Dictionary<string, string>(StringComparer.Ordinal);
			long now = Clock();
			string text = Prefs.Get<string>("ui.language");
			Prefs.Mutate((PrefsDoc doc) =>
			{
				List<string> list = new List<string>();
				foreach (PreviewItem item2 in items)
				{
					PrefDef prefDef = PrefCatalog.Find(item2.Key);
					JsonNode jsonNode = item2.New?.DeepClone();
					if (jsonNode != null && item2.Key.StartsWith("tray.icon", StringComparison.Ordinal))
					{
						string text3 = SettingsFileFormat.ImageOf((string?)jsonNode);
						if (text3.Length > 0 && !badImages.Contains(text3))
						{
							fullIcons[item2.Key] = (string?)jsonNode;
						}
						jsonNode = Strip(item2.Key, jsonNode);
						if (text3.Length > 0 && badImages.Contains(text3))
						{
							fullIcons[item2.Key] = (string?)jsonNode;
						}
					}
					if (!prefDef.Accepts(jsonNode))
					{
						res.NotApplied.Add(item2.Key);
					}
					else
					{
						doc.Items.TryGetValue(item2.Key, out var value2);
						doc.Items[item2.Key] = new PrefItem
						{
							V = jsonNode,
							T = Math.Max(now, (value2?.T ?? 0) + 1),
							Rev = (value2?.Rev ?? 0),
							Dirty = (prefDef.Scope == PrefScope.Sync)
						};
						list.Add(item2.Key);
					}
				}
				res.Applied = list.Count;
				return list;
			});
			if (fullIcons.Count > 0)
			{
				try
				{
					ApplyTrayIcons?.Invoke(fullIcons);
				}
				catch (Exception ex2)
				{
					Diag.Silent("SettingsFile.trayIcons", ex2);
				}
			}
			string text2 = Prefs.Get<string>("ui.language");
			if (text2 != null && text2 != text)
			{
				res.LanguageChangedTo = text2;
			}
			res.Ok = true;
			LastApplyLocal = DateTime.Now;
			LastApplyLabel = label ?? "";
			return res;
		}
	}

	private void WriteImages(SettingsFileModel m, HashSet<string> bad)
	{
		if (!(m.Groups["tray"]?["images"] is JsonObject jsonObject) || string.IsNullOrEmpty(TrayImageDir))
		{
			return;
		}
		foreach (KeyValuePair<string, JsonNode> item in jsonObject)
		{
			try
			{
				if (!SafeImage.IsMatch(item.Key) || !(item.Value is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value))
				{
					bad.Add(item.Key);
					continue;
				}
				byte[] array = Convert.FromBase64String(value);
				if (array.Length == 0 || array.Length > 1048576)
				{
					bad.Add(item.Key);
					continue;
				}
				if (NormalizeImage != null)
				{
					array = NormalizeImage(array);
				}
				else
				{
					array = (IsPng(array) ? array : null);
				}
				if (array == null)
				{
					bad.Add(item.Key);
					continue;
				}
				Directory.CreateDirectory(TrayImageDir);
				File.WriteAllBytes(Path.Combine(TrayImageDir, item.Key), array);
			}
			catch (Exception ex)
			{
				Diag.Silent("SettingsFile.writeImage", ex);
				bad.Add(item.Key);
			}
		}
	}

	private static bool IsPng(byte[] d)
	{
		if (d.Length > 8 && d[0] == 137 && d[1] == 80 && d[2] == 78)
		{
			return d[3] == 71;
		}
		return false;
	}

	private void WriteLibrary(SettingsFileModel m)
	{
		if (!(m.Groups["newpc"]?["library"] is JsonObject jsonObject) || string.IsNullOrEmpty(LibraryDir))
		{
			return;
		}
		foreach (KeyValuePair<string, JsonNode> item in jsonObject)
		{
			try
			{
				if (!SafeLibrary.IsMatch(item.Key) || !(item.Value is JsonObject jsonObject2))
				{
					continue;
				}
				string text = jsonObject2.ToJsonString(new JsonSerializerOptions
				{
					WriteIndented = true,
					Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
				});
				if (ProfileFormat.Parse(text).Status != ProfileOpenStatus.Rejected)
				{
					string path = Path.Combine(LibraryDir, item.Key);
					if (!File.Exists(path))
					{
						Directory.CreateDirectory(LibraryDir);
						File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("SettingsFile.writeLibrary", ex);
			}
		}
	}

	public string Backup()
	{
		try
		{
			if (string.IsNullOrEmpty(BackupDir))
			{
				return null;
			}
			Directory.CreateDirectory(BackupDir);
			string text = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
			string text2 = Path.Combine(BackupDir, "before-" + text + ".qa98settings");
			int num = 2;
			while (File.Exists(text2))
			{
				text2 = Path.Combine(BackupDir, "before-" + text + "-" + num.ToString(CultureInfo.InvariantCulture) + ".qa98settings");
				num++;
			}
			if (Write(text2, Capture(L("Bản sao lưu tự động", "Automatic backup"))).HasValue)
			{
				return null;
			}
			foreach (string item in Backups().Skip(10))
			{
				try
				{
					File.Delete(item);
				}
				catch (Exception ex)
				{
					Diag.Silent("SettingsFile.rotate", ex);
				}
			}
			return text2;
		}
		catch (Exception ex2)
		{
			Diag.Silent("SettingsFile.backup", ex2);
			return null;
		}
	}

	public List<string> Backups()
	{
		try
		{
			return Directory.Exists(BackupDir) ? (from f in (from f in new DirectoryInfo(BackupDir).GetFiles("before-*.qa98settings")
					orderby f.LastWriteTimeUtc descending
					select f).ThenByDescending((FileInfo f) => f.Name, StringComparer.Ordinal)
				select f.FullName).ToList() : new List<string>();
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.backups", ex);
			return new List<string>();
		}
	}

	public ApplyResult Undo(string backupPath = null)
	{
		if (backupPath == null)
		{
			backupPath = Backups().FirstOrDefault();
		}
		SettingsFileOpen settingsFileOpen = ((backupPath == null) ? null : Open(backupPath));
		if (settingsFileOpen?.Model == null)
		{
			return new ApplyResult
			{
				ErrorVi = "Không có bản sao lưu dùng được.",
				ErrorEn = "No usable backup."
			};
		}
		return Apply(settingsFileOpen.Model, SettingsGroups.Groups.Select((SettingsGroup g) => g.Id), SettingsSource.Backup, L("Hoàn tác", "Undo"));
	}

	public ApplyResult ResetDefaults(IEnumerable<string> groups)
	{
		return Apply(new SettingsFileModel
		{
			Device = Machine
		}, groups, SettingsSource.Defaults, L("Mặc định", "Defaults"));
	}

	public SeedOutcome ApplySeed(string path, bool force = false)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return SeedOutcome.None;
			}
			SettingsFileOpen settingsFileOpen = Open(path);
			if (settingsFileOpen.Model == null)
			{
				Diag.Log("SettingsFile", "Warn", "Tệp mồi hỏng / sai phiên bản: " + settingsFileOpen.ReasonVi);
				LastSeed = SeedOutcome.Error;
				LastSeedErrorVi = settingsFileOpen.ReasonVi;
				LastSeedErrorEn = settingsFileOpen.ReasonEn;
				return SeedOutcome.Error;
			}
			if (!force && settingsFileOpen.Model.Sha256 == Prefs.Get("settingsfile.seed_hash", ""))
			{
				return SeedOutcome.None;
			}
			SettingsPreview pv = Preview(settingsFileOpen.Model, SettingsSource.Seed);
			IEnumerable<string> groups = from g in pv.Groups
				where !g.Damaged && (g.Group.Id != "machine" || pv.SameMachine)
				select g.Group.Id;
			ApplyResult applyResult = Apply(settingsFileOpen.Model, groups, SettingsSource.Seed, settingsFileOpen.Model.Label);
			if (!applyResult.Ok)
			{
				LastSeed = SeedOutcome.Error;
				LastSeedErrorVi = applyResult.ErrorVi;
				LastSeedErrorEn = applyResult.ErrorEn;
				return SeedOutcome.Error;
			}
			Prefs.Set("settingsfile.seed_hash", settingsFileOpen.Model.Sha256);
			Prefs.Flush();
			LastSeed = SeedOutcome.Applied;
			return SeedOutcome.Applied;
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.seed", ex);
			LastSeed = SeedOutcome.Error;
			LastSeedErrorVi = ex.Message;
			LastSeedErrorEn = ex.Message;
			return SeedOutcome.Error;
		}
	}

	public (string Vi, string En)? EnableAutoSave(string path)
	{
		(string, string)? result = WriteAuto(path);
		if (result.HasValue)
		{
			return result;
		}
		Prefs.Set("settingsfile.path", path);
		Prefs.Set("settingsfile.autosave", value: true);
		_autoFails = 0;
		Note("", "");
		return null;
	}

	public void DisableAutoSave()
	{
		Prefs.Set("settingsfile.autosave", value: false);
		_autoTimer?.Change(-1, -1);
	}

	public void StartAutoSave(int delayMs = 5000)
	{
		if (_autoTimer != null)
		{
			return;
		}
		_autoTimer = new Timer((object? _) =>
		{
			AutoSaveTick();
		}, null, -1, -1);
		Prefs.Changed += (string k) =>
		{
			if (!_disposed && !k.StartsWith("settingsfile.", StringComparison.Ordinal) && SettingsGroups.InFile(k) && AutoSaveOn)
			{
				_autoTimer.Change(delayMs, -1);
			}
		};
	}

	public void AutoSaveTick()
	{
		if (AutoSaveOn)
		{
			if (!WriteAuto(AutoSavePath).HasValue)
			{
				_autoFails = 0;
				LastAutoSaveLocal = DateTime.Now;
				Note("", "");
			}
			else if (++_autoFails < 3)
			{
				_autoTimer?.Change(5000, -1);
			}
			else
			{
				Prefs.Set("settingsfile.autosave", value: false);
				_autoFails = 0;
				Note("Đã tắt tự lưu vào tệp: 3 lần liền không ghi được tệp (ổ USB đã rút?).", "Auto-save to file turned off: the file could not be written 3 times in a row (USB drive removed?).");
			}
		}
	}

	private (string Vi, string En)? WriteAuto(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return ("Chưa chọn tệp.", "No file chosen.");
		}
		SettingsFileModel settingsFileModel = Capture();
		(string, string)? result = Write(path, settingsFileModel);
		if (!result.HasValue && SeedPath != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(SeedPath), StringComparison.OrdinalIgnoreCase))
		{
			Prefs.Set("settingsfile.seed_hash", settingsFileModel.Sha256);
		}
		return result;
	}

	private void Note(string vi, string en)
	{
		AutoSaveNoteVi = vi;
		AutoSaveNoteEn = en;
		try
		{
			AutoSaveChanged?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.note", ex);
		}
	}

	private static IDictionary<string, string> SafeCall(Func<IDictionary<string, string>> f)
	{
		try
		{
			return f?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.trayIcons", ex);
			return null;
		}
	}

	public void Dispose()
	{
		_disposed = true;
		_autoTimer?.Dispose();
	}
}
