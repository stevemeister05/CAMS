namespace CAMS.Application.Common.Messaging;

public interface ISmsService
{
	Task SendAsync(
		string mobileNumber,
		string message,
		CancellationToken cancellationToken = default);


	Task SendBulkAsync(
		List<string> mobileNumbers,
		string message,
		CancellationToken cancellationToken = default);


	Task SendOtpAsync(
		string mobileNumber,
		string message,
		string otpCode,
		CancellationToken cancellationToken = default);

	Task<SmsAccountResponse> GetAccountAsync(
		CancellationToken cancellationToken = default);
}