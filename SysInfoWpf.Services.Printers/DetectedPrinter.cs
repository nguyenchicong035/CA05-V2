using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Printers;

public sealed class DetectedPrinter
{
	public enum Origin
	{
		Usb,
		Wsd,
		Queue,
		Network,
		Manual
	}

	public Origin Source;

	public string Brand = "";

	public string Model = "";

	public string Name = "";

	public List<string> HardwareIds = new List<string>();

	public string Mdl = "";

	public bool NeedsDriver;

	public string QueueName = "";

	public string PortName = "";

	public string CurrentDriver = "";

	public string Ip = "";

	public bool Raw9100;

	public bool Ipp631;

	public bool Lpd515;

	public bool Wsd;

	public string IppPath = "/ipp/print";

	public bool Scanner;

	public int ErrorCode;

	public string PnpId = "";

	public string Display
	{
		get
		{
			string text;
			if (Brand.Length > 0 && !Model.StartsWith(Brand, StringComparison.OrdinalIgnoreCase))
			{
				text = Brand + " " + Model;
			}
			else
			{
				text = ((Model.Length > 0) ? Model : Name);
			}
			return text.Trim();
		}
	}
}
