global using Microsoft.AspNetCore.Http;
global using Microsoft.Extensions.DependencyInjection;
using AuthenticationChecks;
using CAMS.Application.Authentication;
using CAMS.Application.Settings;
using CAMS.Infrastructure.Identity;
using CAMS.Web.Controllers.Api;
using CAMS.Web.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls("http://127.0.0.1:0");
var state = new AccountState();
state.Reset();
builder.Services.AddSingleton(state);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.Configure<KeyManagementOptions>(options => options.XmlRepository = new MemoryKeyRepository());
builder.Services.AddIdentityCore<ApplicationUser>()
	.AddUserStore<MemoryUserStore>()
	.AddSignInManager();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
	.AddCookie(IdentityConstants.ApplicationScheme)
	.AddCookie(IdentityConstants.ExternalScheme)
	.AddCookie(IdentityConstants.TwoFactorUserIdScheme);
builder.Services.AddCamsAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
builder.Services.AddScoped<IAuthService>(services => new AuthService(
	services.GetRequiredService<UserManager<ApplicationUser>>(),
	services.GetRequiredService<SignInManager<ApplicationUser>>(),
	null!, null!, Options.Create(new OtpSettings()), null!));
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapPost("/test/sign-in", async (SignInManager<ApplicationUser> manager) =>
{
	await manager.SignInAsync(state.User!, new AuthenticationProperties { IsPersistent = true });
	return Results.NoContent();
});
app.MapPost("/test/expired-sign-in", async (SignInManager<ApplicationUser> manager) =>
{
	await manager.SignInAsync(state.User!, new AuthenticationProperties
	{
		IsPersistent = true, IssuedUtc = DateTimeOffset.UtcNow.AddDays(-15),
		ExpiresUtc = DateTimeOffset.UtcNow.AddDays(-1)
	});
	return Results.NoContent();
});
await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
var baseUri = new Uri(address);

try
{
	using (var client = CreateClient(out _))
	using (var response = await client.GetAsync("/api/v1/auth/session"))
	{
		Assert(response.StatusCode == HttpStatusCode.Unauthorized && response.Headers.Location is null,
			"Missing cookies must yield API 401 without redirecting to a login page.");
	}
	Console.WriteLine("PASS: Session API requires authentication");

	using (var client = CreateClient(out var cookies))
	{
		using var signIn = await client.PostAsync("/test/sign-in", null);
		Assert(signIn.IsSuccessStatusCode, "Test sign-in failed.");
		var cookie = cookies.GetCookies(baseUri).Cast<Cookie>().Single();
		Assert(Math.Abs((cookie.Expires.ToUniversalTime() - DateTime.UtcNow).TotalDays - 14) < 0.01,
			"Remembered cookies must use the standard 14-day lifetime.");
		var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
		Assert(options.SlidingExpiration, "Active sessions must use sliding expiry.");
		state.Roles.Clear();
		state.Roles.Add("Administrator");
		state.User!.MustChangePassword = true;
		using var response = await client.GetAsync("/api/v1/auth/session");
		using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert(response.IsSuccessStatusCode && payload.RootElement.GetProperty("mustChangePassword").GetBoolean() &&
			payload.RootElement.GetProperty("roles")[0].GetString() == "Administrator",
			"Restore must return current roles and password-change status, not stale cookie claims.");
		Assert(response.Headers.CacheControl?.NoStore == true, "Session results must not be cached.");
	}
	Console.WriteLine("PASS: Standard persistent expiry and current account state");

	await RejectedSessionAsync("changed security stamp", () => state.User!.SecurityStamp = Guid.NewGuid().ToString());
	await RejectedSessionAsync("deleted account", () => state.User = null);
	await RejectedSessionAsync("disabled account", () => state.User!.IsActive = false);
	await RejectedSessionAsync("locked account", () => state.User!.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(5));

	state.Reset();
	using (var client = CreateClient(out _))
	{
		using var signIn = await client.PostAsync("/test/expired-sign-in", null);
		using var response = await client.GetAsync("/api/v1/auth/session");
		Assert(response.StatusCode == HttpStatusCode.Unauthorized, "Expired sign-ins must not restore.");
	}
	Console.WriteLine("PASS: Expired sign-ins are rejected");

	state.Reset();
	state.User!.IsActive = false;
	using (var client = CreateClient(out var cookies))
	{
		using var response = await client.PostAsJsonAsync("/api/v1/auth/login",
			new LoginRequest { UserName = "staff", Password = "not-used", RememberMe = true });
		Assert(response.StatusCode == HttpStatusCode.Unauthorized && cookies.GetCookies(baseUri).Count == 0,
			"Disabled account login must be rejected before issuing any remembered cookie.");
	}
	Console.WriteLine("PASS: Disabled account login never issues a cookie");
	Console.WriteLine("All 8 authentication check groups passed.");
}
finally
{
	await app.StopAsync();
}

HttpClient CreateClient(out CookieContainer cookies)
{
	cookies = new CookieContainer();
	return new HttpClient(new HttpClientHandler { CookieContainer = cookies, AllowAutoRedirect = false }) { BaseAddress = baseUri };
}

async Task RejectedSessionAsync(string scenario, Action changeAccount)
{
	state.Reset();
	using var client = CreateClient(out var cookies);
	using var signIn = await client.PostAsync("/test/sign-in", null);
	Assert(signIn.IsSuccessStatusCode, "Test sign-in failed.");
	changeAccount();
	using var response = await client.GetAsync("/api/v1/auth/session");
	Assert(response.StatusCode == HttpStatusCode.Unauthorized && cookies.GetCookies(baseUri).Count == 0,
		$"A {scenario} must immediately reject and remove the remembered cookie.");
	Console.WriteLine($"PASS: Restore rejects {scenario}");
}

static void Assert(bool condition, string message)
{
	if (!condition) throw new InvalidOperationException(message);
}

internal sealed class MemoryKeyRepository : IXmlRepository
{
	private readonly List<XElement> _elements = [];
	public IReadOnlyCollection<XElement> GetAllElements()
	{
		lock (_elements) return _elements.Select(element => new XElement(element)).ToArray();
	}
	public void StoreElement(XElement element, string friendlyName)
	{
		lock (_elements) _elements.Add(new XElement(element));
	}
}
