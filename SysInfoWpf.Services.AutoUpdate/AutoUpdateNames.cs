namespace SysInfoWpf.Services.AutoUpdate;

public static class AutoUpdateNames
{
	public static string Pick(bool english, string vi, string en, string legacy)
	{
		string text = (english ? en : vi);
		string text2 = (english ? vi : en);
		string text3;
		if (string.IsNullOrEmpty(text))
		{
			if (!string.IsNullOrEmpty(text2))
			{
				return text2;
			}
			text3 = legacy;
			if (text3 == null)
			{
				return "";
			}
		}
		else
		{
			text3 = text;
		}
		return text3;
	}
}
