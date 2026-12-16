using CAMS.Application.Member.DTOs;
using CAMS.Winforms.Api;
using CAMS.Application.Common.Pagination;
using System.Net;

namespace CAMS.Winforms.Services;

public sealed class MemberApiService
{
	private readonly CamsApiClient
		_apiClient;


	public MemberApiService(
		CamsApiClient apiClient)
	{
		_apiClient =
			apiClient;
	}


	public async Task<PagedResult<MemberResponse>> SearchAsync(
		string? search,
		int page = 1,
		int pageSize = 20,
		CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

		var endpoint =
			$"/api/v1/member?page={page}&pageSize={pageSize}" +
			"&sortBy[0].name=LastName&sortBy[1].name=FirstName&sortBy[2].name=Id";

		if (!string.IsNullOrWhiteSpace(search))
		{
			endpoint += "&filter.search=" + Uri.EscapeDataString(search.Trim());
		}

		using var response = await _apiClient.GetAsync(endpoint, cancellationToken);
		await EnsureSuccessAsync(response, "Unable to load members.", cancellationToken);

		var result = await _apiClient.ReadAsync<ApiResult<PagedResult<MemberResponse>>>(
			response, cancellationToken);

		if (result is not { Success: true, Data: not null } || result.Data.Items is null)
		{
			throw new InvalidOperationException(
				"The CAMS server returned an invalid member search response.");
		}

		return result.Data;
	}

	public async Task<MemberFingerprintResponse>
		EnrollFingerprintAsync(
			Guid memberId,
			byte[] template,
			string? fingerLabel,
			CancellationToken cancellationToken = default)
	{
		if (memberId == Guid.Empty)
		{
			throw new ArgumentException(
				"Member ID is required.",
				nameof(memberId));
		}


		ArgumentNullException.ThrowIfNull(
			template);


		if (template.Length == 0)
		{
			throw new ArgumentException(
				"Fingerprint template is required.",
				nameof(template));
		}


		var request =
			new EnrollFingerprintRequest
			{
				Template =
					template,

				FingerLabel =
					string.IsNullOrWhiteSpace(
						fingerLabel)
						? null
						: fingerLabel.Trim()
			};


		using var response =
			await _apiClient
				.PostAsync(
					$"/api/v1/member/{memberId}/fingerprint",
					request,
					cancellationToken);


		await EnsureSuccessAsync(
			response, "Unable to enroll fingerprint.", cancellationToken);


		var result =
			await _apiClient
				.ReadAsync<ApiResult<MemberFingerprintResponse>>(
						response,
						cancellationToken);


		if (
			result is not { Success: true, Data: not null }
		)
		{
			throw new InvalidOperationException(
				"The CAMS server returned an invalid " +
				"fingerprint enrollment response.");
		}


		return result.Data;
	}

	private async Task EnsureSuccessAsync(
		HttpResponseMessage response,
		string fallback,
		CancellationToken cancellationToken)
	{
		if (response.IsSuccessStatusCode)
		{
			return;
		}

		var message = response.StatusCode switch
		{
			HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
			HttpStatusCode.Forbidden => "Fingerprint registration requires an administrator account.",
			_ => await _apiClient.GetErrorMessageAsync(response, fallback, cancellationToken)
		};

		throw new InvalidOperationException(message);
	}
}
