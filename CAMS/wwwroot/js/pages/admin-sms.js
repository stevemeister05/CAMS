(() => {

	"use strict";


	// =====================================================
	// ELEMENTS
	// =====================================================

	const refreshButton =
		document.getElementById(
			"refresh-sms-credits-button");


	if (!refreshButton) {
		return;
	}


	const loading =
		document.getElementById(
			"sms-credits-loading");


	const error =
		document.getElementById(
			"sms-credits-error");


	const content =
		document.getElementById(
			"sms-credits-content");


	const creditBalance =
		document.getElementById(
			"sms-credit-balance");


	const accountStatus =
		document.getElementById(
			"sms-account-status");


	const lastUpdated =
		document.getElementById(
			"sms-last-updated");


	// =====================================================
	// INITIAL LOAD
	// =====================================================

	loadSmsCredits();


	// =====================================================
	// REFRESH
	// =====================================================

	refreshButton.addEventListener(
		"click",
		async () => {

			await loadSmsCredits();
		});


	// =====================================================
	// LOAD SMS CREDITS
	// =====================================================

	async function loadSmsCredits() {

		setLoading(
			true);


		clearError();


		try {

			const response =
				await camsApi.get(
					"/api/v1/sms/credits");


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
						"Unable to retrieve SMS credits.");


				showError(
					message);


				return;
			}


			if (!result?.data) {

				showError(
					"The server returned an invalid SMS account response.");


				return;
			}


			updateAccount(
				result.data);
		}
		catch (exception) {

			console.error(
				"Unable to retrieve SMS credits:",
				exception);


			showError(
				"Unable to retrieve SMS credits. Please try again.");
		}
		finally {

			setLoading(
				false);
		}
	}


	// =====================================================
	// UPDATE ACCOUNT
	// =====================================================

	function updateAccount(
		account) {

		creditBalance.textContent =
			Number(
				account.creditBalance ?? 0)
				.toLocaleString();


		const status =
			account.status ??
			"Unknown";


		accountStatus.textContent =
			status;


		updateStatusBadge(
			status);


		lastUpdated.textContent =
			new Date()
				.toLocaleString();


		content.classList.remove(
			"d-none");
	}


	// =====================================================
	// STATUS BADGE
	// =====================================================

	function updateStatusBadge(
		status) {

		accountStatus.className =
			"badge fs-base";


		if (
			status.toLowerCase() ===
			"active"
		) {

			accountStatus.classList.add(
				"bg-success-subtle",
				"text-success");


			return;
		}


		accountStatus.classList.add(
			"bg-danger-subtle",
			"text-danger");
	}


	// =====================================================
	// LOADING
	// =====================================================

	function setLoading(
		isLoading) {

		refreshButton.disabled =
			isLoading;


		if (isLoading) {

			loading.classList.remove(
				"d-none");


			if (
				!content.classList.contains(
					"d-none")
			) {

				loading.classList.add(
					"d-none");
			}


			return;
		}


		loading.classList.add(
			"d-none");
	}


	// =====================================================
	// ERROR
	// =====================================================

	function showError(
		message) {

		error.textContent =
			message;


		error.classList.remove(
			"d-none");
	}


	function clearError() {

		error.textContent =
			"";


		error.classList.add(
			"d-none");
	}

})();