using CAMS.Winforms;
using CAMS.Winforms.Controls;
using System.Reflection;
using System.Text.Json;

namespace SessionChecks;

internal static partial class Program
{
	private static void ProductionProgramLoop()
	{
		var signIns = 0;
		using var server = new HttpStub(request =>
		{
			if (request.Target == "/api/v1/auth/login")
			{
				Assert(string.IsNullOrEmpty(request.Cookie), "Each Program sign-in must start with a fresh cookie session.");
				return SignedIn(Interlocked.Increment(ref signIns));
			}
			if (request.Target == "/api/v1/auth/logout") return new Response(204, "");
			return EmptyEvents();
		});
		var settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
		var previousSettings = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
		File.WriteAllText(settingsPath, JsonSerializer.Serialize(new { ApiBaseUrl = server.BaseUrl }));
		using var driver = new System.Windows.Forms.Timer { Interval = 25 };
		LoginForm? firstLogin = null;
		MainForm? firstMain = null;
		Control? firstContent = null;
		object? firstApi = null;
		var stage = 0;
		Exception? failure = null;
		var deadline = DateTime.UtcNow.AddSeconds(25);
		void Abort(Exception exception)
		{
			failure ??= exception;
			driver.Stop();
			foreach (var form in Application.OpenForms.Cast<Form>().ToArray())
			{
				if (form is MainForm)
					form.GetType().GetField("_canClose", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(form, true);
				form.Close();
			}
		}
		driver.Tick += (_, _) =>
		{
			try
			{
				if (DateTime.UtcNow >= deadline) throw new TimeoutException($"Real Program loop stalled at stage {stage}; sign-ins={signIns}; requests={string.Join(", ", server.Requests.Select(request => request.Target))}.");
				var login = Application.OpenForms.OfType<LoginForm>().FirstOrDefault();
				var main = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
				if (login is not null) login.Opacity = 0;
				if (main is not null) main.Opacity = 0;
				if (stage == 1 && login is not null && Field<Label>(login, "lblError").Visible)
					throw new InvalidOperationException("Initial sign-in failed: " + Field<Label>(login, "lblError").Text);
				if (stage == 0 && login is not null && Field<Button>(login, "btnLogin").Enabled)
				{
					firstLogin = login;
					stage = 1;
					SignIn(login, "first-admin");
				}
				else if (stage == 1 && main is not null && Field<Button>(main, "btnLogout").Enabled)
				{
					Assert(firstLogin!.IsDisposed, "Program must dispose the first login before running its main form.");
					AssertMenu(main);
					firstMain = main;
					firstContent = Field<Panel>(main, "pnlContent").Controls.Cast<Control>().Single();
					firstApi = Field<object>(main, "_apiClient");
					stage = 2;
					Field<Button>(main, "btnLogout").PerformClick();
				}
				else if (stage == 2 && login is not null && !ReferenceEquals(login, firstLogin))
				{
					Assert(firstMain!.IsDisposed && firstContent!.IsDisposed, "Logout must dispose the old main form and member/event content.");
					Assert(Field<TextBoxBase>(login, "txtUserName").Text.Length == 0 && Field<TextBoxBase>(login, "txtPassword").Text.Length == 0 &&
						!Field<CheckBox>(login, "chkRememberMe").Checked, "Logout must return to a blank sign-in form.");
					stage = 3;
					SignIn(login, "second-admin");
				}
				else if (stage == 3 && main is not null && !ReferenceEquals(main, firstMain) && Field<Button>(main, "btnLogout").Enabled)
				{
					AssertMenu(main);
					Assert(!ReferenceEquals(firstApi, Field<object>(main, "_apiClient")), "Relogin must create a new HTTP client/session.");
					var content = Field<Panel>(main, "pnlContent").Controls.Cast<Control>().Single();
					Assert(content is TodayEventsControl && !ReferenceEquals(content, firstContent), "Relogin must create fresh page controls.");
					main.WindowState = FormWindowState.Normal;
					main.ClientSize = new Size(1200, 700);
					var screenshot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../obj/session-menu.png"));
					Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
					using (var bitmap = new Bitmap(main.Width, main.Height))
					{
						main.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
						bitmap.Save(screenshot);
					}
					Console.WriteLine($"Main menu screenshot: {screenshot}");
					stage = 4;
					main.Close();
				}
			}
			catch (Exception exception) { Abort(exception); }
		};
		EventHandler idle = (_, _) => { if (!driver.Enabled && failure is null) driver.Start(); };
		Application.Idle += idle;
		try
		{
			typeof(MainForm).Assembly.GetType("CAMS.Winforms.Program")!.GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
		}
		finally
		{
			driver.Stop();
			Application.Idle -= idle;
			if (previousSettings is null) File.Delete(settingsPath); else File.WriteAllText(settingsPath, previousSettings);
		}
		if (failure is not null) throw new InvalidOperationException("Real Program loop failed.", failure);
		Assert(stage == 4 && signIns == 2, "Program must complete login, logout, and relogin before normal exit.");
		Assert(server.Requests.Count(request => request.Target == "/api/v1/auth/logout") == 1, "Only the Logout action must call the server logout endpoint.");
	}
	private static void SignIn(LoginForm login, string name)
	{
		Field<TextBoxBase>(login, "txtUserName").Text = name;
		Field<TextBoxBase>(login, "txtPassword").Text = "test-password";
		Field<CheckBox>(login, "chkRememberMe").Checked = true;
		Field<Button>(login, "btnLogin").PerformClick();
	}
	private static void AssertMenu(MainForm main)
	{
		var menu = Field<Panel>(main, "pnlSidebar").Controls.OfType<Button>().Select(button => button.Text).ToArray();
		Assert(menu.Length == 3 && menu.Contains("Today's Events") && menu.Contains("Fingerprint Registration") && menu.Contains("Logout"),
			"The sidebar must contain only Today's Events, Fingerprint Registration, and Logout.");
	}
}
