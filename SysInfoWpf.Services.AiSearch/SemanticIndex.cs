using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AiSearch;

public sealed class SemanticIndex
{
	public string ModelId = "";

	public string SourceId = "";

	public string SourceVersion = "";

	public int Dim;

	public readonly Dictionary<string, (ulong Hash, float[] Vec)> Items = new Dictionary<string, (ulong, float[])>(StringComparer.Ordinal);

	public IEnumerable<KeyValuePair<string, float[]>> Vectors => Items.Select((KeyValuePair<string, (ulong Hash, float[] Vec)> kv) => new KeyValuePair<string, float[]>(kv.Key, kv.Value.Vec));
}
