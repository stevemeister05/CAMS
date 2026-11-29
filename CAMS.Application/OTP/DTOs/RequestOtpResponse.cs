namespace CAMS.Application.OTP.DTOs;

public class RequestOtpResponse
{
	public Guid VerificationId
	{
		get;
		set;
	}


	public DateTime ExpiresAt
	{
		get;
		set;
	}


	public int ResendCooldownSeconds
	{
		get;
		set;
	}
}