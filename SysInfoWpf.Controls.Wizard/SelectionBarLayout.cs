namespace SysInfoWpf.Controls.Wizard;

public static class SelectionBarLayout
{
	public const double InfoMin = 220.0;

	public static bool Stack(double width, double leftWidth, double rightWidth)
	{
		if (leftWidth > 0.0)
		{
			return leftWidth + rightWidth + 220.0 > width;
		}
		return false;
	}
}
