using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services;

public static class VersionPolicyStore
{
	private static readonly object Gate = new object();

	private static VpState _state;

	private static byte[] _key;

	private const string RegPath = "Software\\HNQA\\LapCheck";

	public static event Action Changed;

	private static string[] Files()
	{
		List<string> list = new List<string>();
		try
		{
			string text = SecureDirs.Ensure("trust");
			if (text != null)
			{
				list.Add(Path.Combine(text, "vp.dat"));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("VersionPolicyStore.Catch", ex);
		}
		try
		{
			list.Add(Path.Combine(AppPaths.Local, "vp.dat"));
		}
		catch (Exception ex2)
		{
			Diag.Silent("VersionPolicyStore.Catch", ex2);
		}
		return list.ToArray();
	}

	private static long BuildFloor()
	{
		return BuildStamp.FloorUnix;
	}

	private static byte[] Key()
	{
		if (_key != null)
		{
			return _key;
		}
		string text = "";
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
			text = (registryKey?.GetValue("MachineGuid") as string) ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("VP.Key", ex);
		}
		using (SHA256 sHA = SHA256.Create())
		{
			_key = sHA.ComputeHash(Encoding.UTF8.GetBytes("HNQA-VP|" + text + "|2026"));
		}
		return _key;
	}

	private static VpState Load()
	{
		if (_state != null)
		{
			return _state;
		}
		List<VpState> list = new List<VpState>();
		string[] array = Files();
		foreach (string path in array)
		{
			try
			{
				if (File.Exists(path))
				{
					list.Add(VersionPolicy.Deserialize(Key(), File.ReadAllText(path), "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----", 0L));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("VP.Read", ex);
			}
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\HNQA\\LapCheck");
			if (registryKey?.GetValue("vp") is string raw)
			{
				list.Add(VersionPolicy.Deserialize(Key(), raw, "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----", 0L));
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("VP.ReadReg", ex2);
		}
		VpState vpState = VersionPolicy.Merge(list);
		long firstRun = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		if (vpState.DroppedForeignKey)
		{
			Diag.Log("VersionPolicy", "Warn", "Bỏ chính sách khóa phiên bản ký bằng khóa cũ (khác " + VersionPolicy.KeyFingerprint() + "), đặt lại mốc seq.");
		}
		if (vpState.FirstRun <= 0)
		{
			vpState.FirstRun = firstRun;
		}
		_state = vpState;
		Save();
		return vpState;
	}

	private static void Save()
	{
		VpState state = _state;
		if (state == null)
		{
			return;
		}
		string text = VersionPolicy.Serialize(Key(), state);
		string[] array = Files();
		foreach (string text2 in array)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text2));
				string text3 = text2 + ".tmp";
				File.WriteAllText(text3, text);
				if (File.Exists(text2))
				{
					File.Replace(text3, text2, null);
				}
				else
				{
					File.Move(text3, text2);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("VP.Write", ex);
			}
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\HNQA\\LapCheck");
			registryKey?.SetValue("vp", text, RegistryValueKind.String);
		}
		catch (Exception ex2)
		{
			Diag.Silent("VP.WriteReg", ex2);
		}
	}

	public static VpVerdict Evaluate()
	{
		try
		{
			lock (Gate)
			{
				VpState vpState = Load();
				long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				if (num > vpState.HighWater + 3600)
				{
					vpState.HighWater = num;
					Save();
				}
				return VersionPolicy.Evaluate(vpState, AppTelemetryService.AppVersion(), num);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("VP.Evaluate", ex);
			return VpVerdict.Open;
		}
	}

	public static void OnServerResponse(string json)
	{
		try
		{
			string docB = "";
			string text = "";
			bool flag = false;
			using (JsonDocument jsonDocument = JsonDocument.Parse(json ?? ""))
			{
				JsonElement rootElement = jsonDocument.RootElement;
				if (rootElement.ValueKind != JsonValueKind.Object || (rootElement.TryGetProperty("ok", out var value) && value.ValueKind == JsonValueKind.False))
				{
					return;
				}
				if (rootElement.TryGetProperty("vpolicy", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					flag = true;
					docB = ((value2.TryGetProperty("doc", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
					text = ((value2.TryGetProperty("sig", out var value4) && value4.ValueKind == JsonValueKind.String) ? (value4.GetString() ?? "") : "");
				}
			}
			bool flag3;
			lock (Gate)
			{
				VpState st = Load();
				VpVerdict vpVerdict = VersionPolicy.Evaluate(st, AppTelemetryService.AppVersion(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
				bool flag2 = false;
				if (flag)
				{
					VpAcceptResult vpAcceptResult = VersionPolicy.TryAccept(st, docB, text, out var error, "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----", BuildFloor());
					flag2 = vpAcceptResult == VpAcceptResult.Accepted;
					if (!flag2 && text.Length > 0)
					{
						Diag.Log("VersionPolicy", "Warn", VersionPolicy.Describe(vpAcceptResult, error));
					}
				}
				Save();
				VpVerdict vpVerdict2 = VersionPolicy.Evaluate(st, AppTelemetryService.AppVersion(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
				flag3 = (vpVerdict.Kind != vpVerdict2.Kind) | flag2;
			}
			if (flag3)
			{
				try
				{
					Changed?.Invoke();
					return;
				}
				catch (Exception ex)
				{
					Diag.Silent("VP.Changed", ex);
					return;
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("VP.OnServer", ex2);
		}
	}
}
