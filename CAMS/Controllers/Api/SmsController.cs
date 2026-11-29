using CAMS.Application.Common.Messaging;
using CAMS.Application.Common.RateLimiting;
using CAMS.Web.Models.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CAMS.Web.Controllers.Api;

[Authorize]
[Route("api/v1/[controller]")]
[ApiController]
public sealed class SmsController
	: ControllerBase
{
	private readonly ISmsService
		_smsService;


	public SmsController(
		ISmsService smsService)
	{
		_smsService =
			smsService;
	}


	/// <summary>
	/// Get the current SMS account status and credit balance.
	/// </summary>
	[HttpGet("credits")]
	[EnableRateLimiting(
		RateLimitLevel.Low)]
	[ProducesResponseType(
		typeof(
			ApiResponse<SmsAccountResponse>),
		StatusCodes.Status200OK)]
	public async Task<IActionResult> GetCredits(
		CancellationToken cancellationToken)
	{
		var account =
			await _smsService
				.GetAccountAsync(
					cancellationToken);


		return Ok(
			ApiResponse<SmsAccountResponse>
				.Ok(
					account));
	}
}