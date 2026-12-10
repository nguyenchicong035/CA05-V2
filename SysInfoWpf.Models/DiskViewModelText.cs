using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

internal static class DiskViewModelText
{
	internal static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}
}
