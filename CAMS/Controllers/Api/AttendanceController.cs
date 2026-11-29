using CAMS.Application.Attendance;
using CAMS.Application.Attendance.DTOs;
using CAMS.Application.Authorization;
using CAMS.Application.Common.Pagination;
using CAMS.Application.Common.RateLimiting;
using CAMS.Application.Member;
using CAMS.Application.Member.DTOs;
using CAMS.Domain.Constants;
using CAMS.Domain.Enums;
using CAMS.Web.Models.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CAMS.Web.Controllers.Api;

[Authorize]
[Route("api/v1/[controller]")]
[ApiController]
[EnableRateLimiting(RateLimitLevel.Low)]
public class AttendanceController : ControllerBase
{
	private readonly IAttendanceService _attendanceService;
	private readonly IAttendanceQrService _attendanceQrService;
	private readonly IMemberService _memberService;

	public AttendanceController(
		IAttendanceService attendanceService,
		IAttendanceQrService attendanceQrService,
		IMemberService memberService)
	{
		_attendanceService =
			attendanceService;
		_attendanceQrService =
			attendanceQrService;
		_memberService =
			memberService;
	}

	[HttpGet("members")]
	[Authorize(
		Roles = ApplicationRoles.AdministratorOrAttendanceStaff,
		Policy = AuthorizationPolicies.PasswordChangeCompleted)]
	public async Task<IActionResult> GetMembers(
		[FromQuery] PagedRequest<MemberFilter> request,
		CancellationToken cancellationToken)
	{
		var result = await _memberService.SearchAsync(
			request,
			cancellationToken);

		var items = result.Items
			.Select(member => new AttendanceMemberResponse
			{
				Id = member.Id,
				FullName = member.FullName,
				MobileNumber = member.MobileNumber,
				IsActive = member.IsActive
			})
			.ToList();

		var members = new PagedResult<AttendanceMemberResponse>(
			items,
			result.TotalCount,
			result.Page,
			result.PageSize);

		return Ok(
			ApiResponse<PagedResult<AttendanceMemberResponse>>.Ok(
				members,
				"Attendance members retrieved successfully."));
	}

	/// <summary>
	/// Gets attendance information for an event.
	/// </summary>
	[HttpGet("event/{eventId:guid}")]
	[Authorize(Roles = ApplicationRoles.AdministratorOrAttendanceStaff)]
	public async Task<IActionResult> GetAttendanceByEvent(
		Guid eventId,
		CancellationToken cancellationToken)
	{
		var result =
			await _attendanceService
				.GetAttendanceByEventAsync(
					eventId,
					cancellationToken);

		return Ok(result);
	}

	/// <summary>
	/// Records attendance for a member using a QR code.
	/// </summary>
	[HttpGet("qr")]
	public async Task<IActionResult> GetQr(
	[FromQuery] Guid eventId,
	[FromQuery] AttendanceAction action,
	CancellationToken cancellationToken)
	{
		var qr =
			await _attendanceQrService.GetQrCodeAsync(
				eventId,
				action,
				cancellationToken);


		return Ok(
			qr);
	}

	/// <summary>
	/// Records attendance for a member using fingerprint authentication.
	/// </summary>
	[HttpPost("fingerprint")]
	[Authorize(Roles = ApplicationRoles.AdministratorOrAttendanceStaff)]
	public async Task<IActionResult> RecordFingerprintAttendance(
		[FromBody] RecordFingerprintAttendanceRequest request,
		CancellationToken cancellationToken)
	{
		var result =
			await _attendanceService
				.RecordFingerprintAttendanceAsync(
					request,
					cancellationToken);

		return Ok(result);
	}

	/// <summary>
	/// Records attendance for a member manually by an administrator or attendance staff.
	/// </summary>
	[HttpPost("manual")]
	[Authorize(Roles = ApplicationRoles.AdministratorOrAttendanceStaff)]
	public async Task<IActionResult> RecordManualAttendance(
		[FromBody] RecordManualAttendanceRequest request,
		CancellationToken cancellationToken)
	{
		var result =
			await _attendanceService
				.RecordManualAttendanceAsync(
					request,
					cancellationToken);

		return Ok(result);
	}

	[HttpGet("fingerprint/references")]
	[Authorize(Roles = ApplicationRoles.AdministratorOrAttendanceStaff)]
	public async Task<ActionResult<IReadOnlyList<FingerprintReferenceResponse>>> GetFingerprintReferences(
		CancellationToken cancellationToken)
	{
		var result =
			await _attendanceService
				.GetFingerprintReferencesAsync(
					cancellationToken);

		return Ok(result);
	}

	private Guid GetCurrentMemberId()
	{
		var memberIdClaim =
			User.FindFirst("MemberId");

		if (memberIdClaim is null ||
			!Guid.TryParse(
				memberIdClaim.Value,
				out var memberId))
		{
			throw new UnauthorizedAccessException(
				"Authenticated member could not be identified.");
		}

		return memberId;
	}
}
