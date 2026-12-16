using CAMS.Application.Report;
using CAMS.Application.Report.DTOs;
using CAMS.Domain.Enums;
using CAMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CAMS.Infrastructure.Repositories;

public sealed class ReportRepository
	: IReportRepository
{
	private static readonly TimeZoneInfo PhilippineTimeZone =
		TimeZoneInfo.FindSystemTimeZoneById(
			OperatingSystem.IsWindows()
				? "Singapore Standard Time"
				: "Asia/Manila");

	private readonly CAMSDBContext
		_dbContext;


	public ReportRepository(
		CAMSDBContext dbContext)
	{
		_dbContext =
			dbContext;
	}


	public async Task<
		IReadOnlyList<Domain.Entities.Attendance>>
		GetMemberAttendanceAsync(
			DateOnly dateFrom,
			DateOnly dateTo,
			CancellationToken cancellationToken = default)
	{
		return await _dbContext.Attendances
			.AsNoTracking()
			.Include(x =>
				x.Member)
			.Include(x =>
				x.Event)
			.Where(x =>
				x.Event.EventDate >= dateFrom &&
				x.Event.EventDate <= dateTo)
			.OrderBy(x =>
				x.Event.EventDate)
			.ThenBy(x =>
				x.Event.Name)
			.ThenBy(x =>
				x.Member.LastName)
			.ThenBy(x =>
				x.Member.FirstName)
			.ToListAsync(
				cancellationToken);
	}

	public async Task<IReadOnlyList<MemberAttendanceCountReportResponse>> GetMemberAttendanceCountAsync(
		DateOnly dateFrom,
		DateOnly dateTo,
		int? minimumCount,
		int? maximumCount,
		CancellationToken cancellationToken = default)
	{
		var totalEvents = await _dbContext.Events
			.CountAsync(
				@event =>
					@event.Status == EventStatus.Completed &&
					@event.EventDate >= dateFrom &&
					@event.EventDate <= dateTo,
				cancellationToken);

		var query =
			_dbContext.Members
				.AsNoTracking()
				.Select(member =>
					new
					{
						Member =
							member,

						AttendanceCount =
							_dbContext.Attendances.Count(
								attendance =>
									attendance.MemberId == member.Id &&
									attendance.TimeOut.HasValue &&
									attendance.Event.Status == EventStatus.Completed &&
									attendance.Event.EventDate >=
										dateFrom &&
									attendance.Event.EventDate <=
										dateTo)
					});


		if (minimumCount.HasValue)
		{
			query =
				query.Where(x =>
					x.AttendanceCount >=
					minimumCount.Value);
		}


		if (maximumCount.HasValue)
		{
			query =
				query.Where(x =>
					x.AttendanceCount <=
					maximumCount.Value);
		}


		var results =
			await query
				.OrderByDescending(x =>
					x.AttendanceCount)
				.ThenBy(x =>
					x.Member.LastName)
				.ThenBy(x =>
					x.Member.FirstName)
				.ToListAsync(
					cancellationToken);


		return results
			.Select(x =>
				new MemberAttendanceCountReportResponse
				{
					MemberId =
						x.Member.Id,

					MemberName =
						x.Member
							.GetFullNameLastFirst(),

					TotalEvents =
						totalEvents,

					AttendanceCount =
						x.AttendanceCount
				})
			.ToList();
	}

	public async Task< IReadOnlyList<EventAttendanceSummaryReportResponse>> GetEventAttendanceSummaryAsync(
		DateOnly dateFrom,
		DateOnly dateTo,
		CancellationToken cancellationToken = default)
	{
		// Member creation is stored in UTC; event dates and times use chapel time.
		var utcOffsetHours = PhilippineTimeZone.BaseUtcOffset.TotalHours;

		return await _dbContext.Events
			.AsNoTracking()
			.Where(@event =>
				@event.EventDate >= dateFrom &&
				@event.EventDate <= dateTo
				&& @event.Status == EventStatus.Completed)
			.OrderBy(@event =>
				@event.EventDate)
			.ThenBy(@event =>
				@event.StartTime)
			.ThenBy(@event =>
				@event.Name)
			.Select(@event => new
			{
				@event.Id,
				@event.Name,
				@event.EventDate,
				StartUtc = @event.EventDate.ToDateTime(@event.StartTime)
					.AddHours(-utcOffsetHours)
			})
			.Select(@event =>
				new EventAttendanceSummaryReportResponse
				{
					EventId =
						@event.Id,

					EventName =
						@event.Name,

					EventDate =
						@event.EventDate,

					TotalRegisteredMembers =
						_dbContext.Members.Count(member =>
							member.CreatedAt <= @event.StartUtc),

					TotalAttendance =
						_dbContext.Attendances.Count(
							attendance =>
								attendance.EventId == @event.Id &&
								attendance.TimeOut.HasValue &&
								attendance.Member.CreatedAt <= @event.StartUtc)
				})
			.ToListAsync(
				cancellationToken);
	}
}
