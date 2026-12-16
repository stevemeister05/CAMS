using CAMS.Winforms.Configuration;
using CAMS.Winforms.Authentication;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CAMS.Winforms.Api;

public sealed class CamsApiClient
	: IDisposable
{
	private readonly CookieContainer
		_cookieContainer;

	private readonly HttpClientHandler
		_handler;

	private readonly HttpClient
		_httpClient;

	private readonly JsonSerializerOptions
		_jsonOptions;

	private readonly IRememberedSessionStore _sessionStore;
	private readonly object _sessionLock = new();
	private bool _rememberSession;
	private bool _authenticated;
	private bool _sessionSavePending;

	public event EventHandler? SessionExpired;


	public CamsApiClient(
		AppSettings settings,
		IRememberedSessionStore? sessionStore = null)
	{
		_sessionStore = sessionStore ?? new RememberedSessionStore(new Uri(settings.ApiBaseUrl));
		_cookieContainer =
			new CookieContainer(capacity: 300, perDomainCapacity: 50, maxCookieSize: 4096);


		_handler =
			new HttpClientHandler
			{
				CookieContainer =
					_cookieContainer,

				UseCookies =
					true
			};


		_httpClient =
			new HttpClient(
				_handler)
			{
				BaseAddress =
					new Uri(
						settings.ApiBaseUrl),

				Timeout =
					TimeSpan.FromSeconds(
						30)
			};


		_httpClient
			.DefaultRequestHeaders
			.Accept
			.Add(
				new MediaTypeWithQualityHeaderValue(
					"application/json"));


		_jsonOptions =
			new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive =
					true
			};
	}


	public async Task<HttpResponseMessage>
		GetAsync(
			string endpoint,
			CancellationToken cancellationToken = default)
	{
		var response = await _httpClient
			.GetAsync(
				endpoint,
				cancellationToken).ConfigureAwait(false);
		return CompleteResponse(response);
	}


	public async Task<HttpResponseMessage>
		PostAsync<T>(
			string endpoint,
			T request,
			CancellationToken cancellationToken = default)
	{
		var json =
			JsonSerializer.Serialize(
				request,
				_jsonOptions);


		using var content =
			new StringContent(
				json,
				Encoding.UTF8,
				"application/json");


		var response = await _httpClient
			.PostAsync(
				endpoint,
				content,
				cancellationToken).ConfigureAwait(false);
		return CompleteResponse(response);
	}


	public async Task<T?>
		ReadAsync<T>(
			HttpResponseMessage response,
			CancellationToken cancellationToken = default)
	{
		var content =
			await response.Content
				.ReadAsStringAsync(
					cancellationToken);


		if (
			string.IsNullOrWhiteSpace(
				content)
		)
		{
			return default;
		}


		return JsonSerializer.Deserialize<T>(
			content,
			_jsonOptions);
	}


	public async Task<string>
		GetErrorMessageAsync(
			HttpResponseMessage response,
			string fallback,
			CancellationToken cancellationToken = default)
	{
		var content =
			await response.Content
				.ReadAsStringAsync(
					cancellationToken);


		if (
			string.IsNullOrWhiteSpace(
				content)
		)
		{
			return fallback;
		}


		try
		{
			using var document =
				JsonDocument.Parse(
					content);


			var root =
				document.RootElement;

			if (root.ValueKind != JsonValueKind.Object)
			{
				return fallback;
			}


			if (
				root.TryGetProperty(
					"message",
					out var message) &&
				message.ValueKind ==
					JsonValueKind.String
			)
			{
				return message.GetString() ??
					fallback;
			}


			if (
				root.TryGetProperty(
					"title",
					out var title) &&
				title.ValueKind ==
					JsonValueKind.String
			)
			{
				return title.GetString() ??
					fallback;
			}
		}
		catch (JsonException)
		{
			// Return fallback below.
		}


		return fallback;
	}


	/// <summary>
	/// Expires all local session cookies, including cookies scoped to other paths.
	/// </summary>
	public void ClearSession()
	{
		lock (_sessionLock)
		{
			_rememberSession = false;
			_authenticated = false;
			_sessionSavePending = false;
			foreach (Cookie cookie in _cookieContainer.GetAllCookies())
			{
				cookie.Expired = true;
			}
			_sessionStore.Clear();
		}
	}

	public bool RestoreRememberedSession()
	{
		lock (_sessionLock)
		{
			var cookies = RememberedSessionStore.GetPersistentCookies(_httpClient.BaseAddress!, _sessionStore.Load());
			if (cookies.Count == 0)
			{
				_sessionStore.Clear();
				return false;
			}
			_cookieContainer.Add(cookies);
			_rememberSession = true;
			_authenticated = true;
			return true;
		}
	}

	public void SetRememberMe(bool rememberMe)
	{
		lock (_sessionLock)
		{
			_rememberSession = rememberMe;
			_authenticated = true;
			_sessionSavePending = false;
			if (rememberMe)
			{
				_sessionStore.Save(RememberedSessionStore.GetPersistentCookies(
					_httpClient.BaseAddress!, _cookieContainer.GetAllCookies()));
			}
			else
			{
				_sessionStore.Clear();
			}
		}
	}

	private HttpResponseMessage CompleteResponse(HttpResponseMessage response)
	{
		try
		{
			UpdateRememberedSession(response);
			return response;
		}
		catch
		{
			response.Dispose();
			throw;
		}
	}

	private void UpdateRememberedSession(HttpResponseMessage response)
	{
		var expired = false;
		try
		{
			lock (_sessionLock)
			{
				if (_authenticated && response.StatusCode == HttpStatusCode.Unauthorized)
				{
					expired = true;
					ClearSession();
				}
				else if (_rememberSession && response.IsSuccessStatusCode &&
					(_sessionSavePending || response.Headers.Contains("Set-Cookie")))
				{
					try
					{
						_sessionStore.Save(RememberedSessionStore.GetPersistentCookies(
							_httpClient.BaseAddress!, _cookieContainer.GetAllCookies()));
						_sessionSavePending = false;
					}
					catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
					{
						// A renewal-storage failure must not hide a successful attendance write.
						// Keep the last saved ticket and retry storage after the next successful request.
						_sessionSavePending = true;
					}
				}
			}
		}
		finally
		{
			if (expired) SessionExpired?.Invoke(this, EventArgs.Empty);
		}
	}


	public void Dispose()
	{
		_httpClient.Dispose();

		_handler.Dispose();
	}
}
