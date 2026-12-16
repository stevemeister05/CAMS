using CAMS.Application.Report.DTOs;
using CAMS.Infrastructure.Reporting;
using ClosedXML.Excel;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;
var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "samples"));
Directory.CreateDirectory(output);
var service = new ReportExportService();
var countRequest = new MemberAttendanceCountReportRequest { DateFrom = new(2026, 1, 1), DateTo = new(2026, 12, 31) };
var eventRequest = new EventAttendanceSummaryReportRequest { DateFrom = new(2026, 1, 1), DateTo = new(2026, 12, 31) };
var countItems = new List<MemberAttendanceCountReportResponse>
{
    new() { MemberId = Guid.NewGuid(), MemberName = "Dela Cruz, Maria Teresa Concepcion Esperanza M.", TotalEvents = 10, AttendanceCount = 5 },
    new() { MemberId = Guid.NewGuid(), MemberName = "Santos, Juan D.", TotalEvents = 3, AttendanceCount = 1 },
    new() { MemberId = Guid.NewGuid(), MemberName = "Zero Completed Events", TotalEvents = 0, AttendanceCount = 0 },
    new() { MemberId = Guid.NewGuid(), MemberName = "Full Attendance", TotalEvents = 12, AttendanceCount = 12 }
};
var eventItems = new List<EventAttendanceSummaryReportResponse>
{
    new() { EventId = Guid.NewGuid(), EventDate = new(2026, 12, 16), EventName = "Misa de Gallo - Sta. Barbara Chapel Community Thanksgiving Celebration", TotalRegisteredMembers = 150, TotalAttendance = 75 },
    new() { EventId = Guid.NewGuid(), EventDate = new(2026, 12, 20), EventName = "Sunday Mass", TotalRegisteredMembers = 3, TotalAttendance = 1 },
    new() { EventId = Guid.NewGuid(), EventDate = new(2026, 12, 24), EventName = "No Registered Members", TotalRegisteredMembers = 0, TotalAttendance = 0 },
    new() { EventId = Guid.NewGuid(), EventDate = new(2026, 12, 25), EventName = "Christmas Mass", TotalRegisteredMembers = 150, TotalAttendance = 150 }
};
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}
Check(countItems[0].AttendanceRate == 50m, "Count rate should be 50%.");
Check(countItems[1].AttendanceRate == 33.3m, "Count rate should round to 33.3%.");
Check(countItems[2].AttendanceRate == 0m, "Count zero denominator should produce 0%.");
Check(countItems[3].AttendanceRate == 100m, "Count full attendance should produce 100%.");
Check(eventItems[0].AttendanceRate == 50m, "Event rate should be 50%.");
Check(eventItems[1].AttendanceRate == 33.3m, "Event rate should round to 33.3%.");
Check(eventItems[2].AttendanceRate == 0m, "Event zero denominator should produce 0%.");
Check(eventItems[3].AttendanceRate == 100m, "Event full attendance should produce 100%.");

void CheckWorkbook(byte[] bytes, string name, string[] headers, int headerRow, int denominatorColumn, int countColumn, int rateColumn, int firstDenominator, int firstCount)
{
    File.WriteAllBytes(Path.Combine(output, name + ".xlsx"), bytes);
    using var stream = new MemoryStream(bytes);
    using var workbook = new XLWorkbook(stream);
    var sheet = workbook.Worksheet(1);
    for (var col = 1; col <= headers.Length; col++)
        Check(sheet.Cell(headerRow, col).GetString() == headers[col - 1], $"{name} header {col} mismatch.");
    Check(sheet.Cell(headerRow + 1, denominatorColumn).GetValue<int>() == firstDenominator, $"{name} denominator count mismatch.");
    Check(sheet.Cell(headerRow + 1, countColumn).GetValue<int>() == firstCount, $"{name} attendance count mismatch.");
    Check(Math.Abs(sheet.Cell(headerRow + 1, rateColumn).GetDouble() - 0.5d) < 0.00001, $"{name} percentage should store a numeric fraction.");
    Check(sheet.Cell(headerRow + 1, rateColumn).Style.NumberFormat.Format.Contains('%'), $"{name} percentage format missing.");
    Check(sheet.Cell(headerRow + 3, rateColumn).GetDouble() == 0d, $"{name} zero percentage wrong.");
    Check(sheet.Cell(headerRow + 4, rateColumn).GetDouble() == 1d, $"{name} full percentage wrong.");
    Check(sheet.Tables.Single().ColumnCount() == headers.Length, $"{name} table width mismatch.");
    Check(sheet.Tables.Single().DataRange.RowCount() == 4, $"{name} table row count mismatch.");
    Check(sheet.SheetView.SplitRow == headerRow, $"{name} frozen header mismatch.");
}
CheckWorkbook(service.ExportMemberAttendanceCountToExcel(countItems, countRequest), "member-attendance-count", ["Member", "Total No. of Events", "Attendance Count", "Attendance Rate"], 6, 2, 3, 4, 10, 5);
CheckWorkbook(service.ExportEventAttendanceSummaryToExcel(eventItems, eventRequest), "event-attendance-summary", ["Date", "Event", "Total Registered Members", "Total Attendance", "Attendance Rate"], 5, 3, 4, 5, 150, 75);

void CheckEmptyWorkbook(byte[] bytes, string name, int headerRow, int columns)
{
    File.WriteAllBytes(Path.Combine(output, name + ".xlsx"), bytes);
    using var stream = new MemoryStream(bytes);
    using var workbook = new XLWorkbook(stream);
    var sheet = workbook.Worksheet(1);
    Check(!sheet.Tables.Any(), $"{name} empty output should not create an invalid empty table.");
    Check(sheet.Cell(headerRow, columns).GetString() == "Attendance Rate", $"{name} final column missing.");
}
CheckEmptyWorkbook(service.ExportMemberAttendanceCountToExcel([], countRequest), "member-attendance-count-empty", 6, 4);
CheckEmptyWorkbook(service.ExportEventAttendanceSummaryToExcel([], eventRequest), "event-attendance-summary-empty", 5, 5);
File.WriteAllBytes(Path.Combine(output, "member-attendance-count.pdf"), service.ExportMemberAttendanceCountToPdf(countItems, countRequest));
File.WriteAllBytes(Path.Combine(output, "event-attendance-summary.pdf"), service.ExportEventAttendanceSummaryToPdf(eventItems, eventRequest));
File.WriteAllBytes(Path.Combine(output, "member-attendance-count-empty.pdf"), service.ExportMemberAttendanceCountToPdf([], countRequest));
File.WriteAllBytes(Path.Combine(output, "event-attendance-summary-empty.pdf"), service.ExportEventAttendanceSummaryToPdf([], eventRequest));
var paginatedMembers = Enumerable.Range(1, 60).Select(i => new MemberAttendanceCountReportResponse
{
    MemberId = Guid.NewGuid(), MemberName = $"Member {i:D2}, Maria Teresa Concepcion M.", TotalEvents = 52, AttendanceCount = i % 53
}).ToList();
var paginatedEvents = Enumerable.Range(1, 50).Select(i => new EventAttendanceSummaryReportResponse
{
    EventId = Guid.NewGuid(), EventDate = new DateOnly(2026, 1, 1).AddDays(i), EventName = $"Community Event {i:D2} - Sta. Barbara Chapel", TotalRegisteredMembers = 150, TotalAttendance = i
}).ToList();
File.WriteAllBytes(Path.Combine(output, "member-attendance-count-pages.pdf"), service.ExportMemberAttendanceCountToPdf(paginatedMembers, countRequest));
File.WriteAllBytes(Path.Combine(output, "event-attendance-summary-pages.pdf"), service.ExportEventAttendanceSummaryToPdf(paginatedEvents, eventRequest));
Console.WriteLine($"Passed {checks} export/DTO checks. Samples: {output}");
