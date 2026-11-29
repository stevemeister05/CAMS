using CAMS.Domain.Enums;

namespace CAMS.Application.Attendance.DTOs;

public sealed class EventTypeAttendanceRateResponse : AttendanceRateResponse
{
	public EventType EventType { get; set; }
}
