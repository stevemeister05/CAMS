using CAMS.Application.Member.DTOs;
using CAMS.Winforms.Fingerprint;
using CAMS.Winforms.Services;

namespace CAMS.Winforms.Forms;

public partial class FingerprintEnrollmentForm
	: Form
{
	private readonly Guid
		_memberId;


	private readonly string
		_memberName;


	private readonly MemberApiService
		_memberService;


	private readonly IFingerprintEnroller
		_fingerprintEnroller;


	private CancellationTokenSource?
		_cancellationTokenSource;


	private bool
		_isProcessing;


	private bool
		_isSaving;


	private bool
		_closeAfterCancellation;

	private readonly object _previewSync = new();
	private Bitmap? _pendingPreview;
	private bool _acceptPreview;
	private bool _previewDisposed;


	public MemberFingerprintResponse?
		EnrolledFingerprint
	{
		get;
		private set;
	}


	public FingerprintEnrollmentForm(
		Guid memberId,
		string memberName,
		MemberApiService memberService,
		IFingerprintEnroller fingerprintEnroller)
	{
		InitializeComponent();


		if (memberId == Guid.Empty)
		{
			throw new ArgumentException(
				"Member ID is required.",
				nameof(memberId));
		}


		ArgumentNullException.ThrowIfNull(memberService);
		ArgumentNullException.ThrowIfNull(fingerprintEnroller);


		_memberId =
			memberId;


		_memberName =
			memberName;


		_memberService =
			memberService;


		_fingerprintEnroller =
			fingerprintEnroller;


		InitializePage();
	}


	private void InitializePage()
	{
		lblMemberValue.Text =
			_memberName;


		cmbFinger.Items.AddRange(
			[
				"Right Thumb",
				"Right Index",
				"Right Middle",
				"Right Ring",
				"Right Little",
				"Left Thumb",
				"Left Index",
				"Left Middle",
				"Left Ring",
				"Left Little"
			]);


		cmbFinger.SelectedIndex =
			0;


		lblStatus.Text =
			"Ready to enroll.";


		lblQuality.Text =
			"—";


		prgEnrollment.Visible =
			false;


		_fingerprintEnroller.FingerPlaced +=
			FingerprintEnroller_FingerPlaced;


		_fingerprintEnroller.FingerRemoved +=
			FingerprintEnroller_FingerRemoved;

		_fingerprintEnroller.PreviewAvailable +=
			FingerprintEnroller_PreviewAvailable;


		btnStart.Click +=
			BtnStart_Click;


		btnCancel.Click +=
			BtnCancel_Click;


		FormClosing +=
			FingerprintEnrollmentForm_FormClosing;
	}


	private async void BtnStart_Click(
		object? sender,
		EventArgs e)
	{
		await StartEnrollmentAsync();
	}


	private async Task StartEnrollmentAsync()
	{
		if (_isProcessing)
		{
			return;
		}


		if (
			cmbFinger.SelectedItem is not string
				fingerLabel ||
			string.IsNullOrWhiteSpace(
				fingerLabel)
		)
		{
			MessageBox.Show(
				this,
				"Please select a finger.",
				"Fingerprint Enrollment",
				MessageBoxButtons.OK,
				MessageBoxIcon.Warning);

			return;
		}


		_isProcessing =
			true;


		_closeAfterCancellation =
			false;


		_cancellationTokenSource?.Dispose();


		_cancellationTokenSource =
			new CancellationTokenSource();

		var cancellation = _cancellationTokenSource;


		SetEnrollmentControls(
			running: true);

		StartPreview();


		lblQuality.Text =
			"—";


		SetStatus(
			$"Preparing to enroll {fingerLabel}...");


		uint quality = 0;


		try
		{
			var enrollmentResult =
				await _fingerprintEnroller
					.EnrollAsync(
						cancellation.Token);


			cancellation.Token.ThrowIfCancellationRequested();

			if (_previewDisposed)
			{
				return;
			}

			StopPreview(clearImage: false);
			lblPreviewGuidance.Text = "Capture complete. Saving the fingerprint...";


			quality = enrollmentResult.Quality;


			lblQuality.Text =
				enrollmentResult.Quality
					.ToString() + " / 10";


			SetStatus(
				"Fingerprint captured successfully. Saving...");


			// Once saving starts, let the server return its outcome before closing.
			_isSaving = true;
			btnCancel.Enabled = false;


			EnrolledFingerprint =
				await _memberService
					.EnrollFingerprintAsync(
						_memberId,
						enrollmentResult.Template,
						fingerLabel,
						cancellation.Token);


			if (!_previewDisposed)
			{
				SetStatus("Fingerprint enrolled successfully.");
			}


		}
		catch (OperationCanceledException) when (
			cancellation.IsCancellationRequested)
		{
			if (!_previewDisposed)
			{
				StopPreview(clearImage: true);
				lblPreviewGuidance.Text = "Capture cancelled. Start enrollment to try again.";
				SetStatus("Fingerprint enrollment cancelled.");
			}
		}
		catch (Exception exception)
		{
			if (_previewDisposed)
			{
				return;
			}

			StopPreview(clearImage: true);
			lblPreviewGuidance.Text = "Capture did not complete. Start enrollment to try again.";

			SetStatus(
				"Fingerprint enrollment failed.");


			MessageBox.Show(
				this,
				exception.Message,
				"Fingerprint Enrollment",
				MessageBoxButtons.OK,
				MessageBoxIcon.Error);
		}
		finally
		{
			_isSaving = false;


			_isProcessing =
				false;


			cancellation.Dispose();
			if (ReferenceEquals(_cancellationTokenSource, cancellation))
			{
				_cancellationTokenSource = null;
			}


			if (!_previewDisposed)
			{
				SetEnrollmentControls(running: false);
			}


		}


		if (_previewDisposed)
		{
			return;
		}

		if (EnrolledFingerprint is not null)
		{
			MessageBox.Show(
				this,
				$"{fingerLabel} was enrolled successfully " +
				$"for {_memberName}.\n\nQuality: {quality} / 10",
				"Fingerprint Enrollment",
				MessageBoxButtons.OK,
				MessageBoxIcon.Information);


			DialogResult = DialogResult.OK;
			Close();
		}
		else if (_closeAfterCancellation)
		{
			DialogResult = DialogResult.Cancel;
			Close();
		}
	}


	private void FingerprintEnroller_FingerPlaced(
		object? sender,
		EventArgs e)
	{
		RunOnUiThread(
			() =>
			{
				if (!CanShowScannerPrompt())
				{
					return;
				}


				var finger =
					cmbFinger.SelectedItem?
						.ToString() ??
					"finger";


				SetStatus(
					$"Place your {finger.ToLowerInvariant()} " +
					"on the scanner.");

				lblPreviewGuidance.Text =
					"Center the pad of your finger on the scanner and hold it still. " +
					"Aim for a clear ridge pattern across the image.";
			});
	}


	private void FingerprintEnroller_FingerRemoved(
		object? sender,
		EventArgs e)
	{
		RunOnUiThread(
			() =>
			{
				if (!CanShowScannerPrompt())
				{
					return;
				}


				SetStatus(
					"Remove your finger from the scanner.");

				lblPreviewGuidance.Text =
					"Lift your finger when prompted. Place it again when the scanner asks.";
			});
	}


	private void BtnCancel_Click(
		object? sender,
		EventArgs e)
	{
		if (!_isProcessing)
		{
			DialogResult =
				DialogResult.Cancel;


			Close();

			return;
		}


		CancelEnrollment();
	}


	private void FingerprintEnrollmentForm_FormClosing(
		object? sender,
		FormClosingEventArgs e)
	{
		if (!_isProcessing)
		{
			StopPreview(clearImage: true);

			UnsubscribeEvents();

			return;
		}


		/*
		 * Don't dispose the form while Futronic is still
		 * completing its worker operation.
		 */
		e.Cancel =
			true;


		_closeAfterCancellation =
			true;


		if (_isSaving)
		{
			SetStatus("Saving fingerprint. Please wait...");
			return;
		}


		CancelEnrollment();
	}


	private void CancelEnrollment()
	{
		if (!_isProcessing || _isSaving)
		{
			return;
		}


		SetStatus(
			"Cancelling fingerprint enrollment...");

		StopPreview(clearImage: true);
		lblPreviewGuidance.Text = "Stopping the scanner...";


		btnCancel.Enabled =
			false;


		try
		{
			_cancellationTokenSource?
				.Cancel();


			_fingerprintEnroller
				.Cancel();
		}
		catch
		{
			// Cancellation is best-effort.
		}
	}


	private bool CanShowScannerPrompt()
	{
		return !_previewDisposed && _isProcessing && !_isSaving &&
			_cancellationTokenSource?.IsCancellationRequested == false;
	}

	private void StartPreview()
	{
		StopPreview(clearImage: true);
		lock (_previewSync)
		{
			_acceptPreview = true;
		}

		lblPreviewState.Text = "Waiting for a scanner image...";
		lblPreviewGuidance.Text = "Follow the place and lift prompts. Keep your finger still during each capture.";
		tmrPreview.Start();
	}

	private void FingerprintEnroller_PreviewAvailable(
		object? sender, FingerprintPreviewEventArgs e)
	{
		// The SDK owns the callback image. Keep an independent copy, and only
		// retain the newest frame while the UI is busy.
		lock (_previewSync)
		{
			if (!_acceptPreview || _previewDisposed)
			{
				return;
			}

			var frame = new Bitmap(e.Image);
			var previous = _pendingPreview;
			_pendingPreview = frame;
			previous?.Dispose();
		}
	}

	private void tmrPreview_Tick(object? sender, EventArgs e)
	{
		Bitmap? frame;
		lock (_previewSync)
		{
			frame = _pendingPreview;
			_pendingPreview = null;
		}

		if (frame is not null)
		{
			ReplacePreviewImage(frame);
		}
	}

	private void ReplacePreviewImage(Bitmap? image)
	{
		var previous = picFingerprintPreview.Image;
		picFingerprintPreview.Image = image;
		lblPreviewState.Visible = image is null;
		previous?.Dispose();
	}

	private void StopPreview(bool clearImage)
	{
		Bitmap? pending;
		lock (_previewSync)
		{
			_acceptPreview = false;
			pending = _pendingPreview;
			_pendingPreview = null;
		}

		tmrPreview.Stop();
		if (clearImage)
		{
			pending?.Dispose();
			ReplacePreviewImage(null);
			lblPreviewState.Text = "Start enrollment to see the live fingerprint image.";
		}
		else if (pending is not null)
		{
			ReplacePreviewImage(pending);
		}
	}

	private void DisposePreview()
	{
		lock (_previewSync)
		{
			if (_previewDisposed)
			{
				return;
			}

			_previewDisposed = true;
			_acceptPreview = false;
		}

		_fingerprintEnroller.PreviewAvailable -= FingerprintEnroller_PreviewAvailable;
		StopPreview(clearImage: true);
		tmrPreview.Dispose();
		UnsubscribeEvents();

		if (_isProcessing && !_isSaving)
		{
			// Direct disposal (for example when the owner shuts down) must also
			// release an outstanding capture. Its continuation owns the token.
			_cancellationTokenSource?.Cancel();
			_fingerprintEnroller.Cancel();
		}
	}


	private void SetEnrollmentControls(
		bool running)
	{
		cmbFinger.Enabled =
			!running;


		btnStart.Enabled =
			!running;


		btnStart.Text =
			running
				? "Enrolling..."
				: "Start Enrollment";


		btnCancel.Enabled =
			true;


		btnCancel.Text =
			running
				? "Cancel Enrollment"
				: "Cancel";


		prgEnrollment.Visible =
			running;


		prgEnrollment.Style =
			ProgressBarStyle.Marquee;
	}


	private void SetStatus(
		string message)
	{
		lblStatus.Text =
			message;
	}


	private void RunOnUiThread(
		Action action)
	{
		if (
			IsDisposed ||
			Disposing
		)
		{
			return;
		}


		try
		{
			if (InvokeRequired)
			{
				BeginInvoke(
					action);

				return;
			}


			action();
		}
		catch (
			InvalidOperationException)
		{
			/*
			 * The form may have been destroyed
			 * while Futronic was finishing a callback.
			 */
		}
	}


	private void UnsubscribeEvents()
	{
		_fingerprintEnroller.FingerPlaced -=
			FingerprintEnroller_FingerPlaced;


		_fingerprintEnroller.FingerRemoved -=
			FingerprintEnroller_FingerRemoved;

		_fingerprintEnroller.PreviewAvailable -=
			FingerprintEnroller_PreviewAvailable;


		if (!_isProcessing)
		{
			_cancellationTokenSource?.Dispose();
			_cancellationTokenSource = null;
		}
	}
}
