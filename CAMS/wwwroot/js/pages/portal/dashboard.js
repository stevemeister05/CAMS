(() => {
	"use strict";

	const page = document.getElementById("portal-dashboard-page");
	if (!page) {
		return;
	}

	const section = document.getElementById("portal-attendance-rates");
	const content = document.getElementById("attendance-rates-content");
	const loading = document.getElementById("attendance-rates-loading");
	const alertContainer = document.getElementById("attendance-rates-alert");
	const refreshButton = document.getElementById("refresh-attendance-rates-button");
	const numberFormat = new Intl.NumberFormat("en-PH", { maximumFractionDigits: 1 });
	const eventTypes = ["SundayMass", "MisaDeGallo", "SpecialEvent"];

	refreshButton.addEventListener("click", loadAttendanceRates);
	loadAttendanceRates();

	async function loadAttendanceRates() {
		camsUi.clearAlert("attendance-rates-alert-message");
		section.setAttribute("aria-busy", "true");
		content.classList.add("d-none");
		loading.classList.remove("d-none");
		camsUi.setButtonLoading(refreshButton, true, "Refreshing...");

		try {
			const response = await camsApi.get("/api/v1/portal/attendance-rates");
			if (!response) {
				return;
			}

			const payload = await camsApi.readJson(response);
			if (!response.ok || !payload?.data) {
				throw new Error(camsApi.getErrorMessage(
					payload, response.status, "Unable to load attendance rates."));
			}

			const data = payload.data;
			renderRate("overall", data.overall);
			eventTypes.forEach((eventType, index) => {
				const rate = data.byEventType.find(item =>
					item.eventType === eventType || item.eventType === index + 1);
				renderRate(eventType, rate);
			});
			content.classList.remove("d-none");
		}
		catch (error) {
			console.error("Unable to load attendance rates.", error);
			camsUi.showError(alertContainer,
				error.message ?? "Unable to load attendance rates.",
				"attendance-rates-alert-message");
		}
		finally {
			loading.classList.add("d-none");
			section.setAttribute("aria-busy", "false");
			camsUi.setButtonLoading(refreshButton, false);
		}
	}

	function renderRate(key, data) {
		const card = page.querySelector(`[data-attendance-rate="${key}"]`);
		const rate = data.attendanceRate;
		const rateText = `${numberFormat.format(rate)}%`;
		const completed = data.completedEventCount;
		const attended = data.attendedEventCount;

		card.querySelector("[data-rate-value]").textContent = rateText;
		card.querySelector("[data-rate-count]").textContent = completed === 0
			? "No completed events yet."
			: `${numberFormat.format(attended)} of ${numberFormat.format(completed)} completed events attended`;
		card.querySelector("[data-rate-progress]").style.width = `${rate}%`;
		card.querySelector("[role=progressbar]").setAttribute("aria-valuenow", String(rate));
	}
})();
