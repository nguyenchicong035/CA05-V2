using System;

namespace SysInfoWpf.Services;

public readonly struct LunarDate(int day, int month, int year, bool leap) : IEquatable<LunarDate>
{
	public readonly int Day = day;

	public readonly int Month = month;

	public readonly int Year = year;

	public readonly bool Leap = leap;

	public bool Equals(LunarDate o)
	{
		if (Day == o.Day && Month == o.Month && Year == o.Year)
		{
			return Leap == o.Leap;
		}
		return false;
	}

	public override bool Equals(object obj)
	{
		if (obj is LunarDate o)
		{
			return Equals(o);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return ((Year * 13 + Month) * 31 + Day) * 2 + (Leap ? 1 : 0);
	}

	public override string ToString()
	{
		return Day + "/" + Month + (Leap ? "n" : "") + "/" + Year;
	}
}
