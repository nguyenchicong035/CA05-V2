using System;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeException : Exception
{
	public OfficeErrorCode Code { get; }

	public string MessageVi { get; }

	public string MessageEn { get; }

	public string Tech { get; }

	public OfficeException(OfficeErrorCode code, string messageVi, string messageEn, string tech = null)
		: base(messageEn)
	{
		Code = code;
		MessageVi = messageVi ?? "";
		MessageEn = messageEn ?? "";
		Tech = tech;
	}
}
