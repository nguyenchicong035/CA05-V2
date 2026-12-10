using System;
using System.Globalization;
using System.Text;

namespace SysInfoWpf.Services;

public static class SponsorHtml
{
	public const int MinHeight = 30;

	public const int MaxHeight = 260;

	private const string Css = "\r\n:root{color-scheme:light;--hnqa-bg:#F8F9FA;--hnqa-card:#FFFFFF;--hnqa-fg:#111827;--hnqa-muted:#6B7280;--hnqa-accent:#0284C7;--hnqa-border:#E5E7EB}\r\nhtml[data-theme=dark]{color-scheme:dark;--hnqa-bg:#1F2430;--hnqa-card:#273041;--hnqa-fg:#E5E7EB;--hnqa-muted:#9CA3AF;--hnqa-accent:#38BDF8;--hnqa-border:#2E3440}\r\nhtml,body{margin:0;padding:0;background:var(--hnqa-bg);color:var(--hnqa-fg);font:12px/1.45 'Segoe UI',system-ui,sans-serif;overflow:hidden}\r\n#hnqa-ad{max-width:100%}\r\nimg,video,iframe{max-width:100%;border:0}\r\nimg{height:auto;display:block;border-radius:6px}\r\na{color:var(--hnqa-accent);text-decoration:none}\r\nhtml[data-theme=dark] img:not(.hnqa-no-dim){filter:brightness(.9)}\r\nhtml[data-theme=dark] .hnqa-light-only,html[data-theme=light] .hnqa-dark-only{display:none!important}\r\n.hnqa-muted{color:var(--hnqa-muted)}\r\n.hnqa-card{background:var(--hnqa-card);border:1px solid var(--hnqa-border);border-radius:8px;padding:8px}\r\n.hnqa-btn{display:inline-block;background:var(--hnqa-accent);color:#fff!important;border-radius:6px;padding:5px 10px;font-weight:600}";

	private const string Script = "\r\n(function(){\r\n  window.hnqaSetTheme=function(t){t=t==='dark'?'dark':'light';document.documentElement.setAttribute('data-theme',t);\r\n    try{window.dispatchEvent(new CustomEvent('hnqa-theme',{detail:t}))}catch(e){}};\r\n  var last=0;\r\n  function report(){var h=Math.ceil(Math.max(document.documentElement.scrollHeight,document.body?document.body.scrollHeight:0));\r\n    if(h!==last&&window.chrome&&chrome.webview){last=h;chrome.webview.postMessage(String(h));}}\r\n  window.addEventListener('load',report);\r\n  try{new ResizeObserver(report).observe(document.documentElement)}catch(e){setInterval(report,1000)}\r\n  setTimeout(report,50);setTimeout(report,1500);\r\n})();";

	public static string BuildDocument(string adHtml, bool dark)
	{
		StringBuilder stringBuilder = new StringBuilder((adHtml?.Length ?? 0) + 2048);
		stringBuilder.Append("<!doctype html><html lang=\"vi\" data-theme=\"").Append(dark ? "dark" : "light").Append("\"><head><meta charset=\"utf-8\">")
			.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
			.Append("<meta name=\"referrer\" content=\"no-referrer-when-downgrade\">")
			.Append("<style>")
			.Append("\r\n:root{color-scheme:light;--hnqa-bg:#F8F9FA;--hnqa-card:#FFFFFF;--hnqa-fg:#111827;--hnqa-muted:#6B7280;--hnqa-accent:#0284C7;--hnqa-border:#E5E7EB}\r\nhtml[data-theme=dark]{color-scheme:dark;--hnqa-bg:#1F2430;--hnqa-card:#273041;--hnqa-fg:#E5E7EB;--hnqa-muted:#9CA3AF;--hnqa-accent:#38BDF8;--hnqa-border:#2E3440}\r\nhtml,body{margin:0;padding:0;background:var(--hnqa-bg);color:var(--hnqa-fg);font:12px/1.45 'Segoe UI',system-ui,sans-serif;overflow:hidden}\r\n#hnqa-ad{max-width:100%}\r\nimg,video,iframe{max-width:100%;border:0}\r\nimg{height:auto;display:block;border-radius:6px}\r\na{color:var(--hnqa-accent);text-decoration:none}\r\nhtml[data-theme=dark] img:not(.hnqa-no-dim){filter:brightness(.9)}\r\nhtml[data-theme=dark] .hnqa-light-only,html[data-theme=light] .hnqa-dark-only{display:none!important}\r\n.hnqa-muted{color:var(--hnqa-muted)}\r\n.hnqa-card{background:var(--hnqa-card);border:1px solid var(--hnqa-border);border-radius:8px;padding:8px}\r\n.hnqa-btn{display:inline-block;background:var(--hnqa-accent);color:#fff!important;border-radius:6px;padding:5px 10px;font-weight:600}")
			.Append("</style><script>")
			.Append("\r\n(function(){\r\n  window.hnqaSetTheme=function(t){t=t==='dark'?'dark':'light';document.documentElement.setAttribute('data-theme',t);\r\n    try{window.dispatchEvent(new CustomEvent('hnqa-theme',{detail:t}))}catch(e){}};\r\n  var last=0;\r\n  function report(){var h=Math.ceil(Math.max(document.documentElement.scrollHeight,document.body?document.body.scrollHeight:0));\r\n    if(h!==last&&window.chrome&&chrome.webview){last=h;chrome.webview.postMessage(String(h));}}\r\n  window.addEventListener('load',report);\r\n  try{new ResizeObserver(report).observe(document.documentElement)}catch(e){setInterval(report,1000)}\r\n  setTimeout(report,50);setTimeout(report,1500);\r\n})();")
			.Append("</script></head><body><div id=\"hnqa-ad\">")
			.Append(adHtml ?? "")
			.Append("</div></body></html>");
		return stringBuilder.ToString();
	}

	public static int? ParseHeight(string msg)
	{
		if (string.IsNullOrEmpty(msg) || msg.Length > 6)
		{
			return null;
		}
		if (!int.TryParse(msg, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return Math.Clamp(result, 30, 260);
	}

	public static bool LooksLikeGoogleAds(string html)
	{
		if (string.IsNullOrEmpty(html))
		{
			return false;
		}
		string text = html.ToLowerInvariant();
		if (!text.Contains("adsbygoogle") && !text.Contains("googlesyndication.com") && !text.Contains("googletagservices.com") && !text.Contains("securepubads.g.doubleclick.net"))
		{
			return text.Contains("googletag.");
		}
		return true;
	}
}
