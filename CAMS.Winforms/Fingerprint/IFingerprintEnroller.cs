namespace CAMS.Winforms.Fingerprint;

public interface IFingerprintEnroller
	: IDisposable
{
	bool IsRunning
	{
		get;
	}


	event EventHandler?
		FingerPlaced;


	event EventHandler?
		FingerRemoved;


	/// <summary>
	/// Raised on the scanner worker thread with a borrowed preview image.
	/// Clone the image during the callback before retaining it or posting it to the UI.
	/// </summary>
	event EventHandler<FingerprintPreviewEventArgs>?
		PreviewAvailable;


	Task<FingerprintEnrollmentResult>
		EnrollAsync(
			CancellationToken cancellationToken = default);


	void Cancel();
}
