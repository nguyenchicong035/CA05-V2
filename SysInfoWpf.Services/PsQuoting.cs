using System.Text;

namespace SysInfoWpf.Services;

public static class PsQuoting
{
	public static string Quote(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("'");
		string text = s ?? "";
		foreach (char c in text)
		{
			if (c != '\0')
			{
				if (c == '\'' || c == '‘' || c == '’' || c == '‚' || c == '‛')
				{
					stringBuilder.Append(c);
				}
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.Append('\'').ToString();
	}
}
