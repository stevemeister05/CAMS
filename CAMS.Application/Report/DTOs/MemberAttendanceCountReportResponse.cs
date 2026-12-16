namespace CAMS.Application.Report.DTOs;

public sealed class MemberAttendanceCountReportResponse
{
	public Guid MemberId { get; set; }

	public string MemberName { get; set; } =
		string.Empty;

	public int TotalEvents { get; set; }

	public int AttendanceCount { get; set; }

	public decimal AttendanceRate =>
		TotalEvents == 0
			? 0m
			: Math.Round(
				100m * AttendanceCount / TotalEvents,
				1,
				MidpointRounding.AwayFromZero);
}
