namespace CAMS.Application.Attendance.DTOs;

public sealed class AttendanceMemberResponse
{
	public Guid Id { get; set; }

	public string FullName { get; set; } = string.Empty;

	public string MobileNumber { get; set; } = string.Empty;

	public bool IsActive { get; set; }
}
