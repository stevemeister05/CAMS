namespace CAMS.Application.Settings;

public sealed class SmsSettings
{
	public string BaseUrl
	{
		get;
		set;
	} = string.Empty;


	public string AccountName
	{
		get;
		set;
	} = string.Empty;


	public string ApiKey
	{
		get;
		set;
	} = string.Empty;
}