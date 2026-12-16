using Futronic.SDKHelper;

namespace CAMS.Winforms.Fingerprint;

public sealed class FutronicFingerprintScanner : IFingerprintScanner
{
	private static readonly TimeSpan RearmDelay = TimeSpan.FromMilliseconds(750);
	private readonly object _syncRoot = new();
	private SessionContext? _session;
	private bool _isConnected;
	private bool _disposed;


	public bool IsConnected
	{
		get
		{
			lock (_syncRoot)
			{
				return !_disposed && _isConnected;
			}
		}
	}


	public bool IsRunning
	{
		get
		{
			lock (_syncRoot)
			{
				return _session is not null && IsActive(_session);
			}
		}
	}


	// Events are raised on worker threads; UI subscribers must post without blocking.
	public event EventHandler? Connected;
	public event EventHandler? Disconnected;
	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintIdentifiedEventArgs>? FingerprintIdentified;
	public event EventHandler? FingerprintNotRecognized;
	public event EventHandler<FingerprintScanFailedEventArgs>? ScanFailed;
	public event EventHandler<FingerprintCapturedEventArgs>? FingerprintCaptured;


	public async Task StartIdentificationAsync(
		IReadOnlyList<FingerprintReference> references,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(references);
		cancellationToken.ThrowIfCancellationRequested();

		// Keep an independent snapshot, including every enrolled finger for each member.
		var snapshot = references
			.Where(reference => reference is not null &&
				reference.MemberId != Guid.Empty && reference.Template is { Length: > 0 })
			.Select(reference => new FingerprintReference
			{
				MemberId = reference.MemberId,
				Template = reference.Template.ToArray()
			})
			.ToArray();

		if (snapshot.Length == 0)
		{
			throw new InvalidOperationException(
				"No enrolled fingerprint templates are available.");
		}


		SessionContext session;
		while (true)
		{
			Task? stopping;
			lock (_syncRoot)
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				cancellationToken.ThrowIfCancellationRequested();

				if (_session is null)
				{
					session = new SessionContext(snapshot, cancellationToken);
					_session = session;
					_ = Task.Run(() => RunSessionAsync(session));
					break;
				}

				if (IsActive(_session))
				{
					throw new InvalidOperationException(
						"The fingerprint scanner is already running.");
				}

				stopping = _session.Completion.Task;
			}

			// A stopped session may still own the native SDK until cleanup finishes.
			await stopping.WaitAsync(cancellationToken);
		}


		await session.Started.Task.WaitAsync(cancellationToken);
	}


	public Task StopAsync()
	{
		SessionContext? session;
		lock (_syncRoot)
		{
			session = _session;
			if (session is null)
			{
				return Task.CompletedTask;
			}

			session.Active = false;
		}

		try
		{
			session.Cancellation.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The loop may have already finished its cleanup.
		}

		return session.Completion.Task;
	}


	public void Stop() => _ = StopAsync();


	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}

		Stop();
		GC.SuppressFinalize(this);
	}


	private async Task RunSessionAsync(SessionContext session)
	{
		try
		{
			while (!session.Cancellation.IsCancellationRequested)
			{
				var result = await CaptureAndIdentifyAsync(session);
				if (result.ErrorCode is int errorCode)
				{
					if (errorCode == FutronicSdkBase.RETCODE_DEVICE_NOT_CONNECTED)
					{
						SetConnected(session, false);
						PublishFailure(session, FutronicSdkBase.SdkRetCode2Message(errorCode), errorCode);
						break;
					}

					if (errorCode != FutronicSdkBase.RETCODE_CANCELED_BY_USER)
					{
						PublishFailure(session, FutronicSdkBase.SdkRetCode2Message(errorCode), errorCode);
					}
				}
				else
				{
					SetConnected(session, true);
					if (result.MemberId is Guid memberId)
					{
						Publish(session, () => FingerprintIdentified?.Invoke(
							this, new FingerprintIdentifiedEventArgs(memberId)));
					}
					else
					{
						Publish(session, () => FingerprintNotRecognized?.Invoke(this, EventArgs.Empty));
					}
				}

				// Give members time to remove their finger and limit rapid repeat captures.
				await Task.Delay(RearmDelay, session.Cancellation.Token);
			}
		}
		catch (OperationCanceledException) when (session.Cancellation.IsCancellationRequested)
		{
			// Intentional stop or navigation must not report a scanner error.
		}
		catch (Exception exception)
		{
			SetConnected(session, false);
			PublishFailure(session, exception.Message);
			lock (_syncRoot)
			{
				session.Active = false;
			}
			session.Started.TrySetException(exception);
		}
		finally
		{
			// CaptureAndIdentifyAsync has released its SDK operation before reaching here.
			session.Started.TrySetCanceled();
			session.Cancellation.Dispose();

			lock (_syncRoot)
			{
				session.Active = false;
				if (ReferenceEquals(_session, session))
				{
					_session = null;
				}

				session.Completion.TrySetResult();
			}
		}
	}


	private async Task<CaptureResult> CaptureAndIdentifyAsync(SessionContext session)
	{
		var cancellationToken = session.Cancellation.Token;
		cancellationToken.ThrowIfCancellationRequested();
		using var operation = new FutronicIdentification();
		operation.FakeDetection = false;
		operation.FFDControl = true;
		operation.FastMode = false;
		operation.FARnLevel = FarnValues.farn_normal;
		operation.Version = VersionCompatible.ftr_version_current;

		var capture = new CaptureContext();
		try
		{
			var captured = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			operation.OnPutOn += _ =>
			{
				SetConnected(session, true, capture);
				Publish(session, () => FingerPlaced?.Invoke(this, EventArgs.Empty), capture);
			};
			operation.OnTakeOff += _ => Publish(session, () => FingerRemoved?.Invoke(this, EventArgs.Empty), capture);
			operation.OnFakeSource += _ => true;
			operation.UpdateScreenImage += image => image.Dispose();
			operation.OnGetBaseTemplateComplete += (success, returnCode) =>
				captured.TrySetResult(success ? FutronicSdkBase.RETCODE_OK : returnCode);

			using var cancellationRegistration = cancellationToken.Register(() =>
			{
				try
				{
					operation.OnCalcel();
				}
				catch (ObjectDisposedException)
				{
				}

				captured.TrySetCanceled(cancellationToken);
			});

			cancellationToken.ThrowIfCancellationRequested();
			operation.GetBaseTemplate();
			session.Started.TrySetResult();
			var captureCode = await captured.Task;
			cancellationToken.ThrowIfCancellationRequested();
			if (captureCode != FutronicSdkBase.RETCODE_OK)
			{
				return new CaptureResult(null, captureCode);
			}

			var matchIndex = -1;
			var matchCode = operation.Identification(session.Records, ref matchIndex);
			cancellationToken.ThrowIfCancellationRequested();
			if (matchCode != FutronicSdkBase.RETCODE_OK)
			{
				return new CaptureResult(null, matchCode);
			}

			if (matchIndex == -1)
			{
				return new CaptureResult(null);
			}

			if (matchIndex < 0 || matchIndex >= session.References.Length)
			{
				throw new InvalidOperationException("The scanner returned an invalid fingerprint match.");
			}

			// Async continuations keep disposal off the SDK's callback thread. The SDK
			// destructor joins that thread, so this method returns only after cleanup.
			return new CaptureResult(session.References[matchIndex].MemberId);
		}
		finally
		{
			lock (_syncRoot)
			{
				capture.Active = false;
			}
		}
	}


	private bool IsActive(SessionContext session)
	{
		// Caller holds _syncRoot. A canceled session is never allowed to publish.
		return !_disposed && ReferenceEquals(_session, session) &&
			session.Active && !session.Cancellation.IsCancellationRequested;
	}


	private void Publish(SessionContext session, Action publish, CaptureContext? capture = null)
	{
		try
		{
			lock (_syncRoot)
			{
				if (IsActive(session) && (capture is null || capture.Active))
				{
					publish();
				}
			}
		}
		catch (Exception exception)
		{
			// UI feedback must not unwind through a native scanner callback.
			System.Diagnostics.Debug.WriteLine(exception);
		}
	}


	private void SetConnected(SessionContext session, bool connected, CaptureContext? capture = null)
	{
		Publish(session, () =>
		{
			if (_isConnected == connected)
			{
				return;
			}

			_isConnected = connected;
			if (connected)
			{
				Connected?.Invoke(this, EventArgs.Empty);
			}
			else
			{
				Disconnected?.Invoke(this, EventArgs.Empty);
			}
		}, capture);
	}


	private void PublishFailure(SessionContext session, string message, int? code = null)
	{
		Publish(session, () => ScanFailed?.Invoke(
			this, new FingerprintScanFailedEventArgs(message, code)));
	}


	private readonly record struct CaptureResult(Guid? MemberId, int? ErrorCode = null);


	private sealed class CaptureContext
	{
		public bool Active { get; set; } = true;
	}


	private sealed class SessionContext
	{
		public FingerprintReference[] References { get; }
		public FtrIdentifyRecord[] Records { get; }
		public CancellationTokenSource Cancellation { get; }
		public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public bool Active { get; set; } = true;

		public SessionContext(FingerprintReference[] references, CancellationToken cancellationToken)
		{
			References = references;
			Records = references.Select(reference => new FtrIdentifyRecord
			{
				KeyValue = reference.MemberId.ToByteArray(),
				Template = reference.Template
			}).ToArray();
			Cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		}
	}
}
