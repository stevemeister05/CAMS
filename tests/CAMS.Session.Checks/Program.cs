using CAMS.Application.Authentication;
using CAMS.Winforms;
using CAMS.Winforms.Api;
using CAMS.Winforms.Authentication;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Services;
using System.Diagnostics;
using System.Reflection;

namespace SessionChecks;

internal static partial class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		try
		{
			if (args.Contains("--remembered-startup", StringComparer.Ordinal))
			{
				ProductionRememberedStartup();
				Console.WriteLine("PASS: Real Program restores a remembered sign-in without submitting credentials");
				return 0;
			}
			ProductionProgramLoop();
			Console.WriteLine("PASS: Real Program login/logout loop returns a blank sign-in and creates a fresh main session");
			RunRememberedStartupProcess();
			var failures = new List<Exception>();
			Application.ThreadException += (_, args) => failures.Add(args.Exception);
			using var host = new Form { Opacity = 0, ShowInTaskbar = false };
			var result = 1;
			host.Shown += async (_, _) =>
			{
				try
				{
					await RememberedSessionChecksAsync();
					Console.WriteLine("PASS: Remembered sign-in restoration, renewal, rejection, temporary failures, and durable logout");
					EncryptedSessionStoreChecks();
					Console.WriteLine("PASS: Encrypted session storage is server-scoped and recovers from expiration or corruption");
					await ApiCookieCleanupAsync();
					Console.WriteLine("PASS: Logout endpoint, success/expired/error/cancel paths clear all cookies and allow reauthentication");
					await PendingAttendanceLogoutAsync(host);
					Console.WriteLine("PASS: Logout disables navigation and awaits attendance and hardware before signing out");
					await FailedLogoutAsync(host);
					Console.WriteLine("PASS: Failed server sign-out still closes the local session and displays the warning on sign-in");
					await ExpiredSessionLogoutAsync(host);
					Console.WriteLine("PASS: Expired authenticated sessions clear remembered sign-in and safely return to login");
					Assert(failures.Count == 0, "Session UI produced an unhandled exception.");
					Console.WriteLine("All 8 session API/UI check groups passed.");
					result = 0;
				}
				catch (Exception exception) { Console.Error.WriteLine($"FAIL: {exception}"); }
				finally { host.Close(); }
			};
			Application.Run(host);
			return result;
		}
		catch (Exception exception) { Console.Error.WriteLine($"FAIL: {exception}"); return 1; }
	}
	private static void RunRememberedStartupProcess()
	{
		// WinForms startup configuration must run before any window in each process.
		var startInfo = new ProcessStartInfo("dotnet")
		{
			UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
			CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
		};
		startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
		startInfo.ArgumentList.Add("--remembered-startup");
		using var process = Process.Start(startInfo)!;
		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(35000))
		{
			process.Kill(entireProcessTree: true);
			throw new TimeoutException("Remembered startup check process did not exit.");
		}
		Console.Write(output.GetAwaiter().GetResult());
		Assert(process.ExitCode == 0, "Remembered startup check failed: " + error.GetAwaiter().GetResult());
	}
	private static CamsApiClient CreateApi(string url) => new(new AppSettings { ApiBaseUrl = url }, new MemorySessionStore());
	private static Response SignedIn(int number = 1) => Response.Json(new
	{
		status = LoginResultStatus.Success, mustChangePassword = false, roles = new[] { "Administrator" }
	}, $"Set-Cookie: CamsSession=session{number}; Path=/; HttpOnly", "Set-Cookie: CamsChunk=chunk; Path=/api/v1/auth", "Set-Cookie: PrivateCookie=value; Path=/private");
	private static Response EmptyEvents() => Response.Json(new { items = Array.Empty<object>(), page = 1, pageSize = 100, totalCount = 0 });
	private static LoginRequest Credentials() => new() { UserName = "test-admin", Password = "test-password", RememberMe = true };
	private static T Field<T>(object instance, string name) =>
		(T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
	private static Task CallTask(object instance, string method, params object[] args) =>
		(Task)instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, args)!;
	private static void Assert(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(message);
	}
	private static async Task UntilAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (!condition())
		{
			if (DateTime.UtcNow >= deadline) throw new TimeoutException("Expected session state was not reached.");
			await Task.Delay(10);
		}
	}
	private static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
	{
		try { await action(); }
		catch (T exception) { return exception; }
		throw new InvalidOperationException($"Expected {typeof(T).Name}.");
	}
}
