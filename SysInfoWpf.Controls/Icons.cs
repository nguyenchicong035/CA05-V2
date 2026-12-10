using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SysInfoWpf.Controls;

public static class Icons
{
	private sealed class Layer
	{
		public string Data;

		public string Fill;

		public string Stroke;

		public double Thick;
	}

	private const string Sky = "#0284C7";

	private const string SkyF = "#2838BDF8";

	private const string Em = "#059669";

	private const string EmF = "#2810B981";

	private const string Am = "#D97706";

	private const string AmF = "#28F59E0B";

	private const string Rd = "#DC2626";

	private const string RdF = "#28EF4444";

	private const string Pu = "#9333EA";

	private const string PuF = "#28A855F7";

	private const string Cy = "#0891B2";

	private const string CyF = "#2822D3EE";

	private const string Te = "#0D9488";

	private const string TeF = "#282DD4BF";

	private const string Or = "#EA580C";

	private const string OrF = "#28FB923C";

	private const string Ye = "#EAB308";

	private const string Sl = "#64748B";

	private const string SlF = "#2464748B";

	private const string Wh = "#FFFFFF";

	private const string CpuPins = "M3,9 H6 M3,12 H6 M3,15 H6 M18,9 H21 M18,12 H21 M18,15 H21 M9,3 V6 M12,3 V6 M15,3 V6 M9,18 V21 M12,18 V21 M15,18 V21";

	private const string CpuBody = "M6,6 H18 V18 H6 Z";

	private const string CpuDie = "M9.5,9.5 H14.5 V14.5 H9.5 Z";

	private const string FanBlades = "M12,11 C9.4,9.4 9.6,5.4 12,3.8 C14.6,5.4 14.6,9.4 12,11 Z M12.87,12.5 C15.55,11.05 18.92,13.22 19.1,16.1 C16.42,17.55 12.95,15.55 12.87,12.5 Z M11.13,12.5 C11.05,15.55 7.48,17.38 4.9,16.1 C4.98,13.05 8.45,11.05 11.13,12.5 Z";

	private static readonly Dictionary<string, Layer[]> Defs = new Dictionary<string, Layer[]>
	{
		["pc"] = new Layer[3]
		{
			F("M5,5 H19 V15 H5 Z", "#2838BDF8", "#0284C7"),
			F("M2.5,15.5 H21.5 L20.5,19 H3.5 Z", "#2464748B", "#64748B", 1.4),
			S("M10.5,17.2 H13.5", "#0284C7", 1.4)
		},
		["os"] = new Layer[4]
		{
			F("M3,3 H11 V11 H3 Z", "#F25022"),
			F("M13,3 H21 V11 H13 Z", "#7FBA00"),
			F("M3,13 H11 V21 H3 Z", "#00A4EF"),
			F("M13,13 H21 V21 H13 Z", "#FFB900")
		},
		["sun"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 4.2), "#28F59E0B", "#D97706", 1.7),
			S("M12,2.8 V5 M12,19 V21.2 M2.8,12 H5 M19,12 H21.2 M5.5,5.5 L7,7 M17,17 L18.5,18.5 M5.5,18.5 L7,17 M17,7 L18.5,5.5", "#D97706", 1.7)
		},
		["moon"] = new Layer[1] { F("M20,14.2 A8.4,8.4 0 1 1 9.8,4 A6.6,6.6 0 0 0 20,14.2 Z", "#28A855F7", "#9333EA", 1.7) },
		["info"] = new Layer[3]
		{
			F(Ci(12.0, 12.0, 9.0), "#2838BDF8", "#0284C7", 1.7),
			S("M12,11 V16.5", "#0284C7", 2.1),
			F(Ci(12.0, 7.8, 1.25), "#0284C7")
		},
		["cpu"] = new Layer[3]
		{
			S("M3,9 H6 M3,12 H6 M3,15 H6 M18,9 H21 M18,12 H21 M18,15 H21 M9,3 V6 M12,3 V6 M15,3 V6 M9,18 V21 M12,18 V21 M15,18 V21", "#64748B"),
			F("M6,6 H18 V18 H6 Z", "#2838BDF8", "#0284C7"),
			F("M9.5,9.5 H14.5 V14.5 H9.5 Z", "#0284C7")
		},
		["fpu"] = new Layer[3]
		{
			S("M3,9 H6 M3,12 H6 M3,15 H6 M18,9 H21 M18,12 H21 M18,15 H21 M9,3 V6 M12,3 V6 M15,3 V6 M9,18 V21 M12,18 V21 M15,18 V21", "#64748B"),
			F("M6,6 H18 V18 H6 Z", "#28A855F7", "#9333EA"),
			F("M9.5,9.5 H14.5 V14.5 H9.5 Z", "#9333EA")
		},
		["cache"] = new Layer[3]
		{
			F("M12,3 L21,7.5 L12,12 L3,7.5 Z", "#282DD4BF", "#0D9488"),
			S("M3,12 L12,16.5 L21,12", "#0D9488"),
			S("M3,16.5 L12,21 L21,16.5", "#0D9488")
		},
		["board"] = new Layer[4]
		{
			F("M3,3 H21 V21 H3 Z", "#2810B981", "#059669"),
			F("M6.5,6.5 H12.5 V12.5 H6.5 Z", "#059669"),
			S("M15.5,6 V12 M18.5,6 V12", "#64748B"),
			S("M6,17 H18", "#64748B")
		},
		["ram"] = new Layer[3]
		{
			F("M2,6.5 H22 V16 H2 Z", "#2810B981", "#059669"),
			F("M5,9 H8.5 V13 H5 Z M10.25,9 H13.75 V13 H10.25 Z M15.5,9 H19 V13 H15.5 Z", "#059669"),
			F("M4,16 H10.6 V19 H4 Z M13.4,16 H20 V19 H13.4 Z", "#D97706")
		},
		["disp"] = new Layer[3]
		{
			F("M2.5,4 H21.5 V16 H2.5 Z", "#2838BDF8", "#0284C7"),
			S("M12,16 V20 M8,20 H16", "#64748B", 1.6),
			S("M6,8 H11", "#0284C7", 1.4)
		},
		["gpu"] = new Layer[5]
		{
			F("M2,6.5 H22 V16.5 H2 Z", "#2464748B", "#64748B"),
			F(Ci(8.5, 11.5, 3.6), "#2822D3EE", "#0891B2"),
			F(Ci(8.5, 11.5, 1.1), "#0891B2"),
			F("M14.5,9 H19.5 V14 H14.5 Z", "#0891B2"),
			F("M4,16.5 H12 V19 H4 Z", "#D97706")
		},
		["igpu"] = new Layer[4]
		{
			S("M3,9 H6 M3,12 H6 M3,15 H6 M18,9 H21 M18,12 H21 M18,15 H21 M9,3 V6 M12,3 V6 M15,3 V6 M9,18 V21 M12,18 V21 M15,18 V21", "#64748B"),
			F("M6,6 H18 V18 H6 Z", "#2838BDF8", "#0284C7"),
			F(Ci(12.0, 12.0, 3.2), "#0284C7"),
			F(Ci(12.0, 12.0, 1.1), "#FFFFFF")
		},
		["dgpu"] = new Layer[5]
		{
			F("M2,6.5 H22 V16.5 H2 Z", "#28FB923C", "#EA580C"),
			F(Ci(8.5, 11.5, 3.6), "#28FB923C", "#EA580C"),
			F(Ci(8.5, 11.5, 1.1), "#EA580C"),
			F("M14.5,9 H19.5 V14 H14.5 Z", "#EA580C"),
			F("M4,16.5 H12 V19 H4 Z", "#059669")
		},
		["audio"] = new Layer[3]
		{
			F("M4,9.5 H8 L13,5.5 V18.5 L8,14.5 H4 Z", "#2464748B", "#64748B"),
			S("M16,9 Q18,12 16,15", "#0D9488", 1.7),
			S("M18.5,6.5 Q23,12 18.5,17.5", "#0D9488", 1.7)
		},
		["disk"] = new Layer[5]
		{
			F("M3,5 H21 V19 H3 Z", "#2838BDF8", "#0284C7"),
			F(Ci(9.5, 12.0, 4.2), "#180284C7", "#0284C7", 1.4),
			F(Ci(9.5, 12.0, 1.2), "#0284C7"),
			S("M9.5,12 L13.2,8.5", "#D97706", 1.6),
			F("M16.2,14.8 H19 V16.6 H16.2 Z", "#059669")
		},
		["ssd"] = new Layer[4]
		{
			F("M2,8 H19.5 V16 H2 Z", "#2838BDF8", "#0284C7"),
			F("M4.5,10.2 H8.5 V13.8 H4.5 Z M10,10.2 H14 V13.8 H10 Z", "#0284C7"),
			F("M19.5,9 H22 V15 H19.5 Z", "#D97706"),
			F(Ci(16.8, 12.0, 1.1), "#0284C7")
		},
		["nvme"] = new Layer[4]
		{
			F("M2,8 H19.5 V16 H2 Z", "#2810B981", "#059669"),
			F("M4.5,10.2 H8.5 V13.8 H4.5 Z M10,10.2 H14 V13.8 H10 Z", "#059669"),
			F("M19.5,9 H22 V15 H19.5 Z", "#D97706"),
			F(Ci(16.8, 12.0, 1.1), "#059669")
		},
		["hdd"] = new Layer[5]
		{
			F("M4,3 H20 V21 H4 Z", "#2464748B", "#64748B"),
			F(Ci(12.0, 11.0, 5.0), "#18000000", "#64748B", 1.4),
			F(Ci(12.0, 11.0, 1.2), "#64748B"),
			S("M12,11 L15.8,16.5", "#D97706", 1.6),
			F("M6.5,18 H9 V19.5 H6.5 Z", "#059669")
		},
		["net"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#2838BDF8", "#0284C7", 1.6),
			S("M12,3 C8,7 8,17 12,21 M12,3 C16,7 16,17 12,21 M3,12 H21 M4.5,7.5 H19.5 M4.5,16.5 H19.5", "#0284C7", 1.3)
		},
		["usb"] = new Layer[5]
		{
			S("M12,5 V17.5 M12,11.5 L7,14 V15.5 M12,9 L17,11.5 V12.5", "#0284C7", 1.6),
			F("M12,2.5 L14.3,5.5 H9.7 Z", "#0284C7"),
			F(Ci(12.0, 19.5, 2.0), "#2838BDF8", "#0284C7", 1.4),
			F("M5.5,15.5 H8.5 V18.5 H5.5 Z", "#0284C7"),
			F(Ci(17.0, 11.5, 1.5), "#0284C7")
		},
		["printer"] = new Layer[5]
		{
			F("M7,3.5 H17 V8.5 H7 Z", "#2464748B", "#64748B", 1.4),
			F("M3.5,8.5 H20.5 V16.5 H3.5 Z", "#2838BDF8", "#0284C7"),
			F("M7,13.5 H17 V20.5 H7 Z", "#FFFFFF", "#64748B", 1.4),
			S("M9,16.3 H15 M9,18.3 H13", "#64748B", 1.3),
			F(Ci(17.6, 11.2, 0.95), "#059669")
		},
		["apps"] = new Layer[6]
		{
			F("M4,8 H20 L19,21 H5 Z", "#2838BDF8", "#0284C7"),
			S("M8.5,8 V6.5 A3.5,3.5 0 0 1 15.5,6.5 V8", "#0284C7", 1.6),
			F("M8.6,11.6 H11.4 V14.4 H8.6 Z", "#F25022"),
			F("M12.6,11.6 H15.4 V14.4 H12.6 Z", "#7FBA00"),
			F("M8.6,15.6 H11.4 V18.4 H8.6 Z", "#00A4EF"),
			F("M12.6,15.6 H15.4 V18.4 H12.6 Z", "#FFB900")
		},
		["key"] = new Layer[3]
		{
			F("M2,6.5 H22 V17.5 H2 Z", "#2464748B", "#64748B"),
			S("M5.5,10 H6.5 M9,10 H10 M12.5,10 H13.5 M16,10 H17 M19,10 H19.5 M5.5,13 H6.5 M9,13 H10 M12.5,13 H13.5 M16,13 H17", "#64748B", 1.6),
			S("M7.5,15.5 H16.5", "#0284C7", 1.6)
		},
		["bat"] = new Layer[3]
		{
			F("M2.5,7 H19 V17 H2.5 Z", "#2810B981", "#059669"),
			F("M19,9.8 H21.5 V14.2 H19 Z", "#059669"),
			F("M4.8,9.2 H14.5 V14.8 H4.8 Z", "#059669")
		},
		["sec"] = new Layer[2]
		{
			F("M12,2.5 L20,5.5 V11.5 C20,16.5 16.5,20 12,21.5 C7.5,20 4,16.5 4,11.5 V5.5 Z", "#28F59E0B", "#D97706", 1.7),
			S("M8.5,12 L11,14.5 L15.5,9.5", "#D97706", 2.1)
		},
		["dmi"] = new Layer[3]
		{
			F("M6,2.5 H15 L19,6.5 V21.5 H6 Z", "#2464748B", "#64748B"),
			S("M15,2.5 V6.5 H19", "#64748B", 1.3),
			S("M9,11 H16 M9,14.5 H16 M9,18 H13", "#0284C7")
		},
		["sw"] = new Layer[2]
		{
			F("M12,2.5 L20.5,7 V17 L12,21.5 L3.5,17 V7 Z", "#28FB923C", "#EA580C"),
			S("M3.5,7 L12,11.5 L20.5,7 M12,11.5 V21.5", "#EA580C", 1.4)
		},
		["diag"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#28EF4444", "#DC2626", 1.6),
			S("M6.5,12 H9.5 L11,7.8 L13,16.2 L14.5,12 H17.5", "#DC2626", 1.8)
		},
		["driver"] = new Layer[5]
		{
			S("M3,9 H5.5 M3,14 H5.5 M9,3 V5.5 M14,3 V5.5 M9,18.5 V21", "#64748B"),
			F("M5.5,5.5 H16.5 V16.5 H5.5 Z", "#2838BDF8", "#0284C7"),
			F("M8.5,8.5 H13.5 V13.5 H8.5 Z", "#0284C7"),
			F("M17,11.5 L21.5,13.2 V17 C21.5,19.8 19.6,21.6 17,22.5 C14.4,21.6 12.5,19.8 12.5,17 V13.2 Z", "#28FB923C", "#EA580C"),
			S("M15.2,17 L18.8,17", "#EA580C", 1.8)
		},
		["startup"] = new Layer[4]
		{
			F("M12,2.5 C15.5,5 17.5,9 17.5,13.5 L14.5,16.5 H9.5 L6.5,13.5 C6.5,9 8.5,5 12,2.5 Z", "#28A855F7", "#9333EA", 1.6),
			F(Ci(12.0, 10.0, 2.0), "#9333EA"),
			F("M6.5,11.5 L3.5,14.5 L6.5,15.5 Z M17.5,11.5 L20.5,14.5 L17.5,15.5 Z", "#2838BDF8", "#0284C7", 1.3),
			F("M10,16.5 H14 L12,21.5 Z", "#EA580C")
		},
		["trash"] = new Layer[2]
		{
			F("M6,7 H18 L17,20.5 H7 Z", "#28EF4444", "#DC2626", 1.6),
			S("M4,7 H20 M9.5,7 V4.5 H14.5 V7 M10,10.5 V17 M14,10.5 V17", "#DC2626", 1.6)
		},
		["duplicate"] = new Layer[3]
		{
			F("M5,4 H15 V16 H5 Z", "#2464748B", "#64748B", 1.4),
			F("M9,8 H19 V20 H9 Z", "#2838BDF8", "#0284C7", 1.6),
			S("M12,12 H16 M12,15.5 H16", "#0284C7")
		},
		["repair"] = new Layer[1] { F("M14.7,6.3 A4.5,4.5 0 0 0 8.5,12.5 L3.5,17.5 L6.5,20.5 L11.5,15.5 A4.5,4.5 0 0 0 17.7,9.3 L15,12 L12,9 Z", "#282DD4BF", "#0D9488", 1.6) },
		["idea"] = new Layer[2]
		{
			F("M12,3 A6,6 0 0 1 16.2,13.3 C15.4,14.1 15,15 15,16 H9 C9,15 8.6,14.1 7.8,13.3 A6,6 0 0 1 12,3 Z", "#28F59E0B", "#D97706", 1.6),
			S("M9.5,18.5 H14.5 M10.5,21 H13.5", "#D97706", 1.7)
		},
		["gear"] = new Layer[3]
		{
			S("M12,2.5 V5 M12,19 V21.5 M2.5,12 H5 M19,12 H21.5 M5.3,5.3 L7.1,7.1 M16.9,16.9 L18.7,18.7 M18.7,5.3 L16.9,7.1 M7.1,16.9 L5.3,18.7", "#64748B", 1.8),
			F(Ci(12.0, 12.0, 6.5), "#2838BDF8", "#0284C7", 1.6),
			F(Ci(12.0, 12.0, 2.4), "#0284C7")
		},
		["undo"] = new Layer[2]
		{
			S("M5,9 H14.5 A4.5,4.5 0 1 1 14.5,18 H8", "#059669", 1.9),
			F("M3.5,9 L8,5.5 V12.5 Z", "#059669")
		},
		["folder"] = new Layer[1] { F("M3,6 H9.5 L11.5,8.5 H21 V19 H3 Z", "#28F59E0B", "#D97706", 1.6) },
		["wifi"] = new Layer[2]
		{
			S("M2.5,9 C7.8,4.2 16.2,4.2 21.5,9 M5.8,12.5 C9.3,9.2 14.7,9.2 18.2,12.5 M9.2,16 C10.8,14.5 13.2,14.5 14.8,16", "#0284C7", 1.8),
			F(Ci(12.0, 19.0, 1.6), "#0284C7")
		},
		["refresh"] = new Layer[2]
		{
			S("M20,12 A8,8 0 1 1 17.7,6.3", "#0284C7", 2.0),
			F("M21.5,3 V9.5 H15 Z", "#0284C7")
		},
		["copy"] = new Layer[2]
		{
			S("M16,8 V4 H4 V16 H8", "#64748B", 1.6),
			F("M8,8 H20 V20 H8 Z", "#2838BDF8", "#0284C7")
		},
		["flame"] = new Layer[2]
		{
			F("M12,2.5 C13,6 18,8 18,14 C18,18 15.3,21.5 12,21.5 C8.7,21.5 6,18 6,14 C6,11.5 7.3,10 8.5,8.7 C8.5,10.7 9.5,11.5 10.3,11.5 C10.3,8 10.5,5 12,2.5 Z", "#28FB923C", "#EA580C"),
			F("M12,21.5 C10,21.5 8.7,19.8 8.7,17.8 C8.7,16 10.5,15 12,12.5 C13.5,15 15.3,16 15.3,17.8 C15.3,19.8 14,21.5 12,21.5 Z", "#EAB308")
		},
		["globe"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#26EA580C", "#EA580C", 1.7),
			S("M12,3 C8,7 8,17 12,21 M12,3 C16,7 16,17 12,21 M3,12 H21 M4.5,7.5 H19.5 M4.5,16.5 H19.5", "#EA580C", 1.2)
		},
		["puzzle"] = new Layer[1] { F("M4,8.5 H8 A2.2,2.2 0 1 1 12.4,8.5 H16.5 V12.5 A2.2,2.2 0 1 1 16.5,16.9 V20.5 H4 Z", "#28A855F7", "#9333EA", 1.6) },
		["search"] = new Layer[2]
		{
			F(Ci(10.5, 10.5, 6.5), "#2838BDF8", "#0284C7", 2.0),
			S("M15.5,15.5 L21,21", "#0284C7", 2.2)
		},
		["play"] = new Layer[1] { F("M7,4.5 L19,12 L7,19.5 Z", "#059669", "#059669", 1.2) },
		["stop"] = new Layer[1] { F("M6,6 H18 V18 H6 Z", "#DC2626", "#DC2626", 1.2) },
		["clear"] = new Layer[1] { S("M6.5,6.5 L17.5,17.5 M17.5,6.5 L6.5,17.5", "#64748B", 2.0) },
		["save"] = new Layer[3]
		{
			F("M4,4 H16.5 L20,7.5 V20 H4 Z", "#2838BDF8", "#0284C7"),
			F("M7.5,4 H14 V9 H7.5 Z", "#0284C7"),
			S("M7.5,20 V14 H16.5 V20", "#0284C7", 1.3)
		},
		["temp"] = new Layer[3]
		{
			F("M9.5,13.17 V5 A2.5,2.5 0 0 1 14.5,5 V13.17 A5,5 0 1 0 9.5,13.17 Z", "#28EF4444", "#DC2626"),
			F(Ci(12.0, 17.5, 2.6), "#DC2626"),
			S("M12,8.5 V17", "#DC2626", 2.2)
		},
		["fan"] = new Layer[3]
		{
			F(Ci(12.0, 12.0, 9.5), "#2464748B", "#64748B", 1.4),
			F("M12,11 C9.4,9.4 9.6,5.4 12,3.8 C14.6,5.4 14.6,9.4 12,11 Z M12.87,12.5 C15.55,11.05 18.92,13.22 19.1,16.1 C16.42,17.55 12.95,15.55 12.87,12.5 Z M11.13,12.5 C11.05,15.55 7.48,17.38 4.9,16.1 C4.98,13.05 8.45,11.05 11.13,12.5 Z", "#2822D3EE", "#0891B2", 1.3),
			F(Ci(12.0, 12.0, 1.7), "#0891B2")
		},
		["volt"] = new Layer[1] { F("M13.5,2.5 L5,13.5 H11 L10,21.5 L19,10 H13 Z", "#33FACC15", "#D97706", 1.6) },
		["power"] = new Layer[3]
		{
			S("M8.5,3 V7 M15.5,3 V7", "#0284C7", 1.8),
			F("M5.5,7 H18.5 V12 A6.5,6.5 0 0 1 5.5,12 Z", "#2838BDF8", "#0284C7"),
			S("M12,18.5 V21.5", "#0284C7", 1.8)
		},
		["calendar"] = new Layer[5]
		{
			F("M3.5,5.5 H20.5 V20.5 H3.5 Z", "#28EF4444", "#DC2626", 1.6),
			F("M3.5,5.5 H20.5 V9.5 H3.5 Z", "#DC2626"),
			S("M8,3.5 V7 M16,3.5 V7", "#64748B", 1.8),
			F("M7,12.5 H11 V16.5 H7 Z", "#DC2626"),
			S("M13.5,13 H17 M13.5,16 H17", "#DC2626", 1.4)
		},
		["clock"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#2838BDF8", "#0284C7", 1.6),
			S("M12,7 V12 L15.5,14", "#0284C7", 1.9)
		},
		["stats"] = new Layer[4]
		{
			F("M4,12 H8 V20 H4 Z", "#2838BDF8", "#0284C7"),
			F("M10,7 H14 V20 H10 Z", "#2810B981", "#059669"),
			F("M16,3.5 H20 V20 H16 Z", "#28F59E0B", "#D97706"),
			S("M3,21.5 H21", "#64748B", 1.3)
		},
		["log"] = new Layer[2]
		{
			F("M3.5,4 H20.5 V20 H3.5 Z", "#2464748B", "#64748B"),
			S("M7,9.5 L10,12.5 L7,15.5 M12,15.5 H17", "#0284C7", 1.7)
		},
		["dash"] = new Layer[4]
		{
			F("M3,3 H10.5 V10.5 H3 Z", "#2838BDF8", "#0284C7"),
			F("M13.5,3 H21 V10.5 H13.5 Z", "#2810B981", "#059669"),
			F("M3,13.5 H10.5 V21 H3 Z", "#28F59E0B", "#D97706"),
			F("M13.5,13.5 H21 V21 H13.5 Z", "#28A855F7", "#9333EA")
		},
		["warn"] = new Layer[3]
		{
			F("M12,3 L22,20.5 H2 Z", "#28F59E0B", "#D97706"),
			S("M12,9.5 V14.5", "#D97706", 2.0),
			F(Ci(12.0, 17.5, 1.05), "#D97706")
		},
		["ok"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#2810B981", "#059669"),
			S("M7.5,12.2 L10.6,15.3 L16.5,8.9", "#059669", 2.0)
		},
		["err"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#28EF4444", "#DC2626"),
			S("M8.5,8.5 L15.5,15.5 M15.5,8.5 L8.5,15.5", "#DC2626", 2.0)
		},
		["na"] = new Layer[2]
		{
			F(Ci(12.0, 12.0, 9.0), "#2464748B", "#64748B"),
			S("M8,12 H16", "#64748B", 2.0)
		},
		["bench"] = new Layer[3]
		{
			S("M4,17 A8,8 0 0 1 20,17", "#64748B", 2.0),
			S("M12,17 L16,9.5", "#DC2626", 2.0),
			F(Ci(12.0, 17.0, 1.6), "#DC2626")
		},
		["tools"] = new Layer[3]
		{
			S("M4,7 H20 M4,17 H20", "#64748B", 1.6),
			F(Ci(9.0, 7.0, 2.4), "#2838BDF8", "#0284C7"),
			F(Ci(15.0, 17.0, 2.4), "#2810B981", "#059669")
		},
		["ai"] = new Layer[2]
		{
			F("M10,3 C10.7,7.8 12.6,9.7 17.4,10.4 C12.6,11.1 10.7,13 10,17.8 C9.3,13 7.4,11.1 2.6,10.4 C7.4,9.7 9.3,7.8 10,3 Z", "#28A855F7", "#9333EA"),
			F("M17.5,14 C17.8,16 18.5,16.7 20.5,17 C18.5,17.3 17.8,18 17.5,20 C17.2,18 16.5,17.3 14.5,17 C16.5,16.7 17.2,16 17.5,14 Z", "#2838BDF8", "#0284C7", 1.3)
		},
		["logo"] = new Layer[7]
		{
			F("M4,2 H20 A2,2 0 0 1 22,4 V20 A2,2 0 0 1 20,22 H4 A2,2 0 0 1 2,20 V4 A2,2 0 0 1 4,2 Z", "#071430", "#0284C7"),
			F("M4,2 H20 A2,2 0 0 1 22,4 V8.8 H2 V4 A2,2 0 0 1 4,2 Z", "#0284C7", "#0284C7", 1.2),
			S("M2.5,8.8 H21.5", "#7DD3FC", 1.1),
			S("M6.2,4.3 A1.5,1.5 0 1 1 6.19,4.3 M7.0,6.5 L8.1,7.5 M10.6,7.3 L11.8,4.2 L13.0,7.3 M11.0,6.4 H12.6", "#FFFFFF", 1.3),
			F("M17.8,2.2 L21.4,3.4 L21.1,6.8 C21.1,8.8 19.5,10.2 17.8,11.0 C16.1,10.2 14.5,8.8 14.5,6.8 L14.2,3.4 Z", "#059669", "#A7F3D0", 1.0),
			S("M16.1,6.5 L17.3,7.7 L19.7,5.1", "#FFFFFF"),
			S("M6.2,15.5 A2.2,2.0 0 1 1 10.5,14.5 V17.7 C10.5,19.3 9.1,20.1 7.2,20.1 M14.2,14.0 A2.0,1.6 0 1 1 18.3,14.0 A2.0,1.6 0 1 1 14.2,14.0 M13.9,17.8 A2.2,1.9 0 1 1 18.6,17.8 A2.2,1.9 0 1 1 13.9,17.8", "#FFFFFF", 2.0)
		}
	};

	private static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
	{
		["cpuicon"] = "cpu",
		["chip"] = "cpu",
		["ramicon"] = "ram",
		["memory"] = "ram",
		["gpuicon"] = "gpu",
		["thermometer"] = "temp",
		["sensor"] = "temp",
		["storage"] = "disk",
		["display"] = "disp",
		["alert"] = "warn",
		["alerttriangle"] = "warn",
		["bloatware"] = "trash",
		["delete"] = "trash",
		["rocket"] = "startup",
		["settings"] = "gear",
		["feedback"] = "idea",
		["restore"] = "undo",
		["pwr"] = "power",
		["browserext"] = "puzzle",
		["extension"] = "puzzle",
		["ext"] = "puzzle",
		["app"] = "apps",
		["store"] = "g:e719:#0078d4",
		["runtime"] = "g:e7b8:#7c3aed",
		["office"] = "g:e8a5:#d83b01"
	};

	private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>();

	public const string GlyphFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

	private static Layer F(string d, string fill, string stroke = null, double t = 1.5)
	{
		return new Layer
		{
			Data = d,
			Fill = fill,
			Stroke = stroke,
			Thick = t
		};
	}

	private static Layer S(string d, string stroke, double t = 1.5)
	{
		return new Layer
		{
			Data = d,
			Stroke = stroke,
			Thick = t
		};
	}

	private static string Ci(double cx, double cy, double r)
	{
		return $"M{f(cx - r)},{f(cy)} A{f(r)},{f(r)} 0 1 1 {f(cx + r)},{f(cy)} A{f(r)},{f(r)} 0 1 1 {f(cx - r)},{f(cy)} Z";
		static string f(double v)
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
	}

	public static ImageSource Get(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			key = "info";
		}
		key = key.ToLowerInvariant();
		if (Alias.TryGetValue(key, out var value))
		{
			key = value;
		}
		if (key.StartsWith("g:", StringComparison.Ordinal))
		{
			return GlyphIcon(key);
		}
		if (!Defs.ContainsKey(key))
		{
			key = "info";
		}
		if (Cache.TryGetValue(key, out var value2))
		{
			return value2;
		}
		DrawingGroup drawingGroup = new DrawingGroup();
		drawingGroup.Children.Add(new GeometryDrawing(Brushes.Transparent, null, Geometry.Parse("M0,0 H24 V24 H0 Z")));
		Layer[] array = Defs[key];
		foreach (Layer layer in array)
		{
			Brush brush = ((layer.Fill == null) ? null : Frozen((Color)ColorConverter.ConvertFromString(layer.Fill)));
			Pen pen = null;
			if (layer.Stroke != null)
			{
				pen = new Pen(Frozen((Color)ColorConverter.ConvertFromString(layer.Stroke)), layer.Thick)
				{
					StartLineCap = PenLineCap.Round,
					EndLineCap = PenLineCap.Round,
					LineJoin = PenLineJoin.Round
				};
				pen.Freeze();
			}
			Geometry geometry = Geometry.Parse(layer.Data);
			geometry.Freeze();
			drawingGroup.Children.Add(new GeometryDrawing(brush, pen, geometry));
		}
		drawingGroup.Freeze();
		DrawingImage drawingImage = new DrawingImage(drawingGroup);
		drawingImage.Freeze();
		Cache[key] = drawingImage;
		return drawingImage;
	}

	private static Brush Frozen(Color c)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(c);
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private static ImageSource GlyphIcon(string key)
	{
		if (Cache.TryGetValue(key, out var value))
		{
			return value;
		}
		try
		{
			string[] array = key.Split(':');
			int utf = int.Parse(array[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			Color c = (Color)ColorConverter.ConvertFromString((array.Length > 2) ? array[2] : "#0284C7");
			FormattedText formattedText = new FormattedText(char.ConvertFromUtf32(utf), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 18.0, Frozen(c), 1.0);
			Geometry geometry = formattedText.BuildGeometry(new Point((24.0 - formattedText.Width) / 2.0, (24.0 - formattedText.Height) / 2.0));
			geometry.Freeze();
			DrawingGroup drawingGroup = new DrawingGroup();
			drawingGroup.Children.Add(new GeometryDrawing(Brushes.Transparent, null, Geometry.Parse("M0,0 H24 V24 H0 Z")));
			drawingGroup.Children.Add(new GeometryDrawing(Frozen(c), null, geometry));
			drawingGroup.Freeze();
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return Cache[key] = drawingImage;
		}
		catch (Exception)
		{
			return Get("info");
		}
	}
}
