# Fingerprint registration UI checks

Run on Windows from the repository root:

```powershell
dotnet run --project tests/CAMS.Winforms.Checks
```

The checks run the production registration control and enrollment dialog in a hidden STA message loop with a loopback HTTP stub and fake scanner. They cover active and inactive member selection, paging, search, failed refreshes, and disposal during a pending request. Live preview checks verify worker-thread image delivery, borrowed-image cloning, coalescing and image disposal, cancellation/retry, and closing cleanup. A screenshot containing a synthetic test fingerprint is written to `obj/enrollment-preview.png`. No CAMS server, database, or scanner is required.
