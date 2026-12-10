using System;
using System.Security.Cryptography;
using System.Text;

namespace SysInfoWpf.Services.AutoUpdate;

public static class HubPolicyPref
{
	public const string Family = "hub.policy.";

	private const int MaxKey = 64;

	public static string Key(string policyKey)
	{
		if (string.IsNullOrWhiteSpace(policyKey))
		{
			return "";
		}
		string text = policyKey.Trim();
		StringBuilder stringBuilder = new StringBuilder("hub.policy.");
		string text2 = text.ToLowerInvariant();
		foreach (char c in text2)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			bool flag;
			switch (c)
			{
			case '.':
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			stringBuilder2.Append(flag ? c : '_');
		}
		if (stringBuilder.Length <= 64)
		{
			return stringBuilder.ToString();
		}
		string text3 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Substring(0, 8).ToLowerInvariant();
		return stringBuilder.ToString(0, 55) + "_" + text3;
	}

	public static string ToText(AppPolicy p)
	{
		return p switch
		{
			AppPolicy.Auto => "auto", 
			AppPolicy.Ask => "notify", 
			_ => "hold", 
		};
	}

	public static AppPolicy? FromText(string s)
	{
		return s switch
		{
			"auto" => (AppPolicy?)AppPolicy.Auto, 
			"notify" => AppPolicy.Ask, 
			"hold" => AppPolicy.Never, 
			_ => null, 
		};
	}
}
