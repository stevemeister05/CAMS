using CAMS.Winforms.Fingerprint;
using Futronic.SDKHelper;
using System.Threading.Channels;

static void Check(bool passed, string message)
{
    if (!passed) throw new Exception(message);
}
static async Task<FutronicIdentification> NextAsync()
{
    var scanner = await FutronicIdentification.Created.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    await scanner.Armed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    return scanner;
}
static async Task ExpectFailure(Task task, string message)
{
    try { await task.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Expected failure."); }
    catch (InvalidOperationException exception) { Check(exception.Message.Contains(message), exception.Message); }
}
var memberA = Guid.NewGuid();
var memberB = Guid.NewGuid();
FingerprintReference[] references =
[
    new() { MemberId = memberA, Template = [1] },
    new() { MemberId = memberA, Template = [2] },
    new() { MemberId = memberB, Template = [3] }
];

using (var scanner = new FutronicFingerprintScanner())
{
    await ExpectFailure(scanner.StartIdentificationAsync([]), "No enrolled");
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    try { await scanner.StartIdentificationAsync(references, canceled.Token); throw new Exception("Expected pre-cancellation."); }
    catch (OperationCanceledException) { }
    Check(FutronicIdentification.Count == 0, "Pre-cancellation initialized native scanner.");
}

using (var scanner = new FutronicFingerprintScanner())
{
    var matches = Channel.CreateUnbounded<Guid>();
    var failures = 0;
    var prompts = 0;
    scanner.FingerprintIdentified += (_, result) => matches.Writer.TryWrite(result.MemberId);
    scanner.ScanFailed += (_, _) => failures++;
    scanner.FingerPlaced += (_, _) => prompts++;
    await scanner.StartIdentificationAsync(references);
    await ExpectFailure(scanner.StartIdentificationAsync(references), "already running");
    references[0].Template[0] = 99;
    FutronicIdentification? last = null;
    for (var index = 0; index < references.Length; index++)
    {
        last = await NextAsync();
        last.Complete(matchIndex: index);
        var memberId = await matches.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Check(memberId == (index == 2 ? memberB : memberA), "Matched fingerprint index mapped to wrong member.");
        Check(last.Disposed, "Result published before native cleanup.");
        Check(last.Records![0].Template[0] == 1, "Reference snapshot was mutated by caller.");
        Check(last.LastPreview!.Disposed, "Unused preview was not disposed.");
        var currentPrompts = prompts;
        last.RaiseStale();
        Check(prompts == currentPrompts && !matches.Reader.TryRead(out _), "Finished capture published callbacks within the current session.");
    }
    await scanner.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
    var previousPrompts = prompts;
    last!.RaiseStale();
    Check(prompts == previousPrompts && !matches.Reader.TryRead(out _) && failures == 0, "Old session published callbacks.");
    Check(last.LastPreview!.Disposed && !scanner.IsRunning, "Stopped scanner did not release resources.");
    references[0].Template[0] = 1;
}

using (var scanner = new FutronicFingerprintScanner())
{
    var noMatch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    scanner.FingerprintNotRecognized += (_, _) => noMatch.TrySetResult();
    await scanner.StartIdentificationAsync(references);
    var operation = await NextAsync();
    operation.Complete(matchIndex: -1);
    await noMatch.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(operation.Disposed, "No-match result preceded cleanup.");
    await scanner.StopAsync();
}

using (var scanner = new FutronicFingerprintScanner())
{
    var failed = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
    scanner.ScanFailed += (_, error) => failed.TrySetResult(error.ReturnCode);
    await scanner.StartIdentificationAsync(references);
    (await NextAsync()).Complete(success: false, captureCode: 999);
    Check(await failed.Task.WaitAsync(TimeSpan.FromSeconds(5)) == 999, "Capture error was not surfaced.");
    _ = await NextAsync();
    Check(scanner.IsRunning, "Recoverable error did not rearm scanner.");
    await scanner.StopAsync();
}

using (var scanner = new FutronicFingerprintScanner())
{
    var failed = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
    var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    scanner.ScanFailed += (_, error) => failed.TrySetResult(error.ReturnCode);
    scanner.Disconnected += (_, _) => disconnected.TrySetResult();
    await scanner.StartIdentificationAsync(references);
    (await NextAsync()).Complete(matchIndex: 1, matchCode: FutronicSdkBase.RETCODE_DEVICE_NOT_CONNECTED);
    Check(await failed.Task.WaitAsync(TimeSpan.FromSeconds(5)) == FutronicSdkBase.RETCODE_DEVICE_NOT_CONNECTED, "Disconnect error missing.");
    await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
    await scanner.StopAsync();
    Check(!scanner.IsConnected && !scanner.IsRunning, "Disconnected scanner continued running.");
}

using (var scanner = new FutronicFingerprintScanner())
{
    using var cancellation = new CancellationTokenSource();
    var failures = 0;
    scanner.ScanFailed += (_, _) => failures++;
    await scanner.StartIdentificationAsync(references, cancellation.Token);
    var operation = await NextAsync();
    cancellation.Cancel();
    await scanner.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
    Check(operation.Disposed && !scanner.IsRunning && failures == 0, "Cancellation failed or reported an error.");
}

using (var scanner = new FutronicFingerprintScanner())
{
    await scanner.StartIdentificationAsync(references);
    var operation = await NextAsync();
    operation.AllowDispose.Reset();
    var count = FutronicIdentification.Count;
    var stopping = scanner.StopAsync();
    var restarting = scanner.StartIdentificationAsync(references);
    await Task.Delay(50);
    Check(!stopping.IsCompleted && !restarting.IsCompleted && FutronicIdentification.Count == count, "Restart overlapped native cleanup.");
    operation.AllowDispose.Set();
    await stopping.WaitAsync(TimeSpan.FromSeconds(5));
    await restarting.WaitAsync(TimeSpan.FromSeconds(5));
    var restarted = await NextAsync();
    await scanner.StopAsync();
    Check(restarted.Disposed, "Restarted session did not stop.");
}

using (var scanner = new FutronicFingerprintScanner())
{
    FutronicIdentification.ThrowOnStart = true;
    await ExpectFailure(scanner.StartIdentificationAsync(references), "start failed");
    await scanner.StopAsync();
    Check(FutronicIdentification.Last!.Disposed, "Synchronous startup failure leaked native operation.");
    // A failed GetBaseTemplate never enters the Created channel consumed by NextAsync.
    FutronicIdentification.Created.Reader.TryRead(out _);
    await scanner.StartIdentificationAsync(references);
    _ = await NextAsync();
    await scanner.StopAsync();
}
Check(FutronicIdentification.Active == 0 && FutronicIdentification.MaximumActive == 1, "Native operations overlapped or leaked.");
Console.WriteLine("PASS: reference validation, pre-cancel, multiple fingers/member mapping, immutable references, continuous scans, no-match, preview disposal, errors/disconnect, cancellation, StopAsync then restart, stale callbacks, native cleanup ordering, startup failure then retry.");

namespace Futronic.SDKHelper
{
    public enum FarnValues { farn_normal }
    public enum VersionCompatible { ftr_version_current }
    public struct FtrIdentifyRecord
    {
        public byte[] KeyValue;
        public byte[] Template;
    }
    public static class FutronicSdkBase
    {
        public const int RETCODE_OK = 0;
        public const int RETCODE_DEVICE_NOT_CONNECTED = 50;
        public const int RETCODE_CANCELED_BY_USER = 200;
        public static string SdkRetCode2Message(int code) => $"SDK error {code}";
    }
    public sealed class Preview : IDisposable
    {
        public bool Disposed;
        public void Dispose() => Disposed = true;
    }
    public sealed class FutronicIdentification : IDisposable
    {
        public static readonly Channel<FutronicIdentification> Created = Channel.CreateUnbounded<FutronicIdentification>();
        public static FutronicIdentification? Last;
        public static int Count;
        public static int Active;
        public static int MaximumActive;
        public static bool ThrowOnStart;
        public readonly TaskCompletionSource Armed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ManualResetEventSlim AllowDispose = new(true);
        private readonly ManualResetEventSlim _finish = new();
        private Thread? _worker;
        private volatile bool _canceled;
        private bool _success = true;
        private int _captureCode;
        private int _matchIndex = -1;
        private int _matchCode;
        public bool Disposed;
        public Preview? LastPreview;
        public FtrIdentifyRecord[]? Records;
        public bool FakeDetection { get; set; }
        public bool FFDControl { get; set; }
        public bool FastMode { get; set; }
        public FarnValues FARnLevel { get; set; }
        public VersionCompatible Version { get; set; }
        public event Action<object>? OnPutOn;
        public event Action<object>? OnTakeOff;
        public event Func<object, bool>? OnFakeSource;
        public event Action<Preview>? UpdateScreenImage;
        public event Action<bool, int>? OnGetBaseTemplateComplete;
        public FutronicIdentification()
        {
            Last = this;
            Count++;
            MaximumActive = Math.Max(MaximumActive, Interlocked.Increment(ref Active));
            Created.Writer.TryWrite(this);
        }
        public void GetBaseTemplate()
        {
            if (ThrowOnStart) { ThrowOnStart = false; throw new InvalidOperationException("start failed"); }
            _worker = new Thread(() =>
            {
                OnPutOn?.Invoke(new());
                LastPreview = new();
                UpdateScreenImage?.Invoke(LastPreview);
                Armed.TrySetResult();
                _finish.Wait();
                OnTakeOff?.Invoke(new());
                OnGetBaseTemplateComplete?.Invoke(!_canceled && _success, _canceled ? FutronicSdkBase.RETCODE_CANCELED_BY_USER : _captureCode);
            });
            _worker.Start();
        }
        public void Complete(bool success = true, int captureCode = 0, int matchIndex = -1, int matchCode = 0)
        {
            _success = success;
            _captureCode = captureCode;
            _matchIndex = matchIndex;
            _matchCode = matchCode;
            _finish.Set();
        }
        public int Identification(FtrIdentifyRecord[] records, ref int matchIndex)
        {
            if (Disposed) throw new Exception("Identification used disposed operation.");
            Records = records;
            matchIndex = _matchIndex;
            return _matchCode;
        }
        public void OnCalcel() { _canceled = true; _finish.Set(); }
        public void RaiseStale()
        {
            OnPutOn?.Invoke(new());
            OnTakeOff?.Invoke(new());
            LastPreview = new();
            UpdateScreenImage?.Invoke(LastPreview);
            OnGetBaseTemplateComplete?.Invoke(true, 0);
        }
        public void Dispose()
        {
            if (_worker == Thread.CurrentThread) throw new Exception("Disposed from callback thread.");
            _canceled = true;
            _finish.Set();
            _worker?.Join();
            AllowDispose.Wait();
            Disposed = true;
            Interlocked.Decrement(ref Active);
        }
    }
}
