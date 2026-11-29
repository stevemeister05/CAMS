using CAMS.Application.Common.Messaging;
using Microsoft.Extensions.Logging;

namespace CAMS.Infrastructure.Messaging;

public sealed class DevelopmentSmsService
	: ISmsService
{
	private readonly ILogger<DevelopmentSmsService>
		_logger;


	public DevelopmentSmsService(
		ILogger<DevelopmentSmsService> logger)
	{
		_logger =
			logger;
	}


	public Task SendAsync(
		string mobileNumber,
		string message,
		CancellationToken cancellationToken = default)
	{
		_logger.LogInformation(
			"Development SMS to {MobileNumber}: {Message}",
			mobileNumber,
			message);


		return
			Task.CompletedTask;
	}

	public Task SendOtpAsync(
		string mobileNumber,
		string message,
		string otpCode,
		CancellationToken cancellationToken = default)
	{
		_logger.LogInformation(
			"Development OTP SMS to {MobileNumber}: {Message} (OTP: {OtpCode})",
			mobileNumber,
			message,
			otpCode);
		return Task.CompletedTask;
	}

	public Task SendBulkAsync(
		List<string> mobileNumbers,
		string message,
		CancellationToken cancellationToken = default)
	{
		
		throw new NotImplementedException();
	}

	public Task<SmsAccountResponse> GetAccountAsync(CancellationToken cancellationToken = default)
	{
		throw new NotImplementedException();
	}
}