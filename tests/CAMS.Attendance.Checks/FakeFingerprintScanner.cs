using CAMS.Winforms.Fingerprint;

internal sealed class FakeFingerprintScanner : IFingerprintScanner
{
	private EventHandler<FingerprintIdentifiedEventArgs>? _identified;
	private EventHandler? _notRecognized;
	public bool IsConnected { get; private set; }
	public bool IsRunning { get; private set; }
	public int StartCount { get; private set; }
	public int StopCount { get; private set; }
	public IReadOnlyList<FingerprintReference> LastReferences { get; private set; } = [];
	public int SubscriberCount => (_identified?.GetInvocationList().Length ?? 0) + (_notRecognized?.GetInvocationList().Length ?? 0) +
		(Connected?.GetInvocationList().Length ?? 0) + (Disconnected?.GetInvocationList().Length ?? 0) +
		(FingerPlaced?.GetInvocationList().Length ?? 0) + (FingerRemoved?.GetInvocationList().Length ?? 0) +
		(ScanFailed?.GetInvocationList().Length ?? 0) + (FingerprintCaptured?.GetInvocationList().Length ?? 0);
	public event EventHandler? Connected;
	public event EventHandler? Disconnected;
	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintScanFailedEventArgs>? ScanFailed;
	public event EventHandler<FingerprintCapturedEventArgs>? FingerprintCaptured;
	public event EventHandler<FingerprintIdentifiedEventArgs>? FingerprintIdentified { add => _identified += value; remove => _identified -= value; }
	public event EventHandler? FingerprintNotRecognized { add => _notRecognized += value; remove => _notRecognized -= value; }

	public Task StartIdentificationAsync(IReadOnlyList<FingerprintReference> references, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		LastReferences = references;
		StartCount++;
		IsConnected = true;
		IsRunning = true;
		Connected?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}
	public Task StopAsync()
	{
		StopCount++;
		IsRunning = false;
		IsConnected = false;
		Disconnected?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}
	public void Stop() => StopAsync().GetAwaiter().GetResult();
	public void Identify(Guid member) => _identified?.Invoke(this, new FingerprintIdentifiedEventArgs(member));
	public Action CaptureLateIdentification(Guid member)
	{
		var handler = _identified;
		return () => handler?.Invoke(this, new FingerprintIdentifiedEventArgs(member));
	}
	public void Unrecognized() => _notRecognized?.Invoke(this, EventArgs.Empty);
	public void PromptPlace() => FingerPlaced?.Invoke(this, EventArgs.Empty);
	public void PromptRemove() => FingerRemoved?.Invoke(this, EventArgs.Empty);
	public void Fail(string message) => ScanFailed?.Invoke(this, new FingerprintScanFailedEventArgs(message, 42));
	public void Dispose() => Stop();
}
