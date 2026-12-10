using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public sealed class PanelFacts
{
	private static readonly Regex RxCheck = new Regex("Đối chiếu:\\s*(cao|vừa|thấp)\\s*-\\s*([^;]{3,160})", RegexOptions.CultureInvariant);

	public int Nits { get; private set; }

	public string NitsText { get; private set; } = "";

	public string PanelType { get; private set; } = "";

	public string Contrast { get; private set; } = "";

	public string Gamut { get; private set; } = "";

	public int RefreshHz { get; private set; }

	public bool Verified { get; private set; }

	public string Origin { get; private set; } = "";

	public string SourceText { get; private set; } = "";

	public ProvenanceSource SourceKey
	{
		get
		{
			if (HasRecord)
			{
				if (!Verified)
				{
					return ProvenanceSource.CA05Web;
				}
				return ProvenanceSource.CA05Db;
			}
			return ProvenanceSource.None;
		}
	}

	public string SourceUrl { get; private set; } = "";

	public string Variant { get; private set; } = "";

	public string CheckNote { get; private set; } = "";

	public bool KnownUnknown { get; private set; }

	public string RetryText { get; private set; } = "";

	public bool HasRecord => Origin.Length > 0;

	public string State
	{
		get
		{
			if (!Verified)
			{
				return "Est";
			}
			return "";
		}
	}

	public string Label(string v)
	{
		if (!string.IsNullOrEmpty(v))
		{
			if (!Verified)
			{
				return "Phỏng đoán " + v;
			}
			return v;
		}
		return "";
	}

	public static PanelFacts Resolve(PanelCacheEntry live, PanelMatch offline3, PanelMatch offline4, string datasetSource)
	{
		PanelFacts panelFacts = new PanelFacts();
		if (live != null && !live.Found)
		{
			panelFacts.KnownUnknown = true;
			panelFacts.RetryText = HwDbCache.PanelRetryText(live);
		}
		if (live != null && live.Found)
		{
			panelFacts.Origin = "web";
			panelFacts.Verified = live.Verified;
			panelFacts.Nits = live.Nits.GetValueOrDefault();
			panelFacts.NitsText = ((panelFacts.Nits > 0) ? (panelFacts.Nits.ToString(CultureInfo.InvariantCulture) + " nits (cd/m²)") : "");
			panelFacts.PanelType = live.PanelType ?? "";
			panelFacts.Contrast = live.Contrast ?? "";
			panelFacts.Gamut = live.Gamut ?? "";
			panelFacts.RefreshHz = live.RefreshHz.GetValueOrDefault();
			panelFacts.SourceUrl = live.SourceUrl ?? "";
			panelFacts.SourceText = "CSDL màn hình CA05 (" + (live.Verified ? "đã xác thực theo datasheet" : "phỏng đoán") + ", tra theo khóa nhận dạng màn hình)";
			return panelFacts;
		}
		PanelMatch panelMatch = ((offline3 != null && offline3.Exact && offline3.Items.Count > 0) ? offline3 : null);
		string text = "offline3";
		if (panelMatch == null && offline4 != null && offline4.Exact && offline4.Items.Count > 0)
		{
			panelMatch = offline4;
			text = "offline4";
		}
		if (panelMatch == null)
		{
			return panelFacts;
		}
		PanelSpec panelSpec = panelMatch.Items[0];
		panelFacts.Origin = text;
		panelFacts.Verified = text == "offline3" && (panelSpec.Note ?? "").StartsWith("[Đã xác thực]", StringComparison.Ordinal) && !HwDbCache.IsEstimatedDataset("panel");
		panelFacts.Nits = panelMatch.MaxNits;
		panelFacts.NitsText = PanelSpecDb.NitsText(panelMatch);
		panelFacts.PanelType = panelMatch.Common((PanelSpec i) => i.PanelType);
		panelFacts.Contrast = panelMatch.Common((PanelSpec i) => i.Contrast);
		panelFacts.Gamut = panelMatch.Common((PanelSpec i) => i.Gamut);
		if (int.TryParse(Regex.Match(panelSpec.RefreshHz ?? "", "\\d{2,4}").Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			panelFacts.RefreshHz = result;
		}
		PanelSpec panelSpec2 = panelMatch.Items.FirstOrDefault((PanelSpec i) => (i.Url ?? "").Length > 0);
		panelFacts.SourceUrl = ((panelSpec2 != null && panelSpec2.Url.IndexOf("google.com/search", StringComparison.OrdinalIgnoreCase) < 0) ? panelSpec2.Url : "");
		panelFacts.Variant = ((text == "offline4") ? (panelSpec.Model ?? "") : "");
		Match match = RxCheck.Match(panelSpec.Note ?? "");
		if (match.Success)
		{
			panelFacts.CheckNote = "  ·  Độ tin cậy " + match.Groups[1].Value + " (" + match.Groups[2].Value.Trim() + ")";
		}
		PanelFacts panelFacts2 = panelFacts;
		string text2 = datasetSource;
		string text3;
		if (text == "offline3")
		{
			text3 = (panelFacts.Verified ? " (CSDL màn hình CA05 - đã xác thực, bản offline)" : " (CSDL màn hình CA05 - phỏng đoán, bản offline)");
		}
		else
		{
			text3 = " (dữ liệu web - phỏng đoán theo từ khóa đầy đủ)";
		}
		panelFacts2.SourceText = text2 + text3;
		return panelFacts;
	}
}
