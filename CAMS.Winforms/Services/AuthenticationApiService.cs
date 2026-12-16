using CAMS.Application.Authentication;
using CAMS.Winforms.Api;
using System.Net;

namespace CAMS.Winforms.Services;

public sealed class AuthenticationApiService
{
	private readonly CamsApiClient
		_apiClient;


	public AuthenticationApiService(
		CamsApiClient apiClient)
	{
		_apiClient =
			apiClient;
	}


	public async Task<LoginResult>
		LoginAsync(
			LoginRequest request,
			CancellationToken cancellationToken = default)
	{
		// An explicit sign-in replaces any previously remembered account.
		_apiClient.ClearSession();
		using var response =
			await _apiClient.PostAsync(
				"/api/v1/auth/login",
				request,
				cancellationToken);


		var payload =
			await _apiClient.ReadAsync<LoginResultPayload>(
				response,
				cancellationToken);


		if (payload?.Status is null)
		{
			var message =
				await _apiClient.GetErrorMessageAsync(
					response,
					"Unable to sign in.",
					cancellationToken);


			throw new InvalidOperationException(
				message);
		}


		if (!response.IsSuccessStatusCode && payload.Status == LoginResultStatus.Success)
		{
			response.EnsureSuccessStatusCode();
		}
		var result = MapLoginResult(payload);
		if (result.Succeeded && !result.MustChangePassword && CanAccessWinForms(result.Roles))
		{
			_apiClient.SetRememberMe(request.RememberMe);
		}
		else
		{
			_apiClient.ClearSession();
		}
		return result;
	}

	public async Task<LoginResult?> TryRestoreSessionAsync(CancellationToken cancellationToken = default)
	{
		if (!_apiClient.RestoreRememberedSession()) return null;

		using var response = await _apiClient.GetAsync("/api/v1/auth/session", cancellationToken);
		if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
		{
			_apiClient.ClearSession();
			return null;
		}
		// Connection failures and server errors preserve the saved session for a later retry.
		response.EnsureSuccessStatusCode();
		var payload = await _apiClient.ReadAsync<LoginResultPayload>(response, cancellationToken);
		if (payload?.Status is null)
		{
			throw new InvalidOperationException("Unable to verify the saved sign-in.");
		}
		var result = MapLoginResult(payload);
		if (!result.Succeeded || result.MustChangePassword || !CanAccessWinForms(result.Roles))
		{
			_apiClient.ClearSession();
			return null;
		}
		return result;
	}

	internal static bool CanAccessWinForms(IEnumerable<string> roles) => roles.Any(role =>
		string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase) ||
		string.Equals(role, "AttendanceStaff", StringComparison.OrdinalIgnoreCase));


	public async Task LogoutAsync(
		CancellationToken cancellationToken = default)
	{
		try
		{
			using var response = await _apiClient.PostAsync<object?>(
				"/api/v1/auth/logout", null, cancellationToken);

			// An expired session has already completed the local sign-out goal.
			if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Unauthorized)
			{
				return;
			}

			var message = await _apiClient.GetErrorMessageAsync(
				response,
				$"The CAMS server could not confirm sign-out (HTTP {(int)response.StatusCode}).",
				cancellationToken);
			throw new InvalidOperationException(message);
		}
		finally
		{
			// Server errors, connection failures, and cancellation still sign out locally.
			_apiClient.ClearSession();
		}
	}


	private static LoginResult MapLoginResult(
		LoginResultPayload payload)
	{
		return payload.Status switch
		{
			LoginResultStatus.Success =>
				LoginResult.Success(
					payload.MustChangePassword,
					payload.Roles),

			LoginResultStatus.InvalidCredentials =>
				LoginResult.InvalidCredentials(
					payload.Message),

			LoginResultStatus.PendingApproval =>
				LoginResult.PendingApproval(
					payload.Message),

			LoginResultStatus.RegistrationRejected =>
				LoginResult.RegistrationRejected(
					payload.Message),

			LoginResultStatus.Deactivated =>
				LoginResult.Deactivated(
					payload.Message),

			LoginResultStatus.LockedOut =>
				LoginResult.LockedOut(
					payload.Message),

			LoginResultStatus.NotAllowed =>
				LoginResult.NotAllowed(
					payload.Message),

			LoginResultStatus.RequiresTwoFactor =>
				LoginResult.RequiresTwoFactor(
					payload.Message),

			_ =>
				throw new InvalidOperationException(
					"Unknown login result received from the CAMS server.")
		};
	}


	private sealed class LoginResultPayload
	{
		public LoginResultStatus? Status { get; set; }

		public string? Message { get; set; }

		public bool MustChangePassword { get; set; }

		public List<string> Roles { get; set; } =
			[];
	}
}
