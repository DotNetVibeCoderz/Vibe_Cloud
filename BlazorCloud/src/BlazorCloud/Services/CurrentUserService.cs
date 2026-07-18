using System.Security.Claims;
using BlazorCloud.Domain;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BlazorCloud.Services;

public record CurrentUser(string Id, string UserName, string FullName, bool IsAdmin, bool IsOperator)
{
    public bool CanOperate => IsAdmin || IsOperator;
}

public class CurrentUserService(AuthenticationStateProvider authProvider)
{
    public async Task<CurrentUser> GetAsync()
    {
        var state = await authProvider.GetAuthenticationStateAsync();
        var user = state.User;
        return new CurrentUser(
            user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
            user.Identity?.Name ?? "anonymous",
            user.FindFirstValue("FullName") ?? user.Identity?.Name ?? "anonymous",
            user.IsInRole("Admin"),
            user.IsInRole("Operator"));
    }
}

/// <summary>Adds FullName & TenantName claims to the auth cookie so the UI can show them without DB hits.</summary>
public class AppClaimsPrincipalFactory(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("FullName", user.FullName));
        identity.AddClaim(new Claim("Tenant", user.TenantName));
        return identity;
    }
}
