using CAMS.Application.Common.Pagination;
using CAMS.Application.Event.DTOs;
using CAMS.Winforms.Api;
using System.Net;
using System.Text.Json;

namespace CAMS.Winforms.Services;

public sealed class EventApiService
{
	private readonly CamsApiClient _apiClient;


	public EventApiService(CamsApiClient apiClient)
	{
		ArgumentNullException.ThrowIfNull(apiClient);
		_apiClient = apiClient;
	}


	public async Task<IReadOnlyList<EventResponse>> GetEventsAsync(
		CancellationToken cancellationToken = default)
	{
		var events = new List<EventResponse>();
		var seenIds = new HashSet<Guid>();
		var page = 1;

		while (true)
		{
			using var response = await _apiClient.GetAsync(
				$"/api/v1/events?page={page}&pageSize=100" +
				"&sortBy[0].name=EventDate&sortBy[1].name=StartTime&sortBy[2].name=Id",
				cancellationToken);

			if (!response.IsSuccessStatusCode)
			{
				var message = response.StatusCode switch
				{
					HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
					HttpStatusCode.Forbidden => "Viewing events requires an administrator or attendance staff account.",
					_ => await _apiClient.GetErrorMessageAsync(
						response, "Unable to load events.", cancellationToken)
				};
				throw new InvalidOperationException(message);
			}

			PagedResult<EventResponse>? result;
			try
			{
				// EventController returns a raw PagedResult, unlike MemberController.
				result = await _apiClient.ReadAsync<PagedResult<EventResponse>>(response, cancellationToken);
			}
			catch (JsonException exception)
			{
				throw new InvalidOperationException(
					"The CAMS server returned an invalid event list response.", exception);
			}

			if (result is null || result.Items is null || result.Page != page ||
				result.PageSize <= 0 || result.TotalCount < 0 ||
				result.Items.Any(item => item is null || item.Id == Guid.Empty) ||
				(result.HasNextPage && result.Items.Count == 0))
			{
				throw new InvalidOperationException(
					"The CAMS server returned an invalid event list response.");
			}

			foreach (var item in result.Items)
			{
				if (seenIds.Add(item.Id))
				{
					events.Add(item);
				}
			}

			if (!result.HasNextPage)
			{
				return events;
			}

			page++;
		}
	}
}
