namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class AvailabilityResult
{
	public AvailabilityError Error;

	public string Detail = "";

	public string Kid = "";

	public AvailabilityDoc Doc;

	public bool Ok => Error == AvailabilityError.None;
}
