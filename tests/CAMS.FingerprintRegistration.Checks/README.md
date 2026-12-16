# Fingerprint registration API checks

Run from the repository root:

```powershell
dotnet run --project tests/CAMS.FingerprintRegistration.Checks
```

These dependency-free checks compile the production WinForms member API service, HTTP client, and settings loader directly. A loopback HTTP stub verifies request paths, escaped search filters, paging, template serialization, response envelopes, duplicate-finger errors, cancellation, and client input validation. Temporary configuration files verify JSON comments and trailing commas, URL normalization and validation, and actionable configuration errors. The shipped WinForms configuration is also copied and loaded to catch startup regressions. No CAMS server, database, or scanner is required.
