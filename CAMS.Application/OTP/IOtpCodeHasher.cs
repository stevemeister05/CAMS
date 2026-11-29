using CAMS.Domain.Entities;

namespace CAMS.Application.OTP;

public interface IOtpCodeHasher
{
	string Hash(
		OtpVerification verification,
		string otpCode);


	bool Verify(
		OtpVerification verification,
		string otpHash,
		string otpCode);
}