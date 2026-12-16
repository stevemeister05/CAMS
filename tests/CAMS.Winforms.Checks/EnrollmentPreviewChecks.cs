using CAMS.Winforms.Fingerprint;
using CAMS.Winforms.Forms;
using CAMS.Winforms.Services;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static partial class Program
{
	private static async Task EnrollmentPreviewAsync(Form host)
	{
		using var api = CreateApi("http://127.0.0.1:1");
		using var enroller = new FakeFingerprintEnroller();
		using var form = new FingerprintEnrollmentForm(
			Guid.NewGuid(), "Ana Cruz (synthetic test preview)", new MemberApiService(api), enroller)
		{
			Opacity = 0,
			ShowInTaskbar = false
		};
		form.Show(host);
		var start = Field<Button>(form, "btnStart");
		var cancel = Field<Button>(form, "btnCancel");
		var picture = Field<PictureBox>(form, "picFingerprintPreview");
		Assert(enroller.PreviewSubscriberCount == 1, "The form must subscribe to scanner previews.");
		Assert(picture.Image is null, "A new enrollment must not show another member's image.");
		start.PerformClick();
		Assert(enroller.IsRunning && !start.Enabled, "Starting enrollment must begin scanner capture.");

		var borrowed = SyntheticFingerprint();
		await Task.Run(() => enroller.PublishPreview(borrowed));
		await UntilAsync(() => picture.Image is not null);
		var firstDisplayed = (Bitmap)picture.Image!;
		Assert(!ReferenceEquals(firstDisplayed, borrowed), "The form must own a clone of the callback image.");
		Assert(IsDisposed(borrowed) && !IsDisposed(firstDisplayed), "The displayed clone must survive SDK callback disposal.");
		Assert(firstDisplayed.Width == 256 && firstDisplayed.Height == 360, "The preview must retain the scanner frame dimensions.");
		Assert(!Field<Label>(form, "lblPreviewState").Visible, "The placeholder must hide after a frame arrives.");

		Bitmap? pendingFirst = null;
		Bitmap? pendingLatest = null;
		// Keep the UI thread busy briefly so both frames reach the coalescing slot before its timer drains.
		Task.Run(() =>
		{
			enroller.PublishPreview(SyntheticFingerprint(2));
			pendingFirst = Field<Bitmap?>(form, "_pendingPreview");
			enroller.PublishPreview(SyntheticFingerprint(4));
			pendingLatest = Field<Bitmap?>(form, "_pendingPreview");
		}).GetAwaiter().GetResult();
		Assert(pendingFirst is not null && IsDisposed(pendingFirst), "A superseded pending frame must be disposed.");
		Assert(pendingLatest is not null && !IsDisposed(pendingLatest), "The latest pending frame must remain alive until display.");
		await UntilAsync(() => ReferenceEquals(picture.Image, pendingLatest));
		Assert(IsDisposed(firstDisplayed), "Replacing the displayed frame must dispose the old image.");

		var screenshot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../obj/enrollment-preview.png"));
		Directory.CreateDirectory(Path.GetDirectoryName(screenshot)!);
		using (var rendered = new Bitmap(form.Width, form.Height))
		{
			form.DrawToBitmap(rendered, new Rectangle(Point.Empty, rendered.Size));
			rendered.Save(screenshot, ImageFormat.Png);
		}
		Console.WriteLine($"Synthetic enrollment preview screenshot: {screenshot}");

		cancel.PerformClick();
		await UntilAsync(() => start.Enabled);
		Assert(picture.Image is null && IsDisposed(pendingLatest!), "Cancellation must clear and dispose the visible biometric image.");
		Assert(Field<Label>(form, "lblPreviewState").Visible, "Cancellation must restore the preview placeholder.");
		start.PerformClick();
		Assert(enroller.EnrollmentCount == 2 && enroller.IsRunning, "Enrollment must support retry after cancellation.");

		Bitmap? closingPending = null;
		Task.Run(() =>
		{
			enroller.PublishPreview(SyntheticFingerprint(6));
			closingPending = Field<Bitmap?>(form, "_pendingPreview");
		}).GetAwaiter().GetResult();
		Assert(closingPending is not null && !IsDisposed(closingPending), "Closing fixture must contain a queued frame.");
		form.Close();
		await UntilAsync(() => form.IsDisposed);
		Assert(IsDisposed(closingPending!), "Closing must dispose a queued frame even before its timer displays it.");
		Assert(enroller.PreviewSubscriberCount == 0, "Closing must unsubscribe from scanner previews.");
		var afterClose = SyntheticFingerprint();
		await Task.Run(() => enroller.PublishPreview(afterClose));
		Assert(IsDisposed(afterClose), "A scanner callback after close must release its source image.");
		form.Dispose();
	}

	private static bool IsDisposed(Bitmap image)
	{
		try { _ = image.GetPixel(0, 0); return false; }
		catch (ArgumentException) { return true; }
		catch (ObjectDisposedException) { return true; }
	}

	private static Bitmap SyntheticFingerprint(int offset = 0)
	{
		var image = new Bitmap(256, 360);
		using var graphics = Graphics.FromImage(image);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.Clear(Color.FromArgb(239, 240, 237));
		using var contact = new GraphicsPath();
		contact.AddEllipse(30 + offset, 28, 196, 306);
		graphics.SetClip(contact);
		using var ridge = new Pen(Color.FromArgb(55, 61, 63), 2.3f);
		for (var size = 18; size < 390; size += 13)
		{
			graphics.DrawEllipse(ridge, 128 + offset - size / 2f, 205 - size * 0.63f, size, size * 1.26f);
		}
		return image;
	}
}

internal sealed class FakeFingerprintEnroller : IFingerprintEnroller
{
	private EventHandler<FingerprintPreviewEventArgs>? _previewAvailable;
	private TaskCompletionSource<FingerprintEnrollmentResult>? _completion;
	private CancellationTokenRegistration _registration;
	private CancellationToken _token;
	public bool IsRunning { get; private set; }
	public int EnrollmentCount { get; private set; }
	public int PreviewSubscriberCount => _previewAvailable?.GetInvocationList().Length ?? 0;
	public event EventHandler? FingerPlaced;
	public event EventHandler? FingerRemoved;
	public event EventHandler<FingerprintPreviewEventArgs>? PreviewAvailable
	{
		add => _previewAvailable += value;
		remove => _previewAvailable -= value;
	}

	public Task<FingerprintEnrollmentResult> EnrollAsync(CancellationToken cancellationToken = default)
	{
		_registration.Dispose();
		_token = cancellationToken;
		_completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		IsRunning = true;
		EnrollmentCount++;
		_registration = cancellationToken.Register(Cancel);
		return _completion.Task;
	}

	public void PublishPreview(Bitmap bitmap)
	{
		try { _previewAvailable?.Invoke(this, new FingerprintPreviewEventArgs(bitmap)); }
		finally { bitmap.Dispose(); }
	}

	public void Cancel()
	{
		IsRunning = false;
		_completion?.TrySetCanceled(_token);
	}

	public void Dispose()
	{
		Cancel();
		_registration.Dispose();
	}
}
