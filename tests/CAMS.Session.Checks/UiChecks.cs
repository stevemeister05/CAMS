using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms;
using CAMS.Winforms.Controls;
using CAMS.Winforms.Fingerprint;
using CAMS.Winforms.Services;

namespace SessionChecks;

internal static partial class Program
{
	private static async Task PendingAttendanceLogoutAsync(Form host)
	{
		var eventId = Guid.NewGuid();
		var memberId = Guid.NewGuid();
		var releaseRecord = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseNativeStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseLogout = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var recordResponseReturned = false;
		using var server = new HttpStub(async request =>
		{
			if (request.Target == "/api/v1/auth/login") return SignedIn();
			if (request.Target.StartsWith("/api/v1/events?", StringComparison.Ordinal)) return EmptyEvents();
			if (request.Target.Contains("/event/", StringComparison.Ordinal)) return Response.Json(new AttendancePageResponse
			{
				Event = new AttendanceEventResponse { Id = eventId, Name = "Session logout test", EventDate = new DateOnly(2026, 11, 29) },
				QrAction = AttendanceAction.TimeIn
			});
			if (request.Target.EndsWith("/references", StringComparison.Ordinal)) return Response.Json(new[] { new FingerprintReferenceResponse { MemberId = memberId, Template = [1, 2, 3] } });
			if (request.Target == "/api/v1/attendance/fingerprint")
			{
				await releaseRecord.Task;
				recordResponseReturned = true;
				return Response.Json(new AttendanceResponse
				{
					Id = Guid.NewGuid(), EventId = eventId, MemberId = memberId, MemberName = "Test member",
					TimeIn = DateTime.UtcNow, TimeInMethod = AttendanceMethod.Fingerprint, Action = AttendanceAction.TimeIn
				});
			}
			Assert(request.Target == "/api/v1/auth/logout" && recordResponseReturned && releaseNativeStop.Task.IsCompleted, "Server logout must follow attendance completion and native scanner cleanup.");
			await releaseLogout.Task;
			return new Response(204, "");
		});
		using var api = CreateApi(server.BaseUrl);
		await new AuthenticationApiService(api).LoginAsync(Credentials());
		var scanner = new FutronicFingerprintScanner();
		var enroller = new FutronicFingerprintEnroller();
		using var main = new MainForm(api, scanner, enroller) { Opacity = 0, ShowInTaskbar = false };
		main.Show(host);
		await UntilAsync(() => Field<Button>(main, "btnLogout").Enabled);
		await CallTask(main, "ShowEventAttendanceAsync", eventId);
		await UntilAsync(() => scanner.IsRunning);
		var attendance = Field<Panel>(main, "pnlContent").Controls.OfType<AttendanceControl>().Single();
		await Task.Run(() => scanner.Identify(memberId));
		await UntilAsync(() => server.Requests.Any(request => request.Target == "/api/v1/attendance/fingerprint"));
		var previousStops = scanner.StopCount;
		scanner.DelayNextStopUntil = releaseNativeStop.Task;
		Field<Button>(main, "btnLogout").PerformClick();
		await UntilAsync(() => scanner.StopCount > previousStops);
		Assert(Field<Panel>(main, "pnlSidebar").Controls.OfType<Button>().All(button => !button.Enabled) &&
			!Field<Panel>(main, "pnlContent").Enabled, "Pending logout must disable navigation and current content.");
		Assert(!main.LogoutRequested && !server.Requests.Any(request => request.Target == "/api/v1/auth/logout"), "Logout must not invalidate the session while attendance/native cleanup is pending.");
		releaseRecord.SetResult();
		await UntilAsync(() => recordResponseReturned);
		await Task.Delay(30);
		Assert(!server.Requests.Any(request => request.Target == "/api/v1/auth/logout"), "Native scanner cleanup must finish before the logout request.");
		releaseNativeStop.SetResult();
		await UntilAsync(() => server.Requests.Any(request => request.Target == "/api/v1/auth/logout"));
		Field<Button>(main, "btnLogout").PerformClick();
		Assert(server.Requests.Count(request => request.Target == "/api/v1/auth/logout") == 1, "Repeated logout clicks must not duplicate requests.");
		releaseLogout.SetResult();
		await UntilAsync(() => main.IsDisposed);
		Assert(main.LogoutRequested && main.LogoutErrorMessage is null, "Successful logout must close the main form and request sign-in.");
		Assert(attendance.IsDisposed && scanner.Disposed && enroller.Disposed, "Logout must dispose old page state and both hardware services.");
	}

	private static async Task FailedLogoutAsync(Form host)
	{
		using var server = new HttpStub(request => request.Target == "/api/v1/auth/logout"
			? Response.Error(500, "Test server logout failure.") : EmptyEvents());
		using var api = CreateApi(server.BaseUrl);
		using var main = new MainForm(api, new FutronicFingerprintScanner(), new FutronicFingerprintEnroller()) { Opacity = 0, ShowInTaskbar = false };
		main.Show(host);
		await UntilAsync(() => Field<Button>(main, "btnLogout").Enabled);
		Field<Button>(main, "btnLogout").PerformClick();
		await UntilAsync(() => main.IsDisposed);
		Assert(main.LogoutRequested && !string.IsNullOrWhiteSpace(main.LogoutErrorMessage), "Server failure must still end the local session and preserve a warning.");
		using var freshApi = CreateApi(server.BaseUrl);
		using var login = new LoginForm(new AuthenticationApiService(freshApi), main.LogoutErrorMessage) { Opacity = 0, ShowInTaskbar = false };
		login.Show(host);
		Assert(Field<Label>(login, "lblError").Visible && Field<Label>(login, "lblError").Text == main.LogoutErrorMessage, "The next sign-in must display the logout warning.");
		Assert(Field<TextBoxBase>(login, "txtUserName").Text.Length == 0 && Field<TextBoxBase>(login, "txtPassword").Text.Length == 0, "Failure must still return to a clean sign-in form.");
		login.Close();
	}

	private static async Task ExpiredSessionLogoutAsync(Form host)
	{
		using var server = new HttpStub(request => request.Target switch
		{
			"/api/v1/auth/login" => PersistentSignIn(),
			"/expired" => Response.Error(401, "Session expired."),
			"/api/v1/auth/logout" => new Response(204, ""),
			_ => EmptyEvents()
		});
		var store = new MemorySessionStore();
		using var api = CreateRememberedApi(server.BaseUrl, store);
		await new AuthenticationApiService(api).LoginAsync(Credentials());
		var scanner = new FutronicFingerprintScanner();
		var enroller = new FutronicFingerprintEnroller();
		using var main = new MainForm(api, scanner, enroller) { Opacity = 0, ShowInTaskbar = false };
		main.Show(host);
		await UntilAsync(() => Field<Button>(main, "btnLogout").Enabled);
		using (await api.GetAsync("/expired")) { }
		await UntilAsync(() => main.IsDisposed);
		Assert(main.LogoutRequested && main.LogoutErrorMessage?.Contains("expired", StringComparison.OrdinalIgnoreCase) == true,
			"An expired authenticated session must close the main window and explain why sign-in is required.");
		Assert(scanner.Disposed && enroller.Disposed && store.Load().Count == 0,
			"Automatic sign-out must dispose hardware services and remove the saved session.");
		Assert(server.Requests.Count(request => request.Target == "/api/v1/auth/logout") == 1,
			"Automatic sign-out must finish through the existing single logout flow.");
	}
}
