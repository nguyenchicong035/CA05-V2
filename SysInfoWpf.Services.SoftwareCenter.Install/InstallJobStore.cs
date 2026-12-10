using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallJobStore
{
	public const int MaxHistory = 200;

	public static readonly TimeSpan HeartbeatStale = TimeSpan.FromSeconds(30L);

	public static readonly TimeSpan ProgressSaveInterval = TimeSpan.FromSeconds(2L);

	private static readonly Regex Sensitive = new Regex("pass|pwd|secret|token|recovery|key", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private const string MutexName = "Local\\CA05.HNQA.InstallJobs";

	public static string DefaultPath => Path.Combine(AppPaths.Local, "install_jobs.json");

	public int Version { get; set; } = 1;

	public DateTime SavedUtc { get; set; }

	public List<InstallJob> Jobs { get; set; } = new List<InstallJob>();

	[JsonIgnore]
	public bool ReadOnly { get; private set; }

	public static bool IsFinished(JobState s)
	{
		if ((uint)(s - 6) <= 3u)
		{
			return true;
		}
		return false;
	}

	public static bool IsRunning(JobState s)
	{
		if ((uint)(s - 1) <= 4u)
		{
			return true;
		}
		return false;
	}

	public InstallJob Find(string id)
	{
		return Jobs.FirstOrDefault((InstallJob j) => j.Id == id);
	}

	public void Upsert(InstallJob j)
	{
		if (j != null)
		{
			if (Sensitive.IsMatch(j.MessageVi) || Sensitive.IsMatch(j.MessageEn))
			{
				j.MessageVi = "";
				j.MessageEn = "";
			}
			int num = Jobs.FindIndex((InstallJob x) => x.Id == j.Id);
			if (num < 0 || Jobs[num].State != j.State)
			{
				j.UpdatedUtc = DateTime.UtcNow;
			}
			if (num >= 0)
			{
				Jobs[num] = j;
			}
			else
			{
				Jobs.Add(j);
			}
			HashSet<InstallJob> hashSet = (from x in Jobs
				where x.Finished
				orderby x.UpdatedUtc descending
				select x).Skip(200).ToHashSet();
			if (hashSet.Count > 0)
			{
				Jobs.RemoveAll(hashSet.Contains);
			}
		}
	}

	public void UpsertKeepTime(InstallJob j)
	{
		if (j != null)
		{
			DateTime updatedUtc = j.UpdatedUtc;
			Upsert(j);
			j.UpdatedUtc = updatedUtc;
		}
	}

	public List<InstallJob> Recover(Func<int, bool> pidAlive, DateTime nowUtc)
	{
		List<InstallJob> list = new List<InstallJob>();
		foreach (InstallJob job in Jobs)
		{
			if ((IsRunning(job.State) || job.State == JobState.Queued) && (job.Pid <= 0 || !pidAlive(job.Pid) || !(nowUtc - job.HeartbeatUtc <= HeartbeatStale)))
			{
				job.Phase = job.State;
				job.State = JobState.Interrupted;
				if (job.HeartbeatUtc != default(DateTime))
				{
					job.UpdatedUtc = ((job.HeartbeatUtc < nowUtc) ? job.HeartbeatUtc : nowUtc);
				}
				list.Add(job);
			}
		}
		return list;
	}

	public static RecoveryAction NextAction(InstallJob j)
	{
		if (j == null || j.State != JobState.Interrupted)
		{
			return RecoveryAction.None;
		}
		JobState phase = j.Phase;
		if ((uint)(phase - 4) > 1u)
		{
			return RecoveryAction.Resume;
		}
		return RecoveryAction.VerifyFirst;
	}

	public static void ConcludeVerify(InstallJob j, bool seenInstalled)
	{
		j.State = (seenInstalled ? JobState.Done : JobState.Failed);
		j.MessageVi = (seenInstalled ? "Đã cài (xác minh lại sau khi app bị tắt giữa chừng)" : "App bị tắt giữa lúc cài; chưa thấy phần mềm trên máy — chọn Cài lại");
		j.MessageEn = (seenInstalled ? "Installed (re-verified after the app was closed mid-install)" : "The app was closed mid-install; the software is not on this PC — choose Reinstall");
	}

	public string ToJson()
	{
		SavedUtc = DateTime.UtcNow;
		return JsonSerializer.Serialize(this, Json);
	}

	public static InstallJobStore FromJson(string json)
	{
		try
		{
			InstallJobStore installJobStore = JsonSerializer.Deserialize<InstallJobStore>(json ?? "", Json);
			if (installJobStore?.Jobs == null || installJobStore.Version != 1)
			{
				return null;
			}
			installJobStore.Jobs.RemoveAll((InstallJob j) => j == null || string.IsNullOrWhiteSpace(j.Id));
			return installJobStore;
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallJobStore.parse", ex);
			return null;
		}
	}

	public static bool IsNewerFormat(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement value;
			int value2;
			return jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("Version", out value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out value2) && value2 > 1;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	public static InstallJobStore Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return new InstallJobStore();
			}
			string json = ReadShared(path);
			InstallJobStore installJobStore = FromJson(json);
			if (installJobStore != null)
			{
				return installJobStore;
			}
			if (IsNewerFormat(json))
			{
				Diag.Log("InstallJobStore", "Warn", "install_jobs.json written by a newer CA05: left untouched, opened read-only");
				return new InstallJobStore
				{
					ReadOnly = true
				};
			}
			try
			{
				File.Move(path, path + ".bad", overwrite: true);
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallJobStore.bad", ex);
			}
			Diag.Log("InstallJobStore", "Warn", "install_jobs.json hong => doi ten .bad, mo trong");
		}
		catch (Exception ex2)
		{
			Diag.Silent("InstallJobStore.load", ex2);
		}
		return new InstallJobStore();
	}

	public void Save(string path)
	{
		if (ReadOnly)
		{
			return;
		}
		string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(text, ToJson());
			File.Move(text, path, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallJobStore.save", ex);
			try
			{
				File.Delete(text);
			}
			catch (Exception)
			{
			}
		}
	}

	private static string ReadShared(string path)
	{
		int num = 0;
		while (true)
		{
			try
			{
				return File.ReadAllText(path);
			}
			catch (IOException) when (num < 4)
			{
				Thread.Sleep(50 * (num + 1));
			}
			num++;
		}
	}

	public static InstallJobStore Update(string path, Action<InstallJobStore> change)
	{
		return Update(path, change, "Local\\CA05.HNQA.InstallJobs", TimeSpan.FromSeconds(5L));
	}

	internal static InstallJobStore Update(string path, Action<InstallJobStore> change, string mutexName, TimeSpan wait)
	{
		using Mutex mutex = new Mutex(initiallyOwned: false, mutexName);
		bool flag;
		try
		{
			flag = mutex.WaitOne(wait);
		}
		catch (AbandonedMutexException)
		{
			flag = true;
		}
		if (!flag)
		{
			Diag.Log("InstallJobStore", "Warn", "install_jobs.json: lock not acquired, update skipped");
			return null;
		}
		try
		{
			InstallJobStore installJobStore;
			try
			{
				installJobStore = ((!File.Exists(path)) ? new InstallJobStore() : FromJson(ReadShared(path)));
			}
			catch (Exception ex2)
			{
				Diag.Silent("InstallJobStore.update-read", ex2);
				return null;
			}
			if (installJobStore == null)
			{
				installJobStore = Load(path);
			}
			if (installJobStore.ReadOnly)
			{
				return null;
			}
			change(installJobStore);
			installJobStore.Save(path);
			return installJobStore;
		}
		finally
		{
			mutex.ReleaseMutex();
		}
	}
}
