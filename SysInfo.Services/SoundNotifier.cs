using System;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services;

namespace SysInfo.Services;

public static class SoundNotifier
{
	private const int SampleRate = 44100;

	private const short BitsPerSample = 16;

	private const short Channels = 1;

	private static readonly double[] NoteFrequencies = new double[4] { 523.25, 659.25, 783.99, 1046.5 };

	private const double NoteSpacingSec = 0.18;

	private const double TotalDurationSec = 2.7;

	private const double AttackSec = 0.03;

	private const double DecayTauSec = 0.6;

	private const double FinalFadeOutSec = 0.08;

	private const double NoteGain = 1.0;

	private const double PeakLevel = 0.55;

	private static readonly Lazy<byte[]> WavBytes = new Lazy<byte[]>(BuildChimeWav, LazyThreadSafetyMode.ExecutionAndPublication);

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	public static Task PlayCompletionChimeAsync()
	{
		return Task.Run(async () =>
		{
			await Gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				using MemoryStream stream = new MemoryStream(WavBytes.Value, writable: false);
				using SoundPlayer soundPlayer = new SoundPlayer(stream);
				soundPlayer.Load();
				soundPlayer.PlaySync();
			}
			catch (Exception)
			{
				try
				{
					SystemSounds.Asterisk.Play();
				}
				catch (Exception ex2)
				{
					Diag.Silent("SoundNotifier.Catch", ex2);
				}
			}
			finally
			{
				Gate.Release();
			}
		});
	}

	private static byte[] BuildChimeWav()
	{
		int num = (int)Math.Round(119070.00000000001);
		double[] array = new double[num];
		for (int i = 0; i < NoteFrequencies.Length; i++)
		{
			double num2 = NoteFrequencies[i];
			int num3 = (int)Math.Round((double)i * 0.18 * 44100.0);
			double num4 = Math.PI * 2.0 * num2 / 44100.0;
			for (int j = num3; j < num; j++)
			{
				double num5 = (double)(j - num3) / 44100.0;
				double num6 = ((num5 < 0.03) ? (num5 / 0.03) : 1.0);
				double num7 = Math.Exp((0.0 - num5) / 0.6);
				array[j] += 1.0 * num6 * num7 * Math.Sin(num4 * (double)(j - num3));
			}
		}
		int num8 = (int)Math.Round(3528.0);
		for (int k = 0; k < num8 && k < num; k++)
		{
			int num9 = num - 1 - k;
			array[num9] *= (double)k / (double)num8;
		}
		double num10 = 0.0;
		for (int l = 0; l < num; l++)
		{
			double num11 = Math.Abs(array[l]);
			if (num11 > num10)
			{
				num10 = num11;
			}
		}
		double num12 = ((num10 > 1E-09) ? (0.55 / num10) : 0.0);
		int num13 = num * 2;
		using MemoryStream memoryStream = new MemoryStream(44 + num13);
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		WriteWavHeader(binaryWriter, num13);
		for (int m = 0; m < num; m++)
		{
			double num14 = array[m] * num12;
			if (num14 > 1.0)
			{
				num14 = 1.0;
			}
			else if (num14 < -1.0)
			{
				num14 = -1.0;
			}
			short value = (short)Math.Round(num14 * 32767.0);
			binaryWriter.Write(value);
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	private static void WriteWavHeader(BinaryWriter bw, int dataBytes)
	{
		int value = 88200;
		short value2 = 2;
		bw.Write(new byte[4] { 82, 73, 70, 70 });
		bw.Write(36 + dataBytes);
		bw.Write(new byte[4] { 87, 65, 86, 69 });
		bw.Write(new byte[4] { 102, 109, 116, 32 });
		bw.Write(16);
		bw.Write((short)1);
		bw.Write((short)1);
		bw.Write(44100);
		bw.Write(value);
		bw.Write(value2);
		bw.Write((short)16);
		bw.Write(new byte[4] { 100, 97, 116, 97 });
		bw.Write(dataBytes);
	}
}
