namespace CAMS.Winforms.Fingerprint;

public sealed class FutronicFingerprintScanner : IFingerprintScanner
{
	public bool IsConnected { get; private set; }
	public bool IsRunning { get; private set; }
	public bool Disposed { get; private set; }
	public int StopCount { get; private set; }
	public Task? DelayNextStopUntil { get; set; }
	public event EventHandler? Connected;
	public event EventHandler? Disconnected;
	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintIdentifiedEventArgs>? FingerprintIdentified;
	public event EventHandler? FingerprintNotRecognized;
	public event EventHandler<FingerprintScanFailedEventArgs>? ScanFailed;
	public event EventHandler<FingerprintCapturedEventArgs>? FingerprintCaptured;
	public Task StartIdentificationAsync(IReadOnlyList<FingerprintReference> references, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		IsConnected = IsRunning = true;
		Connected?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}
	public async Task StopAsync()
	{
		StopCount++;
		var delay = DelayNextStopUntil;
		DelayNextStopUntil = null;
		if (delay is not null) await delay;
		IsConnected = IsRunning = false;
		Disconnected?.Invoke(this, EventArgs.Empty);
	}
	public void Stop() => _ = StopAsync();
	public void Identify(Guid member) => FingerprintIdentified?.Invoke(this, new FingerprintIdentifiedEventArgs(member));
	public void Dispose() { Disposed = true; Stop(); }
}

public sealed class FutronicFingerprintEnroller : IFingerprintEnroller
{
	public bool IsRunning => false;
	public bool Disposed { get; private set; }
	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintPreviewEventArgs>? PreviewAvailable;
	public Task<FingerprintEnrollmentResult> EnrollAsync(CancellationToken cancellationToken = default) =>
		Task.FromException<FingerprintEnrollmentResult>(new InvalidOperationException("Enrollment is outside the session check."));
	public void Cancel() { }
	public void Dispose() => Disposed = true;
}
