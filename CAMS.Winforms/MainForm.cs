using CAMS.Winforms.Api;
using CAMS.Winforms.Controls;
using CAMS.Winforms.Fingerprint;
using CAMS.Winforms.Forms;
using CAMS.Winforms.Services;

namespace CAMS.Winforms;

public partial class MainForm
	: Form
{
	private CamsApiClient?
		_apiClient;

	private AuthenticationApiService? _authenticationService;

	private EventApiService?
		_eventService;

	private AttendanceApiService?
		_attendanceService;

	private MemberApiService?
		_memberService;


	private IFingerprintEnroller?
		_fingerprintEnroller;

	private IFingerprintScanner?
		_fingerprintScanner;

	private bool _navigating;
	private bool _closing;
	private bool _canClose;
	private bool _loggingOut;
	private bool _exitAfterLogout;
	private volatile bool _sessionExpired;

	public bool LogoutRequested { get; private set; }
	public string? LogoutErrorMessage { get; private set; }

	public MainForm()
	{
		InitializeComponent();

		InitializePage();
	}


	public MainForm(
		CamsApiClient apiClient,
		IFingerprintScanner? fingerprintScanner = null,
		IFingerprintEnroller? fingerprintEnroller = null) : this()
	{
		ArgumentNullException.ThrowIfNull(apiClient);
		_authenticationService = new AuthenticationApiService(apiClient);

		_apiClient =
			apiClient;
		_apiClient.SessionExpired += ApiClient_SessionExpired;


		_eventService =
			new EventApiService(
				apiClient);


		_attendanceService =
			new AttendanceApiService(
				apiClient);

		_memberService =
			new MemberApiService(
				apiClient);

		_fingerprintEnroller =
			fingerprintEnroller ?? new FutronicFingerprintEnroller();

		_fingerprintScanner = fingerprintScanner ?? new FutronicFingerprintScanner();
		_ = ShowTodayEventsAsync();
	}


	private void InitializePage()
	{
		lblPageTitle.Width = 300;

		Text =
			"CAMS - Church Attendance Management System";

		StartPosition =
			FormStartPosition.CenterScreen;

		WindowState =
			FormWindowState.Maximized;

		MinimumSize =
			new Size(
				1100,
				700);
	}


	private async Task ShowTodayEventsAsync()
	{
		if (_eventService is null)
		{
			return;
		}


		await NavigateAsync(() =>
		{
			var control = new TodayEventsControl(_eventService);
			control.AttendanceRequested += TodayEventsControl_AttendanceRequested;
			return control;
		}, "Today's Events");
	}

	private async void TodayEventsControl_AttendanceRequested(
		object? sender,
		Guid eventId)
	{
		await ShowEventAttendanceAsync(
			eventId);
	}

	private async Task ShowEventAttendanceAsync(Guid eventId)
	{
		if (
			_attendanceService is null ||
			_fingerprintScanner is null
		)
		{
			return;
		}


		await NavigateAsync(() =>
		{
			var control = new AttendanceControl(eventId, _attendanceService, _fingerprintScanner);
			control.BackRequested += AttendanceControl_BackRequested;
			return control;
		}, "Event Attendance");
	}


	private async void AttendanceControl_BackRequested(
		object? sender,
		EventArgs e)
	{
		await ShowTodayEventsAsync();
	}

	private async Task NavigateAsync(Func<Control> createControl, string title)
	{
		if (_navigating || _closing)
		{
			return;
		}

		_navigating = true;
		SetNavigationEnabled(false);
		try
		{
			await StopCurrentAttendanceAsync();
			if (_closing || IsDisposed)
			{
				return;
			}

			lblPageTitle.Text = title;
			ShowContent(createControl());
		}
		catch (Exception exception)
		{
			MessageBox.Show(this, exception.Message, "CAMS", MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
		finally
		{
			_navigating = false;
			if (!IsDisposed)
			{
				SetNavigationEnabled(!_closing);
			}
		}
	}

	private Task StopCurrentAttendanceAsync() =>
		pnlContent.Controls.OfType<AttendanceControl>().FirstOrDefault()?.StopAsync() ?? Task.CompletedTask;

	private void SetNavigationEnabled(bool enabled)
	{
		btnTodaysEvents.Enabled = enabled;
		btnFingerprintRegistration.Enabled = enabled;
		btnLogout.Enabled = enabled && _authenticationService is not null;
	}


	private void ShowContent(
		Control control)
	{
		pnlContent.SuspendLayout();


		try
		{
			foreach (
				Control existingControl in
				pnlContent.Controls
					.Cast<Control>()
					.ToList()
			)
			{
				existingControl.Dispose();
			}


			pnlContent.Controls.Clear();


			control.Dock =
				DockStyle.Fill;


			pnlContent.Controls.Add(
				control);
		}
		finally
		{
			pnlContent.ResumeLayout();
		}
	}


	private async void btnTodayEvents_Click(
		object sender,
		EventArgs e)
	{
		await ShowTodayEventsAsync();
	}

	private async void btnFingerprintRegistration_Click(object sender, EventArgs e)
	{
		if (_memberService is null)
		{
			return;
		}

		await NavigateAsync(() =>
		{
			var control = new FingerprintRegistrationControl(_memberService);
			control.EnrollmentRequested += (_, member) =>
				ShowFingerprintEnrollment(member.Id, $"{member.FullName} ({member.MobileNumber})");
			return control;
		}, "Fingerprint Registration");
	}

	private async void btnLogout_Click(object sender, EventArgs e) => await LogoutAsync();

	private void ApiClient_SessionExpired(object? sender, EventArgs e)
	{
		_sessionExpired = true;
		if (!IsDisposed && IsHandleCreated)
		{
			try { BeginInvoke(new Action(async () => await EndExpiredSessionAsync())); }
			catch (InvalidOperationException) when (IsDisposed || Disposing) { }
		}
	}

	protected override async void OnShown(EventArgs e)
	{
		base.OnShown(e);
		if (_sessionExpired) await EndExpiredSessionAsync();
	}

	private async Task EndExpiredSessionAsync()
	{
		while (_navigating && !_closing && !IsDisposed) await Task.Delay(25);
		if (_closing || IsDisposed) return;
		LogoutErrorMessage = "Your sign-in has expired. Please sign in again.";
		await LogoutAsync();
	}

	private async Task LogoutAsync()
	{
		if (_loggingOut || _closing || _navigating || _authenticationService is null)
		{
			return;
		}

		_loggingOut = _closing = true;
		SetNavigationEnabled(false);
		btnLogout.Text = "Signing out...";
		pnlContent.Enabled = false;

		try
		{
			await StopCurrentAttendanceAsync();
			if (_fingerprintScanner is not null)
			{
				await _fingerprintScanner.StopAsync();
			}

			await _authenticationService.LogoutAsync();
		}
		catch (Exception exception)
		{
			LogoutErrorMessage = exception switch
			{
				HttpRequestException => "Signed out locally. CAMS server is unreachable.",
				OperationCanceledException => "Signed out locally. Server sign-out timed out.",
				_ => "Signed out locally. Server sign-out was not confirmed."
			};
		}
		finally
		{
			// Also clear locally if cleanup failed before the logout request began.
			try { _apiClient?.ClearSession(); }
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				LogoutErrorMessage = "Signed out locally, but the saved sign-in file could not be removed. " +
					"Please check permissions for your CAMS session folder.";
			}
			LogoutRequested = !_exitAfterLogout;
			_canClose = true;
			Close();
		}
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (_loggingOut && !_canClose)
		{
			_exitAfterLogout = true;
		}

		if (!_canClose && _fingerprintScanner is not null)
		{
			e.Cancel = true;
			if (!_closing)
			{
				_closing = true;
				SetNavigationEnabled(false);
				_ = CompleteCloseAsync();
			}
		}
		base.OnFormClosing(e);
	}

	private async Task CompleteCloseAsync()
	{
		await Task.Yield();
		try
		{
			await StopCurrentAttendanceAsync();
			if (_fingerprintScanner is not null)
			{
				await _fingerprintScanner.StopAsync();
			}
			_canClose = true;
			Close();
		}
		catch (Exception exception)
		{
			_closing = false;
			SetNavigationEnabled(true);
			MessageBox.Show(this, exception.Message, "CAMS", MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		if (_apiClient is not null) _apiClient.SessionExpired -= ApiClient_SessionExpired;
		_fingerprintEnroller?.Dispose();
		_fingerprintScanner?.Dispose();
		base.OnFormClosed(e);
	}

	private DialogResult ShowFingerprintEnrollment(
		Guid memberId,
		string memberName)
	{
		if (
			_memberService is null ||
			_fingerprintEnroller is null
		)
		{
			MessageBox.Show(
				this,
				"Fingerprint enrollment is not available.",
				"CAMS",
				MessageBoxButtons.OK,
				MessageBoxIcon.Warning);


			return
				DialogResult.Abort;
		}


		using var form =
			new FingerprintEnrollmentForm(
				memberId,
				memberName,
				_memberService,
				_fingerprintEnroller);


		return
			form.ShowDialog(
				this);
	}
}
