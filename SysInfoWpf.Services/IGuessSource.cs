namespace SysInfoWpf.Services;

public interface IGuessSource
{
	bool IsEstimateOnly { get; }

	GuessDetail BuildGuessDetail();
}
