using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Resources;

namespace SysInfoWpf.Services;

public static class HealthSound
{
	public enum Tone
	{
		Pour,
		Chime,
		Upbeat,
		Ding,
		Breath,
		Lullaby,
		Bell,
		Temple,
		Birthday,
		Festive,
		Drops,
		Marimba,
		Harp,
		Alarm
	}

	public readonly record struct WavInfo(int Rate, int Channels, int DataOffset, int DataLength)
	{
		public int BlockAlign => Channels * 2;

		public double Seconds => (double)DataLength / (double)BlockAlign / (double)Rate;
	}

	private const int Rate = 22050;

	public static readonly (Tone Tone, string Vi, string En)[] Builtins = new (Tone, string, string)[14]
	{
		(Tone.Pour, "Rót nước vào cốc", "Pouring water"),
		(Tone.Drops, "Giọt nước tí tách", "Water drops"),
		(Tone.Chime, "Chuông nhẹ 2 nốt", "Soft chime"),
		(Tone.Bell, "Chuông báo 3 nốt", "Bell"),
		(Tone.Ding, "Ding", "Ding"),
		(Tone.Marimba, "Mộc cầm", "Marimba"),
		(Tone.Harp, "Đàn hạc", "Harp"),
		(Tone.Upbeat, "Giai điệu vui", "Upbeat"),
		(Tone.Breath, "Gió thở nhẹ", "Soft breath"),
		(Tone.Lullaby, "Ru ngủ", "Lullaby"),
		(Tone.Temple, "Chuông chùa", "Temple bell"),
		(Tone.Birthday, "Mừng sinh nhật", "Birthday"),
		(Tone.Festive, "Lễ hội", "Festive"),
		(Tone.Alarm, "Báo thức", "Alarm")
	};

	public const string None = "none";

	private static readonly ConcurrentDictionary<Tone, byte[]> _cache = new ConcurrentDictionary<Tone, byte[]>();

	private static SoundPlayer _player;

	public static byte[] PourWav()
	{
		int num = 52920;
		double[] array = new double[num];
		Random random = new Random(11);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num7 = (double)i / 22050.0;
			double num8 = num7 / 2.4;
			double num9 = Math.Min(1.0, num7 / 0.07) * Math.Min(1.0, (2.4 - num7) / 0.28);
			double num10 = random.NextDouble() * 2.0 - 1.0;
			double num11 = 0.8 + 0.2 * Math.Sin(33.3008821280518 * num7 + 2.0 * Math.Sin(5.654866776461628 * num7)) + 0.08 * (random.NextDouble() - 0.5);
			double num12 = 260.0 / Math.Max(0.17, 1.0 - 0.83 * num8);
			double num13 = Math.Exp(-Math.PI * (num12 / 7.5) / 22050.0);
			double num14 = 2.0 * num13 * Math.Cos(Math.PI * 2.0 * num12 / 22050.0);
			double num15 = (1.0 - num13) * num10 * num11 + num14 * num2 - num13 * num13 * num3;
			num3 = num2;
			num2 = num15;
			num5 += 0.45 * (num10 - num5);
			double num16 = num5 - num4;
			num4 += 0.08 * num16;
			num6 += 0.25 * (num16 - num6);
			array[i] = num9 * (num15 * 2.6 + num6 * 0.32 * num11);
		}
		int num17 = 95;
		for (int j = 0; j < num17; j++)
		{
			double num18 = 0.05 + Math.Pow(random.NextDouble(), 1.15) * 2.0;
			double num19 = num18 / 2.4;
			double num20 = 500.0 + 1500.0 * num19 + random.NextDouble() * 700.0;
			double num21 = 0.012 + random.NextDouble() * 0.03;
			double num22 = (0.05 + random.NextDouble() * 0.12) * (1.1 - 0.5 * num19);
			int num23 = (int)(num18 * 22050.0);
			int num24 = (int)(num21 * 4.0 * 22050.0);
			double num25 = 0.0;
			for (int k = 0; k < num24 && num23 + k < num; k++)
			{
				double num26 = (double)k / 22050.0;
				num25 += Math.PI * 2.0 * num20 * (1.0 + 0.9 * num26 / num21) / 22050.0;
				array[num23 + k] += num22 * Math.Sin(num25) * Math.Exp((0.0 - num26) / num21) * Math.Min(1.0, (double)k / 12.0);
			}
		}
		return Wav(array);
	}

	private static byte[] DropsWav()
	{
		int num = 33075;
		double[] array = new double[num];
		(double, double, double)[] array2 = new (double, double, double)[3]
		{
			(0.0, 900.0, 0.5),
			(0.34, 1150.0, 0.38),
			(0.58, 760.0, 0.45)
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(double, double, double) tuple = array2[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double item3 = tuple.Item3;
			int num2 = (int)(item * 22050.0);
			double num3 = 0.0;
			for (int j = 0; num2 + j < num; j++)
			{
				double num4 = (double)j / 22050.0;
				num3 += Math.PI * 2.0 * item2 * (1.0 + 3.2 * Math.Min(num4, 0.035) / 0.035) / 22050.0;
				array[num2 + j] += item3 * Math.Sin(num3) * Math.Exp((0.0 - num4) * 26.0) * Math.Min(1.0, (double)j / 8.0) + 0.12 * item3 * Math.Sin(Math.PI * 2.0 * item2 * 1.9 * num4) * Math.Exp((0.0 - num4) * 9.0);
			}
		}
		return Wav(array);
	}

	public static byte[] ChimeWav()
	{
		int n = 24255;
		double[] s = new double[n];
		Note(880.0, 0.0, 0.32);
		Note(1318.5, 0.16, 0.28);
		return Wav(s);
		void Note(double f, double at, double amp)
		{
			int num = (int)(at * 22050.0);
			for (int i = num; i < n; i++)
			{
				double num2 = (double)(i - num) / 22050.0;
				s[i] += amp * Math.Exp((0.0 - num2) * 4.5) * (Math.Sin(Math.PI * 2.0 * f * num2) + 0.3 * Math.Sin(Math.PI * 2.0 * f * 2.0 * num2)) * Math.Min(1.0, num2 / 0.005);
			}
		}
	}

	public static string ToneId(Tone t)
	{
		return "tone:" + t;
	}

	public static string FileId(string fileName)
	{
		return "file:" + fileName;
	}

	public static Tone? ToneOf(string id)
	{
		if (id == null || !id.StartsWith("tone:", StringComparison.Ordinal) || !Enum.TryParse<Tone>(id.Substring(5), out var result))
		{
			return null;
		}
		return result;
	}

	public static string FileOf(string id)
	{
		if (id == null || !id.StartsWith("file:", StringComparison.Ordinal))
		{
			return null;
		}
		return id.Substring(5);
	}

	public static Tone ToneFor(HealthKind k)
	{
		return k switch
		{
			HealthKind.Water => Tone.Pour, 
			HealthKind.Eyes => Tone.Chime, 
			HealthKind.Stretch => Tone.Upbeat, 
			HealthKind.Posture => Tone.Ding, 
			HealthKind.Breathe => Tone.Breath, 
			HealthKind.Bedtime => Tone.Lullaby, 
			_ => Tone.Bell, 
		};
	}

	public static Tone ToneForIcon(string icon)
	{
		switch (icon)
		{
		case "\ud83d\udd6f":
			return Tone.Temple;
		case "\ud83c\udf82":
			return Tone.Birthday;
		case "\ud83c\udfee":
		case "\ud83c\udf15":
		case "\ud83d\udc9e":
			return Tone.Festive;
		default:
			return Tone.Bell;
		}
	}

	public static byte[] Make(Tone t)
	{
		return t switch
		{
			Tone.Pour => PourWav(), 
			Tone.Chime => ChimeWav(), 
			Tone.Upbeat => Notes(new double[4] { 523.25, 659.25, 783.99, 1046.5 }, 0.09, 0.5, 0.28), 
			Tone.Ding => Notes(new double[1] { 1046.5 }, 0.0, 0.9, 0.35), 
			Tone.Breath => BreathWav(), 
			Tone.Lullaby => Notes(new double[6] { 1046.5, 1318.5, 1568.0, 1318.5, 1046.5, 784.0 }, 0.32, 1.1, 0.22), 
			Tone.Temple => TempleWav(), 
			Tone.Birthday => Notes(new double[6] { 784.0, 784.0, 880.0, 784.0, 1046.5, 987.8 }, 0.19, 0.55, 0.26), 
			Tone.Festive => Notes(new double[4] { 659.25, 783.99, 987.77, 1318.5 }, 0.12, 0.8, 0.26), 
			Tone.Drops => DropsWav(), 
			Tone.Marimba => Pluck(new double[4] { 523.25, 659.25, 783.99, 659.25 }, 0.15, 0.7, 9.0, 3.99), 
			Tone.Harp => Pluck(new double[5] { 392.0, 493.88, 587.33, 783.99, 987.77 }, 0.08, 1.4, 2.6, 2.0), 
			Tone.Alarm => Notes(new double[4] { 1318.5, 1046.5, 1318.5, 1046.5 }, 0.17, 0.4, 0.3), 
			_ => Notes(new double[3] { 880.0, 1108.7, 1318.5 }, 0.14, 0.9, 0.26), 
		};
	}

	private static byte[] Notes(double[] freqs, double step, double tail, double amp)
	{
		int num = (int)(22050.0 * (step * (double)freqs.Length + tail));
		double[] array = new double[num];
		for (int i = 0; i < freqs.Length; i++)
		{
			int num2 = (int)((double)i * step * 22050.0);
			double num3 = freqs[i];
			for (int j = num2; j < num; j++)
			{
				double num4 = (double)(j - num2) / 22050.0;
				array[j] += amp * Math.Exp((0.0 - num4) * 5.0) * (Math.Sin(Math.PI * 2.0 * num3 * num4) + 0.25 * Math.Sin(Math.PI * 4.0 * num3 * num4) + 0.08 * Math.Sin(Math.PI * 6.0 * num3 * num4)) * Math.Min(1.0, num4 / 0.004);
			}
		}
		return Wav(array);
	}

	private static byte[] Pluck(double[] freqs, double step, double tail, double decay, double ratio)
	{
		int num = (int)(22050.0 * (step * (double)freqs.Length + tail));
		double[] array = new double[num];
		for (int i = 0; i < freqs.Length; i++)
		{
			int num2 = (int)((double)i * step * 22050.0);
			double num3 = freqs[i];
			for (int j = num2; j < num; j++)
			{
				double num4 = (double)(j - num2) / 22050.0;
				array[j] += 0.3 * Math.Min(1.0, num4 / 0.003) * (Math.Exp((0.0 - num4) * decay) * Math.Sin(Math.PI * 2.0 * num3 * num4) + 0.35 * Math.Exp((0.0 - num4) * decay * 2.5) * Math.Sin(Math.PI * 2.0 * num3 * ratio * num4));
			}
		}
		return Wav(array);
	}

	private static byte[] TempleWav()
	{
		int num = 79380;
		double[] array = new double[num];
		double num2 = 174.6;
		(double, double, double)[] array2 = new (double, double, double)[5]
		{
			(1.0, 1.0, 0.9),
			(2.76, 0.55, 1.6),
			(5.4, 0.3, 2.6),
			(8.93, 0.16, 3.8),
			(0.5, 0.35, 0.7)
		};
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / 22050.0;
			double num4 = 0.0;
			(double, double, double)[] array3 = array2;
			for (int j = 0; j < array3.Length; j++)
			{
				(double, double, double) tuple = array3[j];
				double item = tuple.Item1;
				double item2 = tuple.Item2;
				double item3 = tuple.Item3;
				num4 += item2 * Math.Exp((0.0 - num3) * item3) * Math.Sin(Math.PI * 2.0 * num2 * item * num3 + 0.3 * Math.Sin(13.194689145077131 * num3));
			}
			array[i] = num4 * Math.Min(1.0, num3 / 0.006);
		}
		return Wav(array);
	}

	private static byte[] BreathWav()
	{
		int num = 57330;
		double[] array = new double[num];
		Random random = new Random(3);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = 0.02 + 0.06 * Math.Sin(Math.PI * num4 / 2.6);
			num2 += num5 * (random.NextDouble() * 2.0 - 1.0 - num2);
			num3 += num5 * (num2 - num3);
			array[i] = num3 * Math.Pow(Math.Sin(Math.PI * num4 / 2.6), 2.0);
		}
		return Wav(array);
	}

	public static WavInfo? ReadWav(byte[] b)
	{
		if (b == null || b.Length < 44 || b[0] != 82 || b[1] != 73 || b[2] != 70 || b[3] != 70 || b[8] != 87 || b[9] != 65 || b[10] != 86 || b[11] != 69)
		{
			return null;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5;
		for (int i = 12; i + 8 <= b.Length; i += 8 + num5 + (num5 & 1))
		{
			string text = Encoding.ASCII.GetString(b, i, 4);
			num5 = BitConverter.ToInt32(b, i + 4);
			if (num5 < 0)
			{
				return null;
			}
			if (text == "fmt " && i + 24 <= b.Length)
			{
				num4 = BitConverter.ToUInt16(b, i + 8);
				num2 = BitConverter.ToUInt16(b, i + 10);
				num = BitConverter.ToInt32(b, i + 12);
				num3 = BitConverter.ToUInt16(b, i + 22);
			}
			else if (text == "data")
			{
				if ((num4 != 1 && num4 != 65534) || num3 != 16 || num2 < 1 || num2 > 8 || num < 4000)
				{
					return null;
				}
				int num6 = Math.Min(num5, b.Length - i - 8);
				num6 -= num6 % (num2 * 2);
				return new WavInfo(num, num2, i + 8, num6);
			}
		}
		return null;
	}

	public static byte[] TrimWav(byte[] wav, double fromSec, double toSec)
	{
		WavInfo wavInfo = ReadWav(wav) ?? throw new ArgumentException("not a 16-bit PCM WAV");
		int num = wavInfo.DataLength / wavInfo.BlockAlign;
		int num2 = (int)Math.Clamp(Math.Round(fromSec * (double)wavInfo.Rate), 0.0, num);
		int num3 = (int)Math.Clamp(Math.Round(toSec * (double)wavInfo.Rate), num2, num) - num2;
		int num4 = Math.Min(num3 / 2, (int)((double)wavInfo.Rate * 0.015));
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		int num5 = num3 * wavInfo.BlockAlign;
		binaryWriter.Write("RIFF"u8.ToArray());
		binaryWriter.Write(36 + num5);
		binaryWriter.Write("WAVE"u8.ToArray());
		binaryWriter.Write("fmt "u8.ToArray());
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)wavInfo.Channels);
		binaryWriter.Write(wavInfo.Rate);
		binaryWriter.Write(wavInfo.Rate * wavInfo.BlockAlign);
		binaryWriter.Write((short)wavInfo.BlockAlign);
		binaryWriter.Write((short)16);
		binaryWriter.Write("data"u8.ToArray());
		binaryWriter.Write(num5);
		for (int i = 0; i < num3; i++)
		{
			double num6 = ((num4 == 0) ? 1.0 : Math.Min(1.0, Math.Min((double)i / (double)num4, (double)(num3 - 1 - i) / (double)num4)));
			for (int j = 0; j < wavInfo.Channels; j++)
			{
				binaryWriter.Write((short)Math.Round((double)BitConverter.ToInt16(wav, wavInfo.DataOffset + (num2 + i) * wavInfo.BlockAlign + j * 2) * num6));
			}
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	public static double[] Peaks(byte[] wav, int columns)
	{
		WavInfo? wavInfo = ReadWav(wav);
		double[] array = new double[Math.Max(1, columns)];
		if (!wavInfo.HasValue)
		{
			return array;
		}
		int num = wavInfo.Value.DataLength / wavInfo.Value.BlockAlign;
		if (num == 0)
		{
			return array;
		}
		for (int i = 0; i < array.Length; i++)
		{
			int num2 = (int)((long)num * (long)i / array.Length);
			int num3 = Math.Max(num2 + 1, (int)((long)num * (long)(i + 1) / array.Length));
			int num4 = Math.Max(1, (num3 - num2) / 400);
			int num5 = 0;
			for (int j = num2; j < num3 && j < num; j += num4)
			{
				num5 = Math.Max(num5, Math.Abs((int)BitConverter.ToInt16(wav, wavInfo.Value.DataOffset + j * wavInfo.Value.BlockAlign)));
			}
			array[i] = (double)num5 / 32768.0;
		}
		return array;
	}

	private static byte[] Wav(double[] s)
	{
		double num = s.Max((double x) => Math.Abs(x));
		double num2 = ((num > 0.0) ? (0.8 / num) : 1.0);
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		int num3 = s.Length * 2;
		binaryWriter.Write("RIFF"u8.ToArray());
		binaryWriter.Write(36 + num3);
		binaryWriter.Write("WAVE"u8.ToArray());
		binaryWriter.Write("fmt "u8.ToArray());
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)1);
		binaryWriter.Write(22050);
		binaryWriter.Write(44100);
		binaryWriter.Write((short)2);
		binaryWriter.Write((short)16);
		binaryWriter.Write("data"u8.ToArray());
		binaryWriter.Write(num3);
		foreach (double num5 in s)
		{
			binaryWriter.Write((short)Math.Clamp(num5 * num2 * 32767.0, -32768.0, 32767.0));
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	private static byte[] Get(Tone t)
	{
		return _cache.GetOrAdd(t, (Tone x) => Asset(x) ?? Make(x));
	}

	public static void Warm()
	{
		Task.Run(() =>
		{
			(Tone, string, string)[] builtins = Builtins;
			for (int i = 0; i < builtins.Length; i++)
			{
				(Tone, string, string) tuple = builtins[i];
				try
				{
					Get(tuple.Item1);
				}
				catch (Exception ex)
				{
					Diag.Silent("HealthSound.Warm", ex);
				}
			}
		});
	}

	public static void Play(HealthKind k)
	{
		Play(ToneFor(k));
	}

	public static string IdFor(HealthKind k, HealthSettings st)
	{
		if (k != HealthKind.Custom)
		{
			return st?.Get(k).Sound;
		}
		return null;
	}

	public static void PlayId(string id, Tone fallback)
	{
		if (id == "none")
		{
			return;
		}
		Tone? tone = ToneOf(id);
		if (tone.HasValue)
		{
			Play(tone.Value);
			return;
		}
		string text = FileOf(id);
		if (text != null)
		{
			byte[] array = SoundLibrary.Load(text);
			if (array != null)
			{
				PlayBytes(array);
				return;
			}
		}
		Play(fallback);
	}

	private static byte[] Asset(Tone t)
	{
		string text = ((t != Tone.Pour) ? null : "pour.wav");
		string text2 = text;
		if (text2 == null)
		{
			return null;
		}
		try
		{
			StreamResourceInfo resourceStream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Sounds/" + text2));
			if (resourceStream == null)
			{
				return null;
			}
			using Stream stream = resourceStream.Stream;
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			Diag.Silent("HealthSound.Asset", ex);
			return null;
		}
	}

	public static void PlayBytes(byte[] wav)
	{
		try
		{
			_player?.Stop();
			_player = new SoundPlayer(new MemoryStream(wav));
			_player.Play();
		}
		catch (Exception ex)
		{
			Diag.Silent("HealthSound.PlayBytes", ex);
		}
	}

	public static void Stop()
	{
		try
		{
			_player?.Stop();
		}
		catch (Exception)
		{
		}
	}

	public static void Play(Tone t)
	{
		try
		{
			PlayBytes(Get(t));
		}
		catch (Exception ex)
		{
			Diag.Silent("HealthSound.Play", ex);
		}
	}
}
