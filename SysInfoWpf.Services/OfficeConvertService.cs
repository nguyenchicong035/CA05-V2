using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Office;

namespace SysInfoWpf.Services;

public static class OfficeConvertService
{
	public static bool IsAvailable(OfficeConvApp app)
	{
		if (app != OfficeConvApp.None)
		{
			return Type.GetTypeFromProgID(ProgId(app)) != null;
		}
		return false;
	}

	private static string ProgId(OfficeConvApp app)
	{
		return app switch
		{
			OfficeConvApp.Word => "Word.Application", 
			OfficeConvApp.Excel => "Excel.Application", 
			_ => "PowerPoint.Application", 
		};
	}

	public static Task<List<OfficeConvResult>> ConvertAsync(IReadOnlyList<string> files, bool toPdf, Action<int, int, string> progress, CancellationToken ct)
	{
		TaskCompletionSource<List<OfficeConvResult>> tcs = new TaskCompletionSource<List<OfficeConvResult>>();
		Thread thread = new Thread(() =>
		{
			try
			{
				tcs.SetResult(Run(files, toPdf, progress, ct));
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		thread.IsBackground = true;
		thread.Name = "OfficeConvert";
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return tcs.Task;
	}

	private static List<OfficeConvResult> Run(IReadOnlyList<string> files, bool toPdf, Action<int, int, string> progress, CancellationToken ct)
	{
		List<OfficeConvResult> list = new List<OfficeConvResult>();
		Dictionary<OfficeConvApp, object> dictionary = new Dictionary<OfficeConvApp, object>();
		try
		{
			for (int i = 0; i < files.Count; i++)
			{
				string text = files[i];
				if (ct.IsCancellationRequested)
				{
					list.Add(new OfficeConvResult(text, "", "cancelled"));
					continue;
				}
				progress?.Invoke(i, files.Count, text);
				OfficeConvApp officeConvApp = OfficeConvertLogic.AppFor(text);
				if (OfficeConvertLogic.Plan(text, toPdf) == null)
				{
					list.Add(new OfficeConvResult(text, "", "skip"));
					continue;
				}
				try
				{
					if (!dictionary.TryGetValue(officeConvApp, out dynamic value))
					{
						if (officeConvApp == OfficeConvApp.PowerPoint && PowerPointRunning())
						{
							throw new InvalidOperationException("app-open");
						}
						value = Activator.CreateInstance(Type.GetTypeFromProgID(ProgId(officeConvApp)) ?? throw new InvalidOperationException("no-app"));
						int num = -1;
						try
						{
							value.AutomationSecurity = 3;
							num = (int)value.AutomationSecurity;
						}
						catch
						{
						}
						if (num != 3)
						{
							try
							{
								value.Quit();
							}
							catch
							{
							}
							try
							{
								Marshal.FinalReleaseComObject(value);
							}
							catch
							{
							}
							throw new InvalidOperationException("macro-policy");
						}
						if (officeConvApp == OfficeConvApp.Word)
						{
							try
							{
								value.WordBasic.DisableAutoMacros(1);
							}
							catch
							{
							}
						}
						if (officeConvApp == OfficeConvApp.Excel)
						{
							try
							{
								value.EnableEvents = false;
							}
							catch
							{
							}
						}
						try
						{
							value.DisplayAlerts = ((officeConvApp == OfficeConvApp.Word) ? ((object)0) : ((object)false));
						}
						catch
						{
						}
						if (officeConvApp != OfficeConvApp.PowerPoint)
						{
							try
							{
								value.Visible = false;
							}
							catch
							{
							}
						}
						dictionary[officeConvApp] = (object)value;
					}
					list.Add(new OfficeConvResult(text, OfficeConvertService.ConvertOne(officeConvApp, value, text, toPdf), ""));
				}
				catch (Exception ex)
				{
					Diag.Log("OfficeConvert", "Warn", text, ex);
					list.Add(new OfficeConvResult(text, "", (ex is COMException ex2) ? $"0x{ex2.HResult:X8}" : ex.Message));
				}
			}
			progress?.Invoke(files.Count, files.Count, "");
		}
		finally
		{
			foreach (dynamic value2 in dictionary.Values)
			{
				try
				{
					value2.Quit();
				}
				catch
				{
				}
				try
				{
					Marshal.FinalReleaseComObject(value2);
				}
				catch
				{
				}
			}
		}
		return list;
	}

	private static bool PowerPointRunning()
	{
		Process[] processesByName = Process.GetProcessesByName("POWERPNT");
		Process[] array = processesByName;
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Dispose();
		}
		return processesByName.Length != 0;
	}

	private static string ConvertOne(OfficeConvApp app, dynamic a, string f, bool toPdf)
	{
		switch (app)
		{
		case OfficeConvApp.Word:
		{
			dynamic val3 = a.Documents.Open(FileName: f, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: false);
			try
			{
				bool hasMacros3 = false;
				try
				{
					hasMacros3 = val3.HasVBProject;
				}
				catch
				{
				}
				OfficeConvPlan officeConvPlan3 = OfficeConvertLogic.Plan(f, toPdf, hasMacros3);
				string text3 = OfficeConvertLogic.OutputPath(f, officeConvPlan3.OutExt, File.Exists);
				if (!officeConvPlan3.Pdf)
				{
					val3.SaveAs2(FileName: text3, FileFormat: officeConvPlan3.Format, AddToRecentFiles: false);
				}
				else
				{
					val3.ExportAsFixedFormat(OutputFileName: text3, ExportFormat: officeConvPlan3.Format);
				}
				return text3;
			}
			finally
			{
				try
				{
					val3.Close(SaveChanges: 0);
				}
				catch
				{
				}
				Marshal.FinalReleaseComObject(val3);
			}
		}
		case OfficeConvApp.Excel:
		{
			dynamic val2 = a.Workbooks.Open(Filename: f, UpdateLinks: 0, ReadOnly: true, AddToMru: false);
			try
			{
				bool hasMacros2 = false;
				try
				{
					hasMacros2 = val2.HasVBProject;
				}
				catch
				{
				}
				OfficeConvPlan officeConvPlan2 = OfficeConvertLogic.Plan(f, toPdf, hasMacros2);
				string text2 = OfficeConvertLogic.OutputPath(f, officeConvPlan2.OutExt, File.Exists);
				if (!officeConvPlan2.Pdf)
				{
					val2.SaveAs(Filename: text2, FileFormat: officeConvPlan2.Format, AddToMru: false);
				}
				else
				{
					val2.ExportAsFixedFormat(Type: 0, Filename: text2);
				}
				return text2;
			}
			finally
			{
				try
				{
					val2.Close(SaveChanges: false);
				}
				catch
				{
				}
				Marshal.FinalReleaseComObject(val2);
			}
		}
		default:
		{
			dynamic val = a.Presentations.Open(FileName: f, ReadOnly: -1, Untitled: 0, WithWindow: 0);
			try
			{
				bool hasMacros = false;
				try
				{
					hasMacros = val.HasVBProject;
				}
				catch
				{
				}
				OfficeConvPlan officeConvPlan = OfficeConvertLogic.Plan(f, toPdf, hasMacros);
				string text = OfficeConvertLogic.OutputPath(f, officeConvPlan.OutExt, File.Exists);
				val.SaveAs(FileName: text, FileFormat: officeConvPlan.Format);
				return text;
			}
			finally
			{
				try
				{
					val.Close();
				}
				catch
				{
				}
				Marshal.FinalReleaseComObject(val);
			}
		}
		}
	}
}
