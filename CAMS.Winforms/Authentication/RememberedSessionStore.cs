using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CAMS.Winforms.Authentication;

/// <summary>Stores persistent Identity cookies for this Windows user and server.</summary>
public sealed class RememberedSessionStore : IRememberedSessionStore
{
	private const string AuthenticationCookieName = ".AspNetCore.Identity.Application";
	private readonly Uri _serverUri;
	private readonly string _filePath;
	private readonly byte[] _entropy;

	public RememberedSessionStore(Uri serverUri, string? storageDirectory = null)
	{
		_serverUri = serverUri;
		var origin = serverUri.GetLeftPart(UriPartial.Authority);
		_entropy = SHA256.HashData(Encoding.UTF8.GetBytes("CAMS.Winforms.Session.v1|" + origin));
		storageDirectory ??= Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CAMS", "Sessions");
		_filePath = Path.Combine(storageDirectory, Convert.ToHexString(_entropy) + ".bin");
	}

	public CookieCollection Load()
	{
		if (!File.Exists(_filePath)) return new CookieCollection();
		try
		{
			if (new FileInfo(_filePath).Length > 128 * 1024)
			{
				Clear();
				return new CookieCollection();
			}
			var plaintext = ProtectedData.Unprotect(File.ReadAllBytes(_filePath), _entropy, DataProtectionScope.CurrentUser);
			try
			{
				var saved = JsonSerializer.Deserialize<List<SavedCookie>>(plaintext);
				var cookies = new CookieCollection();
				foreach (var cookie in saved ?? [])
				{
					cookies.Add(new Cookie(cookie.Name, cookie.Value, cookie.Path, cookie.Domain)
					{
						Expires = cookie.ExpiresUtc,
						Secure = cookie.Secure,
						HttpOnly = cookie.HttpOnly
					});
				}
				var persistent = GetPersistentCookies(_serverUri, cookies);
				if (persistent.Count == 0) Clear();
				return persistent;
			}
			finally { CryptographicOperations.ZeroMemory(plaintext); }
		}
		catch (Exception exception) when (exception is CryptographicException or JsonException or ArgumentException)
		{
			// Damaged files and files from another Windows profile cannot restore a sign-in.
			try { Clear(); }
			catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException) { }
			return new CookieCollection();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new CookieCollection();
		}
	}

	public void Save(CookieCollection cookies)
	{
		var persistent = GetPersistentCookies(_serverUri, cookies);
		if (persistent.Count == 0)
		{
			Clear();
			return;
		}
		var saved = persistent.Cast<Cookie>().Select(cookie => new SavedCookie
		{
			Name = cookie.Name, Value = cookie.Value, Path = cookie.Path, Domain = cookie.Domain,
			ExpiresUtc = cookie.Expires.ToUniversalTime(), Secure = cookie.Secure, HttpOnly = cookie.HttpOnly
		}).ToArray();
		var plaintext = JsonSerializer.SerializeToUtf8Bytes(saved);
		byte[] encrypted;
		try { encrypted = ProtectedData.Protect(plaintext, _entropy, DataProtectionScope.CurrentUser); }
		finally { CryptographicOperations.ZeroMemory(plaintext); }

		Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
		var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllBytes(temporaryPath, encrypted);
			File.Move(temporaryPath, _filePath, overwrite: true);
		}
		finally { File.Delete(temporaryPath); }
	}

	public void Clear()
	{
		try { File.Delete(_filePath); }
		catch (DirectoryNotFoundException) { }
		catch (FileNotFoundException) { }
	}

	internal static CookieCollection GetPersistentCookies(Uri serverUri, CookieCollection cookies)
	{
		var result = new CookieCollection();
		foreach (Cookie cookie in cookies)
		{
			if (!IsAuthenticationCookie(cookie.Name) || cookie.Expired ||
				cookie.Expires == DateTime.MinValue || cookie.Expires.ToUniversalTime() <= DateTime.UtcNow ||
				!string.Equals(cookie.Domain.TrimStart('.'), serverUri.Host, StringComparison.OrdinalIgnoreCase) ||
				(cookie.Secure && serverUri.Scheme != Uri.UriSchemeHttps)) continue;
			result.Add(cookie);
		}

		// Do not restore orphaned chunks or an incomplete authentication ticket.
		var ticket = result.Cast<Cookie>().FirstOrDefault(cookie => cookie.Name == AuthenticationCookieName);
		if (ticket is null) return new CookieCollection();
		if (ticket.Value.StartsWith("chunks-", StringComparison.Ordinal))
		{
			if (!int.TryParse(ticket.Value.AsSpan(7), out var count) || count is < 1 or > 32 ||
				Enumerable.Range(1, count).Any(index => !result.Cast<Cookie>().Any(cookie =>
					cookie.Name == AuthenticationCookieName + "C" + index && cookie.Path == ticket.Path)))
				return new CookieCollection();
		}
		return result;
	}

	private static bool IsAuthenticationCookie(string name) => name == AuthenticationCookieName ||
		(name.StartsWith(AuthenticationCookieName + "C", StringComparison.Ordinal) &&
			int.TryParse(name.AsSpan(AuthenticationCookieName.Length + 1), out var chunk) && chunk > 0);

	private sealed class SavedCookie
	{
		public string Name { get; set; } = "";
		public string Value { get; set; } = "";
		public string Path { get; set; } = "/";
		public string Domain { get; set; } = "";
		public DateTime ExpiresUtc { get; set; }
		public bool Secure { get; set; }
		public bool HttpOnly { get; set; }
	}
}
