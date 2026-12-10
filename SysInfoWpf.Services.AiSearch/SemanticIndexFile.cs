using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.AiSearch;

public static class SemanticIndexFile
{
	private const string Magic = "CA05AIX1";

	private const int Version = 1;

	private const int MaxItems = 200000;

	private const int MaxDim = 4096;

	public static ulong Hash(string text)
	{
		ulong num = 14695981039346656037uL;
		string text2 = text ?? "";
		foreach (char c in text2)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num;
	}

	public static void Write(Stream s, SemanticIndex idx)
	{
		using BinaryWriter binaryWriter = new BinaryWriter(s, Encoding.UTF8, leaveOpen: true);
		binaryWriter.Write(Encoding.ASCII.GetBytes("CA05AIX1"));
		binaryWriter.Write(1);
		binaryWriter.Write(idx.ModelId ?? "");
		binaryWriter.Write(idx.SourceId ?? "");
		binaryWriter.Write(idx.SourceVersion ?? "");
		binaryWriter.Write(idx.Dim);
		binaryWriter.Write(idx.Items.Count);
		foreach (KeyValuePair<string, (ulong, float[])> item2 in idx.Items)
		{
			binaryWriter.Write(item2.Key);
			binaryWriter.Write(item2.Value.Item1);
			float[] item = item2.Value.Item2;
			for (int i = 0; i < idx.Dim; i++)
			{
				binaryWriter.Write((Half)((i < item.Length) ? item[i] : 0f));
			}
		}
	}

	public static SemanticIndex Read(Stream s, string expectModelId = null)
	{
		try
		{
			using BinaryReader binaryReader = new BinaryReader(s, Encoding.UTF8, leaveOpen: true);
			if (Encoding.ASCII.GetString(binaryReader.ReadBytes("CA05AIX1".Length)) != "CA05AIX1")
			{
				return null;
			}
			if (binaryReader.ReadInt32() != 1)
			{
				return null;
			}
			SemanticIndex semanticIndex = new SemanticIndex
			{
				ModelId = binaryReader.ReadString(),
				SourceId = binaryReader.ReadString(),
				SourceVersion = binaryReader.ReadString(),
				Dim = binaryReader.ReadInt32()
			};
			if (expectModelId != null && semanticIndex.ModelId != expectModelId)
			{
				return null;
			}
			int num = binaryReader.ReadInt32();
			if (semanticIndex.Dim <= 0 || semanticIndex.Dim > 4096 || num < 0 || num > 200000)
			{
				return null;
			}
			for (int i = 0; i < num; i++)
			{
				string key = binaryReader.ReadString();
				ulong item = binaryReader.ReadUInt64();
				float[] array = new float[semanticIndex.Dim];
				for (int j = 0; j < semanticIndex.Dim; j++)
				{
					array[j] = (float)binaryReader.ReadHalf();
				}
				semanticIndex.Items[key] = (item, array);
			}
			return semanticIndex;
		}
		catch (EndOfStreamException)
		{
			return null;
		}
		catch (IOException)
		{
			return null;
		}
		catch (FormatException)
		{
			return null;
		}
	}

	public static (SemanticIndex Fresh, List<SemanticItem> ToEmbed) Plan(SemanticIndex old, IEnumerable<SemanticItem> items, string modelId, string sourceId, string sourceVersion, int dim)
	{
		SemanticIndex semanticIndex = new SemanticIndex
		{
			ModelId = modelId,
			SourceId = sourceId,
			SourceVersion = (sourceVersion ?? ""),
			Dim = dim
		};
		List<SemanticItem> list = new List<SemanticItem>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		bool flag = old != null && old.ModelId == modelId && old.Dim == dim;
		foreach (SemanticItem item in items ?? Enumerable.Empty<SemanticItem>())
		{
			if (item != null && item.Key.Length != 0 && !semanticIndex.Items.ContainsKey(item.Key) && !hashSet.Contains(item.Key))
			{
				ulong num = Hash(item.Text);
				if (flag && old.Items.TryGetValue(item.Key, out (ulong, float[]) value) && value.Item1 == num)
				{
					semanticIndex.Items[item.Key] = value;
					continue;
				}
				list.Add(item);
				hashSet.Add(item.Key);
			}
		}
		return (Fresh: semanticIndex, ToEmbed: list);
	}

	public static string FileName(string sourceId)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = sourceId ?? "";
		foreach (char c in text)
		{
			stringBuilder.Append((char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_') ? c : '_');
		}
		return ((stringBuilder.Length == 0) ? "source" : stringBuilder.ToString()) + ".idx";
	}
}
