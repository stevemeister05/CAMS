using CAMS.Application.Common;
using CAMS.Application.Common.Exceptions;
using CAMS.Application.Common.Messaging;
using CAMS.Application.Common.Validation;
using CAMS.Application.OTP.DTOs;
using CAMS.Application.Settings;
using CAMS.Domain.Entities;
using CAMS.Domain.Enums;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace CAMS.Application.OTP;

public sealed class OtpService
	: IOtpService
{
	private readonly IOtpVerificationRepository
		_otpVerificationRepository;


	private readonly IOtpCodeHasher
		_otpCodeHasher;


	private readonly ISmsService
		_smsService;


	private readonly OtpSettings
		_otpSettings;


	private readonly IUnitOfWork
		_unitOfWork;


	public OtpService(
		IOtpVerificationRepository otpVerificationRepository,
		IOtpCodeHasher otpCodeHasher,
		ISmsService smsService,
		IOptions<OtpSettings> otpSettings,
		IUnitOfWork unitOfWork)
	{
		_otpVerificationRepository =
			otpVerificationRepository;


		_otpCodeHasher =
			otpCodeHasher;


		_smsService =
			smsService;


		_otpSettings =
			otpSettings.Value;


		_unitOfWork =
			unitOfWork;
	}


	public async Task<RequestOtpResponse>
		RequestAsync(
			string mobileNumber,
			OtpPurpose purpose,
			CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(
			mobileNumber))
		{
			throw new ValidationException(
				"Mobile number is required.");
		}


		mobileNumber =
			mobileNumber.Trim();


		Validator.ThrowIfNotValidPhoneNumber(
			mobileNumber);


		var now =
			DateTime.UtcNow;


		var latest =
			await _otpVerificationRepository
				.GetLatestAsync(
					mobileNumber,
					purpose,
					cancellationToken);


		if (
			latest is not null &&
			latest.InvalidatedAt is null
		)
		{
			var resendAvailableAt =
				latest.CreatedAt
					.AddSeconds(
						_otpSettings
							.ResendCooldownSeconds);


			if (
				now <
					resendAvailableAt
			)
			{
				var remainingSeconds =
					(int)Math.Ceiling(
						(
							resendAvailableAt -
							now
						).TotalSeconds);


				throw new ConflictException(
					$"Please wait {remainingSeconds} seconds " +
					"before requesting another OTP.");
			}
		}


		/*
		 * A newer OTP replaces the previous challenge.
		 *
		 * The previous OTP must no longer be accepted,
		 * even if it has not yet expired.
		 */
		if (
			latest is not null &&
			latest.ConsumedAt is null &&
			latest.InvalidatedAt is null
		)
		{
			latest.InvalidatedAt =
				now;


			_otpVerificationRepository
				.Update(
					latest);
		}


		var otpCode =
			RandomNumberGenerator
				.GetInt32(
					0,
					1_000_000)
				.ToString(
					"D6");


		var verification =
			new OtpVerification
			{
				MobileNumber =
					mobileNumber,

				Purpose =
					purpose,

				CreatedAt =
					now,

				ExpiresAt =
					now.AddMinutes(
						_otpSettings
							.ExpiryMinutes),

				AttemptCount =
					0,

				IsVerified =
					false
			};


		verification.OtpHash =
			_otpCodeHasher
				.Hash(
					verification,
					otpCode);


		await _otpVerificationRepository
			.AddAsync(
				verification,
				cancellationToken);


		/*
		 * Persist the OTP challenge before sending it.
		 *
		 * This ensures that once the user receives the
		 * OTP, the corresponding verification record
		 * already exists in the database.
		 */
		await _unitOfWork
			.SaveChangesAsync(
				cancellationToken);


		try
		{
			var purposeText = GetPurposeText(purpose);

			/*
			 * sms.gensan.one accepts our own OTP code
			 * through the "code" field.
			 *
			 * The literal {otp} placeholder inside the
			 * message is replaced by the provider with
			 * the supplied code.
			 */

			await _smsService
				.SendOtpAsync(
					mobileNumber,
					$"Your CAMS {purposeText} OTP is {{otp}}. " +
					$"It expires in " +
					$"{_otpSettings.ExpiryMinutes} minutes. " +
					"If you did not request this, please ignore this message.",
					otpCode,
					cancellationToken);
		}
		catch
		{
			/*
			 * If the SMS provider fails, invalidate the
			 * challenge so the user is not left with an
			 * active OTP that was never delivered.
			 */
			verification.InvalidatedAt =
				DateTime.UtcNow;


			_otpVerificationRepository
				.Update(
					verification);


			await _unitOfWork
				.SaveChangesAsync(
					cancellationToken);


			throw;
		}


		return
			new RequestOtpResponse
			{
				VerificationId =
					verification.Id,

				ExpiresAt =
					verification.ExpiresAt,

				ResendCooldownSeconds =
					_otpSettings
						.ResendCooldownSeconds
			};
	}


	public async Task VerifyAsync(
		VerifyOtpRequest request,
		OtpPurpose purpose,
		CancellationToken cancellationToken = default)
	{
		if (request is null)
		{
			throw new ValidationException(
				"OTP verification information is required.");
		}


		if (
			request.VerificationId ==
				Guid.Empty
		)
		{
			throw new ValidationException(
				"OTP verification ID is required.");
		}


		if (string.IsNullOrWhiteSpace(
			request.OtpCode))
		{
			throw new ValidationException(
				"OTP code is required.");
		}


		var otpCode =
			request.OtpCode.Trim();


		if (
			otpCode.Length != 6 ||
			!otpCode.All(
				char.IsDigit)
		)
		{
			throw new ValidationException(
				"OTP code must contain exactly 6 digits.");
		}


		var verification =
			await _otpVerificationRepository
				.GetByIdAsync(
					request.VerificationId,
					cancellationToken);


		if (verification is null)
		{
			throw new NotFoundException(
				"OTP verification request was not found.");
		}


		if (
			verification.Purpose !=
				purpose
		)
		{
			throw new ValidationException(
				"Invalid OTP verification request.");
		}


		if (
			verification.ConsumedAt
				is not null
		)
		{
			throw new ConflictException(
				"This OTP has already been used.");
		}


		if (
			verification.InvalidatedAt
				is not null
		)
		{
			throw new ConflictException(
				"This OTP is no longer valid. " +
				"Please use the latest verification code.");
		}


		var now =
			DateTime.UtcNow;


		if (
			now >
				verification.ExpiresAt
		)
		{
			throw new ValidationException(
				"The OTP has expired. " +
				"Please request a new code.");
		}


		/*
		 * A successfully verified challenge does not
		 * need to be verified repeatedly.
		 */
		if (verification.IsVerified)
		{
			return;
		}


		if (
			verification.AttemptCount >=
				_otpSettings
					.MaxAttempts
		)
		{
			throw new ValidationException(
				"Too many invalid OTP attempts. " +
				"Please request a new code.");
		}


		var valid =
			_otpCodeHasher
				.Verify(
					verification,
					verification.OtpHash,
					otpCode);


		if (!valid)
		{
			verification.AttemptCount++;


			_otpVerificationRepository
				.Update(
					verification);


			await _unitOfWork
				.SaveChangesAsync(
					cancellationToken);


			/*
			 * If this invalid attempt reached the
			 * configured maximum, tell the user to
			 * request another OTP immediately.
			 */
			if (
				verification.AttemptCount >=
					_otpSettings
						.MaxAttempts
			)
			{
				throw new ValidationException(
					"Too many invalid OTP attempts. " +
						"Please request a new code.");
			}


			throw new ValidationException(
				"Invalid OTP code.");
		}


		verification.IsVerified =
			true;


		verification.VerifiedAt =
			now;


		_otpVerificationRepository
			.Update(
				verification);


		await _unitOfWork
			.SaveChangesAsync(
				cancellationToken);
	}


	public async Task ConsumeVerifiedAsync(
		Guid verificationId,
		string mobileNumber,
		OtpPurpose purpose,
		CancellationToken cancellationToken = default)
	{
		if (
			verificationId ==
				Guid.Empty
		)
		{
			throw new ValidationException(
				"OTP verification is required.");
		}


		if (string.IsNullOrWhiteSpace(
			mobileNumber))
		{
			throw new ValidationException(
				"Mobile number is required.");
		}


		mobileNumber =
			mobileNumber.Trim();


		var verification =
			await _otpVerificationRepository
				.GetByIdAsync(
					verificationId,
					cancellationToken);


		if (verification is null)
		{
			throw new ValidationException(
				"OTP verification was not found.");
		}


		if (
			verification.Purpose !=
				purpose
		)
		{
			throw new ValidationException(
				"Invalid OTP verification.");
		}


		if (
			!string.Equals(
				verification.MobileNumber,
				mobileNumber,
				StringComparison.Ordinal)
		)
		{
			throw new ValidationException(
				"The OTP verification does not belong " +
					"to this mobile number.");
		}


		if (
			verification.InvalidatedAt
				is not null
		)
		{
			throw new ValidationException(
				"This OTP verification is no longer valid.");
		}


		if (
			verification.ConsumedAt
				is not null
		)
		{
			throw new ConflictException(
				"This OTP verification has already been used.");
		}


		if (!verification.IsVerified)
		{
			throw new ValidationException(
				"The mobile number has not been verified.");
		}


		if (
			DateTime.UtcNow >
				verification.ExpiresAt
		)
		{
			throw new ValidationException(
				"The OTP verification has expired.");
		}


		verification.ConsumedAt =
			DateTime.UtcNow;


		_otpVerificationRepository
			.Update(
				verification);

	}

	private static string GetPurposeText(OtpPurpose purpose)
	{
		return purpose switch
		{
			OtpPurpose.Registration =>
				"Registration",

			OtpPurpose.PasswordReset =>
				"Password Reset",

			OtpPurpose.Login =>
				"Login Verification",

			_ =>
				"Verification"
		};
	}
}
