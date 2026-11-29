using CAMS.Application.OTP.DTOs;
using CAMS.Domain.Enums;

namespace CAMS.Application.OTP;

public interface IOtpService
{
	Task<RequestOtpResponse>
		RequestAsync(
			string mobileNumber,
			OtpPurpose purpose,
			CancellationToken cancellationToken = default);


	Task VerifyAsync(
		VerifyOtpRequest request,
		OtpPurpose purpose,
		CancellationToken cancellationToken = default);


	Task ConsumeVerifiedAsync(
		Guid verificationId,
		string mobileNumber,
		OtpPurpose purpose,
		CancellationToken cancellationToken = default);
}