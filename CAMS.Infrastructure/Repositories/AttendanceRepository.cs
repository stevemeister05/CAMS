using CAMS.Application.Attendance;
using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Entities;
using CAMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CAMS.Infrastructure.Data.Repositories;

public class AttendanceRepository
	: IAttendanceRepository
{
	private readonly CAMSDBContext _context;

	public AttendanceRepository(
		CAMSDBContext context)
	{
		_context = context;
	}

	public async Task<Domain.Entities.Attendance?> GetByIdAsync(
		Guid id,
		CancellationToken cancellationToken = default)
	{
		return await _context.Attendances
			.FirstOrDefaultAsync(
				x => x.Id == id,
				cancellationToken);
	}

	public async Task<IReadOnlyList<Attendance>> GetByEventAsync(
		Guid eventId,
		CancellationToken cancellationToken = default)
	{
		return await _context.Attendances
			.AsNoTracking()
			.Include(x => x.Member)
			.Where(x => x.EventId == eventId)
			.OrderBy(x => x.TimeIn)
			.ToListAsync(cancellationToken);
	}

	public async Task<Domain.Entities.Attendance?> GetByMemberAndEventAsync(
		Guid memberId,
		Guid eventId,
		CancellationToken cancellationToken = default)
	{
		return await _context.Attendances
			.FirstOrDefaultAsync(
				x =>
					x.MemberId == memberId &&
					x.EventId == eventId,
				cancellationToken);
	}

	public async Task<IReadOnlyList<Domain.Entities.Attendance>> GetByMemberAsync(
		Guid memberId,
		CancellationToken cancellationToken = default)
	{
		return await _context.Attendances
			.AsNoTracking()
			.Include(x =>
				x.Event)
			.Where(x =>
				x.MemberId == memberId)
			.OrderByDescending(x =>
				x.Event.EventDate)
			.ThenByDescending(x =>
				x.TimeIn)
			.ToListAsync(
				cancellationToken);
	}

	public async Task<IReadOnlyList<EventTypeAttendanceRateResponse>> GetMemberAttendanceRatesAsync(
		Guid memberId,
		CancellationToken cancellationToken = default)
	{
		return await _context.Events
			.AsNoTracking()
			.Where(x => x.Status == EventStatus.Completed)
			.GroupBy(x => x.Type)
			.Select(group => new EventTypeAttendanceRateResponse
			{
				EventType = group.Key,
				CompletedEventCount = group.Count(),
				// TimeIn is required; an event counts only once and only after time-out.
				AttendedEventCount = group.Count(x => _context.Attendances.Any(attendance =>
					attendance.EventId == x.Id &&
					attendance.MemberId == memberId &&
					attendance.TimeOut != null))
			})
			.ToListAsync(cancellationToken);
	}

	public async Task AddAsync(
		Domain.Entities.Attendance attendance,
		CancellationToken cancellationToken = default)
	{
		await _context.Attendances.AddAsync(
			attendance,
			cancellationToken);
	}

	public void Update(
		Domain.Entities.Attendance attendance)
	{
		_context.Attendances.Update(
			attendance);
	}

	public void Delete(
		Domain.Entities.Attendance attendance)
	{
		_context.Attendances.Remove(
			attendance);
	}
}
