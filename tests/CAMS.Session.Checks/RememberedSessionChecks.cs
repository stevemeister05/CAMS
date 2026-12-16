using CAMS.Application.Authentication;
using CAMS.Winforms.Api;
using CAMS.Winforms.Authentication;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Services;
using System.Net;
using System.Text;

namespace SessionChecks;

internal static partial class Program
{
	private const string AuthCookieName = ".AspNetCore.Identity.Application";

	private static async Task RememberedSessionChecksAsync()
	{
		await RememberedSessionRoundTripAsync();
		await TemporarySignInAsync();
		await ExpiredRememberedSessionAsync();
		await RememberedSessionRenewalAsync();
		await RenewalSaveFailureDoesNotFailWriteAsync();
		await RejectedRememberedSessionAsync();
		await RejectedLoginDoesNotPersistAsync();
		await RememberedSessionFailureAsync();
		await RememberedLogoutAsync();
		await ExpiredSessionWithUnwritableStoreAsync();
	}

	private static CamsApiClient CreateRememberedApi(string url, IRememberedSessionStore store) =>
		new(new AppSettings { ApiBaseUrl = url }, store);

	private static Response PersistentSignIn(string value = "remembered", bool chunks = false) =>
		Response.Json(new { status = LoginResultStatus.Success, mustChangePassword = false, roles = new[] { "AttendanceStaff" } },
			$"Set-Cookie: {AuthCookieName}={(chunks ? "chunks-2" : value)}; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}",
			$"Set-Cookie: {AuthCookieName}C1={value}-one; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}",
			$"Set-Cookie: {AuthCookieName}C2={value}-two; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}",
			"Set-Cookie: TemporaryCookie=temporary; Path=/; HttpOnly",
			$"Set-Cookie: UnrelatedCookie=unrelated; Path=/; Expires={DateTime.UtcNow.AddDays(14):R}");

	private static Response ValidSession() => Response.Json(new
	{
		status = LoginResultStatus.Success, mustChangePassword = false, roles = new[] { "AttendanceStaff" }
	});

	private static async Task RememberedSessionRoundTripAsync()
	{
		using var server = new HttpStub(request => request.Target == "/api/v1/auth/login" ? PersistentSignIn(chunks: true) : ValidSession());
		var store = new MemorySessionStore();
		using (var original = CreateRememberedApi(server.BaseUrl, store))
			Assert((await new AuthenticationApiService(original).LoginAsync(Credentials())).Succeeded, "Remembered login must succeed.");
		Assert(store.Load().Count == 3, "Only the persistent authentication cookie and its chunks may be remembered.");
		using var restarted = CreateRememberedApi(server.BaseUrl, store);
		var result = await new AuthenticationApiService(restarted).TryRestoreSessionAsync();
		Assert(result is { Succeeded: true, MustChangePassword: false } && result.Roles.Contains("AttendanceStaff"), "A restarted client must validate the saved sign-in and current permissions.");
		var request = server.Requests.Last();
		Assert(request.Method == "GET" && request.Target == "/api/v1/auth/session" && request.Body.Length == 0, "Restoration must validate the session without resending credentials.");
		Assert(request.Cookie.Contains($"{AuthCookieName}=chunks-2", StringComparison.Ordinal) &&
			request.Cookie.Contains($"{AuthCookieName}C1=remembered-one", StringComparison.Ordinal) &&
			request.Cookie.Contains($"{AuthCookieName}C2=remembered-two", StringComparison.Ordinal), "Restoration must retain every cookie chunk.");
		Assert(!request.Cookie.Contains("TemporaryCookie", StringComparison.Ordinal) && !request.Cookie.Contains("UnrelatedCookie", StringComparison.Ordinal), "Non-authentication cookies must not survive an app restart.");
	}

	private static async Task TemporarySignInAsync()
	{
		using var server = new HttpStub(request => request.Target == "/api/v1/auth/login" ? PersistentSignIn() : ValidSession());
		var store = SeededStore(server.BaseUrl);
		using (var api = CreateRememberedApi(server.BaseUrl, store))
		{
			var credentials = Credentials();
			credentials.RememberMe = false;
			Assert((await new AuthenticationApiService(api).LoginAsync(credentials)).Succeeded, "Unchecked Remember Me must still permit the current sign-in.");
			Assert(store.Load().Count == 0, "Unchecked Remember Me must remove any previous remembered sign-in.");
			using (await api.GetAsync("/probe")) { }
			Assert(server.Requests.Last().Cookie.Contains(AuthCookieName, StringComparison.Ordinal), "A temporary sign-in must remain usable until the app closes.");
		}
		using var restarted = CreateRememberedApi(server.BaseUrl, store);
		var requestsBeforeRestore = server.Requests.Count;
		Assert(await new AuthenticationApiService(restarted).TryRestoreSessionAsync() is null && server.Requests.Count == requestsBeforeRestore,
			"A temporary sign-in must not restore or send a startup validation request.");
	}

	private static async Task RememberedSessionRenewalAsync()
	{
		using var server = new HttpStub(request => request.Target switch
		{
			"/api/v1/auth/login" => PersistentSignIn("original", chunks: true),
			"/renew" => Response.Json(new { ok = true },
				$"Set-Cookie: {AuthCookieName}=renewed; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}",
				$"Set-Cookie: {AuthCookieName}C1=; Path=/; Expires=Thu, 01 Jan 1970 00:00:00 GMT",
				$"Set-Cookie: {AuthCookieName}C2=; Path=/; Expires=Thu, 01 Jan 1970 00:00:00 GMT"),
			_ => ValidSession()
		});
		var store = new MemorySessionStore();
		using (var api = CreateRememberedApi(server.BaseUrl, store))
		{
			await new AuthenticationApiService(api).LoginAsync(Credentials());
			using (await api.GetAsync("/renew")) { }
		}
		Assert(store.Load().Count == 1 && store.Load()[AuthCookieName]!.Value == "renewed", "Server-renewed cookies must replace the saved ticket and remove deleted chunks.");
		using var restarted = CreateRememberedApi(server.BaseUrl, store);
		Assert((await new AuthenticationApiService(restarted).TryRestoreSessionAsync())?.Succeeded == true, "A renewed session must restore after app restart.");
		Assert(server.Requests.Last().Cookie.Contains($"{AuthCookieName}=renewed", StringComparison.Ordinal), "Startup must use the latest renewed cookie.");
	}

	private static async Task ExpiredRememberedSessionAsync()
	{
		using var server = new HttpStub(_ => ValidSession());
		var store = new MemorySessionStore();
		var expired = AuthCookie(new Uri(server.BaseUrl));
		expired.Expires = DateTime.UtcNow.AddMinutes(-1);
		store.Save(new CookieCollection { expired });
		using var api = CreateRememberedApi(server.BaseUrl, store);
		Assert(await new AuthenticationApiService(api).TryRestoreSessionAsync() is null && server.Requests.Count == 0,
			"A locally expired cookie must return to sign-in without sending a server request.");
		Assert(store.Load().Count == 0, "Expired remembered sessions must be removed rather than retried on every startup.");
	}

	private static async Task RenewalSaveFailureDoesNotFailWriteAsync()
	{
		using var server = new HttpStub(request => request.Target switch
		{
			"/api/v1/auth/login" => PersistentSignIn("original"),
			"/write" => Response.Json(new { recorded = true },
				$"Set-Cookie: {AuthCookieName}=renewed-after-write; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}"),
			_ => ValidSession()
		});
		var store = new MemorySessionStore();
		using var api = CreateRememberedApi(server.BaseUrl, store);
		await new AuthenticationApiService(api).LoginAsync(Credentials());
		store.ThrowOnSave = true;
		using (var response = await api.PostAsync("/write", new { memberId = Guid.NewGuid() }))
			Assert(response.IsSuccessStatusCode, "A successful attendance-like write must remain successful if saving its renewed cookie fails.");
		Assert(store.Load()[AuthCookieName]!.Value == "original", "The simulated write failure must leave the previous saved ticket intact.");
		store.ThrowOnSave = false;
		using (await api.GetAsync("/probe")) { }
		Assert(store.Load()[AuthCookieName]!.Value == "renewed-after-write", "A later successful request must retry a previously failed cookie save.");
	}

	private static async Task RejectedRememberedSessionAsync()
	{
		foreach (var rejection in new[]
		{
			Response.Error(401, "Expired session."),
			Response.Error(403, "No access."),
			Response.Json(new { status = LoginResultStatus.Success, mustChangePassword = true, roles = new[] { "Administrator" } }),
			Response.Json(new { status = LoginResultStatus.Success, mustChangePassword = false, roles = new[] { "Member" } }),
			Response.Json(new { status = LoginResultStatus.Deactivated, mustChangePassword = false, roles = Array.Empty<string>() })
		})
		{
			using var server = new HttpStub(request => request.Target == "/api/v1/auth/session" ? rejection : ValidSession());
			var store = SeededStore(server.BaseUrl);
			using var api = CreateRememberedApi(server.BaseUrl, store);
			Assert(await new AuthenticationApiService(api).TryRestoreSessionAsync() is null, "Expired, disabled, restricted, or password-change sessions must return to sign-in.");
			Assert(store.Load().Count == 0, "Rejected remembered sessions must be removed from disk.");
			using (await api.GetAsync("/probe")) { }
			Assert(string.IsNullOrEmpty(server.Requests.Last().Cookie), "Rejected remembered sessions must also clear in-memory cookies.");
		}
	}

	private static async Task RejectedLoginDoesNotPersistAsync()
	{
		foreach (var restrictions in new[]
		{
			new { status = LoginResultStatus.InvalidCredentials, mustChangePassword = false, roles = Array.Empty<string>() },
			new { status = LoginResultStatus.Success, mustChangePassword = true, roles = new[] { "Administrator" } },
			new { status = LoginResultStatus.Success, mustChangePassword = false, roles = new[] { "Member" } }
		})
		{
			using var server = new HttpStub(_ => Response.Json(restrictions,
				$"Set-Cookie: {AuthCookieName}=rejected; Path=/; HttpOnly; Expires={DateTime.UtcNow.AddDays(14):R}"));
			var store = SeededStore(server.BaseUrl);
			using var api = CreateRememberedApi(server.BaseUrl, store);
			await new AuthenticationApiService(api).LoginAsync(Credentials());
			Assert(store.Load().Count == 0, "Failed or restricted login must never save a remembered session.");
			using (await api.GetAsync("/probe")) { }
			Assert(string.IsNullOrEmpty(server.Requests.Last().Cookie), "Rejected login cookies must not remain active in memory.");
		}
	}

	private static async Task RememberedSessionFailureAsync()
	{
		using (var server = new HttpStub(_ => Response.Error(503, "Server temporarily unavailable.")))
		{
			var store = SeededStore(server.BaseUrl);
			using var api = CreateRememberedApi(server.BaseUrl, store);
			await ExpectRestoreFailureAsync(new AuthenticationApiService(api));
			Assert(store.Load().Count == 1, "A server outage must not erase an otherwise remembered session.");
		}
		string unreachableUrl;
		using (var server = new HttpStub(_ => ValidSession())) unreachableUrl = server.BaseUrl;
		var offlineStore = SeededStore(unreachableUrl);
		using (var api = CreateRememberedApi(unreachableUrl, offlineStore))
		{
			await ThrowsAsync<HttpRequestException>(() => new AuthenticationApiService(api).TryRestoreSessionAsync());
			Assert(offlineStore.Load().Count == 1, "Connection failure must retain the remembered session for retry.");
		}
		using (var server = new HttpStub(_ => ValidSession()))
		{
			var store = SeededStore(server.BaseUrl);
			using var api = CreateRememberedApi(server.BaseUrl, store);
			using var canceled = new CancellationTokenSource();
			canceled.Cancel();
			await ThrowsAsync<OperationCanceledException>(() => new AuthenticationApiService(api).TryRestoreSessionAsync(canceled.Token));
			Assert(store.Load().Count == 1, "Canceled startup validation must retain the saved sign-in for retry.");
		}
		foreach (var status in new[] { 401, 403 })
		{
			using var server = new HttpStub(request => request.Target == "/api/v1/auth/login" ? PersistentSignIn() : Response.Error(status, "Session rejected."));
			var store = new MemorySessionStore();
			using var api = CreateRememberedApi(server.BaseUrl, store);
			await new AuthenticationApiService(api).LoginAsync(Credentials());
			using (await api.GetAsync("/probe")) { }
			Assert((store.Load().Count == 0) == (status == 401),
				"Unauthorized responses must forget a remembered session; a forbidden action alone must preserve an authenticated session.");
		}
	}

	private static async Task ExpectRestoreFailureAsync(AuthenticationApiService service)
	{
		try { await service.TryRestoreSessionAsync(); }
		catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException) { return; }
		throw new InvalidOperationException("A temporary server error must be reported instead of silently accepting or discarding the saved session.");
	}

	private static async Task RememberedLogoutAsync()
	{
		foreach (var status in new[] { 204, 500, -1 })
		{
			using var server = new HttpStub(request => request.Target == "/api/v1/auth/login" ? PersistentSignIn() : new Response(status, ""));
			var store = new MemorySessionStore();
			using (var api = CreateRememberedApi(server.BaseUrl, store))
			{
				var auth = new AuthenticationApiService(api);
				await auth.LoginAsync(Credentials());
				Assert(store.Load().Count > 0, "Setup must have saved a persistent session.");
				if (status == 500) await ThrowsAsync<InvalidOperationException>(() => auth.LogoutAsync());
				else if (status == -1)
				{
					using var canceled = new CancellationTokenSource();
					canceled.Cancel();
					await ThrowsAsync<OperationCanceledException>(() => auth.LogoutAsync(canceled.Token));
				}
				else await auth.LogoutAsync();
			}
			using var restarted = CreateRememberedApi(server.BaseUrl, store);
			Assert(await new AuthenticationApiService(restarted).TryRestoreSessionAsync() is null && store.Load().Count == 0,
				"Logout must prevent remembered sign-in after restart even if server sign-out failed or was canceled.");
		}
	}

	private static async Task ExpiredSessionWithUnwritableStoreAsync()
	{
		using var server = new HttpStub(request => request.Target switch
		{
			"/api/v1/auth/login" => PersistentSignIn(),
			"/expired" => Response.Error(401, "Session expired."),
			_ => ValidSession()
		});
		var store = new MemorySessionStore();
		using var api = CreateRememberedApi(server.BaseUrl, store);
		await new AuthenticationApiService(api).LoginAsync(Credentials());
		var expirationEvents = 0;
		api.SessionExpired += (_, _) => expirationEvents++;
		store.ThrowOnClear = true;
		await ThrowsAsync<IOException>(() => api.GetAsync("/expired"));
		Assert(expirationEvents == 1, "A saved-file deletion failure must still notify the main window that authentication expired.");
		using (await api.GetAsync("/probe")) { }
		Assert(string.IsNullOrEmpty(server.Requests.Last().Cookie), "A failed saved-file deletion must still remove expired credentials from memory.");
		using (await api.GetAsync("/expired")) { }
		Assert(expirationEvents == 1, "An already-cleared in-memory session must not emit duplicate expiration notifications.");
	}

	private static MemorySessionStore SeededStore(string url)
	{
		var store = new MemorySessionStore();
		store.Save(new CookieCollection { AuthCookie(new Uri(url)) });
		return store;
	}

	private static Cookie AuthCookie(Uri serverUri, string value = "encrypted-test-ticket") =>
		new(AuthCookieName, value, "/", serverUri.Host) { Expires = DateTime.UtcNow.AddDays(14), HttpOnly = true };

	private static void EncryptedSessionStoreChecks()
	{
		var directory = Path.Combine(Path.GetTempPath(), "CamsRememberMeChecks", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var serverUri = new Uri("https://localhost:7012");
			var firstRunStore = new RememberedSessionStore(serverUri, Path.Combine(directory, "not-created", "sessions"));
			firstRunStore.Clear();
			using (var firstRun = CreateRememberedApi(serverUri.ToString(), firstRunStore))
				Assert(!firstRun.RestoreRememberedSession(), "First startup must permit sign-in when the session directory has never existed.");
			var store = new RememberedSessionStore(serverUri, directory);
			store.Save(new CookieCollection { AuthCookie(serverUri) });
			var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
			Assert(files.Length == 1, "Remembered sign-in must create one isolated encrypted file.");
			Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(files[0])).Contains("encrypted-test-ticket", StringComparison.Ordinal), "Saved authentication tickets must not be stored as plain text.");
			Assert(new RememberedSessionStore(serverUri, directory).Load()[AuthCookieName]?.Value == "encrypted-test-ticket", "The Windows user must be able to decrypt a remembered sign-in after restart.");
			Assert(new RememberedSessionStore(new Uri("https://localhost:7013"), directory).Load().Count == 0 &&
				new RememberedSessionStore(new Uri("http://localhost:7012"), directory).Load().Count == 0,
				"A remembered sign-in must not cross API ports or HTTP/HTTPS origins.");
			var otherOrigin = new RememberedSessionStore(new Uri("https://localhost:7013"), directory);
			otherOrigin.Save(new CookieCollection { AuthCookie(new Uri("https://localhost:7013"), "other-origin-ticket") });
			var otherFile = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Single(file => file != files[0]);
			File.Copy(files[0], otherFile, overwrite: true);
			Assert(otherOrigin.Load().Count == 0, "Copying an encrypted session file to another origin must not make it reusable by that server.");
			File.WriteAllBytes(files[0], [1, 3, 5, 7]);
			Assert(store.Load().Count == 0, "Corrupt encrypted data must fall back to sign-in instead of crashing startup.");
			Assert(!File.Exists(files[0]), "Corrupt session files must be removed so startup can recover.");
			var expired = AuthCookie(serverUri);
			expired.Expires = DateTime.UtcNow.AddMinutes(-1);
			store.Save(new CookieCollection { expired });
			Assert(store.Load().Count == 0, "Expired cookies must not restore.");
			store.Save(new CookieCollection { AuthCookie(serverUri) });
			store.Clear();
			Assert(new RememberedSessionStore(serverUri, directory).Load().Count == 0, "Clearing a remembered session must remove its durable copy.");
		}
		finally
		{
			// This directory is generated above under the system temp folder and contains only this check's files.
			Directory.Delete(directory, recursive: true);
		}
	}

	private sealed class MemorySessionStore : IRememberedSessionStore
	{
		private CookieCollection _cookies = new();
		public bool ThrowOnClear { get; set; }
		public bool ThrowOnSave { get; set; }
		public CookieCollection Load() => Copy(_cookies);
		public void Save(CookieCollection cookies)
		{
			if (ThrowOnSave) throw new IOException("Synthetic saved-session write failure.");
			_cookies = Copy(cookies);
		}
		public void Clear()
		{
			if (ThrowOnClear) throw new IOException("Synthetic saved-session deletion failure.");
			_cookies = new();
		}
		private static CookieCollection Copy(CookieCollection cookies)
		{
			var result = new CookieCollection();
			foreach (Cookie cookie in cookies)
				result.Add(new Cookie(cookie.Name, cookie.Value, cookie.Path, cookie.Domain)
				{
					Expires = cookie.Expires, HttpOnly = cookie.HttpOnly, Secure = cookie.Secure
				});
			return result;
		}
	}
}
