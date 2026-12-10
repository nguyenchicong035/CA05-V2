using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SecretRedactor
{
	private static readonly Regex ProductKey = new Regex("(?<![A-Za-z0-9])[A-Za-z0-9]{5}(?:-[A-Za-z0-9]{5}){3}-([A-Za-z0-9]{5})(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RecoveryKey = new Regex("(?<!\\d)\\d{6}(?:-\\d{6}){6}-(\\d{6})(?!\\d)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string MaskProductKey(string key)
	{
		if (string.IsNullOrWhiteSpace(key))
		{
			return key ?? "";
		}
		return ProductKey.Replace(key.Trim(), (Match m) => "XXXXX-XXXXX-XXXXX-XXXXX-" + m.Groups[1].Value.ToUpperInvariant());
	}

	public static string Scrub(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return text ?? "";
		}
		string input = ProductKey.Replace(text, (Match m) => "XXXXX-XXXXX-XXXXX-XXXXX-" + m.Groups[1].Value.ToUpperInvariant());
		return RecoveryKey.Replace(input, (Match m) => "******-******-******-******-******-******-******-" + m.Groups[1].Value);
	}
}
