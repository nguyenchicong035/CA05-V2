using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareFeedbackLogic
{
	public const string Success = "SUCCESS";

	public const string Unverified = "NOT_DETECTED";

	public const string Cancelled = "CANCELLED";

	public const string DownloadFailed = "DOWNLOAD_FAILED";

	public const string HashMismatch = "HASH_MISMATCH";

	public const string SignatureInvalid = "SIGNATURE_INVALID";

	public const string InstallFailed = "FAILED";

	public const string AlreadyInstalled = "ALREADY_INSTALLED";

	public static readonly IReadOnlyList<string> AllowedResults = new string[7] { "SUCCESS", "NOT_DETECTED", "CANCELLED", "DOWNLOAD_FAILED", "HASH_MISMATCH", "SIGNATURE_INVALID", "FAILED" };

	private static readonly Regex ErrorCodeRe = new Regex("^[A-Za-z0-9_.:\\-]{1,48}$", RegexOptions.CultureInvariant);

	private static readonly Regex ClientVersionRe = new Regex("^\\d{1,4}(\\.\\d{1,5}){0,3}$", RegexOptions.CultureInvariant);

	public const int MaxSlug = 100;

	public const int MaxVersion = 64;

	public const int MaxErrorCode = 64;

	public static string MapResult(bool done, bool failed, bool resultOk, int? exitCode, SoftwareInstallError? directError)
	{
		if (done)
		{
			if (!resultOk)
			{
				return "NOT_DETECTED";
			}
			if (!HubWorkLogic.AlreadyPresentExit(exitCode))
			{
				return "SUCCESS";
			}
			return "ALREADY_INSTALLED";
		}
		if (!failed)
		{
			return null;
		}
		bool flag = HubListLogic.IsCancelExit(exitCode);
		bool flag2;
		if (!flag)
		{
			if (directError.HasValue)
			{
				SoftwareInstallError valueOrDefault = directError.GetValueOrDefault();
				if ((uint)(valueOrDefault - 14) <= 1u)
				{
					flag2 = true;
					goto IL_004d;
				}
			}
			flag2 = false;
			goto IL_004d;
		}
		goto IL_004f;
		IL_004d:
		flag = flag2;
		goto IL_004f;
		IL_004f:
		if (flag)
		{
			return "CANCELLED";
		}
		switch (directError)
		{
		case SoftwareInstallError.SizeMismatch:
		case SoftwareInstallError.HashMismatch:
			return "HASH_MISMATCH";
		case SoftwareInstallError.BadSignature:
		case SoftwareInstallError.SignerMismatch:
		case SoftwareInstallError.Unsigned:
		case SoftwareInstallError.CertRevoked:
			return "SIGNATURE_INVALID";
		case SoftwareInstallError.NoInternet:
		case SoftwareInstallError.SourceUnavailable:
		case SoftwareInstallError.HostNotAllowed:
		case SoftwareInstallError.NotAnInstaller:
		case SoftwareInstallError.DownloadTimedOut:
			return "DOWNLOAD_FAILED";
		default:
			return "FAILED";
		}
	}

	public static string ErrorCode(int? exitCode, SoftwareInstallError? directError)
	{
		if (exitCode.HasValue)
		{
			return exitCode.GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
		}
		if (directError.HasValue)
		{
			SoftwareInstallError valueOrDefault = directError.GetValueOrDefault();
			if (valueOrDefault != SoftwareInstallError.None)
			{
				return valueOrDefault.ToString();
			}
		}
		return "";
	}

	public static Dictionary<string, object> BuildPayload(string packageSlug, string version, string result, string errorCode, string clientVersion, string osBuild)
	{
		string text = (errorCode ?? "").Trim();
		string text2 = (clientVersion ?? "").Trim();
		int result2;
		return new Dictionary<string, object>
		{
			["package_slug"] = Cut(packageSlug, 100),
			["version"] = Cut(version, 64),
			["result"] = result ?? "",
			["error_code"] = ((result == "SUCCESS" || !ErrorCodeRe.IsMatch(text)) ? null : text),
			["client_version"] = (ClientVersionRe.IsMatch(text2) ? text2 : null),
			["os_build"] = (int.TryParse((osBuild ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out result2) ? new int?(result2) : ((int?)null))
		};
	}

	public static bool TryReport(string telemetryConsent, bool isUninstall, string packageSlug, string version, bool done, bool failed, bool resultOk, int? exitCode, SoftwareInstallError? directError, string clientVersion, string osBuild, Action<IReadOnlyDictionary<string, object>> send)
	{
		if (((telemetryConsent != "1") | isUninstall) || send == null)
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(packageSlug))
		{
			return false;
		}
		string text = MapResult(done, failed, resultOk, exitCode, directError);
		if (text == null || !((IList<string>)AllowedResults).Contains(text))
		{
			return false;
		}
		send(BuildPayload(packageSlug.Trim(), version, text, ErrorCode(exitCode, directError), clientVersion, osBuild));
		return true;
	}

	private static string Cut(string s, int max)
	{
		s = (s ?? "").Trim();
		if (s.Length <= max)
		{
			return s;
		}
		return s.Substring(0, max);
	}
}
