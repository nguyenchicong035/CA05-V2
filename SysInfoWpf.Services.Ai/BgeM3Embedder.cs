using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Services.Ai;

public sealed class BgeM3Embedder : IDisposable
{
	public const int Dim = 1024;

	public const int Bos = 0;

	public const int Pad = 1;

	public const int Eos = 2;

	public const int Unk = 3;

	public const int ItemMaxTokens = 128;

	public const int QueryMaxTokens = 64;

	private readonly InferenceSession _session;

	private readonly SentencePieceTokenizer _tok;

	private readonly object _runGate = new object();

	public BgeM3Embedder(string modelDir, int threads = 0)
	{
		using (FileStream modelStream = File.OpenRead(Path.Combine(modelDir, "sentencepiece.bpe.model")))
		{
			_tok = SentencePieceTokenizer.Create(modelStream, addBeginningOfSentence: false);
		}
		SessionOptions sessionOptions = new SessionOptions
		{
			GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
			ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
		};
		sessionOptions.IntraOpNumThreads = ((threads > 0) ? threads : Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1)));
		sessionOptions.InterOpNumThreads = 1;
		sessionOptions.EnableCpuMemArena = false;
		sessionOptions.EnableMemoryPattern = false;
		sessionOptions.AddSessionConfigEntry("session.disable_prepacking", "1");
		try
		{
			_session = new InferenceSession(Path.Combine(modelDir, "model_int8.onnx"), sessionOptions);
		}
		finally
		{
			sessionOptions.Dispose();
		}
	}

	public long[] Tokenize(string text, int maxTokens)
	{
		maxTokens = Math.Max(3, maxTokens);
		List<long> list = new List<long>(maxTokens) { 0L };
		if (!string.IsNullOrWhiteSpace(text))
		{
			string normalizedText;
			int charsConsumed;
			foreach (int item in _tok.EncodeToIds(text, maxTokens - 2, out normalizedText, out charsConsumed))
			{
				list.Add((item == 0) ? 3 : (item + 1));
				if (list.Count >= maxTokens - 1)
				{
					break;
				}
			}
		}
		list.Add(2L);
		return list.ToArray();
	}

	public float[][] Embed(IReadOnlyList<string> texts, int maxTokens, CancellationToken ct = default(CancellationToken), Action<int> progress = null, int batch = 8)
	{
		float[][] array = new float[texts.Count][];
		long[][] toks = texts.Select((string t) => Tokenize(t, maxTokens)).ToArray();
		int[] array2 = (from i in Enumerable.Range(0, texts.Count)
			orderby toks[i].Length
			select i).ToArray();
		int num = 0;
		for (int num2 = 0; num2 < array2.Length; num2 += batch)
		{
			ct.ThrowIfCancellationRequested();
			int[] array3 = array2.Skip(num2).Take(batch).ToArray();
			int num3 = array3.Length;
			int num4 = array3.Max((int i) => toks[i].Length);
			DenseTensor<long> denseTensor = new DenseTensor<long>(new int[2] { num3, num4 });
			DenseTensor<long> denseTensor2 = new DenseTensor<long>(new int[2] { num3, num4 });
			for (int num5 = 0; num5 < num3; num5++)
			{
				long[] array4 = toks[array3[num5]];
				for (int num6 = 0; num6 < num4; num6++)
				{
					denseTensor[new int[2] { num5, num6 }] = ((num6 < array4.Length) ? array4[num6] : 1);
					denseTensor2[new int[2] { num5, num6 }] = ((num6 < array4.Length) ? 1 : 0);
				}
			}
			List<NamedOnnxValue> inputs = new List<NamedOnnxValue>
			{
				NamedOnnxValue.CreateFromTensor("input_ids", denseTensor),
				NamedOnnxValue.CreateFromTensor("attention_mask", denseTensor2)
			};
			lock (_runGate)
			{
				using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> source = _session.Run(inputs, new string[1] { "last_hidden_state" });
				Tensor<float> tensor = source.First().AsTensor<float>();
				for (int num7 = 0; num7 < num3; num7++)
				{
					float[] array5 = new float[1024];
					for (int num8 = 0; num8 < 1024; num8++)
					{
						array5[num8] = tensor[new int[3] { num7, 0, num8 }];
					}
					array[array3[num7]] = SemanticRank.Normalize(array5);
				}
			}
			num += num3;
			progress?.Invoke(num);
		}
		return array;
	}

	public float[] EmbedOne(string text, int maxTokens = 64)
	{
		return Embed(new string[1] { text }, maxTokens)[0];
	}

	public void Dispose()
	{
		_session.Dispose();
	}
}
