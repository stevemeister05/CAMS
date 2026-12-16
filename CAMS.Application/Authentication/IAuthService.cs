using CAMS.Application.OTP.DTOs;
using System;
using System.Security.Claims;
using System.Collections.Generic;
using System.Text;

namespace CAMS.Application.Authentication;

public interface IAuthService
{
	Task<LoginResult> LoginAsync(LoginRequest request,
		CancellationToken cancellationToken = default);

	Task<LoginResult> GetSessionAsync(ClaimsPrincipal principal,
		CancellationToken cancellationToken = default);

	Task LogoutAsync();

	Task<RequestOtpResponse>
		RequestMemberPasswordResetOtpAsync(
			string mobileNumber,
			CancellationToken cancellationToken = default);

	Task VerifyMemberPasswordResetOtpAsync(
		VerifyOtpRequest request,
		CancellationToken cancellationToken = default);

	Task ResetMemberPasswordAsync(
		ResetMemberPasswordRequest request,
		CancellationToken cancellationToken = default);
}
