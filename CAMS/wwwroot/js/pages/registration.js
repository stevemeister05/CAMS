(() => {

	"use strict";


	const form =
		document.getElementById(
			"registration-form");


	if (!form) {
		return;
	}


	const firstName =
		document.getElementById(
			"first-name");


	const middleName =
		document.getElementById(
			"middle-name");


	const lastName =
		document.getElementById(
			"last-name");


	const mobileNumber =
		document.getElementById(
			"mobile-number");


	const birthDate =
		document.getElementById(
			"birth-date");


	const gender =
		document.getElementById(
			"gender");


	const username =
		document.getElementById(
			"username");


	const password =
		document.getElementById(
			"password");


	const registerButton =
		document.getElementById(
			"register-button");


	const otpModalElement =
		document.getElementById(
			"otp-modal");


	const otpForm =
		document.getElementById(
			"otp-form");


	const otpCode =
		document.getElementById(
			"otp-code");


	const otpMobileNumber =
		document.getElementById(
			"otp-mobile-number");


	const verifyOtpButton =
		document.getElementById(
			"verify-otp-button");


	const requireOtp =
		form.dataset.requireOtp ===
		"true";


	const requireAdminApproval =
		form.dataset.requireAdminApproval ===
		"true";


	const otpModal =
		otpModalElement
			? new bootstrap.Modal(
				otpModalElement)
			: null;
	
	const resendOtpButton =
		document.getElementById(
			"resend-otp-button");


	const otpResendText =
		document.getElementById(
			"otp-resend-text");

	let pendingRegistrationRequest =
		null;

	let otpVerificationId =
		null;

	let otpMobileForVerification =
		null;

	let resendTimer =
		null;
	

	// =====================================================
	// SETUP
	// =====================================================

	camsForm.makeNumeric(
		mobileNumber,
		11);


	camsForm.sync(
		mobileNumber,
		username);


	if (otpCode) {

		camsForm.makeNumeric(
			otpCode,
			6);
	}


	// =====================================================
	// REGISTRATION SUBMIT
	// =====================================================

	form.addEventListener(
		"submit",
		async event => {

			event.preventDefault();


			camsUi.clearAlert(
				"registration-alert");


			if (
				!camsForm.validate(
					form)
			) {
				return;
			}


			if (
				!camsUtils
					.isPhilippineMobileNumber(
						mobileNumber.value)
			) {

				camsUi.showError(
					form.parentElement,
					"Please enter a valid mobile number in the format 09xxxxxxxxx.",
					"registration-alert");


				mobileNumber.focus();


				return;
			}


			let confirmationMessage;


			if (requireOtp) {

				confirmationMessage =
					"Your mobile number will be verified before registration. " +
					"Do you want to continue?";
			}
			else if (requireAdminApproval) {

				confirmationMessage =
					"You are about to submit a member registration request. " +
					"Are you sure you want to proceed?";
			}
			else {

				confirmationMessage =
					"You are about to create your member account. " +
					"Are you sure you want to proceed?";
			}


			const confirm =
				await camsUi.confirm(
					confirmationMessage);


			if (!confirm) {
				return;
			}


			const request =
				buildRegistrationRequest();


			if (requireOtp) {

				pendingRegistrationRequest =
					request;


				if (
					otpVerificationId &&
					otpMobileForVerification ===
					request.mobileNumber
				) {

					otpModal?.show();


					setTimeout(
						() => {

							otpCode?.focus();

						},
						300);


					return;
				}


				await requestOtp(
					request.mobileNumber);


				return;
			}


			await register(
				request);
		});


	// =====================================================
	// OTP SUBMIT
	// =====================================================
	if (resendOtpButton) {

		resendOtpButton.addEventListener(
			"click",
			async () => {

				if (
					!pendingRegistrationRequest ||
					!pendingRegistrationRequest.mobileNumber
				) {
					return;
				}


				await requestOtp(
					pendingRegistrationRequest.mobileNumber,
					true);
			});
	}

	if (otpForm) {

		otpForm.addEventListener(
			"submit",
			async event => {

				event.preventDefault();


				camsUi.clearAlert(
					"otp-alert");


				if (
					!otpCode ||
					!/^\d{6}$/.test(
						otpCode.value)
				) {

					camsUi.showError(
						otpForm,
						"Please enter the 6-digit verification code.",
						"otp-alert");


					otpCode?.focus();


					return;
				}


				if (
					!otpVerificationId ||
					!pendingRegistrationRequest
				) {

					camsUi.showError(
						otpForm,
						"The OTP verification request is no longer valid. Please try again.",
						"otp-alert");


					return;
				}


				await verifyOtp();
			});
	}
	
	mobileNumber.addEventListener(
		"input",
		() => {

			if (
				otpMobileForVerification &&
				mobileNumber.value !==
				otpMobileForVerification
			) {

				otpVerificationId =
					null;


				otpMobileForVerification =
					null;


				stopResendCooldown();
			}
		});


	// =====================================================
	// BUILD REGISTRATION REQUEST
	// =====================================================

	function buildRegistrationRequest() {

		return {
			firstName:
				firstName.value.trim(),

			middleName:
				camsUtils.toNullableString(
					middleName.value),

			lastName:
				lastName.value.trim(),

			mobileNumber:
				mobileNumber.value,

			password:
				password.value,

			birthDate:
				camsUtils.toNullableString(
					birthDate.value),

			gender:
				camsUtils.toNullableString(
					gender.value),

			otpVerificationId:
				null
		};
	}


	// =====================================================
	// REQUEST OTP
	// =====================================================

	async function requestOtp(
		number,
		isResend = false) {

		if (isResend) {

			resendOtpButton.disabled =
				true;


			resendOtpButton.textContent =
				"Sending...";
		}
		else {

			camsUi.setButtonLoading(
				registerButton,
				true,
				"Sending OTP...");
		}


		try {

			const response =
				await camsApi.post(
					"/api/v1/registration/otp/request",
					{
						mobileNumber:
							number
					},
					{
						handleAuthErrors:
							false
					});


			if (!response) {
				return;
			}


			const result =
				await camsApi.readJson(
					response);


			if (!response.ok) {

				const message =
					camsApi.getErrorMessage(
						result,
						response.status,
						"Unable to send the verification code.");


				if (isResend) {

					camsUi.showError(
						otpForm,
						message,
						"otp-alert");
				}
				else {

					camsUi.showError(
						form.parentElement,
						message,
						"registration-alert");
				}


				return;
			}


			if (
				!result ||
				!result.data ||
				!result.data.verificationId
			) {

				const message =
					"The server returned an invalid OTP response.";


				if (isResend) {

					camsUi.showError(
						otpForm,
						message,
						"otp-alert");
				}
				else {

					camsUi.showError(
						form.parentElement,
						message,
						"registration-alert");
				}


				return;
			}


			otpVerificationId =
				result.data.verificationId;


			otpMobileForVerification =
				number;


			if (otpMobileNumber) {

				otpMobileNumber.textContent =
					maskMobileNumber(
						number);
			}


			if (otpCode) {

				otpCode.value =
					"";
			}


			startResendCooldown(
				result.data.resendCooldownSeconds);


			if (!isResend) {

				otpModal?.show();
			}


			setTimeout(
				() => {

					otpCode?.focus();

				},
				300);
		}
		catch (error) {

			console.error(
				"Unexpected OTP request error:",
				error);


			if (isResend) {

				camsUi.showError(
					otpForm,
					"Unable to resend the verification code. Please try again.",
					"otp-alert");
			}
			else {

				camsUi.showError(
					form.parentElement,
					"Unable to send the verification code. Please try again.",
					"registration-alert");
			}
		}
		finally {

			if (!isResend) {

				camsUi.setButtonLoading(
					registerButton,
					false);
			}
		}
	}


	// =====================================================
	// VERIFY OTP
	// =====================================================

	async function verifyOtp() {

		camsUi.setButtonLoading(
			verifyOtpButton,
			true,
			"Verifying...");


		try {

			const response =
				await camsApi.post(
					"/api/v1/registration/otp/verify",
					{
						verificationId:
							otpVerificationId,

						otpCode:
							otpCode.value
					},
					{
						handleAuthErrors:
							false
					});


			if (!response) {
				return;
			}


			const result =
				await camsApi.readJson(
					response);


			if (!response.ok) {

				const message =
					camsApi.getErrorMessage(
						result,
						response.status,
						"Unable to verify the code.");


				camsUi.showError(
					otpForm,
					message,
					"otp-alert");


				otpCode.focus();


				otpCode.select();


				return;
			}


			pendingRegistrationRequest
				.otpVerificationId =
				otpVerificationId;


			otpModal?.hide();


			await register(
				pendingRegistrationRequest);
		}
		catch (error) {

			console.error(
				"Unexpected OTP verification error:",
				error);


			camsUi.showError(
				otpForm,
				"Unable to verify the code. Please try again.",
				"otp-alert");
		}
		finally {

			camsUi.setButtonLoading(
				verifyOtpButton,
				false);
		}
	}


	// =====================================================
	// REGISTER
	// =====================================================

	async function register(
		request) {

		camsUi.setButtonLoading(
			registerButton,
			true,
			"Registering...");


		try {

			const response =
				await camsApi.post(
					"/api/v1/registration",
					request,
					{
						handleAuthErrors:
							false
					});


			if (!response) {
				return;
			}


			const result =
				await camsApi.readJson(
					response);


			if (!response.ok) {

				const message =
					camsApi.getErrorMessage(
						result,
						response.status,
						"Unable to submit your registration.");


				console.log(
					"Registration API error:",
					{
						status:
							response.status,

						result:
							result,

						message:
							message
					});


				camsUi.showError(
					form.parentElement,
					message,
					"registration-alert");


				return;
			}


			let successMessage;


			if (requireAdminApproval) {

				successMessage =
					"Your registration has been submitted and is awaiting administrator approval.";
			}
			else {

				successMessage =
					"Your registration has been completed. You may now sign in.";
			}


			await camsUi.showSuccessBox(
				successMessage,
				{
					title:
						"Registration Complete",

					buttonText:
						"Continue"
				});


			window.location.href =
				"/auth/login";
		}
		catch (error) {

			console.error(
				"Unexpected registration error:",
				error);


			camsUi.showError(
				form.parentElement,
				"Unable to submit your registration. Please try again.",
				"registration-alert");
		}
		finally {

			camsUi.setButtonLoading(
				registerButton,
				false);
		}
	}


	// =====================================================
	// HELPERS
	// =====================================================

	function maskMobileNumber(
		number) {

		if (
			!number ||
			number.length < 8
		) {
			return number;
		}


		return (
			number.substring(
				0,
				4) +
			"••••" +
			number.substring(
				number.length - 3)
		);
	}

	function startResendCooldown(
		seconds) {

		stopResendCooldown();


		let remainingSeconds =
			Number(
				seconds);


		if (
			!Number.isFinite(
				remainingSeconds) ||
			remainingSeconds < 0
		) {

			remainingSeconds =
				60;
		}


		updateResendButton(
			remainingSeconds);


		resendTimer =
			window.setInterval(
				() => {

					remainingSeconds--;


					if (
						remainingSeconds <= 0
					) {

						stopResendCooldown();


						updateResendButton(
							0);


						return;
					}


					updateResendButton(
						remainingSeconds);

				},
				1000);
	}

	function stopResendCooldown() {

		if (resendTimer) {

			window.clearInterval(
				resendTimer);


			resendTimer =
				null;
		}
	}

	function updateResendButton(
		remainingSeconds) {

		if (!resendOtpButton) {
			return;
		}


		if (
			remainingSeconds > 0
		) {

			resendOtpButton.disabled =
				true;


			resendOtpButton.textContent =
				`Resend code (${remainingSeconds}s)`;


			return;
		}


		resendOtpButton.disabled =
			false;


		resendOtpButton.textContent =
			"Resend code";
	}

})();