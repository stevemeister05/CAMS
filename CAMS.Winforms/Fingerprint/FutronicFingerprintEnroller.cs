using Futronic.SDKHelper;
using System.Drawing;

namespace CAMS.Winforms.Fingerprint;

public sealed class FutronicFingerprintEnroller : IFingerprintEnroller
{
	private readonly object _syncRoot = new();
	private EnrollmentContext? _context;
	private bool _disposed;


	public bool IsRunning
	{
		get
		{
			lock (_syncRoot)
			{
				return _context is not null;
			}
		}
	}


	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintPreviewEventArgs>? PreviewAvailable;


	public Task<FingerprintEnrollmentResult> EnrollAsync(
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		lock (_syncRoot)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (_context is not null)
			{
				throw new InvalidOperationException(
					"Fingerprint enrollment is already running.");
			}


			var operation = new FutronicEnrollment();
			var context = new EnrollmentContext(operation, cancellationToken);
			_context = context;


			try
			{
				operation.OnPutOn += _ => PublishPrompt(context, FingerPlaced);
				operation.OnTakeOff += _ => PublishPrompt(context, FingerRemoved);
				operation.OnFakeSource += _ => true;
				operation.UpdateScreenImage += bitmap => PublishPreview(context, bitmap);
				operation.OnEnrollmentComplete += (success, returnCode) =>
					HandleEnrollmentCompleted(context, success, returnCode);


				context.CancellationRegistration = cancellationToken.Register(
					() => RequestCancellation(context));


				cancellationToken.ThrowIfCancellationRequested();
				operation.Enrollment();
			}
			catch (Exception exception)
			{
				Complete(context, exception: exception);
			}


			return context.CompletionSource.Task;
		}
	}


	public void Cancel()
	{
		lock (_syncRoot)
		{
			if (_context is not null)
			{
				RequestCancellation(_context);
			}
		}
	}


	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_disposed)
			{
				return;
			}


			_disposed = true;


			if (_context is not null)
			{
				RequestCancellation(_context);
				Complete(_context);
			}
		}


		GC.SuppressFinalize(this);
	}


	private void RequestCancellation(EnrollmentContext context)
	{
		lock (_syncRoot)
		{
			Interlocked.Exchange(ref context.CancellationRequested, 1);


			try
			{
				context.Operation.OnCalcel();
			}
			catch (ObjectDisposedException)
			{
				// Completion may have already released the SDK operation.
			}
		}
	}


	private bool CanPublish(EnrollmentContext context)
	{
		// Called while holding _syncRoot, including when a token is canceled.
		return !_disposed && ReferenceEquals(_context, context) &&
			Volatile.Read(ref context.CleanupStarted) == 0 &&
			!IsCancellationRequested(context);
	}


	private void PublishPrompt(EnrollmentContext context, EventHandler? handler)
	{
		try
		{
			lock (_syncRoot)
			{
				if (CanPublish(context))
				{
					handler?.Invoke(this, EventArgs.Empty);
				}
			}
		}
		catch (Exception exception)
		{
			// UI feedback must not unwind through the native scanner callback.
			System.Diagnostics.Debug.WriteLine(exception);
		}
	}


	private void PublishPreview(EnrollmentContext context, Bitmap image)
	{
		try
		{
			lock (_syncRoot)
			{
				if (CanPublish(context))
				{
					PreviewAvailable?.Invoke(this, new FingerprintPreviewEventArgs(image));
				}
			}
		}
		catch (Exception exception)
		{
			// A preview failure must not abort fingerprint enrollment.
			System.Diagnostics.Debug.WriteLine(exception);
		}
		finally
		{
			image.Dispose();
		}
	}


	private void HandleEnrollmentCompleted(
		EnrollmentContext context,
		bool success,
		int returnCode)
	{
		try
		{
			if (success && !IsCancellationRequested(context))
			{
				var template = context.Operation.Template;


				if (template is null || template.Length == 0)
				{
					throw new InvalidOperationException(
						"Futronic completed enrollment but returned an empty template.");
				}


				Complete(context, new FingerprintEnrollmentResult(
					template, context.Operation.Quality));
			}
			else
			{
				Complete(context, exception: new InvalidOperationException(
					FutronicSdkBase.SdkRetCode2Message(returnCode)));
			}
		}
		catch (Exception exception)
		{
			Complete(context, exception: exception);
		}
	}


	private static bool IsCancellationRequested(EnrollmentContext context)
	{
		return Volatile.Read(ref context.CancellationRequested) != 0 ||
			context.CancellationToken.IsCancellationRequested;
	}


	private void Complete(
		EnrollmentContext context,
		FingerprintEnrollmentResult? result = null,
		Exception? exception = null)
	{
		if (Interlocked.Exchange(ref context.CleanupStarted, 1) != 0)
		{
			return;
		}


		// SDK disposal joins its worker thread, so never dispose on a callback.
		// Finish cleanup before another scanner operation can begin.
		_ = Task.Run(() =>
		{
			try
			{
				context.CancellationRegistration.Dispose();
				context.Operation.Dispose();
			}
			catch (Exception cleanupException)
			{
				exception ??= cleanupException;
			}


			lock (_syncRoot)
			{
				if (ReferenceEquals(_context, context))
				{
					_context = null;
				}


				if (IsCancellationRequested(context))
				{
					context.CompletionSource.TrySetCanceled(context.CancellationToken);
				}
				else if (exception is not null)
				{
					context.CompletionSource.TrySetException(exception);
				}
				else if (result is not null)
				{
					context.CompletionSource.TrySetResult(result);
				}
			}
		});
	}


	private sealed class EnrollmentContext(
		FutronicEnrollment operation,
		CancellationToken cancellationToken)
	{
		public FutronicEnrollment Operation { get; } = operation;
		public CancellationToken CancellationToken { get; } = cancellationToken;
		public TaskCompletionSource<FingerprintEnrollmentResult> CompletionSource { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);
		public CancellationTokenRegistration CancellationRegistration;
		public int CancellationRequested;
		public int CleanupStarted;
	}
}
