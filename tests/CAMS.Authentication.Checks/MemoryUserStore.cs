using CAMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace AuthenticationChecks;

internal sealed class AccountState
{
	public ApplicationUser? User { get; set; }
	public List<string> Roles { get; } = [];

	public void Reset()
	{
		User = new ApplicationUser
		{
			Id = Guid.NewGuid(), UserName = "staff", NormalizedUserName = "STAFF",
			SecurityStamp = Guid.NewGuid().ToString(), IsActive = true, LockoutEnabled = true
		};
		Roles.Clear();
		Roles.Add("AttendanceStaff");
	}
}

internal sealed class MemoryUserStore(AccountState state) :
	IUserStore<ApplicationUser>, IUserSecurityStampStore<ApplicationUser>,
	IUserRoleStore<ApplicationUser>, IUserLockoutStore<ApplicationUser>
{
	public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
		Task.FromResult(state.User?.Id.ToString() == userId ? state.User : null);
	public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
		Task.FromResult(state.User?.NormalizedUserName == normalizedUserName ? state.User : null);
	public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString());
	public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
	public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken)
	{ user.UserName = userName; return Task.CompletedTask; }
	public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.NormalizedUserName);
	public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken)
	{ user.NormalizedUserName = normalizedName; return Task.CompletedTask; }
	public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken)
	{ state.User = user; return Task.FromResult(IdentityResult.Success); }
	public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
	public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken)
	{ state.User = null; return Task.FromResult(IdentityResult.Success); }
	public void Dispose() { }
	public Task SetSecurityStampAsync(ApplicationUser user, string stamp, CancellationToken cancellationToken)
	{ user.SecurityStamp = stamp; return Task.CompletedTask; }
	public Task<string?> GetSecurityStampAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.SecurityStamp);
	public Task<IList<string>> GetRolesAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult<IList<string>>(state.Roles.ToList());
	public Task AddToRoleAsync(ApplicationUser user, string roleName, CancellationToken cancellationToken)
	{ state.Roles.Add(roleName); return Task.CompletedTask; }
	public Task RemoveFromRoleAsync(ApplicationUser user, string roleName, CancellationToken cancellationToken)
	{ state.Roles.Remove(roleName); return Task.CompletedTask; }
	public Task<bool> IsInRoleAsync(ApplicationUser user, string roleName, CancellationToken cancellationToken) => Task.FromResult(state.Roles.Contains(roleName));
	public Task<IList<ApplicationUser>> GetUsersInRoleAsync(string roleName, CancellationToken cancellationToken) =>
		Task.FromResult<IList<ApplicationUser>>(state.User is not null && state.Roles.Contains(roleName) ? [state.User] : []);
	public Task<DateTimeOffset?> GetLockoutEndDateAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnd);
	public Task SetLockoutEndDateAsync(ApplicationUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
	{ user.LockoutEnd = lockoutEnd; return Task.CompletedTask; }
	public Task<int> IncrementAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(++user.AccessFailedCount);
	public Task ResetAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken)
	{ user.AccessFailedCount = 0; return Task.CompletedTask; }
	public Task<int> GetAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.AccessFailedCount);
	public Task<bool> GetLockoutEnabledAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnabled);
	public Task SetLockoutEnabledAsync(ApplicationUser user, bool enabled, CancellationToken cancellationToken)
	{ user.LockoutEnabled = enabled; return Task.CompletedTask; }
}
