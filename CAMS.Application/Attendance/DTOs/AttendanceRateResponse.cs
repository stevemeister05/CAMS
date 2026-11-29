namespace CAMS.Application.Attendance.DTOs;

public class AttendanceRateResponse
{
	public int CompletedEventCount { get; set; }

	public int AttendedEventCount { get; set; }

	public decimal AttendanceRate =>
		CompletedEventCount == 0
			? 0m
			: Math.Round(
				100m * AttendedEventCount / CompletedEventCount,
				1,
				MidpointRounding.AwayFromZero);
}
