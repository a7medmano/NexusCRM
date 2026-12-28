using NexusCRM.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace NexusCRM.Infrastructure.Security;

/// <summary>An endpoint requirement: the caller must hold this permission.</summary>
public sealed class PermissionRequirement(Permission permission) : IAuthorizationRequirement
{
    public Permission Permission { get; } = permission;
}

/// <summary>
/// Resolves the caller's role from the token and asks the domain matrix whether that role holds
/// the permission. The matrix lives in RolePermissions, so what a role can do is testable
/// without an HTTP request, and an endpoint only names a permission.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        // Inbound claim mapping is off (see JwtAuthenticationExtensions), so the claim is "role".
        var roleClaim = context.User.FindFirst("role")?.Value;

        if (Enum.TryParse<UserRole>(roleClaim, ignoreCase: false, out var role)
            && RolePermissions.Allows(role, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public static class PermissionPolicyExtensions
{
    /// <summary>
    /// Registers one policy per permission. Endpoints say
    /// RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite)) and never mention a
    /// role, so adding a role is a change in one table.
    /// </summary>
    public static IServiceCollection AddPermissionPolicies(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

        services.AddAuthorization(options =>
        {
            foreach (var permission in RolePermissions.All)
            {
                options.AddPolicy(RolePermissions.Policy(permission), policy => policy
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PermissionRequirement(permission)));
            }
        });

        return services;
    }
}
