# CAMS

## Fingerprint registration in CAMS.Winforms

1. Sign in with an administrator account and open **Fingerprint Registration**.
2. Search by first name, last name, or mobile number. Use **Previous** and **Next** to browse members.
3. Select an active member and choose **Register Fingerprint** (or double-click the member).
4. Select a finger, choose **Start Enrollment**, and follow the Futronic scanner prompts.

The captured template is saved through `POST /api/v1/member/{memberId}/fingerprint`
(`MemberController.EnrollFingerprint`). Templates are protected by the server before storage.
Each member can enroll multiple fingers; enrolling the same finger again returns a duplicate error.
Capture can be cancelled and retried. Once saving starts, the dialog waits for the server response.

The enrollment dialog shows a live scanner image with finger-positioning guidance. The image shows
current sensor contact; the Futronic SDK does not provide a map of finger areas enrolled across captures.
Preview images remain in memory and are cleared when capture is cancelled or the dialog closes.

Build the WinForms project for **x64** using Visual Studio MSBuild with the C++/CLI workload
and the Futronic SDK required by `ThirdParty/Futronic/ftrSDKHelper`. Connect a supported Futronic
scanner with its driver installed to perform enrollment.

## Fingerprint attendance in CAMS.Winforms

1. Sign in as an administrator or attendance staff member.
2. Open **Today's Events** and choose **Record Attendance** for the event.
3. Select **Time In** or **Time Out**, then scan an enrolled finger.

The app loads active fingerprint references from `GET /api/v1/attendance/fingerprint/references`
and identifies the member locally with Futronic. It records the selected action through
`POST /api/v1/attendance/fingerprint` and updates the attendance list with the server response.
The server enforces attendance windows, active membership, and duplicate attendance rules.

Wait for the recording result before the next member scans. Acquisition pauses during each write
and resumes afterward. **Refresh** reloads attendance and enrolled fingers while keeping the selected
Time In/Time Out mode. Leaving the event waits for any submitted attendance request and scanner cleanup.

## WinForms menu and logout

Select **Remember Me** when signing in to restore your session the next time CAMS opens.
Remembered sign-ins use the standard 14-day cookie lifetime, renewed during continued use.
Only the authentication cookies are saved, encrypted for the current Windows user and scoped
to the configured CAMS server. Passwords are never saved. CAMS validates the saved session
and current account permissions with the server before opening the main screen.

Closing CAMS keeps a remembered sign-in. **Logout** removes it, even when the server cannot
be reached. Leaving **Remember Me** unchecked keeps the sign-in only until the app closes.
An expired or rejected session returns to sign-in; a temporary connection failure retains the
saved session so reopening CAMS can retry validation.

The sidebar contains **Today's Events**, **Fingerprint Registration**, and **Logout**.
Logout waits for submitted attendance requests and scanner cleanup, calls `POST /api/v1/auth/logout`,
then clears local cookies and returns to a fresh sign-in form. Closing the main window exits the app.
If the server cannot confirm sign-out, the local session still ends and the sign-in form shows a message.

## WinForms checks

```powershell
dotnet test tests/CAMS.Application.Tests/CAMS.Application.Tests.csproj
dotnet run --project tests/CAMS.Authentication.Checks
dotnet run --project tests/CAMS.FingerprintRegistration.Checks
dotnet run --project tests/CAMS.FingerprintEnroller.Checks
dotnet run --project tests/CAMS.Winforms.Checks
dotnet run --project tests/CAMS.FingerprintScanner.Checks
dotnet run --project tests/CAMS.Attendance.Checks
dotnet run --project tests/CAMS.Session.Checks
```

These checks cover server validation, WinForms API contracts, registration/attendance UI workflows, and
scanner matching/cancellation/cleanup without requiring a running CAMS server, database, or fingerprint scanner.
The scanner preview and WinForms UI checks require Windows.
