using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

internal sealed record TestRequest(string Method, string Target, byte[] Body)
{
	public T Read<T>() => JsonSerializer.Deserialize<T>(Body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
}
internal sealed record TestResponse(int Status, string Body)
{
	public static TestResponse Json<T>(T body) => new(200, JsonSerializer.Serialize(body));
	public static TestResponse Error(int status, string message) => new(status, JsonSerializer.Serialize(new { success = false, message }));
}
internal sealed class HttpStub : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Func<TestRequest, Task<TestResponse>> _respond;
	public ConcurrentQueue<TestRequest> Requests { get; } = new();
	public string BaseUrl { get; }

	public HttpStub(Func<TestRequest, Task<TestResponse>> respond)
	{
		_respond = respond;
		_listener.Start();
		BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
		_ = AcceptAsync();
	}
	public HttpStub(Func<TestRequest, TestResponse> respond) : this(request => Task.FromResult(respond(request))) { }
	private async Task AcceptAsync()
	{
		try
		{
			while (!_stop.IsCancellationRequested)
			{
				var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
				_ = HandleAsync(client);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException) { }
	}
	private async Task HandleAsync(TcpClient client)
	{
		using (client)
		{
			try
			{
				await using var stream = client.GetStream();
				using var header = new MemoryStream();
				var one = new byte[1];
				while (true)
				{
					await stream.ReadExactlyAsync(one, _stop.Token).ConfigureAwait(false);
					header.WriteByte(one[0]);
					if (header.Length >= 4 && header.GetBuffer().AsSpan((int)header.Length - 4, 4).SequenceEqual("\r\n\r\n"u8)) break;
				}
				var lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
				var requestLine = lines[0].Split(' ');
				var contentLength = lines.FirstOrDefault(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
				var body = new byte[contentLength is null ? 0 : int.Parse(contentLength.Split(':', 2)[1].Trim())];
				await stream.ReadExactlyAsync(body, _stop.Token).ConfigureAwait(false);
				var request = new TestRequest(requestLine[0], requestLine[1], body);
				Requests.Enqueue(request);
				TestResponse response;
				try { response = await _respond(request).ConfigureAwait(false); }
				catch (Exception exception) { response = TestResponse.Error(500, $"HTTP test assertion failed: {exception.Message}"); }
				var responseBody = Encoding.UTF8.GetBytes(response.Body);
				var responseHeader = Encoding.ASCII.GetBytes($"HTTP/1.1 {response.Status} Test\r\nContent-Type: application/json\r\nContent-Length: {responseBody.Length}\r\nConnection: close\r\n\r\n");
				await stream.WriteAsync(responseHeader, _stop.Token).ConfigureAwait(false);
				await stream.WriteAsync(responseBody, _stop.Token).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException) { }
		}
	}
	public void Dispose()
	{
		_stop.Cancel();
		_listener.Stop();
		_stop.Dispose();
	}
}
