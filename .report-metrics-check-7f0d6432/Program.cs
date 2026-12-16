using System.Collections;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using CAMS.Domain.Entities;
using CAMS.Domain.Enums;
using CAMS.Infrastructure.Data;
using CAMS.Infrastructure.Repositories;
using CAMS.Application.Report.DTOs;

var utcStart = new DateTime(2026, 12, 1, 16, 30, 0, DateTimeKind.Utc); // Dec 2 00:30 Manila.
var before = MemberAt("Before", utcStart.AddSeconds(-1));
var exact = MemberAt("Exact", utcStart);
var after = MemberAt("After", utcStart.AddSeconds(1));
var inactive = MemberAt("Inactive", utcStart.AddYears(-1)); inactive.IsActive = false;
var missed = MemberAt("Missed", utcStart.AddDays(-1));
var partial = MemberAt("Partial", utcStart.AddDays(-1));
var completed = EventOn(new DateOnly(2026, 12, 2), new TimeOnly(0, 30), EventStatus.Completed);
var second = EventOn(new DateOnly(2026, 12, 3), new TimeOnly(9, 0), EventStatus.Completed);
var ongoing = EventOn(new DateOnly(2026, 12, 4), new TimeOnly(9, 0), EventStatus.Ongoing);
var cancelled = EventOn(new DateOnly(2026, 12, 4), new TimeOnly(12, 0), EventStatus.Cancelled);
var outside = EventOn(new DateOnly(2027, 1, 1), new TimeOnly(9, 0), EventStatus.Completed);
var members = new[] { before, exact, after, inactive, missed, partial };
var events = new[] { completed, second, ongoing, cancelled, outside };
var attendances = new[] {
    Attend(before, completed), Attend(exact, completed), Attend(after, completed), Attend(inactive, completed), Attend(partial, completed, false),
    Attend(before, second), Attend(before, ongoing), Attend(before, cancelled), Attend(before, outside)
};
using var context = new FixtureContext(members, events, attendances);
var repository = new ReportRepository(context);
var from = new DateOnly(2026, 12, 1); var to = new DateOnly(2026, 12, 31);
var memberRows = await repository.GetMemberAttendanceCountAsync(from, to, null, null);
Check(memberRows.Count == members.Length, "all members retained including zero attendance");
Check(memberRows.All(row => row.TotalEvents == 2), "only completed events in period enter denominator");
var beforeRow = memberRows.Single(row => row.MemberId == before.Id);
Check(beforeRow.AttendanceCount == 2 && beforeRow.AttendanceRate == 100m, "completed full attendance only counted");
Check(memberRows.Single(row => row.MemberId == partial.Id).AttendanceCount == 0, "time-in without time-out excluded");
Check(memberRows.Single(row => row.MemberId == missed.Id).AttendanceRate == 0m, "missed events reduce rate");
Check(memberRows.Single(row => row.MemberId == exact.Id).AttendanceRate == 50m, "1 of 2 events produces 50 percent");
Check((await repository.GetMemberAttendanceCountAsync(from, to, 2, 2)).Single().MemberId == before.Id, "min and max use corrected count");
Check((await repository.GetMemberAttendanceCountAsync(from, to, 0, 0)).Count == 2, "zero count filter retains missed and partial members");
var empty = await repository.GetMemberAttendanceCountAsync(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), null, null);
Check(empty.All(row => row.TotalEvents == 0 && row.AttendanceCount == 0 && row.AttendanceRate == 0m), "empty period has safe zero percentages");
var eventRows = await repository.GetEventAttendanceSummaryAsync(from, to);
Check(eventRows.Count == 2, "summary only contains completed events in period");
var first = eventRows.Single(row => row.EventId == completed.Id);
Check(first.TotalRegisteredMembers == 5, "registration cutoff includes before/exact and excludes after start across UTC day boundary");
Check(first.TotalAttendance == 3 && first.AttendanceRate == 60m, "only full eligible attendance counted including inactive historical member");
Check(eventRows.Single(row => row.EventId == second.Id).TotalRegisteredMembers == 6, "later event sees later registration");
Check(eventRows.Single(row => row.EventId == second.Id).AttendanceRate == 16.7m, "rate rounds to one decimal");
Check((await repository.GetEventAttendanceSummaryAsync(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31))).Count == 0, "no summary rows outside period");
Check(new MemberAttendanceCountReportResponse { TotalEvents = 10, AttendanceCount = 5 }.AttendanceRate == 50m, "5 of 10 example");
Check(new EventAttendanceSummaryReportResponse().AttendanceRate == 0m, "zero registered denominator safe");

var options = new DbContextOptionsBuilder<CAMSDBContext>().UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=Unused;Trusted_Connection=True;TrustServerCertificate=True").Options;
using var sqlContext = new CAMSDBContext(options);
var summarySql = sqlContext.Events.Where(e => e.Status == EventStatus.Completed && e.EventDate >= from && e.EventDate <= to)
    .Select(e => new { e.Id, e.Name, e.EventDate, StartUtc = e.EventDate.ToDateTime(e.StartTime).AddHours(-8) })
    .Select(e => new EventAttendanceSummaryReportResponse { EventId = e.Id, EventName = e.Name, EventDate = e.EventDate,
        TotalRegisteredMembers = sqlContext.Members.Count(m => m.CreatedAt <= e.StartUtc),
        TotalAttendance = sqlContext.Attendances.Count(a => a.EventId == e.Id && a.TimeOut.HasValue && a.Member.CreatedAt <= e.StartUtc) }).ToQueryString();
Check(summarySql.Contains("DATETIME2FROMPARTS") && summarySql.Contains("DATEADD(hour"), "SQL Server combines local event date/time and converts cutoff to UTC");
Check(summarySql.Contains("[TimeOut] IS NOT NULL"), "SQL Server filters incomplete attendance");
Check(summarySql.Contains("[CreatedAt] <=") && summarySql.Contains("[Status] = 3"), "SQL Server applies historical registration and completed filters");
var memberSql = sqlContext.Members.Select(m => new { m.Id, Count = sqlContext.Attendances.Count(a => a.MemberId == m.Id && a.TimeOut.HasValue && a.Event.Status == EventStatus.Completed && a.Event.EventDate >= from && a.Event.EventDate <= to) }).ToQueryString();
Check(memberSql.Contains("[TimeOut] IS NOT NULL") && memberSql.Contains("[Status] = 3") && memberSql.Contains("[MemberId] ="), "SQL Server translates corrected member aggregate");
Console.WriteLine($"Passed {checks} report metric checks.");

Member MemberAt(string name, DateTime created) => new() { FirstName = name, LastName = "Member", MobileNumber = name, CreatedAt = created, IsActive = true };
Event EventOn(DateOnly date, TimeOnly start, EventStatus status) => new() { Name = status + " " + date, EventDate = date, StartTime = start, Status = status };
Attendance Attend(Member member, Event e, bool full = true) => new() { Member = member, MemberId = member.Id, Event = e, EventId = e.Id, TimeIn = utcStart, TimeOut = full ? utcStart.AddHours(1) : null };
void Check(bool success, string description) { if (!success) throw new Exception(description); checks++; }

partial class Program { static int checks; }
sealed class FixtureContext : CAMSDBContext
{
    readonly Dictionary<Type, object> sets;
    public FixtureContext(IEnumerable<Member> members, IEnumerable<Event> events, IEnumerable<Attendance> attendance) : base(new DbContextOptionsBuilder<CAMSDBContext>().Options)
        => sets = new() { [typeof(Member)] = new AsyncSet<Member>(members), [typeof(Event)] = new AsyncSet<Event>(events), [typeof(Attendance)] = new AsyncSet<Attendance>(attendance) };
    public override DbSet<TEntity> Set<TEntity>() => (DbSet<TEntity>)sets[typeof(TEntity)];
}
sealed class AsyncSet<T> : DbSet<T>, IQueryable<T>, IAsyncEnumerable<T> where T : class
{
    readonly IQueryable<T> data;
    public AsyncSet(IEnumerable<T> source) => data = source.AsQueryable();
    Type IQueryable.ElementType => data.ElementType;
    Expression IQueryable.Expression => data.Expression;
    IQueryProvider IQueryable.Provider => new AsyncProvider(data.Provider);
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => data.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => data.GetEnumerator();
    IAsyncEnumerator<T> IAsyncEnumerable<T>.GetAsyncEnumerator(CancellationToken cancellationToken) => new AsyncEnumerator<T>(data.GetEnumerator());
}
sealed class AsyncQuery<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
{
    public AsyncQuery(Expression expression) : base(expression) { }
    IQueryProvider IQueryable.Provider => new AsyncProvider(this);
    public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new AsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
}
sealed class AsyncProvider(IQueryProvider inner) : IAsyncQueryProvider
{
    public IQueryable CreateQuery(Expression expression) => (IQueryable)Activator.CreateInstance(typeof(AsyncQuery<>).MakeGenericType(expression.Type.GetGenericArguments()[0]), expression)!;
    public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new AsyncQuery<TElement>(expression);
    public object? Execute(Expression expression) => inner.Execute(expression);
    public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);
    public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        => (TResult)typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(typeof(TResult).GetGenericArguments()[0]).Invoke(null, [inner.Execute(expression)])!;
}
sealed class AsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
{
    public T Current => inner.Current;
    public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    public ValueTask DisposeAsync() { inner.Dispose(); return ValueTask.CompletedTask; }
}
