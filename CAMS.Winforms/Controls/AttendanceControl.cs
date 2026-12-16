using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms.Fingerprint;
using CAMS.Winforms.Services;

namespace CAMS.Winforms.Controls;

public partial class AttendanceControl : UserControl
{
	private readonly Guid _eventId;
	private readonly AttendanceApiService? _attendanceService;
	private readonly IFingerprintScanner? _fingerprintScanner;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly Dictionary<Guid, AttendanceListItemResponse> _attendances = new();
	private readonly Dictionary<(Guid, AttendanceAction), long> _recentAttempts = new();
	private AttendancePageResponse? _attendancePage;
	private IReadOnlyList<FingerprintReference> _references = [];
	private AttendanceAction _selectedAction = AttendanceAction.TimeIn;
	private Task? _loadTask;
	private Task? _recordingTask;
	private Task? _stopTask;
	private bool _loading;
	private bool _processingFingerprint;
	private bool _subscribed;
	private bool _stopping;
	private bool _disposed;
	private long _feedbackUntil;
	private int _scanGeneration;

	public event EventHandler? BackRequested;

	public AttendanceControl()
	{
		InitializeComponent();
		Dock = DockStyle.Fill;
		dgvAttendance.AutoGenerateColumns = false;
		dgvAttendance.ReadOnly = true;
		dgvAttendance.AllowUserToAddRows = false;
		dgvAttendance.AllowUserToDeleteRows = false;
		dgvAttendance.AllowUserToResizeRows = false;
		dgvAttendance.MultiSelect = false;
		dgvAttendance.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
		dgvAttendance.RowHeadersVisible = false;
		lblScannerStatus.Text = "Scanner stopped";
		lblScannerMessage.Text = "Loading event and enrolled fingerprints...";
		lblAttendanceCount.Text = "0 members";
		UpdateAttendanceMode();
		UpdateControls();
	}

	public AttendanceControl(Guid eventId, AttendanceApiService attendanceService,
		IFingerprintScanner fingerprintScanner) : this()
	{
		if (eventId == Guid.Empty)
			throw new ArgumentException("Event ID is required.", nameof(eventId));
		ArgumentNullException.ThrowIfNull(attendanceService);
		ArgumentNullException.ThrowIfNull(fingerprintScanner);
		_eventId = eventId;
		_attendanceService = attendanceService;
		_fingerprintScanner = fingerprintScanner;
	}

	protected override async void OnLoad(EventArgs e)
	{
		base.OnLoad(e);
		if (!DesignMode && _attendanceService is not null)
			await RefreshAsync();
	}

	private bool CanUpdate => !_disposed && !_stopping && !IsDisposed;

	private Task RefreshAsync()
	{
		if (!CanUpdate || _loading || _processingFingerprint || _attendanceService is null)
			return Task.CompletedTask;
		_loadTask = RefreshCoreAsync(_lifetime.Token);
		return _loadTask;
	}

	private async Task RefreshCoreAsync(CancellationToken cancellationToken)
	{
		_loading = true;
		UnsubscribeScanner();
		_feedbackUntil = 0;
		UpdateControls();
		lblStatus.Text = "Loading event attendance...";
		lblStatus.Visible = true;
		lblScannerStatus.Text = "Preparing scanner";
		lblScannerMessage.ForeColor = SystemColors.ControlText;
		lblScannerMessage.Text = "Loading enrolled fingerprints...";
		try
		{
			if (_fingerprintScanner is not null)
				await _fingerprintScanner.StopAsync();
			Interlocked.Increment(ref _scanGeneration);
			cancellationToken.ThrowIfCancellationRequested();
			var page = await _attendanceService!.GetByEventAsync(_eventId, cancellationToken);
			if (!CanUpdate) return;
			_attendancePage = page;
			_attendances.Clear();
			foreach (var attendance in page.Attendances)
				_attendances[attendance.MemberId] = attendance;
			RenderAttendancePage();
			var references = await _attendanceService.GetFingerprintReferencesAsync(cancellationToken);
			if (!CanUpdate) return;
			if (references.Count == 0)
			{
				lblScannerStatus.Text = "No enrolled fingerprints";
				lblScannerMessage.Text = "Register a member's fingerprint first, then choose Refresh.";
				return;
			}
			_references = references;
			if (_fingerprintScanner is null)
			{
				lblScannerStatus.Text = "Scanner unavailable";
				return;
			}
			SubscribeScanner();
			await _fingerprintScanner.StartIdentificationAsync(references, cancellationToken);
			if (CanUpdate && _fingerprintScanner.IsRunning)
			{
				UpdateScannerStatus();
				lblScannerMessage.Text = $"Place an enrolled finger on the scanner to {ActionText(_selectedAction).ToLowerInvariant()}.";
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// Navigation cancels reads and scanner startup.
		}
		catch (Exception exception)
		{
			if (CanUpdate)
			{
				lblStatus.Text = ErrorMessage(exception);
				lblStatus.Visible = true;
				lblScannerStatus.Text = "Scanner unavailable";
				SetFeedback(ErrorMessage(exception) + " Choose Refresh to try again.", Color.Firebrick);
			}
		}
		finally
		{
			_loading = false;
			if (CanUpdate) UpdateControls();
		}
	}

	private void RenderAttendancePage()
	{
		var @event = _attendancePage!.Event;
		lblEventName.Text = @event.Name;
		lblEventDate.Text = @event.EventDate.ToString("dddd, MMMM d, yyyy");
		lblTimeInWindow.Text = FormatWindow(@event.AttendanceTimeInStart, @event.AttendanceTimeInEnd);
		lblTimeOutWindow.Text = FormatWindow(@event.AttendanceTimeOutStart, @event.AttendanceTimeOutEnd);
		UpdateAttendanceMode();
		RenderAttendances();
	}

	private void RenderAttendances()
	{
		dgvAttendance.Rows.Clear();
		foreach (var attendance in _attendances.Values.OrderBy(value => value.MemberName))
		{
			var index = dgvAttendance.Rows.Add(attendance.MemberName,
				FormatAttendanceTime(attendance.TimeIn), FormatAttendanceTime(attendance.TimeOut));
			dgvAttendance.Rows[index].Tag = attendance;
		}
		lblAttendanceCount.Text = _attendances.Count == 1 ? "1 member" : $"{_attendances.Count} members";
		lblStatus.Text = "No attendance has been recorded yet.";
		lblStatus.Visible = _attendances.Count == 0;
	}

	private void SubscribeScanner()
	{
		if (_subscribed || _fingerprintScanner is null) return;
		_fingerprintScanner.Connected += FingerprintScanner_ConnectionChanged;
		_fingerprintScanner.Disconnected += FingerprintScanner_ConnectionChanged;
		_fingerprintScanner.FingerPlaced += FingerprintScanner_FingerPlaced;
		_fingerprintScanner.FingerRemoved += FingerprintScanner_FingerRemoved;
		_fingerprintScanner.FingerprintIdentified += FingerprintScanner_FingerprintIdentified;
		_fingerprintScanner.FingerprintNotRecognized += FingerprintScanner_FingerprintNotRecognized;
		_fingerprintScanner.ScanFailed += FingerprintScanner_ScanFailed;
		_subscribed = true;
	}

	private void UnsubscribeScanner()
	{
		if (!_subscribed || _fingerprintScanner is null) return;
		_fingerprintScanner.Connected -= FingerprintScanner_ConnectionChanged;
		_fingerprintScanner.Disconnected -= FingerprintScanner_ConnectionChanged;
		_fingerprintScanner.FingerPlaced -= FingerprintScanner_FingerPlaced;
		_fingerprintScanner.FingerRemoved -= FingerprintScanner_FingerRemoved;
		_fingerprintScanner.FingerprintIdentified -= FingerprintScanner_FingerprintIdentified;
		_fingerprintScanner.FingerprintNotRecognized -= FingerprintScanner_FingerprintNotRecognized;
		_fingerprintScanner.ScanFailed -= FingerprintScanner_ScanFailed;
		_subscribed = false;
	}

	private void FingerprintScanner_ConnectionChanged(object? sender, EventArgs e) => RunOnUiThread(UpdateScannerStatus);
	private void FingerprintScanner_FingerPlaced(object? sender, EventArgs e) =>
		RunOnUiThread(() => ShowPrompt($"Place an enrolled finger on the scanner to {ActionText(_selectedAction).ToLowerInvariant()}."));
	private void FingerprintScanner_FingerRemoved(object? sender, EventArgs e) =>
		RunOnUiThread(() => ShowPrompt("Lift your finger from the scanner."));
	private void FingerprintScanner_FingerprintNotRecognized(object? sender, EventArgs e) => RunOnUiThread(() =>
	{
		if (!_processingFingerprint && !_loading)
			SetFeedback("Fingerprint not recognized. Try again with an enrolled finger.", Color.DarkOrange);
	});
	private void FingerprintScanner_ScanFailed(object? sender, FingerprintScanFailedEventArgs e) => RunOnUiThread(() =>
	{
		UpdateScannerStatus();
		if (!_processingFingerprint)
			SetFeedback(e.Message + " Choose Refresh to reconnect if needed.", Color.Firebrick);
	});
	private void FingerprintScanner_FingerprintIdentified(object? sender, FingerprintIdentifiedEventArgs e) => RunOnUiThread(() =>
	{
		if (!_loading && !_processingFingerprint && _attendancePage is not null && e.MemberId != Guid.Empty)
			_recordingTask = RecordIdentifiedMemberAsync(e.MemberId, _selectedAction);
	});

	private async Task RecordIdentifiedMemberAsync(Guid memberId, AttendanceAction action)
	{
		if (_attendances.TryGetValue(memberId, out var existing) &&
			(action == AttendanceAction.TimeIn || existing.TimeOut is not null))
		{
			SetFeedback($"{existing.MemberName} has already recorded {ActionText(action).ToLowerInvariant()}.", Color.DarkOrange);
			return;
		}
		var key = (memberId, action);
		var now = Environment.TickCount64;
		if (_recentAttempts.TryGetValue(key, out var previous) && now - previous < 3000) return;
		_recentAttempts[key] = now;
		_processingFingerprint = true;
		UpdateControls();
		lblScannerMessage.ForeColor = SystemColors.ControlText;
		lblScannerMessage.Text = $"Recording {ActionText(action).ToLowerInvariant()}...";
		try
		{
			// Pause acquisition while the server records this member. The next
			// member should scan only after the current write has an outcome.
			if (_fingerprintScanner is not null)
				await _fingerprintScanner.StopAsync();
			Interlocked.Increment(ref _scanGeneration);
			if (!CanUpdate) return;
			lblScannerStatus.Text = "Recording attendance — please wait";
			// Let a submitted write return its outcome even when navigation starts.
			var result = await _attendanceService!.RecordFingerprintAttendanceAsync(_eventId, memberId, action);
			if (!CanUpdate) return;
			_attendances[memberId] = new AttendanceListItemResponse
			{
				Id = result.Id, MemberId = result.MemberId, MemberName = result.MemberName,
				TimeIn = result.TimeIn, TimeOut = result.TimeOut
			};
			RenderAttendances();
			SetFeedback($"{ActionText(action)} recorded for {result.MemberName} at " +
				$"{FormatAttendanceTime(action == AttendanceAction.TimeIn ? result.TimeIn : result.TimeOut)}.", Color.DarkGreen);
		}
		catch (Exception exception)
		{
			if (CanUpdate) SetFeedback(ErrorMessage(exception), Color.Firebrick);
		}
		finally
		{
			if (CanUpdate && _fingerprintScanner is not null && _references.Count > 0)
			{
				try
				{
					await _fingerprintScanner.StartIdentificationAsync(_references, _lifetime.Token);
					if (CanUpdate) UpdateScannerStatus();
				}
				catch (OperationCanceledException) when (!CanUpdate)
				{
				}
				catch (Exception exception)
				{
					if (CanUpdate)
					{
						lblScannerStatus.Text = "Scanner unavailable";
						SetFeedback(lblScannerMessage.Text + " Scanner: " + ErrorMessage(exception) +
							" Choose Refresh to reconnect.", Color.Firebrick);
					}
				}
			}
			_processingFingerprint = false;
			if (CanUpdate) UpdateControls();
		}
	}

	private void UpdateScannerStatus() => lblScannerStatus.Text = _fingerprintScanner?.IsRunning == true
		? (_fingerprintScanner.IsConnected ? "Scanner ready" : "Connecting to scanner...") : "Scanner stopped";

	private void ShowPrompt(string message)
	{
		if (!_processingFingerprint && !_loading && Environment.TickCount64 >= _feedbackUntil)
		{
			lblScannerMessage.ForeColor = SystemColors.ControlText;
			lblScannerMessage.Text = message;
		}
	}

	private void SetFeedback(string message, Color color)
	{
		_feedbackUntil = Environment.TickCount64 + 3000;
		lblScannerMessage.ForeColor = color;
		lblScannerMessage.Text = message;
	}

	private void RunOnUiThread(Action action)
	{
		var generation = Volatile.Read(ref _scanGeneration);
		if (!CanUpdate || !IsHandleCreated) return;
		try
		{
			if (InvokeRequired) BeginInvoke(() =>
			{
				if (CanUpdate && generation == Volatile.Read(ref _scanGeneration)) action();
			});
			else action();
		}
		catch (InvalidOperationException) when (_disposed || _stopping || !IsHandleCreated)
		{
			// A scanner callback can race with navigation destroying the handle.
		}
	}

	private void btnTimeIn_Click(object sender, EventArgs e) => SelectAction(AttendanceAction.TimeIn);
	private void btnTimeOut_Click(object sender, EventArgs e) => SelectAction(AttendanceAction.TimeOut);
	private void SelectAction(AttendanceAction action)
	{
		if (!CanUpdate || _loading || _processingFingerprint) return;
		_selectedAction = action;
		_feedbackUntil = 0;
		UpdateAttendanceMode();
		ShowPrompt($"Place an enrolled finger on the scanner to {ActionText(action).ToLowerInvariant()}.");
	}

	private void UpdateAttendanceMode()
	{
		btnTimeIn.Text = _selectedAction == AttendanceAction.TimeIn ? "✓ Time In" : "Time In";
		btnTimeOut.Text = _selectedAction == AttendanceAction.TimeOut ? "✓ Time Out" : "Time Out";
		lblAttendanceMode.Text = $"Fingerprint attendance: {ActionText(_selectedAction)}";
	}

	private void UpdateControls()
	{
		btnRefresh.Enabled = !_loading && !_processingFingerprint && !_stopping;
		btnRefresh.Text = _loading ? "Loading..." : "Refresh";
		btnTimeIn.Enabled = btnTimeOut.Enabled = !_loading && !_processingFingerprint && !_stopping && _attendancePage is not null;
		btnBack.Enabled = !_stopping;
		UseWaitCursor = _loading || _processingFingerprint;
	}

	private async void btnRefresh_Click(object sender, EventArgs e) => await RefreshAsync();
	private void btnBack_Click(object sender, EventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);

	public Task StopAsync()
	{
		if (_stopTask is not null) return _stopTask;
		_stopping = true;
		Interlocked.Increment(ref _scanGeneration);
		UnsubscribeScanner();
		if (!_disposed)
		{
			UpdateControls();
			lblScannerStatus.Text = "Stopping scanner...";
			if (_processingFingerprint)
				lblScannerMessage.Text = "Finishing the attendance request before leaving...";
			_lifetime.Cancel();
		}
		_stopTask = StopCoreAsync();
		return _stopTask;
	}

	private async Task StopCoreAsync()
	{
		if (_fingerprintScanner is not null) await _fingerprintScanner.StopAsync();
		if (_loadTask is not null) await _loadTask;
		if (_fingerprintScanner is not null) await _fingerprintScanner.StopAsync();
		if (_recordingTask is not null) await _recordingTask;
		if (_fingerprintScanner is not null) await _fingerprintScanner.StopAsync();
	}

	private void DisposeAttendance()
	{
		if (_disposed) return;
		_disposed = _stopping = true;
		Interlocked.Increment(ref _scanGeneration);
		UnsubscribeScanner();
		_lifetime.Cancel();
		_fingerprintScanner?.Stop();
		_lifetime.Dispose();
	}

	private static string ActionText(AttendanceAction action) => action == AttendanceAction.TimeIn ? "Time In" : "Time Out";
	private static string FormatWindow(TimeOnly start, TimeOnly end) => $"{start:h:mm tt} – {end:h:mm tt}";
	private static string FormatAttendanceTime(DateTime? value) => value?.ToLocalTime().ToString("h:mm:ss tt") ?? "—";
	private static string ErrorMessage(Exception exception) => exception switch
	{
		HttpRequestException => "Unable to connect to the CAMS server. Please try again.",
		OperationCanceledException => "The CAMS server request timed out. Refresh attendance before retrying.",
		_ => exception.Message
	};
}
