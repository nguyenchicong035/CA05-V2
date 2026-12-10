using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.AiSearch;

public sealed class AiResult
{
	public IReadOnlyList<string> Hits { get; }

	public IReadOnlyDictionary<string, float> Scores { get; }

	public AiResult(IReadOnlyList<string> hits, IReadOnlyDictionary<string, float> scores)
	{
		Hits = hits ?? Array.Empty<string>();
		Scores = scores ?? new Dictionary<string, float>();
	}
}
