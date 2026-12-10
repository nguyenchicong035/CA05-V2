using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Views;

internal static class FeatureOpener
{
	public static string GroupName => L("Trong CA05", "In CA05");

	private static MainWindow Main
	{
		get
		{
			object obj = Application.Current?.MainWindow as MainWindow;
			if (obj == null)
			{
				Application current = Application.Current;
				if (current == null)
				{
					return null;
				}
				obj = current.Windows.OfType<MainWindow>().FirstOrDefault();
			}
			return (MainWindow)obj;
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string KindLabel(FeatureKind k)
	{
		return k switch
		{
			FeatureKind.Page => L("Trang", "Page"), 
			FeatureKind.Tool => L("Công cụ", "Tool"), 
			FeatureKind.Tweak => L("Tinh chỉnh", "Tweak"), 
			FeatureKind.Symptom => L("Sửa lỗi", "Fix"), 
			FeatureKind.Install => L("Cài phần mềm", "Install"), 
			FeatureKind.NewPc => L("Máy mới", "New PC"), 
			_ => L("Cài đặt", "Settings"), 
		};
	}

	public static string IconOf(FeatureEntry e)
	{
		if (e.Kind == FeatureKind.Tool && e.Tool != null)
		{
			return ToolsWindow.PageIconKey(e.Tool.PageTag, e.Tool.Action);
		}
		if (!string.IsNullOrEmpty(e.IconKey))
		{
			return e.IconKey;
		}
		return "info";
	}

	public static List<FeatureHit> Hits(string q, Func<FeatureEntry, bool> filter, Action refresh, int max = 10)
	{
		if (string.IsNullOrWhiteSpace(q))
		{
			return new List<FeatureHit>();
		}
		AiResult aiResult = null;
		try
		{
			aiResult = SemanticSearchService.Instance.Result("app.features", q, refresh);
		}
		catch (Exception ex)
		{
			Diag.Silent("FeatureSearch.ai", ex);
		}
		return FeatureRank.Rank(q, AiFeatureCatalog.Entries, aiResult?.Scores, filter, max);
	}

	public static SpotlightItem ToSpotlight(Window from, FeatureHit h)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		FeatureEntry e = h.Entry;
		return new SpotlightItem
		{
			Title = e.Title(isEnglish),
			Subtitle = e.Desc(isEnglish),
			IconKey = IconOf(e),
			Group = GroupName,
			Badge = KindLabel(e.Kind),
			Open = () =>
			{
				Open(from, e);
			}
		};
	}

	public static void Open(Window from, FeatureEntry e)
	{
		if (e == null)
		{
			return;
		}
		try
		{
			MainWindow main = Main;
			Window owner = main ?? from;
			switch (e.Kind)
			{
			case FeatureKind.Page:
				if (main != null)
				{
					if (from is ToolsWindow toolsWindow)
					{
						toolsWindow.Close();
					}
					main.OpenPageFromSearch(e.Target);
				}
				break;
			case FeatureKind.Tool:
				ToolsWindow.ShowForEntry(owner, e.Tool);
				break;
			case FeatureKind.Tweak:
				ToolsWindow.ShowTweak(owner, e.Target);
				break;
			case FeatureKind.Symptom:
				ToolsWindow.ShowSymptom(owner, e.Target);
				break;
			case FeatureKind.Install:
				if (e.Target == "*newpc")
				{
					InstallHubWindow.OpenNewPcSetup(owner);
				}
				else
				{
					InstallHubWindow.OpenNav(owner, e.Target);
				}
				break;
			case FeatureKind.NewPc:
				InstallHubWindow.OpenNewPcSetup(owner);
				break;
			case FeatureKind.Settings:
				main?.OpenSettingsWindow(e.Target);
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FeatureSearch", "Warn", "open " + e.Key, ex);
		}
	}
}
