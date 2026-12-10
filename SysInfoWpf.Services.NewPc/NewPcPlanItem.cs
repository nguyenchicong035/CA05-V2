namespace SysInfoWpf.Services.NewPc;

public sealed record NewPcPlanItem(NewPcPlanGroup Group, string NameVi, string NameEn, string SourceVi, string SourceEn, NewPcPlanStatus Status, string ReasonVi = "", string ReasonEn = "", bool FailedDownload = false, bool Apply = false, bool Stopped = false)
{
	public bool Active
	{
		get
		{
			NewPcPlanStatus status = Status;
			if ((uint)(status - 1) <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	public bool Finished
	{
		get
		{
			bool flag = !Stopped;
			if (flag)
			{
				NewPcPlanStatus status = Status;
				bool flag2 = ((status == NewPcPlanStatus.Done || (uint)(status - 5) <= 1u) ? true : false);
				flag = flag2;
			}
			return flag;
		}
	}
}
