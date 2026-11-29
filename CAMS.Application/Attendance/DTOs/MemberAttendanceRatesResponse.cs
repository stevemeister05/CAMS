namespace CAMS.Application.Attendance.DTOs;

public sealed class MemberAttendanceRatesResponse
{
	public AttendanceRateResponse Overall { get; set; } = new();

	public IReadOnlyList<EventTypeAttendanceRateResponse> ByEventType { get; set; } = [];
}
