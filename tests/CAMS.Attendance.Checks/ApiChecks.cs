using CAMS.Application.Attendance.DTOs;
using CAMS.Application.Event.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms.Services;
using System.Text.Json;

internal static partial class Program
{
	private static async Task ApiContractsAsync()
	{
		using (var server = new HttpStub(request =>
		{
			if (request.Target == $"/api/v1/attendance/event/{EventId}") return TestResponse.Json(Page(Row(Recorded(AttendanceAction.TimeOut))));
			if (request.Target == "/api/v1/attendance/fingerprint/references") return TestResponse.Json(References());
			var body = request.Read<RecordFingerprintAttendanceRequest>();
			Assert(request.Method == "POST" && request.Target == "/api/v1/attendance/fingerprint", "Record must use the fingerprint attendance POST endpoint.");
			Assert(body.EventId == EventId && body.MemberId == AnaId && body.Action == AttendanceAction.TimeOut, "Record must send the selected event, identified member, and operator action.");
			using var json = JsonDocument.Parse(request.Body);
			Assert(!json.RootElement.TryGetProperty("Template", out _), "Attendance must identify locally instead of transmitting fingerprint templates.");
			return TestResponse.Json(Recorded(body.Action));
		}))
		using (var api = CreateApi(server.BaseUrl))
		{
			var service = new AttendanceApiService(api);
			var page = await service.GetByEventAsync(EventId);
			Assert(page.Event.Name == "Sunday Service (test data)" && page.Attendances.Single().TimeOut == TimeOut, "Raw attendance page must retain event and attendance data.");
			var references = await service.GetFingerprintReferencesAsync();
			Assert(references.Count == 3 && references[0].MemberId == AnaId && references[1].MemberId == AnaId, "All enrolled fingers must remain available for local identification.");
			Assert(references[0].Template.SequenceEqual(new byte[] { 0, 1, 127, 255 }), "Reference base64 must decode into the exact SDK template bytes.");
			var result = await service.RecordFingerprintAttendanceAsync(EventId, AnaId, AttendanceAction.TimeOut);
			Assert(result.MemberId == AnaId && result.TimeOut == TimeOut, "Raw record response must retain attendance timestamps.");
		}

		using (var server = new HttpStub(_ => TestResponse.Error(409, "Cannot time out before time in.")))
		using (var api = CreateApi(server.BaseUrl))
		{
			var error = await ThrowsAsync<InvalidOperationException>(() => new AttendanceApiService(api).RecordFingerprintAttendanceAsync(EventId, AnaId, AttendanceAction.TimeOut));
			Assert(error.Message.Contains("Cannot time out before time in.", StringComparison.Ordinal), "Server attendance errors must remain actionable.");
		}
		using (var server = new HttpStub(_ => TestResponse.Json(new[] { new FingerprintReferenceResponse { MemberId = AnaId, Template = [] } })))
		using (var api = CreateApi(server.BaseUrl))
		{
			await ThrowsAsync<InvalidOperationException>(() => new AttendanceApiService(api).GetFingerprintReferencesAsync());
		}
		using (var server = new HttpStub(_ =>
		{
			var result = Recorded(AttendanceAction.TimeIn, BenId);
			return TestResponse.Json(result);
		}))
		using (var api = CreateApi(server.BaseUrl))
		{
			await ThrowsAsync<InvalidOperationException>(() => new AttendanceApiService(api).RecordFingerprintAttendanceAsync(EventId, AnaId, AttendanceAction.TimeIn));
		}
		using (var server = new HttpStub(_ =>
		{
			var page = Page();
			page.Event.Id = Guid.NewGuid();
			return TestResponse.Json(page);
		}))
		using (var api = CreateApi(server.BaseUrl))
		{
			await ThrowsAsync<InvalidOperationException>(() => new AttendanceApiService(api).GetByEventAsync(EventId));
		}
		await EventPaginationAsync();
	}

	private static async Task EventPaginationAsync()
	{
		using var server = new HttpStub(request =>
		{
			Assert(request.Method == "GET" && request.Target.StartsWith("/api/v1/events?", StringComparison.Ordinal), "Event list must request paged events.");
			var query = request.Target.Split('?', 2)[1].Split('&').Select(item => item.Split('=', 2))
				.ToDictionary(item => item[0], item => item[1], StringComparer.OrdinalIgnoreCase);
			var page = int.Parse(query["page"]);
			var pageSize = int.Parse(query["pageSize"]);
			var items = Enumerable.Range((page - 1) * pageSize, page == 1 ? pageSize : 1)
				.Select(index => new EventResponse { Id = Guid.NewGuid(), Name = $"Event {index}", EventDate = new DateOnly(2026, 11, 29) }).ToArray();
			return TestResponse.Json(new { items, totalCount = pageSize + 1, page, pageSize });
		});
		using var api = CreateApi(server.BaseUrl);
		var events = await new EventApiService(api).GetEventsAsync();
		Assert(server.Requests.Count == 2 && events.Count == 101, "Today's event source must load every page rather than silently limit event selection.");
	}
}
