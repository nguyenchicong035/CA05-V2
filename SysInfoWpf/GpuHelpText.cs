using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuHelpText : INotifyPropertyChanged
{
	public static readonly GpuHelpText Instance = new GpuHelpText();

	private int _version;

	public int Version => _version;

	public static bool En => LanguageManager.IsEnglish;

	public event PropertyChangedEventHandler PropertyChanged;

	private GpuHelpText()
	{
		LanguageManager.LanguageChanged += Refresh;
	}

	public void Refresh()
	{
		Dispatcher dispatcher = ((Application.Current != null) ? Application.Current.Dispatcher : null);
		if (dispatcher != null && !dispatcher.CheckAccess())
		{
			dispatcher.BeginInvoke(new Action(Refresh));
			return;
		}
		_version++;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Version"));
	}

	public static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public static string T(string key)
	{
		return HelpCatalog.GpuText(key, En);
	}
}
