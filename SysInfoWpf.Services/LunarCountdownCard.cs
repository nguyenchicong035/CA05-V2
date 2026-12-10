using System;

namespace SysInfoWpf.Services;

public sealed record LunarCountdownCard(string Caption, string Title, DateTime Date, int Days, bool Mine, string Icon);
