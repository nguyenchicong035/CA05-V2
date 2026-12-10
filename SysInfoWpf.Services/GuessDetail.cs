using System;

namespace SysInfoWpf.Services;

public sealed class GuessDetail
{
	public string RefreshText { get; set; } = LanguageManager.IsEnglish ? "↻ Update from web data" : "↻ Cập nhật dữ liệu từ web";

	public string RefreshHint { get; set; } = LanguageManager.IsEnglish ? "Check the CA05 server now. If it already has verified data, this estimate is replaced automatically." : "Kiểm tra máy chủ CA05 ngay. Nếu web đã có số liệu được kiểm chứng, số phỏng đoán này sẽ tự được thay.";

	public string Icon { get; set; } = "✨";

	public string Title { get; set; } = "";

	public string Subtitle { get; set; } = "";

	public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

	public string BadgeText { get; set; } = "";

	public string Summary { get; set; } = "";

	public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);

	public string ResultHeader { get; set; } = "";

	public string ValueText { get; set; } = "";

	public string ModelLabel { get; set; } = "";

	public string ModelText { get; set; } = "";

	public bool HasModel => !string.IsNullOrWhiteSpace(ModelText);

	public string ConfidenceLabel { get; set; } = "";

	public string ConfidenceText { get; set; } = "";

	public string ConfidenceLevel { get; set; } = "";

	public bool HasConfidence => !string.IsNullOrWhiteSpace(ConfidenceText);

	public string MachineInfoText { get; set; } = "";

	public bool HasMachineInfo => !string.IsNullOrWhiteSpace(MachineInfoText);

	public string NoteHeader { get; set; } = "";

	public string Reason { get; set; } = "";

	public string Caution { get; set; } = "";

	public bool HasCaution => !string.IsNullOrWhiteSpace(Caution);

	public string SourceHeader { get; set; } = "";

	public string SourceText { get; set; } = "";

	public bool HasSource => !string.IsNullOrWhiteSpace(SourceText);

	public string GoogleUrl { get; set; }

	public string GoogleTip
	{
		get
		{
			string text = GoogleUrl ?? "";
			int num = text.IndexOf("?q=", StringComparison.Ordinal);
			if (num < 0)
			{
				return text;
			}
			string text2 = text.Substring(num + 3);
			int num2 = text2.IndexOf('&');
			if (num2 >= 0)
			{
				text2 = text2.Substring(0, num2);
			}
			try
			{
				return (LanguageManager.IsEnglish ? "Search: " : "Từ khóa: ") + Uri.UnescapeDataString(text2.Replace('+', ' '));
			}
			catch (Exception)
			{
				return text;
			}
		}
	}

	public bool HasGoogle
	{
		get
		{
			if (Uri.TryCreate(GoogleUrl ?? "", UriKind.Absolute, out Uri result))
			{
				if (!(result.Scheme == Uri.UriSchemeHttps))
				{
					return result.Scheme == Uri.UriSchemeHttp;
				}
				return true;
			}
			return false;
		}
	}

	public string GoogleButtonText { get; set; } = "";

	public double BodyMaxHeight { get; set; } = 420.0;
}
