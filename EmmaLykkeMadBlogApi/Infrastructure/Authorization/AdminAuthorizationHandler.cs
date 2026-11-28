using System.Security.Claims;
using EmmaLykkeMadBlog.Infrastructure.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EmmaLykkeMadBlog.Infrastructure.Authorization;

// Runs on EVERY admin request. The token alone is not trusted: the user is loaded from the database and must
// still exist, be confirmed, not be locked out, carry the same security stamp as the token, and still be an admin.
// A changed password or a removed role therefore stops working immediately. Anything unclear means no access.
public class AdminAuthorizationHandler(
    UserManager<AppUser> users,
    IOptions<IdentityOptions> identityOptions,
    ILogger<AdminAuthorizationHandler> logger) : AuthorizationHandler<AdminRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var tokenStamp = context.User.FindFirstValue(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType);
        if (userId is null || tokenStamp is null) return;

        var user = await users.FindByIdAsync(userId);

        var allowed =
            user is not null &&
            user.EmailConfirmed &&
            !await users.IsLockedOutAsync(user) &&
            users.SupportsUserSecurityStamp &&
            tokenStamp == await users.GetSecurityStampAsync(user) &&
            await users.IsInRoleAsync(user, AppRoles.Admin);

        if (allowed) context.Succeed(requirement);
        else logger.LogWarning("Admin access refused for user {UserId}", userId);
    }
}