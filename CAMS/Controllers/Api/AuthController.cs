using CAMS.Application.Authentication;
using CAMS.Application.Common.RateLimiting;
using CAMS.Application.OTP.DTOs;
using CAMS.Web.Models.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CAMS.Web.Controllers.Api;

[Route("api/v1/[controller]")]
[ApiController]
public class AuthController : ControllerBase
{
	private readonly IAuthService _authService;

	public AuthController(IAuthService authService)
	{
		_authService = authService;
	}

	[HttpPost("login")]
	[EnableRateLimiting(RateLimitLevel.High)]
	[AllowAnonymous]
	public async Task<IActionResult> Login(
		[FromBody] LoginRequest request,
		CancellationToken cancellationToken)
	{
		var result = await _authService.LoginAsync(
			request,
			cancellationToken);

		if (result.Succeeded)
		{
			return Ok(result);
		}

		return result.Status switch
		{
			LoginResultStatus.LockedOut =>
				StatusCode(
					StatusCodes.Status423Locked,
					result),

			LoginResultStatus.NotAllowed =>
				Forbid(),

			LoginResultStatus.RequiresTwoFactor =>
				Unauthorized(result),

			_ =>
				Unauthorized(result)
		};
	}

	[HttpGet("session")]
	[EnableRateLimiting(RateLimitLevel.Low)]
	[Authorize]
	[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
	public async Task<IActionResult> Session(CancellationToken cancellationToken)
	{
		var result = await _authService.GetSessionAsync(User, cancellationToken);
		return result.Succeeded ? Ok(result) : Unauthorized(result);
	}

	[HttpPost("logout")]
	[EnableRateLimiting(RateLimitLevel.High)]
	[Authorize]
	public async Task<IActionResult> Logout()
	{
		await _authService.LogoutAsync();

		return NoContent();
	}

	[HttpPost("forgot-password/otp/request")]
	[EnableRateLimiting(RateLimitLevel.High)]
	[AllowAnonymous]
	public async Task<IActionResult> RequestPasswordResetOtp(
		[FromBody] RequestOtpRequest request,
		CancellationToken cancellationToken)
	{
		var result =
			await _authService
				.RequestMemberPasswordResetOtpAsync(
					request.MobileNumber,
					cancellationToken);


		return Ok(
			ApiResponse<RequestOtpResponse>
				.Ok(
					result));
	}

	[HttpPost("forgot-password/otp/verify")]
	[EnableRateLimiting(RateLimitLevel.High)]
	[AllowAnonymous]
	public async Task<IActionResult> VerifyPasswordResetOtp(
		[FromBody] VerifyOtpRequest request,
		CancellationToken cancellationToken)
	{
		await _authService
			.VerifyMemberPasswordResetOtpAsync(
				request,
				cancellationToken);


		return Ok(
			ApiResponse<object>
				.Ok(
					null));
	}

	[HttpPost("forgot-password/reset")]
	[EnableRateLimiting(RateLimitLevel.High)]
	[AllowAnonymous]
	public async Task<IActionResult> ResetMemberPassword(
		[FromBody] ResetMemberPasswordRequest request,
		CancellationToken cancellationToken)
	{
		await _authService
			.ResetMemberPasswordAsync(
				request,
				cancellationToken);


		return Ok(
			ApiResponse<object>
				.Ok(
					null));
	}
}
