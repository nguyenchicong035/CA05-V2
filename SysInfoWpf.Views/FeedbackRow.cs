using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class FeedbackRow : INotifyPropertyChanged
{
	private static readonly Dictionary<string, Color> StatusColors = new Dictionary<string, Color>
	{
		["new"] = Color.FromRgb(220, 53, 69),
		["reviewing"] = Color.FromRgb(13, 139, 168),
		["planned"] = Color.FromRgb(13, 110, 253),
		["in_progress"] = Color.FromRgb(217, 130, 11),
		["done"] = Color.FromRgb(25, 135, 84),
		["rejected"] = Color.FromRgb(108, 117, 125),
		["duplicate"] = Color.FromRgb(108, 117, 125)
	};

	private readonly bool _publicList;

	private int _votes;

	private bool _voted;

	private bool _busy;

	public int Id { get; }

	public string Title { get; }

	public string Body { get; }

	public string Reply { get; }

	public string ReplyHeader { get; }

	public string StatusText { get; }

	public Brush StatusBrush { get; }

	public string Meta { get; }

	public Visibility ReplyVisibility
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Reply))
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public Visibility VoteVisibility
	{
		get
		{
			if (!_publicList)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public bool Voted => _voted;

	public bool Busy
	{
		get
		{
			return _busy;
		}
		set
		{
			_busy = value;
		}
	}

	public string VoteText => (_voted ? "▲ " : "△ ") + _votes.ToString(CultureInfo.InvariantCulture);

	public string VoteTip => LanguageManager.T(_voted ? "fb.vote.tipOn" : "fb.vote.tip");

	public event PropertyChangedEventHandler PropertyChanged;

	public FeedbackRow(FeedbackItem i, bool publicList)
	{
		_publicList = publicList;
		Id = i.Id;
		Title = i.Title;
		Body = ((i.Body.Length > 600) ? (i.Body.Substring(0, 600).TrimEnd() + "…") : i.Body);
		Reply = i.Reply ?? "";
		_votes = i.Votes;
		_voted = i.Voted;
		string text = (string.IsNullOrEmpty(i.Status) ? "new" : i.Status);
		StatusText = LanguageManager.T("fb.st." + text);
		SolidColorBrush solidColorBrush = new SolidColorBrush(StatusColors.TryGetValue(text, out var value) ? value : Color.FromRgb(108, 117, 125));
		solidColorBrush.Freeze();
		StatusBrush = solidColorBrush;
		List<string> list = new List<string>
		{
			"#" + i.Id.ToString(CultureInfo.InvariantCulture),
			LanguageManager.T("fb.kind." + (string.IsNullOrEmpty(i.Kind) ? "other" : i.Kind))
		};
		if (i.CreatedAt.HasValue)
		{
			list.Add(i.CreatedAt.Value.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
		}
		if (!string.IsNullOrWhiteSpace(i.DoneIn))
		{
			list.Add(LanguageManager.T("fb.meta.donein", i.DoneIn.Trim()));
		}
		if (!publicList && i.IsPublic)
		{
			list.Add("▲ " + i.Votes.ToString(CultureInfo.InvariantCulture));
		}
		Meta = string.Join("  ·  ", list);
		ReplyHeader = LanguageManager.T("fb.reply") + (i.ReplyAt.HasValue ? ("  ·  " + i.ReplyAt.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)) : "");
	}

	public void SetVote(bool voted, int votes)
	{
		_voted = voted;
		_votes = Math.Max(0, votes);
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("VoteText"));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("VoteTip"));
	}
}
