using CAMS.Application.Authentication;
using CAMS.Winforms.Services;

namespace CAMS.Winforms;

public partial class LoginForm
	: Form
{
	private readonly AuthenticationApiService?
		_authenticationService;

	private readonly bool _restoreSession;


	public LoginForm()
	{
		InitializeComponent();

		InitializePage();
	}


	public LoginForm(
		AuthenticationApiService authenticationService,
		string? initialMessage = null,
		bool restoreSession = false)
		: this()
	{
		_authenticationService =
			authenticationService;
		_restoreSession = restoreSession;

		if (!string.IsNullOrWhiteSpace(initialMessage))
		{
			ShowError(initialMessage);
		}
	}


	private void InitializePage()
	{
		Text =
			"CAMS - Sign In";

		StartPosition =
			FormStartPosition.CenterScreen;

		FormBorderStyle =
			FormBorderStyle.FixedSingle;

		MaximizeBox =
			false;


		AcceptButton =
			btnLogin;


		lblError.Visible =
			false;
	}


	private async void btnLogin_Click(
		object sender,
		EventArgs e)
	{
		await LoginAsync();
	}

	protected override async void OnShown(EventArgs e)
	{
		base.OnShown(e);
		if (!_restoreSession || _authenticationService is null) return;
		SetLoading(true);
		btnLogin.Text = "Checking sign-in...";
		try
		{
			var session = await _authenticationService.TryRestoreSessionAsync();
			if (IsDisposed) return;
			if (session is not null)
			{
				DialogResult = DialogResult.OK;
				Close();
			}
		}
		catch (Exception exception)
		{
			if (!IsDisposed)
			{
				ShowError(exception is HttpRequestException or OperationCanceledException
					? "Unable to check your saved sign-in. Please sign in or reopen CAMS to retry."
					: "Unable to restore your saved sign-in. Please sign in again.");
			}
		}
		finally
		{
			if (!IsDisposed) SetLoading(false);
		}
	}


	private async Task LoginAsync()
	{
		HideError();


		var userName =
			txtUserName.Text
				.Trim();

		var password =
			txtPassword.Text;


		if (
			string.IsNullOrWhiteSpace(
				userName)
		)
		{
			ShowError(
				"Username is required.");

			txtUserName.Focus();

			return;
		}


		if (
			string.IsNullOrWhiteSpace(
				password)
		)
		{
			ShowError(
				"Password is required.");

			txtPassword.Focus();

			return;
		}


		if (
			_authenticationService is null
		)
		{
			ShowError(
				"Authentication service is not available.");

			return;
		}


		SetLoading(
			true);


		try
		{
			var request =
				new LoginRequest
				{
					UserName =
						userName,

					Password =
						password,

					RememberMe =
						chkRememberMe.Checked
				};


			var result =
				await _authenticationService
					.LoginAsync(
						request);
			if (!result.Succeeded)
			{
				ShowError(
					result.Message ?? "Invalid username or password.");

				return;
			}

			if (
				result.MustChangePassword
			)
			{
				ShowError(
					"You must change your password before using CAMS WinForms.");

				return;
			}


			if (
				!AuthenticationApiService.CanAccessWinForms(
					result.Roles)
			)
			{
				ShowError(
					"You do not have permission to use CAMS WinForms.");

				return;
			}


			DialogResult = DialogResult.OK;
			Close();
		}
		catch (HttpRequestException)
		{
			ShowError(
				"Unable to connect to the CAMS server.");
		}
		catch (TaskCanceledException)
		{
			ShowError(
				"The connection to the CAMS server timed out.");
		}
		catch (Exception exception)
		{
			ShowError(
				exception.Message);
		}
		finally
		{
			SetLoading(
				false);
		}
	}


	private void SetLoading(
		bool loading)
	{
		txtUserName.Enabled =
			!loading;

		txtPassword.Enabled =
			!loading;

		chkRememberMe.Enabled =
			!loading;

		btnLogin.Enabled =
			!loading;


		btnLogin.Text =
			loading
				? "Signing in..."
				: "Sign In";


		Cursor =
			loading
				? Cursors.WaitCursor
				: Cursors.Default;
	}


	private void ShowError(
		string message)
	{
		lblError.Text =
			message;

		lblError.Visible =
			true;
	}


	private void HideError()
	{
		lblError.Text =
			string.Empty;

		lblError.Visible =
			false;
	}
}
