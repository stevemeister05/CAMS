using CAMS.Winforms.Fingerprint;
using Futronic.SDKHelper;
using System.Drawing;

static void Check(bool success, string description)
{
    if (!success) throw new Exception(description);
}
static async Task ExpectCanceled(Task task)
{
    try { await task.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Expected cancellation."); }
    catch (OperationCanceledException) { }
}
static async Task ExpectFailure(Task task, string message)
{
    try { await task.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Expected failure."); }
    catch (InvalidOperationException e) { Check(e.Message.Contains(message), e.Message); }
}
static bool IsDisposed(Bitmap image)
{
    try { _ = image.GetPixel(0, 0); return false; }
    catch (ArgumentException) { return true; }
    catch (ObjectDisposedException) { return true; }
}

using (var enroller = new FutronicFingerprintEnroller())
{
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    var count = FutronicEnrollment.Count;
    try { _ = enroller.EnrollAsync(canceled.Token); throw new Exception("Expected pre-cancellation."); }
    catch (OperationCanceledException) { }
    Check(FutronicEnrollment.Count == count, "Pre-canceled request initialized the scanner.");
}

for (int i = 0; i < 30; i++)
{
    using var enroller = new FutronicFingerprintEnroller();
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    Check(enroller.IsRunning, "Enrollment should be running.");
    try { _ = enroller.EnrollAsync(); throw new Exception("Expected concurrent operation rejection."); }
    catch (InvalidOperationException) { }
    scanner.Finish.Set();
    var result = await task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(result.Template.SequenceEqual(new byte[] { 1, 2, 3 }) && result.Quality == 8, "Wrong template or quality.");
    Check(scanner.Disposed && !enroller.IsRunning, "Task completed before native cleanup.");
    Check(scanner.LastPreview is not null && IsDisposed(scanner.LastPreview), "Unused scanner preview was not disposed.");
}

using (var enroller = new FutronicFingerprintEnroller())
{
    Bitmap? borrowed = null;
    Bitmap? ownedClone = null;
    var callbackWasOnWorker = false;
    var callerThread = Environment.CurrentManagedThreadId;
    enroller.PreviewAvailable += (_, preview) =>
    {
        borrowed = preview.Image;
        Check(!IsDisposed(borrowed), "Preview was disposed before its callback.");
        callbackWasOnWorker = Environment.CurrentManagedThreadId != callerThread;
        ownedClone = (Bitmap)borrowed.Clone();
    };
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    scanner.Finish.Set();
    await task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(callbackWasOnWorker, "The scanner must deliver its preview from the SDK worker.");
    Check(ReferenceEquals(borrowed, scanner.LastPreview), "Preview callback must borrow the SDK image.");
    Check(borrowed is not null && IsDisposed(borrowed), "Borrowed preview was not disposed after its callback.");
    Check(ownedClone is not null && !IsDisposed(ownedClone), "A subscriber-owned clone must survive the callback.");
    Check(ownedClone!.GetPixel(0, 0).ToArgb() == Color.Black.ToArgb(), "Preview clone lost its image content.");
    ownedClone.Dispose();
}

using (var enroller = new FutronicFingerprintEnroller())
{
    enroller.PreviewAvailable += (_, _) => throw new InvalidOperationException("subscriber failed");
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    scanner.Finish.Set();
    await task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(scanner.LastPreview is not null && IsDisposed(scanner.LastPreview), "Throwing preview subscriber leaked the SDK image.");
    Check(scanner.Disposed, "A preview subscriber failure must not abort scanner cleanup.");
}

using (var enroller = new FutronicFingerprintEnroller())
{
    var previews = 0;
    enroller.PreviewAvailable += (_, _) => previews++;
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    enroller.Cancel();
    await ExpectCanceled(task);
    Check(scanner.Disposed && !enroller.IsRunning, "Direct cancel did not clean up.");
    var deliveredBeforeCancellation = previews;
    var latePreview = new Bitmap(40, 50);
    await Task.Run(() => scanner.PublishPreview(latePreview));
    Check(previews == deliveredBeforeCancellation && IsDisposed(latePreview), "Canceled enrollment must discard and dispose late previews.");
    var retry = enroller.EnrollAsync();
    var stalePreview = new Bitmap(40, 50);
    await Task.Run(() => scanner.PublishPreview(stalePreview));
    Check(IsDisposed(stalePreview), "Retry must discard previews from the previous SDK context.");
    FutronicEnrollment.Last!.Finish.Set();
    await retry.WaitAsync(TimeSpan.FromSeconds(5));
}
using (var enroller = new FutronicFingerprintEnroller())
{
    using var cancellation = new CancellationTokenSource();
    var task = enroller.EnrollAsync(cancellation.Token);
    var scanner = FutronicEnrollment.Last!;
    cancellation.Cancel();
    await ExpectCanceled(task);
    Check(scanner.Disposed, "Token cancellation did not clean up.");
}
{
    var enroller = new FutronicFingerprintEnroller();
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    enroller.Dispose();
    await ExpectCanceled(task);
    Check(scanner.Disposed && !enroller.IsRunning, "Dispose did not finish its task.");
    try { _ = enroller.EnrollAsync(); throw new Exception("Expected disposed rejection."); }
    catch (ObjectDisposedException) { }
}
using (var enroller = new FutronicFingerprintEnroller())
{
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    scanner.Template = [];
    scanner.Finish.Set();
    await ExpectFailure(task, "empty template");
    Check(scanner.Disposed, "Invalid template did not clean up.");
}
using (var enroller = new FutronicFingerprintEnroller())
{
    var task = enroller.EnrollAsync();
    var scanner = FutronicEnrollment.Last!;
    scanner.Succeeds = false;
    scanner.Finish.Set();
    await ExpectFailure(task, "SDK error 42");
    Check(scanner.Disposed, "SDK failure did not clean up.");
}
using (var enroller = new FutronicFingerprintEnroller())
{
    FutronicEnrollment.ThrowOnStart = true;
    var task = enroller.EnrollAsync();
    await ExpectFailure(task, "start failed");
    Check(FutronicEnrollment.Last!.Disposed, "Synchronous failure did not clean up.");
}
Console.WriteLine("PASS: pre-cancel, concurrent rejection, 30 completion/cleanup cycles, real bitmap preview disposal, borrowed callback lifetime and owned clone, subscriber failure isolation, cancel then retry, token cancel, dispose, empty template, SDK error, synchronous failure.");

namespace Futronic.SDKHelper
{
    public static class FutronicSdkBase
    {
        public static string SdkRetCode2Message(int code) => $"SDK error {code}";
    }
    public sealed class FutronicEnrollment : IDisposable
    {
        public static FutronicEnrollment? Last;
        public static int Count;
        public static bool ThrowOnStart;
        public readonly ManualResetEventSlim Finish = new();
        private Thread? _worker;
        private volatile bool _canceled;
        public bool Disposed;
        public bool Succeeds = true;
        public Bitmap? LastPreview;
        public byte[] Template { get; set; } = [1, 2, 3];
        public uint Quality => 8;
        public event Action<object>? OnPutOn;
        public event Action<object>? OnTakeOff;
        public event Func<object, bool>? OnFakeSource;
        public event Action<Bitmap>? UpdateScreenImage;
        public event Action<bool, int>? OnEnrollmentComplete;
        public FutronicEnrollment() { Last = this; Count++; }
        public void Enrollment()
        {
            if (ThrowOnStart) { ThrowOnStart = false; throw new InvalidOperationException("start failed"); }
            _worker = new Thread(() =>
            {
                OnPutOn?.Invoke(new());
                LastPreview = new Bitmap(40, 50);
                LastPreview.SetPixel(0, 0, Color.Black);
                UpdateScreenImage?.Invoke(LastPreview);
                Finish.Wait();
                OnTakeOff?.Invoke(new());
                OnEnrollmentComplete?.Invoke(!_canceled && Succeeds, _canceled || !Succeeds ? 42 : 0);
            });
            _worker.Start();
        }
        public void OnCalcel() { _canceled = true; Finish.Set(); }
        public void PublishPreview(Bitmap image) => UpdateScreenImage?.Invoke(image);
        public void Dispose()
        {
            if (_worker == Thread.CurrentThread) throw new Exception("Disposed from callback thread!");
            _canceled = true;
            Finish.Set();
            _worker?.Join();
            Disposed = true;
        }
    }
}
