# Fingerprint enroller checks

Run on Windows with `dotnet run --project tests/CAMS.FingerprintEnroller.Checks`.

The dependency-free harness links the production enroller and substitutes a worker-thread SDK fake. Real bitmap frames verify borrowed preview lifetime, subscriber-owned clones, image disposal, stale callbacks, and callback exception isolation alongside enrollment completion, cancellation, retry, and cleanup. No scanner or native SDK is required.
