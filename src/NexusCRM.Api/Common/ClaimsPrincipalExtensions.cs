using System.Security.Claims;
using NexusCRM.Domain;

namespace NexusCRM.Api.Common;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The subject claim, kept as "sub" because inbound claim mapping is off.</summary>
    public static Guid? UserId(this ClaimsPrincipal principal)
    {
        var subject = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var id) ? id : null;
    }

    public static Guid RequireUserId(this ClaimsPrincipal principal) =>
        principal.UserId() ?? throw new DomainForbiddenException(
            DomainErrorCodes.Forbidden,
            "This endpoint needs a signed-in user.");

    /// <summary>The tenant claim. Requests never take a tenant from anywhere else.</summary>
    public static Guid? TenantId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("tenant_id"), out var id) ? id : null;

    public static UserRole? Role(this ClaimsPrincipal principal) =>
        Enum.TryParse<UserRole>(principal.FindFirstValue("role"), out var role) ? role : null;

    public static string? Email(this ClaimsPrincipal principal) => principal.FindFirstValue("email");

    public static string? FullName(this ClaimsPrincipal principal) => principal.FindFirstValue("fullName");
}
