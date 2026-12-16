using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms.Api;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Services;
using System.Reflection;

internal static partial class Program
{
	private static readonly Guid EventId = Guid.NewGuid();
	private static readonly Guid AnaId = Guid.NewGuid();
	private static readonly Guid BenId = Guid.NewGuid();
	private static readonly Guid AttendanceId = Guid.NewGuid();
	private static readonly DateTime TimeIn = new(2026, 11, 29, 1, 0, 0, DateTimeKind.Utc);
	private static readonly DateTime TimeOut = TimeIn.AddHours(1);

	[STAThread]
	private static int Main()
	{
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		var failures = new List<Exception>();
		Application.ThreadException += (_, args) => failures.Add(args.Exception);
		using var host = new Form { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(1100, 650) };
		var result = 1;
		host.Shown += async (_, _) =>
		{
			try
			{
				await ApiContractsAsync();
				Console.WriteLine("PASS: Raw attendance/reference/record API contracts, validation, errors, and event pagination");
				await AttendanceFlowAsync(host);
				Console.WriteLine("PASS: Worker matches, no-match, in-flight/repeated dedupe, immediate row upsert, mode preservation, and feedback");
				await EmptyReferencesAsync(host);
				Console.WriteLine("PASS: Empty reference list does not start the scanner");
				await StopDuringRecordAsync(host);
				Console.WriteLine("PASS: Navigation waits for the pending record and ignores late scanner callbacks");
				Assert(failures.Count == 0, "Attendance UI produced an unhandled message-loop exception.");
				Console.WriteLine("All 4 attendance API/UI check groups passed.");
				result = 0;
			}
			catch (Exception exception)
			{
				Console.Error.WriteLine($"FAIL: {exception}");
			}
			finally { host.Close(); }
		};
		Application.Run(host);
		return result;
	}

	private static CamsApiClient CreateApi(string url) => new(new AppSettings { ApiBaseUrl = url });
	private static T Field<T>(object instance, string name) =>
		(T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
	private static async Task UntilAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (!condition())
		{
			if (DateTime.UtcNow >= deadline) throw new TimeoutException("Expected attendance UI state was not reached.");
			await Task.Delay(10);
		}
	}
	private static void Assert(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(message);
	}
	private static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
	{
		try { await action(); }
		catch (T exception) { return exception; }
		throw new InvalidOperationException($"Expected {typeof(T).Name}.");
	}
	private static AttendancePageResponse Page(params AttendanceListItemResponse[] rows) => new()
	{
		Event = new AttendanceEventResponse
		{
			Id = EventId, Name = "Sunday Service (test data)", EventDate = new DateOnly(2026, 11, 29),
			AttendanceTimeInStart = new TimeOnly(8, 0), AttendanceTimeInEnd = new TimeOnly(9, 30),
			AttendanceTimeOutStart = new TimeOnly(10, 0), AttendanceTimeOutEnd = new TimeOnly(11, 0)
		},
		QrAction = AttendanceAction.TimeIn,
		Attendances = rows
	};
	private static AttendanceResponse Recorded(AttendanceAction action, Guid? member = null) => new()
	{
		Id = AttendanceId, MemberId = member ?? AnaId, MemberName = "Ana Cruz (test data)", EventId = EventId,
		TimeIn = TimeIn, TimeInMethod = AttendanceMethod.Fingerprint, Action = action,
		TimeOut = action == AttendanceAction.TimeOut ? TimeOut : null,
		TimeOutMethod = action == AttendanceAction.TimeOut ? AttendanceMethod.Fingerprint : null
	};
	private static AttendanceListItemResponse Row(AttendanceResponse result) => new()
	{
		Id = result.Id, MemberId = result.MemberId, MemberName = result.MemberName,
		TimeIn = result.TimeIn, TimeOut = result.TimeOut
	};
	private static FingerprintReferenceResponse[] References() =>
		[new() { MemberId = AnaId, Template = [0, 1, 127, 255] }, new() { MemberId = AnaId, Template = [8, 9] }, new() { MemberId = BenId, Template = [3, 4] }];
}
