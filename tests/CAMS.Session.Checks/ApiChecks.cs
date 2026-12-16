using CAMS.Winforms.Services;
using System.Text;

namespace SessionChecks;

internal static partial class Program
{
	private static async Task ApiCookieCleanupAsync()
	{
		foreach (var status in new[] { 204, 401, 500, -1 })
		{
			var signIns = 0;
			using var server = new HttpStub(request =>
			{
				if (request.Target == "/api/v1/auth/login") return SignedIn(Interlocked.Increment(ref signIns));
				if (request.Target == "/api/v1/auth/logout")
				{
					Assert(request.Method == "POST", "Logout must use POST.");
					Assert(request.Cookie.Contains("CamsSession=session1", StringComparison.Ordinal) && request.Cookie.Contains("CamsChunk=chunk", StringComparison.Ordinal), "Logout must authenticate using the existing session cookies.");
					Assert(Encoding.UTF8.GetString(request.Body) == "null", "Logout must not send member credentials.");
					return status == 500 ? Response.Error(500, "Server could not complete logout.") : new Response(status, "");
				}
				return Response.Json(new { ok = true });
			});
			using var api = CreateApi(server.BaseUrl);
			var auth = new AuthenticationApiService(api);
			Assert((await auth.LoginAsync(Credentials())).Succeeded, "Cookie setup sign-in must succeed.");
			using (await api.GetAsync("/private/probe")) { }
			Assert(server.Requests.Last().Cookie.Contains("PrivateCookie=value", StringComparison.Ordinal), "Setup must include a cookie outside the authentication path.");
			if (status == 500)
			{
				var error = await ThrowsAsync<InvalidOperationException>(() => auth.LogoutAsync());
				Assert(error.Message.Contains("Server could not complete logout.", StringComparison.Ordinal), "Logout errors must retain the server's explanation.");
			}
			else if (status == -1)
			{
				using var cancellation = new CancellationTokenSource();
				cancellation.Cancel();
				await ThrowsAsync<OperationCanceledException>(() => auth.LogoutAsync(cancellation.Token));
			}
			else await auth.LogoutAsync();
			using (await api.GetAsync("/private/probe")) { }
			Assert(string.IsNullOrEmpty(server.Requests.Last().Cookie), "Logout must clear cookies from every path even on failure or cancellation.");
			using (await api.GetAsync("/api/v1/auth/probe")) { }
			Assert(string.IsNullOrEmpty(server.Requests.Last().Cookie), "Logout must clear authentication cookies and chunks.");
			Assert((await auth.LoginAsync(Credentials())).Succeeded, "The cleared client must allow another sign-in.");
			using (await api.GetAsync("/private/probe")) { }
			Assert(server.Requests.Last().Cookie.Contains("CamsSession=session2", StringComparison.Ordinal), "Reauthentication must use the new session cookie.");
		}
	}
}
