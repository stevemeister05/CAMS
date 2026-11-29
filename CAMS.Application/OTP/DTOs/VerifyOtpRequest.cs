namespace CAMS.Application.OTP.DTOs;

public class VerifyOtpRequest
{
	public Guid VerificationId
	{
		get;
		set;
	}

	public string OtpCode
	{
		get;
		set;
	} = string.Empty;
}