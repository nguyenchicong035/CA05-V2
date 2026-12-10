using System;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

internal static class SymptomRepairService
{
	private static readonly RealSymptomHost Host = new RealSymptomHost();

	public static RepairPlan Diagnose(Symptom kind)
	{
		return SymptomEngine.Diagnose(kind, Host);
	}

	public static RepairReport Execute(RepairPlan plan, Action<string> progress)
	{
		return SymptomEngine.Execute(plan, Host, progress);
	}
}
