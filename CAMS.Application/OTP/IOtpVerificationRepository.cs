using CAMS.Application.Common.Repositories;
using CAMS.Domain.Entities;
using CAMS.Domain.Enums;

namespace CAMS.Application.OTP;

public interface IOtpVerificationRepository
	: IRepository<OtpVerification>
{
	Task<OtpVerification?>
		GetLatestAsync(
			string mobileNumber,
			OtpPurpose purpose,
			CancellationToken cancellationToken = default);
}