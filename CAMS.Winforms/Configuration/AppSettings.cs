using System.Text.Json;

namespace CAMS.Winforms.Configuration;

public sealed class AppSettings
{
	public string ApiBaseUrl { get; set; } =
		string.Empty;


	public static AppSettings Load(string? path = null)
	{
		path ??= Path.Combine(
				AppContext.BaseDirectory,
				"appsettings.json");


		if (!File.Exists(path))
		{
			throw new FileNotFoundException(
				"appsettings.json was not found.",
				path);
		}


		var json =
			File.ReadAllText(
				path);


		AppSettings? settings;
		try
		{
			settings = JsonSerializer.Deserialize<AppSettings>(
				json,
				new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true,
					ReadCommentHandling = JsonCommentHandling.Skip,
					AllowTrailingCommas = true
				});
		}
		catch (JsonException exception)
		{
			throw new InvalidOperationException(
				$"Invalid JSON in '{path}' at line {exception.LineNumber + 1}. " +
				"Please check the application settings format.",
				exception);
		}


		if (settings is null)
		{
			throw new InvalidOperationException(
				$"Unable to load application settings from '{path}'.");
		}


		if (
			string.IsNullOrWhiteSpace(
				settings.ApiBaseUrl)
		)
		{
			throw new InvalidOperationException(
				$"ApiBaseUrl is not configured in '{path}'.");
		}


		settings.ApiBaseUrl =
			settings.ApiBaseUrl
				.Trim()
				.TrimEnd('/');

		if (!Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out var baseUri) ||
			(baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps) ||
			!baseUri.IsWellFormedOriginalString())
		{
			throw new InvalidOperationException(
				$"ApiBaseUrl in '{path}' must be a valid absolute HTTP or HTTPS URL " +
				"(for example, https://localhost:7001).");
		}


		return settings;
	}
}
