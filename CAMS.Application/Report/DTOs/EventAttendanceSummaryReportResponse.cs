namespace CAMS.Application.Report.DTOs;

public sealed class EventAttendanceSummaryReportResponse
{
	public Guid EventId { get; set; }

	public string EventName { get; set; } =
		string.Empty;

	public DateOnly EventDate { get; set; }

	public int TotalRegisteredMembers { get; set; }

	public int TotalAttendance { get; set; }

	public decimal AttendanceRate =>
		TotalRegisteredMembers == 0
			? 0m
			: Math.Round(
				100m * TotalAttendance / TotalRegisteredMembers,
				1,
				MidpointRounding.AwayFromZero);
}
