using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms.Controls;
using CAMS.Winforms.Services;
using System.Drawing.Imaging;

internal static partial class Program
{
	private static async Task AttendanceFlowAsync(Form host)
	{
		var releaseFirstRecord = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		AttendanceResponse? saved = null;
		var posts = 0;
		using var server = new HttpStub(async request =>
		{
			if (request.Target == "/api/v1/attendance/fingerprint/references") return TestResponse.Json(References());
			if (request.Method == "GET")
			{
				var current = Volatile.Read(ref saved);
				return TestResponse.Json(current is null ? Page() : Page(Row(current)));
			}
			var record = request.Read<RecordFingerprintAttendanceRequest>();
			Assert(record.EventId == EventId, "Scanner record must retain the event being viewed.");
			var number = Interlocked.Increment(ref posts);
			if (number == 1) await releaseFirstRecord.Task;
			if (record.MemberId == BenId) return TestResponse.Error(409, "Cannot time out before time in.");
			var result = Recorded(record.Action);
			Volatile.Write(ref saved, result);
			return TestResponse.Json(result);
		});
		using var api = CreateApi(server.BaseUrl);
		using var scanner = new FakeFingerprintScanner();
		using var control = new AttendanceControl(EventId, new AttendanceApiService(api), scanner) { Dock = DockStyle.Fill };
		host.Controls.Add(control);
		var grid = Field<DataGridView>(control, "dgvAttendance");
		var refresh = Field<Button>(control, "btnRefresh");
		var timeIn = Field<Button>(control, "btnTimeIn");
		var timeOut = Field<Button>(control, "btnTimeOut");
		var message = Field<Label>(control, "lblScannerMessage");
		await UntilAsync(() => scanner.IsRunning && refresh.Enabled);
		Assert(scanner.LastReferences.Count == 3 && scanner.LastReferences[0].Template.SequenceEqual(new byte[] { 0, 1, 127, 255 }), "Scanner startup must receive the exact locally matched reference templates.");
		Assert(timeIn.Text.Contains('✓') && grid.Rows.Count == 0, "The first load must start in Time In mode with the server's attendance rows.");
		await Task.Run(scanner.Unrecognized);
		await UntilAsync(() => message.Text.Contains("recogn", StringComparison.OrdinalIgnoreCase) || message.Text.Contains("match", StringComparison.OrdinalIgnoreCase));
		Assert(posts == 0, "An unrecognized fingerprint must not record attendance.");

		await Task.Run(() => { scanner.Identify(AnaId); scanner.Identify(AnaId); });
		await UntilAsync(() => Volatile.Read(ref posts) == 1);
		await Task.Run(() => scanner.Identify(BenId));
		await Task.Delay(60);
		Assert(posts == 1 && !refresh.Enabled && !timeIn.Enabled && !timeOut.Enabled, "Matches while a record is pending must not produce additional posts or action changes.");
		Assert(!scanner.IsRunning && scanner.StartCount == 1, "The scanner must stop capturing while the attendance POST is pending.");
		releaseFirstRecord.SetResult();
		await UntilAsync(() => grid.Rows.Count == 1 && refresh.Enabled && scanner.IsRunning);
		Assert(scanner.StartCount == 2, "The scanner must resume after a successful attendance POST.");
		Assert(grid.Rows[0].Cells["colMember"].Value?.ToString() == "Ana Cruz (test data)", "Successful capture must add the returned member row immediately.");
		Assert(server.Requests.Count(request => request.Method == "GET" && request.Target.Contains("/event/", StringComparison.Ordinal)) == 1, "A recorded scan must not reload the whole attendance page.");
		var successFeedback = message.Text;
		await Task.Run(scanner.PromptPlace);
		await Task.Delay(30);
		Assert(message.Text == successFeedback, "Scanner prompts must not immediately overwrite the record result.");
		await Task.Run(() => scanner.Identify(AnaId));
		await Task.Delay(60);
		Assert(posts == 1, "A member already timed in must not be posted repeatedly.");

		timeOut.PerformClick();
		await Task.Run(() => scanner.Identify(AnaId));
		await UntilAsync(() => Volatile.Read(ref posts) == 2 && refresh.Enabled && scanner.IsRunning &&
			grid.Rows[0].Cells["colTimeOut"].Value?.ToString() == TimeOut.ToLocalTime().ToString("h:mm:ss tt"));
		Assert(scanner.StartCount == 3, "The scanner must resume after updating Time Out.");
		Assert(grid.Rows.Count == 1 && Field<Label>(control, "lblAttendanceCount").Text == "1 member", "Time Out must update the existing member row and retain its count.");
		var lastPost = server.Requests.Last(request => request.Method == "POST").Read<RecordFingerprintAttendanceRequest>();
		Assert(lastPost.MemberId == AnaId && lastPost.Action == AttendanceAction.TimeOut, "Mode selection must determine the action sent for an identified member.");

		// Queue a worker callback while the UI is occupied, then refresh before it can run.
		Task.Run(() => scanner.Identify(BenId)).GetAwaiter().GetResult();
		refresh.PerformClick();
		await UntilAsync(() => refresh.Enabled && server.Requests.Count(request => request.Method == "GET" && request.Target.Contains("/event/", StringComparison.Ordinal)) == 2);
		Assert(posts == 2, "Refreshing must discard a queued callback from the previous scanner generation.");
		Assert(timeOut.Text.Contains('✓'), "Refreshing must preserve an operator-selected Time Out mode.");
		Assert(grid.Rows.Count == 1 && grid.Rows[0].Cells["colTimeOut"].Value?.ToString() == TimeOut.ToLocalTime().ToString("h:mm:ss tt"), "Refresh must retain server-returned Time Out values.");

		var screenshot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../obj/attendance-preview.png"));
		Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
		using (var bitmap = new Bitmap(control.Width, control.Height))
		{
			control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
			bitmap.Save(screenshot, ImageFormat.Png);
		}
		Console.WriteLine($"Attendance screenshot with test data: {screenshot}");

		await Task.Run(() => scanner.Identify(BenId));
		await UntilAsync(() => message.Text.Contains("Cannot time out before time in.", StringComparison.Ordinal) && scanner.IsRunning && refresh.Enabled);
		Assert(posts == 3 && grid.Rows.Count == 1, "A rejected attendance attempt must display the server error without adding a row.");
		Assert(scanner.StartCount == 5, "The scanner must resume after a failed POST as well as successful ones.");
		await Task.Run(() => scanner.Identify(BenId));
		await Task.Delay(60);
		Assert(posts == 3, "Rapid repeated failed scans must respect the retry cooldown.");
		var lateCallback = scanner.CaptureLateIdentification(BenId);
		await control.StopAsync();
		control.Dispose();
		await Task.Run(lateCallback);
		await Task.Delay(30);
		Assert(scanner.SubscriberCount == 0 && posts == 3, "Disposal must unsubscribe and ignore an already queued late match.");
		host.Controls.Remove(control);
	}

	private static async Task EmptyReferencesAsync(Form host)
	{
		using var server = new HttpStub(request => request.Target.Contains("/references", StringComparison.Ordinal)
			? TestResponse.Json(Array.Empty<FingerprintReferenceResponse>()) : TestResponse.Json(Page()));
		using var api = CreateApi(server.BaseUrl);
		using var scanner = new FakeFingerprintScanner();
		using var control = new AttendanceControl(EventId, new AttendanceApiService(api), scanner);
		host.Controls.Add(control);
		await UntilAsync(() => server.Requests.Count == 2 && Field<Button>(control, "btnRefresh").Enabled);
		Assert(scanner.StartCount == 0 && !scanner.IsRunning, "An empty enrollment reference list must not start identification.");
		Assert(!string.IsNullOrWhiteSpace(Field<Label>(control, "lblScannerMessage").Text), "Missing references must have visible feedback.");
		await control.StopAsync();
		host.Controls.Remove(control);
	}

	private static async Task StopDuringRecordAsync(Form host)
	{
		var releaseRecord = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var server = new HttpStub(async request =>
		{
			if (request.Target.Contains("/references", StringComparison.Ordinal)) return TestResponse.Json(References());
			if (request.Method == "GET") return TestResponse.Json(Page());
			await releaseRecord.Task;
			return TestResponse.Json(Recorded(AttendanceAction.TimeIn));
		});
		using var api = CreateApi(server.BaseUrl);
		using var scanner = new FakeFingerprintScanner();
		using var control = new AttendanceControl(EventId, new AttendanceApiService(api), scanner);
		host.Controls.Add(control);
		await UntilAsync(() => scanner.IsRunning);
		var lateCallback = scanner.CaptureLateIdentification(BenId);
		await Task.Run(() => scanner.Identify(AnaId));
		await UntilAsync(() => server.Requests.Any(request => request.Method == "POST"));
		Assert(!scanner.IsRunning, "The scanner must be paused before the attendance request is sent.");
		var stopping = control.StopAsync();
		Assert(!stopping.IsCompleted, "Navigation must wait for the in-flight attendance POST outcome.");
		releaseRecord.SetResult();
		await stopping.WaitAsync(TimeSpan.FromSeconds(5));
		Assert(scanner.StopCount > 0 && !scanner.IsRunning && scanner.StartCount == 1, "Navigation must await scanner stop without resuming capture after the POST completes.");
		control.Dispose();
		await Task.Run(lateCallback);
		await Task.Delay(30);
		Assert(server.Requests.Count(request => request.Method == "POST") == 1, "Late matches after stopping must not record another member.");
		host.Controls.Remove(control);
	}
}
