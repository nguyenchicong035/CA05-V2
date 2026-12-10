using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeProduct
{
	public string Key = "";

	public string NameVi = "";

	public string NameEn = "";

	public string ProductId = "";

	public string Channel = "";

	public OfficeAudience Audience;

	public OfficeInstallMethod Method;

	public bool IsVolume;

	public DateTime? SupportEnds;

	public IReadOnlyList<OfficeApp> Apps = Array.Empty<OfficeApp>();

	public bool Supports32Bit = true;

	public string NoteVi = "";

	public string NoteEn = "";

	public string PortalUrl = "";
}
