using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class BloatwareNames
{
	private static readonly Dictionary<string, string> Friendly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["Microsoft.549981C3F5F10"] = "Microsoft Cortana (Trợ lý ảo cũ)",
		["MicrosoftCorporationII.QuickAssist"] = "Quick Assist (Hỗ trợ nhanh)",
		["MicrosoftCorporationII.MicrosoftFamily"] = "Microsoft Family Safety",
		["Clipchamp.Clipchamp"] = "Microsoft Clipchamp (Chỉnh sửa video)",
		["Microsoft.BingNews"] = "Microsoft News (Tin tức Bing)",
		["Microsoft.BingWeather"] = "MSN Weather (Thời tiết Bing)",
		["Microsoft.BingFinance"] = "MSN Money (Tài chính Bing)",
		["Microsoft.BingSports"] = "MSN Sports (Thể thao Bing)",
		["Microsoft.BingTravel"] = "MSN Travel (Du lịch Bing)",
		["Microsoft.BingSearch"] = "Microsoft Bing",
		["Microsoft.GetHelp"] = "Microsoft Get Help",
		["Microsoft.Getstarted"] = "Microsoft Tips (Mẹo Windows)",
		["Microsoft.MicrosoftSolitaireCollection"] = "Microsoft Solitaire Collection (Game bài)",
		["Microsoft.MixedReality.Portal"] = "Mixed Reality Portal (Thực tế ảo)",
		["Microsoft.Microsoft3DViewer"] = "3D Viewer",
		["Microsoft.Print3D"] = "Print 3D",
		["Microsoft.People"] = "Microsoft People (Danh bạ)",
		["Microsoft.SkypeApp"] = "Skype",
		["Microsoft.WindowsFeedbackHub"] = "Feedback Hub (Trung tâm phản hồi)",
		["Microsoft.WindowsCommunicationsApps"] = "Mail and Calendar (Thư & Lịch cũ)",
		["Microsoft.YourPhone"] = "Phone Link (Liên kết điện thoại)",
		["Microsoft.ZuneMusic"] = "Windows Media Player / Groove Music",
		["Microsoft.ZuneVideo"] = "Movies & TV (Phim & TV)",
		["Microsoft.Copilot"] = "Microsoft Copilot (AI)",
		["Microsoft.Windows.Ai.Copilot.Provider"] = "Microsoft Copilot (AI)",
		["Microsoft.OutlookForWindows"] = "Outlook (New)",
		["Microsoft.PowerAutomateDesktop"] = "Power Automate",
		["Microsoft.Todos"] = "Microsoft To Do",
		["Microsoft.MicrosoftOfficeHub"] = "Microsoft 365 Copilot (Office Hub)",
		["Microsoft.Office.OneNote"] = "OneNote for Windows 10",
		["Microsoft.Whiteboard"] = "Microsoft Whiteboard",
		["Microsoft.Windows.DevHome"] = "Dev Home",
		["Microsoft.WindowsMaps"] = "Windows Maps (Bản đồ)",
		["Microsoft.WindowsAlarms"] = "Alarms & Clock (Đồng hồ)",
		["Microsoft.WindowsSoundRecorder"] = "Sound Recorder (Ghi âm)",
		["Microsoft.WindowsCamera"] = "Camera",
		["Microsoft.MicrosoftStickyNotes"] = "Sticky Notes",
		["Microsoft.Paint"] = "Paint",
		["Microsoft.GamingApp"] = "Xbox",
		["Microsoft.XboxApp"] = "Xbox Console Companion",
		["Microsoft.XboxGamingOverlay"] = "Xbox Game Bar",
		["Microsoft.XboxGameOverlay"] = "Xbox Game Bar Plugin",
		["Microsoft.XboxGameCallableUI"] = "Xbox Game UI",
		["Microsoft.XboxSpeechToTextOverlay"] = "Xbox Game Speech Window",
		["Microsoft.XboxIdentityProvider"] = "Xbox Identity Provider",
		["Microsoft.Xbox.TCUI"] = "Xbox TCUI",
		["MSTeams"] = "Microsoft Teams",
		["MicrosoftTeams"] = "Microsoft Teams (cá nhân)",
		["Microsoft.MicrosoftJournal"] = "Microsoft Journal",
		["Microsoft.Windows.Photos"] = "Microsoft Photos (Ảnh)",
		["Microsoft.ScreenSketch"] = "Snipping Tool",
		["Microsoft.Edge.GameAssist"] = "Edge Game Assist",
		["Microsoft.WidgetsPlatformRuntime"] = "Windows Widgets Platform",
		["MicrosoftWindows.Client.WebExperience"] = "Windows Widgets (Tiện ích)",
		["MicrosoftWindows.CrossDevice"] = "Cross Device Experience Host",
		["Microsoft.ApplicationCompatibilityEnhancements"] = "Application Compatibility Enhancements",
		["Microsoft.StorePurchaseApp"] = "Store Experience Host",
		["SpotifyAB.SpotifyMusic"] = "Spotify",
		["Disney.37853FC22B2CE"] = "Disney+",
		["AmazonVideo.PrimeVideo"] = "Amazon Prime Video",
		["BytedancePte.Ltd.TikTok"] = "TikTok",
		["Facebook.InstagramBeta"] = "Instagram",
		["4DF9E0F8.Netflix"] = "Netflix",
		["king.com.CandyCrushSaga"] = "Candy Crush Saga",
		["king.com.CandyCrushSodaSaga"] = "Candy Crush Soda Saga"
	};

	public static string FromMap(string identityName)
	{
		if (string.IsNullOrWhiteSpace(identityName) || !Friendly.TryGetValue(identityName.Trim(), out var value))
		{
			return null;
		}
		return value;
	}

	public static string IdentityFromFullName(string fullName)
	{
		string text = (fullName ?? "").Trim();
		int num = text.IndexOf('_');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	public static bool IsUsableManifestName(string name, string identityName)
	{
		string text = (name ?? "").Trim();
		if (text.Length == 0 || text.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("@{", StringComparison.Ordinal))
		{
			return false;
		}
		if (string.Equals(text, (identityName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return true;
	}

	public static IReadOnlyList<string> ResourceUriCandidates(string value, string identityName)
	{
		List<string> list = new List<string>();
		string text = (value ?? "").Trim();
		if (!text.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(identityName))
		{
			return list;
		}
		string text2 = text.Substring("ms-resource:".Length);
		if (text2.StartsWith("//", StringComparison.Ordinal))
		{
			list.Add("ms-resource:" + text2);
			return list;
		}
		string text3 = text2.TrimStart('/');
		if (text3.Length == 0)
		{
			return list;
		}
		if (text3.IndexOf('/') < 0)
		{
			list.Add("ms-resource://" + identityName + "/Resources/" + text3);
			list.Add("ms-resource://" + identityName + "/" + text3);
		}
		else
		{
			list.Add("ms-resource://" + identityName + "/" + text3);
			list.Add("ms-resource://" + identityName + "/Resources/" + text3);
		}
		return list;
	}

	public static string Prettify(string identityName)
	{
		string text = (identityName ?? "").Trim();
		if (text.Length == 0)
		{
			return text;
		}
		int num = text.LastIndexOf('.');
		string text2 = ((num >= 0 && num < text.Length - 1) ? text.Substring(num + 1) : text);
		if (text2.Length < 3 || text2.Count(char.IsDigit) * 2 >= text2.Length)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text2.Length + 8);
		for (int i = 0; i < text2.Length; i++)
		{
			char c = text2[i];
			if (i > 0 && char.IsUpper(c) && (char.IsLower(text2[i - 1]) || (i + 1 < text2.Length && char.IsLower(text2[i + 1]) && char.IsUpper(text2[i - 1]))))
			{
				stringBuilder.Append(' ');
			}
			stringBuilder.Append(c);
		}
		return stringBuilder.ToString();
	}

	public static bool IsAmbiguousCopilotName(string manifestName, string identityName)
	{
		if (string.Equals((manifestName ?? "").Trim(), "Copilot", StringComparison.OrdinalIgnoreCase) && !string.Equals(identityName, "Microsoft.Copilot", StringComparison.OrdinalIgnoreCase))
		{
			return !string.Equals(identityName, "Microsoft.Windows.Ai.Copilot.Provider", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string Choose(string manifestName, string identityName)
	{
		if (IsAmbiguousCopilotName(manifestName, identityName))
		{
			string text = FromMap(identityName);
			if (text != null)
			{
				return text;
			}
		}
		if (IsUsableManifestName(manifestName, identityName))
		{
			return manifestName.Trim();
		}
		return FromMap(identityName) ?? Prettify(identityName);
	}

	public static string DisplayVersion(string version)
	{
		string text = (version ?? "").Trim();
		if (text.Length == 0)
		{
			return "—";
		}
		if (text.All((char c) => c == '0' || c == '.'))
		{
			return "—";
		}
		return text;
	}
}
