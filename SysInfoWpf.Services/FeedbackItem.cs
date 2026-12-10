using System;

namespace SysInfoWpf.Services;

public sealed class FeedbackItem
{
	public int Id { get; set; }

	public string Kind { get; set; } = "";

	public string Title { get; set; } = "";

	public string Body { get; set; } = "";

	public string Status { get; set; } = "";

	public string DoneIn { get; set; } = "";

	public string Reply { get; set; } = "";

	public DateTimeOffset? ReplyAt { get; set; }

	public int Votes { get; set; }

	public bool Voted { get; set; }

	public bool IsPublic { get; set; }

	public DateTimeOffset? CreatedAt { get; set; }
}
