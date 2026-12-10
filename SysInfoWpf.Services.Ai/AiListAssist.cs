using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Services.Ai;

internal sealed class AiListAssist<T>
{
	public const int MaxItems = 3000;

	private readonly string _source;

	private readonly Func<T, string> _key;

	private readonly Func<T, string> _text;

	private string _ver = "";

	public AiListAssist(string sourceId, Func<T, string> key, Func<T, string> text)
	{
		_source = sourceId;
		_key = key;
		_text = text;
	}

	public List<T> Apply(IReadOnlyCollection<T> all, IEnumerable<T> candidates, Func<T, bool> textMatch, string query, Action refilter)
	{
		List<T> list = (candidates ?? Enumerable.Empty<T>()).ToList();
		string text = (query ?? "").Trim();
		if (text.Length == 0)
		{
			return list;
		}
		AiResult aiResult = null;
		if (all != null && all.Count > 0 && all.Count <= 3000)
		{
			List<SemanticItem> items = (from x in all
				select new SemanticItem(_key(x) ?? "", _text(x) ?? "") into x
				where x.Key.Length > 0 && x.Texts.Length != 0
				select x).ToList();
			string ver = SemanticIndexFile.Hash(string.Join("\n", items.Select((SemanticItem x) => x.Key + "\t" + x.Text))).ToString("x");
			if (ver != _ver)
			{
				_ver = ver;
				SemanticSearchService.Instance.Register(_source, () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: ver, Items: items));
			}
			aiResult = SemanticSearchService.Instance.Result(_source, text, refilter);
		}
		List<T> list2 = list.Where(textMatch).ToList();
		if (aiResult == null)
		{
			return list2;
		}
		IReadOnlyList<string> hits = aiResult.Hits;
		list2 = SemanticRank.OrderByRelevance(list2, (T _) => 0, _key, aiResult.Scores);
		HashSet<T> have = new HashSet<T>(list2);
		return list2.Concat(from x in list
			where !have.Contains(x) && SemanticRank.AiOrder(hits, _key(x)) != int.MaxValue
			orderby SemanticRank.AiOrder(hits, _key(x))
			select x).ToList();
	}
}
