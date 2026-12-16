using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SessionChecks;

internal sealed record Request(string Method, string Target, Dictionary<string, string> Headers, byte[] Body)
{
	public string Cookie => Headers.GetValueOrDefault("Cookie", "");
}
internal sealed record Response(int Status, string Body, string[]? Headers = null)
{
	public static Response Json<T>(T data, params string[] headers) => new(200, JsonSerializer.Serialize(data), headers);
	public static Response Error(int status, string message) => new(status, JsonSerializer.Serialize(new { message }));
}
internal sealed class HttpStub : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Func<Request, Task<Response>> _respond;
	public ConcurrentQueue<Request> Requests { get; } = new();
	public string BaseUrl { get; }
	public HttpStub(Func<Request, Task<Response>> respond)
	{
		_respond = respond;
		_listener.Start();
		BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
		_ = AcceptAsync();
	}
	public HttpStub(Func<Request, Response> respond) : this(request => Task.FromResult(respond(request))) { }
	private async Task AcceptAsync()
	{
		try
		{
			while (!_stop.IsCancellationRequested)
				_ = HandleAsync(await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false));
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
				var first = lines[0].Split(' ');
				var headers = lines.Skip(1).Select(line => line.Split(':', 2)).ToDictionary(pair => pair[0], pair => pair[1].Trim(), StringComparer.OrdinalIgnoreCase);
				var body = new byte[int.Parse(headers.GetValueOrDefault("Content-Length", "0"))];
				await stream.ReadExactlyAsync(body, _stop.Token).ConfigureAwait(false);
				var request = new Request(first[0], first[1], headers, body);
				Requests.Enqueue(request);
				Response response;
				try { response = await _respond(request).ConfigureAwait(false); }
				catch (Exception exception) { response = Response.Error(500, $"HTTP test assertion failed: {exception.Message}"); }
				var bytes = Encoding.UTF8.GetBytes(response.Body);
				var extraHeaders = response.Headers is { Length: > 0 } ? string.Join("\r\n", response.Headers) + "\r\n" : "";
				var resultHeader = Encoding.ASCII.GetBytes($"HTTP/1.1 {response.Status} Test\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\n{extraHeaders}Connection: close\r\n\r\n");
				await stream.WriteAsync(resultHeader, _stop.Token).ConfigureAwait(false);
				await stream.WriteAsync(bytes, _stop.Token).ConfigureAwait(false);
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
