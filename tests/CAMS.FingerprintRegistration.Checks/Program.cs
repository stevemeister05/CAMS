using CAMS.Winforms.Api;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Services;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

var checks = new (string Name, Func<Task> Run)[]
{
	("Member search sends escaped filter and requested page, and reads the API envelope", SearchMembersAsync),
	("Empty member search omits its filter", SearchWithoutFilterAsync),
	("Enrollment sends the selected member, base64 template, and trimmed finger label", EnrollFingerprintAsync),
	("Enrollment displays duplicate-finger errors from the server", DuplicateFingerprintAsync),
	("Enrollment rejects missing response data", MissingEnrollmentDataAsync),
	("Enrollment rejects an unsuccessful API envelope", UnsuccessfulEnrollmentAsync),
	("Member search rejects an unsuccessful API envelope", UnsuccessfulSearchAsync),
	("Member search rejects missing result items", MissingSearchItemsAsync),
	("Expired sessions and non-administrator accounts receive useful errors", AuthorizationErrorsAsync),
	("Pre-cancelled enrollment does not complete successfully", CancelledEnrollmentAsync),
	("Enrollment rejects invalid member IDs and empty templates before sending", InvalidEnrollmentInputAsync),
	("Member search rejects invalid paging before sending", InvalidSearchPagingAsync),
	("Settings accept comments, trailing commas, and case-insensitive names", LoadCommentedSettingsAsync),
	("Malformed settings JSON identifies the configuration file", MalformedSettingsAsync),
	("Settings reject invalid and non-HTTP base URLs", InvalidSettingsUrlAsync),
	("Settings require an API base URL", MissingSettingsUrlAsync),
	("Missing settings files report the expected path", MissingSettingsFileAsync),
	("The shipped WinForms configuration loads successfully", ShippedSettingsAsync)
};

foreach (var (name, run) in checks)
{
	try
	{
		await run();
		Console.WriteLine($"PASS: {name}");
	}
	catch (Exception exception)
	{
		Console.Error.WriteLine($"FAIL: {name}\n{exception}");
		return 1;
	}
}

Console.WriteLine($"All {checks.Length} API and configuration checks passed.");
return 0;

static async Task SearchMembersAsync()
{
	var memberId = Guid.NewGuid();
	using var server = new StubServer(200, JsonSerializer.Serialize(new
	{
		success = true,
		data = new
		{
			items = new[] { new { id = memberId, fullName = "Ana Cruz", mobileNumber = "09171234567", isActive = true } },
			totalCount = 41,
			page = 2,
			pageSize = 20
		}
	}));
	using var api = CreateApi(server.BaseUrl);
	var result = await new MemberApiService(api).SearchAsync("  Ana & +?  ", 2, 20);
	var request = await server.Request;
	Assert(request.Method == "GET", "Search must use GET.");
	Assert(request.Target.StartsWith("/api/v1/member?", StringComparison.Ordinal), "Search must use the member endpoint.");
	var query = ParseQuery(request.Target);
	Assert(query["filter.search"] == "Ana & +?", "Search text must be trimmed and safely URL-encoded.");
	Assert(query["page"] == "2" && query["pagesize"] == "20", "Search must send the requested paging values.");
	Assert(query["sortby[0].name"] == "LastName" && query["sortby[1].name"] == "FirstName", "Search must sort members by name.");
	Assert(result.Items.Count == 1 && result.Items[0].Id == memberId, "Search must deserialize nested member data.");
	Assert(result.Page == 2 && result.TotalPages == 3 && result.HasPreviousPage && result.HasNextPage, "Search must retain paging metadata.");
}

static async Task SearchWithoutFilterAsync()
{
	using var server = new StubServer(200, """{"success":true,"data":{"items":[],"totalCount":0,"page":1,"pageSize":20}}""");
	using var api = CreateApi(server.BaseUrl);
	var result = await new MemberApiService(api).SearchAsync(" \t ");
	var request = await server.Request;
	Assert(!ParseQuery(request.Target).ContainsKey("filter.search"), "A blank search must not add a filter.");
	Assert(result.Items.Count == 0 && result.TotalPages == 0, "Empty search results must remain valid.");
}

static async Task EnrollFingerprintAsync()
{
	var memberId = Guid.NewGuid();
	var fingerprintId = Guid.NewGuid();
	byte[] template = [0, 1, 127, 128, 255];
	using var server = new StubServer(200, JsonSerializer.Serialize(new
	{
		success = true,
		data = new { id = fingerprintId, memberId, fingerLabel = "Right Thumb", isActive = true }
	}));
	using var api = CreateApi(server.BaseUrl);
	var result = await new MemberApiService(api).EnrollFingerprintAsync(memberId, template, "  Right Thumb  ");
	var request = await server.Request;
	Assert(request.Method == "POST" && request.Target == $"/api/v1/member/{memberId}/fingerprint", "Enrollment must target the selected member.");
	using var body = JsonDocument.Parse(request.Body);
	Assert(body.RootElement.GetProperty("Template").GetBytesFromBase64().SequenceEqual(template), "Enrollment must send the exact SDK template as base64 JSON.");
	Assert(body.RootElement.GetProperty("FingerLabel").GetString() == "Right Thumb", "Enrollment must trim the finger label.");
	Assert(result.Id == fingerprintId && result.MemberId == memberId && result.IsActive, "Enrollment must return the saved fingerprint data.");
}

static async Task DuplicateFingerprintAsync()
{
	using var server = new StubServer(409, """{"success":false,"message":"An active fingerprint already exists for this finger."}""");
	using var api = CreateApi(server.BaseUrl);
	var exception = await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(api).EnrollFingerprintAsync(Guid.NewGuid(), [1], "Right Thumb"));
	Assert(exception.Message == "An active fingerprint already exists for this finger.", "Enrollment must preserve actionable server errors.");
}

static async Task MissingEnrollmentDataAsync()
{
	using var server = new StubServer(200, """{"success":true,"data":null}""");
	using var api = CreateApi(server.BaseUrl);
	await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(api).EnrollFingerprintAsync(Guid.NewGuid(), [1], "Right Thumb"));
}

static async Task UnsuccessfulEnrollmentAsync()
{
	using var server = new StubServer(200, """{"success":false,"data":{"id":"00000000-0000-0000-0000-000000000001","isActive":true}}""");
	using var api = CreateApi(server.BaseUrl);
	await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(api).EnrollFingerprintAsync(Guid.NewGuid(), [1], "Right Thumb"));
}

static async Task UnsuccessfulSearchAsync()
{
	using var server = new StubServer(200, """{"success":false,"data":{"items":[],"totalCount":0,"page":1,"pageSize":20}}""");
	using var api = CreateApi(server.BaseUrl);
	await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(api).SearchAsync(null));
}

static async Task MissingSearchItemsAsync()
{
	using var server = new StubServer(200, """{"success":true,"data":{"totalCount":0,"page":1,"pageSize":20}}""");
	using var api = CreateApi(server.BaseUrl);
	await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(api).SearchAsync(null));
}

static async Task AuthorizationErrorsAsync()
{
	using var unauthorized = new StubServer(401, "");
	using var unauthorizedApi = CreateApi(unauthorized.BaseUrl);
	var expired = await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(unauthorizedApi).SearchAsync(null));
	Assert(expired.Message.Contains("sign in", StringComparison.OrdinalIgnoreCase), "An expired session must prompt sign-in.");
	using var forbidden = new StubServer(403, "");
	using var forbiddenApi = CreateApi(forbidden.BaseUrl);
	var denied = await ThrowsAsync<InvalidOperationException>(() => new MemberApiService(forbiddenApi).EnrollFingerprintAsync(Guid.NewGuid(), [1], "Right Thumb"));
	Assert(denied.Message.Contains("administrator", StringComparison.OrdinalIgnoreCase), "A forbidden enrollment must explain the required role.");
}

static async Task CancelledEnrollmentAsync()
{
	using var api = CreateApi("http://127.0.0.1:1");
	using var cancellation = new CancellationTokenSource();
	cancellation.Cancel();
	await ThrowsAsync<OperationCanceledException>(() => new MemberApiService(api).EnrollFingerprintAsync(Guid.NewGuid(), [1], "Right Thumb", cancellation.Token));
}

static async Task InvalidEnrollmentInputAsync()
{
	using var api = CreateApi("http://127.0.0.1:1");
	var service = new MemberApiService(api);
	await ThrowsAsync<ArgumentException>(() => service.EnrollFingerprintAsync(Guid.Empty, [1], "Right Thumb"));
	await ThrowsAsync<ArgumentNullException>(() => service.EnrollFingerprintAsync(Guid.NewGuid(), null!, "Right Thumb"));
	await ThrowsAsync<ArgumentException>(() => service.EnrollFingerprintAsync(Guid.NewGuid(), [], "Right Thumb"));
}

static async Task InvalidSearchPagingAsync()
{
	using var api = CreateApi("http://127.0.0.1:1");
	var service = new MemberApiService(api);
	await ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync(null, 0));
	await ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync(null, 1, 0));
}

static Task LoadCommentedSettingsAsync()
{
	using var file = new SettingsFile("""
		{
			// Local development server; production can use its own HTTPS host.
			"apibaseurl": "  https://localhost:7001/  ",
			"exclude": ["**/bin", "**/obj"],
		}
		""");
	var settings = AppSettings.Load(file.Path);
	Assert(settings.ApiBaseUrl == "https://localhost:7001", "Loading settings must trim surrounding whitespace and trailing URL slashes.");
	using var httpFile = new SettingsFile("""{"ApiBaseUrl":"http://localhost:5202/"}""");
	Assert(AppSettings.Load(httpFile.Path).ApiBaseUrl == "http://localhost:5202", "Local HTTP development URLs must remain supported.");
	return Task.CompletedTask;
}

static async Task MalformedSettingsAsync()
{
	using var file = new SettingsFile("""{"ApiBaseUrl": "https://localhost:7001", broken}""");
	var exception = await ThrowsAsync<InvalidOperationException>(() => Task.FromResult(AppSettings.Load(file.Path)));
	Assert(exception.Message.Contains(file.Path, StringComparison.OrdinalIgnoreCase), "A JSON configuration error must identify the file to correct.");
	Assert(exception.InnerException is JsonException, "A JSON configuration error must preserve its parsing details.");
}

static async Task InvalidSettingsUrlAsync()
{
	foreach (var url in new[] { "localhost:7001", "http://", "https://localhost:bad", "https://localhost:65536", "file:///C:/CAMS" })
	{
		using var file = new SettingsFile(JsonSerializer.Serialize(new { ApiBaseUrl = url }));
		var exception = await ThrowsAsync<InvalidOperationException>(() => Task.FromResult(AppSettings.Load(file.Path)));
		Assert(exception.Message.Contains("ApiBaseUrl", StringComparison.Ordinal), "An invalid URL must identify the setting to correct.");
	}
}

static async Task MissingSettingsUrlAsync()
{
	foreach (var json in new[] { "{}", """{"ApiBaseUrl":null}""", """{"ApiBaseUrl":""}""", """{"ApiBaseUrl":"   "}""" })
	{
		using var file = new SettingsFile(json);
		var exception = await ThrowsAsync<InvalidOperationException>(() => Task.FromResult(AppSettings.Load(file.Path)));
		Assert(exception.Message.Contains("ApiBaseUrl", StringComparison.Ordinal), "A missing API URL must identify the required setting.");
	}
}

static async Task MissingSettingsFileAsync()
{
	var path = Path.Combine(Path.GetTempPath(), $"cams-missing-settings-{Guid.NewGuid():N}.json");
	var exception = await ThrowsAsync<FileNotFoundException>(() => Task.FromResult(AppSettings.Load(path)));
	Assert(exception.FileName == path, "A missing configuration file must report the expected path.");
}

static Task ShippedSettingsAsync()
{
	var settings = AppSettings.Load(Path.Combine(AppContext.BaseDirectory, "shipped-appsettings.json"));
	Assert(Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out var uri) &&
		uri.Scheme is "http" or "https", "The shipped configuration must provide a valid HTTP or HTTPS API URL.");
	return Task.CompletedTask;
}

static CamsApiClient CreateApi(string baseUrl) => new(new AppSettings { ApiBaseUrl = baseUrl });

static Dictionary<string, string> ParseQuery(string target) => target.Split('?', 2)[1]
	.Split('&', StringSplitOptions.RemoveEmptyEntries)
	.Select(part => part.Split('=', 2))
	.ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1]), StringComparer.OrdinalIgnoreCase);

static void Assert(bool condition, string message)
{
	if (!condition)
	{
		throw new InvalidOperationException(message);
	}
}

static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
{
	try
	{
		await action();
	}
	catch (T exception)
	{
		return exception;
	}

	throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

internal sealed record StubRequest(string Method, string Target, byte[] Body);

internal sealed class SettingsFile : IDisposable
{
	public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cams-settings-check-{Guid.NewGuid():N}.json");

	public SettingsFile(string json) => File.WriteAllText(Path, json);

	public void Dispose() => File.Delete(Path);
}

internal sealed class StubServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	public string BaseUrl { get; }
	public Task<StubRequest> Request { get; }

	public StubServer(int status, string response)
	{
		_listener.Start();
		BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
		Request = ServeAsync(status, response).WaitAsync(TimeSpan.FromSeconds(10));
	}

	private async Task<StubRequest> ServeAsync(int status, string response)
	{
		using var client = await _listener.AcceptTcpClientAsync();
		await using var stream = client.GetStream();
		using var header = new MemoryStream();
		byte[] oneByte = new byte[1];
		while (true)
		{
			await stream.ReadExactlyAsync(oneByte);
			header.WriteByte(oneByte[0]);
			if (header.Length >= 4 && header.GetBuffer().AsSpan((int)header.Length - 4, 4).SequenceEqual("\r\n\r\n"u8))
			{
				break;
			}
		}

		var lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
		var requestLine = lines[0].Split(' ');
		var lengthHeader = lines.FirstOrDefault(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
		var length = lengthHeader is null ? 0 : int.Parse(lengthHeader.Split(':', 2)[1].Trim());
		var body = new byte[length];
		await stream.ReadExactlyAsync(body);

		var responseBytes = Encoding.UTF8.GetBytes(response);
		var responseHeader = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Stub\r\nContent-Type: application/json\r\nContent-Length: {responseBytes.Length}\r\nConnection: close\r\n\r\n");
		await stream.WriteAsync(responseHeader);
		await stream.WriteAsync(responseBytes);
		return new StubRequest(requestLine[0], requestLine[1], body);
	}

	public void Dispose() => _listener.Stop();
}
