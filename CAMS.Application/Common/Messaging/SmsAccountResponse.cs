namespace CAMS.Application.Common.Messaging;

public sealed class SmsAccountResponse
{
	public string Status
	{
		get;
		set;
	} = string.Empty;


	public int CreditBalance
	{
		get;
		set;
	}
}