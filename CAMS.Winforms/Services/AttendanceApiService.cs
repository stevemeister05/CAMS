using CAMS.Application.Attendance.DTOs;
using CAMS.Domain.Enums;
using CAMS.Winforms.Api;
using CAMS.Winforms.Fingerprint;
using System.Net;
using System.Text.Json;

namespace CAMS.Winforms.Services;

public sealed class AttendanceApiService
{
	private readonly CamsApiClient _apiClient;


	public AttendanceApiService(CamsApiClient apiClient)
	{
		ArgumentNullException.ThrowIfNull(apiClient);
		_apiClient = apiClient;
	}


	public async Task<AttendancePageResponse> GetByEventAsync(
		Guid eventId,
		CancellationToken cancellationToken = default)
	{
		ValidateId(eventId, nameof(eventId), "Event ID is required.");

		using var response = await _apiClient.GetAsync(
			$"/api/v1/attendance/event/{eventId}", cancellationToken);
		await EnsureSuccessAsync(response, "Unable to load event attendance.", cancellationToken);

		var result = await ReadResponseAsync<AttendancePageResponse>(
			response, "attendance", cancellationToken);

		if (result?.Event is null || result.Event.Id != eventId ||
			!Enum.IsDefined(result.QrAction) || result.Attendances is null ||
			result.Attendances.Any(item => item is null ||
				item.Id == Guid.Empty || item.MemberId == Guid.Empty || item.TimeIn == default))
		{
			throw InvalidResponse("attendance");
		}

		return result;
	}


	public async Task<IReadOnlyList<FingerprintReference>> GetFingerprintReferencesAsync(
		CancellationToken cancellationToken = default)
	{
		using var response = await _apiClient.GetAsync(
			"/api/v1/attendance/fingerprint/references", cancellationToken);
		await EnsureSuccessAsync(response, "Unable to load enrolled fingerprints.", cancellationToken);

		var result = await ReadResponseAsync<List<FingerprintReferenceResponse>>(
			response, "fingerprint reference", cancellationToken);

		if (result is null || result.Any(reference => reference is null ||
			reference.MemberId == Guid.Empty || reference.Template is null || reference.Template.Length == 0))
		{
			throw InvalidResponse("fingerprint reference");
		}

		// Keep every enrolled finger, including multiple templates for one member.
		return result.Select(reference => new FingerprintReference
		{
			MemberId = reference.MemberId,
			Template = reference.Template
		}).ToList();
	}


	public async Task<AttendanceResponse> RecordFingerprintAttendanceAsync(
		Guid eventId,
		Guid memberId,
		AttendanceAction action,
		CancellationToken cancellationToken = default)
	{
		ValidateId(eventId, nameof(eventId), "Event ID is required.");
		ValidateId(memberId, nameof(memberId), "Member ID is required.");
		if (!Enum.IsDefined(action))
		{
			throw new ArgumentOutOfRangeException(nameof(action), "Invalid attendance action.");
		}

		var request = new RecordFingerprintAttendanceRequest
		{
			EventId = eventId,
			MemberId = memberId,
			Action = action
		};

		using var response = await _apiClient.PostAsync(
			"/api/v1/attendance/fingerprint", request, cancellationToken);
		await EnsureSuccessAsync(response, "Unable to record fingerprint attendance.", cancellationToken);

		var result = await ReadResponseAsync<AttendanceResponse>(
			response, "fingerprint attendance", cancellationToken);

		if (result is null || result.Id == Guid.Empty || result.EventId != eventId ||
			result.MemberId != memberId || result.Action != action ||
			string.IsNullOrWhiteSpace(result.MemberName) || result.TimeIn == default ||
			!Enum.IsDefined(result.TimeInMethod) ||
			(action == AttendanceAction.TimeIn &&
				(result.TimeInMethod != AttendanceMethod.Fingerprint || result.TimeOut is not null)) ||
			(action == AttendanceAction.TimeOut &&
				(result.TimeOut is null || result.TimeOut == default(DateTime) ||
				result.TimeOutMethod != AttendanceMethod.Fingerprint)))
		{
			throw InvalidResponse("fingerprint attendance");
		}

		return result;
	}


	private async Task EnsureSuccessAsync(
		HttpResponseMessage response, string fallback, CancellationToken cancellationToken)
	{
		if (response.IsSuccessStatusCode)
		{
			return;
		}

		var message = response.StatusCode switch
		{
			HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
			HttpStatusCode.Forbidden => "Attendance requires an administrator or attendance staff account.",
			_ => await _apiClient.GetErrorMessageAsync(response,
				response.StatusCode == HttpStatusCode.TooManyRequests
					? "Too many attendance requests. Please wait a moment and try again."
					: fallback, cancellationToken)
		};

		throw new InvalidOperationException(message);
	}


	private async Task<T?> ReadResponseAsync<T>(
		HttpResponseMessage response, string description, CancellationToken cancellationToken)
	{
		try
		{
			return await _apiClient.ReadAsync<T>(response, cancellationToken);
		}
		catch (JsonException exception)
		{
			throw new InvalidOperationException(
				$"The CAMS server returned an invalid {description} response.", exception);
		}
	}


	private static InvalidOperationException InvalidResponse(string description) =>
		new($"The CAMS server returned an invalid {description} response.");


	private static void ValidateId(Guid id, string parameterName, string message)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException(message, parameterName);
		}
	}
}
