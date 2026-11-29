using CAMS.Application.OTP;
using CAMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace CAMS.Infrastructure.Identity;

public sealed class OtpCodeHasher
	: IOtpCodeHasher
{
	private readonly PasswordHasher<OtpVerification>
		_passwordHasher =
			new();


	public string Hash(
		OtpVerification verification,
		string otpCode)
	{
		return
			_passwordHasher
				.HashPassword(
					verification,
					otpCode);
	}


	public bool Verify(
		OtpVerification verification,
		string otpHash,
		string otpCode)
	{
		var result =
			_passwordHasher
				.VerifyHashedPassword(
					verification,
					otpHash,
					otpCode);


		return
			result !=
				PasswordVerificationResult.Failed;
	}
}