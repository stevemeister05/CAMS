using CAMS.Application.Member.DTOs;
using CAMS.Winforms.Api;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Controls;
using CAMS.Winforms.Services;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
	[STAThread]
	private static int Main()
	{
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		var failures = new List<Exception>();
		Application.ThreadException += (_, args) => failures.Add(args.Exception);
		using var host = new Form { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(1000, 650) };
		var exitCode = 1;
		host.Shown += async (_, _) =>
		{
			try
			{
				await MemberSelectionAndPagingAsync(host);
				Console.WriteLine("PASS: Active-only member selection, enrollment event, paging, and escaped search");
				await FailedRefreshAsync(host);
				Console.WriteLine("PASS: Failed refresh clears stale members and disables enrollment");
				await DisposeDuringLoadAsync(host);
				Console.WriteLine("PASS: Disposal during loading and repeated disposal are safe");
				await EnrollmentPreviewAsync(host);
				Console.WriteLine("PASS: Worker-thread previews, clone/coalescing/disposal, cancellation/retry, and close cleanup");
				Assert(failures.Count == 0, "UI message loop must not receive unhandled exceptions.");
				Console.WriteLine("All 4 fingerprint registration UI checks passed.");
				exitCode = 0;
			}
			catch (Exception exception)
			{
				Console.Error.WriteLine($"FAIL: {exception}");
			}
			finally
			{
				host.Close();
			}
		};
		Application.Run(host);
		return exitCode;
	}

	private static async Task MemberSelectionAndPagingAsync(Form host)
	{
		var activeId = Guid.NewGuid();
		var inactiveId = Guid.NewGuid();
		var active = new MemberResponse { Id = activeId, FullName = "Ana Cruz", MobileNumber = "09171234567", IsActive = true };
		var inactive = new MemberResponse { Id = inactiveId, FullName = "Ben Cruz", MobileNumber = "09171234568", IsActive = false };
		using var server = new UiServer((request, index) => Task.FromResult(index switch
		{
			0 => Members([active, inactive], 21, 1),
			1 => Members([active], 21, 2),
			2 => Members([active, inactive], 21, 1),
			_ => Members([active], 1, 1)
		}));
		using var api = CreateApi(server.BaseUrl);
		using var control = new FingerprintRegistrationControl(new MemberApiService(api)) { Dock = DockStyle.Fill };
		host.Controls.Add(control);
		var grid = Field<DataGridView>(control, "dgvMembers");
		var enroll = Field<Button>(control, "btnEnroll");
		var next = Field<Button>(control, "btnNext");
		var previous = Field<Button>(control, "btnPrevious");
		var search = Field<Button>(control, "btnSearch");
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 2);
		Assert(grid.SelectedRows.Count == 0 && !enroll.Enabled, "Initial load must require an explicit member selection.");
		Assert(!previous.Enabled && next.Enabled, "Initial page must expose correct pagination actions.");
		grid.Rows[1].Selected = true;
		Assert(!enroll.Enabled, "Inactive members must not be enrollable.");
		Assert(Field<Label>(control, "lblStatus").Text.Contains("inactive", StringComparison.OrdinalIgnoreCase), "Inactive members must receive an explanation.");
		grid.ClearSelection();
		grid.Rows[0].Selected = true;
		Assert(enroll.Enabled, "Active members must be enrollable.");
		MemberResponse? requested = null;
		control.EnrollmentRequested += (_, member) => requested = member;
		enroll.PerformClick();
		Assert(requested?.Id == activeId, "Enrollment must identify the selected member.");

		next.PerformClick();
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 1);
		Assert(previous.Enabled && !next.Enabled && !enroll.Enabled, "Changing pages must clear selection and update paging actions.");
		Assert(Query(server.Requests.ElementAt(1).Target)["page"] == "2", "Next must request the next page.");
		previous.PerformClick();
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 2);
		Assert(Query(server.Requests.ElementAt(2).Target)["page"] == "1", "Previous must request the previous page.");

		Field<TextBox>(control, "txtSearch").Text = "Cruz & ?";
		search.PerformClick();
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 1);
		var query = Query(server.Requests.Last().Target);
		Assert(query["filter.search"] == "Cruz & ?" && query["page"] == "1", "Search must preserve escaped text and reset to page one.");
		Assert(Field<Label>(control, "lblPage").Text.Contains("1 members", StringComparison.Ordinal), "Search must display the filtered member count.");
		host.Controls.Remove(control);
	}

	private static async Task FailedRefreshAsync(Form host)
	{
		using var server = new UiServer((_, index) => Task.FromResult(index == 0
			? Members([new MemberResponse { Id = Guid.NewGuid(), FullName = "Ana Cruz", IsActive = true }], 1, 1)
			: new UiResponse(403, "")));
		using var api = CreateApi(server.BaseUrl);
		using var control = new FingerprintRegistrationControl(new MemberApiService(api));
		host.Controls.Add(control);
		var grid = Field<DataGridView>(control, "dgvMembers");
		var search = Field<Button>(control, "btnSearch");
		var enroll = Field<Button>(control, "btnEnroll");
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 1);
		grid.Rows[0].Selected = true;
		Assert(enroll.Enabled, "Fixture requires an enrollable member.");
		search.PerformClick();
		await UntilAsync(() => search.Enabled && grid.Rows.Count == 0);
		Assert(!enroll.Enabled, "An unsuccessful refresh must not allow enrollment of stale members.");
		Assert(Field<Label>(control, "lblStatus").Text.Contains("administrator", StringComparison.OrdinalIgnoreCase), "The authorization failure must be visible.");
		host.Controls.Remove(control);
	}

	private static async Task DisposeDuringLoadAsync(Form host)
	{
		var releaseResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var server = new UiServer(async (_, _) =>
		{
			await releaseResponse.Task;
			return Members([], 0, 1);
		});
		using var api = CreateApi(server.BaseUrl);
		var control = new FingerprintRegistrationControl(new MemberApiService(api));
		host.Controls.Add(control);
		await UntilAsync(() => server.Requests.Count == 1);
		control.Dispose();
		control.Dispose();
		releaseResponse.SetResult();
		await Task.Delay(100);
		Assert(control.IsDisposed, "Navigating away must dispose the registration control.");
	}

	private static UiResponse Members(MemberResponse[] items, int totalCount, int page) => new(200,
		JsonSerializer.Serialize(new { success = true, data = new { items, totalCount, page, pageSize = 20 } }));

	private static CamsApiClient CreateApi(string baseUrl) => new(new AppSettings { ApiBaseUrl = baseUrl });

	private static T Field<T>(object instance, string name) =>
		(T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

	private static Dictionary<string, string> Query(string target) => target.Split('?', 2)[1]
		.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(value => value.Split('=', 2))
		.ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1]), StringComparer.OrdinalIgnoreCase);

	private static async Task UntilAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (!condition())
		{
			if (DateTime.UtcNow >= deadline)
			{
				throw new TimeoutException("The expected registration UI state was not reached.");
			}
			await Task.Delay(10);
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}

internal sealed record UiRequest(string Target);
internal sealed record UiResponse(int Status, string Body);

internal sealed class UiServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Func<UiRequest, int, Task<UiResponse>> _respond;
	public ConcurrentQueue<UiRequest> Requests { get; } = new();
	public string BaseUrl { get; }

	public UiServer(Func<UiRequest, int, Task<UiResponse>> respond)
	{
		_respond = respond;
		_listener.Start();
		BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
		_ = ServeAsync();
	}

	private async Task ServeAsync()
	{
		try
		{
			while (!_stop.IsCancellationRequested)
			{
				using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
				await using var stream = client.GetStream();
				using var reader = new StreamReader(stream, Encoding.ASCII, false, leaveOpen: true);
				var requestLine = await reader.ReadLineAsync(_stop.Token);
				while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 }) { }
				var request = new UiRequest(requestLine!.Split(' ')[1]);
				var index = Requests.Count;
				Requests.Enqueue(request);
				var response = await _respond(request, index);
				var body = Encoding.UTF8.GetBytes(response.Body);
				var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {response.Status} Stub\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
				await stream.WriteAsync(header, _stop.Token);
				await stream.WriteAsync(body, _stop.Token);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
		{
			// A disposed control cancels its HTTP request; a disposed stub stops accepting connections.
		}
	}

	public void Dispose()
	{
		_stop.Cancel();
		_listener.Stop();
		_stop.Dispose();
	}
}
