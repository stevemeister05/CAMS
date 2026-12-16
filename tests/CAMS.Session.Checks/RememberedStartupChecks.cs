using CAMS.Winforms;
using CAMS.Winforms.Authentication;
using System.Net;
using System.Reflection;
using System.Text.Json;

namespace SessionChecks;

internal static partial class Program
{
	private static void ProductionRememberedStartup()
	{
		using var server = new HttpStub(request => request.Target == "/api/v1/auth/session" ? ValidSession() : EmptyEvents());
		// An ephemeral loopback origin isolates this test from saved sign-ins for real CAMS servers.
		var store = new RememberedSessionStore(new Uri(server.BaseUrl));
		store.Save(new CookieCollection { AuthCookie(new Uri(server.BaseUrl)) });
		var settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
		var previousSettings = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
		File.WriteAllText(settingsPath, JsonSerializer.Serialize(new { ApiBaseUrl = server.BaseUrl }));
		using var driver = new System.Windows.Forms.Timer { Interval = 25 };
		Exception? failure = null;
		var openedMain = false;
		var deadline = DateTime.UtcNow.AddSeconds(25);
		driver.Tick += (_, _) =>
		{
			try
			{
				if (DateTime.UtcNow >= deadline) throw new TimeoutException("Remembered startup did not reach the main window.");
				var login = Application.OpenForms.OfType<LoginForm>().FirstOrDefault();
				if (login is not null)
				{
					login.Opacity = 0;
					Assert(Field<TextBoxBase>(login, "txtPassword").Text.Length == 0, "Startup restoration must not refill or submit a password.");
				}
				var main = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
				if (main is null) return;
				main.Opacity = 0;
				if (!Field<Button>(main, "btnLogout").Enabled) return;
				openedMain = true;
				driver.Stop();
				main.Close();
			}
			catch (Exception exception)
			{
				failure ??= exception;
				driver.Stop();
				foreach (var form in Application.OpenForms.Cast<Form>().ToArray())
				{
					if (form is MainForm) form.GetType().GetField("_canClose", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(form, true);
					form.Close();
				}
			}
		};
		EventHandler idle = (_, _) => { if (!driver.Enabled && failure is null && !openedMain) driver.Start(); };
		Application.Idle += idle;
		try
		{
			typeof(MainForm).Assembly.GetType("CAMS.Winforms.Program")!.GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
		}
		finally
		{
			driver.Stop();
			Application.Idle -= idle;
			store.Clear();
			if (previousSettings is null) File.Delete(settingsPath); else File.WriteAllText(settingsPath, previousSettings);
		}
		if (failure is not null) throw new InvalidOperationException("Remembered startup failed.", failure);
		Assert(openedMain, "Remembered startup must open the main window.");
		Assert(server.Requests.Count(request => request.Target == "/api/v1/auth/session") == 1 &&
			server.Requests.All(request => request.Target != "/api/v1/auth/login"), "Remembered startup must validate exactly once and never submit credentials.");
		Assert(server.Requests.First().Cookie.Contains($"{AuthCookieName}=encrypted-test-ticket", StringComparison.Ordinal), "The real startup flow must send the decrypted saved ticket to its own server.");
	}
}
