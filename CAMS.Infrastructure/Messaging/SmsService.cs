using CAMS.Application.Common.Messaging;
using CAMS.Application.Settings;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CAMS.Infrastructure.Messaging;

public sealed class SmsService
	: ISmsService
{
	private const int MaxBulkRecipients =
		1000;


	private readonly HttpClient
		_httpClient;


	private readonly SmsSettings
		_settings;


	public SmsService(
		HttpClient httpClient,
		IOptions<SmsSettings> settings)
	{
		_httpClient =
			httpClient;


		_settings =
			settings.Value;
	}


	public async Task SendAsync(
		string mobileNumber,
		string message,
		CancellationToken cancellationToken = default)
	{
		ValidateConfiguration();


		if (string.IsNullOrWhiteSpace(
			mobileNumber))
		{
			throw new ArgumentException(
				"Mobile number is required.",
				nameof(mobileNumber));
		}


		ValidateMessage(
			message);


		var number =
			mobileNumber.Trim();


		await SendMessageInternalAsync(
			number,
			message.Trim(),
			cancellationToken);
	}


	public async Task SendBulkAsync(
		List<string> mobileNumbers,
		string message,
		CancellationToken cancellationToken = default)
	{
		ValidateConfiguration();


		ArgumentNullException.ThrowIfNull(
			mobileNumbers);


		ValidateMessage(
			message);


		var numbers =
			FormatRecipients(
				mobileNumbers);


		if (numbers.Count == 0)
		{
			throw new ArgumentException(
				"At least one mobile number is required.",
				nameof(mobileNumbers));
		}


		if (
			numbers.Count >
				MaxBulkRecipients
		)
		{
			throw new ArgumentException(
				$"A maximum of {MaxBulkRecipients} " +
				"mobile numbers can be sent in one request.",
				nameof(mobileNumbers));
		}


		var recipients =
			string.Join(
				",",
				numbers);


		await SendMessageInternalAsync(
			recipients,
			message.Trim(),
			cancellationToken);
	}


	public async Task SendOtpAsync(
		string mobileNumber,
		string message,
		string otpCode,
		CancellationToken cancellationToken = default)
	{
		ValidateConfiguration();


		if (string.IsNullOrWhiteSpace(
			mobileNumber))
		{
			throw new ArgumentException(
				"Mobile number is required.",
				nameof(mobileNumber));
		}


		ValidateMessage(
			message);


		if (string.IsNullOrWhiteSpace(
			otpCode))
		{
			throw new ArgumentException(
				"OTP code is required.",
				nameof(otpCode));
		}


		var number =
			mobileNumber.Trim();


		var code =
			otpCode.Trim();


		/*
		 * Normal SMS does not interpret the {otp}
		 * placeholder, so replace it locally before
		 * sending the message.
		 */
		var formattedMessage =
			message.Replace(
				"{otp}",
				code,
				StringComparison.Ordinal);


		await SendMessageInternalAsync(
			number,
			formattedMessage,
			cancellationToken);
	}

	public async Task<SmsAccountResponse> GetAccountAsync(
		CancellationToken cancellationToken = default)
	{
		ValidateConfiguration();


		using var request =
			CreateRequest(
				HttpMethod.Get,
				"account");


		using var response =
			await _httpClient
				.SendAsync(
					request,
					cancellationToken);


		var responseContent =
			await response.Content
				.ReadAsStringAsync(
					cancellationToken);


		if (!response.IsSuccessStatusCode)
		{
			throw new InvalidOperationException(
				$"Unable to retrieve SMS account information. " +
				$"Status: {(int)response.StatusCode}. " +
				$"Response: {responseContent}");
		}


		var account =
			JsonSerializer.Deserialize<SmsAccountApiResponse>(
				responseContent);


		if (account is null)
		{
			throw new InvalidOperationException(
				"The SMS provider returned an invalid account response.");
		}


		return
			new SmsAccountResponse
			{
				Status =
					account.Status,

				CreditBalance =
					account.CreditBalance
			};
	}

	private async Task SendMessageInternalAsync(
		string recipients,
		string message,
		CancellationToken cancellationToken)
	{
		using var request =
			CreateRequest(
				HttpMethod.Post,
				"messages");


		request.Content =
			new FormUrlEncodedContent(
				new Dictionary<string, string>
				{
					["number"] =
						recipients,

					["message"] =
						message
				});


		await SendRequestAsync(
			request,
			"SMS",
			cancellationToken);
	}


	private HttpRequestMessage CreateRequest(
		HttpMethod method,
		string endpoint)
	{
		var baseUrl =
			_settings.BaseUrl.TrimEnd(
				'/');


		var request =
			new HttpRequestMessage(
				method,
				$"{baseUrl}/{endpoint}");


		request.Headers.Add(
			"X-Account",
			_settings.AccountName);


		request.Headers.Authorization =
			new AuthenticationHeaderValue(
				"Bearer",
				_settings.ApiKey);


		return request;
	}


	private async Task SendRequestAsync(
		HttpRequestMessage request,
		string requestType,
		CancellationToken cancellationToken)
	{
		using var response =
			await _httpClient
				.SendAsync(
					request,
					cancellationToken);


		if (response.IsSuccessStatusCode)
		{
			return;
		}


		var responseContent =
			await response.Content
				.ReadAsStringAsync(
					cancellationToken);


		throw new InvalidOperationException(
			$"{requestType} request failed. " +
			$"Status: {(int)response.StatusCode}. " +
			$"Response: {responseContent}");
	}


	private void ValidateConfiguration()
	{
		if (string.IsNullOrWhiteSpace(
			_settings.BaseUrl))
		{
			throw new InvalidOperationException(
				"SMS base URL is not configured.");
		}


		if (string.IsNullOrWhiteSpace(
			_settings.AccountName))
		{
			throw new InvalidOperationException(
				"SMS account name is not configured.");
		}


		if (string.IsNullOrWhiteSpace(
			_settings.ApiKey))
		{
			throw new InvalidOperationException(
				"SMS API key is not configured.");
		}
	}


	private static void ValidateMessage(
		string message)
	{
		if (string.IsNullOrWhiteSpace(
			message))
		{
			throw new ArgumentException(
				"SMS message is required.",
				nameof(message));
		}
	}


	private static List<string> FormatRecipients(
		List<string> mobileNumbers)
	{
		return mobileNumbers
			.Where(
				x =>
					!string.IsNullOrWhiteSpace(
						x))
			.Select(
				x =>
					x.Trim())
			.Distinct(
				StringComparer.Ordinal)
			.ToList();
	}

	private sealed class SmsAccountApiResponse
	{
		[JsonPropertyName(
			"status")]
		public string Status
		{
			get;
			set;
		} = string.Empty;


		[JsonPropertyName(
			"credit_balance")]
		public int CreditBalance
		{
			get;
			set;
		}
	}
}