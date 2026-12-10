namespace SysInfoWpf.Services;

internal sealed class TrayMetricValue
{
	public string Short = "--";

	public string Prefix = "";

	public double Raw = double.NaN;

	public float Frac = -1f;

	public string Tip = "";

	public int Level = -1;

	public TrayMetric Metric;

	public static TrayMetricValue Missing(TrayMetric m)
	{
		return new TrayMetricValue
		{
			Short = "--",
			Tip = TrayMetricReader.Label(m) + ": " + LanguageManager.T("tray.na"),
			Level = -1,
			Metric = m
		};
	}
}
