(() => {

	"use strict";


	// =====================================================
	// ELEMENTS
	// =====================================================

	const mobileStep =
		document.getElementById(
			"mobile-step");


	if (!mobileStep) {
		return;
	}


	const otpStep =
		document.getElementById(
			"otp-step");


	const passwordStep =
		document.getElementById(
			"password-step");


	const description =
		document.getElementById(
			"forgot-password-description");


	const errorAlert =
		document.getElementById(
			"forgot-password-error");


	const infoAlert =
		document.getElementById(
			"forgot-password-info");


	const mobileNumber =
		document.getElementById(
			"mobile-number");


	const otpCode =
		document.getElementById(
			"otp-code");


	const otpMobileDisplay =
		document.getElementById(
			"otp-mobile-display");


	const newPassword =
		document.getElementById(
			"new-password");


	const confirmPassword =
		document.getElementById(
			"confirm-password");


	const confirmPasswordError =
		document.getElementById(
			"confirm-password-error");


	// =====================================================
	// BUTTONS
	// =====================================================

	const sendOtpButton =
		document.getElementById(
			"send-otp-button");


	const sendOtpButtonText =
		document.getElementById(
			"send-otp-button-text");


	const sendOtpSpinner =
		document.getElementById(
			"send-otp-spinner");


	const verifyOtpButton =
		document.getElementById(
			"verify-otp-button");


	const verifyOtpButtonText =
		document.getElementById(
			"verify-otp-button-text");


	const verifyOtpSpinner =
		document.getElementById(
			"verify-otp-spinner");


	const resendOtpButton =
		document.getElementById(
			"resend-otp-button");


	const changeMobileButton =
		document.getElementById(
			"change-mobile-button");


	const resetPasswordButton =
		document.getElementById(
			"reset-password-button");


	const resetPasswordButtonText =
		document.getElementById(
			"reset-password-button-text");


	const resetPasswordSpinner =
		document.getElementById(
			"reset-password-spinner");


	// =====================================================
	// STATE
	// =====================================================

	let verificationId =
		null;


	let verificationMobileNumber =
		null;


	let resendTimer =
		null;


	let isOtpVerified =
		false;


	// =====================================================
	// SETUP
	// =====================================================

	camsForm.makeNumeric(
		mobileNumber,
		11);


	camsForm.makeNumeric(
		otpCode,
		6);


	setupPasswordToggles();


	// =====================================================
	// SEND OTP
	// =====================================================

	sendOtpButton.addEventListener(
		"click",
		async () => {

			await requestOtp(
				false);
		});


	// =====================================================
	// RESEND OTP
	// =====================================================

	resendOtpButton.addEventListener(
		"click",
		async () => {

			await requestOtp(
				true);
		});


	// =====================================================
	// VERIFY OTP
	// =====================================================

	verifyOtpButton.addEventListener(
		"click",
		async () => {

			await verifyOtp();
		});


	// =====================================================
	// CHANGE MOBILE NUMBER
	// =====================================================

	changeMobileButton.addEventListener(
		"click",
		() => {

			resetOtpState();


			hideStep(
				otpStep);


			hideStep(
				passwordStep);


			showStep(
				mobileStep);


			description.textContent =
				"Enter your registered mobile number " +
				"to reset your password.";


			mobileNumber.disabled =
				false;


			mobileNumber.focus();
		});


	// =====================================================
	// RESET PASSWORD
	// =====================================================

	resetPasswordButton.addEventListener(
		"click",
		async () => {

			await resetPassword();
		});


	// =====================================================
	// ENTER KEY SUPPORT
	// =====================================================

	mobileNumber.addEventListener(
		"keydown",
		async event => {

			if (
				event.key !==
				"Enter"
			) {
				return;
			}


			event.preventDefault();


			await requestOtp(
				false);
		});


	otpCode.addEventListener(
		"keydown",
		async event => {

			if (
				event.key !==
				"Enter"
			) {
				return;
			}


			event.preventDefault();


			await verifyOtp();
		});


	confirmPassword.addEventListener(
		"keydown",
		async event => {

			if (
				event.key !==
				"Enter"
			) {
				return;
			}


			event.preventDefault();


			await resetPassword();
		});


	// =====================================================
	// MOBILE INPUT
	// =====================================================

	mobileNumber.addEventListener(
		"input",
		() => {

			clearMessages();


			mobileNumber.classList.remove(
				"is-invalid");
		});


	// =====================================================
	// OTP INPUT
	// =====================================================

	otpCode.addEventListener(
		"input",
		() => {

			clearError();


			otpCode.classList.remove(
				"is-invalid");
		});


	// =====================================================
	// PASSWORD INPUT
	// =====================================================

	newPassword.addEventListener(
		"input",
		() => {

			clearError();


			newPassword.classList.remove(
				"is-invalid");


			confirmPassword.classList.remove(
				"is-invalid");
		});


	confirmPassword.addEventListener(
		"input",
		() => {

			clearError();


			confirmPassword.classList.remove(
				"is-invalid");
		});


	// =====================================================
	// REQUEST OTP
	// =====================================================

	async function requestOtp(
		isResend) {

		clearMessages();


		const number =
			isResend
				? verificationMobileNumber
				: mobileNumber.value.trim();


		if (
			!number ||
			!camsUtils
				.isPhilippineMobileNumber(
					number)
		) {

			mobileNumber.classList.add(
				"is-invalid");


			showError(
				"Please enter a valid mobile number " +
				"in the format 09xxxxxxxxx.");


			mobileNumber.focus();


			return;
		}


		if (isResend) {

			if (!verificationMobileNumber) {
				return;
			}


			setResendLoading(
				true);
		}
		else {

			setSendOtpLoading(
				true);
		}


		try {

			const response =
				await camsApi.post(
					"/api/v1/auth/forgot-password/otp/request",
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


				showError(
					message);


				return;
			}


			if (
				!result ||
				!result.data ||
				!result.data.verificationId
			) {

				showError(
					"Unable to start mobile number verification. " +
					"Please try again.");


				return;
			}


			verificationId =
				result.data.verificationId;


			verificationMobileNumber =
				number;


			isOtpVerified =
				false;


			otpCode.value =
				"";


			otpCode.classList.remove(
				"is-invalid");


			otpMobileDisplay.textContent =
				maskMobileNumber(
					number);


			mobileNumber.disabled =
				true;


			startResendCooldown(
				result.data.resendCooldownSeconds);


			hideStep(
				mobileStep);


			hideStep(
				passwordStep);


			showStep(
				otpStep);


			description.textContent =
				"Enter the verification code sent " +
				"to your registered mobile number.";


			if (isResend) {

				showInfo(
					"A new verification code has been sent.");
			}


			window.setTimeout(
				() => {

					otpCode.focus();

				},
				200);
		}
		catch (error) {

			console.error(
				"Unexpected password reset OTP request error:",
				error);


			showError(
				isResend
					? "Unable to resend the verification code. Please try again."
					: "Unable to send the verification code. Please try again.");
		}
		finally {

			if (isResend) {

				setResendLoading(
					false);
			}
			else {

				setSendOtpLoading(
					false);
			}
		}
	}


	// =====================================================
	// VERIFY OTP
	// =====================================================

	async function verifyOtp() {

		clearMessages();


		if (
			!verificationId ||
			!verificationMobileNumber
		) {

			showError(
				"The verification request is no longer valid. " +
				"Please request another code.");


			return;
		}


		const code =
			otpCode.value.trim();


		if (
			!/^\d{6}$/.test(
				code)
		) {

			otpCode.classList.add(
				"is-invalid");


			showError(
				"Please enter the 6-digit verification code.");


			otpCode.focus();


			return;
		}


		setVerifyOtpLoading(
			true);


		try {

			const response =
				await camsApi.post(
					"/api/v1/auth/forgot-password/otp/verify",
					{
						verificationId:
							verificationId,

						otpCode:
							code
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


				otpCode.classList.add(
					"is-invalid");


				showError(
					message);


				otpCode.focus();


				otpCode.select();


				return;
			}


			isOtpVerified =
				true;


			stopResendCooldown();


			clearMessages();


			hideStep(
				otpStep);


			showStep(
				passwordStep);


			description.textContent =
				"Create a new secure password " +
				"for your account.";


			window.setTimeout(
				() => {

					newPassword.focus();

				},
				200);
		}
		catch (error) {

			console.error(
				"Unexpected password reset OTP verification error:",
				error);


			showError(
				"Unable to verify the code. Please try again.");
		}
		finally {

			setVerifyOtpLoading(
				false);
		}
	}


	// =====================================================
	// RESET PASSWORD
	// =====================================================

	async function resetPassword() {

		clearMessages();


		newPassword.classList.remove(
			"is-invalid");


		confirmPassword.classList.remove(
			"is-invalid");


		if (
			!isOtpVerified ||
			!verificationId ||
			!verificationMobileNumber
		) {

			showError(
				"Your mobile number must be verified " +
				"before resetting your password.");


			return;
		}


		const password =
			newPassword.value;


		const confirmedPassword =
			confirmPassword.value;


		if (
			!password ||
			password.length < 8
		) {

			newPassword.classList.add(
				"is-invalid");


			showError(
				"Your new password must contain at least 8 characters.");


			newPassword.focus();


			return;
		}


		if (!confirmedPassword) {

			confirmPasswordError.textContent =
				"Please confirm your new password.";


			confirmPassword.classList.add(
				"is-invalid");


			confirmPassword.focus();


			return;
		}


		if (
			password !==
			confirmedPassword
		) {

			confirmPasswordError.textContent =
				"The passwords do not match.";


			confirmPassword.classList.add(
				"is-invalid");


			showError(
				"The passwords do not match.");


			confirmPassword.focus();


			return;
		}


		setResetPasswordLoading(
			true);


		try {

			const response =
				await camsApi.post(
					"/api/v1/auth/forgot-password/reset",
					{
						mobileNumber:
							verificationMobileNumber,

						verificationId:
							verificationId,

						newPassword:
							password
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
						"Unable to reset your password.");


				showError(
					message);


				return;
			}


			await camsUi.showSuccessBox(
				"Your password has been changed successfully. " +
				"You may now sign in using your new password.",
				{
					title:
						"Password Reset Complete",

					buttonText:
						"Continue"
				});


			window.location.href =
				"/auth/login";
		}
		catch (error) {

			console.error(
				"Unexpected password reset error:",
				error);


			showError(
				"Unable to reset your password. Please try again.");
		}
		finally {

			setResetPasswordLoading(
				false);
		}
	}


	// =====================================================
	// RESEND COOLDOWN
	// =====================================================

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

		if (!resendTimer) {
			return;
		}


		window.clearInterval(
			resendTimer);


		resendTimer =
			null;
	}


	function updateResendButton(
		remainingSeconds) {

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


	// =====================================================
	// RESET OTP STATE
	// =====================================================

	function resetOtpState() {

		stopResendCooldown();


		verificationId =
			null;


		verificationMobileNumber =
			null;


		isOtpVerified =
			false;


		otpCode.value =
			"";


		newPassword.value =
			"";


		confirmPassword.value =
			"";


		otpCode.classList.remove(
			"is-invalid");


		newPassword.classList.remove(
			"is-invalid");


		confirmPassword.classList.remove(
			"is-invalid");


		resendOtpButton.disabled =
			true;


		resendOtpButton.textContent =
			"Resend code";


		clearMessages();
	}


	// =====================================================
	// PASSWORD TOGGLE
	// =====================================================

	function setupPasswordToggles() {

		const buttons =
			document.querySelectorAll(
				"[data-password-toggle]");


		buttons.forEach(
			button => {

				button.addEventListener(
					"click",
					() => {

						const inputId =
							button.getAttribute(
								"data-password-toggle");


						if (!inputId) {
							return;
						}


						const input =
							document.getElementById(
								inputId);


						if (!input) {
							return;
						}


						const icon =
							button.querySelector(
								"i");


						const showPassword =
							input.type ===
							"password";


						input.type =
							showPassword
								? "text"
								: "password";


						if (icon) {

							icon.classList.toggle(
								"ri-eye-fill",
								!showPassword);


							icon.classList.toggle(
								"ri-eye-off-fill",
								showPassword);
						}


						button.setAttribute(
							"aria-label",
							showPassword
								? "Hide password"
								: "Show password");
					});
			});
	}


	// =====================================================
	// BUTTON LOADING
	// =====================================================

	function setSendOtpLoading(
		loading) {

		sendOtpButton.disabled =
			loading;


		sendOtpButtonText.textContent =
			loading
				? "Sending..."
				: "Send Verification Code";


		sendOtpSpinner.classList.toggle(
			"d-none",
			!loading);
	}


	function setVerifyOtpLoading(
		loading) {

		verifyOtpButton.disabled =
			loading;


		verifyOtpButtonText.textContent =
			loading
				? "Verifying..."
				: "Verify Code";


		verifyOtpSpinner.classList.toggle(
			"d-none",
			!loading);


		changeMobileButton.disabled =
			loading;
	}


	function setResetPasswordLoading(
		loading) {

		resetPasswordButton.disabled =
			loading;


		resetPasswordButtonText.textContent =
			loading
				? "Resetting..."
				: "Reset Password";


		resetPasswordSpinner.classList.toggle(
			"d-none",
			!loading);
	}


	function setResendLoading(
		loading) {

		resendOtpButton.disabled =
			loading;


		if (loading) {

			resendOtpButton.textContent =
				"Sending...";
		}
	}


	// =====================================================
	// STEPS
	// =====================================================

	function showStep(
		element) {

		element.classList.remove(
			"d-none");
	}


	function hideStep(
		element) {

		element.classList.add(
			"d-none");
	}


	// =====================================================
	// ALERTS
	// =====================================================

	function showError(
		message) {

		infoAlert.classList.add(
			"d-none");


		infoAlert.textContent =
			"";


		errorAlert.textContent =
			message;


		errorAlert.classList.remove(
			"d-none");
	}


	function showInfo(
		message) {

		errorAlert.classList.add(
			"d-none");


		errorAlert.textContent =
			"";


		infoAlert.textContent =
			message;


		infoAlert.classList.remove(
			"d-none");
	}


	function clearError() {

		errorAlert.classList.add(
			"d-none");


		errorAlert.textContent =
			"";
	}


	function clearMessages() {

		errorAlert.classList.add(
			"d-none");


		errorAlert.textContent =
			"";


		infoAlert.classList.add(
			"d-none");


		infoAlert.textContent =
			"";
	}


	// =====================================================
	// MOBILE NUMBER MASK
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

})();