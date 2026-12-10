using System;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefsWireException : Exception
{
	public string Code { get; }

	public PrefsWireException(string code, string message)
		: base(message)
	{
		Code = code ?? "";
	}
}
