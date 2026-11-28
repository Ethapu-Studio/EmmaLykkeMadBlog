using Microsoft.AspNetCore.Authorization;

namespace EmmaLykkeMadBlog.Infrastructure.Authorization;

// "This request comes from the current admin." Checked by AdminAuthorizationHandler.
public class AdminRequirement : IAuthorizationRequirement
{
}