namespace SysInfoWpf.Services.AiSearch;

public readonly struct FeatureHit
{
	public FeatureEntry Entry { get; }

	public double Text { get; }

	public float Cos { get; }

	public double Score { get; }

	public bool AiOnly => Text < 0.45;

	public FeatureHit(FeatureEntry e, double text, float cos, double score)
	{
		Entry = e;
		Text = text;
		Cos = cos;
		Score = score;
	}
}
