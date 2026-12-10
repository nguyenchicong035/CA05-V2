using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using Windows.Media.SpeechSynthesis;

namespace SysInfoWpf.Services;

public static class HealthSpeech
{
	private static SoundPlayer _voicePlayer;

	public static bool HasVoice(bool en)
	{
		try
		{
			return SpeechSynthesizer.AllVoices.Any((VoiceInformation v) => v.Language.StartsWith(en ? "en" : "vi", StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static async void Speak(string text, bool en, int delayMs = 0)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			if (delayMs > 0)
			{
				await Task.Delay(delayMs);
			}
			using SpeechSynthesizer synth = new SpeechSynthesizer();
			VoiceInformation voiceInformation = SpeechSynthesizer.AllVoices.FirstOrDefault((VoiceInformation v) => v.Language.StartsWith(en ? "en" : "vi", StringComparison.OrdinalIgnoreCase));
			if (voiceInformation == null)
			{
				return;
			}
			synth.Voice = voiceInformation;
			synth.Options.SpeakingRate = 0.95;
			using SpeechSynthesisStream stream = await synth.SynthesizeTextToStreamAsync(text);
			MemoryStream ms = new MemoryStream();
			await stream.AsStreamForRead().CopyToAsync(ms);
			ms.Position = 0L;
			_voicePlayer = new SoundPlayer(ms);
			_voicePlayer.Play();
		}
		catch (Exception ex)
		{
			Diag.Silent("HealthSpeech", ex);
		}
	}
}
