using CAMS.Winforms.Api;
using CAMS.Winforms.Configuration;
using CAMS.Winforms.Services;

namespace CAMS.Winforms;

internal static class Program
{
	[STAThread]
	static void Main()
	{
		ApplicationConfiguration.Initialize();


		try
		{
			var settings =
				AppSettings.Load();


			string? signInMessage = null;
			var restoreSession = true;
			while (true)
			{
				// Each sign-in owns a fresh cookie container and fresh forms.
				using var apiClient = new CamsApiClient(settings);
				var authenticationService = new AuthenticationApiService(apiClient);
				using (var loginForm = new LoginForm(authenticationService, signInMessage, restoreSession))
				{
					if (loginForm.ShowDialog() != DialogResult.OK)
					{
						return;
					}
				}
				restoreSession = false;

				using var mainForm = new MainForm(apiClient);
				System.Windows.Forms.Application.Run(mainForm);
				if (!mainForm.LogoutRequested)
				{
					return;
				}

				signInMessage = mainForm.LogoutErrorMessage;
			}
		}
		catch (Exception exception)
		{
			MessageBox.Show(
				exception.Message,
				"CAMS",
				MessageBoxButtons.OK,
				MessageBoxIcon.Error);
		}
	}
}
