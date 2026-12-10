using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class NetNotes
{
	public sealed class Hit
	{
		public string Text = "";

		public string Range;
	}

	public static Hit Find(string ip, IDictionary<string, string> ipNotes, IDictionary<string, string> rangeNotes)
	{
		if (string.IsNullOrEmpty(ip))
		{
			return null;
		}
		if (ipNotes != null && ipNotes.TryGetValue(ip, out var value) && !string.IsNullOrWhiteSpace(value))
		{
			return new Hit
			{
				Text = value
			};
		}
		if (rangeNotes == null)
		{
			return null;
		}
		Hit result = null;
		long num = long.MaxValue;
		foreach (KeyValuePair<string, string> rangeNote in rangeNotes)
		{
			NetBlockTarget netBlockTarget = NetMonitorLogic.ParseTarget(rangeNote.Key);
			if (netBlockTarget != null && !string.IsNullOrWhiteSpace(rangeNote.Value) && NetMonitorLogic.Covers(netBlockTarget.Key, ip))
			{
				long num2 = NetMonitorLogic.AddressCount(netBlockTarget);
				if (num2 < num)
				{
					num = num2;
					result = new Hit
					{
						Text = rangeNote.Value,
						Range = rangeNote.Key
					};
				}
			}
		}
		return result;
	}

	public static string DefaultRange(string ip)
	{
		string[] array = (ip ?? "").Split('.');
		if (array.Length != 4)
		{
			return null;
		}
		return array[0] + "." + array[1] + ".*";
	}
}
