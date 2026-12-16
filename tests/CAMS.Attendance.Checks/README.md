# Fingerprint attendance checks

Run on Windows with `dotnet run --project tests/CAMS.Attendance.Checks`.

This dependency-free harness links the production attendance UI, API client/services, and DTOs. A loopback HTTP stub and fake scanner verify raw API contracts, local fingerprint references, recording action/member/event IDs, worker callbacks, duplicate suppression, immediate row updates, mode persistence, errors, and navigation cleanup. Scanner checks also verify capture pauses during a pending POST, resumes after success or failure, and discards queued callbacks across refresh. No CAMS server, database, or physical scanner is required. A screenshot with test attendance data is written to `obj/attendance-preview.png`.
