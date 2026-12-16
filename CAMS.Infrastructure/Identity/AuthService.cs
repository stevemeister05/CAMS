using CAMS.Application.Common;
using CAMS.Application.Common.Exceptions;
using CAMS.Application.Common.Validation;
using CAMS.Application.OTP;
using CAMS.Application.OTP.DTOs;
using CAMS.Application.Registration;
using CAMS.Application.Settings;
using CAMS.Domain.Enums;
using CAMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace CAMS.Application.Authentication;

public sealed class AuthService : IAuthService
{
	private readonly UserManager<ApplicationUser> _userManager;
	private readonly SignInManager<ApplicationUser> _signInManager;
	private readonly IRegistrationRequestRepository _registrationRequestRepository;

	private readonly IOtpService _otpService;

	private readonly OtpSettings _otpSettings;

	private readonly IUnitOfWork _unitOfWork;

	public AuthService(
		UserManager<ApplicationUser> userManager,
		SignInManager<ApplicationUser> signInManager,
		IRegistrationRequestRepository registrationRequestRepository,
		IOtpService otpService,
		IOptions<OtpSettings> otpSettings,
		IUnitOfWork unitOfWork)
	{
		_userManager = userManager;
		_signInManager = signInManager;
		_registrationRequestRepository = registrationRequestRepository;
		_otpService = otpService;
		_otpSettings = otpSettings.Value;
		_unitOfWork = unitOfWork;
	}

	public async Task<LoginResult> LoginAsync(
		LoginRequest request,
		CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(request.UserName) ||
			string.IsNullOrWhiteSpace(request.Password))
		{
			return LoginResult.InvalidCredentials();
		}

		var user = await _userManager.FindByNameAsync(
			request.UserName);

		if (user is null)
		{
			var registrationRequest = await _registrationRequestRepository
				.GetByMobileNumberAsync(
					request.UserName,
					cancellationToken);

			if (registrationRequest != null)
			{
				if (registrationRequest.Status == RegistrationStatus.Pending)
				{
					return LoginResult.PendingApproval();
				}


				if (registrationRequest.Status == RegistrationStatus.Rejected)
				{
					return LoginResult.RegistrationRejected();
				}
			}

			return LoginResult.InvalidCredentials();
		}

		if (!user.IsActive)
		{
			return LoginResult.Deactivated();
		}

		var result = await _signInManager.PasswordSignInAsync(
			user,
			request.Password,
			request.RememberMe,
			lockoutOnFailure: true);

		if (result.Succeeded)
		{
			var roles = await _userManager.GetRolesAsync(
			user);

			return LoginResult.Success(
				mustChangePassword:
					user.MustChangePassword,
				roles: roles.AsReadOnly());
		}

		if (result.IsLockedOut)
			return LoginResult.LockedOut();

		if (result.IsNotAllowed)
			return LoginResult.NotAllowed();

		if (result.RequiresTwoFactor)
			return LoginResult.RequiresTwoFactor();

		return LoginResult.InvalidCredentials();
	}

	public async Task<LoginResult> GetSessionAsync(
		ClaimsPrincipal principal,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// Check the current stamp on every restore, rather than waiting for
		// Identity's periodic cookie validation interval.
		var user = await _signInManager.ValidateSecurityStampAsync(principal);
		LoginResult? rejection = null;
		if (user is null)
		{
			rejection = LoginResult.InvalidCredentials(
				"Your saved sign-in is no longer valid. Please sign in again.");
		}
		else if (!user.IsActive)
		{
			rejection = LoginResult.Deactivated();
		}
		else if (!await _signInManager.CanSignInAsync(user))
		{
			rejection = LoginResult.NotAllowed();
		}
		else if (_userManager.SupportsUserLockout &&
			await _userManager.IsLockedOutAsync(user))
		{
			rejection = LoginResult.LockedOut();
		}

		if (rejection is not null)
		{
			await _signInManager.SignOutAsync();
			return rejection;
		}

		var roles = await _userManager.GetRolesAsync(user!);
		return LoginResult.Success(
			mustChangePassword: user!.MustChangePassword,
			roles: roles.AsReadOnly());
	}

	public async Task LogoutAsync()
	{
		await _signInManager.SignOutAsync();
	}

	public async Task<RequestOtpResponse> RequestMemberPasswordResetOtpAsync(
		string mobileNumber,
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


		var user =
			await _userManager
				.FindByNameAsync(
					mobileNumber);


		/*
		 * Do not reveal whether a member account exists.
		 *
		 * Return a fake verification ID for unknown accounts
		 * so the public API behaves consistently.
		 */
		if (
			user is null ||
			user.MemberId is null
		)
		{
			return
				new RequestOtpResponse
				{
					VerificationId =
						Guid.NewGuid(),

					ExpiresAt =
						DateTime.UtcNow
							.AddMinutes(
								_otpSettings
									.ExpiryMinutes),

					ResendCooldownSeconds =
						_otpSettings
							.ResendCooldownSeconds
				};
		}


		return
			await _otpService
				.RequestAsync(
					mobileNumber,
					OtpPurpose.PasswordReset,
					cancellationToken);
	}

	public async Task VerifyMemberPasswordResetOtpAsync(
		VerifyOtpRequest request,
		CancellationToken cancellationToken = default)
	{
		try
		{
			await _otpService
				.VerifyAsync(
					request,
					OtpPurpose.PasswordReset,
					cancellationToken);
		}
		catch (NotFoundException)
		{
			/*
			 * Keep the response generic for fake/unknown
			 * verification IDs.
			 */
			throw new ValidationException(
				"Invalid or expired verification code.");
		}
	}

	public async Task ResetMemberPasswordAsync(
		ResetMemberPasswordRequest request,
		CancellationToken cancellationToken = default)
	{
		if (request is null)
		{
			throw new ValidationException(
				"Password reset information is required.");
		}


		if (string.IsNullOrWhiteSpace(
			request.MobileNumber))
		{
			throw new ValidationException(
				"Mobile number is required.");
		}


		if (
			request.VerificationId ==
				Guid.Empty
		)
		{
			throw new ValidationException(
				"OTP verification is required.");
		}


		if (string.IsNullOrWhiteSpace(
			request.NewPassword))
		{
			throw new ValidationException(
				"New password is required.");
		}


		var mobileNumber =
			request.MobileNumber.Trim();


		Validator.ThrowIfNotValidPhoneNumber(
			mobileNumber);


		var user =
			await _userManager
				.FindByNameAsync(
					mobileNumber);


		if (
			user is null ||
			user.MemberId is null
		)
		{
			throw new ValidationException(
				"Unable to reset the password using this verification.");
		}


		await using var transaction =
			await _unitOfWork
				.BeginTransactionAsync(
					cancellationToken);


		try
		{
			/*
			 * Validate that:
			 *
			 * - OTP was verified
			 * - OTP belongs to this mobile number
			 * - purpose is PasswordReset
			 * - OTP has not expired
			 * - OTP has not already been consumed
			 */
			await _otpService
				.ConsumeVerifiedAsync(
					request.VerificationId,
					mobileNumber,
					OtpPurpose.PasswordReset,
					cancellationToken);


			/*
			 * Generate the Identity reset token internally.
			 *
			 * This token never needs to be sent to the
			 * browser because OTP has already established
			 * possession of the member's mobile number.
			 */
			var resetToken =
				await _userManager
					.GeneratePasswordResetTokenAsync(
						user);


			var resetResult =
				await _userManager
					.ResetPasswordAsync(
						user,
						resetToken,
						request.NewPassword);


			if (!resetResult.Succeeded)
			{
				var errorMessage =
					string.Join(
						" ",
						resetResult.Errors
							.Select(
								x =>
									x.Description));


				throw new ValidationException(
					string.IsNullOrWhiteSpace(
						errorMessage)
						? "Unable to reset the password."
						: errorMessage);
			}


			/*
			 * The member deliberately selected a new
			 * password, so they no longer need to be
			 * forced through the initial password-change
			 * workflow.
			 */
			user.MustChangePassword =
				false;


			var updateResult =
				await _userManager
					.UpdateAsync(
						user);


			if (!updateResult.Succeeded)
			{
				var errorMessage =
					string.Join(
						" ",
						updateResult.Errors
							.Select(
								x =>
									x.Description));


				throw new ValidationException(
					string.IsNullOrWhiteSpace(
						errorMessage)
						? "Unable to update the member account."
						: errorMessage);
			}


			/*
			 * A legitimate password reset should clear
			 * previous failed-login lockout state.
			 */
			var failedCountResult =
				await _userManager
					.ResetAccessFailedCountAsync(
						user);


			if (!failedCountResult.Succeeded)
			{
				throw new InvalidOperationException(
					"Unable to reset the account's failed login count.");
			}


			var lockoutResult =
				await _userManager
					.SetLockoutEndDateAsync(
						user,
						null);


			if (!lockoutResult.Succeeded)
			{
				throw new InvalidOperationException(
					"Unable to clear the account lockout.");
			}


			/*
			 * Persist the consumed OTP.
			 *
			 * The Identity operations use the same scoped
			 * database context and participate in this
			 * transaction.
			 */
			await _unitOfWork
				.SaveChangesAsync(
					cancellationToken);


			await transaction
				.CommitAsync(
					cancellationToken);
		}
		catch
		{
			await transaction
				.RollbackAsync(
					cancellationToken);


			throw;
		}
	}
}
