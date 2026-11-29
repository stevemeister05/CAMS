namespace CAMS.Application.Authentication;

public sealed class ResetMemberPasswordRequest
{
	public string MobileNumber
	{
		get;
		set;
	} = string.Empty;


	public Guid VerificationId
	{
		get;
		set;
	}


	public string NewPassword
	{
		get;
		set;
	} = string.Empty;
}